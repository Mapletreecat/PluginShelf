#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace PluginStyle;

internal sealed class Ui(Accent accent, StyleFonts fonts)
{
    private const string ConfirmPopup = "Are you sure?##PluginStyleConfirm";

    private readonly Motion _motion = new();
    private readonly Dictionary<uint, float> _heights = [];

    private (string Text, string Button, Action Action)? _confirmation;
    private bool _openConfirmation;
    private float? _draggedSize;

    public static float Scale => StyleFonts.Scale;

    public static float Px(float size) => MathF.Round(size * Scale);

    public static Vector2 Px(float x, float y) => new(Px(x), Px(y));

    public static float BarHeight => Px(32);

    public static float Padding => Px(10);

    #region Bars

    public int Tabs(int selected, params ReadOnlySpan<(char Icon, string Label, int? Count)> tabs)
    {
        using var group = ImRaii.PushId("tabs");
        var strip = Strip(lineAbove: false);
        var draw = ImGui.GetWindowDrawList();
        var gap = Px(6);
        var padding = Px(9);
        var x = strip.Min.X + MathF.Round(Padding / 2);
        var (lineX, lineWidth) = (x, 0f);

        for (var i = 0; i < tabs.Length; i++)
        {
            using var id = ImRaii.PushId(i);
            var (icon, label, count) = tabs[i];
            var number = count?.ToString() ?? string.Empty;
            var iconWidth = ImGui.GetFontSize();
            var labelWidth = ImGui.CalcTextSize(label).X;
            float numberWidth = 0;
            if (count is not null)
            {
                using (fonts.PushSmall())
                    numberWidth = ImGui.CalcTextSize(number).X + gap;
            }

            var width = (padding * 2) + iconWidth + gap + labelWidth + numberWidth;
            ImGui.SetCursorScreenPos(new Vector2(x, strip.Min.Y));
            if (ImGui.InvisibleButton("tab", new Vector2(width, BarHeight)))
                selected = i;

            var hover = _motion.Get(ImGui.GetID("hover"), ImGui.IsItemHovered());
            var active = _motion.Get(ImGui.GetID("active"), i == selected);
            var color = Motion.Mix(Motion.Mix(Palette.TextMuted, Palette.Text, hover), accent.Color, active);
            var textY = strip.Min.Y + ((BarHeight - ImGui.GetTextLineHeight()) / 2);
            DrawIcon(draw, icon, new Vector2(x + padding, strip.Min.Y), new Vector2(iconWidth, BarHeight), color);
            draw.AddText(new Vector2(x + padding + iconWidth + gap, textY), ImGui.GetColorU32(color), label);
            if (count is not null)
            {
                using (fonts.PushSmall())
                {
                    var numberY = strip.Min.Y + ((BarHeight - ImGui.GetTextLineHeight()) / 2);
                    draw.AddText(new Vector2(x + padding + iconWidth + (gap * 2) + labelWidth, numberY), ImGui.GetColorU32(Palette.TextMuted), number);
                }
            }

            if (i == selected)
                (lineX, lineWidth) = (x, width);
            x += width;
        }

        var left = strip.Min.X + _motion.Follow(ImGui.GetID("lineX"), lineX - strip.Min.X);
        var right = left + _motion.Follow(ImGui.GetID("lineWidth"), lineWidth);
        draw.AddRectFilled(new Vector2(left, strip.Max.Y - Px(2)), new Vector2(right, strip.Max.Y), ImGui.GetColorU32(accent.Color));

        ImGui.SetCursorScreenPos(new Vector2(strip.Min.X + Padding, strip.Max.Y));
        return selected;
    }

