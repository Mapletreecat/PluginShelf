using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Configuration;

namespace PluginShelf;

[Serializable]
public sealed class ShelfFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public Vector4 Color { get; set; } = new(0.93f, 0.76f, 0.4f, 1f);
    public bool Collapsed { get; set; }
}

[Serializable]
public sealed class ShelfEntry
{
    public string Name { get; set; } = string.Empty;

    public Dictionary<Guid, int> Folders { get; set; } = [];

    public Guid? FolderId { get; set; }

    public bool ShouldSerializeFolderId() => false;

    public bool Favourite { get; set; }

    public int Order { get; set; } = int.MaxValue;
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public List<ShelfFolder> Folders { get; set; } = [];

    public Dictionary<string, ShelfEntry> Plugins { get; set; } = [];

    public bool CompactView { get; set; }
    public bool ShowUninstalled { get; set; }
    public bool DownloadIcons { get; set; } = true;
    public float FolderListWidth { get; set; } = 176;

    public float? SizeOverride { get; set; }
}
