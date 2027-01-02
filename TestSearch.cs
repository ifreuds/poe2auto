// Console test for the stash search texts. Not part of AutoCraft.exe. Build: see .github/workflows/build.yml.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public static class SearchTest
    {
        static int failed;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) failed++; }

        static readonly Dictionary<string, Regex> known = new Dictionary<string, Regex>();
        static bool Has(string find, string text)
        {
            Regex r;
            if (!known.TryGetValue(find, out r)) { if (known.Count > 5000) known.Clear(); known[find] = r = new Regex(find, RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant); }
            return r.IsMatch(text);
        }

        // Reads a search text the way the game does.
        static bool Finds(string search, string item)
        {
            return Regex.Matches(search, "\"[^\"]*\"|\\S+").Cast<Match>().All(m => { string x = m.Value.Replace("\"", ""); bool no = x[0] == '!'; return Has(no ? x.Substring(1) : x, item) != no; });
        }

        static readonly Random random = new Random(7); // always the same items
        static readonly Regex Numbers = new Regex("\\((\\d+)-(\\d+)\\)|#");

        class Made { public string Text = "", Class = "", Type = "", Rarity = ""; public int Tier, Uses; public bool Corrupted; public int[] Props; public Dictionary<string, int> Rolls = new Dictionary<string, int>(); }

        static Made Item(SearchBook book, string kind, IEnumerable<SearchMod> mods)
        {
            var x = new Made { Uses = random.Next(2) == 0 ? 10 : random.Next(1, 10), Tier = random.Next(14, 17), Class = book.Classes[random.Next(book.Classes.Count)], Type = TabletMods.Types[random.Next(TabletMods.Types.Length)], Rarity = new[] { "Normal", "Magic", "Rare" }[random.Next(3)], Corrupted = random.Next(2) == 0, Props = new[] { random.Next(200), random.Next(60), random.Next(60), random.Next(60), random.Next(60) } };
            var s = new StringBuilder();
            string line = "--------\n";
            if (kind == StashSearch.Way) s.Append("Item Class: Waystones\nRarity: " + x.Rarity + "\nRotting Resolve\nWaystone (Tier " + x.Tier + ")\n" + line + "Monster Level: 79\nRevives Available: 2 (augmented)\n" + string.Concat(new[] { 1, 2, 3, 4, 0 }.Select(i => book.Props[i].Text + ": +" + x.Props[i] + "% (augmented)\n")) + line + "Item Level: 82\n" + line);
            else if (kind == StashSearch.Tab) s.Append("Item Class: Tablet\nRarity: " + x.Rarity + "\nVoidtouched Mandate\n" + x.Type + " Tablet\n" + line + "Item Level: 80\n" + line + "Adds Abysses to a Map\n" + x.Uses + (x.Uses == 1 ? " use" : " uses") + " remaining\n" + line);
            else s.Append("Item Class: " + x.Class + "\nRarity: " + x.Rarity + "\nDusk Loop\nGold Ring\n" + line + "Item Level: 80\n" + line);
            foreach (SearchMod m in mods)
            {
                int first = -1;
                string[] lines = Numbers.Replace(m.Text, n =>
                {
                    int a = n.Groups[1].Success ? int.Parse(n.Groups[1].Value) : 1, b = n.Groups[2].Success ? int.Parse(n.Groups[2].Value) : 150, v = random.Next(Math.Min(a, b), Math.Max(a, b) + 1);
                    if (first < 0) first = v;
                    return v.ToString();
                }).Split(new[] { " / " }, StringSplitOptions.None);
                // the second line of a waystone modifier says "Monsters have" again in the game
                for (int i = 1; i < lines.Length; i++) if (kind == StashSearch.Way && lines[0].StartsWith("Monsters have") && Regex.IsMatch(lines[i], "^\\+?\\d.*%")) lines[i] = "Monsters have " + lines[i];
                x.Rolls[m.Text] = first;
                s.Append(string.Join("\n", lines) + "\n");
            }
            if (kind == StashSearch.Way) s.Append(line + "Can be used in a Map Device, allowing you to enter a Map. Waystones can only be used once.\n");
            if (kind == StashSearch.Tab) s.Append(line + "Can be used in a personal Map Device to add modifiers to a Map.\n");
            if (x.Corrupted) s.Append(line + "Corrupted");
            x.Text = s.ToString();
            return x;
        }

        public static int Main()
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Func<string, string> file = n => File.ReadAllText(n, Encoding.UTF8);
            SearchBook book = ser.Deserialize<SearchBook>(file("search-mods.json"));
            string[] kinds = { StashSearch.Way, StashSearch.Tab, StashSearch.Gear };

            Check(StashSearch.AtLeast(120) == "([2-9]\\d\\d|1[2-9]\\d)" && StashSearch.AtLeast(30) == "([3-9]\\d|\\d\\d\\d)" && StashSearch.AtLeast(5) == "([5-9]|\\d\\d+)", "numbers from 120, 30 and 5: " + StashSearch.AtLeast(120) + " " + StashSearch.AtLeast(30) + " " + StashSearch.AtLeast(5));
            string bad = "";
            for (int a = 1; a <= 250; a++) for (int v = 0; v <= 400; v++) if (Has("\\+" + StashSearch.AtLeast(a) + "%", "+" + v + "%") != (v >= a)) bad = v + " from " + a;
            Check(bad == "", "every number from 1 to 250 " + bad);

            // the list belongs to the data of this version
            Check(kinds.All(k => book.For(k).Count > 30 && book.For(k).Select(m => m.Text).Distinct().Count() == book.For(k).Count) && book.Props.Count == 5, "the modifiers are there, each one once");
            List<string> way = ser.Deserialize<List<WaystoneMod>>(file("waystone-mods.json")).Select(m => m.Text.Replace("; ", " / ")).ToList();
            GearData gear = ser.Deserialize<GearData>(file("gear-data.json"));
            var lines_ = new HashSet<string>(gear.Kinds.SelectMany(k => k.Mods).SelectMany(i => gear.Mods[i].Text.Split(new[] { " / " }, StringSplitOptions.None)).Select(t => t.ToLowerInvariant()));
            var have = new HashSet<string>(book.Gear.Select(m => m.Text.ToLowerInvariant()));
            Check(way.All(t => book.Way.Any(m => m.Text == t)) && lines_.All(have.Contains), "search-mods.json is up to date with the other lists");

            foreach (string k in kinds)
            {
                List<SearchMod> all = book.For(k);
                bad = "";
                foreach (SearchMod m in all)
                {
                    var s = new StashSearch { Kind = k, Want = { m.Text } };
                    string text = s.Build(book);
                    foreach (SearchMod o in all) if (Finds(text, Item(book, k, new[] { o }).Text) != (o == m)) bad = text + " on " + o.Text;
                }
                Check(bad == "", k + ": every text finds its own modifier only " + bad);

                bad = "";
                int hits = 0;
                for (int round = 0; round < 3000 && bad == ""; round++)
                {
                    List<SearchMod> on = Enumerable.Range(0, 6).Select(i => all[random.Next(all.Count)]).Distinct().ToList();
                    Made x = Item(book, k, on);
                    var s = new StashSearch { Kind = k, All = random.Next(2) == 0 };
                    for (int i = 0; i < 3; i++) { SearchMod m = round % 2 == 0 ? on[random.Next(on.Count)] : all[random.Next(all.Count)]; if (s.Want.Contains(m.Text)) continue; s.Want.Add(m.Text); if (m.Num.Length > 0 && random.Next(2) == 0) s.Min[m.Text] = random.Next(1, 101); }
                    for (int i = 0; i < 2; i++) { SearchMod m = all[random.Next(all.Count)]; if (!s.Want.Contains(m.Text) && !s.Avoid.Contains(m.Text)) s.Avoid.Add(m.Text); }
                    if (random.Next(3) == 0) s.Rarity = random.Next(3) > 0 ? x.Rarity : "Magic";
                    if (random.Next(3) == 0) s.Corrupted = random.Next(2) == 0 ? "Yes" : "No";
                    if (k == StashSearch.Way) { if (random.Next(2) == 0) s.Tiers = new List<int> { 16, 15 }; if (random.Next(2) == 0) s.Props[book.Props[0].Text] = random.Next(1, 150); if (random.Next(3) == 0) s.Props[book.Props[3].Text] = random.Next(1, 50); }
                    else if (random.Next(2) == 0) s.Type = random.Next(4) > 0 ? k == StashSearch.Tab ? x.Type : x.Class : k == StashSearch.Tab ? "Breach" : "Boots";
                    if (k == StashSearch.Tab && random.Next(2) == 0) s.Uses = random.Next(2) == 0 ? StashSearch.Full : StashSearch.Part;
                    int low, roll;
                    Func<string, bool> has = m => x.Rolls.TryGetValue(m, out roll) && (!s.Min.TryGetValue(m, out low) || roll >= low);
                    bool should = (s.All ? s.Want.All(has) : s.Want.Any(has)) && !s.Avoid.Any(x.Rolls.ContainsKey) && (s.Rarity == "" || s.Rarity == x.Rarity) && (s.Corrupted == "" || s.Corrupted == "Yes" == x.Corrupted)
                        && (s.Uses == "" || s.Uses == StashSearch.Full == (x.Uses == 10)) && (s.Tiers.Count == 0 || s.Tiers.Contains(x.Tier)) && s.Props.All(p => x.Props[book.Props.FindIndex(q => q.Text == p.Key)] >= p.Value) && (s.Type == "" || s.Type == (k == StashSearch.Tab ? x.Type : x.Class));
                    if (should) hits++;
                    string text = s.Copy().Build(book);
                    if (Finds(text, x.Text) != should) bad = text + (should ? " misses " : " finds ") + x.Text;
                }
                Check(bad == "" && hits > 100, k + ": 3000 mixed searches, " + hits + " with a hit " + bad);
            }

            List<StashSearch> first = StashSearch.Samples(book);
            foreach (StashSearch s in first) Console.WriteLine("      " + s.Name + ": " + s.Build(book));
            Check(first.All(s => s.Build(book).Length <= StashSearch.Most) && first[0].Build(book) == "\"er 15\\)\" \"ance:.*([2-9]\\d\\d|1[2-9]\\d)%\"" && first[1].Avoid.Count == 4 && first[2].Want.Count == 2 && first[3].Want.Count == 2 && first[4].Min.Count == 1, "the examples");
            var twenty = new StashSearch { Avoid = book.Way.Take(20).Select(m => m.Text).ToList() };
            Check(twenty.Build(book).Length < StashSearch.Most, "20 avoided modifiers fit: " + twenty.Build(book).Length);

            StashSearch one = StashSearch.Examples()[0];
            Check(StashSearch.Examples().Count == 1 && one.Build(book) == "\"er (15|16)\\)\" \"ance:.*([2-9]\\d\\d|1[2-9]\\d)%\"", "the first search: " + one.Build(book));
            List<StashSearch> had = StashSearch.Samples(book); had[3].Want.RemoveAt(0); had[1].Name = "Mine"; had.Add(new StashSearch { Name = "My own", Tiers = { 14 } });
            Check(StashSearch.DropOld(had, book) && string.Join(",", had.Select(s => s.Name)) == one.Name + ",Mine,Rings with life and resistance,My own" && !StashSearch.DropOld(had, book), "old examples go, changed ones and own ones stay");

            // saved and read again
            StashSearch back = ser.Deserialize<List<StashSearch>>(ser.Serialize(first))[4];
            Check(back.Name == first[4].Name && back.Build(book) == first[4].Build(book) && back.Lost(book) == 0, "a saved search comes back");
            back.Pick(back.Want[0], true); back.Pick("gone", false);
            Check(back.Want.Count == 0 && back.Lost(book) == 1 && back.Build(book) == "\"s: boots\"", "taken back, and a modifier that no longer exists");
            back.Pick("gone", true); Check(back.Want.Count == 1 && back.Avoid.Count == 0, "want replaces don't want");
            Check(new StashSearch().Build(book) == "", "nothing chosen, no text");
            StashSearch full = new StashSearch { Kind = StashSearch.Tab, Uses = StashSearch.Full }.Copy(), used = new StashSearch { Kind = StashSearch.Tab, Uses = StashSearch.Part };
            Check(Enumerable.Range(1, 10).All(n => { string t = "Adds Abysses to a Map\n" + n + (n == 1 ? " use" : " uses") + " remaining\n"; return Finds(full.Build(book), t) == (n == 10) && Finds(used.Build(book), t) == (n < 10); }), "tablets with all 10 uses, or fewer: " + full.Build(book) + " and " + used.Build(book));
            Check(ser.Deserialize<StashSearch>("{\"Kind\":\"tab\"}").Build(book) == "", "a search from before has no uses");

            // ---------- the quick wheel ----------
            Func<double, double, int, int> at = (x, y, n) => WheelShape.At(x, y, n, 30);
            Check(at(0, -100, 4) == 0 && at(100, 0, 4) == 1 && at(0, 100, 4) == 2 && at(-900, 0, 4) == 3 && at(-60, -100, 4) == 0 && at(60, -100, 4) == 0, "wheel: clockwise from the top, at any distance");
            Check(at(10, 10, 4) == -1 && at(100, 0, 0) == -1 && at(-5, 100, 1) == 0 && at(-100, -1, 2) == 0 | at(-100, -1, 2) == 1, "wheel: nothing in the middle or when it is empty");
            bad = "";
            for (int n = 1; n <= 40; n++) for (int i = 0; i < n; i++) foreach (double off in new[] { -0.45, 0, 0.45 }) { double a = 2 * Math.PI * (i + off) / n; if (at(200 * Math.Sin(a), -200 * Math.Cos(a), n) != i) bad = i + " of " + n; }
            Check(bad == "", "wheel: every name of 1 to 40 can be reached " + bad);
            Check(WheelItem.Clean(WheelItem.Chat, " hideout\r\n") == "/hideout" && WheelItem.Clean(WheelItem.Chat, "/kills\n/x") == "/kills /x" && WheelItem.Clean(WheelItem.Chat, "@last ty") == "@last ty" && WheelItem.Clean(WheelItem.Chat, " ") == "" && WheelItem.Clean(WheelItem.Text, "\"a b\"\n") == "\"a b\"", "wheel: one line, and never open chat");
            var keys = new Dictionary<string, string>();
            KeyAction.MakeRoom(keys, "wheel"); Check(keys.Count == 0, "wheel: F4 when it is free");
            keys["price"] = "F4"; KeyAction.MakeRoom(keys, "wheel"); Check(KeyAction.KeyOf(keys, "wheel").ToString() == "F3" && KeyAction.KeyOf(keys, "price").ToString() == "F4", "wheel: another key when the player uses F4");
            KeyAction swapped;
            Check(KeyAction.Choose(keys, "wheel", HotKey.Parse("Middle mouse"), out swapped) == null && KeyAction.KeyOf(keys, "wheel").Mouse && HotKey.Parse("Ctrl+Mouse 4").Problem() == null && HotKey.Parse("Left mouse") == null, "wheel: mouse buttons are keys");
            var set = ser.Deserialize<AppSettings>(ser.Serialize(new AppSettings { Wheel = new List<WheelItem> { new WheelItem { Name = "Home", Line = "/hideout", Icon = "line:home" } } }));
            Check(set.Wheel[0].Line == "/hideout" && set.Wheel[0].Kind == WheelItem.Chat && ser.Deserialize<AppSettings>("{}").Wheel == null, "wheel: saved with the settings");
            var own = ser.Deserialize<WheelItem>("{\"Name\":\"x\"}");
            Check(own.Own() == null && !own.KeyOnly && new WheelItem { Key = "Ctrl+H" }.Own().ToString() == "Ctrl+H" && new WheelItem { Key = "H" }.Own() == null, "shortcut: a key of its own, none in old settings");
            var preset = new Dictionary<string, string>();
            Check(KeyAction.Taken(preset, HotKey.Parse("F5")) == null && KeyAction.Taken(preset, HotKey.Parse("F8")) != null && KeyAction.Taken(preset, HotKey.Parse("Ctrl+F9")) != null && KeyAction.Taken(preset, HotKey.Parse("Ctrl+F8")) == null, "shortcut: not the key of an action, and not close to stop");
            Check(first[0].Copy().Id == first[0].Id, "a changed search stays in the wheel");

            Console.WriteLine(failed == 0 ? "All good." : failed + " FAILED");
            return failed == 0 ? 0 : 1;
        }
    }
}