    public int SideTabs(int selected, params ReadOnlySpan<(char Icon, string Label, int? Count)> tabs)
    {
        using var group = ImRaii.PushId("sideTabs");
        var window = ImGui.GetWindowPos();
        var min = new Vector2(window.X + 1, ImGui.GetCursorScreenPos().Y);
        var max = new Vector2(min.X + Px(142), window.Y + ImGui.GetWindowSize().Y - BarHeight);
        var size = new Vector2(max.X - min.X - 1, BarHeight);
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, max);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(Palette.Bar));
        draw.AddLine(new Vector2(max.X - 1, min.Y), new Vector2(max.X - 1, max.Y), ImGui.GetColorU32(Palette.Outline));

        float lineY = 0;
        for (var i = 0; i < tabs.Length; i++)
        {
            using var id = ImRaii.PushId(i);
            var (icon, label, count) = tabs[i];

            var y = i * BarHeight;
            if (i == tabs.Length - 1)
                y = Math.Max(y, max.Y - min.Y - BarHeight);

            var start = min + new Vector2(0, y);
            ImGui.SetCursorScreenPos(start);
            if (ImGui.InvisibleButton("tab", size))
                selected = i;

            SideRow(start, size, icon, null, label, count, i == selected);
            if (i == selected)
                lineY = y;
        }

        var top = min.Y + _motion.Follow(ImGui.GetID("line"), lineY);
        draw.AddRectFilled(new Vector2(min.X, top), new Vector2(min.X + Px(2), top + BarHeight), ImGui.GetColorU32(accent.Color));
        draw.PopClipRect();

        ImGui.SetCursorScreenPos(new Vector2(max.X + Padding, min.Y));
        return selected;
    }

    public void SideRow(Vector2 start, Vector2 size, char icon, Vector4? iconColor, string label, int? count, bool selected, float indent = 0, float trailing = 0)
    {
        var draw = ImGui.GetWindowDrawList();
        var hover = _motion.Get(ImGui.GetID("hover"), ImGui.IsItemHovered());
        var active = _motion.Get(ImGui.GetID("active"), selected);
        draw.AddRectFilled(start, start + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.045f * hover * (1f - active))));
        draw.AddRectFilled(start, start + size, ImGui.GetColorU32(accent.Tint(0.15f * active)));

        var color = Motion.Mix(Motion.Mix(Palette.TextMuted, Palette.Text, hover), accent.Color, active);
        var iconWidth = ImGui.GetFontSize();
        var x = start.X + Padding - 1 + indent;
        DrawIcon(draw, icon, new Vector2(x, start.Y), new Vector2(iconWidth, size.Y), iconColor ?? color);
        x += iconWidth + Px(6);

        var labelEnd = start.X + size.X + 1 - Padding;
        if (count is not null)
        {
            using var small = fonts.PushSmall();
            var number = count.Value.ToString();
            var numberSize = ImGui.CalcTextSize(number);
            labelEnd -= numberSize.X;
            draw.AddText(new Vector2(labelEnd, start.Y + ((size.Y - numberSize.Y) / 2)), ImGui.GetColorU32(Palette.TextMuted), number);
            labelEnd -= Px(6);
        }

        var text = Shorten(label, labelEnd - trailing - x);
        draw.AddText(new Vector2(x, start.Y + ((size.Y - ImGui.GetTextLineHeight()) / 2)), ImGui.GetColorU32(color), text);
        if (text != label)
            Tooltip(label);
    }

    public bool SidePanel(string id, ref float width, float contentWidth, Action draw)
    {
        const float minWidth = 130;
        var window = ImGui.GetWindowPos();
        var maxWidth = Math.Max(minWidth, (ImGui.GetWindowSize().X / Scale) - contentWidth);
        var min = new Vector2(window.X + 1, ImGui.GetCursorScreenPos().Y);
        var max = new Vector2(min.X + MathF.Round(Math.Clamp(width, minWidth, maxWidth) * Scale), window.Y + ImGui.GetWindowSize().Y - BarHeight);

        var list = ImGui.GetWindowDrawList();
        list.PushClipRect(min, max);
        list.AddRectFilled(min, max, ImGui.GetColorU32(Palette.Bar));
        list.PopClipRect();

        ImGui.SetCursorScreenPos(min);
        ImGui.PushClipRect(min, max, false);
        using (var child = ImRaii.Child(id, new Vector2(max.X - min.X - 1, Math.Max(1, max.Y - min.Y))))
        {
            if (child)
                draw();
        }

        ImGui.PopClipRect();

        ImGui.SetCursorScreenPos(new Vector2(max.X - 1, min.Y));
        ImGui.InvisibleButton($"{id}edge", new Vector2(Px(6), Math.Max(1, max.Y - min.Y)));
        var dragging = ImGui.IsItemActive();
        var ended = ImGui.IsItemDeactivated();
        if (dragging || ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        if (dragging && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0))
            width = Math.Clamp((ImGui.GetMousePos().X - min.X) / Scale, minWidth, maxWidth);
        var glow = _motion.Get(ImGui.GetID($"{id}edgeGlow"), dragging || ImGui.IsItemHovered());
        list.AddLine(new Vector2(max.X - 1, min.Y), new Vector2(max.X - 1, max.Y), ImGui.GetColorU32(Motion.Mix(Palette.Outline, Palette.OutlineHovered, glow)));

        ImGui.SetCursorScreenPos(new Vector2(max.X + Padding, min.Y));
        return ended;
    }

    public static ImRaii.ChildDisposable Content(string id)
    {
        var child = ImRaii.Child(id, new Vector2(0, ImGui.GetContentRegionAvail().Y - BarHeight));
        if (child)
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + Px(7));
        return child;
    }

    public static void Toolbar(Action draw)
    {
        var strip = Strip(lineAbove: false);
        ImGui.SetCursorScreenPos(new Vector2(strip.Min.X + Padding - 1, strip.Min.Y + MathF.Round((BarHeight - ImGui.GetFrameHeight()) / 2)));
        draw();
        ImGui.SetCursorScreenPos(new Vector2(strip.Min.X, strip.Max.Y));
    }

    public static void BeginStatusBar()
    {
        var window = ImGui.GetWindowPos();
        ImGui.SetCursorScreenPos(new Vector2(window.X, window.Y + ImGui.GetWindowSize().Y - BarHeight));
        var strip = Strip(lineAbove: true);
        ImGui.SetCursorScreenPos(new Vector2(strip.Min.X + Padding, strip.Min.Y + MathF.Round((BarHeight - ImGui.GetFrameHeight()) / 2)));
    }

    private static (Vector2 Min, Vector2 Max) Strip(bool lineAbove)
    {
        var min = new Vector2(ImGui.GetWindowPos().X + 1, ImGui.GetCursorScreenPos().Y);
        var max = min + new Vector2(ImGui.GetWindowSize().X - 2, lineAbove ? BarHeight - 1 : BarHeight);
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, max);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(Palette.Bar), lineAbove ? ImGui.GetStyle().WindowRounding : 0, ImDrawFlags.RoundCornersBottom);
        var y = lineAbove ? min.Y : max.Y - 1;
        draw.AddLine(new Vector2(min.X, y), new Vector2(max.X, y), ImGui.GetColorU32(Palette.Outline));
        draw.PopClipRect();
        return (min, max);
    }

    #endregion

    #region Rows

    public static float RowPadding(bool compact = false) => Px(compact ? 3 : 6);

    public float RowHeight(bool compact = false)
    {
        var inner = ImGui.GetTextLineHeight();
        if (compact)
            return Math.Max(inner, ImGui.GetFrameHeight()) + (RowPadding(true) * 2);

        using (fonts.PushSmall())
            inner += Px(2) + ImGui.GetTextLineHeight();
        return inner + (RowPadding() * 2);
    }

    public bool Row(
        string id,
        string title,
        string detail,
        float reserved,
        bool dimmed = false,
        bool clickable = true,
        float leading = 0,
        bool selected = false,
        bool compact = false,
        Vector4? detailColor = null,
        (char Icon, Vector4 Color)? mark = null)
    {
        var start = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, RowHeight(compact));
        var end = start + size;

        var clicked = ImGui.InvisibleButton(id, size, (ImGuiButtonFlags)ImGuiButtonFlagsPrivate.AllowItemOverlap) && clickable;
        ImGui.SetItemAllowOverlap();
        if (!ImGui.IsItemVisible())
            return clicked;

        var draw = ImGui.GetWindowDrawList();
        var rounding = ImGui.GetStyle().FrameRounding;
        var chosen = _motion.Get(ImGui.GetID($"{id}selected"), selected);
        if (chosen > 0)
            draw.AddRectFilled(start, end, ImGui.GetColorU32(accent.Tint(0.15f * chosen)), rounding);
        var glow = _motion.Get(ImGui.GetID($"{id}hover"), ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(start, end));
        if (glow > 0)
            draw.AddRectFilled(start, end, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.045f * glow)), rounding);

        var pad = RowPadding(compact);
        var line = ImGui.GetTextLineHeight();
        var text = start + new Vector2(pad + leading, compact ? (size.Y - line) / 2 : pad);
        var textWidth = size.X - reserved - (pad * 2) - leading;
        var markWidth = mark is null ? 0 : ImGui.GetFontSize() + Px(5);
        var shortTitle = Shorten(title, textWidth - markWidth);
        var titleWidth = ImGui.CalcTextSize(shortTitle).X;
        draw.AddText(text, ImGui.GetColorU32(dimmed ? Palette.TextMuted : Palette.Text), shortTitle);
        if (mark is { } drawn)
            DrawIcon(draw, drawn.Icon, text + new Vector2(titleWidth + Px(5), 0), new Vector2(ImGui.GetFontSize(), line), drawn.Color);

        using (fonts.PushSmall())
        {
            var offset = compact
                ? new Vector2(titleWidth + markWidth + Px(10), (line - ImGui.GetTextLineHeight()) / 2)
                : new Vector2(0, line + Px(2));
            if (textWidth - offset.X > Px(20))
                draw.AddText(text + offset, ImGui.GetColorU32(detailColor ?? Palette.TextMuted), Shorten(detail, textWidth - offset.X));
        }

        return clicked;
    }

    public static void RowButtons(float width, Action draw)
    {
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var next = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(new Vector2(max.X - width - Px(6), min.Y + MathF.Round((max.Y - min.Y - ImGui.GetFrameHeight()) / 2)));
        draw();
        ImGui.SetCursorScreenPos(next);
    }

    public void Collapsible(string id, bool open, Action draw)
    {
        var key = ImGui.GetID(id);
        var amount = _motion.Get(key, open, 0.16f);
        if (amount <= 0)
            return;

        var height = Math.Max(1, MathF.Round(_heights.GetValueOrDefault(key) * amount));
        using var alpha = ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * amount);
        using var child = ImRaii.Child(id, new Vector2(Px(-6), height), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);

        if (!child)
            return;

        ImGui.Indent(Px(6));
        draw();
        ImGui.Unindent(Px(6));
        _heights[key] = ImGui.GetCursorPosY() + Px(3);
    }

    #endregion

    #region Controls

    public void Heading(string text, string? detail = null)
    {
        ImGui.AlignTextToFramePadding();
        using (ImRaii.PushColor(ImGuiCol.Text, accent.Color))
            ImGui.TextUnformatted(text);

        if (detail is null)
            return;

        ImGui.SameLine();
        SmallText(detail);
    }

    public void SmallText(string text, Vector4? color = null)
    {
        var height = ImGui.GetFrameHeight();
        var start = ImGui.GetCursorScreenPos();
        using var font = fonts.PushSmall();
        var size = ImGui.CalcTextSize(text);
        ImGui.Dummy(new Vector2(size.X, height));
        ImGui.GetWindowDrawList().AddText(start + new Vector2(0, (height - size.Y) / 2), ImGui.GetColorU32(color ?? Palette.TextMuted), text);
    }

    public bool PrimaryButton(string label)
    {
        var fill = Motion.Mix(accent.Color, accent.Hovered, Hover(label));
        using var color = ImRaii.PushColor(ImGuiCol.Button, fill)
            .Push(ImGuiCol.ButtonHovered, fill)
            .Push(ImGuiCol.ButtonActive, accent.Active)
            .Push(ImGuiCol.Text, accent.OnAccent);
        var clicked = ImGui.Button(label);
        SetHover(label);
        return clicked;
    }

    public bool Button(string label, float width = 0)
    {
        var hover = Hover(label);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.FrameBorderSize, 1f);
        using var color = ImRaii.PushColor(ImGuiCol.Border, Motion.Mix(Palette.Outline, Palette.OutlineHovered, hover))
            .Push(ImGuiCol.Button, Palette.Hovered with { W = hover })
            .Push(ImGuiCol.ButtonHovered, Palette.Hovered with { W = hover });
        var clicked = ImGui.Button(label, new Vector2(width, 0));
        SetHover(label);
        return clicked;
    }

    public bool IconButton(string id, char icon, string tooltip, bool active = false)
    {
        var size = new Vector2(ImGui.GetFrameHeight());
        var start = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, size);
        var hover = _motion.Get(ImGui.GetID($"{id}hover"), ImGui.IsItemHovered());
        var on = _motion.Get(ImGui.GetID($"{id}active"), active);

        var draw = ImGui.GetWindowDrawList();
        if (hover > 0)
            draw.AddRectFilled(start, start + size, ImGui.GetColorU32(Palette.Hovered with { W = hover }), ImGui.GetStyle().FrameRounding);
        DrawIcon(draw, icon, start, size, Motion.Mix(Motion.Mix(Palette.TextMuted, Palette.Text, hover), accent.Color, on));

        Tooltip(tooltip);
        return clicked;
    }

    public bool Switch(string id, ref bool on)
    {
        var size = new Vector2(SwitchWidth, ImGui.GetFrameHeight());
        var start = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, size);
        if (clicked)
            on = !on;

        var hover = _motion.Get(ImGui.GetID($"{id}hover"), ImGui.IsItemHovered());
        var amount = _motion.Get(ImGui.GetID($"{id}on"), on, 0.15f);
        var height = MathF.Round(SwitchWidth * 0.54f);
        var top = start + new Vector2(0, MathF.Round((size.Y - height) / 2));
        var radius = height / 2;
        var track = Motion.Mix(Motion.Mix(Palette.Grip, Palette.GripHovered, hover), Motion.Mix(accent.Color, accent.Hovered, hover), amount);
        var knob = top + new Vector2(radius + ((size.X - height) * amount), radius);

        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(top, top + new Vector2(size.X, height), ImGui.GetColorU32(track), radius);
        draw.AddCircleFilled(knob, radius * 0.72f, ImGui.GetColorU32(Motion.Mix(Palette.Text, accent.OnAccent, amount)));
        return clicked;
    }

    public static float SwitchWidth => Px(32);

    public CompactScope Compact()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Px(6, 4));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Px(6, 2));
        return new CompactScope(2);
    }

    public readonly ref struct CompactScope(int vars)
    {
        public void Dispose() => ImGui.PopStyleVar(vars);
    }

    public readonly ref struct ComboScope(ImRaii.ComboDisposable combo, CompactScope compact)
    {
        private readonly ImRaii.ComboDisposable _combo = combo;
        private readonly CompactScope _compact = compact;

        public static implicit operator bool(ComboScope scope) => scope._combo;

        public void Dispose()
        {
            _compact.Dispose();
            _combo.Dispose();
        }
    }

    public ComboScope Combo(string id, string value, ImGuiComboFlags flags = ImGuiComboFlags.None)
    {
        var width = ImGui.CalcItemWidth();
        var start = ImGui.GetCursorScreenPos();
        var hover = Hover(id);
        var iconWidth = ImGui.GetFontSize();
        var text = Shorten(value, width - iconWidth - (ImGui.GetStyle().FramePadding.X * 2));
        ImRaii.ComboDisposable combo;
        using (ImRaii.PushStyle(ImGuiStyleVar.FrameBorderSize, 1f))
        using (ImRaii.PushColor(ImGuiCol.Border, Motion.Mix(Palette.Outline, Palette.OutlineHovered, hover))
                   .Push(ImGuiCol.FrameBg, Palette.Hovered with { W = hover })
                   .Push(ImGuiCol.FrameBgHovered, Palette.Hovered with { W = hover }))
        {
            combo = ImRaii.Combo(id, text, flags | ImGuiComboFlags.NoArrowButton);
        }

        if (combo)
            return new ComboScope(combo, Compact());

        SetHover(id);
        var position = new Vector2(start.X + width - iconWidth - Px(4), start.Y);
        DrawIcon(ImGui.GetWindowDrawList(), Icon.ChevronDown, position, new Vector2(iconWidth, ImGui.GetFrameHeight()), Palette.TextMuted);
        return new ComboScope(combo, default);
    }

    public void ContextMenu(string id, Action draw)
    {
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Px(6, 5))
            .Push(ImGuiStyleVar.ItemSpacing, Px(6, 3))
            .Push(ImGuiStyleVar.FramePadding, Px(5, 1));
        using var popup = ImRaii.ContextPopupItem(id);
        if (!popup)
            return;

        draw();
    }

    public void Popup(string id, Action draw)
    {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Px(7, 6));
        using var popup = ImRaii.Popup(id);
        if (!popup)
            return;

        using var compact = Compact();
        draw();
    }

    public bool SizeSlider(string id, ref float? size)
    {
        var changed = false;
        var percent = (int)MathF.Round((_draggedSize ?? size ?? StyleFonts.DalamudScale) * 100);
        ImGui.SetNextItemWidth(Px(120));
        if (ImGui.SliderInt(id, ref percent, 75, 300, size is null && _draggedSize is null ? "%d%% (Dalamud)" : "%d%%", ImGuiSliderFlags.AlwaysClamp))
            _draggedSize = MathF.Round(percent / 5f) * 5 / 100;

        if (ImGui.IsItemDeactivatedAfterEdit() && _draggedSize is { } dragged)
        {
            changed = size != dragged;
            size = dragged;
        }

        if (!ImGui.IsItemActive())
            _draggedSize = null;
        Tooltip("Makes text and controls in this window larger or smaller, instead of following Dalamud's settings. The window keeps its size.");

        ImGui.SameLine();
        var following = size is null;
        using (ImRaii.Disabled(following))
        {
            if (Button("Reset"))
            {
                size = null;
                changed = true;
            }
        }

        Tooltip(following ? "Already follows Dalamud's UI scale and font size." : "Follows Dalamud's UI scale and font size again.");
        if (changed)
            fonts.SetSize(size);
        return changed;
    }

    public void Label(string text, float width)
    {
        var start = ImGui.GetCursorPosX();
        SmallText(text);
        ImGui.SameLine();
        ImGui.SetCursorPosX(start + Px(width));
    }

    public static void StatusDot(Vector4 color, bool pulse)
    {
        var height = ImGui.GetFrameHeight();
        var radius = Px(3.5f);
        var center = ImGui.GetCursorScreenPos() + new Vector2(radius, height / 2);
        ImGui.Dummy(new Vector2(radius * 2, height));

        var draw = ImGui.GetWindowDrawList();
        if (pulse)
        {
            var phase = (float)(ImGui.GetTime() % 1.6 / 1.6);
            draw.AddCircleFilled(center, radius * (1f + (1.2f * phase)), ImGui.GetColorU32(color with { W = 0.35f * (1f - phase) }));
        }

        draw.AddCircleFilled(center, radius, ImGui.GetColorU32(color));
    }

    #endregion

    #region Text

    public void Hint(string text) => Wrapped(text, Palette.TextMuted);

    public void Error(string text) => Wrapped(text, Palette.Error);

    public void Warning(string text) => Wrapped(text, Palette.Warning);

    public void Success(string text) => Wrapped(text, Palette.Success);

    public void Tooltip(string text)
    {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            return;

        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Px(8, 6));
        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(ImGui.GetFontSize() * 25);
        ImGui.TextUnformatted(text);
    }

    public static float ButtonWidth(string label) => ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2);

    public static string Shorten(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width)
            return text;

        var length = text.Length;
        while (length > 0 && ImGui.CalcTextSize($"{text[..length].TrimEnd()}...").X > width)
            length--;
        return $"{text[..length].TrimEnd()}...";
    }

    private void Wrapped(string text, Vector4 color)
    {
        using var font = fonts.PushSmall();
        using var textColor = ImRaii.PushColor(ImGuiCol.Text, color);
        using var wrap = ImRaii.TextWrapPos(0f);
        ImGui.TextUnformatted(text);
    }

    #endregion

    #region Confirmation

    public void Confirm(string text, string button, Action action)
    {
        _confirmation = (text, button, action);
        _openConfirmation = true;
    }

    public void DrawConfirmation()
    {
        if (_openConfirmation)
        {
            _openConfirmation = false;
            ImGui.OpenPopup(ConfirmPopup);
        }

        Action? confirmed = null;
        ImGui.SetNextWindowPos(ImGui.GetWindowPos() + (ImGui.GetWindowSize() / 2), ImGuiCond.Appearing, new Vector2(0.5f));
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Px(9, 8)))
        using (var popup = ImRaii.PopupModal(ConfirmPopup, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoTitleBar))
        {
            if (popup.Success && _confirmation is { } confirmation)
            {
                using var compact = Compact();
                using (ImRaii.TextWrapPos(ImGui.GetFontSize() * 25))
                    ImGui.TextUnformatted(confirmation.Text);

                ImGui.Spacing();
                if (PrimaryButton(confirmation.Button))
                {
                    confirmed = confirmation.Action;
                    ImGui.CloseCurrentPopup();
                }

                ImGui.SameLine();
                if (Button("Cancel") || ImGui.IsKeyPressed(ImGuiKey.Escape))
                    ImGui.CloseCurrentPopup();
            }
        }

        confirmed?.Invoke();
    }

    #endregion

    private readonly HashSet<uint> _hovered = [];

    private float Hover(string id)
    {
        var key = ImGui.GetID($"{id}hover");
        return _motion.Get(key, _hovered.Contains(key));
    }

    private void SetHover(string id)
    {
        var key = ImGui.GetID($"{id}hover");
        if (ImGui.IsItemHovered())
            _hovered.Add(key);
        else
            _hovered.Remove(key);
    }

    public void DrawIcon(ImDrawListPtr draw, char icon, Vector2 start, Vector2 size, Vector4 color)
    {
        using var font = fonts.PushIcons();
        if (font is null)
            return;

        var text = icon.ToString();
        draw.AddText(start + ((size - ImGui.CalcTextSize(text)) / 2), ImGui.GetColorU32(color), text);
    }
}
