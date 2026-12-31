using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Dalamud.Game.Config;
using PingwayTools.Logic;

namespace PingwayTools;

/// <summary>
/// (2027-01-01) The Pingway ping for the queue pop-up, with the volume set in the plugin and the game's Master and
/// System Sounds volume. Windows itself plays it
/// (PlaySound in winmm.dll, from memory: no file, no window, no package).
/// </summary>
public sealed class Chime : IDisposable
{
    private const uint Async = 0x0001;
    private const uint NoDefault = 0x0002;
    private const uint Memory = 0x0004;

    private readonly object gate = new();
    private byte[]? file;
    private nint playing; // Windows reads from here while the sound plays
    private bool closed;

    /// <summary>Call it on the game thread. The sound starts on another one, so the game never waits for it.</summary>
    /// <param name="percent">The volume set in the plugin, 0 to 100.</param>
    public void Play(int percent)
    {
        var volume = Math.Clamp(percent, 0, 100) / 100f
            * Volume("SoundMaster", SystemConfigOption.SoundMaster, SystemConfigOption.IsSndMaster)
            * Volume("SoundSystem", SystemConfigOption.SoundSystem, SystemConfigOption.IsSndSystem);
        if (volume <= 0f)
            return;
        _ = Task.Run(() =>
        {
            try
            {
                this.Start(volume);
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Pingway Tools: the chime could not be played");
            }
        });
    }

    public void Dispose()
    {
        lock (this.gate)
        {
            this.closed = true;
            this.Stop();
        }
    }

    // 0 = muted or turned down, 1 = full
    private static float Volume(string name, SystemConfigOption level, SystemConfigOption muted)
    {
        if (Plugin.GameConfig.TryGet(muted, out uint off) && off != 0)
            return 0f;
        if (Plugin.GameConfig.TryGet(level, out uint value))
            return Math.Min(value, 100u) / 100f;
        Plugin.Log.Warning("Pingway Tools: the game's volume {Name} could not be read", name);
        return 1f;
    }

    private void Start(float volume)
    {
        lock (this.gate)
        {
            if (this.closed)
                return;
            this.file ??= Load();
            var sound = Wav.AtVolume(this.file, volume) ?? throw new InvalidDataException("not a sound this can play");
            this.Stop();
            this.playing = Marshal.AllocHGlobal(sound.Length);
            Marshal.Copy(sound, 0, this.playing, sound.Length);
            if (!PlaySound(this.playing, 0, Async | NoDefault | Memory))
                Plugin.Log.Warning("Pingway Tools: Windows did not play the chime");
        }
    }

    // Only when this plugin played something: the call stops whatever the game's process plays this way
    private void Stop()
    {
        if (this.playing == 0)
            return;
        PlaySound(0, 0, 0);
        Marshal.FreeHGlobal(this.playing);
        this.playing = 0;
    }

    private static byte[] Load()
    {
        using var stream = typeof(Chime).Assembly.GetManifestResourceStream("PingwayTools.Sounds.pingway-ping.wav")
            ?? throw new FileNotFoundException("the chime is not in the plugin");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(nint sound, nint module, uint flags);
}
