// The summary of a craft: the item in the middle as the game shows it, and a slim bar that plays the steps.
// Also what can be shared of it: a GIF, a picture, or a file that opens in AutoCraft. The rules are in Story.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        const double ItemWidth = 600;
        const int StepMs = 2600;
        static readonly FontFamily Old = OldFont();
        static readonly Brush RollBlue = Ui.Hex("#8e8cf5"), Tan = Ui.Hex("#d6b169"), Faint = Ui.Hex("#5a5253");
        static readonly string[] PlayShape = { "M8,5 L19,12 L8,19 Z", "M7,5 H10.5 V19 H7 Z M13.5,5 H17 V19 H13.5 Z" };

        Story story;           // the open summary, null = none
        int storyStep;
        bool playing;
        DispatcherTimer storyClock;
        Action storyShow = () => { }; // draws the picked step again
        bool shareCosts = true, sharePrice;

        static FontFamily OldFont()
        {
            string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts") + System.IO.Path.DirectorySeparatorChar;
            return Directory.Exists(dir) ? new FontFamily(new Uri(dir), "./#Alegreya SC, Palatino Linotype, Segoe UI") : new FontFamily("Palatino Linotype, Segoe UI");
        }

        // ---------- open and close ----------

        void OpenStory(Story s, bool play)
        {
            Leave();
            story = s; storyStep = play ? 0 : s.Steps.Count - 1; playing = play && !demo;
            jewelView = "craft";
            Go("jewel");
        }

        void OpenStory(CraftRecord r, bool play) { craftAt = r; tray.Clear(); ShowNewest(); OpenStory(Story.Of(r, jewelMods), play); }

        void CloseStory() { story = null; StopStory(); }

        void StopStory() { playing = false; if (storyClock != null) storyClock.Stop(); }

        void OpenShared()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "AutoCraft craft (*." + StoryFile.Ending + ")|*." + StoryFile.Ending, Title = "Open a shared craft" };
            if (d.ShowDialog(this) != true) return;
            string text = null;
            try { if (new FileInfo(d.FileName).Length < 5000000) text = File.ReadAllText(d.FileName, Encoding.UTF8); }
            catch (Exception e) { Toast("The file could not be read: " + e.Message, null, null); return; }
            StoryFile f = StoryFile.Read(text);
            if (f == null) { Toast("This is not a craft that was shared from AutoCraft.", null, null); return; }
            OpenShared(f);
        }

        void OpenShared(StoryFile f)
        {
            Story s = Story.Of(f.Craft, jewelMods);
            s.Shared = true; s.Costs = f.Costs; s.Price = f.Price;
            craftAt = null;
            OpenStory(s, true);
        }

        // ---------- the page ----------

        FrameworkElement StoryPage()
        {
            FetchMarket(false);
            Story s = story;
            CraftRecord r = s.Craft;
            storyStep = Math.Max(0, Math.Min(s.Steps.Count - 1, storyStep));
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (s.Shared) right.Children.Add(Ui.Text("A shared craft", 16, Ui.Dim));
            else
            {
                right.Children.Add(Ui.Ghost("Edit steps", () => OpenCraft(r)));
                right.Children.Add(Ui.Second(r.Status == CraftRecord.Crafting ? "Finish" : "Change price", () => { StopStory(); storyShow(); OpenFinish(r); }).At(8));
                right.Children.Add(Ui.Second("Share", () => { StopStory(); storyShow(); ShowShare(""); }).At(8));
                if (r.Status == CraftRecord.ForSale) right.Children.Add(Ui.Primary("Sold", () => { StopStory(); storyShow(); OpenFinish(r, CraftRecord.Sold); }).At(8));
            }
            Button back = Ui.Second("\u2039  All items", ToCrafts);
            AutomationProperties.SetName(back, "All items");
            var top = Ui.Split(back, right).At(24, 14, 24, 0);

            var stage = new Border();
            var fills = new List<Border>(); var cells = new List<FrameworkElement>(); var names = new List<TextBlock>();
            var play = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            Action show = () =>
            {
                stage.Child = Stage(s, storyStep, false, 0);
                for (int i = 0; i < fills.Count; i++)
                {
                    cells[i].Opacity = i <= storyStep ? 1 : 0.5;
                    if (names[i] != null) names[i].Foreground = i == storyStep ? Ui.Ember : Ui.Ink;
                    var part = new ScaleTransform(i < storyStep || i == storyStep && !playing ? 1 : 0, 1);
                    fills[i].RenderTransform = part;
                    if (i == storyStep && playing) part.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(StepMs)));
                }
                bool end = storyStep == s.Steps.Count - 1;
                Button b = Ui.Raw(new System.Windows.Shapes.Path { Data = Ui.Drawn(PlayShape[playing ? 1 : 0]), Fill = Brushes.White, Width = 24, Height = 24 }, PlayStory, Ui.Main, Ui.MainHover, Ui.MainDown, 24, 48, 0);
                b.Width = 48; b.Focusable = false; b.ToolTip = playing ? "Pause (space)" : end ? "Play again (space)" : "Play (space)";
                AutomationProperties.SetName(b, playing ? "Pause" : "Play");
                play.Content = b;
            };
            storyShow = show;
            FrameworkElement bar = StepBar(s, false, fills, cells, names);
            var bottom = Ui.Columns(new double[] { 64, 0 }, play, bar).At(24, 0, 24, 14);
            play.HorizontalAlignment = HorizontalAlignment.Left;
            show();

            if (storyClock == null)
            {
                storyClock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(StepMs) };
                storyClock.Tick += delegate
                {
                    if (story == null || page != "jewel" || jewelView != "craft" || !playing) { StopStory(); return; }
                    if (storyStep < story.Steps.Count - 1) storyStep++; else StopStory();
                    storyShow();
                };
            }
            storyClock.Stop();
            if (playing) storyClock.Start();

            var g = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
            g.Children.Add(top); g.Children.Add(bottom); g.Children.Add(stage);
            return new Border { Background = Glow("#785b1d12", 0.5, 0.62), Child = g };
        }

        void PlayStory()
        {
            if (story == null) return;
            if (playing) { StopStory(); storyShow(); return; }
            if (storyStep == story.Steps.Count - 1) storyStep = 0;
            playing = true;
            storyClock.Stop(); storyClock.Start();
            storyShow();
        }

        void StoryTo(int step)
        {
            if (story == null) return;
            StopStory();
            storyStep = Math.Max(0, Math.Min(story.Steps.Count - 1, step));
            storyShow();
        }

        void StoryKeys(object sender, KeyEventArgs e)
        {
            if (story == null || page != "jewel" || jewelView != "craft" || finish.Visibility == Visibility.Visible || guide.Visibility == Visibility.Visible || Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == System.Windows.Input.Key.Left) StoryTo(storyStep - 1);
            else if (e.Key == System.Windows.Input.Key.Right) StoryTo(storyStep + 1);
            else if (e.Key == System.Windows.Input.Key.Space && !(Keyboard.FocusedElement is ButtonBase)) PlayStory();
            else return;
            e.Handled = true;
        }

        static Brush Glow(string colour, double wide, double high)
        {
            var c = (Color)ColorConverter.ConvertFromString(colour);
            var b = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)) { RadiusX = wide, RadiusY = high };
            b.Freeze();
            return b;
        }

        // From one side to the other: see-through, colour, see-through.
        static Brush Band(string colour, double from = 0.28)
        {
            var c = (Color)ColorConverter.ConvertFromString(colour); Color none = Color.FromArgb(0, c.R, c.G, c.B);
            var b = new LinearGradientBrush(new GradientStopCollection { new GradientStop(none, 0), new GradientStop(c, from), new GradientStop(c, 1 - from), new GradientStop(none, 1) }, 0);
            b.Freeze();
            return b;
        }

        // Equal parts, one for each step.
        FrameworkElement StepBar(Story s, bool still, List<Border> fills, List<FrameworkElement> cells, List<TextBlock> names)
        {
            var g = new UniformGrid { Rows = 1 };
            int n = s.Steps.Count;
            bool prices = s.Costs && n <= 12;
            for (int i = 0; i < n; i++)
            {
                int at = i;
                StoryStep x = s.Steps[i];
                var fill = new Border { Background = Ui.Fill, CornerRadius = new CornerRadius(2.5) };
                var line = new Border { Height = 5, Background = Ui.Track, CornerRadius = new CornerRadius(2.5), Child = fill, VerticalAlignment = VerticalAlignment.Bottom };
                StackPanel pics = n > 24 ? null : Ui.Row(StepIcons(s, x, 30).Take(n > 12 ? 1 : 2).ToArray());
                if (pics != null) { pics.HorizontalAlignment = HorizontalAlignment.Center; pics.Height = 32; }
                TextBlock price = prices ? Ui.Text(StepMoney(x), 13, null, true).Center() : null;
                if (price != null) price.TextWrapping = TextWrapping.NoWrap;
                var cell = Ui.Col(pics, price == null ? null : price.At(0, 0, 0, 5), line);
                cell.Background = Brushes.Transparent; cell.VerticalAlignment = VerticalAlignment.Bottom;
                fills.Add(fill); cells.Add(cell); names.Add(price);
                if (still) { g.Children.Add(cell.At(2, 0, 2)); continue; }
                Button b = Ui.Raw(cell, () => StoryTo(at), Ui.None, Ui.Raised, Ui.Hover, 8, 56, 0);
                b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Bottom; b.Focusable = false;
                b.ToolTip = x.Label + ": " + x.Title + (x.Step != null && x.Step.Uses.Count > 0 ? "\n" + x.Step.Say() : "");
                AutomationProperties.SetName(b, x.Label);
                g.Children.Add(b.At(1, 0, 1));
            }
            return g;
        }

        string StepMoney(StoryStep x)
        {
            if (x.Step != null && x.Step.Uses.Count > 0 && x.Step.Uses.All(u => u.Free)) return "free";
            return x.Cost > 0 ? Money(x.Cost) : x.NoPrice ? "no price" : Money(0);
        }

        IEnumerable<UIElement> StepIcons(Story s, StoryStep x, double size)
        {
            CraftRecord r = s.Craft;
            if (x.Step != null) return x.Step.Uses.Count == 0 ? new UIElement[] { Ui.Text("?", size * 0.7, Ui.Amber, true).Center() } : x.Step.Uses.Select(u => (UIElement)UseIcon(u, size));
            return new UIElement[] { x.Label == "Start" ? Icons.Gear(CraftArt(r.Name, r.Kind), TypeOf(r.Kind), size) : Icons.Get(r.RollOrb, size) };
        }

        // What was used on the left, the item in the middle, the money on the right. flash: 0 to 1, how bright the changes are lit.
        FrameworkElement Stage(Story s, int at, bool still, double flash)
        {
            StoryStep x = s.Steps[at];
            CraftRecord r = s.Craft;
            var left = Ui.Col(Ui.Text(x.Label, 16, Ui.Dim), Ui.Text(x.Title, 27, null, true));
            Action<string, UIElement> used = (name, icon) =>
            {
                var t = Ui.Text(name, 16); t.TextAlignment = TextAlignment.Right;
                left.Children.Add(Ui.Split(t, ((FrameworkElement)icon).At(12)).At(0, 12));
            };
            int uses = x.Step == null ? 0 : x.Step.Uses.Count;
            double size = uses > 3 ? 40 : 60;
            if (x.Step != null) foreach (CraftUse u in x.Step.Uses.Take(6)) used((u.Count > 1 ? u.Count + " x " : "") + UseName(u), UseIcon(u, size));
            else if (at > 0) used(r.RollCount + " x " + r.RollOrb, Icons.Get(r.RollOrb, size));
            if (uses > 6) left.Children.Add(Ui.Hint("and " + (uses - 6) + " more").At(0, 8));
            if (!x.Seen) left.Children.Add(Ui.Hint(at == 0 ? "The item was not saved before this." : "The item was not saved after this step.").At(0, 10));
            if (s.Costs)
            {
                left.Children.Add(Ui.Text(at == 0 ? "Bought for" : "This step", 16, Ui.Dim).At(0, 16));
                left.Children.Add(Ui.Text(StepMoney(x), 30, x.Cost > 0 || !x.NoPrice ? Ui.Ember : Ui.Amber, true));
            }
            foreach (UIElement e in left.Children) { var t = e as TextBlock; if (t != null) t.TextAlignment = TextAlignment.Right; }

            var right = new StackPanel();
            Action<string, string, Brush> tell = (name, value, color) => { right.Children.Add(Ui.Text(name, 16, Ui.Dim)); right.Children.Add(Ui.Text(value, 30, color, true).At(0, 0, 0, 18)); };
            bool end = at == s.Steps.Count - 1;
            if (s.Costs)
            {
                tell(end ? "Total cost" : "Cost so far", Money(x.Total), null);
                int no = s.Steps.Take(at + 1).Count(y => y.NoPrice);
                if (no > 0) right.Children.Add(Ui.Text(no + (no == 1 ? " step has" : " steps have") + " no price", 14, Ui.Amber).At(0, -16, 0, 18));
            }
            if (end && s.Price && !(still && !sharePrice))
            {
                if (r.Status == CraftRecord.Failed) tell("Loss", Money(r.Profit(), true), Gain(-1));
                else if (r.Worth > 0 && (r.Status == CraftRecord.ForSale || r.Status == CraftRecord.Sold))
                {
                    tell(StatusName(r.Status) + (r.Status == CraftRecord.ForSale ? " at" : " for"), Money(r.Worth), null);
                    if (s.Costs) tell((r.Profit() < -0.005 ? "Loss" : "Profit") + (r.Status == CraftRecord.ForSale ? " if it sells" : ""), Money(r.Profit(), true), Gain(r.Profit()));
                }
                else if (!s.Shared) right.Children.Add(Ui.Text(StatusName(r.Status), 16, Ui.Dim));
            }
            left.VerticalAlignment = right.VerticalAlignment = VerticalAlignment.Center;

            FrameworkElement card = ItemCard(s, x, still, flash);
            card.MinHeight = CardHeight(s);
            FrameworkElement middle = still ? card : (FrameworkElement)new Viewbox { Child = card, Stretch = Stretch.Uniform, MaxWidth = 800 };
            var g = new Grid();
            foreach (double w in new[] { 1.0, still ? 0 : 2.2, 1.0 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? GridLength.Auto : new GridLength(w, GridUnitType.Star) });
            Grid.SetColumn(middle, 1); Grid.SetColumn(right, 2);
            g.Children.Add(left); g.Children.Add(middle); g.Children.Add(right.At(28));
            left.At(0, 0, 28);
            return g.At(24, 12, 24, 12);
        }

        // ---------- the item, as the game shows it ----------

        Story tallOf; double tall;

        // The height of the tallest step, so that the item keeps its size.
        double CardHeight(Story s)
        {
            if (tallOf == s) return tall;
            double most = 0;
            foreach (StoryStep x in s.Steps)
            {
                FrameworkElement e = ItemCard(s, x, true, 0);
                TextElement.SetFontFamily(e, Ui.Font);
                e.Measure(new Size(ItemWidth, double.PositiveInfinity));
                most = Math.Max(most, e.DesiredSize.Height);
            }
            tallOf = s;
            return tall = Math.Ceiling(most);
        }

        static TextBlock Script(string s, double size, Brush color)
        {
            TextBlock t = Ui.Text(s, size, color).Center();
            t.FontFamily = Old; t.FontWeight = FontWeights.Normal;
            return t;
        }

        static FrameworkElement GoldLine() { return new Border { Height = 1, Background = Band("#a07a35", 0.5) }.At(50, 8, 50, 8); }

        FrameworkElement ItemCard(Story s, StoryStep x, bool still, double flash)
        {
            CraftRecord r = s.Craft;
            CraftShot shot = x.Item;
            JewelItem it = JewelItem.Sheet(shot == null ? "" : shot.Text), full = shot != null && shot.Text.Length > 0 ? JewelItem.Parse(shot.Text, jewelMods) : new JewelItem();
            string rarity = shot == null ? "" : shot.Rarity, based = shot != null && shot.Base.Length > 0 ? shot.Base : CraftName(r);
            Brush ink = rarity == "Rare" ? Ui.Hex("#f3e08a") : rarity == "Magic" ? Ui.Hex("#a9a8ff") : rarity == "Unique" ? Ui.Hex("#e58a4b") : Ui.Hex("#d9d4cc");
            string dark = rarity == "Rare" ? "#1b1307" : rarity == "Magic" ? "#0c0d1f" : rarity == "Unique" ? "#1d0d05" : "#141312", light = rarity == "Rare" ? "#66491c" : rarity == "Magic" ? "#2c2f63" : rarity == "Unique" ? "#6a3012" : "#3d3a36";
            Color a = (Color)ColorConverter.ConvertFromString(dark), b = (Color)ColorConverter.ConvertFromString(light);
            var plate = new LinearGradientBrush(new GradientStopCollection { new GradientStop(a, 0), new GradientStop(b, 0.24), new GradientStop(b, 0.76), new GradientStop(a, 1) }, 0);
            var name = Ui.Col(full.Name.Length > 0 && full.Name != based ? Script(full.Name, 25, ink) : null, Script(rarity == "Magic" && full.Base.Length > 0 ? full.Base : based, 25, ink));
            name.VerticalAlignment = VerticalAlignment.Center;
            var head = new Border { MinHeight = 72, Background = plate, BorderBrush = Ui.Hex("#8d6f33"), BorderThickness = new Thickness(0, 0, 0, 1), Child = name };
            string art = CraftArt(based, shot != null && shot.Kind.Length > 0 ? shot.Kind : r.Kind);
            var p = Ui.Col(head, new Border { Height = 146, Background = Glow("#8c8c361f", 0.45, 0.75), Child = Icons.Art(art, 134, true).Center() });

            var level = new TextBlock { FontFamily = Old, FontSize = 18, TextAlignment = TextAlignment.Center, Foreground = Ui.Dim };
            Action<string, string> fact = (n, v) => { level.Inlines.Add(new Run((level.Inlines.Count > 0 ? "     " : "") + n)); level.Inlines.Add(new Run(v) { Foreground = Ui.Ink }); };
            if (shot != null && shot.Level > 0) fact("Item Level: ", shot.Level.ToString());
            if (it.Requires.Length > 0) fact("Requires: ", it.Requires);
            if (level.Inlines.Count > 0) p.Children.Add(level.At(16, 0, 16, 2));
            foreach (StoryLine l in x.Stats)
            {
                var t = new TextBlock { FontFamily = Old, FontSize = 18, TextAlignment = TextAlignment.Center, Foreground = l.Value.Length == 0 ? Faint : l.Changed ? Ui.Hex("#ffe9a8") : Ui.Dim };
                t.Inlines.Add(new Run(l.Name + ": "));
                t.Inlines.Add(l.Value.Length == 0 ? new Run("none") : new Run(l.Value) { Foreground = l.Changed ? Ui.Hex("#fff0bd") : Ui.Ink });
                p.Children.Add(Lit(t.At(12, 1, 12, 2), l.Changed ? "#75a87728" : null, still, flash));
            }
            foreach (string f in it.FixedShown) p.Children.Add(Script(f, 19, RollBlue).At(16, 1, 16, 1));
            p.Children.Add(GoldLine());
            foreach (StorySlot k in x.Prefix) p.Children.Add(SlotRow(k, true, still, flash, shot != null));
            if (x.Prefix.Count > 0 && x.Suffix.Count > 0) p.Children.Add(GoldLine());
            foreach (StorySlot k in x.Suffix) p.Children.Add(SlotRow(k, false, still, flash, shot != null));
            if (shot != null && shot.Corrupted) p.Children.Add(Script("Corrupted", 19, Ui.Hex("#e0402f")).At(0, 4));
            var inner = new Border { BorderBrush = Ui.Hex("#6d5527"), BorderThickness = new Thickness(1), Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#0f0b0a"), (Color)ColorConverter.ConvertFromString("#060505"), 90), Child = p.At(0, 0, 0, 10) };
            return new Border { Width = ItemWidth, Background = Ui.Bg, BorderBrush = Ui.Hex("#3f3118"), BorderThickness = new Thickness(1), Padding = new Thickness(3), Child = inner };
        }

        // A lit band behind a line. In the app it flares up once; a still picture gets the brightness it asks for.
        FrameworkElement Lit(FrameworkElement line, string colour, bool still, double flash)
        {
            if (colour == null) return line;
            var g = new Grid { Background = Band(colour) };
            var flare = new Border { Background = Band("#ffffff"), Opacity = 0.45 * flash, IsHitTestVisible = false };
            if (!still && !demo) flare.BeginAnimation(OpacityProperty, new DoubleAnimation(0.5, 0, TimeSpan.FromMilliseconds(700)));
            g.Children.Add(flare); g.Children.Add(line);
            return g;
        }

        static string OneLine(CraftFit.Line l) { return l.Text.Replace(" / ", ", "); }

        // "+143 to maximum Life" -> "143"; more than one number, or none: the whole text
        static string OldValue(CraftFit.Line l)
        {
            var m = System.Text.RegularExpressions.Regex.Matches(l.Text, "\\d+(\\.\\d+)?%?");
            return m.Count == 1 ? m[0].Value : OneLine(l);
        }

        FrameworkElement SlotRow(StorySlot k, bool prefix, bool still, double flash, bool known)
        {
            CraftFit.Line l = k.Now ?? k.Was;
            string kind = l == null || k.Mark == Mark.Gone ? "" : new[] { "fractured", "desecrated", "crafted" }.FirstOrDefault(x => l.Kind.Contains(x)) ?? "";
            Brush ink = k.Mark == Mark.Empty ? Faint : k.Mark == Mark.Gone ? Lost : k.Mark == Mark.New ? Ui.Hex("#c8ffd6") : k.Mark == Mark.Changed || k.Mark == Mark.Locked ? Ui.Hex("#fff0bd") : kind == "fractured" || kind == "crafted" ? Tan : RollBlue;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (l == null) words.Children.Add(Script(known ? "Empty" : "Not saved", 19, ink));
            else foreach (string line in l.Text.Split(new[] { " / " }, StringSplitOptions.None))
            {
                TextBlock t = Script(line, 20, ink); t.LineHeight = 22;
                if (k.Mark == Mark.Gone) t.TextDecorations = TextDecorations.Strikethrough;
                words.Children.Add(t);
            }
            TextBlock under = k.Mark == Mark.New && k.Was != null ? Ui.Text(OneLine(k.Was), 13, Lost) : k.Mark == Mark.Changed ? Ui.Text("was " + OldValue(k.Was), 13, Ui.Hex("#ffd979")) : k.Mark == Mark.Locked ? Ui.Text("Fractured: can't change any more", 13, Ui.Hex("#ffd979")) : null;
            if (under != null) { if (k.Mark == Mark.New) under.TextDecorations = TextDecorations.Strikethrough; words.Children.Add(under.Center().At(0, -2)); }
            var side = Ui.Text(kind.Length > 0 ? char.ToUpperInvariant(kind[0]) + kind.Substring(1) : prefix ? "Prefix" : "Suffix", 13, kind.Length > 0 ? (kind == "desecrated" ? Green : Tan) : Ui.Quiet).At(14);
            string tier = l == null || l.Tier <= 0 ? "" : "T" + l.Tier;
            var end = Ui.Text(k.Mark == Mark.New ? ("New " + tier).Trim() : k.Mark == Mark.Gone ? "Gone" : tier, 13, k.Mark == Mark.New ? Green : k.Mark == Mark.Gone ? Lost : l != null && l.Tier == 1 ? Ui.Amber : Ui.Dim, true).At(0, 0, 14);
            end.HorizontalAlignment = HorizontalAlignment.Right;
            var row = Ui.Columns(new double[] { 92, 0, 92 }, side, words, end);
            row.MinHeight = 43;
            return Lit(row, k.Mark == Mark.New ? "#752f8a4a" : k.Mark == Mark.Gone ? "#608a2a20" : k.Mark == Mark.Changed || k.Mark == Mark.Locked ? "#75a87728" : null, still, flash);
        }

        // ---------- share ----------

        const double FrameWidth = 1180;

        static FrameworkElement Foot()
        {
            var made = Ui.Hint("Made with AutoCraft, " + DateTime.Now.ToString("d MMM yyyy", CultureInfo.InvariantCulture));
            return Ui.Split(made, Ui.Hint("Not affiliated with or endorsed by Grinding Gear Games")).At(26, 8, 26, 14);
        }

        // One picture of the GIF.
        FrameworkElement Frame_(Story s, int at, double flash)
        {
            var fills = new List<Border>(); var cells = new List<FrameworkElement>(); var names = new List<TextBlock>();
            FrameworkElement bar = StepBar(s, true, fills, cells, names).At(24, 4, 24, 0);
            for (int i = 0; i < fills.Count; i++)
            {
                cells[i].Opacity = i <= at ? 1 : 0.5;
                if (names[i] != null && i == at) names[i].Foreground = Ui.Ember;
                if (i > at) fills[i].Visibility = Visibility.Hidden;
            }
            return Sheet(new Border { Background = Glow("#785b1d12", 0.5, 0.62), Child = Ui.Col(Stage(s, at, true, flash), bar, Foot()) }, FrameWidth);
        }

        // Ready to be drawn without being in a window.
        static FrameworkElement Sheet(UIElement child, double width)
        {
            var b = new Border { Width = width, Background = Ui.Bg, Child = child, UseLayoutRounding = true, SnapsToDevicePixels = true };
            TextElement.SetFontFamily(b, Ui.Font); TextElement.SetForeground(b, Ui.Ink); TextElement.SetFontSize(b, 16);
            TextOptions.SetTextRenderingMode(b, TextRenderingMode.Grayscale); // no coloured edges
            b.Measure(new Size(width, double.PositiveInfinity));
            b.Arrange(new Rect(b.DesiredSize));
            b.UpdateLayout();
            return b;
        }

        static RenderTargetBitmap Draw(FrameworkElement e, double scale, int high = 0)
        {
            var r = new RenderTargetBitmap((int)Math.Round(e.ActualWidth * scale), high > 0 ? high : (int)Math.Round(e.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            r.Render(e);
            return r;
        }

        Story ToShare()
        {
            Story s = Story.Of(story.Craft, jewelMods);
            s.Costs = shareCosts; s.Price = sharePrice;
            return s;
        }

        // Draws one picture each time it is asked, so that the window stays alive. Gives back how much is done, 0 to 1.
        IEnumerable<double> MakeGif(Story s, Stream to)
        {
            GifWriter gif = null;
            int w = 0, h = 0, n = s.Steps.Count, hold = n > 20 ? 1500 : 2100;
            double[] flashes = n > 30 ? new double[] { 0 } : new[] { 1, 0.4, 0 };
            for (int i = 0; i < n; i++)
            {
                StoryStep x = s.Steps[i];
                bool changes = x.Stats.Any(l => l.Changed) || x.Prefix.Concat(x.Suffix).Any(k => k.Mark != Mark.Same && k.Mark != Mark.Empty);
                foreach (double f in changes ? flashes : new double[] { 0 })
                {
                    RenderTargetBitmap b = Draw(Frame_(s, i, f), 1000 / FrameWidth, h);
                    if (gif == null) { w = b.PixelWidth; h = b.PixelHeight; gif = new GifWriter(to, w, h); }
                    var px = new byte[w * h * 4];
                    b.CopyPixels(px, w * 4, 0);
                    gif.Add(px, f > 0 ? 90 : i == n - 1 ? 4500 : hold);
                    yield return (i + (1 - f)) / n;
                }
            }
            gif.End();
        }

        // The finished item and the list of steps.
        FrameworkElement SharePicture(Story s)
        {
            StoryStep last = s.Last;
            var plain = new StoryStep { Item = last.Item, Label = last.Label, Stats = last.Stats.Select(l => new StoryLine { Name = l.Name, Value = l.Value }).Where(l => l.Value.Length > 0).ToList() };
            Func<List<StorySlot>, List<StorySlot>> calm = l => l.Where(k => k.Now != null).Select(k => new StorySlot { Now = k.Now, Mark = Mark.Same }).ToList();
            plain.Prefix = calm(last.Prefix); plain.Suffix = calm(last.Suffix);
            var list = Ui.Col(Ui.Text("How it was made", 22, null, true).At(0, 0, 0, 8));
            foreach (StoryStep x in s.Steps)
            {
                string what = x.Step != null ? (x.Step.Uses.Count > 0 ? x.Step.Say() : "Unknown step") : x.Label == "Start" ? CraftName(s.Craft) : s.Craft.RollCount + " x " + s.Craft.RollOrb;
                var pics = Ui.Row(StepIcons(s, x, 32).Take(2).ToArray());
                var words = Ui.Col(Ui.Text(what, 16), Ui.Text(x.Title, 14, Ui.Dim)); words.VerticalAlignment = VerticalAlignment.Center;
                var cost = Ui.Text(s.Costs ? StepMoney(x) : "", 16, x.NoPrice && x.Cost <= 0 ? Ui.Amber : Ui.Ember, true).At(12); cost.TextWrapping = TextWrapping.NoWrap;
                list.Children.Add(new Border { BorderBrush = Ui.Raised, BorderThickness = new Thickness(0, 1, 0, 0), Child = Ui.Split(Ui.Columns(new double[] { 74, 0 }, pics, words), cost).At(0, 7, 0, 7) });
            }
            Action<string, string, Brush> sum = (n, v, c) => list.Children.Add(Ui.Split(Ui.Text(n, 18, null, true), Ui.Text(v, 24, c, true)).At(0, 6));
            if (s.Costs) { list.Children.Add(new Border { Height = 1, Background = Ui.Quiet }.At(0, 2, 0, 4)); sum("Total cost", Money(last.Total), Ui.Ember); }
            CraftRecord r = s.Craft;
            if (s.Price && r.Worth > 0 && (r.Status == CraftRecord.ForSale || r.Status == CraftRecord.Sold)) sum(StatusName(r.Status) + (r.Status == CraftRecord.ForSale ? " at" : " for"), Money(r.Worth), Ui.Ink);
            FrameworkElement card = ItemCard(s, plain, true, 0).Top();
            return Sheet(new Border { Background = Glow("#785b1d12", 0.6, 0.7), Child = Ui.Col(Ui.Columns(new double[] { ItemWidth, 24, 0 }, card, null, Ui.Box(list, 22).Top()).At(24, 24, 24, 8), Foot()) }, 1240);
        }

        string ShareName(Story s)
        {
            string name = "";
            CraftShot shot = s.Last.Item;
            if (shot != null && shot.Text.Length > 0) name = JewelItem.Parse(shot.Text, jewelMods).Name;
            if (name.Length == 0) name = CraftName(s.Craft);
            return new string(name.Where(c => !System.IO.Path.GetInvalidFileNameChars().Contains(c)).ToArray());
        }

        // Asks where, then writes. The file only appears when it is complete.
        void SaveShared(string what, string ending, Action<Stream, Action<string>, Action> write)
        {
            Story s = story;
            var d = new Microsoft.Win32.SaveFileDialog { FileName = ShareName(s) + "." + ending, DefaultExt = ending, Filter = what + " (*." + ending + ")|*." + ending, Title = "Save the " + what };
            if (d.ShowDialog(this) != true) return;
            string file = d.FileName;
            var all = new MemoryStream();
            Action<string> failed = m => { ShowShare(""); Toast("The " + what + " could not be saved: " + m, null, null); };
            Action done = () =>
            {
                try { File.WriteAllBytes(file, all.ToArray()); }
                catch (Exception e) { failed(e.Message); return; }
                CloseFinish();
                Toast(System.IO.Path.GetFileName(file) + " saved, " + (all.Length < 1000000 ? Math.Max(1, all.Length / 1000) + " KB" : (all.Length / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + " MB") + ".", "Show it", () => { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch (Exception) { } });
            };
            try { write(all, failed, done); } catch (Exception e) { failed(e.Message); }
        }

        bool sharing; // a GIF is being made

        void SaveGif()
        {
            SaveShared("GIF", "gif", (to, failed, done) =>
            {
                IEnumerator<double> work = MakeGif(ToShare(), to).GetEnumerator();
                sharing = true;
                Action next = null;
                next = () =>
                {
                    if (!sharing) return; // closed in between
                    try
                    {
                        if (!work.MoveNext()) { sharing = false; done(); return; }
                        ShowShare("Making the GIF, " + (int)(100 * work.Current) + "%");
                    }
                    catch (Exception e) { sharing = false; failed(e.Message); return; }
                    Dispatcher.BeginInvoke(next, DispatcherPriority.Background);
                };
                next();
            });
        }

        static void WritePng(BitmapSource b, Stream to) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); e.Save(to); }

        void ShowShare(string busy)
        {
            Func<string, string, Action, FrameworkElement> way = (name, about, go) =>
            {
                Button b = Ui.Raw(Ui.Split(Ui.Col(Ui.Text(name, 18, null, true), Ui.Hint(about)), Ui.Line(Ui.Next, 20, Ui.Ember).At(10)).At(0, 10, 0, 12), go, Ui.Panel, Ui.Hover, Ui.Picked, 14, 0, 16);
                b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                AutomationProperties.SetName(b, "Share as " + name);
                return b.At(0, 0, 0, 8);
            };
            Func<string, string, bool, Action<bool>, FrameworkElement> choice = (name, about, on, set) => Ui.Split(Ui.Col(Ui.Text(name, 16), Ui.Hint(about)), Ui.Switch(name, on, v => { set(v); ShowShare(""); })).At(4, 10, 0, 0);
            var p = Ui.Col(Ui.Split(Ui.Text("Share this craft", 24, null, true), Ui.Icon(Ui.Cross, "Close", CloseFinish)).At(0, 0, 0, 14));
            if (busy.Length > 0) p.Children.Add(Ui.Text(busy, 18, Ui.Ember, true).At(0, 20, 0, 24));
            else
            {
                p.Children.Add(way("GIF", "Plays every step. For Discord, Reddit and chats.", SaveGif));
                p.Children.Add(way("AutoCraft file", "Friends open it in their AutoCraft and click through the steps.", () => SaveShared("AutoCraft file", StoryFile.Ending, (to, failed, done) => { byte[] b = Encoding.UTF8.GetBytes(StoryFile.Write(story.Craft, shareCosts, sharePrice)); to.Write(b, 0, b.Length); done(); })));
                p.Children.Add(way("Picture", "The finished item with the list of steps.", () => SaveShared("picture", "png", (to, failed, done) => { WritePng(Draw(SharePicture(ToShare()), 1.5), to); done(); })));
                p.Children.Add(choice("Show the costs", "What the item, each step and everything cost", shareCosts, v => shareCosts = v));
                p.Children.Add(choice("Show my price", "What you ask or got for it, and the profit", sharePrice, v => sharePrice = v));
                p.Children.Add(Ui.Hint("Nothing is sent anywhere. The file is saved on your PC, and your note is never in it.").At(4, 16, 0, 0));
            }
            var card = Ui.Box(p, 24, Ui.Raised, 22);
            card.Width = 520; card.VerticalAlignment = VerticalAlignment.Center; card.HorizontalAlignment = HorizontalAlignment.Center;
            finishAt = null;
            finish.Background = Ui.Hex("#d9000000"); finish.Child = card; finish.Visibility = Visibility.Visible;
        }

        // ---------- the pictures for the build ----------

        // Wants an item in the log with some steps. Also proves that the files can be made and read.
        void DemoStory(Action<string> take, Action<string> press, Action<string, byte[]> keep)
        {
            CraftRecord r = crafts[0];
            string head = "Item Class: Amulets\nRarity: Rare\nVengeance Braid\nAmber Amulet\n--------\n", mid = "Requires: Level 64\n--------\nItem Level: 81\n--------\n{ Implicit Modifier }\n+13(10-15) to Strength\n--------\n", quality = "Quality (Attack Modifiers): +35% (augmented)\n--------\n";
            Func<string, string, int, string, string> mod = (kind, side, tier, line) => "{ " + kind + side + " Modifier \"x\" (Tier: " + tier + ") }\n" + line + "\n";
            string ar = mod("", "Prefix", 1, "45% increased Armour"), af = mod("Fractured ", "Prefix", 1, "45% increased Armour"), a2 = mod("Fractured ", "Prefix", 1, "49% increased Armour"), mana = mod("", "Prefix", 6, "+38 to maximum Mana"), q = mod("Crafted ", "Prefix", 1, "+20% to Maximum Quality"), life = mod("", "Prefix", 1, "+143 to maximum Life"), life2 = mod("", "Prefix", 1, "+155 to maximum Life"),
                str = mod("", "Suffix", 1, "+31 to Strength"), str2 = mod("", "Suffix", 1, "+32 to Strength"), melee = mod("", "Suffix", 1, "+3 to Level of all Melee Skills"), rare = mod("", "Suffix", 3, "12% increased Rarity of Items found"), fire = mod("Desecrated ", "Suffix", 5, "+19% to Fire Resistance"), chaos = mod("Desecrated ", "Suffix", 1, "+24% to Chaos Resistance"), chaos2 = mod("Desecrated ", "Suffix", 1, "+27% to Chaos Resistance");
            Func<string, CraftShot> item = text => CraftShot.Read(text, jewelMods, DateTime.Now);
            var c = new CraftRecord { Start = "2026-12-31T16:00:00", Name = "Amber Amulet", Kind = "Amulet", Cost = 10, Status = CraftRecord.ForSale, Worth = 320, Note = "secret", First = item(head + mid + ar + str + melee + rare) };
            Action<string, string, object[]> step = (what, text, uses) =>
            {
                var s = new CraftStep { After = text == null ? null : item(text) };
                for (int i = 0; i < uses.Length; i += 3) { Material m = materials.Named((string)uses[i]); s.Uses.Add(new CraftUse { Id = m == null ? "" : m.Id, Name = (string)uses[i], Count = (int)uses[i + 1], Each = (double)uses[i + 2] }); }
                c.Steps.Add(s);
            };
            step("", head + mid + af + str + melee + rare, new object[] { "Fracturing Orb", 1, 3.66 });
            step("", head + mid + af + mana + str + melee, new object[] { "Omen of Whittling", 1, 6.9, "Chaos Orb", 1, 0.04 });
            step("", head + mid + af + q + str + melee, new object[] { "Essence of the Breach", 1, 0.2, "Omen of Sinistral Crystallisation", 1, 0.11 });
            step("", head + mid + af + q + life + str + melee, new object[] { "Flesh Catalyst", 40, 0.05, "Omen of Catalysing Exaltation", 1, 2.26 });
            step("", head + mid + af + q + life + str + melee + fire, new object[] { "Ancient Collarbone", 1, 0.36, "Omen of Abyssal Echoes", 1, 5.0 });
            step("", head + mid + af + q + life + str + melee + chaos, new object[] { "Void Flux", 1, 0.1 });
            step("", head + mid + a2 + q + life2 + str2 + melee + chaos2, new object[] { "Divine Orb", 3, 1.0 });
            step("", head + quality + mid + a2 + q + life2 + str2 + melee + chaos2, new object[] { "Reaver Catalyst", 32, 0.322 });
            crafts.Add(c);
            foreach (int i in new[] { 0, 1, 2, 3, 7, 8 }) { OpenStory(c, false); storyStep = i; take("86-story-" + i); }
            press("Share"); take("87-story-share"); CloseFinish();
            OpenStory(r, false); storyStep = r.RollCount > 0 ? 1 : 0; take("86-story-rolled"); storyStep = 99; take("86-story-rolled-end");
            OpenStory(c, false); storyStep = 5;
            root.Width = 1920; root.Height = 1009; take("88-story-big"); root.Width = FoldedWidth + SmallPage; root.Height = 600; take("88-story-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            var gif = new MemoryStream(); var time = System.Diagnostics.Stopwatch.StartNew(); int pictures = 0;
            foreach (double done in MakeGif(ToShare(), gif)) pictures++;
            Console.WriteLine("GIF: " + pictures + " pictures, " + gif.Length / 1000 + " KB, " + time.ElapsedMilliseconds + " ms");
            keep("89-share.gif", gif.ToArray());
            gif.Position = 0;
            if (new GifBitmapDecoder(gif, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.Count != pictures) throw new Exception("Windows can't read the GIF");
            var png = new MemoryStream(); WritePng(Draw(SharePicture(ToShare()), 1.5), png); keep("89-share-picture.png", png.ToArray());
            string file = StoryFile.Write(c, true, false);
            keep("89-share.craft", Encoding.UTF8.GetBytes(file));
            StoryFile back = StoryFile.Read(file);
            if (back == null || file.Contains("secret") || back.Craft.Worth != 0) throw new Exception("the shared file is wrong");
            OpenShared(back); storyStep = 8; take("88-story-shared");
            CloseStory(); crafts.Remove(c); craftAt = null;
        }
    }
}
