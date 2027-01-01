// Settings that every crafter shares: where the currency is, the bag, and how to talk to the game.
// The pre-set positions come from a 1920x1080 screenshot. The game scales its panels with the height
// of the screen, the stash from the left edge and the inventory from the right edge.
//
// Nothing here touches Windows input directly, so TestSetup.cs can check all of it.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.Linq;

namespace AutoCraft
{
    public class CurrencySlot
    {
        public readonly string Name;
        public readonly int X, Y; // slot center at 1920x1080, currency tab not inside a folder
        public CurrencySlot(string name, int x, int y) { Name = name; X = x; Y = y; }
    }

    public static class Layout
    {
        public const int BaseWidth = 1920, BaseHeight = 1080;
        public const int FolderShift = 35;  // a tab inside a folder sits lower, because the folder adds a row of tabs
        public const int SlotSize = 54;     // of the currency tab

        // The row of slots at the bottom of the currency tab is missing on purpose: anything can lie there.
        public static readonly CurrencySlot[] Currency =
        {
            S("Orb of Transmutation", 63, 180), S("Greater Orb of Transmutation", 124, 180), S("Perfect Orb of Transmutation", 185, 180),
            S("Orb of Augmentation", 63, 247), S("Greater Orb of Augmentation", 124, 247), S("Perfect Orb of Augmentation", 185, 247),
            S("Regal Orb", 63, 315), S("Greater Regal Orb", 124, 315), S("Perfect Regal Orb", 185, 315),
            S("Exalted Orb", 63, 382), S("Greater Exalted Orb", 124, 382), S("Perfect Exalted Orb", 185, 382),
            S("Chaos Orb", 63, 450), S("Greater Chaos Orb", 124, 450), S("Perfect Chaos Orb", 185, 450),
            S("Orb of Alchemy", 266, 180), S("Vaal Orb", 334, 180), S("Orb of Annulment", 401, 180),
            S("Orb of Chance", 266, 247), S("Fracturing Orb", 334, 247), S("Divine Orb", 401, 247),
            S("Mirror of Kalandra", 300, 315), S("Hinekora's Lock", 367, 315),
            S("Lesser Jeweller's Orb", 482, 180), S("Greater Jeweller's Orb", 542, 180), S("Perfect Jeweller's Orb", 603, 180),
            S("Artificer's Orb", 603, 247),
            S("Arcanist's Etcher", 468, 335), S("Armourer's Scrap", 536, 335), S("Blacksmith's Whetstone", 603, 335),
            S("Glassblower's Bauble", 536, 402), S("Gemcutter's Prism", 603, 402),
            S("Scroll of Wisdom", 603, 490),
            S("Transmutation Shard", 232, 578), S("Regal Shard", 300, 578), S("Chance Shard", 368, 578), S("Artificer's Shard", 435, 578)
        };

        // The big slot in the middle of the tab, for the item that is crafted.
        public static readonly CurrencySlot Item = S("Item slot", 333, 446);
        public const int ItemWidth = 82, ItemHeight = 163;

        static CurrencySlot S(string name, int x, int y) { return new CurrencySlot(name, x, y); }

        public static CurrencySlot Find(string name) { return name == Item.Name ? Item : Currency.FirstOrDefault(c => c.Name == name); }

        // From the 1920x1080 picture to a position on this screen.
        public static Pt Place(int x, int y, Rectangle screen, bool fromRight)
        {
            double k = screen.Height / (double)BaseHeight;
            double px = fromRight ? screen.Width - (BaseWidth - x) * k : x * k;
            return new Pt(screen.Left + (int)Math.Round(px), screen.Top + (int)Math.Round(y * k));
        }

        public static Pt CurrencyPoint(string name, Rectangle screen, bool inFolder)
        {
            CurrencySlot s = Find(name);
            return s == null ? new Pt() : Place(s.X, s.Y + (inFolder ? FolderShift : 0), screen, false);
        }

        public static Pt BagFirst(Rectangle screen) { return Place(1297, 617, screen, true); }
        public static Pt BagLast(Rectangle screen) { return Place(1877, 827, screen, true); }

        // The stash grid of a quad or normal tab.
        public static void StashGrid(int size, Rectangle screen, bool inFolder, out Pt first, out Pt last)
        {
            var c = new WaystoneConfig(); // starts with a quad tab inside a folder
            c.ChangeGridSize(size);
            int up = inFolder ? 0 : FolderShift;
            first = Place(c.GridFirst.X, c.GridFirst.Y - up, screen, false);
            last = Place(c.GridLast.X, c.GridLast.Y - up, screen, false);
        }

        public static bool Near(Pt a, Pt b, Rectangle screen, int atBase)
        {
            double most = atBase * screen.Height / (double)BaseHeight;
            return a.Set && b.Set && Math.Abs(a.X - b.X) <= most && Math.Abs(a.Y - b.Y) <= most;
        }
    }

