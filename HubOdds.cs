// The page Chances of the tablets: what your own tablets rolled, next to the estimates of POE2_HTC.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        const string RollFile = "tablet-rolls.json", OddsFile = "tablet-odds.json";
        TabletRolls tabRolls = new TabletRolls();
        TabletOdds tabOdds;         // null = not downloaded
        string oddsState = "";      // "" = not asked yet, "loading", "failed" or "done"
        readonly object rollLock = new object();
        int unsaved;                // orbs since tablet-rolls.json was written
        string rollWay = TabletRolls.First;
        string goalType = "";       // the tablet type on this page

        // The first start with this version also takes over what tablet.log knows about earlier runs. Only then may that log be cut.
        void LoadRolls(ref string problem)
        {
            // version 1.10 wrote these two under other names
            foreach (string[] n in new[] { new[] { "tablet-tabRolls.jsonl", RollFile }, new[] { "tablet-tabOdds.json", OddsFile } })
                try { if (File.Exists(FilePath(n[0])) && !File.Exists(FilePath(n[1]))) File.Move(FilePath(n[0]), FilePath(n[1])); } catch { }
            tabRolls = Read<TabletRolls>(RollFile, ref problem) ?? tabRolls;
            string old = FilePath("tablet.log");
            try
            {
                if (!File.Exists(FilePath(RollFile)) && File.Exists(old) && tabMods.All.Count > 0)
                {
                    foreach (TabletRoll r in TabletRolls.FromLog(File.ReadLines(old, Encoding.UTF8), tabMods)) tabRolls.Add(r);
                    Write(RollFile, tabRolls);
                }
            }
            catch { }
            TrimLogs();
        }

        void TrimLogs()
        {
            foreach (string n in new[] { "tablet.log", "waystone.log", "jewel.log", "read.log", "autocraft.log", "error.log" })
                try { if (n != "tablet.log" || File.Exists(FilePath(RollFile))) LogFile.Trim(FilePath(n)); } catch { }
        }

        // Called by the run after every orb, on its own thread: closing the app waits for the run, so nothing is lost.
        void KeepRoll(TabletRoll r)
        {
            lock (rollLock) { tabRolls.Add(r); unsaved++; }
            if (unsaved >= 10) SaveRolls();
        }

        void SaveRolls()
        {
            lock (rollLock)
                if (unsaved > 0) try { Write(RollFile, tabRolls); unsaved = 0; } catch { }
        }

        // Keeps the last download when a new one fails.
        void FetchOdds()
        {
            if (demo || oddsState == "loading") return;
            oddsState = "loading";
            TabletMods mods = tabMods;
            new Thread(() =>
            {
                TabletOdds got = null;
                try { got = TabletOdds.Download(mods); } catch { }
                OnUi(() =>
                {
                    oddsState = got == null ? "failed" : "done";
                    if (got != null) { tabOdds = got; Write(OddsFile, got); }
                    if (page == "craft" && Tablets && !running && (view == "odds" || view == "plan" || view == "orbs" || view == "numbers" || view == "prices")) Render();
                });
            }) { IsBackground = true }.Start();
        }

        FrameworkElement OddsPage()
        {
            if (!TabletMods.Types.Contains(goalType)) goalType = TabletMods.Types.OrderByDescending(t => tabRolls.Count(t)).First();
            if (oddsState == "" && (tabOdds == null || tabOdds.Old())) FetchOdds();
            var left = Ui.Col(Ui.Hint("What each orb gave you. The app writes it down while it crafts.").At(14, 6, 0, 10));
            foreach (string t in TabletMods.Types)
            {
                string type = t;
                int n = tabRolls.Count(type);
                var words = Ui.Col(Ui.Text(type, 16, null, true), Ui.Hint(n == 0 ? "Nothing yet" : n.ToString("#,0", CultureInfo.InvariantCulture) + (n == 1 ? " orb" : " orbs")));
                words.VerticalAlignment = VerticalAlignment.Center;
                var row = Ui.Columns(new double[] { 46, 0 }, Icons.Get(TabletIcon(type), 36).At(-6), words).At(0, 8, 0, 8);
                if (n == 0) row.Opacity = 0.6;
                left.Children.Add(Ui.ListRow(row, type == goalType, () => { goalType = type; scrolled.Remove("odds"); Render(); }).At(0, 0, 0, 2));
            }
            return TwoParts(Keep("oddstypes", left), Ui.Box(OddsPanel()));
        }

        FrameworkElement OddsPanel()
        {
            string why = rollWay == TabletRolls.First ? "The clearest numbers: one modifier at a time."
                : rollWay == TabletRolls.Alchemy ? "Two different prefixes and two different suffixes at once, so rare modifiers come a bit more often than their chance."
                : "Only used on tablets that are good already, and a modifier can't come twice. So your good modifiers look rarer here than they are.";
            var top = Ui.Col(Ui.Text(goalType + " tablets", 24, null, true).At(0, -6, 0, 12),
                Ui.Row(Ui.Seg(rollWay, v => { rollWay = v; Render(); }, TabletRolls.First, "Transmute and augment", TabletRolls.Alchemy, "Alchemy", TabletRolls.Later, "Regal and exalt")),
                Ui.Hint(why).At(0, 8, 0, 14));
            var page = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); page.Children.Add(top);
            FrameworkElement foot = OddsSource().At(0, 12);
            DockPanel.SetDock(foot, Dock.Bottom); page.Children.Add(foot);
            page.Children.Add(Keep("odds", Halves(OddsSide(true), OddsSide(false)).At(0, 0, 10)));
            return page;
        }

        FrameworkElement OddsSource()
        {
            string state = tabOdds != null ? "Estimates, not official: POE2_HTC by Dboire9, roll counts by Morce Faster (AGPL-3.0), read " + DateTime.ParseExact(tabOdds.Read, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMM", CultureInfo.InvariantCulture) + "."
                : oddsState == "failed" ? "The estimates of POE2_HTC are not available right now." : "Getting the estimates of POE2_HTC...";
            var text = Ui.Hint(state); text.VerticalAlignment = VerticalAlignment.Center;
            Button go = tabOdds == null && oddsState == "failed" ? Ui.Ghost("Try again", () => { FetchOdds(); Render(); })
                : Ui.Ghost("Open its page", () => { if (!demo) try { Process.Start(new ProcessStartInfo(TabletOdds.Home) { UseShellExecute = true }); } catch { } });
            return Ui.Columns(new double[] { 0, 140 }, text, go);
        }

        FrameworkElement OddsSide(bool prefix)
        {
            Dictionary<string, int> seen = tabRolls.Got(goalType, rollWay, prefix);
            int all = seen.Values.Sum();
            double total = tabOdds == null ? 0 : tabOdds.Total(tabMods, goalType, prefix);
            bool rough = TabletOdds.Rough(goalType, prefix);
            Func<TabletMod, int> times = m => { int c; return seen.TryGetValue(m.Text, out c) ? c : 0; };
            double[] cols = { 0, 8, 62, 6, 74 };
            Func<string, double, Brush, bool, TextBlock> right = (s, size, color, bold) =>
            {
                TextBlock t = Ui.Text(s, size, color, bold);
                t.HorizontalAlignment = HorizontalAlignment.Right; t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.NoWrap;
                return t;
            };
            var p = Ui.Col(Ui.Columns(cols, Ui.Text(prefix ? "Prefix" : "Suffix", 18, SideColor(prefix), true), null, right("Yours", 14, Ui.Dim, false), null, right(rough ? "Rough" : "Estimate", 14, rough ? Ui.Amber : Ui.Dim, false)),
                Ui.Hint((all == 0 ? "Nothing rolled yet" : all.ToString("#,0", CultureInfo.InvariantCulture) + " rolled" + (all < 100 ? ", still few" : "")) + (total > 0 ? ". Total weight about " + Weigh(total) : "")).At(0, 0, 0, 8));
            foreach (TabletMod x in tabMods.For(goalType).Where(m => m.IsPrefix == prefix).OrderByDescending(m => total > 0 ? tabOdds.Weight(m) : 0).ThenByDescending(m => times(m)))
            {
                int c = times(x);
                double w = tabOdds == null ? 0 : tabOdds.Weight(x);
                double[] range = TabletRolls.Likely(c, all);
                TextBlock yours = right(all == 0 ? "-" : Percent((double)c / all), 16, c > 0 ? SideColor(prefix) : Ui.Dim, true);
                yours.ToolTip = all == 0 ? "Nothing rolled yet" : c + " of " + all + ". The real chance is most likely between " + Percent(range[0]) + " and " + Percent(range[1]) + ".";
                TextBlock guess = right(total > 0 ? "~" + Percent(w / total) : "-", 16, Ui.Ink, false);
                guess.ToolTip = total <= 0 ? "No estimate" : "Estimate of POE2_HTC: weight about " + Weigh(w) + " of " + Weigh(total) + (rough ? ". Rough: worked out from tablets for sale, not from counted tabRolls." : ".");
                string below = (all > 0 ? c + " rolled" : "") + (w > 0 ? (all > 0 ? ", weight ~" : "Weight ~") + Weigh(w) : "");
                p.Children.Add(Ui.Columns(cols, Ui.Col(Ui.Text(x.Text, 14), below.Length > 0 ? Ui.Hint(below) : null), null, yours, null, guess).At(0, 7, 0, 7));
            }
            return p.At(0, 0, 12);
        }
    }
}
