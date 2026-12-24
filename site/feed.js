// Turns the updater's prices.json and history.json into the two small documents the panel keeps online.
// A row is [key, name, category, price in divines, volume in divines, 1h %, 24h %, 7d %, seven daily % points].
const Feed = {
  pack(p) {
    const fixed = { 'Currency/divine': 1, 'Currency/chaos': 1 / p.rates.chaosPerDivine, 'Currency/exalted': 1 / p.rates.exaltedPerDivine };
    const rows = p.items.filter((i) => i.kind === 'exchange')
      .map((i) => [i.key, i.name, i.category, fixed[i.key] ?? i.divine, i.volume, i.change1h, i.change24h, i.change7d, i.spark]);
    return { updated: p.updated, league: p.league, rates: p.rates, rows };
  },
  // Hourly prices for as many of the most traded items as fit in one online document.
  packHistory(h, latest, limit = 200000) {
    const keep = ['Currency/divine', 'Currency/chaos', 'Currency/exalted'];
    const order = [...keep, ...latest.rows.filter((r) => !keep.includes(r[0]))
      .sort((a, b) => (b[2] === 'Currency') - (a[2] === 'Currency') || (b[4] || 0) - (a[4] || 0)).map((r) => r[0])];
    const values = {};
    let size = JSON.stringify(h.times).length;
    for (const key of order) {
      if (!h.values[key]) continue;
      size += JSON.stringify(h.values[key]).length + key.length + 6;
      if (size > limit) break;
      values[key] = h.values[key];
    }
    return { league: h.league, times: h.times, values };
  },
};
