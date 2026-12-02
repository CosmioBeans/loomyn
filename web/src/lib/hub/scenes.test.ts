import { describe, expect, it } from 'vitest';
import { sceneCommand, sceneShowing } from './scenes';
import type { BulbState, LampView, Scene, SceneLight } from './types';

const state = (s: Partial<BulbState>): BulbState => ({
  online: true,
  power: true,
  mode: 'white',
  brightness: 50,
  colorTempK: 3000,
  hue: 0,
  saturation: 0,
  updatedAt: '2026-12-01T00:00:00Z',
  ...s
});

const lamp = (id: string, s: Partial<BulbState>): LampView => ({
  id,
  name: id,
  roomId: 'office',
  driver: 'fake',
  capabilities: { minColorTempK: 2700, maxColorTempK: 6500, color: true },
  state: state(s)
});

const white: SceneLight = {
  lampId: 'a',
  power: true,
  mode: 'white',
  brightness: 50,
  colorTempK: 3000,
  hue: null,
  saturation: null
};
const red: SceneLight = {
  lampId: 'b',
  power: true,
  mode: 'color',
  brightness: 80,
  colorTempK: null,
  hue: 358,
  saturation: 100
};
const off: SceneLight = { ...white, lampId: 'c', power: false };
const scene: Scene = {
  id: 'evening',
  name: 'Evening',
  roomId: 'office',
  lights: [white, red, off]
};

describe('sceneCommand', () => {
  it('sends what the hub sends for each kind of light', () => {
    expect(sceneCommand(white)).toEqual({ power: true, brightness: 50, colorTempK: 3000 });
    expect(sceneCommand(red)).toEqual({ power: true, brightness: 80, hue: 358, saturation: 100 });
    expect(sceneCommand(off)).toEqual({ power: false });
  });
});

describe('sceneShowing', () => {
  const lamps = {
    a: lamp('a', { brightness: 51, colorTempK: 3040 }),
    b: lamp('b', { mode: 'color', brightness: 80, hue: 2, saturation: 99 }),
    c: lamp('c', { power: false, brightness: 12 })
  };

  it('is showing when every lamp is close to its light (hue wraps around)', () => {
    expect(sceneShowing(scene, lamps)).toBe(true);
  });

  it('is not showing when one lamp differs, is silent or is missing', () => {
    expect(sceneShowing(scene, { ...lamps, a: lamp('a', { brightness: 70 }) })).toBe(false);
    expect(sceneShowing(scene, { ...lamps, b: lamp('b', { mode: 'white', brightness: 80 }) })).toBe(
      false
    );
    expect(sceneShowing(scene, { ...lamps, c: lamp('c', { power: true }) })).toBe(false);
    expect(sceneShowing(scene, { ...lamps, a: lamp('a', { online: false }) })).toBe(false);
    expect(sceneShowing(scene, { a: lamps.a, b: lamps.b })).toBe(false);
    expect(sceneShowing({ ...scene, lights: [] }, lamps)).toBe(false);
  });
});
