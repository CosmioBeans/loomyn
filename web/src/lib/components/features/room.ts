import { mired } from '../../light/light';
import type { BulbCapabilities, BulbState, LampView, Room } from '../../hub/types';

/** How far apart two lamps can be and still count as showing the same light. */
const SAME = { brightness: 2, mireds: 8, hue: 3, saturation: 3 };

/**
 * A room's lamps as one light, for the room's detail: one set of controls that changes every lamp
 * at once. Built from the lamps that are on (or, with all
 * of them off, the ones that answer):
 *
 * - brightness: their average
 * - white or color: whichever most of them show (white on a tie)
 * - white: their average temperature, in mireds (even steps to the eye)
 * - color: the first color lamp's
 * - capabilities: what every lamp in the room can do
 *
 * The result looks like a lamp (`room:<id>`), so the lamp detail can show it.
 */
export function roomLight(room: Room, lamps: readonly LampView[]): LampView {
  const answering = lamps.filter((l) => l.state.online);
  const lit = answering.filter((l) => l.state.power);
  const basis = (lit.length > 0 ? lit : answering).map((l) => l.state);
  const colors = basis.filter((s) => s.mode === 'color');
  const whites = basis.filter((s) => s.mode !== 'color');
  const first = colors[0] ?? basis[0];

  const state: BulbState = {
    online: answering.length > 0,
    power: lit.length > 0,
    mode: colors.length > whites.length ? 'color' : 'white',
    brightness: basis.length > 0 ? Math.round(average(basis.map((s) => s.brightness))) : 100,
    colorTempK:
      whites.length > 0
        ? Math.round(1e6 / average(whites.map((s) => mired(s.colorTempK))))
        : (basis[0]?.colorTempK ?? 2700),
    hue: first?.hue ?? 0,
    saturation: first?.saturation ?? 100,
    updatedAt: latest(lamps)
  };

  return {
    id: `room:${room.id}`,
    name: room.name,
    roomId: room.id,
    driver: 'room',
    capabilities: shared(lamps.map((l) => l.capabilities)),
    state
  };
}

/** The lamps that answer and show a different light from the room's combined one. */
export function lampsApart(lamps: readonly LampView[], light: LampView): LampView[] {
  return lamps.filter((l) => l.state.online && !sameLight(l.state, light.state));
}

function sameLight(a: BulbState, b: BulbState): boolean {
  if (a.power !== b.power) return false;
  if (!a.power) return true;
  if (a.mode !== b.mode || Math.abs(a.brightness - b.brightness) > SAME.brightness) return false;
  if (a.mode === 'color')
    return (
      hueDistance(a.hue, b.hue) <= SAME.hue &&
      Math.abs(a.saturation - b.saturation) <= SAME.saturation
    );
  return Math.abs(mired(a.colorTempK) - mired(b.colorTempK)) <= SAME.mireds;
}

/**
 * What every lamp can do. When their white ranges don't overlap there is no temperature they all
 * make: the range closes to one point, halfway (in mireds) across the gap.
 */
export function shared(all: readonly BulbCapabilities[]): BulbCapabilities {
  if (all.length === 0) return { minColorTempK: 2700, maxColorTempK: 6500, color: false };
  const min = Math.max(...all.map((c) => c.minColorTempK));
  const max = Math.min(...all.map((c) => c.maxColorTempK));
  const point = min > max ? Math.round(2e6 / (mired(min) + mired(max))) : null;
  return {
    minColorTempK: point ?? min,
    maxColorTempK: point ?? max,
    color: all.every((c) => c.color)
  };
}

const average = (values: readonly number[]): number =>
  values.reduce((sum, v) => sum + v, 0) / values.length;

const hueDistance = (a: number, b: number): number => {
  const d = Math.abs(a - b) % 360;
  return Math.min(d, 360 - d);
};

const latest = (lamps: readonly LampView[]): string =>
  lamps.map((l) => l.state.updatedAt).reduce((a, b) => (b > a ? b : a), '');
