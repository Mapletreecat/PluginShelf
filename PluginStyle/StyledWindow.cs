#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace PluginStyle;

internal abstract class StyledWindow : Window, IWindow
{
    private const float IconGap = 6f;
    private const float TitleButtonPadding = 6f;

    private static float TitleHeight => Ui.Px(22);

    private readonly StyleFonts _fonts;
    private readonly string _icon;
    private readonly string _title;
    private readonly string _id;
    private readonly bool _canCollapse;
    private bool? _setCollapsed;
    private Theme? _theme;
    private int _frameVars;
    private IDisposable? _textFont;
    private bool _inMenu;

    protected StyledWindow(string title, string id, char icon, Accent accent, StyleFonts fonts, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
        : base($"{title}###{id}", flags | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        _title = title;
        _id = id;
        _icon = icon.ToString();
        _fonts = fonts;
        Accent = accent;
        Ui = new Ui(accent, fonts);

        _canCollapse = (flags & ImGuiWindowFlags.NoCollapse) == 0;
    }

    protected Accent Accent { get; }

    protected Ui Ui { get; }

    protected Vector2? MinimumSize { get; init; }

    bool IWindow.AllowPinning
    {
        get
        {
            BeginMenu();
            return AllowPinning;
        }
        set => AllowPinning = value;
    }

    List<TitleBarButton> IWindow.TitleBarButtons
    {
        get
        {
            if (_inMenu)
            {
                EndMenu();
                DrawCollapseButton();
            }

            return TitleBarButtons;
        }
        set => TitleBarButtons = value;
    }

    protected abstract void DrawContents();

    public override void PreDraw()
    {
        base.PreDraw();
        PopFrame();
        _theme?.Dispose();
        _textFont?.Dispose();
        ApplyScale();
        _textFont = _fonts.PushText();
        _theme = Theme.Push(Accent);

        var spaces = (int)MathF.Ceiling((ImGui.GetFontSize() + ((IconGap - TitleButtonPadding) * Ui.Scale) + Ui.Padding) / ImGui.CalcTextSize(" ").X);
        WindowName = $"{new string(' ', spaces)}{_title}###{_id}";
        PushFrame();

        if (_setCollapsed is { } collapsed)
            ImGui.SetNextWindowCollapsed(collapsed);
        _setCollapsed = null;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(Ui.Padding, 0));
        _frameVars++;
    }

    public sealed override void Draw()
    {
        PopFrame();
        DrawContents();
        DrawResizeCorner();
        Ui.DrawConfirmation();

        PushFrame();
    }

    public override void PostDraw()
    {
        EndMenu();
        DrawIcon();
        PopFrame();
        _theme?.Dispose();
        _theme = null;
        _textFont?.Dispose();
        _textFont = null;
        base.PostDraw();
    }

    private void ApplyScale()
    {
        _fonts.Update();

        var scale = Ui.Scale / ImGuiHelpers.GlobalScale;
        if (MinimumSize is { } minimum)
            SizeConstraints = new WindowSizeConstraints { MinimumSize = minimum * scale, MaximumSize = new Vector2(float.MaxValue) };
    }

