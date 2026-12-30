// Rebuilds "Arcocha Money Maker.filter" from prices.json. Node 18+, no packages.
// update-prices.mjs runs this after every price update; it can also be run by hand:
//   node update-filter.mjs [folder with prices.json and filter-template.txt] [output .filter file]
// Reads:  prices.json, filter-template.txt (NeverSink's filter plus Arcocha's fixed rules)
// Writes: the .filter file, only when a rule changed, and filter-status.json (last check, rates, what moved)
import { readFileSync, writeFileSync, renameSync, existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const DIR = path.resolve(process.argv[2] ?? path.dirname(fileURLToPath(import.meta.url)));
const OUT = path.resolve(process.argv[3] ?? path.join(DIR, '..', 'Arcocha Money Maker.filter'));
const MARK = '#@@LIVE_PRICES@@';
const MARK_UNIQUES = '#@@LIVE_UNIQUES@@';

// Tier limits, in Chaos Orbs. Edit these to be pickier or looser.
const LIMITS = { S: 8, A: 1, B: 0.4, C: 0.16 }; // anything below C is small and silent
const STACKS = [2, 3, 5, 10, 20, 50];
const UNIQUE_LISTINGS = 5; // ignore unique prices based on fewer listings
const NAMES = { S: 'always grab', A: 'worth a stop', B: 'decent', C: 'minor', D: 'small and silent' };
// Cheap items from league mechanics and crafting (splinters, essences, emotions, runes, omens...) still get the minimum look.
// Only cheap support gems stay small. Single splinters keep NeverSink's own looks, which grow with the stack.
const MAY_BE_SMALL = new Set(['LineageSupportGems']);

// Everything that goes in the Currency stash tab except HIDDEN below (Arcocha wants it visible, cheap or not). What is shown never looks
// worse than this; when the price lifts one into a tier above, it gets that tier's look instead.
const USEFUL = {
  orbs: [
    "Ancient Infuser", "Arcanist's Etcher", "Architect's Orb", "Armourer's Scrap", "Artificer's Orb",
    "Blacksmith's Whetstone", "Chaos Orb", "Core Destabiliser", "Cryptic Key", "Crystallised Corruption",
    "Divine Orb", "Exalted Orb", "Fracturing Orb", "Gemcutter's Prism", "Glassblower's Bauble", "Greater Chaos Orb",
    "Greater Exalted Orb", "Greater Jeweller's Orb", "Greater Regal Orb", "Hinekora's Lock",
    "Kamasa's Orb of Sacrifice", "Kopec's Orb of Sacrifice", "Mirror of Kalandra", "Orb of Alchemy",
    "Orb of Annulment", "Orb of Chance", "Orb of Extraction", "Perfect Chaos Orb", "Perfect Exalted Orb",
    "Perfect Jeweller's Orb", "Perfect Orb of Augmentation", "Perfect Orb of Transmutation", "Perfect Regal Orb",
    "Regal Orb", "Vaal Arcanist's Infuser", "Vaal Armourer's Infuser", "Vaal Blacksmith's Infuser",
    "Vaal Catalysing Infuser", "Vaal Cultivation Orb", "Vaal Orb", "Vaal Siphoner", "Yaomac's Orb of Sacrifice",
    "Yugul's Orb of Sacrifice",
  ],
  common: [
    "Chance Shard", "Greater Orb of Augmentation",
    "Greater Orb of Transmutation", "Lesser Jeweller's Orb", "Orb of Augmentation", "Orb of Transmutation",
  ],
};
// Never shown, at any stack size (Arcocha, 24 Dec).
const HIDDEN = ['Alchemy Shard', "Artificer's Shard", 'Regal Shard', 'Scroll of Wisdom', 'Transmutation Shard'];
// Currency tab items worth less than this many Exalted Orbs are hidden, unless the whole stack is worth it.
// These always show, and so does anything whose price is too thinly traded to trust.
const CURRENCY_MIN_EXALTED = 1;
const ALWAYS = ['Chance Shard', 'Exalted Orb', 'Regal Orb'];
const USEFUL_LOOK = {
  orbs: ['SetFontSize 40', 'SetTextColor 255 225 150 255', 'SetBorderColor 255 225 150 255', 'SetBackgroundColor 60 45 10 255',
    'MinimapIcon 2 White Circle'],
  common: ['SetFontSize 37', 'SetTextColor 255 225 150 255', 'SetBorderColor 150 125 70 255', 'SetBackgroundColor 35 28 8 255'],
};

// Strictness, chosen by Arcocha on cards on 30 Dec 2026.
const MECHANIC_MIN_EXALTED = 1; // runes, essences, emotions, omens... worth less than this are hidden; 0 shows them all. Splinters and Verisium always show.
const HIDE_UNIQUES = ['low']; // unique groups to hide: 'low' = never worth much, 'check' = usually cheap with one jackpot
const GEM_MIN_EXALTED = 1; // uncut gems worth less are hidden in maps

const HIDE_LOOK = ['SetFontSize 18', 'DisableDropSound True'];

const LOOK = {
  S: ['SetFontSize 45', 'SetTextColor 255 0 0 255', 'SetBorderColor 255 0 0 255', 'SetBackgroundColor 255 255 255 255',
    'PlayAlertSound 6 300', 'PlayEffect Red', 'MinimapIcon 0 Red Star'],
  A: ['SetFontSize 45', 'SetTextColor 255 255 255 255', 'SetBorderColor 255 255 255 255', 'SetBackgroundColor 245 105 90 255',
    'PlayAlertSound 1 300', 'PlayEffect Red', 'MinimapIcon 0 Red Circle'],
  B: ['SetFontSize 42', 'SetTextColor 0 0 0 255', 'SetBorderColor 0 0 0 255', 'SetBackgroundColor 245 105 90 255',
    'PlayAlertSound 2 300', 'PlayEffect Yellow', 'MinimapIcon 1 Yellow Circle'],
  C: ['SetFontSize 42', 'SetTextColor 0 0 0 255', 'SetBorderColor 0 0 0 255', 'SetBackgroundColor 245 139 87 255',
    'MinimapIcon 1 Yellow Circle', 'PlayEffect White Temp'],
  D: ['SetFontSize 32', 'SetTextColor 170 158 130 230', 'SetBorderColor 90 85 70 200', 'SetBackgroundColor 20 20 0 200',
    'DisableDropSound True'],
};
// Uniques below the A tier, in NeverSink's own quieter unique looks.
const UNIQUE_LOOK = {
  check: ['SetFontSize 42', 'SetTextColor 0 0 0 255', 'SetBorderColor 0 0 0 255', 'SetBackgroundColor 188 96 37 255',
    'PlayAlertSound 3 150', 'PlayEffect Blue', 'MinimapIcon 1 Blue Star'],
  B: ['SetFontSize 42', 'SetTextColor 188 96 37 255', 'SetBorderColor 188 96 37 255', 'SetBackgroundColor 53 13 13 255',
    'PlayEffect Brown Temp', 'MinimapIcon 2 Brown Star'],
  low: ['SetFontSize 36', 'SetTextColor 188 96 37 255'],
};

const read = (name) => readFileSync(path.join(DIR, name), 'utf8');
const tierOf = (chaos) => Object.keys(LIMITS).find((t) => chaos >= LIMITS[t]) ?? 'D';
// Few trades means the price is a guess: those items keep NeverSink's own tier.
const traded = (i) => i.volume >= 1 || i.volume / i.divine >= 50;
const list = (names) => [...names].sort().map((n) => `"${n}"`).join(' ');
const block = (note, conditions, look) => [`Show # ${note}`, ...[...conditions, ...look].map((l) => '\t' + l), ''].join('\n') + '\n';

function writeSafely(target, text) {
  const tmp = path.join(DIR, 'filter.tmp'); // not in the game folder, so the game never lists it
  writeFileSync(tmp, text, 'utf8');
  for (let i = 0; ; i++) {
    try { return renameSync(tmp, target); }
    catch (e) {
      if (i >= 5) throw e;
      Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 500); // OneDrive can hold the file for a moment
    }
  }
}

