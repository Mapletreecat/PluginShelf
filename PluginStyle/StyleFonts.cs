#nullable enable
using System;
using System.Linq;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace PluginStyle;

internal sealed class StyleFonts : IDisposable
{
    private const float SmallSize = 0.88f;

    private const float DesignFontPx = 16f;

    private readonly IUiBuilder _uiBuilder;
    private readonly ushort[] _iconRanges;

    private FontSet _current;
    private FontSet? _next;

    public StyleFonts(IUiBuilder uiBuilder, float? size, params char[] icons)
    {
        _uiBuilder = uiBuilder;
        _iconRanges = icons.Concat(Icon.Shared).Distinct().Order().SelectMany(i => new ushort[] { i, i }).Append((ushort)0).ToArray();
        _current = Load(size);
        Update();
    }

    public static float DalamudScale => ImGuiHelpers.GlobalScale * UiBuilder.DefaultFontSizePx / DesignFontPx;

    public static float Scale { get; private set; } = 1f;

    public void SetSize(float? size)
    {
        _next?.Dispose();
        _next = size == _current.Size ? null : Load(size);
    }

    public void Update()
    {
        if (_next is { Ready: true } next)
        {
            _current.Dispose();
            _current = next;
            _next = null;
        }

        Scale = _current.Size ?? DalamudScale;
    }

    public IDisposable? PushText() => Push(_current.Text);

    public IDisposable? PushIcons() => Push(_current.Icons);

    public IDisposable? PushSmall() => Push(_current.Small);

    public void Dispose()
    {
        _current.Dispose();
        _next?.Dispose();
    }

    private static IDisposable? Push(IFontHandle font) => font.Available ? font.Push() : null;

    private FontSet Load(float? size)
    {
        if (size is { } own)
            size = Math.Clamp(own, 0.5f, 4f);

        var icons = _uiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit =>
        {
            using var stream = typeof(StyleFonts).Assembly.GetManifestResourceStream("PluginStyle.Tabler.ttf")
                ?? throw new InvalidOperationException("The Tabler font is missing. Set UseTablerIcons in the .csproj.");
            toolkit.AddFontFromStream(stream, new SafeFontConfig { SizePx = FontPx(toolkit, size, 1f), GlyphRanges = _iconRanges }, true, "Tabler icons");
        }));
        return new FontSet(size, TextFont(size, 1f), TextFont(size, SmallSize), icons);
    }

    private IFontHandle TextFont(float? size, float relative)
        => _uiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit
            => toolkit.AddDalamudDefaultFont(FontPx(toolkit, size, relative))));

    private static float FontPx(IFontAtlasBuildToolkit toolkit, float? size, float relative)
    {
        var pixels = size is { } own ? own * DesignFontPx : toolkit.Scale * UiBuilder.DefaultFontSizePx;
        return MathF.Round(pixels * relative) / toolkit.Scale;
    }

    private sealed record FontSet(float? Size, IFontHandle Text, IFontHandle Small, IFontHandle Icons) : IDisposable
    {
        public bool Ready => Text.Available && Small.Available && Icons.Available;

        public void Dispose()
        {
            Text.Dispose();
            Small.Dispose();
            Icons.Dispose();
        }
    }
}
