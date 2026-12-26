using System;
using Dalamud.Configuration;

namespace PingwayTools;

/// <summary>The plugin settings (saved by Dalamud in this plugin's own config file).</summary>
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    /// <summary>The key of this PC's link to a Pingway account. Never shown and never written to a log.</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>The person said "Yes, that's me". Nothing is sent before that.</summary>
    public bool Confirmed { get; set; } = false;

    /// <summary>The linked Discord name, to show in the window.</summary>
    public string DiscordName { get; set; } = string.Empty;

    public bool SendDutyPops { get; set; } = true;

    public bool SendTells { get; set; } = true;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
