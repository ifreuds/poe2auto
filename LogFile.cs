// Keeps the text logs small: the oldest lines go first. The numbers the app counts with are in their own files.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AutoCraft
{
    public static class LogFile
    {
        public const long Limit = 5 * 1024 * 1024; // about 15,000 gear rolls

        // Over the limit, the newest half stays, from the start of a line. Returns whether something was cut.
        public static bool Trim(string path, long limit = Limit)
        {
            var f = new FileInfo(path);
            if (!f.Exists || f.Length <= limit) return false;
            string part = path + ".new";
            using (FileStream from = File.OpenRead(path))
            {
                from.Seek(-limit / 2, SeekOrigin.End);
                for (int b = from.ReadByte(); b >= 0 && b != '\n'; b = from.ReadByte()) { }
                using (FileStream to = File.Create(part)) from.CopyTo(to);
            }
            File.Replace(part, path, null);
            return true;
        }
    }

    // The newest lines of the run, for "Show details". A page with thousands of lines would be slow.
    public class LogTail
    {
        public const int Most = 300;
        readonly Queue<string> lines = new Queue<string>();
        int gone;

        public void Clear() { lock (lines) { lines.Clear(); gone = 0; } }
        public void AppendLine(string s) { lock (lines) { lines.Enqueue(s); if (lines.Count > Most) { lines.Dequeue(); gone++; } } }
        public string Text(string file) { lock (lines) return (gone > 0 ? "The first " + gone + " lines are only in " + file + "." + Environment.NewLine : "") + string.Join(Environment.NewLine, lines.ToArray()); }
    }
}
