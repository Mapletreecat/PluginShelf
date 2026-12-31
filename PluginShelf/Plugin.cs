using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using PluginStyle;

namespace PluginShelf;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/shelf";

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ICommandManager _commands;
    private readonly IFramework _framework;
    private readonly WindowSystem _windowSystem = new("PluginShelf");
    private readonly PluginCatalog _catalog;
    private readonly ToggleQueue _toggles;
    private readonly IconCache _icons;
    private readonly StyleFonts _fonts;
    private readonly MainWindow _window;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IFramework framework,
        ITextureProvider textures,
        IPluginLog log)
    {
        _pluginInterface = pluginInterface;
        _commands = commands;
        _framework = framework;

        var config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        var shelf = new Shelf(config);

        _catalog = new PluginCatalog(pluginInterface, shelf);
        _toggles = new ToggleQueue(
            name => _catalog.Installed.TryGetValue(name, out var plugin) ? plugin.Plugin.IsLoaded : null,
            SendToggle,
            () => DateTime.UtcNow);
        _icons = new IconCache(config, pluginInterface, textures, log);
        _fonts = new StyleFonts(pluginInterface.UiBuilder, config.SizeOverride, MainWindow.Icons);
        _window = new MainWindow(config, shelf, _catalog, _toggles, _icons, pluginInterface, log, _fonts);
        _windowSystem.AddWindow(_window);

        _commands.AddHandler(Command, new CommandInfo((_, _) => _window.Toggle())
        {
            HelpMessage = "Open Plugin Shelf.",
        });

        _framework.Update += OnUpdate;
        _pluginInterface.UiBuilder.Draw += _windowSystem.Draw;
        _pluginInterface.UiBuilder.OpenMainUi += _window.Toggle;
        _pluginInterface.UiBuilder.OpenConfigUi += _window.OpenSettings;
    }

    public void Dispose()
    {
        _framework.Update -= OnUpdate;
        _pluginInterface.UiBuilder.Draw -= _windowSystem.Draw;
        _pluginInterface.UiBuilder.OpenMainUi -= _window.Toggle;
        _pluginInterface.UiBuilder.OpenConfigUi -= _window.OpenSettings;
        _commands.RemoveHandler(Command);
        _windowSystem.RemoveAllWindows();

        _catalog.Dispose();
        _icons.Dispose();
        _fonts.Dispose();
    }

    private void OnUpdate(IFramework framework)
    {
        if (_toggles.Remaining == 0)
            return;

        _catalog.RefreshIfNeeded();
        _toggles.Update();
    }

    private bool SendToggle(ToggleQueue.Request request)
    {
        var command = (request.Enable ? "/xlenableplugin" : "/xldisableplugin") + (request.Temporary ? "temp" : string.Empty);
        return _commands.ProcessCommand($"{command} \"{request.Plugin}\"");
    }
}
