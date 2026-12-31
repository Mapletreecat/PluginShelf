#nullable enable
using System.Numerics;

namespace PluginStyle;

internal static class Palette
{
    public static readonly Vector4 Window = Rgb(0x0F0F0F, 0.95f);
    public static readonly Vector4 Popup = Rgb(0x141414);
    public static readonly Vector4 TitleBar = Rgb(0x1A1A1A);
    public static readonly Vector4 Bar = Rgb(0x151515);

    public static readonly Vector4 Field = Rgb(0x262626);
    public static readonly Vector4 FieldHovered = Rgb(0x303030);
    public static readonly Vector4 FieldActive = Rgb(0x3A3A3A);
    public static readonly Vector4 Hovered = Rgb(0x303030);
    public static readonly Vector4 Pressed = Rgb(0x3D3D3D);
    public static readonly Vector4 Grip = Rgb(0x404040);
    public static readonly Vector4 GripHovered = Rgb(0x505050);

    public static readonly Vector4 Border = Rgb(0x2E2E2E);
    public static readonly Vector4 Outline = Rgb(0x3D3D3D);
    public static readonly Vector4 OutlineHovered = Rgb(0x5A5A5A);
    public static readonly Vector4 RowAlternate = new(1f, 1f, 1f, 0.03f);

    public static readonly Vector4 Text = Rgb(0xFFFFFF);
    public static readonly Vector4 TextMuted = Rgb(0xA3A3A3);

    public static readonly Vector4 Error = Rgb(0xFF7373);
    public static readonly Vector4 Warning = Rgb(0xF2B84B);
    public static readonly Vector4 Success = Rgb(0x7FD486);

    public static Vector4 Rgb(uint hex, float alpha = 1f)
        => new(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f, alpha);
}
