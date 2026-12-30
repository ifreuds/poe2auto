// Console test for updates, in a temporary folder and without internet. Not part of AutoCraft.exe.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AutoCraft
{
    public static class UpdateTest
    {
        static int failed;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) failed++; }
        static bool Throws(Action a) { try { a(); return false; } catch { return true; } }

        static byte[] Zip(params string[] namesAndTexts)
        {
            var m = new MemoryStream();
            using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
                for (int i = 0; i < namesAndTexts.Length; i += 2)
                    using (var w = new StreamWriter(z.CreateEntry(namesAndTexts[i]).Open())) w.Write(namesAndTexts[i + 1]);
            return m.ToArray();
        }

        static Dictionary<string, string> All(string dir)
        {
            return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => f.Substring(dir.Length + 1).Replace('\\', '/')).Where(f => !f.StartsWith("previous/")).ToDictionary(f => f, f => File.ReadAllText(Path.Combine(dir, f)));
        }
        static string Say(Dictionary<string, string> d) { return string.Join("; ", d.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value).ToArray()); }

        public static int Main()
        {
            string sha = new string('a', 64);
            Func<string, Release> read = v => Release.Read("{\"Version\":\"" + v + "\",\"Sha256\":\"" + sha + "\",\"Notes\":[\"x\"],\"File\":\"evil.zip\"}");
            Check(read("1.10").NewerThan("1.9") && !read("1.3").NewerThan("1.3") && !read("1.2").NewerThan("1.3"), "1.10 is newer than 1.9, the same or an older one is not");
            Check(read("1.4").File == "AutoCraft-1.4.zip", "the file name comes from the version only");
            Check(Throws(() => read("../1.4")) && Throws(() => read("")) && Throws(() => Release.Read("<html>")), "a broken update list is refused");

            byte[] zip = Zip("AutoCraft/AutoCraft.exe", "new", "AutoCraft/mods.json", "same", "AutoCraft/more.json", "added", "AutoCraft/fonts/a.ttf", "font");
            string good;
            using (SHA256 h = SHA256.Create()) good = BitConverter.ToString(h.ComputeHash(zip)).Replace("-", "").ToLowerInvariant();
            Check(Updater.Checked(zip, good) == zip && Throws(() => Updater.Checked(zip, sha)), "a download with another checksum is refused");
            Check(Updater.Open(zip).Count == 4, "opens a package");
            foreach (string bad in new[] { "AutoCraft/settings.json", "AutoCraft/Jewel-Log.json", "AutoCraft/tablet.log", "AutoCraft/../x.exe", "AutoCraft/fonts/../../x", "AutoCraft/C:/x", "other/x", "AutoCraft/icons/x.png" })
                Check(Throws(() => Updater.Open(Zip("AutoCraft/AutoCraft.exe", "new", bad, "x"))), "refuses a package with " + bad);
            Check(Throws(() => Updater.Open(Zip("AutoCraft/mods.json", "x"))), "refuses a package without the exe");

            string dir = Path.Combine(Path.GetTempPath(), "autocraft-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Action<string, string> put = (n, t) => File.WriteAllText(Path.Combine(dir, n), t);
                put("AutoCraft.exe", "old"); put("mods.json", "same"); put("settings.json", "mine"); put("jewel-log.json", "my log"); put("tablet.log", "log"); put("holiday.jpg", "photo");
                string before = Say(All(dir));
                Action back = Updater.Install(dir, Updater.Open(zip));
                var now = All(dir);
                Check(now["AutoCraft.exe"] == "new" && now["more.json"] == "added" && now["fonts/a.ttf"] == "font", "the new files are there");
                Check(now["settings.json"] == "mine" && now["jewel-log.json"] == "my log" && now["tablet.log"] == "log" && now["holiday.jpg"] == "photo", "settings, logs and other files are untouched");
                Check(File.ReadAllText(Path.Combine(dir, "previous", "AutoCraft.exe")) == "old" && File.ReadAllText(Path.Combine(dir, "previous", "jewel-log.json")) == "my log" && !File.Exists(Path.Combine(dir, "previous", "holiday.jpg")), "the old version and the settings are kept in previous");
                back();
                Check(Say(All(dir)) == before, "undo puts everything back");

                // a file in the way in the middle of an update
                Directory.CreateDirectory(Path.Combine(dir, "zz.json"));
                byte[] stuck = Zip("AutoCraft/AutoCraft.exe", "new", "AutoCraft/aa.json", "x", "AutoCraft/zz.json", "x");
                Check(Throws(() => Updater.Install(dir, Updater.Open(stuck))) && Say(All(dir)) == before, "a failed update leaves the old version complete: " + Say(All(dir)));
                Directory.Delete(Path.Combine(dir, "zz.json"));

                Updater.Install(dir, Updater.Open(zip)); Updater.CleanUp(dir);
                Check(!All(dir).Keys.Any(k => k.EndsWith(".replaced") || k.EndsWith(".incoming")) && All(dir)["AutoCraft.exe"] == "new", "nothing is left behind after a restart");
            }
            finally { Directory.Delete(dir, true); }
            Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            return failed;
        }
    }
}
