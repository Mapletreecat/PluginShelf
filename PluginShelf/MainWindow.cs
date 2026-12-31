using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using PluginStyle;

namespace PluginShelf;

internal sealed class MainWindow : StyledWindow
{
    private enum ViewKind
    {
        All,
        Favourites,
        Unsorted,
        Folder,
    }

    private readonly record struct View(ViewKind Kind, Guid Folder = default);

    private const string PluginPayload = "PSHELF_PLUGIN";
    private const string FolderPayload = "PSHELF_FOLDER";
    private const string SettingsPopup = "PluginShelfSettings";
    private const string NewFolderPopup = "PluginShelfNewFolder";
    private const int MaxFolderName = 64;

    public static readonly char[] Icons =
    [
        Icon.Books, Icon.ChevronDown, Icon.ChevronRight, Icon.Folder, Icon.Inbox, Icon.LayoutList, Icon.Settings, Icon.SortByName, Icon.Star,
    ];

    private static readonly Vector4 FavouriteColor = Palette.Rgb(0xF0CF65);
    private static readonly Vector4 NeutralColor = Palette.Rgb(0xB3B3B3);

    private readonly Configuration _config;
    private readonly Shelf _shelf;
    private readonly PluginCatalog _catalog;
    private readonly ToggleQueue _toggles;
    private readonly IconCache _icons;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IPluginLog _log;
    private readonly Motion _motion = new();

    private readonly HashSet<string> _selected = [];

    private readonly List<Action> _afterDraw = [];

    private View _view = new(ViewKind.All);
    private string _search = string.Empty;
    private string? _lastClicked;
    private List<string> _draggedPlugins = [];
    private Guid _draggedFolder;
    private (Guid Folder, double Since) _dragHover;
    private float? _openRowY;
    private string _folderName = string.Empty;
    private Guid? _newFolderParent;
    private bool _openNewFolder;
    private bool _openSettings;
    private string? _error;

    private bool _saveWhenIdle;

    public MainWindow(
        Configuration config,
        Shelf shelf,
        PluginCatalog catalog,
        ToggleQueue toggles,
        IconCache icons,
        IDalamudPluginInterface pluginInterface,
        IPluginLog log,
        StyleFonts fonts)
        : base("Plugin Shelf", "PluginShelf", Icon.Books, Accent.Orange, fonts)
    {
        _config = config;
        _shelf = shelf;
        _catalog = catalog;
        _toggles = toggles;
        _icons = icons;
        _pluginInterface = pluginInterface;
        _log = log;

        Size = new Vector2(720, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        MinimumSize = new Vector2(480, 300);
    }

    private Guid? ViewedFolder => _view.Kind == ViewKind.Folder && string.IsNullOrWhiteSpace(_search) ? _view.Folder : null;

    private Guid? DragSource => ImGui.GetIO().KeyCtrl ? null : ViewedFolder;

    public void OpenSettings()
    {
        IsOpen = true;
        _openSettings = true;
    }

    protected override void DrawContents()
    {
        _catalog.RefreshIfNeeded();
        if (_view.Kind == ViewKind.Folder && _shelf.Find(_view.Folder) is null)
            _view = new View(ViewKind.All);
        _selected.RemoveWhere(p => !_config.Plugins.ContainsKey(p));

        Ui.Toolbar(DrawToolbar);

        var width = _config.FolderListWidth;
        var resized = Ui.SidePanel("folderList", ref width, 290, DrawFolders);
        _config.FolderListWidth = width;
        if (resized)
            _shelf.Dirty = true;

        using (var content = Ui.Content("plugins"))
        {
            if (content)
                DrawPlugins();
        }

        DrawStatusBar();
        DrawPopups();

        foreach (var action in _afterDraw)
            action();
        _afterDraw.Clear();

        if (_saveWhenIdle && !ImGui.IsAnyItemActive())
        {
            _saveWhenIdle = false;
            _shelf.Dirty = true;
        }

        if (_shelf.Dirty)
        {
            _shelf.Dirty = false;
            _pluginInterface.SavePluginConfig(_config);
        }
    }

    private void DrawToolbar()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(-(Ui.ButtonWidth("New folder") + Ui.ButtonWidth("Installer") + ImGui.GetFrameHeight() + (spacing * 3)));
        ImGui.InputTextWithHint("##search", "Search all plugins", ref _search, 100);

        ImGui.SameLine();
        if (Ui.Button("New folder"))
            AskForNewFolder(null);

        ImGui.SameLine();
        if (Ui.Button("Installer"))
            _pluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins);