    // One finished run, for the numbers on the home page.
    public class RunNote
    {
        public string When { get; set; }
        public string What { get; set; }        // "way" or "tab"
        public int Count { get; set; }
        public int Orbs { get; set; }

        public DateTime Time() { DateTime t; return DateTime.TryParse(When, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }

        public static string Ago(DateTime t, DateTime now)
        {
            int days = (now.Date - t.Date).Days;
            return days <= 0 ? "today" : days == 1 ? "yesterday" : days < 7 ? days + " days ago" : "on " + t.ToString("d MMM", CultureInfo.InvariantCulture);
        }

        // Scrolls are not orbs. Only the newest runs are kept, so the settings stay small.
        public static void Add(List<RunNote> all, string what, int count, IDictionary<string, int> used, DateTime now)
        {
            all.Add(new RunNote { When = now.ToString("yyyy-MM-ddTHH:mm:ss"), What = what, Count = count, Orbs = used.Where(u => !u.Key.StartsWith("Scroll")).Sum(u => u.Value) });
            if (all.Count > 200) all.RemoveRange(0, all.Count - 200);
        }
    }

    public class AppSettings
    {
        public TabRef Currency { get; set; }
        public Dictionary<string, Pt> Slots { get; set; }  // only the ones set by hand
        public Pt BagFirst { get; set; }                   // not set = pre-set position
        public Pt BagLast { get; set; }
        public string DepositClick { get; set; }
        public string CopyHotkey { get; set; }
        public Dictionary<string, string> Keys { get; set; } // action -> key, only the changed ones, see Keys.cs
        public int ActionDelayMs { get; set; }
        public int TabWaitMs { get; set; }
        public bool OnTop { get; set; }
        public bool LookForUpdates { get; set; }
        public string LastRun { get; set; }
        public string LastAt { get; set; }                 // its page in the menu
        public List<RunNote> Runs { get; set; }            // oldest first, for the numbers on the home page
        public bool MenuHidden { get; set; }
        public string League { get; set; }                 // for prices, as on the trade site
        public bool InChaos { get; set; }                  // show prices in Chaos Orbs instead of Divine Orbs; everything is saved in Divine Orbs
        public string CraftFolder { get; set; }            // the open folder of the crafting log: CraftFolder.Id, "all", or "" = the one of the league
        public string PriceUnit { get; set; }              // of the market page: chaos, divine or exalted
        public List<string> Pins { get; set; }             // items of the market page whose prices stay in the menu
        public Dictionary<string, string> PinUnits { get; set; } // the price unit of a pin, only if the player chose one
        public List<string> Leagues { get; set; }          // from the currency exchange feed
        public string BookView { get; set; }              // the mod book: list, tiers or levels
        public bool BookSide { get; set; }                // the mod book: tiers on the side instead of in the list
        public int BookLevel { get; set; }                // the mod book: item level, 0 = all
        public bool BookExact { get; set; }               // the trade search of the mod book: exactly these modifiers, not any element
        public bool PriceTotal { get; set; }               // price check: elemental resistance as one total
        public bool PriceImplicit { get; set; }            // and the implicit is part of it
        public List<string> PriceExact { get; set; }       // price check: groups of modifiers where the player changed the normal choice: not "any element", or chaos with the elements
        public List<WheelItem> Wheel { get; set; }         // the quick wheel, clockwise from the top; null = never made
        public int Examples { get; set; }                  // 1 = the first examples of Stash search were taken out, see StashSearch.DropOld
        public List<string> Seen { get; set; }             // guides that were shown, see HubGuide.cs

        public AppSettings()
        {
            var d = new WaystoneConfig();
            Currency = new TabRef();
            Slots = new Dictionary<string, Pt>();
            BagFirst = new Pt(); BagLast = new Pt();
            DepositClick = d.DepositClick; CopyHotkey = d.CopyHotkey;
            ActionDelayMs = d.ActionDelayMs; TabWaitMs = d.TabWaitMs;
            LookForUpdates = true; LastRun = ""; LastAt = ""; Runs = new List<RunNote>(); League = ""; Leagues = new List<string>(); BookView = "list"; BookLevel = 82; PriceExact = new List<string>(); PriceTotal = true; PriceImplicit = true;
            CraftFolder = ""; PriceUnit = "chaos"; Pins = new List<string> { "Currency/CurrencyModValues", "Currency/CurrencyAddModToRare" }; PinUnits = new Dictionary<string, string>();
            Seen = new List<string>(); Keys = new Dictionary<string, string>();
        }

        public bool ByHand(string currency) { Pt p; return Slots.TryGetValue(currency, out p) && p.Set; }

