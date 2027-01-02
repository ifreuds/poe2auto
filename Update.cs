// Updates: looks for a newer version, checks the download and swaps the program files.
// Settings, rules and logs are never part of a package and never touched.
//
// The feed is the newest GitHub release: latest.json and AutoCraft-<version>.zip, both made by package.ps1.
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    // latest.json
    public class Release
    {
        public string Version { get; set; }
        public string Sha256 { get; set; }
        public List<string> Notes { get; set; }
        public string File { get { return "AutoCraft-" + Version + ".zip"; } } // never taken from the feed

        public Release() { Version = ""; Sha256 = ""; Notes = new List<string>(); }

        public static Release Read(string json)
        {
            Release r = new JavaScriptSerializer().Deserialize<Release>(json);
            if (r == null || Number(r.Version) == null || (r.Sha256 ?? "").Length != 64) throw new InvalidDataException("The update list could not be read.");
            if (r.Notes == null) r.Notes = new List<string>();
            return r;
        }

        static Version Number(string s) { Version v; return System.Version.TryParse(s ?? "", out v) ? v : null; }

        public bool NewerThan(string mine) { Version a = Number(Version), b = Number(mine); return a != null && b != null && a > b; }
    }

    public static class Updater
    {
#if TESTFEED
        public static string Feed = "http://127.0.0.1:8123/"; // the Windows check on GitHub builds this one, it is never handed out
#else
        public static string Feed = "https://github.com/ifreuds/poe2auto/releases/latest/download/";
#endif
        const string Aside = ".replaced", Incoming = ".incoming", Before = "previous";

        // What the app writes itself. Add new settings and log files here.
        static readonly string[] Own = { "settings.json", "config.json", "waystone.json", "waystones.jsonl", "tablet.json", "tablet-rolls.json", "tablet-odds.json", "tablet-runs.json", "jewel.json", "jewel-log.json", "craft-log.json", "craft-folders.json", "prices.json", "price-notes.json", "searches.json", "market.json.gz", "history.jsonl" };

        static byte[] Get(string name)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var web = new WebClient())
            {
                web.Headers[HttpRequestHeader.UserAgent] = "AutoCraft";
                return web.DownloadData(Feed + name);
            }
        }

        public static Release Latest() { return Release.Read(Encoding.UTF8.GetString(Get("latest.json")).TrimStart('\uFEFF')); }

        public static byte[] Download(Release r) { return Checked(Get(r.File), r.Sha256); }

        public static byte[] Checked(byte[] zip, string sha256)
        {
            using (SHA256 h = SHA256.Create())
                if (!string.Equals(BitConverter.ToString(h.ComputeHash(zip)).Replace("-", ""), sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The download is damaged or not the right file.");
            return zip;
        }

        // The files of a package, without the AutoCraft folder around them.
        public static Dictionary<string, byte[]> Open(byte[] zip)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    string name = e.FullName.Replace('\\', '/');
                    if (name.EndsWith("/")) continue;
                    if (!name.StartsWith("AutoCraft/")) throw new InvalidDataException("Unexpected file in the update: " + name);
                    name = name.Substring(10);
                    string[] parts = name.Split('/');
                    if (parts.Any(p => p.Trim(' ', '.').Length == 0) || name.Contains(":") || parts.Length > 1 && parts[0] != "fonts" || Own.Contains(name, StringComparer.OrdinalIgnoreCase) || name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unexpected file in the update: " + name);
                    using (Stream s = e.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); files[name] = m.ToArray(); }
                }
            if (!files.ContainsKey("AutoCraft.exe")) throw new InvalidDataException("The update has no AutoCraft.exe in it.");
            return files;
        }

        // Swaps the files that differ. A running exe can be renamed but not overwritten, so the old ones step aside first.
        // Returns what puts everything back. If something fails here, everything is already back.
        public static Action Install(string dir, Dictionary<string, byte[]> files)
        {
            string keep = Path.Combine(dir, Before);
            if (Directory.Exists(keep)) Directory.Delete(keep, true);
            foreach (string n in files.Keys.Concat(Own))
            {
                string from = Path.Combine(dir, n), to = Path.Combine(keep, n);
                if (!File.Exists(from)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
            }
            var undo = new Stack<Action>();
            Action back = () => { while (undo.Count > 0) undo.Pop()(); };
            try
            {
                foreach (KeyValuePair<string, byte[]> x in files)
                {
                    string at = Path.Combine(dir, x.Key);
                    if (File.Exists(at) && File.ReadAllBytes(at).SequenceEqual(x.Value)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(at));
                    File.WriteAllBytes(at + Incoming, x.Value);
                    undo.Push(() => File.Delete(at + Incoming));
                    if (File.Exists(at))
                    {
                        File.Delete(at + Aside);
                        File.Move(at, at + Aside);
                        undo.Push(() => File.Move(at + Aside, at));
                    }
                    File.Move(at + Incoming, at);
                    undo.Push(() => File.Delete(at));
                }
            }
            catch { back(); throw; }
            return back;
        }

        // After a restart the old files are no longer in use.
        public static void CleanUp(string dir)
        {
            foreach (string d in new[] { dir, Path.Combine(dir, "fonts") })
                try { foreach (string f in Directory.GetFiles(d, "*" + Aside)) File.Delete(f); } catch { }
        }
    }
}
