// Floor Prices: one key press reads the item labels on screen once and shows what they are worth.
// It only looks at the picture on the screen. It does not touch the game's memory or files, and sends it no input.
// This product isn't affiliated with or endorsed by Grinding Gear Games in any way.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Floor Prices")]
[assembly: System.Reflection.AssemblyProduct("Floor Prices for Path of Exile 2")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace FloorPrices
{
    class Settings
    {
        public string hotkey = "F4";
        public double minExalted = 5;
        public double showSeconds = 8;
        public string priceSource = "https://raw.githubusercontent.com/Arcocha-G/poe2-prices/gh-pages/prices.json";
        public string startsWith = "PoE Overlay II";

        public static string Folder { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string FilePath { get { return Path.Combine(Folder, "settings.json"); } }

        public static Settings Load()
        {
            try { return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings(); }
            catch (FileNotFoundException) { return new Settings(); }
        }

        // "F4", "Ctrl+D", "Shift+F2"
        public bool Key(out uint mods, out uint key)
        {
            mods = 0; key = 0;
            foreach (string part in hotkey.Split('+').Select(p => p.Trim()))
            {
                if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) mods |= 2;
                else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= 1;
                else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= 4;
                else
                {
                    Keys k;
                    string name = part.Length == 1 && char.IsDigit(part[0]) ? "D" + part : part;
                    if (!Enum.TryParse(name, true, out k)) return false;
                    key = (uint)k;
                }
            }
            return key != 0;
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref PT p);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT from, int key, ref BLEND b, int flags);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    }

    // A window that is drawn over the game and never takes clicks or focus.
    class OverlayWindow : Form
    {
        public OverlayWindow() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Size = new Size(1, 1); }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x8000000 | 0x80 | 0x8; return p; } // layered, click-through, no activate, tool, topmost
        }

        public void Put(Bitmap bmp, Point at)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(mem, hb);
            var pos = new Native.PT { X = at.X, Y = at.Y }; var from = new Native.PT(); var size = new Native.SZ { W = bmp.Width, H = bmp.Height };
            var blend = new Native.BLEND { Alpha = 255, Format = 1 };
            if (!Visible) Show();
            Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref from, 0, ref blend, 2);
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
            Native.SelectObject(mem, old); Native.DeleteObject(hb); Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    class App : Form
    {
        readonly Settings settings;
        readonly PriceSource prices;
        readonly OverlayWindow overlay = new OverlayWindow();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 400 }, hide = new System.Windows.Forms.Timer();
        readonly string demo;
        bool armed, busy, warnedKey;
        int ticks;

        public App(Settings s, string demoTitle)
        {
            settings = s; demo = demoTitle;
            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FloorPrices");
            Directory.CreateDirectory(cache);
            prices = new PriceSource(s.priceSource, cache);
            Task.Run(() => prices.Refresh());

            tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.Text = "Floor Prices: " + s.hotkey;
            var menu = new ContextMenuStrip();
            var status = new ToolStripMenuItem { Enabled = false };
            var auto = new ToolStripMenuItem("Start with Windows (waits for PoE Overlay II)");
            auto.Click += delegate { Startup.Set(!Startup.On); };
            menu.Items.Add(status);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(auto);
            menu.Items.Add("Settings", null, delegate { OpenSettings(); });
            menu.Items.Add("Restart (after changing settings)", null, delegate { tray.Visible = false; Program.Release(); Application.Restart(); });
            menu.Items.Add("Exit", null, delegate { Application.Exit(); });
            menu.Opening += delegate { auto.Checked = Startup.On; status.Text = Status(); };
            tray.ContextMenuStrip = menu;

            hide.Tick += delegate { Clear(); };
            watch.Tick += delegate { Watch(); };
            watch.Start();
            var force = Handle; // the hotkey needs a window handle
        }

        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

        string Status()
        {
            var b = prices.Book;
            if (b == null) return "No prices: " + prices.Error;
            return b.League + ", prices from " + b.Updated.ToLocalTime().ToString("g") + (prices.Error == "" ? "" : " (" + prices.Error + ")");
        }

        void OpenSettings()
        {
            if (!File.Exists(Settings.FilePath)) Program.WriteSettings(settings);
            Process.Start("notepad.exe", "\"" + Settings.FilePath + "\"");
        }

        void Watch()
        {
            // Every 5 s: is the overlay or the game open? Otherwise stay out of sight.
            if (ticks++ % 12 == 0)
            {
                tray.Visible = demo != null || Process.GetProcesses().Any(p =>
                    p.ProcessName.StartsWith(settings.startsWith, StringComparison.OrdinalIgnoreCase) || p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase));
                if (tray.Visible && !Reader.Available && ticks == 1)
                    tray.ShowBalloonTip(8000, "Floor Prices", "Windows has no English text recognition. Add English under Settings > Time & language > Language.", ToolTipIcon.Warning);
                if (tray.Visible) Task.Run(() => prices.Refresh());
            }
            bool front = tray.Visible && IsGame(Native.GetForegroundWindow());
            if (front == armed) return;
            if (!front) { Native.UnregisterHotKey(Handle, 1); Clear(); armed = false; return; }
            uint mods, key;
            // 0x4000: holding the key down does not repeat, so one press is one look at the screen.
            armed = settings.Key(out mods, out key) && Native.RegisterHotKey(Handle, 1, mods | 0x4000, key);
            if (!armed && !warnedKey)
            {
                warnedKey = true;
                tray.ShowBalloonTip(8000, "Floor Prices", "The key " + settings.hotkey + " is invalid or used by another program. Choose another one in Settings.", ToolTipIcon.Warning);
            }
        }

        bool IsGame(IntPtr h)
        {
            var title = new StringBuilder(200);
            Native.GetWindowText(h, title, 200);
            if (demo != null) return title.ToString() == demo;
            if (title.ToString() != "Path of Exile 2") return false;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312) Scan();
            base.WndProc(ref m);
        }

        void Clear() { hide.Stop(); if (overlay.Visible) overlay.Hide(); }

        async void Scan()
        {
            IntPtr game = Native.GetForegroundWindow();
            if (busy || !IsGame(game)) return;
            busy = true;
            try
            {
                if (overlay.Visible) { Clear(); Native.DwmFlush(); Native.DwmFlush(); } // do not read our own tags
                Native.RECT r; var p = new Native.PT();
                Native.GetClientRect(game, out r); Native.ClientToScreen(game, ref p);
                if (r.R < 200 || r.B < 200) return;
                var area = new Rectangle(p.X, p.Y, r.R, r.B);
                using (var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                    var book = prices.Book;
                    var labels = book == null ? new List<Label>() : await Task.Run(() => Reader.Read(shot, book, null));
                    if (!IsGame(Native.GetForegroundWindow())) return;
                    using (var layer = Program.Compose(area.Size, labels, book, settings, prices.Error)) overlay.Put(layer, area.Location);
                }
                hide.Interval = (int)Math.Max(500, settings.showSeconds * 1000);
                hide.Start();
            }
            catch (Exception e) { tray.ShowBalloonTip(5000, "Floor Prices", e.GetBaseException().Message, ToolTipIcon.Error); }
            finally { busy = false; }
        }

        protected override void Dispose(bool d) { if (d) { Native.UnregisterHotKey(Handle, 1); tray.Dispose(); overlay.Dispose(); } base.Dispose(d); }
    }

    // A shortcut in the user's Startup folder, easy to see and to delete.
    static class Startup
    {
        static string Link { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Floor Prices.lnk"); } }
        public static bool On { get { return File.Exists(Link); } }
        public static void Set(bool on)
        {
            if (!on) { File.Delete(Link); return; }
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic s = shell.CreateShortcut(Link);
            s.TargetPath = Application.ExecutablePath;
            s.WorkingDirectory = Settings.Folder;
            s.Save();
        }
    }

    static class Program
    {
        static Mutex single;
        public static void Release() { if (single != null) { single.Dispose(); single = null; } }

        public static void WriteSettings(Settings s)
        {
            string text = new JavaScriptSerializer().Serialize(s).Replace("{", "{\r\n  ").Replace(",\"", ",\r\n  \"").Replace("}", "\r\n}");
            File.WriteAllText(Settings.FilePath, text);
        }

        public static Bitmap Compose(Size size, List<Label> labels, PriceBook book, Settings s, string error)
        {
            var layer = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(layer))
            {
                var all = new Rectangle(Point.Empty, size);
                if (book == null) { Tags.Note(g, "Floor Prices: no price list (" + error + ")", all); return layer; }
                Tags.Draw(g, labels, book, s.minExalted);
                double hours = (DateTime.UtcNow - book.Updated).TotalHours;
                int shown = labels.Count(l => l.Hit.Item.Exalted * l.Hit.Count >= s.minExalted);
                if (hours > 6) Tags.Note(g, "Prices are " + (hours < 48 ? (int)hours + " hours" : (int)(hours / 24) + " days") + " old", all);
                else if (shown == 0) Tags.Note(g, "No listed prices of " + Tags.Amount(s.minExalted) + " exalted or more. Unidentified gear can't be priced from its label.", all);
            }
            return layer;
        }

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Settings settings;
            try { settings = Settings.Load(); }
            catch (Exception e) { MessageBox.Show("settings.json could not be read:\n" + e.Message, "Floor Prices"); return 1; }

            // --test picture.png result.png report.txt [prices.json]: price a saved picture instead of the screen
            if (args.Length >= 4 && args[0] == "--test")
            {
                var src = new PriceSource(args.Length > 4 ? args[4] : settings.priceSource, Path.GetTempPath());
                src.Refresh();
                var trace = new List<string>();
                try
                {
                    if (src.Book == null) throw new Exception(src.Error);
                    using (var file = new Bitmap(args[1]))
                    using (var shot = new Bitmap(file.Width, file.Height, PixelFormat.Format32bppRgb))
                    {
                        using (var g = Graphics.FromImage(shot)) g.DrawImage(file, 0, 0, file.Width, file.Height);
                        var sw = Stopwatch.StartNew();
                        var labels = Reader.Read(shot, src.Book, trace);
                        trace.Add("time ms " + sw.ElapsedMilliseconds);
                        using (var layer = Compose(shot.Size, labels, src.Book, settings, ""))
                        using (var g = Graphics.FromImage(shot)) g.DrawImage(layer, 0, 0);
                        shot.Save(args[2], ImageFormat.Png);
                        foreach (var l in labels) trace.Add("LABEL " + l.Hit.Count + "x " + l.Hit.Item.Name + " | " + Tags.Amount(l.Hit.Item.Exalted * l.Hit.Count) + " ex | " + l.Box);
                    }
                }
                catch (Exception e) { trace.Add("ERROR " + e); }
                File.WriteAllLines(args[3], trace);
                return 0;
            }

            bool first;
            single = new Mutex(true, "FloorPricesForPoE2", out first);
            if (!first) return 0;
            // --demo "window title": treat another window as the game, for trying it out
            Application.Run(new App(settings, args.Length == 2 && args[0] == "--demo" ? args[1] : null) { });
            return 0;
        }
    }
}
