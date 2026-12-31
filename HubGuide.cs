// The short guide of each page: a few slides with a picture. Opens by itself the first time a page is used, and with the ? at the top.
// The pictures are in the folder guide, cut from the app's own pages by tools/make-guide.py.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AutoCraft
{
    public class Slide
    {
        public string Picture, Title, Text;
        public Slide(string picture, string title, string text) { Picture = picture; Title = title; Text = text; }
    }

    public static class Guide
    {
        public const string Off = "off"; // in AppSettings.Seen: guides never open by themselves

        public static readonly Dictionary<string, Slide[]> Pages = new Dictionary<string, Slide[]>
        {
            { "way", new[] {
                new Slide("way-tab.jpg", "Put the waystones in one tab", "Fill it column by column, from the top left. The first empty slot is the end for the app."),
                new Slide("way-setup.jpg", "Show the app your tabs", "Do this once. Open a tab in the game, point at it and press {save}."),
                new Slide("way-sort.jpg", "Say where each waystone goes", "The first rule that fits wins. Drag the rules to change their order."),
                new Slide("way-run.jpg", "Start with {start}, stop with {stop}", "The app crafts and sorts the whole tab. {stop} stops it at once.") } },
            { "tab", new[] {
                new Slide("tab-start.jpg", "One list for each kind of tablet", "Click the tablet you craft. The app remembers the prices and the last run of every list."),
                new Slide("tab-goals.jpg", "Mark what sells", "One click for each good modifier: Top, Good or With others. No combinations and no prices yet."),
                new Slide("tab-run.jpg", "Craft and sort in one tab", "Open the stash in the game and press {start}. Tablets with the same good modifiers lie together, the best ones first."),
                new Slide("tab-sort.jpg", "Price what came out", "Only the combinations you really have are listed. Start at the top, open the trade search, type the price. The app remembers it. Then sort the tab again.") } },
            { "roll", new[] {
                new Slide("roll-start.jpg", "Put the item in the middle slot", "Open the currency tab in the game and put a rare item in the middle slot. Auto detect reads it without a click."),
                new Slide("roll-mods.jpg", "Pick what you want", "One hit is enough to stop. The slider asks for a better tier, and the app shows what it costs on average."),
                new Slide("roll-hit.jpg", "Press {start} and let it roll", "It stops on a hit, when the orbs run out, or at your limit. Every item is kept under Past rolls.") } },
            { "mods", new[] {
                new Slide("mods-find.jpg", "Choose an item", "Click a picture, or search a modifier to see which items can have it. The app can also read your item from the game."),
                new Slide("mods.jpg", "Everything it can get", "The big number is the chance among prefixes or suffixes. Click modifiers to open their tiers, as many as you like."),
                new Slide("mods-levels.jpg", "Find the right item level", "Item levels shows which level brings a new tier. Coloured boxes are the best tier."),
                new Slide("mods-ways.jpg", "Not only chaos orbs", "Essences, alloys, bones, runes and corruption have their own lists.") } },
            { "log", new[] {
                new Slide("log.jpg", "Every rolled item is here", "Type the base cost and the price when you know them. Items without prices wait and do not count yet.") } },
            { "craft", new[] {
                new Slide("craft-list.jpg", "Start with an item", "Make a new one, or go on with an item you rolled. Drag items onto a folder to sort them by session or league."),
                new Slide("craft-key.jpg", "Use a currency, then press {item}", "Hover the item in the game and press {item}. The app saves the item and compares it with the step before."),
                new Slide("craft-guess.jpg", "Click what you used", "Only what can make this change is listed. You can also skip it and choose later."),
                new Slide("craft-many.jpg", "Many orbs can be one step", "Rolled 150 Chaos Orbs? Type 150. Omens that fit are below, one click adds them."),
                new Slide("craft-money.jpg", "Press Done at the end", "Say if it is for sale, sold, kept or failed. The app adds up all steps and shows the profit at your price."),
                new Slide("craft-story.jpg", "Then watch how it was made", "The summary plays every step. Click one to stop there. Share saves it as a GIF, a picture, or a file for friends with AutoCraft.") } },
            { "settings", new[] {
                new Slide("set-currency.jpg", "One currency tab for everything", "The slots are pre-set. Check in the game shows if they fit your screen."),
                new Slide("set-keys.jpg", "A few keys are enough", "{price} checks a price, {start} starts and {stop} stops. Click a key to change it.") } }
        };
    }

    public partial class Hub : Window
    {
        readonly Border guide = new Border { Visibility = Visibility.Collapsed };
        string guideAt; // the open guide
        int slide;

        string GuideNow()
        {
            return page == "settings" ? "settings" : page == "craft" ? (view == "odds" ? null : kind) : page == "mods" ? "mods" : page != "jewel" ? null : jewelView == "craft" ? "craft" : jewelView == "log" ? "log" : "roll";
        }

        // The first visit of a page. Never over a run, and never while the player is in the game.
        void GuideFirstTime()
        {
            string id = GuideNow();
            if (demo || running || id == null || guideAt != null || !IsActive || app.Seen.Contains(id) || app.Seen.Contains(Guide.Off)) return;
            OpenGuide(id);
        }

        void OpenGuide(string id) { guideAt = id; slide = 0; ShowSlide(); }

        void CloseGuide()
        {
            if (guideAt == null) return;
            if (!app.Seen.Contains(guideAt)) app.Seen.Add(guideAt);
            guideAt = null;
            guide.Child = null; guide.Visibility = Visibility.Collapsed;
            Save();
        }

        // "{start}" in a slide is the key that was chosen for it.
        string WithKeys(string s)
        {
            foreach (KeyAction a in KeyAction.All) s = s.Replace("{" + a.Id + "}", K(a.Id));
            return s;
        }

        void ShowSlide()
        {
            Slide[] all = Guide.Pages[guideAt];
            Slide s = all[slide];
            var pic = new Border { Height = 340, CornerRadius = new CornerRadius(14), Background = Ui.Bg, Child = Icons.Own("guide-" + s.Picture, 680) };
            var dots = Ui.Row(all.Select((x, i) => (UIElement)Ui.Dot(i == slide ? Ui.Ember : Ui.Track).At(0, 0, 8)).ToArray());
            dots.VerticalAlignment = VerticalAlignment.Center;
            Button next = Ui.Primary(slide + 1 < all.Length ? "Next" : "Got it", () => { if (slide + 1 < all.Length) { slide++; ShowSlide(); } else CloseGuide(); });
            var buttons = Ui.Row(slide > 0 ? Ui.Ghost("Back", () => { slide--; ShowSlide(); }).At(0, 0, 6) : null, next);
            var never = app.Seen.Contains(Guide.Off) ? null : Ui.Ghost("Don't show guides by themselves", () => { app.Seen.Add(Guide.Off); CloseGuide(); });
            var card = Ui.Box(Ui.Col(pic, Ui.Split(Ui.Text(WithKeys(s.Title), 24, null, true), Ui.Icon(Ui.Cross, "Close the guide", CloseGuide)).At(0, 14, 0, 2), Ui.Text(WithKeys(s.Text), 16, Ui.Dim).At(0, 0, 0, 16), Ui.Split(Ui.Row(dots, never), buttons)), 20, Ui.Raised, 22);
            card.Width = 720; card.VerticalAlignment = VerticalAlignment.Center; card.HorizontalAlignment = HorizontalAlignment.Center;
            guide.Background = Ui.Hex("#d9000000");
            guide.Child = card;
            guide.Visibility = Visibility.Visible;
            if (!demo) next.Loaded += delegate { next.Focus(); }; // Enter goes on
        }

        void GuideKeys(object sender, KeyEventArgs e)
        {
            if (guideAt == null) return;
            if (e.Key == System.Windows.Input.Key.Escape) { CloseGuide(); e.Handled = true; }
        }
    }
}
