// The page Stash search: build a text for the search box of the game's stash, save it with a name, copy it with one click.
// The texts come from Search.cs, the saved ones are in searches.json next to the app.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub
    {
        const string SearchIcon = "M10.5,4.5 A6,6 0 1 1 10.49,4.5 M15,15 L20,20", PenIcon = "M5,19 L6,15 L15.5,5.5 L18.5,8.5 L9,18 Z M13.5,7.5 L16.5,10.5";
        const string SearchFile = "searches.json";
        static readonly Brush WantBack = Ui.Hex("#1f4a33"), WantInk = Ui.Hex("#a9ecbd"), AvoidBack = Ui.Hex("#5a2a22"), AvoidInk = Ui.Hex("#ffc2b4");
        static readonly string[,] PropNames = { { "Waystone Drop Chance", "Drop chance" }, { "Item Rarity", "Item rarity" }, { "Pack Size", "Pack size" }, { "Monster Rarity", "Monster rarity" }, { "Monster Effectiveness", "Effectiveness" } };

        SearchBook searchBook = new SearchBook();
        List<StashSearch> searches = new List<StashSearch>();
        readonly Dictionary<string, StashSearch> searchNow = new Dictionary<string, StashSearch>(); // what is on the page, for each kind
        string searchKind = StashSearch.Way, searchFind = "";
        StashSearch searchOpen;   // the saved one that is being changed
        bool searchNaming, searchInWheel;
        object searchCopied;      // the saved one, or "now" for the one on the page
        bool searchesRead;        // they come from the file
        int searchTurn;           // a new list of modifiers stops the one that is still being drawn
        Action searchMark = () => { }; // draws the saved ones and the Copy button again

        StashSearch SearchNow()
        {
            StashSearch s;
            if (!searchNow.TryGetValue(searchKind, out s)) searchNow[searchKind] = s = new StashSearch { Kind = searchKind };
            return s;
        }

        void LoadSearches(ref string problem)
        {
            searchBook = Read<SearchBook>("search-mods.json", ref problem) ?? searchBook;
            if (searchBook.Way.Count == 0 && problem == null) problem = "search-mods.json is missing. Keep the .json files next to AutoCraft.exe.";
            List<StashSearch> saved = demo ? StashSearch.Samples(searchBook) : Read<List<StashSearch>>(SearchFile, ref problem);
            searchesRead = saved != null;
            searches = saved ?? StashSearch.Examples();
            bool fresh = false;
            foreach (StashSearch s in searches) if (string.IsNullOrEmpty(s.Id)) { s.Id = NewId(); fresh = true; }
            if (fresh) SaveSearches(); // the wheel remembers them
        }

        static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 12); }

        void SaveSearches()
        {
            if (demo) return;
            try { Write(SearchFile, searches); } catch (Exception ex) { Toast("Could not save your searches: " + ex.Message, null, null); }
        }

        // The clipboard belongs to one program at a time, so another one can be in the way for a moment.
        bool PutText(string text)
        {
            if (demo && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return true; // the pictures leave a player's clipboard alone
            for (int i = 0; i < 6; i++)
            {
                try { Clipboard.SetDataObject(text, true); return true; } catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(25); }
            }
            Toast("Another program is using the clipboard. Try again.", null, null);
            return false;
        }

        void CopySearch(string text, object from)
        {
            if (text.Length == 0 || !PutText(text)) return;
            searchCopied = from;
            searchMark();
            After(2500, () => { if (searchCopied != from) return; searchCopied = null; if (page == "search" && !searchNaming) searchMark(); });
        }

        void ShowSearch(StashSearch s)
        {
            searchKind = s.Kind; searchNow[s.Kind] = s.Copy(); searchOpen = s;
            searchFind = ""; searchNaming = false; searchCopied = null; scrolled.Remove("search");
            Render();
        }

        FrameworkElement SearchTop()
        {
            return Ui.Even(Ui.Seg(searchKind, k => { searchKind = k; searchFind = ""; searchNaming = false; searchOpen = null; searchCopied = null; scrolled.Remove("search"); Render(); }, StashSearch.Way, "Waystones", StashSearch.Tab, "Tablets", StashSearch.Gear, "Gear")).Center();
        }

        Button ToWheel()
        {
            Button b = Ui.Raw(Ui.Row(Ui.Line(WheelIcon_, 22, Ui.Ember).At(0, 0, 10), Ui.Text("Quick wheel"), Ui.Text(K("wheel"), 14, Ui.Dim).At(10)), () => Go("wheel"), Ui.Raised, Ui.Hover, Ui.Picked, 12, 44, 16);
            b.HorizontalAlignment = HorizontalAlignment.Right; b.IsEnabled = !running;
            b.ToolTip = "Use your searches in the game with one key";
            AutomationProperties.SetName(b, "Quick wheel");
            return b;
        }

        FrameworkElement SearchPage()
        {
            StashSearch s = SearchNow();
            // the text at the top follows every choice
            TextBox text = Ui.Input("", x => { }, 16, true);
            text.IsReadOnly = true; text.TextWrapping = TextWrapping.Wrap; text.Height = double.NaN; text.MinHeight = 28; text.MaxHeight = 78; text.FontWeight = FontWeights.Normal; text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            AutomationProperties.SetName(text, "Search text");
            TextBlock size = Ui.Hint("");
            Button copy = Ui.Primary(Equals(searchCopied, "now") ? "Copied" : "Copy", () => CopySearch(SearchNow().Build(searchBook), "now")), keep = Ui.Second("Save", () => { searchNaming = true; searchMark(); }), clear = Ui.Second("Clear", () => { searchNow.Remove(searchKind); searchOpen = null; searchNaming = false; Render(); });
            copy.MinWidth = 112;
            Action show = () =>
            {
                string t = s.Build(searchBook);
                int over = t.Length - StashSearch.Most, lost = s.Lost(searchBook);
                text.Text = t.Length > 0 ? t : "Choose something below. The regex appears here.";
                text.FontFamily = t.Length > 0 ? new FontFamily("Consolas") : Ui.Font;
                text.Foreground = t.Length > 0 ? Ui.Ink : Ui.Dim;
                size.Text = over > 0 ? "Too long by " + over + ". The game takes " + StashSearch.Most + " characters, so take something out." : lost > 0 ? lost + (lost == 1 ? " modifier" : " modifiers") + " of this search no longer exists in the game." : t.Length + " of " + StashSearch.Most + " characters";
                size.Foreground = over > 0 || lost > 0 ? Ui.Amber : Ui.Dim;
                copy.IsEnabled = t.Length > 0 && over <= 0; keep.IsEnabled = t.Length > 0 && over <= 0; clear.IsEnabled = t.Length > 0 || s.Want.Count + s.Avoid.Count > 0;
            };
            show();
            var buttons = Ui.Row(clear.At(12), keep.At(10), copy.At(10));
            buttons.VerticalAlignment = VerticalAlignment.Center;
            var result = Ui.Box(Ui.Split(Ui.Col(text, size.At(8, 4)), buttons), 14, null, 18);

            // a choice only draws its own part again, because the whole page is slow
            Border filter = new Border(), saved = new Border { Child = SavedSearches() };
            Action again = null;
            again = () => { filter.Child = SearchFilter(s, show, again); show(); };
            again();
            searchMark = () => { ((TextBlock)copy.Content).Text = Equals(searchCopied, "now") ? "Copied" : "Copy"; saved.Child = SavedSearches(); };
            var left = Page(Ui.Col(result, filter.At(0, 12, 0, 12)), SearchMods(s, show));
            return Ui.Columns(new double[] { 0, 14, Wide() > 1500 ? 396 : 330 }, left, null, saved).At(24, 4, 24, 24);
        }

        static TextBox Digits(int value, string name, double width, Action<int> set, Brush fill = null)
        {
            TextBox b = null;
            b = Ui.Input(value > 0 ? value.ToString() : "", x =>
            {
                string only = new string(x.Where(c => c >= '0' && c <= '9').Take(3).ToArray());
                if (only != x) { b.Text = only; b.CaretIndex = only.Length; return; } // comes back here with the clean text
                set(only.Length > 0 ? int.Parse(only) : 0);
            }, 16, false, fill);
            b.Width = width; b.Height = 38;
            AutomationProperties.SetName(b, name);
            return b;
        }

        // A box with a grey word in it while it is empty.
        static Grid WithHint(TextBox box, string hint, double left)
        {
            var g = new Grid();
            var h = Ui.Hint(hint).At(left); h.IsHitTestVisible = false; h.VerticalAlignment = VerticalAlignment.Center; h.TextWrapping = TextWrapping.NoWrap;
            Action see = () => h.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            g.Children.Add(box); g.Children.Add(h);
            return g;
        }

        FrameworkElement SearchFilter(StashSearch s, Action show, Action again)
        {
            Func<string, UIElement, FrameworkElement> part = (name, what) => Ui.Col(Ui.Hint(name).At(2, 0, 0, 5), what).At(0, 0, 22, 8);
            var all = Ui.Wrap();
            if (s.Kind == StashSearch.Way)
            {
                var row = Ui.Row();
                foreach (int t in new[] { 14, 15, 16 })
                {
                    int tier = t;
                    bool on = s.Tiers.Contains(t);
                    Button b = Ui.Raw(Ui.Text("T" + t, 16, on ? Brushes.White : Ui.Dim), () => { if (!s.Tiers.Remove(tier)) s.Tiers.Add(tier); again(); }, on ? Ui.Picked : Ui.None, on ? Ui.Picked : Ui.Hover, Ui.Picked, 9, 38, 14);
                    AutomationProperties.SetName(b, "T" + t + (on ? ", selected" : ""));
                    row.Children.Add(b.At(1, 0, 1));
                }
                all.Children.Add(part("Tier", new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(3), Child = row, HorizontalAlignment = HorizontalAlignment.Left }));
            }
            if (s.Kind != StashSearch.Way)
            {
                // a menu, because all types next to each other leave no room for the modifiers
                bool tab = s.Kind == StashSearch.Tab;
                string any = tab ? "Any tablet" : "Any item";
                Button b = null;
                b = Ui.Second(s.Type.Length > 0 ? s.Type : any, () => TypeMenu(b, s, any, tab ? TabletMods.Types : (IEnumerable<string>)searchBook.Classes));
                AutomationProperties.SetName(b, (tab ? "Tablet: " : "Item type: ") + (s.Type.Length > 0 ? s.Type : "any"));
                b.MinWidth = tab ? 124 : 190;
                all.Children.Add(part(tab ? "Tablet" : "Item type", b));
            }
            if (s.Kind == StashSearch.Tab) all.Children.Add(part("Uses left", Ui.Seg(s.Uses, v => { s.Uses = v; again(); }, "", "Any", StashSearch.Full, "All 10", StashSearch.Part, "1 to 9")));
            all.Children.Add(part("Rarity", Ui.Seg(s.Rarity, v => { s.Rarity = v; again(); }, "", "Any", "Normal", "Normal", "Magic", "Magic", "Rare", "Rare")));
            all.Children.Add(part("Corrupted", Ui.Seg(s.Corrupted, v => { s.Corrupted = v; again(); }, "", "Any", "Yes", "Yes", "No", "No")));
            if (s.Kind != StashSearch.Way) return Ui.Box(all, 14, null, 18);
            var props = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            for (int i = 0; i < PropNames.GetLength(0); i++)
            {
                string id = PropNames[i, 0];
                int now;
                TextBox box = Digits(s.Props.TryGetValue(id, out now) ? now : 0, PropNames[i, 1] + ", from", double.NaN, v => { if (v > 0) s.Props[id] = v; else s.Props.Remove(id); show(); });
                props.Children.Add(Ui.Col(Ui.Hint(PropNames[i, 1] + " from %").At(2, 0, 0, 5), WithHint(box, "any", 15)).At(0, 0, 10));
            }
            return Ui.Box(Ui.Col(all, props), 14, null, 18);
        }

        void TypeMenu(Button at, StashSearch s, string any, IEnumerable<string> types)
        {
            List<string> all = new[] { "" }.Concat(types).ToList();
            PopupList(at, all.Select(c => c.Length > 0 ? c : any).ToList(), all.IndexOf(s.Type), i => { s.Type = all[i]; Render(); });
        }

        static void PopupList(Button at, List<string> names, int now, Action<int> pick)
        {
            var p = new StackPanel();
            var popup = new System.Windows.Controls.Primitives.Popup { PlacementTarget = at, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 6 };
            for (int i = 0; i < names.Count; i++) { int n = i; p.Children.Add(Ui.ListRow(Ui.Limit(Ui.Text(names[i]), 270), i == now, () => { popup.IsOpen = false; pick(n); }, 38)); }
            ScrollViewer list = Ui.Scroll(p); list.MaxHeight = 380;
            popup.Child = new Border { Background = Ui.Panel, BorderBrush = Ui.Track, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Width = 310, Child = list };
            ((FrameworkElement)popup.Child).Resources = Ui.Shared();
            System.Windows.Documents.TextElement.SetFontFamily(popup.Child, Ui.Font);
            popup.IsOpen = true;
        }

        FrameworkElement SearchMods(StashSearch s, Action show)
        {
            StackPanel pre = new StackPanel(), suf = new StackPanel();
            Action fill = () =>
            {
                int mine = ++searchTurn;
                double at;
                scrolled.TryGetValue("search", out at);
                double seen = (at + (double.IsNaN(root.Height) ? root.ActualHeight : root.Height) - 330) / 34; // rows down to the lower edge
                var later = new Queue<Action>();
                string[] words = searchFind.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                pre.Children.Clear(); suf.Children.Clear();
                foreach (SearchMod m in searchBook.For(s.Kind))
                {
                    bool picked = s.Want.Contains(m.Text) || s.Avoid.Contains(m.Text);
                    if (!words.All(w => (m.Text + " " + m.Short).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    if (!picked && s.Type.Length > 0 && s.Kind != StashSearch.Way && !m.Types.Contains(s.Type) && !m.Types.Contains("Any")) continue;
                    // a gear line that can be both stands on both sides, and both rows show the same choice
                    var rows = new List<Border>();
                    Action draw = null;
                    SearchMod mod = m;
                    draw = () => { foreach (Border b in rows) b.Child = SearchRow(s, mod, () => { draw(); show(); }, show); };
                    if (m.Prefix) { var b = new Border { MinHeight = 34 }; rows.Add(b); pre.Children.Add(b); }
                    if (m.Suffix) { var b = new Border { MinHeight = 34 }; rows.Add(b); suf.Children.Add(b); }
                    if (m.Prefix && pre.Children.Count <= seen || m.Suffix && suf.Children.Count <= seen) draw(); else later.Enqueue(draw);
                }
                foreach (StackPanel p in new[] { pre, suf }) if (p.Children.Count == 0) p.Children.Add(Ui.Text(searchFind.Trim().Length > 0 ? "Nothing found" : "None", 16, Ui.Dim).At(10, 6));
                // the rows below the edge follow a few at a time, and a click always goes first
                Action next = null;
                next = () =>
                {
                    if (mine != searchTurn) return;
                    for (int i = 0; i < 6 && later.Count > 0; i++) later.Dequeue()();
                    if (later.Count > 0) Dispatcher.BeginInvoke(next, System.Windows.Threading.DispatcherPriority.Background);
                };
                if (later.Count > 0) Dispatcher.BeginInvoke(next, System.Windows.Threading.DispatcherPriority.Background);
            };
            fill();
            TextBox find = Ui.Input(searchFind, x => { searchFind = x; fill(); }).Renews();
            AutomationProperties.SetName(find, "Find a modifier");
            var which = new Border();
            Action choose = null;
            choose = () => which.Child = Ui.Even(Ui.Seg(s.All, v => { s.All = v; choose(); show(); }, false, "One wanted", true, "All wanted"));
            choose();
            var need = Ui.Row(Ui.Hint("The item needs").At(14, 0, 10), which);
            ((FrameworkElement)need.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            var head = Ui.Col(Ui.Split(WithHint(find, "Find a modifier", 15), need), Halves(Ui.Text("Prefix", 17, SideColor(true), true).At(10), Ui.Text("Suffix", 17, SideColor(false), true).At(10)).At(0, 12, 10, 6));
            return Ui.Box(Page(head, Keep("search", Halves(pre, suf).At(0, 0, 10))), 14, null, 18);
        }

        // One modifier on one line: its name, the lowest roll when it is wanted, and the two choices.
        FrameworkElement SearchRow(StashSearch s, SearchMod m, Action changed, Action show)
        {
            bool want = s.Want.Contains(m.Text), avoid = s.Avoid.Contains(m.Text);
            Func<string, bool, Brush, Brush, Button> pick = (name, on, back, ink) =>
            {
                Button b = Ui.Raw(Ui.Text(name, 14, on ? ink : Ui.Dim), () => { s.Pick(m.Text, name == "Want"); changed(); }, on ? back : Ui.Raised, on ? back : Ui.Hover, Ui.Picked, 8, 28, 7);
                b.FontSize = 14;
                b.VerticalAlignment = VerticalAlignment.Center;
                AutomationProperties.SetName(b, name + ": " + m.Name() + (on ? ", picked" : ""));
                return b.At(6);
            };
            var right = Ui.Row();
            if (want && m.Num.Length > 0)
            {
                int now;
                TextBox low = Digits(s.Min.TryGetValue(m.Text, out now) ? now : 0, "Lowest roll for " + m.Name(), 66, v => { if (v > 0) s.Min[m.Text] = v; else s.Min.Remove(m.Text); show(); }, Ui.Bg);
                low.Height = 28; low.FontSize = 14;
                right.Children.Add(Ui.Hint("from").At(6, 0, 6).Middle());
                right.Children.Add(WithHint(low, m.Rolls(), 14).Middle());
            }
            right.Children.Add(pick("Want", want, WantBack, WantInk));
            right.Children.Add(pick("Don't want", avoid, AvoidBack, AvoidInk));
            TextBlock text = Ui.Text(m.Name(), 15, want || avoid ? Ui.Ink : Ui.Hex("#d6cfd0"));
            text.VerticalAlignment = VerticalAlignment.Center;
            text.ToolTip = m.Text.Replace(" / ", Environment.NewLine);
            return new Border { Background = want || avoid ? Ui.Hex("#1c191a") : Ui.None, CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 3, 4, 3), MinHeight = 34, Child = Ui.Split(text, right) };
        }

        FrameworkElement SavedSearches()
        {
            var list = new StackPanel();
            foreach (StashSearch x in searches)
            {
                StashSearch s = x;
                string text = s.Build(searchBook);
                bool done = searchCopied == s;
                int lost = s.Lost(searchBook);
                string what = done ? "Copied" : lost > 0 ? "Has modifiers that no longer exist" : (s.Kind == StashSearch.Way ? "Waystones" : s.Type.Length > 0 ? s.Kind == StashSearch.Tab ? s.Type + " tablets" : s.Type : s.Kind == StashSearch.Tab ? "Tablets" : "Gear") + ", " + text.Length + " characters";
                TextBlock name = Ui.Text(s.Name, 16, null, true);
                var words = Ui.Col(name, Ui.Text(what, 14, done ? Green : lost > 0 ? Ui.Amber : Ui.Dim));
                words.VerticalAlignment = VerticalAlignment.Center;
                Button row = Ui.ListRow(words.At(0, 8, 106, 8), searchOpen == s, () => CopySearch(text, s), 56);
                row.ToolTip = text;
                AutomationProperties.SetName(row, "Copy " + s.Name);
                // the two small buttons lie on top, because a button inside a button is hard to hit
                bool inWheel = InWheel(s);
                var tools = Ui.Row(Ui.Icon(WheelIcon_, inWheel ? "Take " + s.Name + " out of the quick wheel" : "Put " + s.Name + " in the quick wheel", () => WheelToggle(s), inWheel ? Ui.Ember : null), Ui.Icon(PenIcon, "Change " + s.Name, () => ShowSearch(s)), Ui.Icon(Ui.Bin, "Delete " + s.Name, () =>
                {
                    int at = searches.IndexOf(s);
                    List<WheelItem> had = Wheel_().ToList();
                    searches.Remove(s); if (searchOpen == s) searchOpen = null;
                    bool also = Wheel_().RemoveAll(x_ => x_.Kind == WheelItem.Search && x_.Id == s.Id) > 0;
                    SaveSearches(); WheelChanged();
                    Toast("Deleted: " + s.Name + (also ? ", also from the quick wheel" : ""), "Undo", () => { searches.Insert(Math.Min(at, searches.Count), s); if (also) app.Wheel = had; SaveSearches(); WheelChanged(); });
                }));
                foreach (Button b in tools.Children) { b.Width = 35; b.MinHeight = 38; }
                tools.HorizontalAlignment = HorizontalAlignment.Right; tools.VerticalAlignment = VerticalAlignment.Center;
                var both = new Grid(); both.Children.Add(row); both.Children.Add(tools.At(0, 0, 4));
                list.Children.Add(both.At(0, 0, 0, 2));
            }
            if (searches.Count == 0) list.Children.Add(Ui.Text("Nothing saved yet. Build a search and press Save.", 16, Ui.Dim).At(12, 10));
            var top = Ui.Col(Ui.Text("Saved searches", 18, null, true), Ui.Hint("Click one to copy it. In the game, click the search box and press Ctrl+V.").At(0, 2)).At(12, 6, 8, 10);
            var page_ = Page(top, Keep("saved", list));
            if (searchNaming) { page_.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); FrameworkElement n = SearchName(); Grid.SetRow(n, 2); page_.Children.Add(n); }
            return Ui.Box(page_, 10, null, 18);
        }

        FrameworkElement SearchName()
        {
            string name = searchOpen != null ? searchOpen.Name : "";
            searchInWheel = searchOpen == null || InWheel(searchOpen);
            var wheelRow = new ContentControl { Focusable = false };
            Action show = null;
            show = () => wheelRow.Content = Ui.Split(Ui.Text("Put it in the quick wheel", 15).At(4).Middle(), Ui.Switch("Put it in the quick wheel", searchInWheel, on => { searchInWheel = on; show(); }));
            show();
            TextBox box = Ui.Input(name, x => name = x);
            AutomationProperties.SetName(box, "Name of this search");
            Action keep = () => KeepSearch(name.Trim()), stop = () => { searchNaming = false; Render(); };
            box.Loaded += delegate { box.Focus(); box.SelectAll(); };
            box.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; keep(); } else if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; stop(); } };
            return Ui.Col(new Border { Height = 1, Background = Ui.Hover, Margin = new Thickness(0, 8, 0, 12) }, Ui.Hint("Name").At(4, 0, 0, 5), box, searchOpen != null ? Ui.Hint("A new name makes a second search.").At(4, 6) : null, wheelRow.At(0, 8),
                Ui.Row(Ui.Primary("Keep", keep), Ui.Second("Cancel", stop).At(10)).At(0, 12)).At(6, 0, 6, 6);
        }

        // The same name changes the saved search, another name adds one.
        void KeepSearch(string name)
        {
            StashSearch s = SearchNow().Copy();
            s.Name = name.Length > 0 ? name : (s.Kind == StashSearch.Way ? "Waystones" : s.Kind == StashSearch.Tab ? "Tablets" : s.Type.Length > 0 ? s.Type : "Gear");
            int at = searchOpen != null && searchOpen.Name == s.Name ? searches.IndexOf(searchOpen) : -1;
            if (at >= 0) { s.Id = searchOpen.Id; searches[at] = s; } else { s.Id = NewId(); searches.Add(s); }
            if (searchInWheel != InWheel(s)) { PutInWheel(s, searchInWheel); SaveApp(); }
            searchOpen = s; searchNaming = false;
            SaveSearches(); Render();
        }

        // How long the page needs for its usual clicks, in times.txt next to the pictures.
        void SearchTimes(Action<string> hit)
        {
            var log = new System.Text.StringBuilder();
            Action<string, Action> time = (name, act) =>
            {
                double sum = 0;
                for (int i = 0; i < 4; i++)
                {
                    var w = System.Diagnostics.Stopwatch.StartNew();
                    act(); UpdateLayout(); Dispatcher.Invoke((Action)(() => { }), System.Windows.Threading.DispatcherPriority.Input); // drawn, and ready for the next click
                    if (i > 0) sum += w.Elapsed.TotalMilliseconds;
                    Dispatcher.Invoke((Action)(() => { }), System.Windows.Threading.DispatcherPriority.SystemIdle);
                }
                log.AppendLine(name + ": " + (sum / 3).ToString("0") + " ms");
            };
            page = "home"; time("Home", Render);
            page = "search"; time("Stash search, open", Render);
            foreach (string k in new[] { "Waystones", "Tablets", "Gear" }) time("Stash search, to " + k, () => { searchKind = k == "Gear" ? StashSearch.Way : StashSearch.Gear; Render(); UpdateLayout(); Dispatcher.Invoke((Action)(() => { }), System.Windows.Threading.DispatcherPriority.SystemIdle); var w = System.Diagnostics.Stopwatch.StartNew(); hit(k); UpdateLayout(); log.Append("(" + w.ElapsedMilliseconds + ") "); });
            time("Stash search, a rarity on Gear", () => hit(SearchNow().Rarity == "Magic" ? "Rare" : "Magic"));
            time("Stash search, copy a saved one", () => hit("Copy " + searches[0].Name));
            page = "wheel"; time("Quick wheel, open", Render);
            searchNow.Clear(); searchCopied = null; searchKind = StashSearch.Way;
            System.IO.File.WriteAllText(System.IO.Path.Combine(ShotDir, "times.txt"), log.ToString());
        }

        // Clicks through the page, for the pictures and as a check.
        void DemoSearch(Action<string> take)
        {
            Action<string> hit = name =>
            {
                Dispatcher.Invoke((Action)(() => { }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); // every modifier is drawn
                UpdateLayout(); // the menu has a "Tablets" too, so only the page counts
                Button b = Buttons(((Grid)body.Child).Children[1]).FirstOrDefault(x => AutomationProperties.GetName(x) == name || AutomationProperties.GetName(x) == "" && Texts(x).Any(t => t.Text == name));
                if (b == null) throw new Exception("no button " + name);
                b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            };
            Action<string> press = name => { Render(); hit(name); };
            SearchTimes(hit);
            page = "search"; ShowSearch(searches[1]); take("67-search");
            string[] kinds = { "Tablets", "Gear" };
            root.Width = 1920; root.Height = 1009; take("67-search-big");
            foreach (string k in kinds) { press(k); take("67-search-" + k.ToLowerInvariant() + "-big"); }
            root.Width = MenuWidth + PageWidth; root.Height = 740;
            press("Tablets"); press("All 10"); if (SearchNow().Build(searchBook) != "\"10 use\"") throw new Exception("All 10 gives " + SearchNow().Build(searchBook));
            take("67-search-uses"); root.Width = FoldedWidth + SmallPage; root.Height = 600; take("67-search-uses-small"); root.Width = MenuWidth + PageWidth; root.Height = 740; press("Clear"); press("Gear");
            SearchNow().Type = "Rings"; press("Want: +# to maximum Life");
            if (SearchNow().Build(searchBook) != "\"s: rings\" \"o maximum lif\"") throw new Exception("Want gives " + SearchNow().Build(searchBook));
            TextBox low = Inside<TextBox>(this).First(b => AutomationProperties.GetName(b) == "Lowest roll for +# to maximum Life");
            low.Text = "8a0";
            if (low.Text != "80" || SearchNow().Min["+# to maximum Life"] != 80) throw new Exception("the lowest roll is " + low.Text);
            take("67-search-ring");
            int before = searches.Count;
            press("Save"); take("68-search-name"); Inside<TextBox>(this).First(b => AutomationProperties.GetName(b) == "Name of this search").Text = "Rings with 80 life"; hit("Keep");
            if (searches.Count != before + 1 || searches.Last().Name != "Rings with 80 life") throw new Exception("the search is not saved");
            press("Copy Rings with 80 life"); if (searchCopied != searches.Last()) throw new Exception("not copied");
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" && ClipboardUtil.GetText() != searches.Last().Build(searchBook)) throw new Exception("the clipboard has " + ClipboardUtil.GetText());
            take("68-search-copied");
            press("Don't want: +# to maximum Life"); press("Save"); hit("Keep");
            if (searches.Count != before + 1 || searches.Last().Avoid.Count != 1) throw new Exception("the same name does not change the search");
            press("Waystones"); press("Clear"); foreach (SearchMod m in searchBook.Way) SearchNow().Pick(m.Text, false); take("68-search-too-long");
            press("Clear"); take("68-search-empty");
            int wheelHad = Wheel_().Count(x => !x.KeyOnly);
            if (!Wheel_().Any(x => x.Name == "Rings with 80 life")) throw new Exception("a new search is not in the wheel");
            press("Delete Rings with 80 life"); if (searches.Count != before) throw new Exception("not deleted");
            if (Wheel_().Count(x => !x.KeyOnly) != wheelHad - 1 || Wheel_().Any(x => TextOf(x).Length == 0)) throw new Exception("a deleted search stays in the wheel");
            toast.Child = null;
            root.Width = FoldedWidth + SmallPage; root.Height = 600; ShowSearch(searches[1]); take("67-search-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            page = "jewel";
        }
    }
}
