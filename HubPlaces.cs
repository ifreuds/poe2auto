// Every section of the menu comes back the way it was left, for as long as the app is open.
// A click on the menu entry of the open section goes to its first page.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub
    {
        // How a section was left. Only what sections share or lose on the way: the rest stays in its own field.
        class LeftAt
        {
            public string View, Find, Picking, SetupAt, JewelView, JewelPick, ResultText;
            public int Picked, StoryStep;
            public RunResult Last;
            public JewelRecord Result;
            public Story Story;
            public Dictionary<string, double> Scrolled;
        }

        readonly Dictionary<string, LeftAt> left = new Dictionary<string, LeftAt>();
        string shownPlace = ""; // the section that is on the screen, set by Render

        // Call it before the first field of another section is set.
        void Leave()
        {
            string id = PlaceNow();
            if (id != shownPlace) return; // on the way already
            left[id] = new LeftAt
            {
                View = view, Find = find, Picking = picking, SetupAt = setupAt, Picked = picked, Last = last,
                JewelView = jewelView, JewelPick = jewelPick, Result = result, ResultText = resultText, Story = story, StoryStep = storyStep,
                Scrolled = scrolled.Where(s => s.Key != "menu").ToDictionary(s => s.Key, s => s.Value)
            };
        }

        void Visit(string id) { Visit(Places().First(p => p.Id == id)); }

        void Visit(Place p)
        {
            CommitName();
            bool here = PlaceNow() == p.Id;
            Leave();
            LeftAt was;
            if (here || !left.TryGetValue(p.Id, out was)) { FirstPage(p, here); return; }
            Save();
            StopStory();
            if (p.Id == "way" || p.Id == "tab" || p.Id == "odds")
            {
                page = "craft"; kind = p.Id == "way" ? "way" : "tab";
                view = was.View; picked = was.Picked; last = was.Last; setupAt = was.SetupAt;
            }
            else if (p.Id == "roll" || p.Id == "log")
            {
                page = "jewel"; jewelView = was.JewelView; jewelPick = was.JewelPick; result = was.Result; resultText = was.ResultText;
                story = was.Story; storyStep = was.StoryStep;
                UseRates(); // the league may have been changed on another page
                if (p.Id == "roll") FetchRates(false);
            }
            else page = p.Id;
            picking = was.Picking; find = was.Find;
            foreach (KeyValuePair<string, double> s in was.Scrolled) scrolled[s.Key] = s.Value;
            ResetStep();
            Render();
        }

        void FirstPage(Place p, bool here)
        {
            if (here)
            {
                foreach (string k in scrolled.Keys.Where(k => k != "menu").ToList()) scrolled.Remove(k);
                if (p.Id == "way" || p.Id == "tab") { last = null; picked = 0; }
                if (p.Id == "log") { craftAt = null; tray.Clear(); ShowNewest(); }
                if (p.Id == "mods") modsOpen.Clear();
                if (p.Id == "market") { mktAt = mktSub = mktFind = ""; mktKind = Everything; mktShow = 40; }
                if (p.Id == "search") searchFind = "";
                if (p.Id == "price") priceHelp = false;
            }
            p.Open();
        }

        static IEnumerable<double> Offsets(DependencyObject o)
        {
            var s = o as ScrollViewer;
            if (s != null) yield return s.VerticalOffset;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) foreach (double d in Offsets(VisualTreeHelper.GetChild(o, i))) yield return d;
        }

        // Part of the check on Windows: leaves every section somewhere, walks through the others and comes back.
        void CheckPlaces()
        {
            Action<bool, string> must = (ok, what) => { if (!ok) throw new Exception("coming back to a section: " + what); };
            Action draw = () => { Render(); UpdateLayout(); };
            left.Clear(); picking = null; find = "";
            Go("home");
            Visit("way"); Go("craft", "sort"); picked = 1; draw();
            Visit("tab"); OpenList(0); Go("craft", "prices");
            Visit("odds"); must(view == "odds", "the tablet chances did not open");
            Visit("roll"); must(jewelPick == "start", "chaos rolling does not begin with its first page");
            jewelPick = "mods"; find = "life"; draw();
            Visit("log"); must(jewelView == "craft", "the crafting log did not open");
            CraftRecord item = crafts.First(c => Story.Of(c, jewelMods).Steps.Count > 2);
            craftAt = item; draw();
            OpenStory(craftAt, false); storyStep = 1; draw();
            Visit("mods"); must(bookKind == "", "the mod book does not begin with its first page");
            BookType("Ring"); find = "fire"; app.BookLevel = 71; modsOpen.Add("suffix: +#% to Fire Resistance"); scrolled["mods-Prefix"] = 40; draw();
            Visit("market"); mktFind = "divine"; draw();
            Go("settings"); Go("home");

            Visit("mods"); must(bookKind == "Ring" && find == "fire" && app.BookLevel == 71 && modsOpen.Count > 0, "the mod book forgot the item type, the search or the open lines");
            // the real list, in a low window: it must stand where it was
            root.Height = 600; find = ""; scrolled["mods-Prefix"] = scrolled["mods-Suffix"] = 40; draw();
            Go("home"); draw(); Visit("mods"); UpdateLayout();
            for (int i = 0; i < 4; i++) Dispatcher.Invoke((Action)(() => { }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            must(Offsets(this).Count(o => o == 40) == 2, "the lists of the mod book stand at " + string.Join(", ", Offsets(this).Select(o => o.ToString()).ToArray()));
            root.Height = 740;
            OpenBook("Amulet", 0, null, null); Visit("way"); Visit("mods"); must(bookKind == "Amulet", "the mod book shows an older item type");
            Visit("way"); must(kind == "way" && view == "sort" && picked == 1, "waystones forgot the page or the rule");
            Visit("tab"); must(kind == "tab" && view == "prices", "tablets forgot the page");
            Visit("roll"); must(page == "jewel" && jewelView == "roll" && jewelPick == "mods" && find == "life", "chaos rolling forgot the page or the search");
            Visit("log"); must(jewelView == "craft" && craftAt == item && story != null && storyStep == 1, "the crafting log forgot the item or its summary");
            Visit("market"); must(mktFind == "divine", "the market prices forgot the search");
            Visit("odds"); must(kind == "tab" && view == "odds", "the tablet chances did not come back");

            // the open entry again: the first page
            foreach (string id in new[] { "mods", "way", "tab", "roll", "log", "market", "search", "wheel", "price", "odds" }) { Visit(id); Visit(id); must(PlaceNow() == id && find == "", "the first page of " + id); }
            Visit("mods"); must(bookKind == "", "the first page of the mod book");
            Visit("way"); must(view == "craft", "the first page of the waystones");
            Visit("tab"); must(view == "lists", "the first page of the tablets");
            Visit("roll"); must(jewelPick == "start", "the first page of chaos rolling");
            Visit("log"); must(craftAt == null && story == null, "the first page of the crafting log");
            Visit("market"); must(mktFind == "", "the first page of the market prices");
        }
    }
}
