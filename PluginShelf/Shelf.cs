using System;
using System.Collections.Generic;
using System.Linq;

namespace PluginShelf;

public sealed class Shelf
{
    private readonly Configuration _config;

    public Shelf(Configuration config)
    {
        _config = config;
        foreach (var entry in config.Plugins.Values)
        {
            if (entry.FolderId is not { } old)
                continue;

            entry.Folders.TryAdd(old, entry.Order);
            entry.FolderId = null;
            entry.Order = int.MaxValue;
            Dirty = true;
        }
    }

    public bool Dirty { get; set; }

    public ShelfFolder? Find(Guid? id) => id is null ? null : _config.Folders.Find(f => f.Id == id);

    public IEnumerable<ShelfFolder> Children(Guid? parent)
        => _config.Folders
            .Where(f => (Find(f.ParentId) is null ? null : f.ParentId) == parent)
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase);

    public List<ShelfFolder> FoldersOf(string plugin)
        => _config.Plugins.TryGetValue(plugin, out var entry) && entry.Folders.Count > 0
            ? _config.Folders.Where(f => entry.Folders.ContainsKey(f.Id)).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList()
            : [];

    public bool IsUnsorted(string plugin) => FoldersOf(plugin).Count == 0;

    public bool IsUnder(string plugin, Guid folder) => FoldersOf(plugin).Exists(f => IsInside(f.Id, folder));

    public Guid? ListedFrom(string plugin, Guid? viewed)
    {
        if (viewed is not { } folder)
            return null;

        var under = FoldersOf(plugin).Where(f => IsInside(f.Id, folder)).ToList();
        return (under.Find(f => f.Id == folder) ?? under.FirstOrDefault())?.Id;
    }

    public bool IsInside(Guid? folder, Guid ancestor)
    {
        for (var steps = 0; folder is not null && steps <= _config.Folders.Count; steps++)
        {
            if (folder == ancestor)
                return true;
            folder = Find(folder)?.ParentId;
        }

        return false;
    }

    public void Observe(string plugin, string name)
    {
        if (!_config.Plugins.TryGetValue(plugin, out var entry))
            _config.Plugins[plugin] = entry = new ShelfEntry();
        else if (entry.Name == name)
            return;

        entry.Name = name;
        Dirty = true;
    }

    public void Forget(string plugin) => Dirty |= _config.Plugins.Remove(plugin);

    public ShelfFolder AddFolder(string name, Guid? parent)
    {
        var folder = new ShelfFolder { Name = name.Trim(), ParentId = Find(parent)?.Id };
        if (Find(parent) is { } parentFolder)
        {
            parentFolder.Collapsed = false;
            folder.Color = parentFolder.Color;
        }

        _config.Folders.Add(folder);
        Dirty = true;
        return folder;
    }

    public void DeleteFolder(Guid id)
    {
        if (Find(id) is not { } folder)
            return;

        var parent = Find(folder.ParentId)?.Id;
        foreach (var child in _config.Folders.Where(f => f.ParentId == id))
            child.ParentId = parent;
        foreach (var entry in _config.Plugins.Values)
        {
            if (entry.Folders.Remove(id) && parent is { } up)
                entry.Folders.TryAdd(up, int.MaxValue);
        }

        _config.Folders.Remove(folder);
        Dirty = true;
    }

    public bool MoveFolder(Guid id, Guid? parent)
    {
        if (Find(id) is not { } folder || IsInside(parent, id) || folder.ParentId == parent)
            return false;

        folder.ParentId = parent;
        Dirty = true;
        return true;
    }

    public void AddToFolder(IEnumerable<string> plugins, Guid folder)
    {
        if (Find(folder) is null)
            return;

        foreach (var plugin in plugins)
            Dirty |= _config.Plugins.TryGetValue(plugin, out var entry) && entry.Folders.TryAdd(folder, int.MaxValue);
    }

    public void RemoveFromFolder(IEnumerable<string> plugins, Guid folder)
    {
        foreach (var plugin in plugins)
            Dirty |= _config.Plugins.TryGetValue(plugin, out var entry) && entry.Folders.Remove(folder);
    }

    public void RemoveFromAllFolders(IEnumerable<string> plugins)
    {
        foreach (var plugin in plugins)
        {
            if (!_config.Plugins.TryGetValue(plugin, out var entry) || entry.Folders.Count == 0)
                continue;

            entry.Folders.Clear();
            Dirty = true;
        }
    }

    public void MovePlugins(IReadOnlyCollection<string> plugins, Guid viewed, Guid target)
    {
        if (Find(target) is null)
            return;

        foreach (var plugin in plugins)
        {
            var under = FoldersOf(plugin).Where(f => IsInside(f.Id, viewed)).ToList();
            var from = under.Count == 1 ? under[0].Id : under.Find(f => f.Id == viewed)?.Id;
            AddToFolder([plugin], target);
            if (from is { } source && source != target)
                RemoveFromFolder([plugin], source);
        }
    }

    public void SetFavourite(IEnumerable<string> plugins, bool favourite)
    {
        foreach (var plugin in plugins)
        {
            if (_config.Plugins.TryGetValue(plugin, out var entry) && entry.Favourite != favourite)
            {
                entry.Favourite = favourite;
                Dirty = true;
            }
        }
    }

    public void Place(IReadOnlyCollection<string> plugins, string target, bool below, Guid? viewed)
    {
        if (!_config.Plugins.ContainsKey(target) || plugins.Contains(target))
            return;

        var moving = Sort(plugins.Where(_config.Plugins.ContainsKey), viewed).ToList();
        var folder = ListedFrom(target, viewed);
        if (viewed is { } open && folder is { } destination)
            MovePlugins(moving, open, destination);

        var members = _config.Plugins.Keys.Where(p => folder is { } id ? _config.Plugins[p].Folders.ContainsKey(id) : IsUnsorted(p));
        var order = Sort(members.Where(p => !moving.Contains(p)), folder).ToList();
        order.InsertRange(order.IndexOf(target) + (below ? 1 : 0), moving);

        for (var i = 0; i < order.Count; i++)
        {
            var entry = _config.Plugins[order[i]];
            if (folder is { } id)
                entry.Folders[id] = i;
            else
                entry.Order = i;
        }

        Dirty = true;
    }

    public bool HasCustomOrder(Guid? folder)
        => folder is { } id
            ? _config.Plugins.Values.Any(e => e.Folders.TryGetValue(id, out var order) && order != int.MaxValue)
            : _config.Plugins.Any(p => p.Value.Order != int.MaxValue && IsUnsorted(p.Key));

    public void ResetOrder(Guid? folder)
    {
        foreach (var (plugin, entry) in _config.Plugins)
        {
            if (folder is { } id)
            {
                if (entry.Folders.ContainsKey(id))
                    entry.Folders[id] = int.MaxValue;
            }
            else if (IsUnsorted(plugin))
            {
                entry.Order = int.MaxValue;
            }
        }

        Dirty = true;
    }

    public IEnumerable<string> Sort(IEnumerable<string> plugins, Guid? viewed)
        => plugins
            .Select(p => (Plugin: p, Folder: ListedFrom(p, viewed)))
            .OrderBy(p => p.Folder != viewed)
            .ThenBy(p => Find(p.Folder)?.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Folder)
            .ThenBy(p => p.Folder is { } id ? _config.Plugins[p.Plugin].Folders[id] : _config.Plugins[p.Plugin].Order)
            .ThenBy(p => _config.Plugins[p.Plugin].Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => p.Plugin);
}
