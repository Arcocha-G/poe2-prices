// Path of Exile 2 price updater. Node 18+, no packages, nothing tied to one PC or account.
//   node update-prices.mjs [folder]
// Reads poe.ninja's public economy API and writes, in the given folder or else beside this script:
//   prices.json   current prices (read by the currency panel, the loot filter and the overlay)
//   history.json  hourly prices for the last 7 days (panel charts)
//   cache.json    last API answers, so unchanged categories are not downloaded again
//   update.log    the last runs
// Then it runs update-filter.mjs from that folder, if that file exists.
import { readFile, writeFile, rename, access } from 'node:fs/promises';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const DIR = path.resolve(process.argv[2] ?? path.dirname(fileURLToPath(import.meta.url)));
const API = 'https://poe.ninja/poe2/api/economy/';
const HEADERS = { 'User-Agent': 'poe2-price-feed/1.0 (personal hourly script)' };
const KEEP_HOURS = 168;

const EXCHANGE = ['Currency', 'Fragments', 'Abyss', 'UncutGems', 'LineageSupportGems', 'Essences', 'SoulCores',
  'Idols', 'Runes', 'Ritual', 'Expedition', 'Delirium', 'Breach', 'Verisium', 'Forgemarks'];
const STASH = ['UniqueWeapons', 'UniqueArmours', 'UniqueAccessories', 'UniqueFlasks', 'UniqueCharms', 'UniqueJewels',
  'UniqueSanctumRelics', 'UniqueTablets', 'PrecursorTablets'];

const file = (name) => path.join(DIR, name);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const sig = (n) => (Number.isFinite(n) ? Number(n.toPrecision(5)) : null);
const exists = (p) => access(p).then(() => true, () => false);

async function readJson(name, fallback) {
  try { return JSON.parse(await readFile(file(name), 'utf8')); } catch { return fallback; }
}
// Write beside the target and rename, so a reader never sees half a file.
async function writeAtomic(name, text) {
  const tmp = file(name + '.tmp');
  await writeFile(tmp, text, 'utf8');
  for (let i = 0; ; i++) {
    try { return await rename(tmp, file(name)); }
    catch (e) { if (i >= 5) throw e; await sleep(400); } // OneDrive or a reader can hold the file for a moment
  }
}
async function log(line) {
  let old = '';
  try { old = await readFile(file('update.log'), 'utf8'); } catch {}
  const lines = old.split('\n').filter(Boolean).slice(-199);
  lines.push(`${new Date().toISOString()} ${line}`);
  await writeFile(file('update.log'), lines.join('\n') + '\n', 'utf8');
}
async function get(url, etag) {
  const headers = etag ? { ...HEADERS, 'If-None-Match': etag } : HEADERS;
  const res = await fetch(url, { headers, signal: AbortSignal.timeout(20000) });
  if (res.status === 304) return { same: true };
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  return { etag: res.headers.get('etag'), body: await res.json() };
}

function exchangeRows(type, body) {
  const info = new Map((body.items ?? []).map((i) => [i.id, i]));
  return (body.lines ?? []).flatMap((l) => {
    const item = info.get(l.id);
    if (!item || !(l.primaryValue > 0)) return [];
    const gem = /^(Uncut .+ Gem) \(Level (\d+)\)$/.exec(item.name);
    return [{
      key: `${type}/${l.id}`, name: item.name, base: gem ? gem[1] : item.name, level: gem ? Number(gem[2]) : null,
      category: type, kind: 'exchange', divine: l.primaryValue, volume: l.volumePrimaryValue ?? null, listings: null,
      corrupted: null, change7d: l.sparkline?.totalChange ?? null, spark: l.sparkline?.data ?? [], icon: item.image ?? null,
    }];
  });
}
function stashRows(type, body) {
  return (body.lines ?? []).flatMap((l) => (l.primaryValue > 0 ? [{
    key: `${type}/${l.id}`, name: l.name, base: l.baseType || l.name, level: null,
    category: type, kind: 'stash', divine: l.primaryValue, volume: null, listings: l.listingCount ?? null,
    corrupted: l.corrupted ?? null, change7d: l.sparkLine?.totalChange ?? null, spark: l.sparkLine?.data ?? [], icon: l.icon ?? null,
  }] : []));
}

