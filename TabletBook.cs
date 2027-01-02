// The tablet price book as a short text to send to a friend: marks, prices of combinations, single modifiers and base prices of one list.
// Nothing else goes in: no name of the list, no logs, no stash positions. TestTablet.cs checks it.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    public class TabletBook
    {
        public const string Tag = "ACP1:"; // the text starts with it, the number goes up when an older app can't read it any more
        const string End = "."; // the last line since 1.34, so a cut off text is noticed. Older apps skip it
        const int Biggest = 200000, Most = 400;

        public string Type = "", League = "";
        public List<TabletMark> Marks = new List<TabletMark>();
        public List<TabletPrice> Prices = new List<TabletPrice>(), Alone = new List<TabletPrice>();
        public TabletPrice Normal = new TabletPrice(), Magic = new TabletPrice(), Nothing = new TabletPrice();
        public int Skipped; // prices with a modifier that this app does not know

        IEnumerable<TabletPrice> All { get { return Prices.Concat(Alone).Concat(new[] { Normal, Magic, Nothing }).Where(p => p.Price > 0); } }
        public string From { get { return All.Select(p => p.Date).DefaultIfEmpty("").OrderBy(d => d, StringComparer.Ordinal).First(); } }
        public string To { get { return All.Select(p => p.Date).DefaultIfEmpty("").OrderBy(d => d, StringComparer.Ordinal).Last(); } }
        public bool Empty { get { return !All.Any() && Marks.Count == 0; } }

        // Only the prices of this league, the others would mislead.
        public static TabletBook Of(TabletList l, string league, List<TabletPrice> prices = null)
        {
            Func<TabletPrice, TabletPrice> now = p => p.Price > 0 && p.League == league ? p : new TabletPrice();
            return new TabletBook { Type = l.Type, League = league, Marks = l.Marks.Where(m => m.Level > 0).ToList(), Prices = (prices ?? l.Prices).Where(p => now(p) == p).ToList(), Alone = l.Alone.Where(p => now(p) == p).ToList(), Normal = now(l.Normal), Magic = now(l.Magic), Nothing = now(l.Nothing) };
        }

        // ---------- the text ----------

        static readonly string[] Coins = { TabletConfig.Chaos, TabletConfig.Exalted, TabletConfig.Divine };

        // One line for each thing. Modifiers are written once, everything else uses their number in that list.
        public string Write()
        {
            var names = new List<string>();
            Func<string, int> at = mod => { int i = names.IndexOf(mod); if (i < 0) { i = names.Count; names.Add(mod); } return i; };
            var lines = new List<string>();
            foreach (TabletMark m in Marks) lines.Add("m " + at(m.Mod) + " " + m.Level + " " + m.High);
            Action<string, TabletPrice> price = (kind, p) =>
            {
                if (p.Price > 0) lines.Add(kind + " " + p.Price.ToString("0.###", CultureInfo.InvariantCulture) + " " + Math.Max(0, Array.IndexOf(Coins, p.Coin)) + " " + p.Date.Replace("-", "") + " " + (p.Magic ? 1 : 0) + (p.ByHand ? 1 : 0) + string.Join("", p.Mods.Select(w => " " + at(w.Mod) + ":" + w.Min).ToArray()));
            };
            foreach (TabletPrice p in Prices) price("p", p);
            foreach (TabletPrice p in Alone) price("a", p);
            price("n", Normal); price("g", Magic); price("r", Nothing);
            string text = Type + "\n" + League + "\n" + string.Join("\n", names.Select(n => "+" + n).Concat(lines).Concat(new[] { End }).ToArray());
            using (var to = new MemoryStream())
            {
                using (var zip = new DeflateStream(to, CompressionMode.Compress)) { byte[] b = Encoding.UTF8.GetBytes(text); zip.Write(b, 0, b.Length); }
                return Tag + Convert.ToBase64String(to.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }
        }

        // What goes to the clipboard: a person can see what it is, the app finds its part. Chat apps read _this_ as italic
        // and take the signs away, but leave everything between three ` alone.
        public string Message()
        {
            return "AutoCraft prices for " + Type + " tablets, " + League + ", " + Prices.Count + " combination" + (Prices.Count == 1 ? "" : "s") + ". Copy this whole text, then in AutoCraft: Tablets > Add a friend's prices.\r\n```\r\n" + Write() + "\r\n```";
        }

        // Null when the text has no price book. It comes from someone else, so everything in it is checked.
        public static TabletBook Read(string text, TabletMods mods) { string why; return Read(text, mods, out why); }

        // why: what is wrong with the text, in words for the player.
        public static TabletBook Read(string text, TabletMods mods, out string why)
        {
            why = "";
            if (string.IsNullOrWhiteSpace(text)) { why = "There is no text yet. Copy the whole message from your friend."; return null; }
            if (text.Length > Biggest) { why = "This text is too long to be a price list."; return null; }
            Match tag = Regex.Match(text, "ACP([0-9]+):");
            if (!tag.Success) { why = "This is not a price list from AutoCraft. The right text has ACP1: in it. Copy the whole message from your friend."; return null; }
            if (tag.Value != Tag) { why = "This text is from a newer AutoCraft. Update yours first."; return null; }
            // chat apps break long lines, also in the middle. First without the breaks, then as it is
            string rest = text.Substring(tag.Index + tag.Length);
            string letters = "^[A-Za-z0-9_-]+";
            string one = Regex.Match(rest, letters).Value, joined = Regex.Match(Regex.Replace(rest, "[\\s\u200b-\u200d\u2060\ufeff\u00ad>]", ""), letters).Value;
            TabletBook cut = null;
            foreach (string code in new[] { one, joined }.Distinct())
            {
                bool whole;
                TabletBook b = Unpack(code, mods, out whole);
                if (b != null && whole) return b;
                cut = cut ?? b;
            }
            // texts from before 1.34 have no last line
            if (cut != null && !text.Contains("```")) return cut;
            why = "The text is damaged: a part is missing, or the chat app changed it. In the chat, try to copy it with a right click on the message. If that does not help, ask your friend to update AutoCraft and share the prices again.";
            return null;
        }

        static TabletBook Unpack(string code, TabletMods mods, out bool whole)
        {
            whole = false;
            try
            {
                string s = code.Replace('-', '+').Replace('_', '/');
                var b = new TabletBook();
                string plain;
                using (var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4))), CompressionMode.Decompress))
                {
                    var part = new byte[8192]; var all = new MemoryStream(); int n;
                    while ((n = zip.Read(part, 0, part.Length)) > 0) { all.Write(part, 0, n); if (all.Length > Biggest) return null; }
                    plain = Encoding.UTF8.GetString(all.ToArray());
                }
                string[] lines = plain.Split('\n');
                whole = lines[lines.Length - 1] == End;
                if (lines.Length < 3 || !TabletMods.Types.Contains(lines[0])) return null;
                b.Type = lines[0]; b.League = Regex.Replace(lines[1], "[^\\w '()-]", "").Trim(); if (b.League.Length > 60) b.League = b.League.Substring(0, 60);
                var fits = new HashSet<string>(mods.For(b.Type).Select(m => m.Text));
                var names = new List<string>();
                foreach (string line in lines.Skip(2).Where(l => l.Length > 1).Take(Most * 3))
                {
                    if (line[0] == '+') { names.Add(line.Substring(1)); continue; }
                    string[] p = line.Split(' ');
                    if (p[0] == "m")
                    {
                        string mod = names[int.Parse(p[1])]; int level = int.Parse(p[2]), high = int.Parse(p[3]);
                        if (!fits.Contains(mod) || level < 1 || level > 3 || b.Marks.Any(m => m.Mod == mod)) continue;
                        TabletMod m2 = mods.Get(mod);
                        b.Marks.Add(new TabletMark { Mod = mod, Level = level, High = m2.HasRange && high > m2.Lowest && high <= m2.Highest ? high : 0 });
                        continue;
                    }
                    double worth = double.Parse(p[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
                    DateTime day;
                    if (!(worth > 0 && worth < 1e6) || !DateTime.TryParseExact(p[3], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) { b.Skipped++; continue; }
                    var x = new TabletPrice { Price = worth, Coin = Coins[int.Parse(p[2])], Date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), League = b.League, Magic = p[4][0] == '1', ByHand = p[4][1] == '1' };
                    foreach (string w in p.Skip(5)) x.Mods.Add(new WantedMod { Mod = names[int.Parse(w.Split(':')[0])], Min = Math.Max(0, int.Parse(w.Split(':')[1])) });
                    if (p[0] == "n" || p[0] == "g" || p[0] == "r") { x.Mods.Clear(); x.Magic = false; if (p[0] == "n") b.Normal = x; else if (p[0] == "g") b.Magic = x; else b.Nothing = x; continue; }
                    bool alone = p[0] == "a";
                    if (!alone && p[0] != "p") continue; // from a newer app
                    if (x.Mods.Count == 0 || x.Mods.Count > TabletPrice.Most || x.Mods.Select(w => w.Mod).Distinct().Count() != x.Mods.Count || x.Mods.Any(w => !fits.Contains(w.Mod) || w.Min > mods.Get(w.Mod).Highest) || x.Problem(mods).Length > 0 || alone && (x.Mods.Count != 1 || !x.Magic)) { b.Skipped++; continue; }
                    List<TabletPrice> to = alone ? b.Alone : b.Prices;
                    if (to.Count < Most && !to.Any(y => y.Magic == x.Magic && y.Key() == x.Key())) to.Add(x);
                }
                return b.Empty ? null : b;
            }
            catch (Exception) { return null; } // cut off or changed on the way
        }

        // ---------- into a list ----------

        // The price that is there already and stays, or null.
        public static TabletPrice Mine(TabletList l, TabletPrice p) { return l.Prices.FirstOrDefault(x => x.Price > 0 && x.Magic == p.Magic && x.Key() == p.Key()); }

        // Adds what is not there yet. Prices and marks of the player always stay.
        public void Into(TabletList l)
        {
            foreach (TabletMark m in Marks.Where(m => l.LevelOf(m.Mod) == 0)) { l.Marks.RemoveAll(x => x.Mod == m.Mod); l.Marks.Add(new TabletMark { Mod = m.Mod, Level = m.Level, High = m.High }); }
            foreach (TabletPrice p in Prices.Where(p => Mine(l, p) == null).ToList()) l.Put(Copy(p));
            foreach (TabletPrice p in Alone.Where(p => { TabletPrice x = l.AloneOf(p.Mods[0].Mod); return x == null || x.Price <= 0; }).ToList()) { l.Alone.RemoveAll(x => x.Mods.Count == 1 && x.Mods[0].Mod == p.Mods[0].Mod); l.Alone.Add(Copy(p)); }
            if (l.Normal.Price <= 0 && Normal.Price > 0) l.Normal = Copy(Normal);
            if (l.Magic.Price <= 0 && Magic.Price > 0) l.Magic = Copy(Magic);
            if (l.Nothing.Price <= 0 && Nothing.Price > 0) l.Nothing = Copy(Nothing);
        }

        static TabletPrice Copy(TabletPrice p)
        {
            return new TabletPrice { Price = p.Price, Coin = p.Coin, Date = p.Date, League = p.League, Magic = p.Magic, ByHand = p.ByHand, Mods = p.Mods.Select(w => new WantedMod { Mod = w.Mod, Min = w.Min }).ToList() };
        }
    }
}
