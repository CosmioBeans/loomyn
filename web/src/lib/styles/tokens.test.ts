import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { apcaContrast, wcagContrast } from '#lib/light/contrast.js';
import type { Oklch } from '#lib/light/light.js';

/** The tokens as the browser gets them: read from tokens.css itself, not copied here. */
const css = readFileSync(new URL('./tokens.css', import.meta.url), 'utf8');
const root = css.slice(css.indexOf(':root {'), css.indexOf('\n}', css.indexOf(':root {')));

const declared = new Map<string, string>();
for (const [, name, value] of root.matchAll(/^\s*--([a-z0-9-]+):\s*([^;]+);/gm)) {
  declared.set(name, value.trim());
}

/** An opaque color token, following var() to the ramp. */
function color(name: string): Oklch {
  const value = declared.get(name);
  if (value === undefined) throw new Error(`--${name} isn't declared`);
  const ref = /^var\(--([a-z0-9-]+)\)$/.exec(value);
  if (ref) return color(ref[1]);
  const m = /^oklch\(([\d.]+) ([\d.]+) ([\d.]+)\)$/.exec(value);
  if (!m) throw new Error(`--${name} isn't an opaque oklch color: ${value}`);
  return [Number(m[1]), Number(m[2]), Number(m[3])];
}

const lc = (text: string, background: string): number =>
  Math.abs(apcaContrast(color(text), color(background)));
const ratio = (a: string, b: string): number => wcagContrast(color(a), color(b));

describe('the gray ramp', () => {
  const ramp = Array.from({ length: 12 }, (_, i) => color(`gray-${i + 1}`));

  it('is true gray, from dark to light', () => {
    for (const [, c] of ramp) expect(c).toBe(0);
    for (let i = 1; i < ramp.length; i++) expect(ramp[i][0]).toBeGreaterThan(ramp[i - 1][0]);
  });

  it('never reaches pure black or pure white', () => {
    expect(ramp[0][0]).toBeGreaterThan(0.05);
    expect(ramp[11][0]).toBeLessThan(0.97);
  });
});

describe('contrast targets', () => {
  // APCA is the target, on the page; WCAG 2 AA is the floor everywhere text sits.
  it.each([
    ['ink-1', 90],
    ['ink-2', 60],
    ['ink-3', 45],
    ['ink-off', 30]
  ])('%s reaches Lc %i on the page', (ink, target) => {
    expect(lc(ink, 'room')).toBeGreaterThanOrEqual(target);
  });

  it.each(['room', 'surface', 'raised', 'control'])('text on %s meets WCAG AA', (background) => {
    for (const ink of ['ink-1', 'ink-2', 'ink-3']) {
      expect(ratio(ink, background)).toBeGreaterThanOrEqual(4.5);
    }
  });

  it('secondary text stays readable on raised surfaces', () => {
    expect(lc('ink-1', 'raised')).toBeGreaterThanOrEqual(90);
    expect(lc('ink-2', 'raised')).toBeGreaterThanOrEqual(60);
  });

  it.each(['room', 'surface', 'raised', 'well'])(
    'a control edge stands out 3:1 against %s',
    (next) => {
      expect(ratio('edge', next)).toBeGreaterThanOrEqual(3);
    }
  );

  it.each(['room', 'surface', 'raised'])('the focus ring stands out 3:1 against %s', (next) => {
    expect(ratio('ink-1', next)).toBeGreaterThanOrEqual(3);
  });

  it('the primary button reads as strongly as page text', () => {
    expect(lc('on-primary', 'primary')).toBeGreaterThanOrEqual(90);
    expect(ratio('on-primary', 'primary')).toBeGreaterThanOrEqual(7);
  });

  it.each(['room', 'raised'])('fault text meets WCAG AA on %s', (background) => {
    expect(ratio('fault', background)).toBeGreaterThanOrEqual(4.5);
    expect(lc('fault', background)).toBeGreaterThanOrEqual(45);
  });

  it('surfaces step up from the page so each level shows', () => {
    const order = ['well', 'room', 'surface', 'raised', 'control', 'control-hover'].map(
      (n) => color(n)[0]
    );
    for (let i = 1; i < order.length; i++)
      expect(order[i] - order[i - 1]).toBeGreaterThanOrEqual(0.03);
  });
});

describe('token names', () => {
  // A component using a name nothing declares gets no color at all, silently. Every var(--x) in
  // the dashboard must be declared somewhere: in tokens.css, a component, or a style attribute.
  // Bits UI sets its own --bits-* names on the elements it positions.
  const src = fileURLToPath(new URL('../../', import.meta.url));
  const files = readdirSync(src, { recursive: true, encoding: 'utf8' })
    .filter((f) => /\.(svelte|css|ts)$/.test(f) && !f.endsWith('.test.ts'))
    .map((f) => readFileSync(src + f, 'utf8'));
  const text = files.join('\n');

  it('only uses names that are declared', () => {
    const names = new Set<string>();
    for (const [, n] of text.matchAll(/--([a-z][a-z0-9-]*)\s*:/g)) names.add(n);
    for (const [, n] of text.matchAll(/style:--([a-z][a-z0-9-]*)/g)) names.add(n);
    const used = new Set<string>();
    for (const [, n] of text.matchAll(/var\(--([a-z][a-z0-9-]*)/g)) used.add(n);
    for (const [, n] of text.matchAll(/tokenMs\('--([a-z][a-z0-9-]*)'/g)) used.add(n);
    const missing = [...used].filter((n) => !names.has(n) && !n.startsWith('bits-'));
    expect(missing.sort()).toEqual([]);
  });
});
