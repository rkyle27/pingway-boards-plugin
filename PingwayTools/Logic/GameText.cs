#nullable disable
using System.Collections.Generic;
using System.Text;

namespace PingwayTools.Logic
{
    /// <summary>
    /// The game's own symbols (HQ, boxed letters, auto-translate brackets ...) only exist in the game's font. This turns them into
    /// normal characters, so a tell can be read in Discord. No Dalamud types here (tested without the game).
    /// </summary>
    public static class GameText
    {
        private static readonly Dictionary<char, string> Symbols = new Dictionary<char, string>
        {
            { '\uE031', "\u23F0" }, { '\uE033', "iLv " }, { '\uE035', "\u2193" }, { '\uE03C', "HQ" }, { '\uE03E', "\U0001F3B2" },
            { '\uE040', "[" }, { '\uE041', "]" }, { '\uE049', "gil" }, { '\uE04A', "\u25CB" }, { '\uE04B', "\u25A1" }, { '\uE04C', "\u00D7" }, { '\uE04D', "\u25B3" },
            { '\uE05D', "@" }, { '\uE06A', "Lv" }, { '\uE06B', "St" }, { '\uE06C', "Niv" }, { '\uE06D', "AM" }, { '\uE06E', "PM" }, { '\uE06F', "\u2192" }, { '\uE070', "?" },
            { '\uE0AF', "+" }, { '\uE0BB', string.Empty }, { '\uE0C0', "\u2605" },
            { '\uE0C1', "I" }, { '\uE0C2', "II" }, { '\uE0C3', "III" }, { '\uE0C4', "IV" }, { '\uE0C5', "V" }, { '\uE0C6', "VI" },
        };

        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            var sb = new StringBuilder(text.Length);
            foreach (var c in text)
            {
                string known;
                if (c < '\uE000' || c > '\uF8FF')
                    sb.Append(char.IsControl(c) ? ' ' : c);
                else if (Symbols.TryGetValue(c, out known))
                    sb.Append(known);
                else if (c >= '\uE060' && c <= '\uE069')
                    sb.Append((char)('0' + (c - '\uE060')));
                else if (c >= '\uE071' && c <= '\uE08A')
                    sb.Append((char)('A' + (c - '\uE071')));
                else if (c >= '\uE08F' && c <= '\uE0AE')
                    sb.Append((c - '\uE08F').ToString(System.Globalization.CultureInfo.InvariantCulture));
                else if (c >= '\uE0B1' && c <= '\uE0B9')
                    sb.Append((char)('1' + (c - '\uE0B1')));
                else if (c >= '\uE0E0' && c <= '\uE0E9')
                    sb.Append((char)('0' + (c - '\uE0E0')));
                else
                    sb.Append('\u25A1'); // an unknown symbol: something is there
            }

            // the game writes auto-translate as "( text )" with spaces inside
            return sb.ToString().Replace("[ ", "[").Replace(" ]", "]").Trim();
        }

        /// <summary>"the Praetorium" (as the English game data has it) -> "The Praetorium".</summary>
        public static string DutyName(string name)
        {
            var s = Clean(name);
            return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }
    }
}
