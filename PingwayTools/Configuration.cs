using System;
using Dalamud.Configuration;
using PingwayTools.Logic;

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

    // (2027-01-01) checkboxes for deep dungeon, extreme, savage, ultimate; the same duty not again for 30 s; the pop-up on queue
    public bool DmDeepDungeons { get; set; } = false;

    public bool DmExtreme { get; set; } = true;

    public bool DmSavage { get; set; } = true;

    public bool DmUltimate { get; set; } = true;

    /// <summary>The same duty is not sent again for this many seconds, 0 = always sent.</summary>
    public int DutyRepeatSeconds { get; set; } = 30;

    public bool ShowQueueWindow { get; set; } = true;

    /// <summary>The Pingway ping when the pop-up shows.</summary>
    public bool QueueWindowChime { get; set; } = true;

    /// <summary>0 to 100, on top of the volume of the game.</summary>
    public int ChimeVolume { get; set; } = 100;

    public int QueueWindowSeconds { get; set; } = 15;

    internal DutyBoxes Boxes => new()
    {
        DutyPops = this.SendDutyPops,
        DeepDungeons = this.DmDeepDungeons,
        Extreme = this.DmExtreme,
        Savage = this.DmSavage,
        Ultimate = this.DmUltimate,
    };

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
