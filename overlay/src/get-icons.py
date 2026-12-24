"""Collects the item icons named in prices.json into icons.zip (40 px PNG), so the program itself never downloads any.
Run:  uv run --with pillow get-icons.py ["path to prices.json"]"""
import io, json, pathlib, sys, tempfile, urllib.request, zipfile
from concurrent.futures import ThreadPoolExecutor
from PIL import Image

here = pathlib.Path(__file__).parent
prices = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else here.parent / "prices.json"
raw = pathlib.Path(tempfile.gettempdir()) / "floorprices-icons-raw"
raw.mkdir(exist_ok=True)
items = [i for i in json.loads(prices.read_text("utf-8"))["items"]
         if i["kind"] == "exchange" and (i["icon"] or "").startswith("https://assets.poe.ninja/")]

def fetch(url):
    f = raw / url.split("//")[1].replace("/", "_")
    if not f.exists():
        req = urllib.request.Request(url, headers={"User-Agent": "FloorPrices-build/1.0"})
        f.write_bytes(urllib.request.urlopen(req, timeout=20).read())
    im = Image.open(f).convert("RGBA")
    im.thumbnail((40, 40), Image.LANCZOS)
    out = io.BytesIO(); im.save(out, "PNG", optimize=True)
    return out.getvalue()

urls = sorted({i["icon"] for i in items})
with ThreadPoolExecutor(4) as pool:
    png = dict(zip(urls, pool.map(fetch, urls)))
with zipfile.ZipFile(here / "icons.zip", "w", zipfile.ZIP_STORED) as z:
    for i in items:
        z.writestr(i["key"].replace("/", "_") + ".png", png[i["icon"]])
im = Image.open(io.BytesIO(png[next(i["icon"] for i in items if i["key"] == "Currency/divine")]))
big = Image.new("RGBA", (48, 48)); big.paste(im, ((48 - im.width) // 2, (48 - im.height) // 2)); big.save(here / "app.ico", sizes=[(48, 48), (32, 32), (16, 16)])
print(len(items), "icons from", len(urls), "pictures,", (here / "icons.zip").stat().st_size // 1024, "KB")
