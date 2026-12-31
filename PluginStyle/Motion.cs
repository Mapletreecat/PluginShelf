#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PluginStyle;

internal sealed class Motion
{
    private readonly Dictionary<uint, float> _values = [];

    public float Get(uint id, bool on, float seconds = 0.12f)
    {
        var target = on ? 1f : 0f;
        if (!_values.TryGetValue(id, out var value))
            value = target;
        else if (value != target)
            value = Step(value, target, ImGui.GetIO().DeltaTime / seconds);

        _values[id] = value;
        return value * value * (3f - (2f * value));
    }

    public float Follow(uint id, float target)
    {
        var value = _values.GetValueOrDefault(id, target);
        value += (target - value) * Math.Min(1f, ImGui.GetIO().DeltaTime * 18f);
        if (MathF.Abs(target - value) < 0.5f)
            value = target;
        return _values[id] = value;
    }

    public static Vector4 Mix(Vector4 from, Vector4 to, float amount) => Vector4.Lerp(from, to, amount);

    private static float Step(float value, float target, float amount)
        => value < target ? Math.Min(target, value + amount) : Math.Max(target, value - amount);
}
