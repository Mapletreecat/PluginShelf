using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace PluginShelf;

internal sealed class IconCache : IDisposable
{
    private const string OfficialIconUrl = "https://raw.githubusercontent.com/goatcorp/PluginDistD17/main/{0}/{1}/images/icon.png";
    private const long MaxIconBytes = 4 * 1024 * 1024;

    private readonly Configuration _config;
    private readonly ITextureProvider _textures;
    private readonly IPluginLog _log;
    private readonly string _cacheDirectory;
    private readonly string? _installedDirectory;
    private readonly Task<Dictionary<string, string>> _devIcons;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxIconBytes };
    private readonly SemaphoreSlim _slots = new(4);
    private readonly CancellationTokenSource _stop = new();

    private readonly Dictionary<string, Task<string?>> _icons = [];

    public IconCache(Configuration config, IDalamudPluginInterface pluginInterface, ITextureProvider textures, IPluginLog log)
    {
        _config = config;
        _textures = textures;
        _log = log;
        _cacheDirectory = Path.Combine(pluginInterface.ConfigDirectory.FullName, "icons");

        if (pluginInterface.ConfigDirectory.Parent?.Parent is { } launcher)
            _installedDirectory = Path.Combine(launcher.FullName, "installedPlugins");

        var settings = _installedDirectory is null ? null : Path.Combine(_installedDirectory, "..", "dalamudConfig.json");
        _devIcons = Task.Run(() => FindDevIcons(settings));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Dispose();
    }

    public IDalamudTextureWrap? Get(IExposedPlugin plugin)
    {
        var key = plugin.InternalName;
        if (!_icons.TryGetValue(key, out var icon))
        {
            if (plugin.IsDev && !_devIcons.IsCompleted)
                return null;

            if (FindLocal(plugin) is { } local)
                icon = Task.FromResult<string?>(local);
            else if (IconUrl(plugin) is not { } url)
                icon = Task.FromResult<string?>(null);
            else
            {
                var file = Path.Combine(_cacheDirectory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url.AbsoluteUri))) + ".img");
                if (File.Exists(file))
                    icon = Task.FromResult<string?>(file);
                else if (!_config.DownloadIcons)
                    return null;
                else
                    icon = Task.Run(() => DownloadAsync(key, url, file));
            }

            _icons[key] = icon;
        }

        return icon.IsCompletedSuccessfully && icon.Result is { } path
            ? _textures.GetFromFileAbsolute(path).GetWrapOrDefault()
            : null;
    }

    private string? FindLocal(IExposedPlugin plugin)
    {
        if (plugin.IsDev)
            return _devIcons.Result.GetValueOrDefault(plugin.InternalName);
        if (_installedDirectory is null)
            return null;

        var file = Path.Combine(_installedDirectory, plugin.InternalName, plugin.Version.ToString(), "images", "icon.png");
        return File.Exists(file) ? file : null;
    }

    private Dictionary<string, string> FindDevIcons(string? settings)
    {
        var icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (settings is null || !File.Exists(settings))
                return icons;

            using var stream = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            foreach (var location in json.RootElement.GetProperty("DevPluginLoadLocations").GetProperty("$values").EnumerateArray())
            {
                if (location.GetProperty("Path").GetString() is not { Length: > 0 } dll)
                    continue;

                var icon = Path.Combine(Path.GetDirectoryName(dll) ?? string.Empty, "images", "icon.png");
                if (File.Exists(icon))
                    icons[Path.GetFileNameWithoutExtension(dll)] = icon;
            }
        }
        catch (Exception ex)
        {
            _log.Debug(ex, "Could not look up the icons of dev plugins");
        }

        return icons;
    }

    private static Uri? IconUrl(IExposedPlugin plugin)
    {
        var manifest = plugin.Manifest;
        var text = manifest.IconUrl;
        if (!plugin.IsThirdParty && !plugin.IsDev && !string.IsNullOrEmpty(manifest.Dip17Channel))
            text = string.Format(OfficialIconUrl, manifest.Dip17Channel, Uri.EscapeDataString(plugin.InternalName));

        return Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url : null;
    }

    private async Task<string?> DownloadAsync(string plugin, Uri url, string file)
    {
        var entered = false;
        try
        {
            await _slots.WaitAsync(_stop.Token).ConfigureAwait(false);
            entered = true;

            var bytes = await _http.GetByteArrayAsync(url, _stop.Token).ConfigureAwait(false);
            Directory.CreateDirectory(_cacheDirectory);

            var partial = file + ".part";
            await File.WriteAllBytesAsync(partial, bytes, _stop.Token).ConfigureAwait(false);
            File.Move(partial, file, true);
            return file;
        }
        catch (Exception ex)
        {
            if (!_stop.IsCancellationRequested)
                _log.Debug(ex, "No icon downloaded for {Plugin}", plugin);
            return null;
        }
        finally
        {
            if (entered)
                _slots.Release();
        }
    }
}
