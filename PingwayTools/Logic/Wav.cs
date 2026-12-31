#nullable disable
using System;

namespace PingwayTools.Logic
{
    /// <summary>Makes a sound file quieter (16-bit PCM .wav). No Dalamud types (tested without the game).</summary>
    public static class Wav
    {
        /// <returns>A copy at this volume (0 to 1), or null when the file is not one this can read.</returns>
        public static byte[] AtVolume(byte[] file, float volume)
        {
            if (file == null || file.Length < 12)
                return null;
            volume = Math.Max(0f, Math.Min(1f, volume));
            // after "RIFF....WAVE" come the parts, each with a name (4), a length (4) and its content; the sound is the part "data"
            for (long at = 12; at + 8 <= file.Length;)
            {
                var length = BitConverter.ToUInt32(file, (int)at + 4);
                if (file[at] != 'd' || file[at + 1] != 'a' || file[at + 2] != 't' || file[at + 3] != 'a')
                {
                    at += 8L + length + (length % 2);
                    continue;
                }

                var copy = (byte[])file.Clone();
                var end = Math.Min(file.Length, at + 8 + length);
                for (var i = at + 8; i + 1 < end; i += 2)
                {
                    var sample = (short)(BitConverter.ToInt16(file, (int)i) * volume);
                    copy[i] = (byte)(sample & 0xFF);
                    copy[i + 1] = (byte)((sample >> 8) & 0xFF);
                }

                return copy;
            }

            return null;
        }
    }
}
