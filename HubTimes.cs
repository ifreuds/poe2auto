// How long the app needs: start, every page, saving, memory, and work while nobody touches it.
//   AutoCraft.exe /times fill     writes a well used craft-log.json and jewel-log.json next to the app
//   AutoCraft.exe /times out.txt  starts the real app with the files that are there, and measures
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AutoCraft
{
    static class HubTimes
    {
        static readonly StringBuilder Out = new StringBuilder();
        static bool on;

        static double Since() { return (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds; }
        // Only while measuring.
        public static void Mark(string what) { if (on) Out.AppendLine("start: " + what + " after " + Since().ToString("0") + " ms"); }

        public static int Run(string to)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            if (to == "fill") { Fill(dir); return 0; }
            on = true;
            Mark("the program runs");
            Hub.ReadEarly();
            var a = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            int code = 0;
            var h = new Hub();
            Mark("the window is made");
            h.ContentRendered += delegate
            {
                Mark("the window is seen");
                h.Dispatcher.BeginInvoke((Action)(() =>
                {
                    Mark("ready for a click");
                    try { h.Times(Out); } catch (Exception ex) { Out.AppendLine(ex.ToString()); code = 1; }
                    File.WriteAllText(to, Out.ToString());
                    h.Close();
                }), DispatcherPriority.ApplicationIdle);
            };
            a.Run(h);
            return code;
        }

        // 150 crafted items with 10 steps each and 300 rolled ones, as after a long league.
        static void Fill(string dir)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            string text = "Item Class: Amulets\r\nRarity: Rare\r\nDusk Loop\r\nSolar Amulet\r\n--------\r\nRequires: Level 64\r\n--------\r\nItem Level: 82\r\n--------\r\n{ Implicit Modifier }\r\n+15(10-15) to Spirit (implicit)\r\n--------\r\n{ Prefix Modifier \"Vigorous\" (Tier: 3) — Life }\r\n+124(120-139) to maximum Life\r\n{ Prefix Modifier \"Countess'\" (Tier: 1) }\r\n+45(43-46) to Spirit\r\n{ Suffix Modifier \"of the Sharpshooter\" (Tier: 1) }\r\n+3 to Level of all Projectile Skills\r\n{ Suffix Modifier \"of Destruction\" (Tier: 1) — Damage, Critical }\r\n39(35-39)% increased Critical Damage Bonus";
            Func<int, string> at = n => DateTime.Now.AddHours(-n).ToString("yyyy-MM-ddTHH:mm:ss");
            var mods = new List<string> { "P T3 +124 to maximum Life", "P T1 +45 to Spirit", "S T1 +3 to Level of all Projectile Skills", "S T1 39% increased Critical Damage Bonus" };
            Func<int, CraftShot> shot = n => new CraftShot { Time = at(n), Base = "Solar Amulet", Kind = "Amulet", Class = "Amulets", Rarity = "Rare", Level = 82, Mods = mods, Text = text };
            var crafts = Enumerable.Range(0, 150).Select(i => 150 - i).Select(i => new CraftRecord
            {
                Start = at(i * 3), Name = "Dusk Loop", Kind = "Amulet", League = "Standard", Cost = 0.5, Status = i % 3 == 0 ? CraftRecord.Sold : CraftRecord.ForSale, Worth = 20, First = shot(i * 3),
                Steps = Enumerable.Range(0, 10).Select(s => new CraftStep { Time = at(i * 3), After = shot(i * 3), Uses = new List<CraftUse> { new CraftUse { Id = "Currency/CurrencyRerollRare", Name = "Chaos Orb", Count = 3, Each = 0.06 } } }).ToList()
            }).ToList();
            var rolled = Enumerable.Range(0, 300).Select(i => 300 - i).Select(i => new JewelRecord { Start = at(i), Kind = "Amulet", Base = "Solar Amulet", Level = 82, Orb = ChaosOrbs.Normal, Spent = 60, SpentDivine = 3.6, PerDivine = 16, League = "Standard", Seconds = 40, Result = "hit", Hit = "+3 to Level of all Projectile Skills", Wanted = new List<string> { "+# to Level of all Projectile Skills" }, Mods = mods, Status = JewelRecord.Unsold, Worth = 5 }).ToList();
            File.WriteAllText(Path.Combine(dir, "craft-log.json"), ser.Serialize(crafts), Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, "jewel-log.json"), ser.Serialize(rolled), Encoding.UTF8);
        }
    }

    public partial class Hub
    {
        static int Count(DependencyObject o)
        {
            int n = 1;
            for (int i = VisualTreeHelper.GetChildrenCount(o) - 1; i >= 0; i--) n += Count(VisualTreeHelper.GetChild(o, i));
            return n;
        }

        internal void Times(StringBuilder to)
        {
            Action idle = () => Dispatcher.Invoke((Action)(() => { }), DispatcherPriority.SystemIdle);
            Action<string, Action> time = (name, act) =>
            {
                double first = 0, build = 0, rest = 0; int all = 0;
                for (int i = 0; i < 4; i++)
                {
                    var w = Stopwatch.StartNew();
                    act();
                    double b = w.Elapsed.TotalMilliseconds;
                    UpdateLayout(); Dispatcher.Invoke((Action)(() => { }), DispatcherPriority.Input); // drawn, and ready for the next click
                    if (i == 0) first = w.Elapsed.TotalMilliseconds; else { build += b / 3; rest += (w.Elapsed.TotalMilliseconds - b) / 3; }
                    idle();
                    all = Count(body);
                }
                to.AppendLine(string.Format("{0,-34} first {1,5:0} ms, then {2,4:0} ms = {3,3:0} make + {4,3:0} draw, {5} parts", name, first, build + rest, build, rest, all));
            };
            Action<string> mem = when =>
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                Process p = Process.GetCurrentProcess(); p.Refresh();
                to.AppendLine("memory " + when + ": " + GC.GetTotalMemory(true) / 1000000 + " MB data, " + p.PrivateMemorySize64 / 1000000 + " MB in all");
            };
            for (int i = 0; i < 40 && listLoading; i++) { Thread.Sleep(250); idle(); }
            mem("at the start");
            app.League = list != null && list.Leagues.Count > 0 ? list.Leagues[0].Name : "Standard";
            time("Save", Save);
            time("Save to the files", SaveNow);
            // a change must reach the file by itself, and in the right form
            if (crafts.Count > 0)
            {
                crafts[0].Name = "Changed"; Save();
                var g = new DispatcherFrame();
                After(3000, () => g.Continue = false); Dispatcher.PushFrame(g);
                string[] names = { "craft-log.json", "jewel-log.json", "settings.json" };
                object[] now = { crafts, rolled, app };
                to.AppendLine("files right after a save: " + string.Join(", ", names.Select((n, i) => n + " " + (File.ReadAllText(FilePath(n), Encoding.UTF8) == ser.Serialize(now[i]))).ToArray()));
            }
            time("Home", () => Go("home"));
            foreach (string v in new[] { "craft", "sort", "setup" }) { string x = v; time("Waystones, " + v, () => OpenCrafter("way", x)); }
            time("Waystones, pick modifiers", () => { picking = "must"; Render(); }); picking = null;
            if (tab.Lists.Count == 0) { tab.Lists.Add(new TabletList { Name = "Ritual", Type = "Ritual" }); tab.ListAt = 0; }
            foreach (string v in new[] { "lists", "prices", "plan", "craft", "odds" }) { string x = v; time("Tablets, " + v, () => OpenCrafter("tab", x)); }
            UseKind("Amulet"); jewelPick = null; jewelView = "roll"; time("Chaos rolling", () => Go("jewel"));
            jewelPick = "gear"; time("Chaos rolling, pick an item", Render);
            jewelPick = "mods"; time("Chaos rolling, modifiers", Render); jewelPick = null;
            jewelView = "log"; time("Chaos rolling, past rolls", Render);
            jewelView = "craft"; craftAt = null; time("Crafting log, list", Render);
            craftAt = crafts.Count > 0 ? crafts[0] : null; story = null; time("Crafting log, one item", Render); craftAt = null; jewelView = "roll";
            page = "mods"; bookKind = ""; time("Mod book", Render);
            bookKind = "Ring"; app.BookView = "list"; time("Mod book, rings", Render);
            app.BookView = "tiers"; time("Mod book, tiers", Render); app.BookView = "levels"; time("Mod book, levels", Render); app.BookView = "list"; bookKind = "";
            page = "price"; time("Price check", Render);
            page = "market"; time("Market prices", Render);
            page = "search"; time("Stash search", Render);
            page = "wheel"; time("Quick wheel", Render);
            page = "settings"; foreach (string s in new[] { "currency", "keys", "league" }) { settingsAt = s; time("Settings, " + s, Render); }
            page = "home"; Render(); idle();
            mem("after all pages");
            for (int i = 0; i < 30; i++) { Go("market"); UpdateLayout(); Go("home"); UpdateLayout(); idle(); }
            mem("after 60 more pages");
            // the soft page change: on its way after a moment, and gone at the end
            moveAlways = true;
            Func<int, double> look = ms => { var f = new DispatcherFrame(); After(ms, () => f.Continue = false); Dispatcher.PushFrame(f); return ((Grid)body.Child).Children[1].Opacity; };
            Go("price"); double soon = look(60); double end = look(600);
            Go("mods"); double soon2 = look(1); string kindOf = ((Grid)body.Child).Children[1].GetType().Name; double end2 = look(900);
            to.AppendLine("page change: " + soon.ToString("0.00") + " then " + end.ToString("0.00") + ", heavy page: " + soon2.ToString("0.00") + " " + kindOf + " then " + end2.ToString("0.00"));
            moveAlways = false;
            foreach (string when in new[] { "right after", "later", "later" })
            {
                TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime;
                var until = Stopwatch.StartNew();
                var f = new DispatcherFrame();
                After(4000, () => f.Continue = false); Dispatcher.PushFrame(f);
                to.AppendLine("work while idle, " + when + ": " + ((Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / until.Elapsed.TotalMilliseconds * 100).ToString("0.0") + " % of one core");
            }
            to.AppendLine("graphics tier " + (RenderCapability.Tier >> 16) + ", animations " + SystemParameters.ClientAreaAnimation);
        }
    }
}