const prices = JSON.parse(read('prices.json'));
const template = read('filter-template.txt').replace(/\r/g, '');
const { exaltedPerChaos, exaltedPerDivine, chaosPerDivine } = prices.rates;
if (prices.schema !== 1) throw new Error(`unknown price file version ${prices.schema}`);
if (![exaltedPerChaos, exaltedPerDivine, chaosPerDivine].every((r) => r > 0)) throw new Error('rates are missing');
for (const m of [MARK, MARK_UNIQUES]) if (template.split(m).length !== 2) throw new Error(`filter-template.txt needs ${m} exactly once`);

// One name the game does not know makes it reject the whole filter, so only names already in NeverSink's filter are used.
const known = new Set([...template.matchAll(/^#?\tBaseType == [^\n]*/gm)].flatMap((l) => [...l[0].matchAll(/"([^"]+)"/g)].map((m) => m[1])));

const single = {}, stacks = {}, gems = {}, tiers = {}, skipped = [];
const cheapMechanics = {};
const cheap = {}; // currency tab items under the minimum, by the stack size that reaches it
const inTab = new Set(Object.values(USEFUL).flat()), mechanics = [];
let priced = 0;
const put = (group, key, name) => (group[key] ??= new Set()).add(name);
for (const i of prices.items) {
  if (i.kind !== 'exchange' || i.name === 'Verisium') continue; // Verisium only matters in big stacks; NeverSink has rules for those
  if (!(i.chaos > 0) || !traded(i) || HIDDEN.includes(i.base)) continue;
  const isGem = i.level != null; // gem rules match part of the name, the way NeverSink's own do
  if (!isGem && !known.has(i.base)) { skipped.push(i.name); continue; }
  const hide = inTab.has(i.base) && !ALWAYS.includes(i.base) && i.exalted < CURRENCY_MIN_EXALTED;
  const isMechanic = !isGem && !inTab.has(i.base) && !MAY_BE_SMALL.has(i.category) && !i.base.endsWith(' Splinter');
  const drop = (isGem && i.exalted < GEM_MIN_EXALTED) || (isMechanic && i.exalted < MECHANIC_MIN_EXALTED);
  const tier = hide || drop ? 'hidden' : tierOf(i.chaos);
  tiers[i.name] = tier;
  priced++;
  if (isGem) { (gems[tier] ??= []).push(i); continue; }
  if (drop) put(cheapMechanics, Math.ceil(MECHANIC_MIN_EXALTED / i.exalted), i.base);
  else if (hide) put(cheap, Math.ceil(CURRENCY_MIN_EXALTED / i.exalted), i.base);
  else if (tier === 'D' && !MAY_BE_SMALL.has(i.category)) {
    if (!inTab.has(i.base) && !i.base.endsWith(' Splinter')) mechanics.push(i.base);
  } else put(single, tier, i.base);
  for (const up of ['S', 'A']) { // a stack that reaches a higher tier gets that tier's look
    if (LIMITS[up] <= i.chaos) continue;
    const n = STACKS.find((s) => s * i.chaos >= LIMITS[up]);
    if (n) put(stacks, `${up} ${n}`, i.base);
  }
}
if (priced < 300) throw new Error(`only ${priced} usable prices, keeping the current filter`);

// Uniques drop unidentified, so only the base is known. Rank a base by its cheapest unique, because that is what
// usually drops; the best one only earns a calmer "check it" look when the usual drop is worth little.
const uniques = {};
for (const i of prices.items) {
  if (i.kind !== 'stash' || !i.category.startsWith('Unique')) continue;
  if (!(i.chaos > 0) || !known.has(i.base)) continue;
  const names = (uniques[i.base] ??= {});
  const u = (names[i.name] ??= { clean: Infinity, any: Infinity, listings: 0 });
  u.any = Math.min(u.any, i.chaos);
  if (!i.corrupted) u.clean = Math.min(u.clean, i.chaos); // corrupted copies only count for uniques that have no others
  u.listings += i.listings ?? 0;
}
const uniqueTiers = { S: [], A: [], check: [], B: [], low: [] };
for (const [base, names] of Object.entries(uniques)) {
  const all = Object.values(names).map((u) => ({ chaos: Number.isFinite(u.clean) ? u.clean : u.any, listings: u.listings }));
  const solid = all.filter((u) => u.listings >= UNIQUE_LISTINGS).map((u) => u.chaos);
  if (!solid.length) continue; // too few listings: NeverSink's own tier stays
  const usual = Math.min(...all.map((u) => u.chaos)), best = Math.max(...solid);
  const tier = usual >= LIMITS.A ? tierOf(usual) : best >= LIMITS.S ? 'check'
    : usual >= LIMITS.B || best >= LIMITS.A ? 'B' : 'low';
  uniqueTiers[tier].push(base);
  tiers[`Unique ${base}`] = tier;
}
const ranked = new Set(Object.values(uniqueTiers).flat());

const from = (t) => (t === 'D' ? `under ${LIMITS.C} chaos` : `${LIMITS[t]}+ chaos`);
let rules = block('never shown', [`BaseType == ${list(HIDDEN)}`], HIDE_LOOK).replace('Show', 'Hide');
const uniqueBlock = (tier, note, look) => {
  if (!uniqueTiers[tier].length) return '';
  const hide = HIDE_UNIQUES.includes(tier);
  const b = block(`uniques: ${note}`, ['Rarity Unique', `BaseType == ${list(uniqueTiers[tier])}`], hide ? HIDE_LOOK : look);
  return hide ? b.replace('Show', 'Hide') : b;
};
rules += uniqueBlock('S', `every unique on this base sells for ${LIMITS.S}+ chaos`, LOOK.S);
rules += uniqueBlock('A', `every unique on this base sells for ${LIMITS.A}+ chaos`, LOOK.A);
const uniqueRules = uniqueBlock('check', `usually under ${LIMITS.A} chaos, but one unique on this base sells for ${LIMITS.S}+ chaos`, UNIQUE_LOOK.check)
  + uniqueBlock('B', `usually ${LIMITS.B}+ chaos, or cheap with one worth ${LIMITS.A}+ chaos`, UNIQUE_LOOK.B)
  + uniqueBlock('low', `usually under ${LIMITS.B} chaos, none worth ${LIMITS.A}+`, UNIQUE_LOOK.low);
// An orb with too few trades has no live tier; it only needs the minimum look where the template has no better one.
const quiet = new Set([...template.matchAll(/^Show # [^\n]*\n(?:\t[^\n]*\n)+/gm)].filter((b) => / !minimum\n/.test(b[0]))
  .flatMap((b) => [...(b[0].match(/\tBaseType == [^\n]*/)?.[0] ?? '').matchAll(/"([^"]+)"/g)].map((m) => m[1])));
const minimum = (names) => names.filter((n) => known.has(n) && (tiers[n] ? tiers[n] === 'D' : quiet.has(n)));
for (const g of (gems.hidden ?? []).sort((a, b) => (a.name < b.name ? -1 : 1))) {
  rules += block(`under ${GEM_MIN_EXALTED} exalted: ${g.name}`, [`GemLevel ${g.level}`, `BaseType "${g.base}"`, 'AreaLevel >= 75'], HIDE_LOOK).replace('Show', 'Hide');
}
for (const t of ['S', 'A', 'B', 'C', 'D']) {
  if (t === 'D') {
    for (const [what, group, min, look] of [['currency', cheap, CURRENCY_MIN_EXALTED, USEFUL_LOOK.common], ['mechanic items', cheapMechanics, MECHANIC_MIN_EXALTED, USEFUL_LOOK.orbs]]) {
      for (const n of Object.keys(group).map(Number).sort((x, y) => x - y)) {
        rules += block(`${what}: a stack of ${n}+ is worth ${min}+ exalted`, [`StackSize >= ${n}`, `BaseType == ${list(group[n])}`], look);
      }
      const names = Object.values(group).flatMap((c) => [...c]);
      if (names.length) rules += block(`${what} under ${min} exalted: hidden`, [`BaseType == ${list(names)}`], HIDE_LOOK).replace('Show', 'Hide');
    }
  }
  if (t === 'D') for (const [k, what] of [['orbs', 'currency tab orbs'], ['common', 'currency tab, common orbs and shards']]) {
    const names = minimum(USEFUL[k]);
    if (names.length) rules += block(`${what}: at least this look`, [`BaseType == ${list(names)}`], USEFUL_LOOK[k]);
  }
  if (t === 'D' && mechanics.length) rules += block('league mechanic and crafting items: always visible, whatever the price', [`BaseType == ${list(new Set(mechanics))}`], USEFUL_LOOK.orbs);
  if (single[t]) rules += block(`${from(t)} each: ${NAMES[t]}`, [`BaseType == ${list(single[t])}`], LOOK[t]);
  for (const g of (gems[t] ?? []).sort((a, b) => (a.name < b.name ? -1 : 1))) {
    // cheap gems stay visible while levelling, where they are used rather than sold
    const where = t === 'D' ? ['AreaLevel >= 75'] : [];
    rules += block(`${from(t)}: ${g.name}`, [`GemLevel ${g.level}`, `BaseType "${g.base}"`, ...where], LOOK[t]);
  }
  // Stacks for the next tier must come before the smaller look of a single item.
  const next = { S: 'S', A: 'A' }[t];
  if (next) for (const n of [...STACKS].reverse()) {
    const names = stacks[`${next} ${n}`];
    if (names) rules += block(`stacks of ${n}+ worth ${LIMITS[next]}+ chaos`, [`StackSize >= ${n}`, `BaseType == ${list(names)}`], LOOK[next]);
  }
}

const ex = (t) => (LIMITS[t] * exaltedPerChaos).toFixed(1);
const header = `#===============================================================================================================
# ARCOCHA MONEY MAKER - live price rules on top of NeverSink's filter (MIT licence, credits below)
# Prices: ${prices.source}, ${prices.league}, ${prices.updated}
# 1 divine = ${chaosPerDivine} chaos = ${exaltedPerDivine} exalted
# White/red: ${LIMITS.S}+ chaos. Coral with white text: ${LIMITS.A}+ chaos. Coral with black text: ${ex('B')}+ exalted. Orange: ${ex('C')}+ exalted. Small: less.
# Cream text on dark brown: cheaper currency (1+ exalted), and league mechanic and crafting items at any price.
# Made by update-filter.mjs. Changes made here by hand are lost at the next price update.
#===============================================================================================================

`;
// NeverSink's fixed loud unique tiers come first in the filter, so take the bases ranked above out of them.
const base = template.replace(/^Show # [^\n]*\$type->uniques \$tier->(?:t1|t2|multispecialhigh) [^\n]*\n(?:\t[^\n]*\n)+/gm, (b) => {
  let left = 0;
  const out = b.replace(/^\tBaseType == (.*)$/m, (_, names) => {
    const keep = [...names.matchAll(/"([^"]+)"/g)].map((m) => m[1]).filter((n) => !ranked.has(n));
    left = keep.length;
    return `\tBaseType == ${list(keep)}`;
  });
  return left ? out : '';
});
const text = base.replace(MARK + '\n', () => header + rules).replace(MARK_UNIQUES + '\n', () => uniqueRules);
const compare = (s) => s.replace(/\r/g, '').replace(/^#.*\n/gm, '');
const changed = !existsSync(OUT) || compare(readFileSync(OUT, 'utf8')) !== compare(text);
if (changed) writeSafely(OUT, text.replace(/\n/g, '\r\n'));

let old = {};
try { old = JSON.parse(read('filter-status.json')); } catch {}
const moved = Object.keys({ ...old.tiers, ...tiers }).filter((n) => old.tiers && old.tiers[n] !== tiers[n])
  .map((n) => ({ item: n, from: old.tiers[n] ?? null, to: tiers[n] ?? null }));
const status = {
  checked: new Date().toISOString(), prices: prices.updated,
  filterChanged: changed ? new Date().toISOString() : old.filterChanged ?? null,
  rates: prices.rates, limitsInChaos: LIMITS, itemsPriced: priced,
  lastMoves: moved.length ? moved : old.lastMoves ?? [], notInFilter: skipped, tiers,
};
writeFileSync(path.join(DIR, 'filter-status.json'), JSON.stringify(status, null, 1), 'utf8');
console.log(`${changed ? 'filter updated' : 'filter unchanged'}: ${priced} prices, ${moved.length} moved`);
