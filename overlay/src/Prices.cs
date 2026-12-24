// Price list: loads prices.json and matches text read from the screen to an item name.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FloorPrices
{
    class Entry
    {
        public string Key, Name, Norm;
        public int? Level;
        public double Exalted, Divine;
        public bool Weak;      // thin market: the price is a guess
        public bool Several;   // same name, several versions: this is the cheapest
    }

    class Match { public Entry Item; public int Count; public bool Exact; }

    class PriceBook
    {
        public string League = "", Source = "";
        public DateTime Updated;
        public double ExaltedPerDivine = 1;
        readonly Dictionary<string, Entry> byNorm = new Dictionary<string, Entry>();
        readonly List<Entry> all = new List<Entry>();
        // Uncut gems: normalized base name, then level.
        readonly Dictionary<string, Dictionary<int, Entry>> gems = new Dictionary<string, Dictionary<int, Entry>>();

        public int Count { get { return all.Count + gems.Values.Sum(g => g.Count); } }

        public static string Normalize(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s.Normalize(NormalizationForm.FormD).ToUpperInvariant())
                if (c >= 'A' && c <= 'Z') b.Append(c);
                else if (c == '0') b.Append('O');
                else if (c == '1' || c == '|') b.Append('I');
            return b.ToString();
        }

        static double Num(Dictionary<string, object> d, string k, double missing)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : missing;
        }

        public static PriceBook Parse(string json, string source)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
            var root = js.Deserialize<Dictionary<string, object>>(json);
            var rates = (Dictionary<string, object>)root["rates"];
            var book = new PriceBook
            {
                Source = source,
                League = (string)root["league"],
                Updated = DateTime.Parse((string)root["updated"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
                ExaltedPerDivine = Num(rates, "exaltedPerDivine", 1)
            };
            foreach (Dictionary<string, object> i in (IEnumerable)root["items"])
            {
                string category = (string)i["category"];
                // A tablet's label does not say which of the same-named tablets it is.
                if (category == "PrecursorTablets") continue;
                var e = new Entry
                {
                    Key = (string)i["key"], Name = (string)i["name"],
                    Exalted = Num(i, "exalted", 0), Divine = Num(i, "divine", 0),
                    Weak = Num(i, "volume", 1e9) < 5 || Num(i, "listings", 1e9) < 5
                };
                if (e.Exalted <= 0) continue;
                var leveled = Leveled.Match(e.Name);
                if (leveled.Success)
                {
                    e.Level = int.Parse(leveled.Groups[2].Value);
                    string b = Normalize(leveled.Groups[1].Value);
                    if (!book.gems.ContainsKey(b)) book.gems[b] = new Dictionary<int, Entry>();
                    book.gems[b][e.Level.Value] = e;
                    continue;
                }
                e.Norm = Normalize(e.Name);
                if (e.Norm.Length < 4) continue;
                Entry old;
                if (book.byNorm.TryGetValue(e.Norm, out old))
                {
                    if (e.Exalted < old.Exalted) { old.Key = e.Key; old.Exalted = e.Exalted; old.Divine = e.Divine; old.Weak = e.Weak; }
                    old.Several = true;
                    continue;
                }
                book.byNorm[e.Norm] = e;
                book.all.Add(e);
            }
            if (book.Count == 0) throw new InvalidDataException("the price file has no items");
            return book;
        }

        static readonly Regex Stack = new Regex(@"^\W*([0-9IlO|]{1,4})[\s.,\-]*[xX×]\s+(.+)$");
        // Something short that ends in x but is no number: a stack whose size was not readable.
        static readonly Regex BadStack = new Regex(@"^\S{0,4}[\s.,\-]*[xX×]\s+\S");
        static readonly Regex Leveled = new Regex(@"^(.+) \(Level (\d+)\)$");
        static readonly Regex Gem = new Regex(@"^(.*?)\W*L[EF]VE[LI1]\W*([0-9IlO|SB]{1,2})\W*$", RegexOptions.IgnoreCase);

        static int Digits(string s)
        {
            s = s.Replace('I', '1').Replace('l', '1').Replace('|', '1').Replace('O', '0').Replace('S', '5').Replace('B', '8');
            int n;
            return int.TryParse(s, out n) ? n : -1;
        }

        // text is one whole label line. The whole line must be the item name: "ct Orb of Augmentation"
        // (a half-hidden Perfect Orb) must not be priced as the cheap Orb of Augmentation.
        public Match Find(string text)
        {
            int count = 1;
            var m = Stack.Match(text);
            if (m.Success)
            {
                count = Digits(m.Groups[1].Value);
                if (count < 1) return null;
                text = m.Groups[2].Value;
            }
            else if (BadStack.IsMatch(text)) return null;
            var g = Gem.Match(text);
            if (g.Success)
            {
                string b = Normalize(g.Groups[1].Value);
                string gem = Nearest(b, gems.Keys);
                Entry e;
                return gem != null && gems[gem].TryGetValue(Digits(g.Groups[2].Value), out e) ? new Match { Item = e, Count = count, Exact = gem == b } : null;
            }
            string n = Normalize(text);
            if (n.Length < 4) return null;
            string hit = Nearest(n, byNorm.Keys);
            return hit == null ? null : new Match { Item = byNorm[hit], Count = count, Exact = hit == n };
        }

        // Closest name within about one wrong letter in eight, and only if no other name is as close.
        static string Nearest(string n, ICollection<string> names)
        {
            if (names.Contains(n)) return n;
            int limit = n.Length / 8, best = limit + 1;
            string hit = null;
            bool tie = false;
            if (limit == 0) return null;
            foreach (string name in names)
            {
                if (Math.Abs(name.Length - n.Length) > limit) continue;
                int d = Distance(n, name, limit);
                if (d < best) { best = d; hit = name; tie = false; }
                else if (d == best && d <= limit) tie = true;
            }
            return tie ? null : hit;
        }

        static int Distance(string a, string b, int limit)
        {
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                int low = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    cur[j] = Math.Min(Math.Min(cur[j - 1], prev[j]) + 1, prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    low = Math.Min(low, cur[j]);
                }
                if (low > limit) return limit + 1;
                var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }
    }

    // Finds the price file and keeps it fresh.
    class PriceSource
    {
        readonly string setting, cacheFile;
        DateTime stamp, lastTry;
        public volatile PriceBook Book;
        public volatile string Error = "";

        public PriceSource(string setting, string cacheDir)
        {
            this.setting = setting ?? "";
            cacheFile = Path.Combine(cacheDir, "prices-cache.json");
        }

        static string Local() { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "prices.json"); }

        public void Refresh()
        {
            try
            {
                if (setting.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) FromWeb();
                else FromFile(setting == "" ? Local() : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Environment.ExpandEnvironmentVariables(setting)));
                Error = "";
            }
            catch (Exception e) { Error = e.Message; }
        }

        void FromFile(string path)
        {
            var t = File.GetLastWriteTimeUtc(path);
            if (Book != null && t == stamp) return;
            Book = PriceBook.Parse(File.ReadAllText(path), path);
            stamp = t;
        }

        void FromWeb()
        {
            if (Book == null && File.Exists(cacheFile))
                try { Book = PriceBook.Parse(File.ReadAllText(cacheFile), setting); } catch { }
            // First start without a connection: the price list that came with the program is better than none.
            if (Book == null && File.Exists(Local()))
                try { Book = PriceBook.Parse(File.ReadAllText(Local()), Local()); } catch { }
            // The list changes hourly, so asking every 15 minutes is plenty.
            if (DateTime.UtcNow - lastTry < TimeSpan.FromMinutes(15)) return;
            lastTry = DateTime.UtcNow;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var web = new WebClient { Encoding = Encoding.UTF8 })
            {
                web.Headers["User-Agent"] = "FloorPrices/1.0";
                string json = web.DownloadString(setting);
                Book = PriceBook.Parse(json, setting);
                File.WriteAllText(cacheFile, json);
            }
        }
    }
}