        public Pt Slot(string currency, Rectangle screen)
        {
            return ByHand(currency) ? Slots[currency] : Layout.CurrencyPoint(currency, screen, Currency.Folder.Set);
        }

        public Pt First(Rectangle screen) { return BagFirst.Set ? BagFirst : Layout.BagFirst(screen); }
        public Pt Last(Rectangle screen) { return BagLast.Set ? BagLast : Layout.BagLast(screen); }

        // Gives a crafter the shared part of its settings.
        public void Apply(WaystoneConfig c, IEnumerable<string> orbs, Rectangle screen)
        {
            c.Currency = Currency;
            foreach (string o in orbs) c.OrbSlots[o] = Slot(o, screen);
            c.InvFirst = First(screen); c.InvLast = Last(screen);
            c.DepositClick = DepositClick; c.CopyHotkey = CopyHotkey;
            c.ActionDelayMs = ActionDelayMs; c.TabWaitMs = TabWaitMs;
            var t = c as TabletConfig;
            if (t != null) t.League = League;
            if (c.GridManual) return;
            Pt a, b;
            Layout.StashGrid(c.GridSize, screen, c.Source.Folder.Set, out a, out b);
            c.GridFirst = a; c.GridLast = b;
        }

        // First start of the new app: takes over what the old waystone and tablet windows saved.
        // A position that is close to the pre-set one becomes pre-set.
        public static AppSettings TakeOver(IEnumerable<WaystoneConfig> old, Rectangle screen)
        {
            var s = new AppSettings();
            bool first = true;
            foreach (WaystoneConfig c in old)
            {
                if (!s.Currency.Tab.Set && c.Currency.Tab.Set) s.Currency = c.Currency;
                foreach (KeyValuePair<string, Pt> o in c.OrbSlots)
                    if (o.Value.Set && !s.ByHand(o.Key) && !Layout.Near(o.Value, Layout.CurrencyPoint(o.Key, screen, c.Currency.Folder.Set), screen, 14)) s.Slots[o.Key] = o.Value;
                if (first)
                {
                    if (!Layout.Near(c.InvFirst, Layout.BagFirst(screen), screen, 8) || !Layout.Near(c.InvLast, Layout.BagLast(screen), screen, 8)) { s.BagFirst = c.InvFirst; s.BagLast = c.InvLast; }
                    s.DepositClick = c.DepositClick; s.CopyHotkey = c.CopyHotkey;
                    s.ActionDelayMs = c.ActionDelayMs; s.TabWaitMs = c.TabWaitMs;
                }
                first = false;
                KeepGrid(c, screen);
            }
            return s;
        }

        // A stash grid that is neither the pre-set one nor the untouched start value was set by the player.
        static void KeepGrid(WaystoneConfig c, Rectangle screen)
        {
            Pt a, b;
            Layout.StashGrid(c.GridSize, screen, c.Source.Folder.Set, out a, out b);
            var start = new WaystoneConfig();
            start.ChangeGridSize(c.GridSize);
            bool preset = Layout.Near(c.GridFirst, a, screen, 5) && Layout.Near(c.GridLast, b, screen, 5);
            bool untouched = c.GridFirst.P == start.GridFirst.P && c.GridLast.P == start.GridLast.P;
            c.GridManual = c.GridFirst.Set && c.GridLast.Set && !preset && !untouched;
        }
    }

    // Opens the currency tab and hovers every slot, to see if the saved positions are right. Uses nothing.
    public static class SlotCheck
    {
        public class Answer { public string Name, Found; public int Count; public bool Ok; } // Found = null: nothing there

        public static List<Answer> Run(AppSettings s, Rectangle screen, IGame game, Action<string> progress)
        {
            if (!s.Currency.Tab.Set) throw new StopRun("Set the currency tab first.", true);
            if (s.Currency.Folder.Set) { game.Click(s.Currency.Folder.P, ClickKind.Left); game.Pause(s.TabWaitMs); }
            game.Click(s.Currency.Tab.P, ClickKind.Left);
            game.Pause(s.TabWaitMs);
            var list = new List<Answer>();
            string last = null;
            for (int i = 0; i < Layout.Currency.Length; i++)
            {
                string name = Layout.Currency[i].Name;
                progress("Checking slots, " + (i + 1) + " of " + Layout.Currency.Length);
                Point p = s.Slot(name, screen).P;
                string text = game.Read(p, ReadMode.Normal);
                // right after the cursor moves, the game can still answer with the slot before
                if (text != null && text == last) { game.Pause(80); text = game.Read(p, ReadMode.Normal); }
                last = text;
                StackItem it = StackItem.Parse(text);
                list.Add(new Answer { Name = name, Found = it == null ? null : it.Name, Count = it == null ? 0 : it.Count, Ok = it != null && it.Name == name });
            }
            return list;
        }
    }
}
