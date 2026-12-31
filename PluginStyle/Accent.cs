#nullable enable
using System;
using System.Numerics;

namespace PluginStyle;

internal sealed class Accent
{
    public static readonly Accent Red = new(0xEA7070);
    public static readonly Accent Orange = new(0xE8894A);
    public static readonly Accent Gold = new(0xD9B55F);
    public static readonly Accent Green = new(0x7CC47F);
    public static readonly Accent Teal = new(0x4FC3B5);
    public static readonly Accent Blue = new(0x6AA9EE);
    public static readonly Accent Violet = new(0xAB8FF0);
    public static readonly Accent Pink = new(0xE884B4);

    public Accent(uint hex)
    {
        Color = Palette.Rgb(hex);
        Hovered = Vector4.Lerp(Color, Vector4.One, 0.15f);
        Active = Vector4.Lerp(Color, new Vector4(0f, 0f, 0f, 1f), 0.15f);

        var black = Palette.Rgb(0x111111);
        OnAccent = Contrast(Color, black) >= Contrast(Color, Vector4.One) ? black : Vector4.One;
    }

    public Vector4 Color { get; }
    public Vector4 Hovered { get; }
    public Vector4 Active { get; }

    public Vector4 OnAccent { get; }

    public Vector4 Tint(float alpha) => Color with { W = alpha };

    private static float Contrast(Vector4 a, Vector4 b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05f) / (Math.Min(x, y) + 0.05f);
    }

    private static float Luminance(Vector4 c) => (0.2126f * Linear(c.X)) + (0.7152f * Linear(c.Y)) + (0.0722f * Linear(c.Z));

    private static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
}
