// Draws the price tags: item icon to the left of the label, price and currency icon to the right.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace FloorPrices
{
    static class Icons
    {
        static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();
        static ZipArchive zip;

        public static Image Get(string key)
        {
            Image img;
            if (cache.TryGetValue(key, out img)) return img;
            if (zip == null)
            {
                var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icons.zip");
                if (s == null) return null;
                zip = new ZipArchive(s);
            }
            var e = zip.GetEntry(key.Replace('/', '_') + ".png");
            if (e != null)
                using (var s = e.Open())
                {
                    var m = new MemoryStream();
                    s.CopyTo(m);
                    img = Image.FromStream(m); // the stream must outlive the image
                }
            return cache[key] = img;
        }
    }

    static class Tags
    {
        static readonly Color Back = Color.FromArgb(235, 14, 14, 16), Text = Color.FromArgb(240, 236, 222), Top = Color.FromArgb(255, 214, 80);

        public static string Amount(double v)
        {
            string f = v < 10 ? "0.#" : "0";
            return v.ToString(f, CultureInfo.CurrentCulture);
        }

        public static void Draw(Graphics g, List<Label> labels, PriceBook book, double minExalted)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            foreach (var l in labels.OrderBy(l => l.Hit.Item.Exalted * l.Hit.Count))
            {
                var item = l.Hit.Item;
                double ex = item.Exalted * l.Hit.Count, div = item.Divine * l.Hit.Count;
                if (ex < minExalted) continue;
                bool big = div >= 1;
                string s = (item.Weak ? "~" : "") + Amount(big ? div : ex) + (item.Several ? "+" : "");
                int h = Math.Max(18, l.Box.Height - 2), y = l.Box.Top + (l.Box.Height - h) / 2;

                var icon = Icons.Get(item.Key);
                if (icon != null)
                {
                    var r = new Rectangle(l.Box.Left - h - 3, y, h, h);
                    Fill(g, r);
                    g.DrawImage(icon, Fit(icon, Rectangle.Inflate(r, -2, -2)));
                }
                using (var font = new Font("Segoe UI", h * 0.58f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(big ? Top : Text))
                {
                    var size = g.MeasureString(s, font, 999, StringFormat.GenericTypographic);
                    var coin = Icons.Get(big ? "Currency/divine" : "Currency/exalted");
                    if (coin == null) { s += big ? " div" : " ex"; size = g.MeasureString(s, font, 999, StringFormat.GenericTypographic); }
                    int tw = (int)Math.Ceiling(size.Width), cw = coin == null ? 0 : h - 2;
                    var r = new Rectangle(l.Box.Right + 3, y, tw + cw + h / 2, h);
                    Fill(g, r);
                    g.DrawString(s, font, brush, r.X + h / 4f, y + (h - size.Height) / 2, StringFormat.GenericTypographic);
                    if (coin != null) g.DrawImage(coin, Fit(coin, new Rectangle(r.Right - cw - 2, y + 1, cw, h - 2)));
                }
            }
        }

        public static void Note(Graphics g, string text, Rectangle area)
        {
            using (var font = new Font("Segoe UI", Math.Max(13, area.Height / 75f), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(Text))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var size = g.MeasureString(text, font);
                var r = new Rectangle(area.X + (area.Width - (int)size.Width) / 2 - 8, area.Y + area.Height / 8, (int)size.Width + 16, (int)size.Height + 8);
                Fill(g, r);
                g.DrawString(text, font, brush, r.X + 8, r.Y + 4);
            }
        }

        static void Fill(Graphics g, Rectangle r)
        {
            using (var b = new SolidBrush(Back)) g.FillRectangle(b, r);
            using (var p = new Pen(Color.FromArgb(120, 150, 130, 90))) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        static Rectangle Fit(Image i, Rectangle r)
        {
            double k = Math.Min((double)r.Width / i.Width, (double)r.Height / i.Height);
            int w = (int)(i.Width * k), h = (int)(i.Height * k);
            return new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
        }
    }
}