    private void BeginMenu()
    {
        if (_inMenu)
            return;

        _inMenu = true;
        PopFrame();
        _textFont?.Dispose();
        _textFont = null;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Rounded(8, 6));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Rounded(5, 2));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Rounded(6, 4));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemInnerSpacing, Rounded(5, 4));
        _frameVars += 4;
    }

    private static Vector2 Rounded(float x, float y)
        => new(MathF.Round(x * StyleFonts.DalamudScale), MathF.Round(y * StyleFonts.DalamudScale));

    private void EndMenu()
    {
        if (!_inMenu)
            return;

        _inMenu = false;
        PopFrame();
        _textFont = _fonts.PushText();
        PushFrame(MenuIconNudge());
    }

    private void PushFrame(Vector2 nudge = default)
    {
        var padding = Ui.Px(TitleButtonPadding);
        var fontSize = ImGui.GetFontSize();
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(padding, MathF.Round((TitleHeight - fontSize) / 2) + nudge.Y));

        var menuOffset = padding + ((_canCollapse ? 2 : 1) * (fontSize + padding));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemInnerSpacing, new Vector2(menuOffset - fontSize - nudge.X, ImGui.GetStyle().ItemInnerSpacing.Y));
        _frameVars += 2;
    }

    private static Vector2 MenuIconNudge()
    {
        var icon = TitleIconSize(FontAwesomeIcon.Bars.ToIconString());
        return (new Vector2(ImGui.GetFontSize()) / 2) - (new Vector2(2.5f, 1f) * ImGuiHelpers.GlobalScale) - (icon / 2);
    }

    private static Vector2 TitleIconSize(string icon)
    {
        var size = ImGui.GetFontSize() * 0.8f;
        ImGui.PushFont(UiBuilder.IconFont);
        var result = ImGui.CalcTextSize(icon) * (size / ImGui.GetFontSize());
        ImGui.PopFont();
        return result;
    }

    private void DrawCollapseButton()
    {
        if (!_canCollapse || IsClickthrough)
            return;

        var window = ImGuiP.GetCurrentWindow();
        var bar = window.TitleBarRect();
        var fontSize = ImGui.GetFontSize();
        var padding = Ui.Px(TitleButtonPadding);
        var center = new Vector2(bar.Max.X - (2 * padding) - (1.5f * fontSize), bar.Min.Y + (TitleHeight / 2));
        var area = new ImRect(center - (new Vector2(fontSize) / 2), center + (new Vector2(fontSize) / 2));

        var draw = window.DrawList;
        ImGui.PushClipRect(window.Pos, window.Pos + window.Size, false);
        var id = ImGui.GetID("###collapse");
        var visible = ImGuiP.ItemAdd(area, id);
        bool hovered = false, held = false;
        if (ImGuiP.ButtonBehavior(area, id, ref hovered, ref held))
            _setCollapsed = !window.Collapsed;
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            ImGuiP.StartMouseMovingWindow(window);

        if (visible)
        {
            if (hovered || held)
                draw.AddCircleFilled(center, (fontSize / 2) + 1, ImGui.GetColorU32(held && hovered ? ImGuiCol.ButtonActive : ImGuiCol.ButtonHovered));

            var icon = (window.Collapsed ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronUp).ToIconString();
            draw.AddText(UiBuilder.IconFont, fontSize * 0.8f, center - (TitleIconSize(icon) / 2), ImGui.GetColorU32(ImGuiCol.Text), icon);
        }

        ImGui.PopClipRect();
    }

    private void PopFrame()
    {
        ImGui.PopStyleVar(_frameVars);
        _frameVars = 0;
    }

    private static void DrawResizeCorner()
    {
        var window = ImGuiP.GetCurrentWindow();
        if ((window.Flags & (ImGuiWindowFlags.NoResize | ImGuiWindowFlags.AlwaysAutoResize)) != 0 || window.DockIsActive)
            return;

        var id = ImGuiP.GetWindowResizeCornerID(window, 0);
        var context = ImGui.GetCurrentContext();
        var color = context.ActiveId == id ? ImGuiCol.ResizeGripActive
            : context.HoveredId == id ? ImGuiCol.ResizeGripHovered
            : ImGuiCol.ResizeGrip;

        var size = Ui.Px(11);
        var rounding = window.WindowRounding;
        var border = window.WindowBorderSize;
        var corner = window.Pos + window.Size;
        var draw = window.DrawList;
        draw.PushClipRect(window.Pos, corner);
        draw.PathLineTo(corner - new Vector2(size, border));
        draw.PathLineTo(corner - new Vector2(border, size));
        draw.PathArcToFast(corner - new Vector2(rounding + border), rounding, 0, 3);
        draw.PathFillConvex(ImGui.GetColorU32(color));
        draw.PopClipRect();
    }

    private void DrawIcon()
    {
        var window = ImGuiP.FindWindowByName(WindowName);
        if (window.IsNull || !window.Active || window.DockIsActive || (window.Flags & ImGuiWindowFlags.NoTitleBar) != 0)
            return;

        using var font = _fonts.PushIcons();
        if (font is null)
            return;

        var height = TitleHeight;

        var size = ImGui.CalcTextSize(_icon);
        var position = window.Pos + new Vector2(Ui.Padding, (height - size.Y) / 2);
        var draw = window.DrawList;
        draw.PushClipRect(window.Pos, window.Pos + new Vector2(window.Size.X, height));
        draw.AddText(position, ImGui.GetColorU32(Accent.Color), _icon);
        draw.PopClipRect();
    }
}
