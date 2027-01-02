// The summary of a craft: every step with what it cost and what it did to the item, and the file to share it.
// Only the rules. The page and the pictures are in HubStory.cs, the GIF format is in Gif.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public enum Mark { Same, New, Changed, Locked, Gone, Empty }

    // One place for a modifier. A modifier keeps its place in the whole story, so that the eye finds what changed.
    public class StorySlot
    {
        public CraftFit.Line Now, Was; // Now = null: empty. Was: what stood here before, when this step changed it
        public Mark Mark = Mark.Empty;
    }

    public class StoryLine { public string Name = "", Value = ""; public bool Changed; } // "Quality", "+35%"; Value "" = not there yet

    public class StoryStep
    {
        public CraftStep Step;           // null = the start or the rolling
        public string Label = "", Title = "";
        public double Cost, Total;       // Total = with everything before it
        public bool NoPrice, Seen = true; // Seen = the item was saved after this step
        public CraftShot Item;           // null = not known yet
        public List<StorySlot> Prefix = new List<StorySlot>(), Suffix = new List<StorySlot>();
        public List<StoryLine> Stats = new List<StoryLine>();
    }

    public class Story
    {
        public CraftRecord Craft;
        public bool Shared;                      // from a friend's file
        public bool Costs = true, Price = true;  // what may be shown
        public List<StoryStep> Steps = new List<StoryStep>();
        public StoryStep Last { get { return Steps[Steps.Count - 1]; } }

        JewelMods mods;

        // The same line with the value the game shows: a catalyst raises it. Source stays, it is how a line is found again.
        CraftFit.Line Seen(CraftFit.Line l, CraftShot shot)
        {
            if (shot == null || !shot.Text.Contains("Quality (")) return l;
            JewelRoll r = mods.Rolls(shot.Kind, shot.Text).FirstOrDefault(x => x.Shown.Length > 0 && (x.IsPrefix ? "P " : "S ") + x == l.Source);
            return r == null ? l : new CraftFit.Line { Prefix = l.Prefix, Tier = l.Tier, Text = r.Shown, Kind = l.Kind, Key = l.Key, Source = l.Source };
        }

        public static bool Worth(CraftRecord r) { return r.Steps.Count > 0 || r.RollCount > 0; }

        public static Story Of(CraftRecord r, JewelMods mods)
        {
            var s = new Story { Craft = r };
            int count = r.Steps.Count + (r.RollCount > 0 ? 1 : 0);
            bool rolled = r.RollCount > 0;
            CraftShot first = rolled ? null : r.First;
            s.mods = mods;
            s.Add(new StoryStep { Label = "Start", Title = "The starting item", Cost = r.Cost, Item = first, Seen = first != null }, null);
            if (rolled) s.Add(new StoryStep { Label = "Step 1 of " + count, Title = "Roll the item", Cost = r.RollCost, NoPrice = r.RollCost <= 0, Item = r.First, Seen = r.First != null }, null);
            foreach (CraftStep x in r.Steps)
            {
                CraftShot before = s.Last.Item;
                s.Add(new StoryStep { Step = x, Label = "Step " + r.Number(x) + " of " + count, Cost = x.Cost(), NoPrice = x.Uses.Count == 0 || x.Uses.Any(u => u.Each <= 0 && !u.Free), Item = x.After ?? before, Seen = x.After != null }, before);
            }
            s.Even(mods);
            return s;
        }

        void Add(StoryStep n, CraftShot before)
        {
            StoryStep old = Steps.LastOrDefault();
            n.Total = n.Cost + (old == null ? 0 : old.Total);
            Steps.Add(n);
            bool rolled = n.Step == null && old != null;
            CraftFit fit = CraftFit.Changes(before, n.Item);
            foreach (bool prefix in new[] { true, false })
            {
                List<StorySlot> to = prefix ? n.Prefix : n.Suffix;
                if (before == null || n.Item == null)
                {
                    if (n.Item != null) foreach (CraftFit.Line l in n.Item.Mods.Select(CraftFit.Line.Of).Where(l => l.Prefix == prefix)) to.Add(new StorySlot { Now = Seen(l, n.Item), Mark = rolled ? Mark.New : Mark.Same });
                    continue;
                }
                List<CraftFit.Line[]> kept = fit.Kept.Where(k => k[0].Prefix == prefix).ToList();
                foreach (StorySlot o in prefix ? old.Prefix : old.Suffix)
                {
                    if (o.Now == null) { to.Add(new StorySlot()); continue; }
                    CraftFit.Line[] k = kept.FirstOrDefault(x => x[0].Source == o.Now.Source);
                    if (k == null) { to.Add(new StorySlot { Was = o.Now, Mark = Mark.Gone }); continue; }
                    kept.Remove(k);
                    bool locked = k[1].Kind.Contains("fractured") && !k[0].Kind.Contains("fractured"), other;
                    CraftFit.Line now = Seen(k[1], n.Item);
                    other = now.Text != o.Now.Text; // also when only the quality changed it
                    to.Add(new StorySlot { Now = now, Was = other ? o.Now : null, Mark = locked ? Mark.Locked : other ? Mark.Changed : Mark.Same });
                }
                // a new one takes the place of one that left, or else the first empty place
                foreach (CraftFit.Line l in fit.Came.Where(c => c.Prefix == prefix))
                {
                    StorySlot at = to.FirstOrDefault(x => x.Mark == Mark.Gone) ?? to.FirstOrDefault(x => x.Mark == Mark.Empty);
                    if (at == null) to.Add(at = new StorySlot());
                    at.Now = Seen(l, n.Item); at.Mark = Mark.New;
                }
            }
            if (n.Step != null) n.Title = Say(n, before, fit);
        }

        // Every step gets the same places and the same lines, so that the item does not jump.
        void Even(JewelMods mods)
        {
            CraftShot known = Steps.Select(x => x.Item).LastOrDefault(x => x != null);
            GearBase b = known == null ? null : mods.Base(known.Base);
            foreach (bool prefix in new[] { true, false })
            {
                Func<StoryStep, List<StorySlot>> side = x => prefix ? x.Prefix : x.Suffix;
                int most = Math.Max(Steps.Max(x => side(x).Count), b != null ? GearOdds.Room(b, prefix) : 1);
                foreach (StoryStep x in Steps) while (side(x).Count < most) side(x).Add(new StorySlot());
            }
            var names = new List<string>();
            var all = Steps.Select(x => x.Item == null ? new Dictionary<string, string>() : Lines(x.Item)).ToList();
            foreach (string n in all.SelectMany(d => d.Keys)) if (!names.Contains(n)) names.Add(n);
            for (int i = 0; i < Steps.Count; i++)
                foreach (string n in names)
                {
                    string now, was = "";
                    all[i].TryGetValue(n, out now);
                    bool before = i > 0 && Steps[i - 1].Item != null && Steps[i - 1].Item.Text.Length > 0;
                    if (before) all[i - 1].TryGetValue(n, out was);
                    Steps[i].Stats.Add(new StoryLine { Name = n, Value = now ?? "", Changed = before && Steps[i].Item.Text.Length > 0 && (now ?? "") != (was ?? "") });
                }
        }

        // "Quality" -> "+35%", in the order of the game
        static Dictionary<string, string> Lines(CraftShot s)
        {
            var d = new Dictionary<string, string>();
            foreach (string x in JewelItem.Sheet(s.Text).Stats)
            {
                int at = x.IndexOf(": ");
                if (at > 0) d[x.Substring(0, at)] = x.Substring(at + 2).Trim();
            }
            return d;
        }

        static string Side(CraftFit.Line l) { return l.Prefix ? "prefix" : "suffix"; }

        static string Say(StoryStep n, CraftShot before, CraftFit fit)
        {
            if (!n.Seen) return n.Step.Uses.Count > 0 ? "Not saved in the game" : "Unknown step";
            CraftShot now = n.Item;
            if (before == null) return "First look at the item";
            if (now.Corrupted && !before.Corrupted) return "Corrupt the item";
            int came = fit.Came.Count, gone = fit.Gone.Count;
            if (gone > 0 && came > 0 && fit.Gone.Any(l => l.Hidden) && !fit.Came.Any(l => l.Hidden) && gone == came) return "Reveal the modifier";
            if (fit.Fractured) return "Lock a modifier";
            if (gone > 1 && came > 1) return "Roll new modifiers";
            if (gone == 1 && came == 1) return fit.Gone[0].Prefix == fit.Came[0].Prefix ? "Swap a " + Side(fit.Came[0]) : "Swap a modifier";
            if (gone > 0 && came > 0) return "Change the modifiers";
            if (before.Rarity != now.Rarity && before.Rarity.Length > 0 && now.Rarity.Length > 0) return "Make it " + now.Rarity.ToLowerInvariant();
            if (came > 0) return came == 1 ? "Add a " + Side(fit.Came[0]) : "Add " + came + " modifiers";
            if (gone > 0) return gone == 1 ? "Remove a " + Side(fit.Gone[0]) : "Remove " + gone + " modifiers";
            if (fit.Anoint.Count > 0) return "Anoint " + string.Join(" and ", fit.Anoint.ToArray());
            Dictionary<string, string> a = Lines(before), b = Lines(now);
            if (b.Any(x => x.Key.StartsWith("Quality") && (!a.ContainsKey(x.Key) || a[x.Key] != x.Value))) return "Change the quality";
            if (fit.Values > 0) return "New values";
            return "Change the item";
        }
    }

    // A craft for a friend: they open it in AutoCraft. It never holds the note, and the price only when wanted.
    public class StoryFile
    {
        public const string Ending = "craft", Kind = "AutoCraft craft";
        const int Biggest = 4 * 1024 * 1024;

        public string App { get; set; }
        public int Version { get; set; }
        public bool Costs { get; set; }
        public bool Price { get; set; }
        public CraftRecord Craft { get; set; }

        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = Biggest }; }

        // The game puts "Note: ~price 320 divine" into the text of an item with a price.
        static CraftShot Clean(CraftShot s, bool price)
        {
            if (s == null) return null;
            return new CraftShot { Base = Cut(s.Base, 100), Kind = Cut(s.Kind, 60), Class = Cut(s.Class, 60), Rarity = Cut(s.Rarity, 20), Level = Math.Max(0, Math.Min(200, s.Level)), Corrupted = s.Corrupted, Mods = (s.Mods ?? new List<string>()).Where(m => m != null).Take(20).Select(m => Cut(m, 400)).ToList(),
                Text = price ? Cut(s.Text, 8000) : Regex.Replace(Cut(s.Text, 8000), "(\\n-+)?\\n[^\\n]*(Note: |~price |~b/o )[^\\n]*", "") };
        }

        static string Cut(string s, int most) { s = s ?? ""; return s.Length > most ? s.Substring(0, most) : s; }
        static double Sane(double v) { return v > 0 && v < 1e7 ? v : 0; } // also not NaN

        // A copy with only what belongs in the file. Used for writing and for reading, because a file can hold anything.
        static CraftRecord Copy(CraftRecord r, bool costs, bool price)
        {
            string status = r.Status == CraftRecord.ForSale || r.Status == CraftRecord.Sold ? r.Status : CraftRecord.Crafting;
            var c = new CraftRecord { Name = Cut(r.Name, 100), Kind = Cut(r.Kind, 60), Cost = costs ? Sane(r.Cost) : 0, RollOrb = Cut(r.RollOrb, 60), RollCount = Math.Max(0, Math.Min(999999, r.RollCount)), RollCost = costs ? Sane(r.RollCost) : 0, First = Clean(r.First, price), Status = price ? status : "", Worth = price ? Sane(r.Worth) : 0 };
            foreach (CraftStep s in (r.Steps ?? new List<CraftStep>()).Where(s => s != null).Take(300))
                c.Steps.Add(new CraftStep { After = Clean(s.After, price), Uses = (s.Uses ?? new List<CraftUse>()).Where(u => u != null).Take(20).Select(u => new CraftUse { Id = Cut(u.Id, 200), Name = Cut(u.Name, 100), Count = Math.Max(1, Math.Min(99999, u.Count)), Each = costs ? Sane(u.Each) : 0, Free = u.Free }).ToList() });
            return c;
        }

        public static string Write(CraftRecord r, bool costs, bool price)
        {
            return Json().Serialize(new StoryFile { App = Kind, Version = 1, Costs = costs, Price = price, Craft = Copy(r, costs, price) });
        }

        // Null when it is not such a file.
        public static StoryFile Read(string text)
        {
            if (text == null || text.Length > Biggest) return null;
            try
            {
                var f = Json().Deserialize<StoryFile>(text);
                if (f == null || f.App != Kind || f.Craft == null) return null;
                f.Craft = Copy(f.Craft, f.Costs, f.Price);
                return Story.Worth(f.Craft) ? f : null;
            }
            catch (Exception) { return null; } // broken, or made by hand
        }
    }
}
