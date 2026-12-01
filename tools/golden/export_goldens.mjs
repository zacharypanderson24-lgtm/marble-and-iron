// Renders reference portraits with the ORIGINAL V63 generator (reference/v63/*.html)
// in headless Chrome and writes them to tests/goldens/portraits as PNG files, plus a manifest.
//
// Usage:
//   cd tools/golden && npm install && node export_goldens.mjs [--chrome /path/to/chrome]
// Needs playwright-core and a Chrome/Chromium install (or set CHROME=/path/to/chrome).
//
// The goldens are the ground truth for portrait parity: the Unity/C# composer must
// reproduce every one of them byte for byte (see Assets/MarbleIron/Tests and tests/dotnet).

import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL, fileURLToPath } from 'node:url';

const require = createRequire(import.meta.url);
let chromium;
try { ({ chromium } = require('playwright-core')); }
catch { ({ chromium } = require(process.env.PLAYWRIGHT_CORE || 'playwright-core')); }

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const htmlPath = path.join(root, 'reference/v63/roman_character_creator_v63.html');
const dataPath = path.join(root, 'Assets/MarbleIron/Resources/Portraits/V63/appearance_data.json');
const outDir = path.join(root, 'tests/goldens/portraits');
const argChrome = process.argv.indexOf('--chrome');
const executablePath = argChrome > 0 ? process.argv[argChrome + 1] : (process.env.CHROME || undefined);

const D = JSON.parse(fs.readFileSync(dataPath, 'utf8'));
const keys = o => Object.keys(o);
const hairs = ['bald', 'cropped', 'caesar_fringe', 'curly', 'side_part', 'wavy', 'receding', 'shoulder_length', 'braided_side'];
const beards = ['none', 'stubble', 'close_trimmed', 'short_beard', 'imperial_trim', 'full', 'rounded_philosopher', 'curled_beard', 'pointed', 'natural_long'];
const textiles = keys(D.pal.palettes.textile);
const roleOf = {};
for (const [role, outfits] of Object.entries(D.roles)) for (const o of outfits) roleOf[o] = role;

// Small deterministic generator so the custom-hex cases are stable between runs.
let seed = 12345;
const rnd = () => (seed = (seed * 1103515245 + 12345) >>> 0) / 4294967296;
const hex = () => '#' + Math.floor(rnd() * 0x1000000).toString(16).padStart(6, '0');

const base = {
  version: 63, age: 'adult', archetype: 'aristocrat', climate: 'temperate', face: 'standard',
  skin: 'peach', hair: 'side_part', hair_color: 'brown', brows: 'straight',
  eyes: 'standard', beard: 'none', clothing: 'patrician_toga', headwear: 'none',
  clothing_color: 'original', headwear_color: 'original'
};
const cases = [];
const add = (group, over) => cases.push({ id: `${group}_${String(cases.length).padStart(4, '0')}`, ...base, ...over });

// 1. Every outfit x every compatible headwear x every hairstyle (fitted hair coverage).
for (const outfit of keys(D.compat)) for (const hw of D.compat[outfit]) for (const hair of hairs)
  add('wardrobe', { archetype: roleOf[outfit], clothing: outfit, headwear: hw, hair });
// 2. Every skin x every age stage.
for (const skin of keys(D.skins)) for (const age of D.ages) add('skin', { skin, age, beard: 'short_beard' });
// 3. Every hair colour x every beard, cycling brows and eyes.
let i = 0;
for (const hc of keys(D.hairs)) for (const beard of beards) {
  add('hair', { hair_color: hc, beard, brows: ['short', 'straight', 'thick'][i % 3],
    eyes: ['standard', 'narrow', 'round', 'heavy_lidded'][i % 4], hair: hairs[i % 9] }); i++;
}
// 4. Every outfit x every colour x every non-none headwear (dye + headwear coordination).
for (const outfit of keys(D.compat)) for (const color of ['original', ...textiles]) for (const hw of D.compat[outfit].filter(h => h !== 'none'))
  add('dye', { archetype: roleOf[outfit], clothing: outfit, headwear: hw, clothing_color: color });
// 5. Custom hex colours on every outfit with each headwear option.
for (const outfit of keys(D.compat)) for (const hw of D.compat[outfit]) for (let k = 0; k < 2; k++)
  add('hex', { archetype: roleOf[outfit], clothing: outfit, headwear: hw, clothing_color: hex(), hair: hairs[(k * 4) % 9] });
// 6. Normalisation edge cases (invalid / legacy values the composer must repair like V63 does).
add('norm', { hair: 'swept' });
add('norm', { archetype: 'military', clothing: 'patrician_toga' });
add('norm', { clothing: 'patrician_toga', headwear: 'legionary_helmet' });
add('norm', { clothing_color: 'not_a_colour' });
add('norm', { skin: 'unknown', hair_color: 'unknown', age: 'ancient', eyes: '??' });

fs.mkdirSync(outDir, { recursive: true });
for (const f of fs.readdirSync(outDir)) if (f.endsWith('.png')) fs.unlinkSync(path.join(outDir, f));

const browser = await chromium.launch({ executablePath, args: ['--force-color-profile=srgb'] });
const page = await browser.newPage();
await page.goto(pathToFileURL(htmlPath).href);
await page.waitForFunction(() => typeof renderFrame === 'function');

const manifest = [];
for (const c of cases) {
  const { id, ...requested } = c;
  const res = await page.evaluate(async (req) => {
    Object.assign(state, req);
    await renderFrame();
    return { normalized: { ...state }, png: document.getElementById('portrait').toDataURL('image/png') };
  }, requested);
  fs.writeFileSync(path.join(outDir, id + '.png'), Buffer.from(res.png.split(',')[1], 'base64'));
  manifest.push({ id, requested, normalized: res.normalized });
}
await browser.close();
fs.writeFileSync(path.join(outDir, 'manifest.json'), JSON.stringify({
  generator: 'reference/v63/roman_character_creator_v63.html',
  note: 'Background #4c516e and the 2px frame are part of these reference images.',
  count: manifest.length, cases: manifest
}, null, 1));
console.log(`Wrote ${manifest.length} goldens to ${path.relative(root, outDir)}`);
