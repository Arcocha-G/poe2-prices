// node build-filter.mjs <folder>: rebuilds the loot filter from that folder's prices.json.
// If it can't, the filter published last time stays and only a warning is shown.
import { copyFileSync, mkdtempSync, rmSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
const out = path.resolve(process.argv[2]);
const src = fileURLToPath(new URL('filter', import.meta.url));
const work = mkdtempSync(path.join(path.dirname(out), '.filter-')); // same disk as the result, so it can be renamed into place
copyFileSync(path.join(out, 'prices.json'), path.join(work, 'prices.json'));
copyFileSync(path.join(src, 'filter-template.txt'), path.join(work, 'filter-template.txt'));
const run = spawnSync(process.execPath, [path.join(src, 'update-filter.mjs'), work, path.join(out, 'Arcocha-Money-Maker.filter')], { encoding: 'utf8' });
if (run.status === 0) console.log(run.stdout.trim());
else console.log(`::warning::Loot filter not rebuilt: ${(run.stderr || '').split('\n').find((l) => l.includes('Error')) ?? run.status}`);
copyFileSync(path.join(src, 'LICENSE-NeverSink.txt'), path.join(out, 'LICENSE-NeverSink.txt'));
rmSync(work, { recursive: true, force: true });
