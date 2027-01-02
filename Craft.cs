// The crafting log: what was used on an item after rolling, step by step, what that cost and what the item looked like.
// Materials and their prices, the steps, reading a copied item, and the totals. The pages are in HubCraft.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    // ---------------- materials ----------------

    // A line of materials.json, made by tools/make-materials.py from the game data.
    public class Material
    {
        public string Id { get; set; }          // as in the exchange feed, without "Metadata/Items/"
        public string Name { get; set; }
        public string Group { get; set; }
        public string Does { get; set; }
        public List<string> With { get; set; }  // an omen: how the ids start that it works with
        public string Art { get; set; }

        public Material() { Id = ""; Name = ""; Group = ""; Does = ""; Art = ""; With = new List<string>(); }

        // "adds only suffix modifiers"
        public string Effect()
        {
            int at = Does.IndexOf(" will ");
            return at < 0 ? Does : Does.Substring(at + 6);
        }
    }

    public class Materials
    {
        public const string OtherId = "other";   // a cost that is not a material, with a name and price typed by hand
        public readonly List<Material> All;
        readonly Dictionary<string, Material> byId;

        // anoints.json, made by tools/make-anoints.py: a passive skill and the liquids for it, "1 6 8". A few skills share a name.
        public Dictionary<string, List<string>> Anoints = new Dictionary<string, List<string>>();

        // The liquids for "Bestial Rage", one list for each skill with this name. Empty = not known.
        public List<List<Material>> Liquids(string skill)
        {
            List<string> l;
            if (!Anoints.TryGetValue(skill, out l)) return new List<List<Material>>();
            return l.Select(r => r.Split(' ').Select(c => Get("Currency/" + (c[0] == 'E' ? "EndgameDistilledEmotion" + c.Substring(1) : "DistilledEmotion" + c))).ToList()).Where(r => r.All(m => m != null)).ToList();
        }

        public Materials(List<Material> all) { All = all; byId = all.ToDictionary(m => m.Id); }

        public Material Get(string id) { Material m; return byId.TryGetValue(id ?? "", out m) ? m : null; }
        public Material Named(string name) { return All.FirstOrDefault(m => m.Name == name); }
        public List<string> Groups() { return All.Select(m => m.Group).Distinct().ToList(); }

        // Omens that act on something in the list and are not in it yet.
        public List<Material> OmensFor(IEnumerable<CraftUse> uses)
        {
            List<string> ids = uses.Select(u => u.Id).ToList();
            return All.Where(m => m.With.Count > 0 && !ids.Contains(m.Id) && m.With.Any(w => ids.Any(i => i.StartsWith(w)))).ToList();
        }

        public List<Material> Search(string text)
        {
            string[] words = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Func<string, bool> all = s => words.All(w => s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            return All.Where(m => all(m.Name)).Concat(All.Where(m => !all(m.Name) && all(m.Name + " " + m.Does))).ToList();
        }
    }

    // The last known price of every material in one league. Some are not traded every hour, so older prices stay.
    public class PriceBook
    {
        public class Price { public double Div { get; set; } public string Time { get; set; } }

        public string League { get; set; }
        public double Exalted { get; set; }  // per Divine Orb
        public string Time { get; set; }
        public Dictionary<string, Price> Prices { get; set; }

        public PriceBook() { League = ""; Time = ""; Prices = new Dictionary<string, Price>(); }

        public void Take(Market.Rates r, Materials materials, DateTime now)
        {
            if (r.League != League) { League = r.League; Prices = new Dictionary<string, Price>(); Exalted = 0; }
            Time = now.ToString("yyyy-MM-ddTHH:mm:ss");
            if (r.Exalted > 0) Exalted = r.Exalted;
            foreach (KeyValuePair<string, double> p in r.Prices)
                if (p.Value > 0 && materials.Get(p.Key) != null) Prices[p.Key] = new Price { Div = p.Value, Time = Time };
        }

        public double Of(string id) { Price p; return Prices.TryGetValue(id ?? "", out p) ? p.Div : 0; } // 0 = unknown

        // How many Chaos Orbs one Divine Orb is worth when prices are shown in chaos, or 0 to show them in divine. Set by the hub.
        public static Func<double> ChaosNow = () => 0;

        public string Say(double div) { return Text(div, ChaosNow()); }

        // "12.4 div" or "206 chaos"
        public static string Text(double div, double chaos, bool sign = false)
        {
            double v = chaos > 0 ? div * chaos : div, size = Math.Abs(v), least = chaos > 0 ? 0.01 : 0.001;
            string n = size == 0 ? "0" : size < least ? "<" + least.ToString(CultureInfo.InvariantCulture) : size.ToString(size >= 100 ? "0" : size >= 10 ? "0.#" : size >= 0.1 ? "0.##" : "0.###", CultureInfo.InvariantCulture);
            return (size < least ? "" : v < 0 ? "-" : sign ? "+" : "") + n + (chaos > 0 ? " chaos" : " div");
        }
    }

    // ---------------- what the item looks like ----------------

    public class CraftShot
    {
        public string Time { get; set; }
        public string Base { get; set; }
        public string Kind { get; set; }       // GearKind.Id, or "" for example for a jewel
        public string Class { get; set; }
        public string Rarity { get; set; }
        public int Level { get; set; }
        public bool Corrupted { get; set; }
        public List<string> Mods { get; set; } // "P T1 +159 to maximum Life", as in the rolling log
        public string Text { get; set; }       // everything the game copied

        public CraftShot() { Time = ""; Base = ""; Kind = ""; Class = ""; Rarity = ""; Text = ""; Mods = new List<string>(); }

        // Null when the text is not an item that can be crafted.
        public static CraftShot Read(string text, JewelMods mods, DateTime now)
        {
            if (text == null || !text.Contains("Item Class: ") || !text.Contains("Rarity: ") || text.Contains("Stack Size: ")) return null;
            JewelItem it = JewelItem.Parse(text, mods);
            if (it.Rarity == "Currency" || it.Rarity == "Gem") return null;
            string name = it.Base, kind = it.Kind;
            if (name.StartsWith("Superior ")) name = name.Substring(9);
            if (mods.Base(name) == null)
            {
                // the name of a magic item is around its base: "Glowing Solar Amulet of the Fox"
                GearBase b = mods.Kinds.SelectMany(k => mods.Bases(k.Id)).Where(x => Regex.IsMatch(name, "(^|\\s)" + Regex.Escape(x.Name) + "(\\s|$)")).OrderByDescending(x => x.Name.Length).FirstOrDefault();
                if (b != null) { name = b.Name; kind = b.Kind; }
            }
            var s = new CraftShot { Time = now.ToString("yyyy-MM-ddTHH:mm:ss"), Base = name, Kind = kind, Class = it.ItemClass, Rarity = it.Rarity, Level = it.Level, Corrupted = it.Corrupted, Text = text.Replace("\r\n", "\n").Trim() };
            s.Mods = mods.Rolls(kind, text).Select(r => (r.IsPrefix ? "P " : "S ") + r).ToList();
            return s;
        }

        static string Plain(string name) { foreach (string s in new[] { "Superior ", "Runeforged ", "Runemastered " }) if (name.StartsWith(s)) name = name.Substring(s.Length); return name; }

        public bool SameItem(CraftShot o) { return Base.Length == 0 || o.Base.Length == 0 || Plain(Base) == Plain(o.Base); }
        public bool SameState(CraftShot o) { return Text.Length > 0 && o.Text.Length > 0 ? Text == o.Text : Mods.Count > 0 && Mods.SequenceEqual(o.Mods); }
    }

    // What a step did to the modifiers.
    public class CraftDiff
    {
        public List<string> Gone = new List<string>(), Came = new List<string>();
        public List<string[]> Changed = new List<string[]>(); // the same modifier with another value: before, after
        public List<string> Other = new List<string>();       // "Now rare", "Corrupted"

        static string Key(string mod) { return mod.Substring(0, 1) + CraftParser.Normalize(Regex.Replace(mod, "^[PS] (T\\d+ )?", "")); }

        public static CraftDiff Of(CraftShot before, CraftShot after)
        {
            var d = new CraftDiff { Came = after.Mods.ToList() };
            if (before == null) return d;
            foreach (string m in before.Mods) if (!d.Came.Remove(m)) d.Gone.Add(m);
            foreach (string g in d.Gone.ToList())
            {
                string c = d.Came.FirstOrDefault(x => Key(x) == Key(g));
                if (c == null) continue;
                d.Gone.Remove(g); d.Came.Remove(c); d.Changed.Add(new[] { g, c });
            }
            if (before.Rarity.Length > 0 && after.Rarity.Length > 0 && before.Rarity != after.Rarity) d.Other.Add("Now " + after.Rarity.ToLowerInvariant());
            if (after.Corrupted && !before.Corrupted) d.Other.Add("Corrupted");
            if (before.Base.Length > 0 && after.Base.Length > 0 && before.Base != after.Base) d.Other.Add("Now " + after.Base);
            return d;
        }

        public bool Empty { get { return Gone.Count + Came.Count + Changed.Count + Other.Count == 0; } }
    }

    // ---------------- the log ----------------

    public class CraftUse
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Count { get; set; }
        public double Each { get; set; }   // Divine Orbs at that time, 0 = unknown
        public bool Typed { get; set; }    // the price was typed by hand
        public bool Free { get; set; }     // costs nothing, for example a reveal

        public const string Reveal = "Revealed at the Well of Souls", Echo = "Currency/OmenOnAbyssRerollOptions"; // Omen of Abyssal Echoes: used up by the reveal, not by the bone
        public bool IsReveal() { return Free && Name == Reveal; }

        public CraftUse() { Id = ""; Name = ""; Count = 1; }
        public double Total() { return Count * Each; }
        public CraftUse Copy() { return new CraftUse { Id = Id, Name = Name, Count = Count, Each = Each, Typed = Typed, Free = Free }; }
    }

    public class CraftStep
    {
        public string Time { get; set; }
        public List<CraftUse> Uses { get; set; }
        public CraftShot After { get; set; }   // null = no snapshot
        public bool Auto { get; set; }         // the app filled in the only material that fits

        public bool NoEcho { get; set; }       // a reveal without the Omen of Abyssal Echoes, as the player said

        public CraftStep() { Time = ""; Uses = new List<CraftUse>(); }
        public bool IsReveal() { return Uses.Any(u => u.IsReveal()); }
        public bool HasEcho() { return Uses.Any(u => u.Id == CraftUse.Echo); }
        public double Cost() { return Uses.Sum(u => u.Total()); }
        public string Say() { return CraftRecord.Say(Uses); }
    }

    public class CraftRecord
    {
        public const string Crafting = "", ForSale = "unsold", Sold = "sold", Kept = "kept", Failed = "failed"; // the first four as in the rolling log

        public string Start { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        public string League { get; set; }
        public double Cost { get; set; }        // of the item itself, in Divine Orbs
        public string RolledStart { get; set; } // JewelRecord.Start when it came from the rolling log
        public string RollOrb { get; set; }
        public int RollCount { get; set; }
        public double RollCost { get; set; }
        public CraftShot First { get; set; }
        public List<CraftStep> Steps { get; set; }
        public string Status { get; set; }
        public double Worth { get; set; }
        public string Note { get; set; }
        public string Folder { get; set; }      // CraftFolder.Id, "" or unknown = the folder of its league

        public CraftRecord() { Folder = ""; Start = ""; Name = ""; Kind = ""; League = ""; RolledStart = ""; RollOrb = ""; Status = ""; Note = ""; Steps = new List<CraftStep>(); }

        public double StepCost() { return RollCost + Steps.Sum(s => s.Cost()); } // everything but the item itself
        public double Spent() { return Cost + StepCost(); }
        public double Profit() { return Status == Failed ? -Spent() : Worth - Spent(); }
        public bool Done() { return Status == Failed || Status == Sold && Worth > 0; } // counts for the profit
        public int NoPrice() { return Steps.Sum(s => s.Uses.Count(u => u.Each <= 0 && !u.Free)); }
        public DateTime Time() { DateTime t; return DateTime.TryParse(Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }

        public CraftShot Before(CraftStep s)
        {
            for (int i = (s == null ? Steps.Count : Steps.IndexOf(s)) - 1; i >= 0; i--) if (Steps[i].After != null) return Steps[i].After;
            return First;
        }

        public CraftShot Now() { return Before(null); }

        // The omen of this reveal was written down in another step: with the bone before it, or on its own. Null = it was not.
        public CraftStep EchoElsewhere(CraftStep reveal)
        {
            int at = Steps.IndexOf(reveal);
            if (at < 0 || !reveal.IsReveal() || reveal.HasEcho()) return null;
            for (int i = at - 1; i >= 0 && !Steps[i].IsReveal(); i--) if (Steps[i].HasEcho()) return Steps[i];
            for (int i = at + 1; i < Steps.Count && !Steps[i].IsReveal() && !Steps[i].Uses.Any(u => u.Id.StartsWith("Currency/AbyssalBenchTicket")); i++) if (Steps[i].HasEcho()) return Steps[i];
            return null;
        }

        // Nobody said yet whether the omen was used.
        public bool AsksEcho(CraftStep s) { return s.IsReveal() && !s.NoEcho && !s.HasEcho() && EchoElsewhere(s) == null; }

        // Brings the omen to its reveal, with the price it had. A step that held nothing else goes away.
        public void MoveEcho(CraftStep reveal)
        {
            CraftStep from = EchoElsewhere(reveal);
            if (from == null) return;
            CraftShot before = Before(from);
            reveal.Uses.AddRange(from.Uses.Where(u => u.Id == CraftUse.Echo)); reveal.NoEcho = false;
            from.Uses = from.Uses.Where(u => u.Id != CraftUse.Echo).ToList();
            if (from.Uses.Count == 0 && (from.After == null || before != null && before.SameState(from.After))) Steps.Remove(from);
        }

        // What the rolling log brought counts as step 1.
        public int Number(CraftStep s) { return Steps.IndexOf(s) + (RollCount > 0 ? 2 : 1); }

        // "2 Orbs of Annulment"-style plurals are too irregular in this game, so the number stands in front with an x.
        public static string Say(IEnumerable<CraftUse> uses) { return string.Join(" + ", uses.Select(u => (u.Count > 1 ? u.Count + " x " : "") + (u.Name.Length > 0 ? u.Name : "Other cost")).ToArray()); }

        // ---------- changes ----------

        static string Stamp(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ss"); }

        // Writes the materials down. A snapshot that came before its materials gets them.
        public CraftStep Log(List<CraftUse> uses, DateTime now)
        {
            CraftStep s = Steps.LastOrDefault();
            if (s == null || s.Uses.Count > 0) Steps.Add(s = new CraftStep { Time = Stamp(now) });
            s.Uses = uses.Select(u => u.Copy()).ToList();
            return s;
        }

        public enum Snap { First, Logged, Attached, Open, Same, OtherItem }

        // The item was copied in the game. tray = materials that are picked but not written down yet.
        public Snap Take(CraftShot shot, List<CraftUse> tray, DateTime now)
        {
            CraftShot old = Now();
            if (old != null && !old.SameItem(shot)) return Snap.OtherItem;
            if (old == null && Steps.Count == 0 && tray.Count == 0) { SetFirst(shot); return Snap.First; }
            CraftStep last = Steps.LastOrDefault();
            if (old != null && old.SameState(shot))
            {
                // the rolling log keeps only the modifiers, so the full text is filled in
                if (old.Text.Length > 0) return Snap.Same;
                if (old == First) SetFirst(shot); else last.After = shot;
                return Snap.First;
            }
            if (tray.Count > 0) { Log(tray, now).After = shot; return Snap.Logged; }
            if (last == null) { if (old.Text.Length == 0 && old.Mods.Count == 0) { SetFirst(shot); return Snap.First; } }
            else if (last.After == null) { last.After = shot; return Snap.Attached; }
            Steps.Add(new CraftStep { Time = Stamp(now), After = shot });
            return Snap.Open; // the item changed, but nobody said by what
        }

        void SetFirst(CraftShot shot)
        {
            First = shot;
            if (shot.Base.Length > 0) Name = shot.Base;
            if (shot.Kind.Length > 0) Kind = shot.Kind;
        }

        // ---------- the rolling log ----------

        public static CraftRecord From(JewelRecord r, DateTime now)
        {
            var c = new CraftRecord { Start = Stamp(now), Name = r.Base, Kind = r.Kind, League = r.League, RolledStart = r.Start, Cost = r.Cost, First = new CraftShot { Time = r.Start, Base = r.Base, Kind = r.Kind, Rarity = "Rare", Level = r.Level, Mods = r.Mods.ToList() } };
            c.Sync(r);
            return c;
        }

        public bool Of(JewelRecord r) { return RolledStart.Length > 0 && RolledStart == r.Start && First != null && First.Kind == r.Kind; }

        // The item may have been rolled further since then.
        public void Sync(JewelRecord r)
        {
            RollOrb = r.Orb; RollCount = r.Spent; RollCost = r.SpentDivine;
            if (Cost <= 0) Cost = r.Cost;
            if (Steps.Count == 0 && First != null && First.Text.Length == 0) First.Mods = r.Mods.ToList();
        }
    }

    // A folder of the crafting log, saved in craft-folders.json. Every league has one of its own, the player makes the others.
    public class CraftFolder
    {
        const string Home = "league/";
        public string Id { get; set; }
        public string Name { get; set; }
        public string League { get; set; }

        public CraftFolder() { Id = ""; Name = ""; League = ""; }

        public bool IsHome() { return Id.StartsWith(Home); }

        // The folder of a league, made when it is needed.
        public static CraftFolder Of(string league, List<CraftFolder> all)
        {
            CraftFolder f = all.FirstOrDefault(x => x.Id == Home + league);
            if (f == null) all.Add(f = new CraftFolder { Id = Home + league, Name = league.Length > 0 ? league : "My items", League = league });
            return f;
        }

        // An item whose folder was deleted is in the folder of its league.
        public static CraftFolder Of(CraftRecord r, List<CraftFolder> all) { return (string.IsNullOrEmpty(r.Folder) ? null : all.FirstOrDefault(x => x.Id == r.Folder)) ?? Of(r.League ?? "", all); }

        public static CraftFolder Make(string name, string league, List<CraftFolder> all)
        {
            var f = new CraftFolder { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Name = name, League = league };
            all.Add(f);
            return f;
        }

        // This league first: its own folder, then the newest. Old leagues are below.
        public static List<CraftFolder> Sorted(List<CraftFolder> all, string league) { return Enumerable.Reverse(all).OrderBy(f => f.League == league ? 0 : 1).ThenBy(f => f.League == league && f.IsHome() ? 0 : 1).ToList(); }
    }

    public static class CraftLog
    {
        static string Key(IEnumerable<CraftUse> uses) { return string.Join("|", uses.Select(u => u.Count + "x" + u.Id).OrderBy(s => s, StringComparer.Ordinal).ToArray()); }

        // What was used together lately, the newest first, so that it takes one click to log it again.
        public static List<List<CraftUse>> Recent(IEnumerable<CraftRecord> log, int most)
        {
            var seen = new HashSet<string>();
            return log.SelectMany(r => r.Steps).Where(s => s.Uses.Count > 0 && s.Uses.All(u => u.Id != Materials.OtherId)).OrderByDescending(s => s.Time, StringComparer.Ordinal).Where(s => seen.Add(Key(s.Uses))).Take(most).Select(s => s.Uses.Select(u => u.Copy()).ToList()).ToList();
        }

        // The materials used most, for the first page of the list.
        public static List<string> Often(IEnumerable<CraftRecord> log, int most)
        {
            return log.SelectMany(r => r.Steps).SelectMany(s => s.Uses).Where(u => u.Id != Materials.OtherId).GroupBy(u => u.Id).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(most).Select(g => g.Key).ToList();
        }
    }

    public class CraftTotals
    {
        public int Items, Sold, Failed, Open, ForSale, Kept, NoWorth;
        public double Spent, SpentDone, Earned, SpentOpen, Asking, Hope; // Hope: the profit when everything for sale sells at its price
        public double Profit { get { return Earned - SpentDone; } }

        public static CraftTotals Of(IEnumerable<CraftRecord> l)
        {
            var t = new CraftTotals();
            foreach (CraftRecord r in l)
            {
                t.Items++; t.Spent += r.Spent();
                if (r.Status == CraftRecord.Crafting) t.Open++;
                else if (r.Status == CraftRecord.ForSale) { t.ForSale++; t.Asking += r.Worth; if (r.Worth > 0) t.Hope += r.Profit(); }
                else if (r.Status == CraftRecord.Kept) t.Kept++;
                else if (r.Status == CraftRecord.Failed) t.Failed++;
                else { t.Sold++; if (r.Worth <= 0) t.NoWorth++; }
                if (r.Done()) { t.SpentDone += r.Spent(); if (r.Status != CraftRecord.Failed) t.Earned += r.Worth; }
                else if (r.Status == CraftRecord.Crafting || r.Status == CraftRecord.ForSale) t.SpentOpen += r.Spent();
            }
            return t;
        }
    }
}
