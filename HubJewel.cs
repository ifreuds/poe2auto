// The gear pages of the hub: Roll, the gear type and base, the result of a run, and the Log. The loop itself is in Jewel.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Rect_ = System.Drawing.Rectangle;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        JewelConfig jewel = new JewelConfig();
        JewelMods jewelMods = new JewelMods(new GearData());
        GearLibrary library = new GearLibrary();
        JewelItem seen;                         // the item that was read or rolled last, null when a base was chosen by hand
        List<JewelRecord> rolled = new List<JewelRecord>(); // the log, oldest first
        string jewelView = "roll", jewelPick;   // roll / log / craft; "start", "gear", "mods", "rate" or "league" while that panel is open
        JewelRecord result;                     // of the last run, until the player goes on
        string resultText = "";
        JewelRecord logAt;                      // picked in the log, null = totals
        int logDays;                            // 0 = all
        string logKind = "";
        bool logMissing;                        // only entries whose prices are missing
        GearOdds runOdds;                       // of the run right now
        int rolls;                              // of the run right now

        static string Div(double v) { return Math.Abs(v) < 0.005 ? "0" : v.ToString(Math.Abs(v) >= 100 ? "0" : "0.##", CultureInfo.InvariantCulture); }
        static string Signed(double v) { return (v > 0.005 ? "+" : "") + Div(v); }
        static string OrbName(string orb, int n) { return n == 1 ? orb : orb + "s"; }

        // ---------- prices: saved in Divine Orbs, shown in the unit the player picked ----------

        double ChaosRate() { double r; return jewel.PerDivine.TryGetValue(ChaosOrbs.Normal, out r) ? r : 0; }
        double ChaosNow() { return app.InChaos ? ChaosRate() : 0; } // 0 = prices are in divine

        // "12 div" or "+180 chaos"
        string Money(double divine, bool sign = false) { return PriceBook.Text(divine, ChaosNow(), sign); }

        // A price that can be typed in the picked unit. Empty = 0. set gets Divine Orbs.
        FrameworkElement MoneyField(string name, double divine, Action<double> set, Brush back = null)
        {
            double chaos = ChaosNow(), each = chaos > 0 ? chaos : 1;
            TextBox b = Ui.Input(divine > 0 ? (divine * each).ToString(divine * each >= 0.1 ? "0.##" : "0.####", CultureInfo.InvariantCulture) : "", s =>
            {
                double v;
                set(double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v / each : 0);
            }, 16, false, back);
            b.Width = 84; b.Height = 38;
            b.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(b, name + (chaos > 0 ? " in chaos" : " in divine"));
            return Ui.Row(b, Icons.Get(chaos > 0 ? ChaosOrbs.Normal : ChaosOrbs.Divine, 26).At(8));
        }


        void OpenJewel()
        {
            if (jewelMods.Kinds.Count == 0) { Toast("gear-data.json is missing. Keep the .json files next to AutoCraft.exe.", null, null); return; }
            Leave();
            jewelPick = "start"; jewelView = "roll"; result = null; resultText = "";
            UseRates(); // the league may have been changed on another page
            FetchRates(false);
            Go("jewel");
        }

        void FetchRates(bool again) { if (!jewel.RateByHand) FetchMarket(again); }

        void JewelPicking() { jewelView = "roll"; result = null; resultText = ""; jewelPick = "mods"; find = ""; }

        FrameworkElement Gear()
        {
            var tabs = Ui.Seg(jewelView, v => { jewelView = v; jewelPick = null; find = ""; result = null; resultText = ""; Go("jewel"); }, "roll", "Roll", "log", "Past rolls").Center();
            tabs.IsEnabled = !running;
            bool craft = jewelView == "craft";
            if (craft && story != null && !running) return StoryPage();
            Button rate = Ui.Ghost(RateText(), () => { Leave(); jewelView = "roll"; result = null; resultText = ""; jewelPick = jewelPick == "rate" ? null : "rate"; find = ""; FetchRates(false); Go("jewel"); });
            rate.HorizontalAlignment = HorizontalAlignment.Right;
            rate.IsEnabled = !running;
            FrameworkElement right = rate;
            if (ChaosRate() > 0)
            {
                Func<bool, string, Button> coin = (chaos, orb) =>
                {
                    bool on = app.InChaos == chaos;
                    Button b = Ui.Raw(Icons.Get(orb, 26), () => { app.InChaos = chaos; Changed(); }, on ? Ui.Picked : Ui.None, Ui.Hover, Ui.Picked, 9, 38, 0);
                    b.Width = 44; b.Opacity = on ? 1 : 0.5; b.ToolTip = "Show all prices in " + (chaos ? "chaos" : "divine");
                    System.Windows.Automation.AutomationProperties.SetName(b, "Prices in " + (chaos ? "chaos" : "divine") + (on ? ", selected" : ""));
                    return b;
                };
                right = Ui.Row(rate, new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(3), Child = Ui.Row(coin(false, ChaosOrbs.Divine), coin(true, ChaosOrbs.Normal)) }.At(6));
                right.HorizontalAlignment = HorizontalAlignment.Right;
                right.IsEnabled = !running;
            }
            var links = Ui.Row(craft && craftAt != null && Story.Worth(craftAt) ? Link("Summary", () => OpenStory(craftAt, true)) : null, craft ? Link("Chaos rolling", () => Visit("roll")) : Link("Crafting log", () => Visit("log")), right);
            links.HorizontalAlignment = HorizontalAlignment.Right;
            return Page(TopBar(craft ? "Crafting log" : "Chaos rolling", craft ? null : tabs, links), running ? Rolling() : jewelView == "log" ? LogPage() : jewelView == "craft" ? CraftPage() : jewelPick == "start" ? StartPage() : jewelPick == "gear" ? GearPage() : result != null || resultText.Length > 0 ? JewelResult() : jewelPick == "mods" ? JewelPicker() : RollPage());
        }

        // ---------- roll ----------

        FrameworkElement RollPage()
        {
            var right = new ContentControl { Focusable = false };
            Action fill = () => right.Content = Ui.Box(jewelPick == "rate" ? Keep("rate", RatePanel()) : jewelPick == "league" ? Keep("jewel-league", LeaguePanel(() => { jewelPick = "rate"; UseRates(); Changed(); })) : Targets(), 28);
            var left = Ui.Col(ItemCard(fill).At(0, 4, 0, 18),
                Ui.Hint("Roll with").At(6, 0, 0, 6),
                Ui.Seg(jewel.Orb, v => { jewel.Orb = v; Changed(); }, ChaosOrbs.Normal, "Chaos", ChaosOrbs.Greater, "Greater", ChaosOrbs.Perfect, "Perfect"),
                Ui.Hint("Stop after").At(6, 14, 0, 6),
                Ui.Seg(jewel.Limit, v => { jewel.Limit = v; Changed(); }, 20, "20", 100, "100", 500, "500", 0, "No limit"),
                Ui.Hint(jewel.Limit == 0 ? "It rolls until it hits or the orbs are out." : jewel.Rate() > 0 ? jewel.Limit + " orbs cost about " + Money(jewel.Limit / jewel.Rate()) + "." : jewel.Limit + " orbs at most, then it asks you.").At(6, 6, 0, 16));
            List<string> missing = JewelMissing();
            Button start = missing.Count == 0 ? Ui.Primary("Start (" + K("start") + ")", StartJewel) : Ui.Primary(missing[0], () => JewelFix(missing[0]));
            start.HorizontalAlignment = HorizontalAlignment.Stretch;
            left.Children.Add(start);
            left.Children.Add(Ui.Hint("Put " + jewelMods.Kind(jewel.Kind).Phrase() + " in the middle slot of the currency tab first. It must be rare.").At(6, 10));
            fill();
            return TwoParts(Keep("jewel-left", left), right);
        }

        // ---------- the item ----------

        FrameworkElement StartPage()
        {
            Func<string, string, FrameworkElement> step = (n, s) => Ui.Columns(new double[] { 30, 0 }, Ui.Text(n, 18, Ui.Ember, true), Ui.Text(s, 16)).At(0, 0, 0, 14);
            var steps = Ui.Col(step("1", "Open the currency tab in the game"), step("2", "Put your item in the middle slot"), step("3", "Click here or press " + K("start")));
            steps.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement how = Ui.Columns(new double[] { 256, 20, 0 }, Icons.Own("currency-tab.jpg", 256), null, steps).At(28, 28, 20);
            how.VerticalAlignment = VerticalAlignment.Top;
            var cards = Ui.Columns(new double[] { 0, 20, 0 },
                Card("Auto detect the item", "The mouse only moves to the item and copies it. It does not click.", ReadItem, how),
                null,
                Card("Choose a base", "Pick it from the list and type the item level.", () => { jewelPick = "gear"; Render(); }, Icons.Art(Book.Face(jewelMods, "Amulet").Art, 84, true), Icons.Art(BaseNow("Body armour Str").Art, 130, true), Icons.Art(BaseNow("Boots Dex").Art, 96, true).At(-4)));
            Button on = Ui.Second("Go on with " + BaseNow(jewel.Kind).Name + (jewel.Level() > 0 ? ", item level " + jewel.Level() : ""), () => { jewelPick = null; Render(); });
            var g = new Grid { Margin = new Thickness(56, 8, 56, 40) };
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cards.VerticalAlignment = VerticalAlignment.Center;
            on.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(on, 1);
            g.Children.Add(cards); g.Children.Add(on);
            return g;
        }

        // The item that is being worked on. changed: what to build again for another item level.
        FrameworkElement ItemCard(Action changed)
        {
            GearBase now = BaseNow(jewel.Kind);
            var words = Ui.Col(Ui.Text(now.Name, 18, null, true), Ui.Hint(jewelMods.Name(jewel.Kind)), Ui.Hint("Needs " + now.Needs().ToLowerInvariant().Replace(" str", " Str").Replace(" dex", " Dex").Replace(" int", " Int")), Ui.Row(Ui.Text("Item level", 14, Ui.Dim), LevelField(changed).At(10)).At(0, 6));
            words.VerticalAlignment = VerticalAlignment.Center;
            var top = Ui.Columns(new double[] { 104, 0 }, Icons.Art(now.Art, 92, true).At(-4, 0, 12), words);
            Button read = Ui.Second("Auto detect", ReadItem), change = Ui.Second("Change base", () => { jewelPick = "gear"; find = ""; Render(); }), book = Ui.Second("Open in the mod book", () => OpenBook(jewel.Kind, jewel.Level(), now, Seen()));
            read.ToolTip = "Open the currency tab in the game first. This copies the item in the middle slot: base, item level and modifiers.";
            book.ToolTip = "Everything this item can get, with chances, tiers and item levels";
            foreach (Button b in new[] { read, change, book }) { b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Background = Ui.Raised; }
            return Ui.Box(Ui.Col(top, Ui.Columns(new double[] { 0, 8, 0 }, read, null, change).At(0, 12), book.At(0, 8)), 12, Ui.Panel, 16);
        }

        FrameworkElement LevelField(Action changed)
        {
            TextBox b = Ui.Input(jewel.Level() > 0 ? jewel.Level().ToString() : "", s =>
            {
                int v;
                int.TryParse(s.Trim(), out v);
                v = Math.Max(0, Math.Min(100, v));
                if (v == jewel.Level()) return;
                jewel.Levels[jewel.Kind] = v;
                if (changed != null) changed();
            });
            b.Width = 64; b.Height = 36; b.MaxLength = 3;
            b.LostFocus += delegate { Save(); };
            b.ToolTip = "Decides which modifiers and tiers can come. Empty = all of them.";
            System.Windows.Automation.AutomationProperties.SetName(b, "Item level");
            return b;
        }

        // Copies the item in the middle slot of the open currency tab, without a click in the game, and shows what it can roll.
        void ReadItem()
        {
            if (running || demo) return;
            Save();
            if (!app.Currency.Tab.Set) { Toast("Set the currency tab first.", null, null); JewelFix(NoTab); return; }
            Rect_ screen = GameScreen();
            var c = new WaystoneConfig();
            app.Apply(c, ChaosOrbs.All, screen);
            TabRef tabAt = ser.Deserialize<TabRef>(ser.Serialize(app.Currency));
            System.Drawing.Point itemAt = app.Slot(Layout.Item.Name, screen).P;
            logFile = "jewel.log";
            JewelItem got = null;
            Go(c, itemAt, game => { got = new JewelRunner(new JewelConfig { Orb = "" }, jewelMods, game, Log, tabAt, itemAt, itemAt, c.TabWaitMs).ReadOnly(); }, (end, error, time) =>
            {
                if (got == null) { Toast(end ?? "Could not read the item.", "Try again", ReadItem); return; }
                Log("Read: " + got.Summary());
                if (!UseItem(got)) Toast((got.Base.Length > 0 ? got.Base : "This item") + " is not a type that chaos rolling knows.", null, null);
            }, 1);
        }

        bool UseItem(JewelItem it)
        {
            if (it.Kind.Length == 0) return false;
            Remember(it);
            jewelPick = null; result = null; resultText = ""; find = "";
            if (page == "mods") { bookKind = it.Kind; bookItem = it; bookBase = jewelMods.Base(it.Base); bookSection = -1; if (it.Level > 0) app.BookLevel = it.Level; }
            else if (jewelView == "log") jewelView = "roll";
            Save();
            return true;
        }

        void Remember(JewelItem it)
        {
            seen = it;
            jewel.Kind = it.Kind;
            if (it.Level > 0) jewel.Levels[it.Kind] = it.Level;
            GearBase b = jewelMods.Base(it.Base);
            if (b != null) jewel.Bases[it.Kind] = b.Name;
        }

        // The item as it was read, as long as its type is still the one on the page.
        JewelItem Seen() { return seen != null && seen.Kind == jewel.Kind ? seen : null; }

        // ---------- odds ----------

        readonly List<Action> oddsSee = new List<Action>(); // parts of the page that show odds
        GearOdds odds = new GearOdds();
        string oddsKey = "";

        void SeeOdds() { foreach (Action a in oddsSee) a(); }

        GearOdds Odds()
        {
            JewelItem it = Seen();
            if (it != null && (it.Rarity != "Rare" || it.Mods.Count == 0)) it = null;
            string key = string.Join("|", new[] { jewel.Kind, BaseNow(jewel.Kind).Name, jewel.Level().ToString(), jewel.Orb, it == null ? "" : it.Text }.Concat(jewel.Now().Select(w => w.Mod + w.MaxTier)).ToArray());
            if (key == oddsKey) return odds;
            oddsKey = key;
            return odds = GearOdds.For(jewelMods, library, jewel.Kind, BaseNow(jewel.Kind), jewel.Level(), jewel.Orb, jewel.Now(), it);
        }

        static string OneIn(double chance) { double n = 1 / chance; return "1 in " + (n < 9.95 ? n.ToString("0.#", CultureInfo.InvariantCulture) : Math.Round(n).ToString("0")); }
        static string Percent(double part) { double p = part * 100; return p > 0 && p < 0.1 ? "under 0.1%" : p.ToString(p < 10 ? "0.#" : "0", CultureInfo.InvariantCulture) + "%"; }

        FrameworkElement OddsView()
        {
            if (jewel.Now().Count == 0) return null;
            GearOdds o = Odds();
            if (!o.Known)
                return Ui.Box(Ui.Col(Ui.Text(o.Each.Any(e => e < 0) ? "Expected cost: not available" : "These can't land on this item", 16, Ui.Amber, true),
                    Ui.Hint(o.Each.Any(e => e < 0) ? "Nobody has published a weight for what you picked." : "The reason is on each modifier below.")), 16, Ui.Raised, 14);
            double rate = jewel.Rate();
            int n = jewel.Limit > 0 ? jewel.Limit : (int)Math.Ceiling(o.Rolls);
            FrameworkElement tiles = (FrameworkElement)Tiles(
                Tile("Expected cost", rate > 0 ? Money(o.Rolls / rate) : "?", rate > 0 ? "for one hit" : "no exchange rate", Ui.Ember),
                Tile("Expected orbs", Math.Round(o.Rolls).ToString("0"), "for one hit"),
                Tile("Half of all runs", "\u2264 " + Math.Max(1, Math.Ceiling(Math.Log(0.5) / Math.Log(1 - Math.Min(0.999, o.Chance)))).ToString("0"), "orbs until a hit"),
                Tile(n + " orbs hit", Percent(o.Within(n)), "of the time"));
            string from = (o.Estimated ? "Estimate: weights for " + jewelMods.Name(jewel.Kind).ToLowerInvariant() + " are not published, so they come from similar items." : "From community weights on poe2db. The game itself does not publish them.")
                + (o.Rough ? " Rough, because " + o.Unknown + " of " + o.Tiers + " tiers on that side have no weight." : "")
                + (o.Each.Any(e => e < 0) ? " A modifier without a weight is left out." : "")
                + (Seen() != null && Seen().Mods.Count > 0 ? " Counted for the item you read." : " Counted for an item with all modifiers filled.")
                + (jewel.Level() == 0 ? " Type the item level for better numbers: now every tier counts." : "");
            return Ui.Col(tiles, Ui.Hint(from).At(2, 0, 8));
        }

        // Why this item can't roll a modifier, or "". Nothing is hidden for it, only muted.
        string WhyNot(JewelMod m) { return WhyNot(m, jewel.Level(), BaseNow(jewel.Kind), Seen()); }

        static string WhyNot(JewelMod m, int level, GearBase b, JewelItem it)
        {
            int need = m.Tiers[m.Tiers.Count - 1].Level;
            if (level > 0 && need > level) return "Can't roll: needs item level " + need + ", this item has " + level;
            if (GearOdds.Room(b, m.IsPrefix()) == 0) return "Can't roll: this base takes no " + m.Affix;
            JewelRoll fixed_ = it == null ? null : it.Mods.FirstOrDefault(r => r.Kind == "fractured" && r.Mod != null && r.Mod.Groups.Any(g => m.Groups.Contains(g)));
            if (fixed_ != null) return "Can't roll: the fractured modifier blocks it";
            if (it != null && it.Corrupted) return "Can't roll: the item is corrupted";
            return "";
        }

        static readonly Brush Blue = Ui.Hex("#a3a3ff"), Gold = Ui.Hex("#f2dc7e"), Green = Ui.Hex("#8fd694"), Ice = Ui.Hex("#9cc9f0");

        // The item that was read, laid out like the box the game shows for it.
        FrameworkElement ItemSheet(JewelItem it)
        {
            if (it == null) return null;
            GearBase b = jewelMods.Base(it.Base) ?? BaseNow(it.Kind);
            Brush rarity = it.Rarity == "Rare" ? Gold : it.Rarity == "Magic" ? Blue : it.Rarity == "Unique" ? Ui.Amber : Ui.Ink;
            var head = Ui.Col(Ui.Text(it.Name.Length > 0 ? it.Name : it.Base, 26, rarity, true), it.Name.Length > 0 ? Ui.Text(it.Base, 18, rarity) : null,
                Ui.Hint(jewelMods.Name(it.Kind) + ", item level " + it.Level + (it.Requires.Length > 0 ? ". Requires " + it.Requires : "")).At(0, 4, 0, 4));
            foreach (string s in it.Stats)
            {
                int at = s.IndexOf(": ");
                var line = new TextBlock { FontSize = 16, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap };
                line.Inlines.Add(new Run(s.Substring(0, at + 2)));
                line.Inlines.Add(new Run(s.Substring(at + 2)) { Foreground = Ui.Ink, FontWeight = FontWeights.SemiBold });
                head.Children.Add(line.At(0, 1));
            }
            foreach (string s in it.Fixed) head.Children.Add(Ui.Text(s, 16, Blue).At(0, 3));
            string state = it.Corrupted ? "Corrupted" : it.Mirrored ? "Mirrored" : it.Unidentified ? "Unidentified" : "";
            if (state.Length > 0) head.Children.Add(Ui.Text(state, 14, Ui.Ember, true).At(0, 4));
            Func<bool, UIElement> side = prefix =>
            {
                List<JewelRoll> l = it.Mods.Where(x => x.IsPrefix == prefix).ToList();
                int room = it.Rarity == "Rare" ? GearOdds.Room(b, prefix) : 0;
                var p = Ui.Col(Ui.Text((prefix ? "Prefix" : "Suffix") + (room > 0 ? ", " + l.Count + " of " + room : ""), 14, SideColor(prefix), true).At(0, 0, 0, 4));
                foreach (JewelRoll r in l) p.Children.Add(SheetRow(r));
                if (l.Count == 0) p.Children.Add(Ui.Text("None", 16, Ui.Quiet).At(0, 4));
                return p;
            };
            var line2 = new Border { Height = 1, Background = Ui.Track }.At(0, 14, 0, 14);
            return Ui.Box(Ui.Col(Ui.Columns(new double[] { 166, 0 }, Icons.Art(b.Art, 150, true).At(-10), head), line2, Ui.Columns(new double[] { 0, 24, 0 }, side(true), null, side(false))), 20, Ui.Raised, 14).At(0, 0, 0, 24);
        }

        const double LevelWidth = 56;

        // level: the modifier level in front of the tier, 0 = unknown, -1 = not shown. whittled: what an Omen of Whittling does with it
        static FrameworkElement SheetRow(JewelRoll r, int level = -1, string whittled = "")
        {
            var tier = Ui.Text(r.Tier > 0 ? "T" + r.Tier : "T?", 14, r.Tier == 1 ? Ui.Amber : Ui.Ink, true).Center();
            var badge = new Border { Background = Ui.Picked, CornerRadius = new CornerRadius(6), Width = 36, Height = 24, Child = tier, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            string kind = r.Kind.Length > 0 ? char.ToUpperInvariant(r.Kind[0]) + r.Kind.Substring(1) : "";
            var words = new StackPanel();
            foreach (string s in r.Seen.Split(new[] { " / " }, StringSplitOptions.None)) words.Children.Add(Ui.Text(s, 16, Blue));
            if (r.Shown.Length > 0) words.Children.Add(Ui.Hint("Without quality: " + r.Text));
            if (kind.Length > 0) words.Children.Add(Ui.Text(kind, 14, r.Kind.Contains("fractured") ? Ui.Amber : r.Kind.Contains("desecrated") ? Green : Ice, true));
            if (r.Range.Length > 0) words.Children.Add(Ui.Hint("Can be " + r.Range));
            if (r.Mod != null && r.Mod.Tags.Count > 0) words.Children.Add(Ui.Wrap(r.Mod.Tags.Select(t => (UIElement)ModTags.Chip(t)).ToArray()).At(0, 2));
            if (level < 0) return Ui.Columns(new double[] { 0, 44 }, words, badge).At(0, 6, 0, 8);
            bool low = whittled.Length > 0;
            if (low) words.Children.Add(Ui.Row(Icons.Get("Omen of Whittling", 20).At(0, 0, 6), Ui.Text(whittled, 14, Ui.Hex("#ff9a85"), true)).At(0, 3, 0, 1));
            var needs = new Border { Width = 40, Height = 26, CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Top, Background = low ? Ui.Hex("#5a2219") : Ui.None, Child = Ui.Text(level > 0 ? level.ToString() : "?", 18, low ? Ui.Hex("#ffb3a3") : level > 0 ? Ui.Ink : Ui.Quiet, true).Center() };
            needs.ToolTip = level > 0 ? "Modifier level " + level : "The level of this modifier is not in the game data";
            return Ui.Columns(new double[] { 0, LevelWidth, 44 }, words, needs, badge).At(0, 6, 0, 8);
        }

        // The base that was picked or rolled last, or else a common ring, amulet or belt, and the best normal base of the other types.
        GearBase BaseNow(string kind)
        {
            string name;
            GearBase b = jewel.Bases.TryGetValue(kind, out name) ? jewelMods.Base(name) : null;
            return b != null && b.Kind == kind ? b : jewelMods.Kind(kind) != null && jewelMods.Kind(kind).Group == "Jewellery" ? Book.Face(jewelMods, kind) : jewelMods.Bases(kind).FirstOrDefault() ?? new GearBase();
        }

        void UseKind(string kind) { jewel.Kind = kind; seen = null; Changed(); }

        // ---------- gear type and base ----------

        FrameworkElement GearPage()
        {
            GearKind now = jewelMods.Kind(jewel.Kind);
            var types = new StackPanel();
            foreach (IGrouping<string, GearKind> g in jewelMods.Kinds.GroupBy(k => k.Group))
            {
                types.Children.Add(Ui.Hint(g.Key).At(14, types.Children.Count > 0 ? 14 : 4, 0, 6));
                foreach (IGrouping<string, GearKind> t in g.GroupBy(k => k.Type))
                {
                    List<GearKind> parts = t.ToList();
                    bool on = now.Type == t.Key;
                    types.Children.Add(Ui.ListRow(Ui.Columns(new double[] { 50, 0 }, Icons.Gear(Book.Face(jewelMods, (on ? now : parts[0]).Id).Art, t.Key, 32).At(-6), Ui.Text(t.Key, 16, null, on)), on,
                        () => { if (on) return; find = ""; UseKind((parts.FirstOrDefault(k => k.Variant == now.Variant) ?? parts[0]).Id); }, 48).At(0, 0, 4, 2));
                }
            }
            List<GearKind> variants = jewelMods.Kinds.Where(k => k.Type == now.Type).ToList();
            var top = new DockPanel();
            Button done = Ui.Primary("Done", () => { jewelPick = null; find = ""; Render(); }).At(16);
            DockPanel.SetDock(done, Dock.Right);
            var title = Ui.Text(now.Type, 24, null, true);
            DockPanel.SetDock(title, Dock.Left);
            top.Children.Add(done); top.Children.Add(title);
            var rows = new StackPanel();
            string mine = BaseNow(now.Id).Name;
            Action fill = () =>
            {
                rows.Children.Clear();
                string[] words = find.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (IGrouping<string, GearBase> g in jewelMods.Bases(now.Id).Where(b => words.All(w => (b.Name + " " + b.Implicit).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).GroupBy(b => b.Rune()))
                {
                    if (g.Key.Length > 0) rows.Children.Add(Ui.Hint(g.Key).At(14, 16, 0, 6));
                    foreach (GearBase x in g)
                    {
                        GearBase b = x;
                        bool on = b.Name == mine;
                        var text = Ui.Col(Ui.Text(b.Name, 16, null, true), Ui.Hint(b.Needs() + (b.Stats.Length > 0 ? ". " + b.Stats : "")), b.Implicit.Length > 0 ? Ui.Text(b.Implicit, 14, Ui.Ink) : null);
                        text.VerticalAlignment = VerticalAlignment.Center;
                        Button row = Ui.ListRow(Ui.Columns(new double[] { 76, 0, 28 }, Icons.Art(b.Art, 60).At(-8), text, on ? Ui.Line(Ui.Check, 20, Ui.Ember) : null).At(0, 6, 0, 6), on, () => { if (!on) seen = null; jewel.Bases[now.Id] = b.Name; jewelPick = null; find = ""; Changed(); }, 72);
                        System.Windows.Automation.AutomationProperties.SetName(row, b.Name + (on ? ", picked" : ""));
                        rows.Children.Add(row.At(0, 0, 8, 2));
                    }
                }
                if (rows.Children.Count == 0) rows.Children.Add(Ui.Text("Nothing found", 16, Ui.Dim).At(14, 6));
            };
            fill();
            TextBox box = Ui.Input(find, s => { find = s; fill(); }).Renews();
            System.Windows.Automation.AutomationProperties.SetName(box, "Search bases");
            var hint = Ui.Text("Search", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            var search = new Grid();
            search.Children.Add(box); search.Children.Add(hint);
            top.Children.Add(search.At(20));
            var head = Ui.Col(top, variants.Count < 2 ? null : Ui.Seg(now.Id, v => { find = ""; UseKind(v); }, variants.SelectMany(k => new object[] { k.Id, k.Part() }).ToArray()).At(0, 16),
                Ui.Row(Ui.Text("Item level", 16, Ui.Dim), LevelField(null).At(12), Ui.Hint("Decides which modifiers and tiers can come. Leave it empty to see them all.").At(14)).At(2, 14, 0, 14));
            return TwoParts(Keep("gear-types", types), Ui.Box(Page(head, Keep("bases-" + now.Id, rows)), 24));
        }

        const string NoTab = "Set the currency tab", NoMods = "Pick a modifier";

        List<string> JewelMissing()
        {
            var m = new List<string>();
            if (jewel.Now().Count == 0) m.Add(NoMods);
            if (!app.Currency.Tab.Set) m.Add(NoTab);
            return m;
        }

        void JewelFix(string missing)
        {
            if (missing == NoTab) { settingsAt = "currency"; slotAt = null; Go("settings"); return; }
            JewelPicking();
            Render();
        }

        FrameworkElement Targets()
        {
            oddsSee.Clear();
            Func<string, FrameworkElement> side = affix =>
            {
                var p = Ui.Col(Ui.Text(affix == "prefix" ? "Prefix" : "Suffix", 18, SideColor(affix == "prefix"), true).At(2, 0, 0, 10));
                foreach (JewelWanted w in jewel.Now().ToList())
                {
                    JewelMod m = jewelMods.Get(jewel.Kind, w.Mod);
                    if (m != null && m.Affix == affix) p.Children.Add(TargetCard(w, m));
                }
                p.Children.Add(Ui.Add("Add " + affix, () => { JewelPicking(); Render(); }));
                return p;
            };
            var odds = new ContentControl { Focusable = false };
            oddsSee.Add(() => odds.Content = OddsView());
            var top = Ui.Col(Ui.Text("Stop when one of these lands", 24, null, true), Ui.Hint("One hit is enough. Move the slider to ask for a better tier, T1 is the best.").At(0, 4, 0, 14), odds.At(0, 0, 0, 14));
            FrameworkElement both = Ui.Columns(new double[] { 0, 16, 0 }, side("prefix"), null, side("suffix"));
            SeeOdds();
            return Keep("targets-" + jewel.Kind, Ui.Col(ItemSheet(Seen()), top, both).At(0, 0, 8));
        }

        readonly HashSet<string> tiersOpen = new HashSet<string>(); // modifiers whose tiers are all shown

        FrameworkElement TargetCard(JewelWanted w, JewelMod m)
        {
            int n = m.Tiers.Count;
            string why = WhyNot(m);
            List<int> can = GearOdds.TiersAt(m, jewel.Level(), jewel.Orb);
            GearOdds pool = GearOdds.Pool(jewelMods, library, jewel.Kind, jewel.Level(), jewel.Orb, new List<JewelWanted>());
            int best = can.Count > 0 ? can[0] : 1; // better ones need a higher item level
            var tier = Ui.Text("", 14, null, true);
            var table = new StackPanel();
            var range = Ui.Hint("");
            var chance = Ui.Text("", 14, Ui.Ember, true);
            Action see = () =>
            {
                int low = w.Lowest(m);
                tier.Text = low == n && n > 1 ? "Any tier" : low == 1 ? "Only T1" : "T" + low + " or better";
                JewelTier t = m.Tiers[low - 1];
                range.Text = (low > 1 ? "From " : "") + t.Text + ". Needs item level " + t.Level + ".";
                table.Children.Clear();
                if (!tiersOpen.Contains(m.Id())) return;
                for (int i = 0; i < n; i++)
                {
                    int at = i + 1;
                    JewelTier x = m.Tiers[i];
                    bool comes = can.Contains(at);
                    Brush color = comes && at <= low ? Ui.Ink : Ui.Quiet;
                    double part = library.Weight(jewel.Kind, m, at);
                    var weight = Ui.Text(part == 0 ? "no weight" : (part < 0 ? "~" : "") + Weigh(part), 14, color, part != 0).Top();
                    weight.HorizontalAlignment = HorizontalAlignment.Right;
                    Button row = Ui.ListRow(Ui.Columns(new double[] { 36, 0, 70 }, Ui.Text("T" + at, 14, color, true).Top(), Ui.Col(Ui.Text(x.Text, 14, color), Ui.Text("Item level " + x.Level + (comes && part != 0 ? ". " + Shares(pool, m, Math.Abs(part)) : ""), 13, comes ? Ui.Dim : Ui.Amber)), weight).At(0, 4, 4, 4), at == low, () => { w.MaxTier = at == n ? 0 : at; Changed(); }, 32);
                    row.Padding = new Thickness(8, 0, 4, 0);
                    row.ToolTip = "\"" + x.Name + "\", item level " + x.Level + ". " + (comes ? "Click to stop on T" + at + (at > 1 ? " or better." : ".") : jewel.Level() > 0 && x.Level > jewel.Level() ? "Your item has level " + jewel.Level() + ", so it can't roll this tier." : "A " + jewel.Orb + " does not roll this tier.");
                    table.Children.Add(row);
                }
            };
            see();
            oddsSee.Add(() =>
            {
                GearOdds o = Odds();
                int i = jewel.Now().IndexOf(w);
                double e = i >= 0 && i < o.Each.Length ? o.Each[i] : 0;
                chance.Text = why.Length > 0 ? why : e > 0 ? OneIn(e) + " orbs" + (jewel.Rate() > 0 ? ", about " + Money(1 / e / jewel.Rate()) : "") : e < 0 ? "Odds not available, no published weight" : "Can't roll: " + (w.Lowest(m) < best ? "T" + w.Lowest(m) + " needs item level " + m.Tiers[w.Lowest(m) - 1].Level : "no room for it");
                chance.Foreground = e > 0 ? Ui.Ember : Ui.Amber;
            });
            // the slider only offers tiers that can come
            UIElement slide = n < 2 || n - best < 1 ? null : new Bar("Tier", 0, n - best, 1, n - Math.Max(best, w.Lowest(m)), v => { w.MaxTier = v == 0 ? 0 : n - v; see(); SeeOdds(); }).At(0, 2, 8);
            bool open = tiersOpen.Contains(m.Id());
            Button tiers = Ui.Ghost(open ? "Hide tiers" : "Show all " + n + " tiers", () => { if (!tiersOpen.Remove(m.Id())) tiersOpen.Add(m.Id()); Render(); });
            var card = Ui.Box(Ui.Col(Ui.Split(Ui.Text(m.Text), Ui.Icon(Ui.Cross, "Remove", () => { jewel.Now().Remove(w); Changed(); })), tier, slide, range.At(0, 0, 8, 4), chance.At(0, 0, 8, 2), n < 2 ? null : tiers.At(-12), table.At(-8, 0, 0, 8)), 0, Ui.Raised, 14);
            card.Padding = new Thickness(16, 4, 6, 12);
            if (why.Length > 0) { tier.Opacity = 0.5; range.Opacity = 0.5; }
            return card.At(0, 0, 0, 10);
        }

        FrameworkElement JewelPicker()
        {
            List<JewelWanted> now = jewel.Now();
            var body = new ContentControl { Focusable = false };
            Action fill = null;
            body.SizeChanged += delegate(object o, SizeChangedEventArgs e) { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 24) fill(); };
            fill = () =>
            {
                Func<JewelMod, bool> on = m => now.Any(w => w.Mod == m.Id());
                Action<JewelMod> pick = m => { if (now.RemoveAll(w => w.Mod == m.Id()) == 0) now.Add(new JewelWanted { Mod = m.Id() }); Save(); fill(); };
                ModSet set = SetOf(jewel.Kind, jewel.Level(), BaseNow(jewel.Kind), Seen(), jewel.Orb, find);
                double each = (body.ActualWidth > 0 ? body.ActualWidth : 1084) / 2 - 80;
                body.Content = Halves(ModList(true, set, each, on, pick, null), ModList(false, set, each, on, pick, null));
            };
            fill();
            TextBox box = Ui.Input(find, s => { find = s; fill(); }).Renews();
            System.Windows.Automation.AutomationProperties.SetName(box, "Search modifiers");
            box.Loaded += delegate { box.Focus(); };
            var hint = Ui.Text("Search", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            var search = new Grid();
            search.Children.Add(box); search.Children.Add(hint);
            var top = new DockPanel();
            Button done = Ui.Primary("Done", () => { jewelPick = null; find = ""; Changed(); }).At(16);
            var title = Ui.Text(jewelMods.Name(jewel.Kind) + " modifiers", 24, null, true);
            DockPanel.SetDock(done, Dock.Right); DockPanel.SetDock(title, Dock.Left);
            top.Children.Add(done); top.Children.Add(title); top.Children.Add(search.At(20));
            string how = "Click a line to pick it. The arrow shows its tiers." + (jewelMods.For(jewel.Kind).Any(m => library.Weight(jewel.Kind, m, 1) < 0) ? " Weights for this type are estimates from similar items." : "");
            return PickPage(Page(Ui.Col(top, Ui.Hint(how).At(2, 10, 0, 14)), body));
        }

        // ---------- exchange rate ----------

        string RateText()
        {
            double r = jewel.Rate();
            return r <= 0 ? (fetching ? "Loading the rate" : "Set the exchange rate") : r >= 1 ? "1 divine = " + Div(r) + " " + ShortOrb() : "1 " + ShortOrb() + " = " + Div(1 / r) + " divine";
        }

        string ShortOrb() { return jewel.Orb.Replace(" Orb", "").ToLowerInvariant(); }

        FrameworkElement RatePanel()
        {
            string when = jewel.RateByHand ? "Typed in by you." : jewel.RateTime.Length > 0 ? "From the in-game currency exchange, " + jewel.RateTime + "." : "";
            var p = Ui.Col(
                Ui.Split(Ui.Text("Exchange rate", 24, null, true), Ui.Primary("Done", () => { jewelPick = null; Changed(); })),
                Ui.Hint("It is saved with every item, so the log knows what your orbs were worth at that time.").At(0, 6, 0, 22));
            p.Children.Add(Ui.Field("Source", Ui.Seg(jewel.RateByHand, v => { jewel.RateByHand = v; UseRates(); FetchRates(false); Changed(); }, false, "Live market", true, "My own")));
            if (!jewel.RateByHand)
            {
                Button league = Ui.Second(app.League.Length > 0 ? app.League : "Choose your league", () => { jewelPick = "league"; Render(); });
                p.Children.Add(Ui.Field("League", league));
                if (jewel.Rate() > 0 && app.League.Length > 0 && jewel.League != app.League)
                    p.Children.Add(Ui.Text("No rates for " + app.League + " yet. These are from " + jewel.League + ". For a private league, choose My own and type yours.", 14, Ui.Amber).At(116, 0, 0, 16));
            }
            foreach (string o in ChaosOrbs.All)
            {
                string orb = o;
                double r;
                jewel.PerDivine.TryGetValue(orb, out r);
                UIElement value;
                if (jewel.RateByHand)
                {
                    TextBox b = Ui.Input(r > 0 ? r.ToString("0.###", CultureInfo.InvariantCulture) : "", s =>
                    {
                        double v;
                        jewel.PerDivine[orb] = double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0;
                    });
                    b.Width = 100;
                    System.Windows.Automation.AutomationProperties.SetName(b, orb + " for 1 divine");
                    value = b;
                }
                else value = Ui.Text(r > 0 ? Div(r) : "No trades", 18, r > 0 ? Ui.Ink : Ui.Dim, true);
                p.Children.Add(Ui.Row(Icons.Get(ChaosOrbs.Divine, 34), Ui.Text("1  =", 16, Ui.Dim).At(10, 0, 14), value, Icons.Get(orb, 34).At(12, 0, 10), Ui.Text(orb, 16, Ui.Dim)).At(116, 0, 0, 14));
            }
            if (!jewel.RateByHand)
                p.Children.Add(Ui.Row(Ui.Second(fetching ? "Loading" : "Refresh", () => { FetchRates(true); Render(); }), Ui.Hint(marketProblem.Length > 0 ? marketProblem : when).At(14)).At(116, 6));
            return p;
        }

        void UseRates()
        {
            if (market == null || market.Count == 0 || jewel.RateByHand) return;
            Market.Rates r = market.FirstOrDefault(m => m.League == app.League);
            if (r == null) return; // private, or no trades: the old rate is kept
            jewel.League = r.League;
            jewel.PerDivine = new Dictionary<string, double>(r.PerDivine);
            jewel.RateTime = marketTime.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        }

        // ---------- run ----------

        void StartJewel()
        {
            if (running || demo) return;
            // never put chaos orbs on an item that is being crafted by hand
            if (jewelView == "craft") { Flash("Open Chaos rolling first, then press " + K("start") + " to roll.", "", Ui.Amber); return; }
            if (jewelView != "log" && jewelPick == "start") { ReadItem(); return; }
            Save();
            List<string> missing = JewelMissing();
            if (missing.Count > 0) { Flash(missing[0], "", Ui.Amber); JewelFix(missing[0]); return; }
            FetchRates(false);
            JewelConfig run = ser.Deserialize<JewelConfig>(ser.Serialize(jewel));
            if (run.RateByHand) run.League = app.League;
            Rect_ screen = GameScreen();
            var c = new WaystoneConfig();
            app.Apply(c, ChaosOrbs.All, screen);
            TabRef tabAt = ser.Deserialize<TabRef>(ser.Serialize(app.Currency));
            System.Drawing.Point orbAt = app.Slot(run.Orb, screen).P, itemAt = app.Slot(Layout.Item.Name, screen).P;
            logFile = "jewel.log";
            TrimLogs();
            log.Clear();
            Log("=== START: " + jewelMods.Name(run.Kind) + ", " + run.Orb + ", limit " + run.Limit + " (AutoCraft " + Version + ") ===");
            foreach (JewelWanted w in run.Now()) { JewelMod m = jewelMods.Get(run.Kind, w.Mod); if (m != null) Log("Stops on " + m.Affix + " " + w.Title(m)); }
            result = null; resultText = ""; rolls = 0; jewelPick = null; jewelView = "roll"; runOdds = null;
            JewelRunner x = null;
            Action count = () => { if (runOdds == null && x != null && x.Before != null) runOdds = GearOdds.For(jewelMods, library, run.Kind, jewelMods.Base(x.Before.Base), x.Before.Level, run.Orb, run.Now(), x.Before); };
            DateTime start = DateTime.Now;
            Go(c, tabAt.Tab.P, game =>
            {
                x = new JewelRunner(run, jewelMods, game, Log, tabAt, orbAt, itemAt, c.TabWaitMs);
                x.OnRoll = n => OnUi(delegate
                {
                    if (!running) return;
                    rolls = n;
                    count();
                    double cost = run.Rate() > 0 ? n / run.Rate() : 0;
                    if (strip != null) strip.Say(n + (run.Limit > 0 ? " of " + run.Limit : "") + " orbs" + (cost > 0 ? ", " + Money(cost) : ""), K("stop") + " stops", run.Orb, run.Limit > 0 ? n / (double)run.Limit : 0);
                    if (WindowState != WindowState.Minimized) Render();
                });
                x.Run();
            }, (end, error, time) =>
            {
                if (x != null)
                {
                    if (error && x.Result == "stopped") x.Result = "error";
                    if (!jewel.RateByHand) { run.PerDivine = jewel.PerDivine; run.League = jewel.League; } // it may have been refreshed during the run
                    if (x.Item != null && x.Item.Kind == run.Kind) { Remember(x.Item); count(); }
                    result = JewelLog.Add(rolled, x, run, jewelMods, start, (int)time.TotalSeconds, end, runOdds);
                }
                bool hit = x != null && x.Result == "hit";
                resultText = hit ? "" : end ?? "Stopped";
                if (result != null) app.LastAt = "roll";
                if (result != null) app.LastRun = result.Base + ", " + result.Spent + " " + OrbName(result.Orb, result.Spent) + (hit ? ", hit" : ", no hit");
                Save();
                Flash(hit ? x.Hit.ToString() : resultText, hit ? "Hit after " + result.Spent : "Stopped", hit ? Ui.Ember : Ui.Amber);
            });
        }

        FrameworkElement Rolling()
        {
            var p = Ui.Col(Icons.Art(BaseNow(jewel.Kind).Art, 96, true), Ui.Text("Rolling", 18, Ui.Ember, true).Center().At(0, 14), Ui.Text(rolls.ToString(), 72, null, true).Center(),
                Ui.Text(jewel.Limit > 0 ? "of " + jewel.Limit + " orbs" : "orbs", 16, Ui.Dim).Center(), runOdds != null && runOdds.Known ? Ui.Hint("Expected: about " + Math.Round(runOdds.Rolls)).Center().At(0, 4) : null, Ui.Second("Stop (" + K("stop") + ")", () => stopFlag = true).Center().At(0, 30));
            p.VerticalAlignment = VerticalAlignment.Center;
            return p;
        }

        FrameworkElement JewelResult()
        {
            JewelRecord r = result;
            bool hit = r != null && r.IsHit() && resultText.Length == 0;
            var p = new StackPanel { MaxWidth = 780 };
            if (hit)
            {
                p.Children.Add(Ui.Columns(new double[] { 120, 0 }, Icons.Art(ArtOf(r), 100, true).At(-8), Ui.Col(Ui.Text("Hit after " + r.Spent + " " + OrbName(r.Orb, r.Spent), 32, null, true), Ui.Text(r.Hit, 20, Ui.Ember, true).At(0, 6))));
                p.Children.Add(Ui.Row(Ui.Primary("Roll the next one (" + K("start") + ")", StartJewel), Ui.Second("Change what to stop on", LeaveResult).At(12)).At(0, 24, 0, 4));
                p.Children.Add(Ui.Hint("Take this one out and put the next one in the middle slot first.").At(2, 6, 0, 22));
            }
            else
            {
                p.Children.Add(Message(Ui.Amber, resultText, r != null ? "Continue goes on with the same item and the same entry in the log." : "", Ui.Primary((r != null ? "Continue (" : "Try again (") + K("start") + ")", StartJewel).At(24)).At(0, 0, 0, 14));
                p.Children.Add(Ui.Ghost("Change what to stop on", LeaveResult).At(0, 0, 0, 14));
            }
            if (r != null) p.Children.Add(RecordView(r, false));
            p.Children.Add(Ui.Ghost(details ? "Hide details" : "Show details", () => { details = !details; Render(); }).At(0, 14));
            if (details)
            {
                string text = log.Text(logFile);
                p.Children.Add(Ui.Box(new TextBox { Text = text, IsReadOnly = true, Background = Ui.None, Foreground = Ui.Dim, BorderThickness = new Thickness(0), FontSize = 14, TextWrapping = TextWrapping.Wrap }, 20).At(0, 12));
            }
            return Ui.Scroll(p.At(24, 24, 24, 40));
        }

        void LeaveResult() { result = null; resultText = ""; Render(); }

        // ---------- log ----------

        static FrameworkElement Tile(string name, string value, string small, Brush color = null)
        {
            int unit = value.EndsWith(" chaos") || value.EndsWith(" div") ? value.LastIndexOf(' ') : -1; // the unit is smaller than the number
            var v = Ui.Text(unit < 0 ? value : value.Substring(0, unit), 26, color, true);
            if (unit >= 0) v.Inlines.Add(new Run(value.Substring(unit)) { FontSize = 16 });
            v.TextWrapping = TextWrapping.NoWrap;
            return Ui.Box(Ui.Col(Ui.Hint(name), v.At(0, 4, 0, 2), Ui.Hint(small)), 16, Ui.Raised, 14).At(0, 0, 10, 10);
        }

        static UIElement Tiles(params FrameworkElement[] tiles)
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            foreach (FrameworkElement t in tiles) g.Children.Add(t);
            return g;
        }

        static Brush Gain(double v) { return v < -0.005 ? Ui.Amber : v > 0.005 ? Green : Ui.Ink; }

        // Everything about one item. Prices can be changed later, for example after it was sold.
        FrameworkElement RecordView(JewelRecord r, bool inLog)
        {
            var tiles = new ContentControl { Focusable = false };
            var status = new ContentControl { Focusable = false };
            var label = Ui.Text("", 16, Ui.Dim);
            CraftRecord craft = CraftOf(r);
            Action see = null;
            see = () =>
            {
                string now = r.Now();
                double odds = r.Expected(), each = r.Spent > 0 ? r.SpentDivine / r.Spent : 0;
                tiles.Content = Tiles(
                    Tile("Orbs used", r.Spent.ToString(), odds > 0 ? "expected " + Math.Round(odds) : Duration(TimeSpan.FromSeconds(r.Seconds))),
                    Tile("They cost", r.NoRate() ? "?" : Money(r.SpentDivine), r.NoRate() ? "no exchange rate" : odds > 0 ? "expected " + Money(odds * each) : "all orbs"),
                    craft != null ? Tile("Break-even at", Money(craft.Spent()), "all steps") : Tile("Break-even at", r.NoRate() ? "?" : Money(r.Cost + r.SpentDivine), "base and orbs"),
                    craft != null ? Tile("Status", StatusName(craft.Status), craft.Worth > 0 ? Money(craft.Profit(), true) : "in the crafting log") :
                    Tile(now == JewelRecord.Missing ? "Profit" : now == JewelRecord.Unsold ? "Profit if sold" : r.Profit() < -0.005 ? "Loss" : "Profit", now == JewelRecord.Missing || r.NoRate() ? "?" : Money(r.Profit(), true), now == JewelRecord.Missing ? "fill in below" : "after all costs", now == JewelRecord.Missing ? Ui.Dim : Gain(r.Profit())));
                status.Content = Ui.Row(Ui.Seg(now, v => { r.Status = v; see(); Save(); }, JewelRecord.Unsold, "Not sold yet", JewelRecord.Sold, "Sold", JewelRecord.Kept, "Kept or junk"), now == JewelRecord.Missing ? Ui.Row(Ui.Dot(Ui.Amber), Ui.Text("Input missing", 14, Ui.Amber).At(8)).At(14) : null);
                label.Text = now == JewelRecord.Unsold ? "Asking price" : "Sold for";
            };
            see();
            var p = Ui.Col(tiles);
            if (craft == null) p.Children.Add(Ui.Box(Ui.Col(status, Ui.Wrap(
                Ui.Row(Ui.Text("Base cost", 16, Ui.Dim), MoneyField("Base cost", r.Cost, v => { r.Cost = v; see(); }, Ui.Picked).At(10)).At(0, 0, 32),
                Ui.Row(label, MoneyField("Sold for", r.Worth, v => { r.Worth = v; if (v > 0 && r.Now() == JewelRecord.Missing) r.Status = JewelRecord.Sold; see(); }, Ui.Picked).At(10))).At(4, 12)), 16, Ui.Raised, 14).At(0, 0, 10, 10));
            var mods = new StackPanel();
            foreach (string s in r.Mods.OrderBy(m => m))
            {
                string text = s.Length > 2 ? s.Substring(2) : s;
                bool good = r.IsHit() && text == r.Hit;
                mods.Children.Add(Ui.Columns(new double[] { 64, 0 }, Ui.Text(s.StartsWith("P") ? "Prefix" : "Suffix", 14, SideColor(s.StartsWith("P"))), Ui.Text(text, 16, good ? Ui.Ember : Ui.Ink, good)).At(0, 3));
            }
            p.Children.Add(Ui.Box(mods, 18, Ui.Raised, 14).At(0, 0, 10, 10));
            Button go = Ui.Second(craft != null ? "Open in the crafting log" : "Keep crafting, log the steps", () => CraftFrom(r));
            p.Children.Add(go.At(0, 4, 0, 14));
            if (!inLog) return p;
            TextBox note = Ui.Input(r.Note, s => r.Note = s);
            note.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(note, "Note");
            p.Children.Add(Ui.Field("Note", note.At(0, 0, 10)));
            if (r.Wanted.Count > 0) p.Children.Add(Ui.Field("Looked for", Ui.Text(string.Join("\n", r.Wanted.ToArray()), 14)));
            p.Children.Add(Ui.Field("Rate", Ui.Text(r.PerDivine > 0 ? "1 divine = " + Div(r.PerDivine) + " " + r.Orb + (r.League.Length > 0 ? ", " + r.League : "") : "Unknown", 14)));
            return p;
        }

        // An item that went on in the crafting log keeps its prices and status there, so they are asked for only once.
        CraftRecord CraftOf(JewelRecord r) { return crafts.FirstOrDefault(c => c.Of(r)); }
        bool Waits(JewelRecord r) { return r.Now() == JewelRecord.Missing && CraftOf(r) == null; }

        string TypeOf(string kind) { GearKind k = jewelMods.Kind(kind); return k == null ? "" : k.Type; }
        string ArtOf(JewelRecord r) { return (jewelMods.Base(r.Base) ?? BaseNow(r.Kind)).Art; }
        string GroupOf(JewelRecord r) { GearKind k = jewelMods.Kind(r.Kind); return k == null ? "Other" : k.Group; }

        static string Ended(JewelRecord r) { return r.IsHit() ? r.Hit : r.Result == "out" ? "Out of orbs" : r.Result == "limit" ? "Limit reached" : r.Result == "error" ? "Stopped by a problem" : "Stopped by you"; }

        FrameworkElement LogPage()
        {
            List<JewelRecord> shown = rolled.Where(r => (!logMissing || Waits(r)) && (logKind.Length == 0 || GroupOf(r) == logKind) && (logDays == 0 || r.Time() >= DateTime.Now.Date.AddDays(1 - logDays))).Reverse().ToList();
            if (logAt != null && !shown.Contains(logAt)) logAt = null;
            List<string> groups = rolled.Select(GroupOf).Distinct().OrderBy(g => jewelMods.Kinds.FindIndex(k => k.Group == g)).ToList();
            var list = Ui.Col(
                Ui.Seg(logDays, v => { logDays = v; Render(); }, 1, "Today", 7, "7 days", 0, "All time").At(0, 4, 0, 8),
                groups.Count < 2 ? null : Ui.Seg(logKind, v => { logKind = v; Render(); }, new object[] { "", "All" }.Concat(groups.SelectMany(g => new object[] { g, g })).ToArray()).At(0, 0, 0, 14),
                logMissing ? Ui.Chip("Input missing", () => { logMissing = false; Render(); }).At(0, 0, 0, 10) : null,
                Ui.ListRow(Ui.Text("Total", 16, null, true), logAt == null, () => { logAt = null; Render(); }, 44).At(0, 0, 0, 6));
            Func<JewelRecord, UIElement> line = r =>
            {
                var words = Ui.Col(Ui.Limit(Ui.Text(r.Base, 16, null, true), 146), Ui.Limit(Ui.Hint(Ended(r)), 146));
                words.VerticalAlignment = VerticalAlignment.Center;
                var g = Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Gear(ArtOf(r), TypeOf(r.Kind), 28).At(-8), words), CraftOf(r) != null ? Ui.Text("Crafting log", 14, Ui.Dim) : r.Now() == JewelRecord.Missing ? Ui.Text("Input missing", 14, Ui.Amber) : r.Now() == JewelRecord.Unsold ? Ui.Text("Not sold yet", 14, Ui.Dim) : Ui.Text(r.NoRate() ? "?" : Money(r.Profit(), true), 16, r.NoRate() ? Ui.Dim : Gain(r.Profit()), true)).At(0, 8, 0, 8);
                return Ui.ListRow(g, r == logAt, () => { logAt = r; Render(); }).At(0, 0, 0, 2);
            };
            FillRows(list, "jewel-log", 58, shown.Take(200).Select(r => (Func<UIElement>)(() => line(r))));
            if (shown.Count > 200) list.Children.Add(Ui.Hint("Only the newest 200 are listed. The total counts all.").At(14, 8));
            return TwoParts(Keep("jewel-log", list), Ui.Box(logAt != null ? Keep("record", RecordPage(logAt)) : TotalPage(shown), 28));
        }

        FrameworkElement RecordPage(JewelRecord r)
        {
            string when = r.Time().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
            var top = Ui.Split(Ui.Col(Ui.Text(r.Base, 24, null, true), Ui.Hint(when + ", " + jewelMods.Name(r.Kind) + ", item level " + r.Level + ", " + Ended(r))), Ui.Icon(Ui.Bin, "Delete this entry", () =>
            {
                int at = rolled.IndexOf(r);
                rolled.Remove(r); logAt = null;
                Changed();
                Toast("Entry deleted: " + r.Base, "Undo", () => { rolled.Insert(Math.Min(at, rolled.Count), r); logAt = r; Changed(); });
            }));
            return Ui.Col(top.At(0, 0, 8, 18), RecordView(r, true)).At(0, 0, 4);
        }

        FrameworkElement TotalPage(List<JewelRecord> l)
        {
            if (l.Count == 0) return Ui.Text(rolled.Count == 0 ? "Nothing here yet. Every item you roll is added by itself." : "Nothing in this selection.", 16, Ui.Dim).Center();
            JewelTotals t = JewelTotals.Of(l, r => CraftOf(r) != null);
            var p = Ui.Col(Ui.Text(l.Count + (l.Count == 1 ? " item" : " items"), 24, null, true).At(0, 0, 0, 18),
                Tiles(
                    Tile(t.Profit < -0.005 ? "Loss" : "Profit", t.Done == 0 ? "-" : Money(t.Profit, true), t.Done == 0 ? "nothing sold yet" : t.Done + " finished", Gain(t.Profit)),
                    Tile("Average per item", t.Done == 0 ? "-" : Money(t.PerItem, true), "finished ones", Gain(t.PerItem)),
                    Tile("Hits", t.Hits + " of " + l.Count, (100 * t.Hits / l.Count) + "%"),
                    Tile("Orbs for one hit", t.Hits == 0 ? "-" : Div(Math.Round(t.Spent / (double)t.Hits, 1)), t.Expected > 0 ? "expected " + Math.Round(t.Expected) : t.Hits == 0 ? "no hit yet" : "on average"),
                    Tile("Orbs used", t.Spent.ToString(), t.OddsHits > 0 ? "should bring " + Div(Math.Round(t.OddsHits, 1)) + (Math.Round(t.OddsHits, 1) == 1 ? " hit" : " hits") : "all kinds"),
                    Tile("They cost", Money(t.SpentDivine), t.Expected > 0 && t.Spent > 0 ? "expected per hit " + Money(t.Expected * t.SpentDivine / t.Spent) : "all orbs"),
                    Tile("Bases cost", Money(t.Cost), "before rolling"),
                    Tile("Sold for", Money(t.Worth), t.Unsold > 0 ? "still for sale: " + Money(t.Asked) : "all sold items")));
            if (t.Missing > 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(4, 0, 12), Ui.Text(t.Missing + (t.Missing == 1 ? " item waits" : " items wait") + " for prices and " + (t.Missing == 1 ? "is" : "are") + " not in the profit yet.", 14), logMissing ? null : Ui.Ghost("Show", () => { logMissing = true; Render(); }).At(6)).At(0, 6));
            if (t.Moved > 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Dim).At(4, 0, 12), Ui.Text(t.Moved + (t.Moved == 1 ? " item goes" : " items go") + " on in the crafting log. The profit is counted there.", 14)).At(0, 6));
            if (t.NoRate > 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(4, 0, 12), Ui.Text(t.NoRate + (t.NoRate == 1 ? " item was" : " items were") + " rolled without an exchange rate, so the orbs count as free.", 14)).At(0, 10));
            p.Children.Add(Ui.Hint("The log is only on this PC, in jewel-log.json next to AutoCraft.exe.").At(4, 14));
            return Keep("jewel-total", p);
        }
    }
}
