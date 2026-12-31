// Writes a GIF that plays forever. Windows can write GIFs too, but not how long each picture stays.
// Every picture only holds what changed since the one before, with its own 255 colours, so the file stays small.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AutoCraft
{
    public class GifWriter
    {
        readonly Stream to;
        readonly int w, h;
        byte[] last;

        public GifWriter(Stream to, int width, int height)
        {
            this.to = to; w = width; h = height;
            Say("GIF89a"); Two(w); Two(h);
            to.WriteByte(0x70); to.WriteByte(0); to.WriteByte(0); // no shared colours
            to.WriteByte(0x21); to.WriteByte(0xff); to.WriteByte(11); Say("NETSCAPE2.0"); to.WriteByte(3); to.WriteByte(1); Two(0); to.WriteByte(0); // plays forever
        }

        void Say(string s) { foreach (char c in s) to.WriteByte((byte)c); }
        void Two(int v) { to.WriteByte((byte)v); to.WriteByte((byte)(v >> 8)); }

        // px: 4 bytes per pixel, blue first; the fourth is not used. It must not be changed afterwards.
        public void Add(byte[] px, int milliseconds)
        {
            int left = w, top = h, right = -1, bottom = -1;
            var same = new bool[w * h];
            for (int y = 0, i = 0; y < h; y++)
                for (int x = 0; x < w; x++, i++)
                {
                    int p = i * 4;
                    if (last != null && last[p] == px[p] && last[p + 1] == px[p + 1] && last[p + 2] == px[p + 2]) { same[i] = true; continue; }
                    if (x < left) left = x; if (x > right) right = x; if (y < top) top = y; if (y > bottom) bottom = y;
                }
            if (right < 0) { left = right = top = bottom = 0; }
            last = px;
            int fw = right - left + 1, fh = bottom - top + 1;
            byte[] colours, map = Colours(px, same, out colours);
            var dots = new byte[fw * fh];
            for (int y = 0, o = 0; y < fh; y++)
                for (int x = 0; x < fw; x++, o++)
                {
                    int i = (top + y) * w + left + x;
                    dots[o] = same[i] ? (byte)255 : map[Bucket(px, i * 4, More(i))];
                }
            to.WriteByte(0x21); to.WriteByte(0xf9); to.WriteByte(4); to.WriteByte(0x05); Two(Math.Max(2, milliseconds / 10)); to.WriteByte(255); to.WriteByte(0); // the old picture stays, colour 255 = see through
            to.WriteByte(0x2c); Two(left); Two(top); Two(fw); Two(fh); to.WriteByte(0x87);
            to.Write(colours, 0, 768);
            Pack(dots);
        }

        public void End() { to.WriteByte(0x3b); to.Flush(); }

        // A fine pattern between two colours hides the steps in dark, soft light.
        static readonly int[] Pattern = { 0, 2, 0, 2, 3, 1, 3, 1, 0, 2, 0, 2, 3, 1, 3, 1 };
        static int Bucket(byte[] px, int p, int more) { return (Math.Min(255, px[p + 2] + more) >> 2) << 12 | (Math.Min(255, px[p + 1] + more) >> 2) << 6 | Math.Min(255, px[p] + more) >> 2; }
        int More(int i) { return Pattern[(i / w & 3) * 4 + (i % w & 3)]; }

        class Box { public int From, To, Axis, Size; public long Count; public double Weight { get { return To - From > 1 ? Size * Math.Sqrt(Count) : -1; } } }

        // Splits the colours into 255 groups, always the group with the most to gain. Returns which group each one is in.
        byte[] Colours(byte[] px, bool[] same, out byte[] palette)
        {
            var count = new int[1 << 18]; var sum = new long[3][]; for (int c = 0; c < 3; c++) sum[c] = new long[1 << 18];
            for (int i = 0; i < same.Length; i++)
            {
                if (same[i]) continue;
                int b = Bucket(px, i * 4, More(i));
                count[b]++; sum[0][b] += px[i * 4 + 2]; sum[1][b] += px[i * 4 + 1]; sum[2][b] += px[i * 4];
            }
            int[] used = Enumerable.Range(0, count.Length).Where(b => count[b] > 0).ToArray();
            Func<int, int, int> part = (b, axis) => b >> (12 - 6 * axis) & 63;
            Func<int, int, Box> box = (from, end) =>
            {
                var x = new Box { From = from, To = end };
                for (int c = 0; c < 3; c++)
                {
                    int lo = 63, hi = 0;
                    for (int i = from; i < end; i++) { int v = part(used[i], c); if (v < lo) lo = v; if (v > hi) hi = v; }
                    if (hi - lo > x.Size) { x.Size = hi - lo; x.Axis = c; }
                }
                for (int i = from; i < end; i++) x.Count += count[used[i]];
                return x;
            };
            var all = new List<Box>();
            if (used.Length > 0) all.Add(box(0, used.Length));
            while (all.Count > 0 && all.Count < 255)
            {
                Box most = all[0];
                foreach (Box x in all) if (x.Weight > most.Weight) most = x;
                if (most.Weight <= 0) break;
                int axis = most.Axis;
                int[] piece = used.Skip(most.From).Take(most.To - most.From).OrderBy(b => part(b, axis)).ToArray();
                piece.CopyTo(used, most.From);
                long half = 0; int cut = most.From;
                while (cut < most.To - 1 && (half += count[used[cut]]) * 2 < most.Count) cut++;
                cut = Math.Max(most.From + 1, Math.Min(most.To - 1, cut + 1));
                all.Remove(most); all.Add(box(most.From, cut)); all.Add(box(cut, most.To));
            }
            var map = new byte[1 << 18];
            palette = new byte[768];
            for (int n = 0; n < all.Count; n++)
            {
                for (int i = all[n].From; i < all[n].To; i++) map[used[i]] = (byte)n;
                for (int c = 0; c < 3; c++) { long t = 0; for (int i = all[n].From; i < all[n].To; i++) t += sum[c][used[i]]; palette[n * 3 + c] = (byte)((t + all[n].Count / 2) / all[n].Count); }
            }
            return map;
        }

        // LZW, as the GIF format wants it.
        void Pack(byte[] dots)
        {
            to.WriteByte(8);
            var block = new byte[255]; int used = 0, bits = 0, have = 0, size = 9, next = 258, round = 1;
            var table = new int[1 << 20]; // round << 12 | code, so that it never has to be emptied
            Action<int> put = code =>
            {
                bits |= code << have; have += size;
                while (have >= 8)
                {
                    block[used++] = (byte)bits; bits >>= 8; have -= 8;
                    if (used == 255) { to.WriteByte(255); to.Write(block, 0, 255); used = 0; }
                }
            };
            put(256);
            int now = dots[0];
            for (int i = 1; i < dots.Length; i++)
            {
                int key = now << 8 | dots[i], found = table[key];
                if (found >> 12 == round) { now = found & 4095; continue; }
                put(now);
                if (next < 4096)
                {
                    table[key] = round << 12 | next;
                    if (next == 1 << size) size++;
                    next++;
                }
                else { put(256); round++; next = 258; size = 9; }
                now = dots[i];
            }
            put(now); put(257);
            if (have > 0) { block[used++] = (byte)bits; }
            if (used > 0) { to.WriteByte((byte)used); to.Write(block, 0, used); }
            to.WriteByte(0);
        }
    }
}
