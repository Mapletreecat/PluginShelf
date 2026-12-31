#nullable enable
using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PluginStyle;

internal sealed class Theme : IDisposable
{
    private int _colors;
    private int _vars;
    private ImGuiDir _collapseButton;

    private Theme()
    {
    }

    public static Theme Push(Accent accent)
    {
        var theme = new Theme();
        theme.PushColors(accent);
        theme.PushVars();

        var style = ImGui.GetStyle();
        theme._collapseButton = style.WindowMenuButtonPosition;
        style.WindowMenuButtonPosition = ImGuiDir.None;
        return theme;
    }

    public void Dispose()
    {
        var style = ImGui.GetStyle();
        style.WindowMenuButtonPosition = _collapseButton;
        ImGui.PopStyleVar(_vars);
        ImGui.PopStyleColor(_colors);
        _vars = _colors = 0;
    }

    private void PushColors(Accent accent)
    {
        Color(ImGuiCol.Text, Palette.Text);
        Color(ImGuiCol.TextDisabled, Palette.TextMuted);
        Color(ImGuiCol.TextSelectedBg, accent.Tint(0.35f));

        Color(ImGuiCol.WindowBg, Palette.Window);
        Color(ImGuiCol.ChildBg, Vector4.Zero);
        Color(ImGuiCol.PopupBg, Palette.Popup);
        Color(ImGuiCol.Border, Palette.Border);
        Color(ImGuiCol.TitleBg, Palette.TitleBar);
        Color(ImGuiCol.TitleBgActive, Palette.TitleBar);
        Color(ImGuiCol.TitleBgCollapsed, Palette.TitleBar);
        Color(ImGuiCol.MenuBarBg, Palette.TitleBar);

        Color(ImGuiCol.FrameBg, Palette.Field);
        Color(ImGuiCol.FrameBgHovered, Palette.FieldHovered);
        Color(ImGuiCol.FrameBgActive, Palette.FieldActive);
        Color(ImGuiCol.CheckMark, accent.Color);
        Color(ImGuiCol.SliderGrab, accent.Color);
        Color(ImGuiCol.SliderGrabActive, accent.Hovered);

        Color(ImGuiCol.Button, Vector4.Zero);
        Color(ImGuiCol.ButtonHovered, Palette.Hovered);
        Color(ImGuiCol.ButtonActive, Palette.Pressed);

        Color(ImGuiCol.Header, accent.Tint(0.20f));
        Color(ImGuiCol.HeaderHovered, accent.Tint(0.30f));
        Color(ImGuiCol.HeaderActive, accent.Tint(0.40f));

        Color(ImGuiCol.Tab, Vector4.Zero);
        Color(ImGuiCol.TabHovered, accent.Tint(0.30f));
        Color(ImGuiCol.TabActive, accent.Tint(0.25f));
        Color(ImGuiCol.TabUnfocused, Vector4.Zero);
        Color(ImGuiCol.TabUnfocusedActive, accent.Tint(0.25f));

        Color(ImGuiCol.Separator, Palette.Border);
        Color(ImGuiCol.SeparatorHovered, accent.Tint(0.60f));
        Color(ImGuiCol.SeparatorActive, accent.Color);
        Color(ImGuiCol.ResizeGrip, Palette.GripHovered);
        Color(ImGuiCol.ResizeGripHovered, accent.Tint(0.60f));
        Color(ImGuiCol.ResizeGripActive, accent.Color);

        Color(ImGuiCol.ScrollbarBg, Vector4.Zero);
        Color(ImGuiCol.ScrollbarGrab, Palette.Grip);
        Color(ImGuiCol.ScrollbarGrabHovered, Palette.GripHovered);
        Color(ImGuiCol.ScrollbarGrabActive, Palette.GripHovered);

        Color(ImGuiCol.TableHeaderBg, Palette.TitleBar);
        Color(ImGuiCol.TableBorderStrong, Palette.Border);
        Color(ImGuiCol.TableBorderLight, Palette.Border);
        Color(ImGuiCol.TableRowBg, Vector4.Zero);
        Color(ImGuiCol.TableRowBgAlt, Palette.RowAlternate);

        Color(ImGuiCol.DragDropTarget, accent.Color);
        Color(ImGuiCol.NavHighlight, accent.Color);
    }

    private void PushVars()
    {
        Var(ImGuiStyleVar.WindowPadding, Ui.Px(8, 8));
        Var(ImGuiStyleVar.FramePadding, Ui.Px(7, 3));
        Var(ImGuiStyleVar.ItemSpacing, Ui.Px(6, 5));
        Var(ImGuiStyleVar.ItemInnerSpacing, Ui.Px(5, 4));
        Var(ImGuiStyleVar.CellPadding, Ui.Px(6, 4));

        Var(ImGuiStyleVar.WindowTitleAlign, new Vector2(0f, 0.5f));

        Var(ImGuiStyleVar.ScrollbarSize, Ui.Px(9));
        Var(ImGuiStyleVar.WindowRounding, Ui.Px(6));
        Var(ImGuiStyleVar.ChildRounding, Ui.Px(4));
        Var(ImGuiStyleVar.PopupRounding, Ui.Px(6));
        Var(ImGuiStyleVar.FrameRounding, Ui.Px(4));
        Var(ImGuiStyleVar.GrabRounding, Ui.Px(4));
        Var(ImGuiStyleVar.TabRounding, Ui.Px(4));
        Var(ImGuiStyleVar.ScrollbarRounding, Ui.Px(4));

        Var(ImGuiStyleVar.WindowBorderSize, 1f);
        Var(ImGuiStyleVar.PopupBorderSize, 1f);
        Var(ImGuiStyleVar.FrameBorderSize, 0f);
    }

    private void Color(ImGuiCol color, Vector4 value)
    {
        ImGui.PushStyleColor(color, value);
        _colors++;
    }

    private void Var(ImGuiStyleVar var, Vector2 value)
    {
        ImGui.PushStyleVar(var, value);
        _vars++;
    }

    private void Var(ImGuiStyleVar var, float value)
    {
        ImGui.PushStyleVar(var, value);
        _vars++;
    }
}
