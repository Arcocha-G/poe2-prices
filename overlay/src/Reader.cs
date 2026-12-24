// Reads item labels from one picture of the game, using the text recognition built into Windows.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace FloorPrices
{
    class Label
    {
        public string Text;
        public RectangleF Words;  // the text
        public Rectangle Box;     // the label around it
        public Match Hit;
    }

    static class Reader
    {
        public static bool Available { get { return Engine() != null; } }

        static OcrEngine Engine()
        {
            foreach (string tag in new[] { "en-US", "en-GB", "en" })
            {
                var e = OcrEngine.TryCreateFromLanguage(new Language(tag));
                if (e != null) return e;
            }
            return OcrEngine.TryCreateFromUserProfileLanguages(); // item names are plain Latin letters
        }

        public static List<Label> Read(Bitmap shot, PriceBook book, List<string> trace)
        {
            // Labels are about 1/60 of the window height; recognition works best when they are around 40 px.
            double scale = Math.Max(1, Math.Min(3, 2400.0 / shot.Height));
            int w = (int)(shot.Width * scale), h = (int)(shot.Height * scale);
            byte[] bgra = new byte[w * h * 4];
            using (var big = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(big))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(shot, new Rectangle(0, 0, w, h), 0, 0, shot.Width, shot.Height, GraphicsUnit.Pixel);
                }
                var d = big.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                Marshal.Copy(d.Scan0, bgra, 0, bgra.Length);
                big.UnlockBits(d);
            }
            // Loot filters use many color pairs. Nearly every pair has good contrast in the red or in the green channel.
            // The third pass stretches faint contrast, for pairs such as dark red on red.
            int reach = Math.Max(8, h / 70);
            var passes = new Func<byte[]>[] { () => Channel(bgra, 2), () => Channel(bgra, 1), () => Stretch(Channel(bgra, 2), w, h, reach) }
                .Select(make => Task.Run(() => Pass(make(), w, h))).ToArray();
            Task.WaitAll(passes);

            var hits = new List<Label>();
            foreach (var seg in passes.SelectMany(p => p.Result))
            {
                seg.Words = new RectangleF((float)(seg.Words.X / scale), (float)(seg.Words.Y / scale),
                    (float)(seg.Words.Width / scale), (float)(seg.Words.Height / scale));
                seg.Hit = book.Find(seg.Text);
                if (seg.Hit != null) hits.Add(seg);
                if (trace != null) trace.Add((seg.Hit == null ? "  -  " : "  ok ") + seg.Text + (seg.Hit == null ? "" : "  =>  " + seg.Hit.Count + "x " + seg.Hit.Item.Name));
            }
            // The passes read the same label more than once. The best reading is the one that lost the least:
            // it saw the stack size, matched letter for letter, and is the widest.
            var found = new List<Label>();
            foreach (var hit in hits.OrderByDescending(x => x.Hit.Count > 1).ThenByDescending(x => x.Hit.Exact).ThenByDescending(x => x.Words.Width))
                if (!found.Any(f => f.Words.IntersectsWith(hit.Words)))
                {
                    hit.Box = FindBox(bgra, w, h, scale, hit.Words);
                    found.Add(hit);
                }
            return found;
        }

        static byte[] Channel(byte[] bgra, int channel)
        {
            var gray = new byte[bgra.Length / 4];
            for (int i = 0, p = channel; i < gray.Length; i++, p += 4) gray[i] = bgra[p];
            return gray;
        }

        // Each pixel relative to the average of its surroundings, amplified.
        static byte[] Stretch(byte[] gray, int w, int h, int reach)
        {
            var sum = new long[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                long row = 0;
                for (int x = 0; x < w; x++) sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + (row += gray[y * w + x]);
            }
            var result = new byte[gray.Length];
            for (int y = 0; y < h; y++)
            {
                int t = Math.Max(0, y - reach) * (w + 1), b = Math.Min(h, y + reach + 1) * (w + 1);
                int rows = Math.Min(h, y + reach + 1) - Math.Max(0, y - reach);
                for (int x = 0; x < w; x++)
                {
                    int l = Math.Max(0, x - reach), r = Math.Min(w, x + reach + 1);
                    long mean = (sum[b + r] - sum[b + l] - sum[t + r] + sum[t + l]) / (rows * (r - l));
                    long v = 150 + (gray[y * w + x] - mean) * 3;
                    result[y * w + x] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
                }
            }
            return result;
        }

        static List<Label> Pass(byte[] gray, int w, int h)
        {
            OcrResult result;
            using (var bmp = SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(gray), BitmapPixelFormat.Gray8, w, h))
            {
                var op = Engine().RecognizeAsync(bmp);
                while (op.Status == AsyncStatus.Started) Thread.Sleep(5);
                if (op.Status != AsyncStatus.Completed) throw new Exception("Windows text recognition failed", op.ErrorCode);
                result = op.GetResults();
            }

            var segments = new List<Label>();
            foreach (var line in result.Lines)
            {
                Label cur = null;
                foreach (var word in line.Words)
                {
                    var b = word.BoundingRect;
                    var r = new RectangleF((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height);
                    // A wide gap means the next word belongs to another label.
                    if (cur != null && r.X - cur.Words.Right < 0.9 * Math.Max(r.Height, cur.Words.Height))
                    {
                        cur.Text += " " + word.Text;
                        cur.Words = RectangleF.Union(cur.Words, r);
                    }
                    else segments.Add(cur = new Label { Text = word.Text, Words = r });
                }
            }
            return segments;
        }

        // Walks outwards from the text over the label's plain background to find its edges.
        static Rectangle FindBox(byte[] px, int w, int h, double scale, RectangleF t)
        {
            int y = (int)((t.Y + t.Height / 2) * scale), reach = (int)(t.Height * 1.2 * scale), gap = (int)Math.Max(2, t.Height * scale * 0.12);
            int left = Edge(px, w, h, (int)(t.Left * scale) - gap, y, -1, reach);
            int right = Edge(px, w, h, (int)(t.Right * scale) + gap, y, 1, reach);
            float pad = t.Height * 0.25f;
            return Rectangle.FromLTRB((int)(left / scale), (int)(t.Top - pad), (int)Math.Ceiling(right / scale), (int)(t.Bottom + pad));
        }

        static int Edge(byte[] px, int w, int h, int x, int y, int step, int reach)
        {
            x = Math.Max(0, Math.Min(w - 1, x)); y = Math.Max(0, Math.Min(h - 1, y));
            int start = (y * w + x) * 4;
            for (int i = 1; i <= reach; i++)
            {
                int nx = x + i * step;
                if (nx < 0 || nx >= w) return x + (i - 1) * step;
                int p = (y * w + nx) * 4;
                if (Math.Abs(px[p] - px[start]) + Math.Abs(px[p + 1] - px[start + 1]) + Math.Abs(px[p + 2] - px[start + 2]) > 90) return nx;
            }
            return x + reach / 3 * step; // no clear edge
        }
    }
}
