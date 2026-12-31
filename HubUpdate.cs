// The hub's part of updates: the button on Home and the page in Settings. Update.cs does the work.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AutoCraft
{
    public partial class Hub
    {
        const string UpdateIcon = "M12,4 V15 M7,10.5 L12,15.5 L17,10.5 M5,20 H19";
        const string Safe = "Your settings, rules and logs stay as they are.";
        Release newest;            // what the feed has, also when it is not newer
        bool looking, updating;
        string updateProblem = "";

        bool HasUpdate { get { return newest != null && newest.NewerThan(Version); } }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint SetErrorMode(uint mode);

        void Background_(Action work)
        {
            new Thread(() => work()) { IsBackground = true }.Start();
        }

        void LookForUpdate(bool asked)
        {
            if (demo || looking || updating) return;
            looking = true;
            Background_(() =>
            {
                Release r = null;
                string problem = "";
                try { r = Updater.Latest(); } catch (Exception ex) { problem = ex.Message; }
                OnUi(delegate
                {
                    looking = false;
                    if (r != null) newest = r;
                    updateProblem = asked ? problem : ""; // without internet, a start stays quiet
                    if (!running && !(Keyboard.FocusedElement is TextBox)) Render();
                });
            });
        }

        void UpdateNow()
        {
            if (demo || running || updating || !HasUpdate) return;
            Release r = newest;
            updating = true; updateProblem = "";
            Go("settings"); settingsAt = "update"; Render();
            Background_(() =>
            {
                Action back = null;
                try
                {
                    var files = Updater.Open(Updater.Download(r));
                    Dispatcher.Invoke((Action)SaveNow); // the copy in "previous" gets the newest settings
                    back = Updater.Install(dir, files);
                    // the new one waits until this one has saved and closed
                    SetErrorMode(1); // an exe that can't start is an error here, not a Windows message that waits for a click
                    using (Process p = Process.Start(new ProcessStartInfo(FilePath("AutoCraft.exe"), "/updated " + Process.GetCurrentProcess().Id) { WorkingDirectory = dir, UseShellExecute = false }))
                        if (p.WaitForExit(1500)) throw new Exception("The new version closed by itself. An antivirus may have blocked it.");
                    OnUi(Close);
                }
                catch (Exception ex)
                {
                    string problem = ex.Message;
                    if (back != null) try { back(); } catch (Exception ex2) { problem += " Putting the old version back failed too: " + ex2.Message + " Copy the files from the folder \"previous\" back by hand."; }
                    OnUi(delegate { updating = false; updateProblem = problem; Render(); });
                }
            });
        }

        UIElement UpdateButton()
        {
            if (!HasUpdate) return null;
            Button b = Ui.Primary(updating ? "Updating" : "Update to " + newest.Version, UpdateNow);
            b.IsEnabled = !updating;
            System.Windows.Automation.AutomationProperties.SetName(b, updating ? "Updating" : "Update to " + newest.Version);
            return b.At(0, 0, 10);
        }

        FrameworkElement UpdatePanel()
        {
            string title = updating ? "Updating to " + newest.Version : HasUpdate ? "Version " + newest.Version + " is ready" : looking ? "Looking for updates" : newest != null ? "You have the newest version" : "Updates";
            var p = Ui.Col(Ui.Text(title, 24, null, true), Ui.Hint("You have version " + Version + ".").At(0, 4, 0, 20));
            if (HasUpdate)
            {
                if (newest.Notes.Count > 0)
                    p.Children.Add(Ui.Box(Ui.Col(new UIElement[] { Ui.Text("What's new", 16, null, true).At(0, 0, 0, 8) }.Concat(newest.Notes.Select(n => (UIElement)Ui.Columns(new double[] { 20, 0 }, Ui.Dot(Ui.Ember), Ui.Text(n)).At(0, 4))).ToArray()), 20, Ui.Raised, 14).At(0, 0, 0, 20));
                p.Children.Add(Ui.Text(updating ? "AutoCraft closes and opens again by itself." : "AutoCraft downloads it, closes and opens again. " + Safe, 16, Ui.Dim).At(0, 0, 0, 16));
            }
            if (updateProblem.Length > 0)
                p.Children.Add(Ui.Columns(new double[] { 24, 0 }, Ui.Dot(Ui.Amber), Ui.Text((HasUpdate ? "The update did not work, you still have version " + Version + ". " : "Could not look for updates. ") + updateProblem)).At(0, 0, 0, 16));
            if (!updating && !looking) p.Children.Add(HasUpdate ? Ui.Row(UpdateButton()) : Ui.Row(Ui.Second("Check now", () => { LookForUpdate(true); Render(); })));
            p.Children.Add(SwitchRow("Look for updates at start", "It only asks. Nothing is installed until you click Update.", app.LookForUpdates, v => app.LookForUpdates = v).At(0, 28, 0, 16));
            p.Children.Add(Ui.Hint("The version before is kept in the folder \"previous\", with a copy of your settings and logs."));
            return Keep("update", p.At(8, 8, 18));
        }
    }
}
