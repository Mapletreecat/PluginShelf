using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin;

namespace PluginShelf;

internal sealed record InstalledPlugin(IExposedPlugin Plugin, string? ToggleProblem)
{
    public string InternalName => Plugin.InternalName;
}

internal sealed class PluginCatalog : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly Shelf _shelf;
    private volatile bool _changed = true;
    private DateTime _nextRefresh;

    public PluginCatalog(IDalamudPluginInterface pluginInterface, Shelf shelf)
    {
        _pluginInterface = pluginInterface;
        _shelf = shelf;
        _pluginInterface.ActivePluginsChanged += OnPluginsChanged;
    }

    public IReadOnlyDictionary<string, InstalledPlugin> Installed { get; private set; } = new Dictionary<string, InstalledPlugin>();

    public void Dispose() => _pluginInterface.ActivePluginsChanged -= OnPluginsChanged;

    public void RefreshIfNeeded()
    {
        var now = DateTime.UtcNow;
        if (!_changed && now < _nextRefresh)
            return;

        _changed = false;
        _nextRefresh = now + RefreshInterval;

        var all = _pluginInterface.InstalledPlugins.Where(p => !p.Manifest.ScheduledForDeletion).ToList();
        Installed = all
            .GroupBy(p => p.InternalName)
            .Select(copies => new InstalledPlugin(copies.OrderByDescending(p => p.IsLoaded).ThenBy(p => p.IsDev).First(), ToggleProblem(copies.Key, all)))
            .ToDictionary(p => p.InternalName);

        foreach (var plugin in Installed.Values)
            _shelf.Observe(plugin.InternalName, plugin.Plugin.Name);
    }

    private string? ToggleProblem(string internalName, List<IExposedPlugin> all)
    {
        if (internalName == _pluginInterface.InternalName)
            return "Plugin Shelf can't turn itself off.";

        var matches = all.Count(p => p.InternalName == internalName || p.Name.Equals(internalName, StringComparison.CurrentCultureIgnoreCase));
        return matches > 1 ? "Another installed plugin has the same name, so Dalamud can't tell which one to change. Use the installer instead." : null;
    }

    private void OnPluginsChanged(IActivePluginsChangedEventArgs args) => _changed = true;
}