async function main() {
  const leagues = (await get(API + 'leagues')).body;
  const league = leagues[0].id;
  const old = await readJson('cache.json', {});
  const cache = old.league === league ? old : { league, types: {} };
  const now = new Date();
  const failed = [];

  for (const type of [...EXCHANGE, ...STASH]) {
    const kind = EXCHANGE.includes(type) ? 'exchange/current/overview' : 'stash/current/item/overview';
    const url = `${API}${kind}?league=${encodeURIComponent(league)}&type=${type}`;
    try {
      const r = await get(url, cache.types[type]?.etag);
      if (r.same) cache.types[type].checked = now.toISOString();
      else {
        const primary = r.body.core?.primary;
        if (primary !== 'divine') throw new Error(`prices are in ${primary}, expected divine`);
        cache.types[type] = {
          etag: r.etag, checked: now.toISOString(), rates: r.body.core.rates,
          rows: EXCHANGE.includes(type) ? exchangeRows(type, r.body) : stashRows(type, r.body),
        };
      }
    } catch (e) {
      failed.push(`${type}: ${e.message}`);
      if (type === 'Currency') throw new Error(`no currency rates (${e.message})`);
    }
    await sleep(300);
  }

  const { exalted: exPerDiv, chaos: chPerDiv } = cache.types.Currency.rates;
  if (!(exPerDiv > 0 && chPerDiv > 0)) throw new Error('currency rates are missing');

  // History: one point per hour, oldest first.
  const past = await readJson('history.json', {});
  const history = past.league === league ? past : { league, times: [], values: {} };
  const stamp = now.toISOString();
  const lastTime = history.times.at(-1);
  const replace = lastTime && lastTime.slice(0, 13) === stamp.slice(0, 13);
  if (replace) history.times[history.times.length - 1] = stamp; else history.times.push(stamp);
  const n = history.times.length;
  const rows = Object.values(cache.types).flatMap((t) => t.rows);
  for (const row of rows) {
    if (row.kind !== 'exchange') continue;
    const v = (history.values[row.key] ??= []);
    while (v.length < n) v.push(null);
    v[n - 1] = sig(row.divine);
  }
  const drop = Math.max(0, n - KEEP_HOURS);
  history.times.splice(0, drop);
  for (const [key, v] of Object.entries(history.values)) {
    while (v.length < n) v.push(null);
    v.splice(0, drop);
    if (v.every((x) => x === null)) delete history.values[key];
  }
  // Change against the point nearest to `hours` ago, or null when the PC was off then.
  const change = (row, hours, slack) => {
    const v = history.values[row.key];
    if (!v) return null;
    const target = now.getTime() - hours * 3600e3;
    let best = -1, gap = slack * 3600e3;
    history.times.forEach((t, i) => {
      const d = Math.abs(Date.parse(t) - target);
      if (v[i] && i < v.length - 1 && d <= gap) { best = i; gap = d; }
    });
    return best < 0 ? null : Number(((row.divine / v[best] - 1) * 100).toFixed(2));
  };

  const prices = {
    schema: 1, source: 'poe.ninja', league, updated: stamp,
    rates: { exaltedPerDivine: exPerDiv, chaosPerDivine: chPerDiv, exaltedPerChaos: sig(exPerDiv / chPerDiv) },
    categories: Object.fromEntries(Object.entries(cache.types).map(([type, t]) =>
      [type, { kind: EXCHANGE.includes(type) ? 'exchange' : 'stash', checked: t.checked, count: t.rows.length }])),
    items: rows.map((r) => ({
      ...r, divine: sig(r.divine), exalted: sig(r.divine * exPerDiv), chaos: sig(r.divine * chPerDiv),
      change1h: change(r, 1, 0.5), change24h: change(r, 24, 3),
    })),
  };
  const lines = prices.items.map((i) => JSON.stringify(i)).join(',\n');
  await writeAtomic('prices.json', JSON.stringify({ ...prices, items: [] }).replace(/"items":\[\]}$/, () => `"items":[\n${lines}\n]}\n`));
  await writeAtomic('history.json', JSON.stringify(history));
  await writeAtomic('cache.json', JSON.stringify(cache));

  let filter = 'no filter script';
  if (await exists(file('update-filter.mjs'))) {
    const run = spawnSync(process.execPath, [file('update-filter.mjs')], { cwd: DIR, timeout: 60000, windowsHide: true, encoding: 'utf8' });
    filter = run.status === 0 ? 'filter ok' : `filter failed (${run.error?.message ?? (run.stderr || '').trim().split('\n').at(-1) ?? run.status})`;
  }
  await log(`ok ${prices.items.length} items, 1 divine = ${exPerDiv} exalted = ${chPerDiv} chaos, ${filter}${failed.length ? `; kept old prices for ${failed.join(', ')}` : ''}`);
}

main().catch(async (e) => { await log(`FAILED ${e.message}`).catch(() => {}); process.exitCode = 1; });