        ImGui.SameLine();
        if (Ui.IconButton("settings", Icon.Settings, "Plugin Shelf settings"))
            _openSettings = true;
    }

    #region Folders

    private void DrawFolders()
    {
        _openRowY = null;
        var top = ImGui.GetCursorScreenPos().Y;

        DrawFolderRow(new View(ViewKind.All), "All plugins", Icon.LayoutList, null);

        DropFolder(null);

        DrawFolderRow(new View(ViewKind.Favourites), "Favourites", Icon.Star, FavouriteColor);
        DropPlugins(plugins => _shelf.SetFavourite(plugins, true));

        foreach (var folder in _shelf.Children(null).ToList())
            DrawFolderTree(folder, 0);

        DrawFolderRow(new View(ViewKind.Unsorted), "Unsorted", Icon.Inbox, null);
        DropPlugins(_shelf.RemoveFromAllFolders);

        if (_openRowY is not { } y)
            return;
        var start = new Vector2(ImGui.GetWindowPos().X, top + _motion.Follow(ImGui.GetID("openLine"), y - top));
        ImGui.GetWindowDrawList().AddRectFilled(start, start + new Vector2(Ui.Px(2), FolderRowHeight), ImGui.GetColorU32(Accent.Color));
    }

    private void DrawFolderTree(ShelfFolder folder, int depth)
    {
        using var id = ImRaii.PushId(folder.Id.ToString());
        var children = _shelf.Children(folder.Id).ToList();
        var toggle = DrawFolderRow(new View(ViewKind.Folder, folder.Id), folder.Name, Icon.Folder, folder.Color, depth, children.Count > 0 ? !folder.Collapsed : null);

        using (var source = ImRaii.DragDropSource())
        {
            if (source)
            {
                _draggedFolder = folder.Id;
                ImGui.SetDragDropPayload(FolderPayload, ReadOnlySpan<byte>.Empty);
                using var small = Ui.Compact();
                ImGui.TextUnformatted(folder.Name);
            }
        }

        if (children.Count > 0 && folder.Collapsed && HeldOver(folder.Id))
            toggle = true;

        DropPlugins(plugins =>
        {
            if (DragSource is { } from)
                _shelf.MovePlugins(plugins, from, folder.Id);
            else
                _shelf.AddToFolder(plugins, folder.Id);
        });
        DropFolder(folder.Id);
        Ui.ContextMenu("folderMenu", () => DrawFolderMenu(folder));

        if (toggle)
        {
            folder.Collapsed = !folder.Collapsed;
            _shelf.Dirty = true;
        }

        if (folder.Collapsed)
            return;

        foreach (var child in children)
            DrawFolderTree(child, depth + 1);
    }

    private static float FolderRowHeight => Ui.Px(28);

    private bool DrawFolderRow(View view, string label, char icon, Vector4? color, int depth = 0, bool? open = null)
    {
        using var id = ImRaii.PushId(view.Kind.ToString());
        var start = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, FolderRowHeight);
        bool clicked;
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero))
            clicked = ImGui.InvisibleButton("row", size);

        var isOpen = view == _view && _search.Length == 0;
        if (isOpen)
            _openRowY = start.Y;

        var count = PluginsIn(view).Count();
        var arrowWidth = open is null ? 0 : Ui.Px(20);
        Ui.SideRow(start, size, icon, color, label, count, isOpen, Ui.Px(depth * 14), arrowWidth);

        var overArrow = false;
        if (open is { } shown)
        {
            var arrow = new Vector2(start.X + size.X - Ui.Padding - Ui.Px(26) - arrowWidth, start.Y);
            overArrow = ImGui.IsMouseHoveringRect(arrow, arrow + new Vector2(arrowWidth, size.Y));
            Ui.DrawIcon(
                ImGui.GetWindowDrawList(),
                shown ? Icon.ChevronDown : Icon.ChevronRight,
                arrow,
                new Vector2(arrowWidth, size.Y),
                overArrow && ImGui.IsItemHovered() ? Palette.Text : Palette.TextMuted);
        }

        if (!clicked)
            return false;
        if (overArrow)
            return true;

        _view = view;
        _search = string.Empty;
        _selected.Clear();
        _lastClicked = null;
        return false;
    }

    private bool HeldOver(Guid folder)
    {
        if (ImGui.GetDragDropPayload().IsNull || !ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
        {
            if (_dragHover.Folder == folder)
                _dragHover = default;
            return false;
        }

        if (_dragHover.Folder != folder)
            _dragHover = (folder, ImGui.GetTime());
        return ImGui.GetTime() - _dragHover.Since > 0.7;
    }

    private void DrawFolderMenu(ShelfFolder folder)
    {
        if (ImGui.IsWindowAppearing())
            _folderName = folder.Name;

        ImGui.SetNextItemWidth(Ui.Px(150));
        if (ImGui.InputText("Name", ref _folderName, MaxFolderName) && !string.IsNullOrWhiteSpace(_folderName))
        {
            folder.Name = _folderName.Trim();
            _saveWhenIdle = true;
        }

        var color = folder.Color;
        if (ImGui.ColorEdit4("Colour", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha))
        {
            folder.Color = color;
            _saveWhenIdle = true;
        }

        ImGui.Separator();
        if (ImGui.MenuItem("New subfolder"))
            AskForNewFolder(folder.Id);

        var view = new View(ViewKind.Folder, folder.Id);
        if (ImGui.MenuItem("Turn all on"))
            AskToToggle(view, true);
        if (ImGui.MenuItem("Turn all off"))
            AskToToggle(view, false);

        ImGui.Separator();
        if (ImGui.MenuItem("Delete folder"))
        {
            Ui.Confirm($"Delete the folder \"{folder.Name}\"?\n\nIts plugins and subfolders move up one level. No plugins are uninstalled.",
                "Delete folder",
                () => _shelf.DeleteFolder(folder.Id));
        }
    }

    private void DropPlugins(Action<List<string>> action)
    {
        using var target = ImRaii.DragDropTarget();
        if (!target || ImGui.AcceptDragDropPayload(PluginPayload).IsNull)
            return;

        var plugins = _draggedPlugins;
        _afterDraw.Add(() => action(plugins));
    }

    private void DropToReorder(string plugin)
    {
        using var target = ImRaii.DragDropTarget();
        if (!target)
            return;

        var payload = ImGui.AcceptDragDropPayload(PluginPayload, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect);
        if (payload.IsNull || _draggedPlugins.Contains(plugin))
            return;

        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var below = ImGui.GetMousePos().Y > (min.Y + max.Y) / 2;
        var y = below ? max.Y : min.Y;
        ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, y), new Vector2(max.X, y), ImGui.GetColorU32(ImGuiCol.DragDropTarget), Ui.Px(2));

        if (!payload.IsDelivery())
            return;

        var plugins = _draggedPlugins;
        var viewed = ViewedFolder;
        _afterDraw.Add(() => _shelf.Place(plugins, plugin, below, viewed));
    }

    private void DropFolder(Guid? parent)
    {
        using var target = ImRaii.DragDropTarget();
        if (!target || ImGui.AcceptDragDropPayload(FolderPayload).IsNull)
            return;

        var folder = _draggedFolder;
        _afterDraw.Add(() => _shelf.MoveFolder(folder, parent));
    }

    #endregion

    #region Plugins

    private bool IsListed(string plugin) => _config.ShowUninstalled || _catalog.Installed.ContainsKey(plugin);

    private IEnumerable<string> PluginsIn(View view)
        => _config.Plugins.Keys.Where(p => IsListed(p) && view.Kind switch
        {
            ViewKind.Favourites => _config.Plugins[p].Favourite,
            ViewKind.Unsorted => _shelf.IsUnsorted(p),
            ViewKind.Folder => _shelf.IsUnder(p, view.Folder),
            _ => true,
        });

    private void DrawPlugins()
    {
        var searching = !string.IsNullOrWhiteSpace(_search);
        var canReorder = !searching && (_view.Kind is ViewKind.Folder or ViewKind.Unsorted);

        List<string> plugins;
        if (searching)
        {
            var text = _search.Trim();
            plugins = ByName(_config.Plugins.Keys.Where(p => IsListed(p)
                && (_config.Plugins[p].Name.Contains(text, StringComparison.OrdinalIgnoreCase) || p.Contains(text, StringComparison.OrdinalIgnoreCase))));
        }
        else if (canReorder)
        {
            plugins = _shelf.Sort(PluginsIn(_view), ViewedFolder).ToList();
        }
        else
        {
            plugins = ByName(PluginsIn(_view));
        }

        _selected.IntersectWith(plugins);

        DrawPluginHeader(plugins, searching);

        using var list = ImRaii.Child($"list{(searching ? "search" : $"{_view.Kind}{_view.Folder}")}");
        if (!list)
            return;

        if (plugins.Count == 0)
        {
            Ui.Hint(searching ? "No plugins match." : "Nothing here yet. Drag plugins onto a folder to sort them.");
            return;
        }

        var first = true;
        foreach (var plugin in plugins)
        {
            DrawPluginRow(plugin, plugins, canReorder, !first);
            first = false;
        }
    }

    private List<string> ByName(IEnumerable<string> plugins)
        => plugins.OrderBy(p => _config.Plugins[p].Name, StringComparer.OrdinalIgnoreCase).ToList();

    private void DrawPluginHeader(List<string> plugins, bool searching)
    {
        var title = searching ? "Search results" : _view.Kind switch
        {
            ViewKind.Favourites => "Favourites",
            ViewKind.Unsorted => "Unsorted",
            ViewKind.Folder => _shelf.Find(_view.Folder)!.Name,
            _ => "All plugins",
        };

        var isFolder = !searching && _view.Kind == ViewKind.Folder;
        var canSort = !searching && (_view.Kind is ViewKind.Folder or ViewKind.Unsorted) && _shelf.HasCustomOrder(ViewedFolder);
        var status = $"{plugins.Count(IsOn)} of {plugins.Count} on";

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var right = ImGui.GetContentRegionMax().X;
        var buttonsWidth = isFolder ? Ui.ButtonWidth("All on") + Ui.ButtonWidth("All off") + spacing : 0;
        var sortWidth = canSort ? ImGui.GetFrameHeight() + spacing : 0;
        var shortTitle = Ui.Shorten(title, right - ImGui.GetCursorPosX() - buttonsWidth - sortWidth - ImGui.CalcTextSize(status).X - (spacing * 2));
        Ui.Heading(shortTitle, status);

        if (canSort)
        {
            ImGui.SameLine();
            if (Ui.IconButton("sortByName", Icon.SortByName, "Sort by name"))
            {
                var folder = ViewedFolder;
                Ui.Confirm($"Sort \"{title}\" by name?\n\nThis clears the order you set by dragging.", "Sort by name", () => _shelf.ResetOrder(folder));
            }
        }

        if (!isFolder)
            return;

        ImGui.SameLine(Math.Max(ImGui.GetCursorPosX(), right - buttonsWidth));
        if (Ui.Button("All on"))
            AskToToggle(_view, true);
        ImGui.SameLine();
        if (Ui.Button("All off"))
            AskToToggle(_view, false);
    }

    private void DrawPluginRow(string name, List<string> visible, bool canReorder, bool lineAbove)
    {
        using var id = ImRaii.PushId(name);
        var entry = _config.Plugins[name];
        var installed = _catalog.Installed.GetValueOrDefault(name);
        var spacing = ImGui.GetStyle().ItemSpacing.X;

        var start = ImGui.GetCursorScreenPos();
        var compact = _config.CompactView;
        var pad = Ui.RowPadding(compact);
        var iconSize = Ui.RowHeight(compact) - (pad * 2);
        var buttonsWidth = installed is null
            ? Ui.ButtonWidth("Find in installer")
            : Ui.ButtonWidth("Open") + ImGui.GetFrameHeight() + Ui.SwitchWidth + (spacing * 2);

        if (lineAbove)
        {
            var end = start + new Vector2(ImGui.GetContentRegionAvail().X, 0);
            ImGui.GetWindowDrawList().AddLine(start, end, ImGui.GetColorU32(Palette.Border));
            ImGui.SetCursorScreenPos(start + new Vector2(0, 1));
        }

        var (status, isError) = Status(name, installed);
        bool clicked;
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(spacing, 0)))
        {
            clicked = Ui.Row(
                "row",
                entry.Name,
                status,
                buttonsWidth + Ui.Px(10),
                dimmed: installed?.Plugin.IsLoaded != true,
                leading: iconSize + Ui.Px(8),
                selected: _selected.Contains(name),
                compact: compact,
                detailColor: isError ? Palette.Error : null,
                mark: entry.Favourite ? (Icon.Star, FavouriteColor) : null);
        }

        if (clicked)
            Click(name, visible);

        using (var source = ImRaii.DragDropSource())
        {
            if (source)
            {
                _draggedPlugins = _selected.Contains(name) ? [.. _selected] : [name];
                ImGui.SetDragDropPayload(PluginPayload, ReadOnlySpan<byte>.Empty);
                using var small = Ui.Compact();
                ImGui.TextUnformatted(_draggedPlugins.Count == 1 ? entry.Name : $"{_draggedPlugins.Count} plugins");
                if (canReorder)
                    ImGui.TextDisabled("Drop between plugins to reorder");
                ImGui.TextDisabled(DragSource is not null ? "Move to a folder (hold Ctrl to keep it here too)" : "Add to a folder");
            }
        }

        if (canReorder)
            DropToReorder(name);

        Ui.ContextMenu("pluginMenu", () => DrawPluginMenu(name, installed));

        if (!ImGui.IsItemVisible())
            return;

        DrawPicture(ImGui.GetWindowDrawList(), name, entry, installed, ImGui.GetItemRectMin() + new Vector2(pad), iconSize);
        Ui.RowButtons(buttonsWidth, () =>
        {
            if (installed is null)
                DrawUninstalledButton(entry);
            else
                DrawButtons(installed);
        });
    }

    private void DrawPicture(ImDrawListPtr draw, string name, ShelfEntry entry, InstalledPlugin? installed, Vector2 start, float size)
    {
        var dim = installed?.Plugin.IsLoaded == true ? 1f : 0.45f;
        var end = start + new Vector2(size);
        var rounding = ImGui.GetStyle().FrameRounding;
        if (installed is not null && _icons.Get(installed.Plugin) is { } icon)
        {
            draw.AddImageRounded(icon.Handle, start, end, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, dim)), rounding);
            return;
        }

        var color = _shelf.FoldersOf(name).FirstOrDefault()?.Color ?? NeutralColor;
        draw.AddRectFilled(start, end, ImGui.GetColorU32(color with { W = dim }), rounding);

        var letter = entry.Name.Length > 0 ? entry.Name[..1].ToUpperInvariant() : "?";
        var brightness = (color.X * 0.299f) + (color.Y * 0.587f) + (color.Z * 0.114f);
        var textColor = brightness > 0.5f ? new Vector4(0f, 0f, 0f, 0.85f) : new Vector4(1f, 1f, 1f, 0.9f);
        draw.AddText(start + ((new Vector2(size) - ImGui.CalcTextSize(letter)) / 2), ImGui.GetColorU32(textColor), letter);
    }

    private (string Text, bool IsError) Status(string name, InstalledPlugin? installed)
    {
        if (installed is null)
            return ("Not installed", false);

        var plugin = installed.Plugin;
        var version = plugin.Version.ToString();
        if (_toggles.Target(name) is { } target)
            return ($"{version}, turning {(target ? "on" : "off")}...", false);
        if (_toggles.ErrorFor(name) is not null)
            return ($"{version}, couldn't be changed (hover the switch)", true);

        if (!plugin.IsLoaded && plugin.IsBanned)
            return ($"{version}, blocked by Dalamud", true);
        if (!plugin.IsLoaded && plugin.IsOutdated)
            return ($"{version}, needs an update", true);

        var text = $"{version}, {(plugin.IsLoaded ? "on" : "off")}";
        if (plugin.IsDev)
            text += ", dev";
        else if (plugin.IsTesting)
            text += ", testing";
        return (text, false);
    }

    private void DrawButtons(InstalledPlugin installed)
    {
        var plugin = installed.Plugin;
        using (ImRaii.Disabled(!plugin.HasMainUi))
        {
            if (Ui.Button("Open"))
                Try(installed, plugin.OpenMainUi);
        }

        if (!plugin.HasMainUi)
            Ui.Tooltip(plugin.IsLoaded ? "This plugin has no main window." : "Turn this plugin on first.");

        ImGui.SameLine();
        var hint = plugin.HasConfigUi ? "Settings" : plugin.IsLoaded ? "This plugin has no settings window." : "Turn this plugin on first.";
        using (ImRaii.Disabled(!plugin.HasConfigUi))
        {
            if (Ui.IconButton("config", Icon.Settings, hint))
                Try(installed, plugin.OpenConfigUi);
        }

        ImGui.SameLine();
        var on = _toggles.Target(installed.InternalName) ?? plugin.IsLoaded;
        using (ImRaii.Disabled(installed.ToggleProblem is not null))
        {
            if (Ui.Switch("toggle", ref on))
                _toggles.Add(installed.InternalName, on, false);
        }

        Ui.Tooltip(installed.ToggleProblem ?? _toggles.ErrorFor(installed.InternalName) ?? (on ? "Turn off" : "Turn on"));
    }

    private void DrawUninstalledButton(ShelfEntry entry)
    {
        if (Ui.Button("Find in installer"))
            _pluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.AllPlugins, entry.Name);
    }

    private void DrawPluginMenu(string name, InstalledPlugin? installed)
    {
        if (ImGui.IsWindowAppearing() && !_selected.Contains(name))
        {
            _selected.Clear();
            _selected.Add(name);
            _lastClicked = name;
        }

        List<string> targets = [.. _selected];
        ImGui.TextDisabled(targets.Count == 1 ? _config.Plugins[name].Name : $"{targets.Count} plugins");
        ImGui.Separator();

        DrawFoldersMenu(targets);
        if (ViewedFolder is { } viewed && targets.Exists(p => _config.Plugins[p].Folders.ContainsKey(viewed)) && ImGui.MenuItem("Remove from this folder"))
            _afterDraw.Add(() => _shelf.RemoveFromFolder(targets, viewed));

        var favourite = targets.All(p => _config.Plugins[p].Favourite);
        if (ImGui.MenuItem(favourite ? "Remove from favourites" : "Add to favourites"))
            _afterDraw.Add(() => _shelf.SetFavourite(targets, !favourite));

        var canTurnOn = targets.Where(p => CanToggle(p, true)).ToList();
        var canTurnOff = targets.Where(p => CanToggle(p, false)).ToList();
        ImGui.Separator();
        DrawToggleItem("Turn on", canTurnOn, true, false);
        DrawToggleItem("Turn off", canTurnOff, false, false);
        DrawToggleItem("Turn on until restart", canTurnOn, true, true);
        DrawToggleItem("Turn off until restart", canTurnOff, false, true);

        ImGui.Separator();
        if (targets.Count == 1 && ImGui.MenuItem("Show in installer"))
        {
            _pluginInterface.OpenPluginInstallerTo(
                installed is null ? PluginInstallerOpenKind.AllPlugins : PluginInstallerOpenKind.InstalledPlugins,
                _config.Plugins[name].Name);
        }

        var gone = targets.Where(p => !_catalog.Installed.ContainsKey(p)).ToList();
        if (gone.Count > 0 && ImGui.MenuItem(gone.Count == 1 ? "Forget" : $"Forget {gone.Count} uninstalled"))
            _afterDraw.Add(() => gone.ForEach(_shelf.Forget));
    }

    private void DrawFoldersMenu(List<string> targets)
    {
        using var menu = ImRaii.Menu("Folders");
        if (!menu)
            return;

        if (_config.Folders.Count == 0)
            ImGui.TextDisabled("No folders yet");
        DrawFolderChecks(targets, null, 0);

        ImGui.Separator();
        if (ImGui.MenuItem("Remove from all folders", string.Empty, false, targets.Exists(p => !_shelf.IsUnsorted(p))))
            _afterDraw.Add(() => _shelf.RemoveFromAllFolders(targets));
    }

    private void DrawFolderChecks(List<string> targets, Guid? parent, int depth)
    {
        foreach (var folder in _shelf.Children(parent).ToList())
        {
            using var id = ImRaii.PushId(folder.Id.ToString());
            var inFolder = targets.Count(p => _config.Plugins[p].Folders.ContainsKey(folder.Id));
            var all = inFolder == targets.Count;
            var label = inFolder > 0 && !all ? $"{folder.Name} ({inFolder} of {targets.Count})" : folder.Name;

            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Ui.Px(depth * 18));
            if (ImGui.Checkbox($"{label}###folder", ref all))
            {
                var add = all;
                _afterDraw.Add(() =>
                {
                    if (add)
                        _shelf.AddToFolder(targets, folder.Id);
                    else
                        _shelf.RemoveFromFolder(targets, folder.Id);
                });
            }

            DrawFolderChecks(targets, folder.Id, depth + 1);
        }
    }

    private void DrawToggleItem(string label, List<string> plugins, bool enable, bool temporary)
    {
        if (ImGui.MenuItem(plugins.Count > 1 ? $"{label} ({plugins.Count})" : label, string.Empty, false, plugins.Count > 0))
            plugins.ForEach(p => _toggles.Add(p, enable, temporary));
    }

    private void Click(string name, List<string> visible)
    {
        var io = ImGui.GetIO();
        var from = _lastClicked is null ? -1 : visible.IndexOf(_lastClicked);
        if (io.KeyShift && from >= 0)
        {
            var to = visible.IndexOf(name);
            if (!io.KeyCtrl)
                _selected.Clear();
            _selected.UnionWith(visible.Skip(Math.Min(from, to)).Take(Math.Abs(from - to) + 1));
            return;
        }

        if (io.KeyCtrl)
        {
            if (!_selected.Remove(name))
                _selected.Add(name);
        }
        else
        {
            var wasOnlyOne = _selected.Count == 1 && _selected.Contains(name);
            _selected.Clear();
            if (!wasOnlyOne)
                _selected.Add(name);
        }

        _lastClicked = name;
    }

    #endregion

    private void DrawStatusBar()
    {
        Ui.BeginStatusBar();
        if (_toggles.Remaining > 0)
        {
            Ui.StatusDot(Accent.Color, true);
            ImGui.SameLine();
            Ui.SmallText($"Changing plugins, {_toggles.Remaining} left.");
            ImGui.SameLine(ImGui.GetWindowSize().X - Ui.Padding - Ui.ButtonWidth("Stop"));
            if (Ui.Button("Stop"))
                _toggles.CancelWaiting();
            return;
        }

        var (color, text) = _error is not null ? (Palette.Error, _error)
            : _selected.Count > 0 ? (Accent.Color, $"{_selected.Count} selected. Drag onto a folder, or right-click for more.")
            : (Palette.TextMuted, "Ctrl or Shift + click selects several. Right-click for more.");
        Ui.StatusDot(color, false);
        ImGui.SameLine();
        var shown = Ui.Shorten(text, ImGui.GetContentRegionAvail().X);
        Ui.SmallText(shown, _error is null ? null : Palette.Error);
        if (shown != text)
            Ui.Tooltip(text);
    }

    #region Popups

    private void DrawPopups()
    {
        if (_openSettings)
            ImGui.OpenPopup(SettingsPopup);
        if (_openNewFolder)
            ImGui.OpenPopup(NewFolderPopup);
        var focusName = _openNewFolder;
        _openSettings = _openNewFolder = false;

        Ui.Popup(SettingsPopup, DrawSettings);
        Ui.Popup(NewFolderPopup, () => DrawNewFolder(focusName));
    }

    private void DrawSettings()
    {
        var compact = _config.CompactView;
        if (ImGui.Checkbox("Compact list", ref compact))
        {
            _config.CompactView = compact;
            _shelf.Dirty = true;
        }

        var uninstalled = _config.ShowUninstalled;
        if (ImGui.Checkbox("Show uninstalled plugins", ref uninstalled))
        {
            _config.ShowUninstalled = uninstalled;
            _shelf.Dirty = true;
        }

        var download = _config.DownloadIcons;
        if (ImGui.Checkbox("Download plugin icons", ref download))
        {
            _config.DownloadIcons = download;
            _shelf.Dirty = true;
        }

        Ui.Tooltip("Icons come from the address each plugin lists and are saved on your PC.");

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Size");
        ImGui.SameLine();
        var size = _config.SizeOverride;
        if (Ui.SizeSlider("##size", ref size))
        {
            _config.SizeOverride = size;
            _shelf.Dirty = true;
        }
    }

    private void DrawNewFolder(bool focus)
    {
        if (focus)
            ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(Ui.Px(170));
        var create = ImGui.InputTextWithHint("##name", "Folder name", ref _folderName, MaxFolderName, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        create |= Ui.PrimaryButton("Create");
        if (!create || string.IsNullOrWhiteSpace(_folderName))
            return;

        var folder = _shelf.AddFolder(_folderName, _newFolderParent);
        _view = new View(ViewKind.Folder, folder.Id);
        _search = string.Empty;
        ImGui.CloseCurrentPopup();
    }

    private void AskForNewFolder(Guid? parent)
    {
        _newFolderParent = parent;
        _folderName = string.Empty;
        _openNewFolder = true;
    }

    private void AskToToggle(View view, bool enable)
    {
        var plugins = PluginsIn(view).Where(p => CanToggle(p, enable)).ToList();
        var state = enable ? "on" : "off";
        if (plugins.Count == 0)
        {
            _error = $"No plugins in this folder can be turned {state}.";
            return;
        }

        _error = null;
        var shared = view.Kind == ViewKind.Folder ? plugins.Count(p => _shelf.FoldersOf(p).Exists(f => !_shelf.IsInside(f.Id, view.Folder))) : 0;
        var names = plugins.Take(10).Select(p => $"  {_config.Plugins[p].Name}").ToList();
        if (plugins.Count > names.Count)
            names.Add($"  and {plugins.Count - names.Count} more");
        if (shared > 0)
            names.Add($"\n{shared} of these {(shared == 1 ? "is" : "are")} also in other folders, and will change there too.");
        Ui.Confirm($"Turn {state} {plugins.Count} {(plugins.Count == 1 ? "plugin" : "plugins")}, including any in subfolders?\n\n{string.Join('\n', names)}",
            $"Turn {state}",
            () => plugins.ForEach(p => _toggles.Add(p, enable, false)));
    }

    #endregion

    private bool IsOn(string plugin) => _catalog.Installed.TryGetValue(plugin, out var installed) && installed.Plugin.IsLoaded;

    private bool CanToggle(string plugin, bool enable)
        => _catalog.Installed.TryGetValue(plugin, out var installed)
           && installed.ToggleProblem is null
           && (_toggles.Target(plugin) ?? installed.Plugin.IsLoaded) != enable;

    private void Try(InstalledPlugin installed, Action open)
    {
        try
        {
            _error = null;
            open();
        }
        catch (Exception ex)
        {
            _log.Error(ex, "Could not open a window of {Plugin}", installed.InternalName);
            _error = $"{installed.Plugin.Name} couldn't open its window. See /xllog.";
        }
    }
}
