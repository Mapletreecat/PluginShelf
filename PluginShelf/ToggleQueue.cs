using System;
using System.Collections.Generic;

namespace PluginShelf;

public sealed class ToggleQueue(Func<string, bool?> isLoaded, Func<ToggleQueue.Request, bool> send, Func<DateTime> now)
{
    public readonly record struct Request(string Plugin, bool Enable, bool Temporary);

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

    private readonly List<Request> _waiting = [];
    private readonly Dictionary<string, string> _errors = [];
    private Request? _current;
    private DateTime _deadline;
    private DateTime _nextStart;

    public int Remaining => _waiting.Count + (_current is null ? 0 : 1);

    public string? ErrorFor(string plugin) => _errors.GetValueOrDefault(plugin);

    public bool? Target(string plugin)
    {
        var index = _waiting.FindIndex(r => r.Plugin == plugin);
        if (index >= 0)
            return _waiting[index].Enable;
        return _current is { } current && current.Plugin == plugin ? current.Enable : null;
    }

    public void Add(string plugin, bool enable, bool temporary)
    {
        _errors.Remove(plugin);
        _waiting.RemoveAll(r => r.Plugin == plugin);
        _waiting.Add(new Request(plugin, enable, temporary));
    }

    public void CancelWaiting() => _waiting.Clear();

    public void Update()
    {
        if (_current is { } current)
        {
            var state = isLoaded(current.Plugin);
            if (state == current.Enable)
                Finish();
            else if (state is null || now() >= _deadline)
                Finish($"Dalamud didn't turn this plugin {(current.Enable ? "on" : "off")}. It may be in several collections or have failed to load. Check chat or /xllog.");
            return;
        }

        if (_waiting.Count == 0 || now() < _nextStart)
            return;

        var next = _waiting[0];
        _waiting.RemoveAt(0);
        if (isLoaded(next.Plugin) == next.Enable)
            return;

        _current = next;
        _deadline = now() + Timeout;
        if (!send(next))
            Finish("Dalamud's plugin toggle command isn't available.");
    }

    private void Finish(string? error = null)
    {
        if (error is not null && _current is { } current)
            _errors[current.Plugin] = error;
        _current = null;
        _nextStart = now() + Settle;
    }
}
