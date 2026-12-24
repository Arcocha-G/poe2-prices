// node build-site.mjs <folder>: puts the panel and the overlay download beside the prices and writes latest.json, the small file it loads first.
import { copyFile, readFile, writeFile } from 'node:fs/promises';
import vm from 'node:vm';
const out = process.argv[2];
const here = (name) => new URL(`site/${name}`, import.meta.url);
const Feed = vm.runInNewContext(`${await readFile(here('feed.js'), 'utf8')};Feed`, { JSON });
const prices = JSON.parse(await readFile(`${out}/prices.json`, 'utf8'));
await writeFile(`${out}/latest.json`, JSON.stringify(Feed.pack(prices)));
await copyFile(here('index.html'), `${out}/index.html`);
await copyFile(new URL('overlay/FloorPrices.zip', import.meta.url), `${out}/FloorPrices.zip`);
await writeFile(`${out}/.nojekyll`, '');
