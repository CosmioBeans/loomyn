import { describe, expect, it } from 'vitest';
import type { BulbState, LampView } from '../../hub/types';
import { lampsApart, roomLight, shared } from './room';

const bedroom = { id: 'bedroom', name: 'Bedroom' };

function lamp(id: string, state: Partial<BulbState>, minK = 1800): LampView {
  return {
    id,
    name: id,
    roomId: 'bedroom',
    driver: 'loomyn',
    capabilities: { minColorTempK: minK, maxColorTempK: 6500, color: true },
    state: {
      online: true,
      power: true,
      mode: 'white',
      brightness: 100,
      colorTempK: 2700,
      hue: 0,
      saturation: 100,
      updatedAt: '2026-12-01T17:00:00Z',
      ...state
    }
  };
}

describe('roomLight', () => {
  it('is the lamps that are on: their average brightness and temperature, in mireds', () => {
    const light = roomLight(bedroom, [
      lamp('a', { brightness: 20, colorTempK: 2000 }),
      lamp('b', { brightness: 60, colorTempK: 3000 }),
      lamp('c', { power: false, brightness: 100, colorTempK: 6500 })
    ]);
    expect(light.state).toMatchObject({ online: true, power: true, mode: 'white', brightness: 40 });
    // 500 and 333.3 mireds average to 416.7: 2400 K, not the 2500 K a plain average would give.
    expect(light.state.colorTempK).toBe(2400);
    expect(light).toMatchObject({ id: 'room:bedroom', name: 'Bedroom', roomId: 'bedroom' });
  });

  it('shows what most lamps show, and the first color', () => {
    const light = roomLight(bedroom, [
      lamp('a', { mode: 'color', hue: 280, saturation: 70 }),
      lamp('b', { mode: 'color', hue: 30, saturation: 100 }),
      lamp('c', { mode: 'white' })
    ]);
    expect(light.state).toMatchObject({ mode: 'color', hue: 280, saturation: 70 });
    // A tie stays white.
    expect(roomLight(bedroom, [lamp('a', { mode: 'color' }), lamp('b', {})]).state.mode).toBe(
      'white'
    );
  });

  it('is off when every lamp is off, keeping their light for when it comes on', () => {
    const light = roomLight(bedroom, [
      lamp('a', { power: false, brightness: 30, colorTempK: 1800 }),
      lamp('b', { power: false, brightness: 50, colorTempK: 1800 })
    ]);
    expect(light.state).toMatchObject({ power: false, brightness: 40, colorTempK: 1800 });
  });

  it('leaves out lamps that do not answer, and is offline when none do', () => {
    const light = roomLight(bedroom, [
      lamp('a', { brightness: 80 }),
      lamp('b', { online: false, brightness: 10 })
    ]);
    expect(light.state.brightness).toBe(80);
    expect(roomLight(bedroom, [lamp('a', { online: false })]).state.online).toBe(false);
    expect(roomLight(bedroom, []).state.online).toBe(false);
  });

  it('offers only what every lamp in the room can do', () => {
    const light = roomLight(bedroom, [lamp('a', {}), lamp('b', {}, 2700)]);
    expect(light.capabilities).toEqual({ minColorTempK: 2700, maxColorTempK: 6500, color: true });
  });
});

describe('shared', () => {
  const caps = (min: number, max: number, color = true) => ({
    minColorTempK: min,
    maxColorTempK: max,
    color
  });

  it('is the overlap of the white ranges, and color only if every lamp has it', () => {
    expect(shared([caps(1800, 6500), caps(2700, 5000, false)])).toEqual(caps(2700, 5000, false));
    expect(shared([caps(2000, 3000), caps(3000, 6500)])).toEqual(caps(3000, 3000));
  });

  it('closes to one point, halfway in mireds, when the ranges do not overlap', () => {
    // 3000 K and 4000 K are 333.3 and 250 mireds; halfway is 291.7 mireds, 3429 K.
    const both = shared([caps(1800, 3000), caps(4000, 6500)]);
    expect(both).toEqual(caps(3429, 3429));
  });

  it('offers a default range when there are no lamps', () => {
    expect(shared([])).toEqual(caps(2700, 6500, false));
  });
});

describe('lampsApart', () => {
  it('finds the lamps showing something else, for pins on the color disc', () => {
    const lamps = [
      lamp('a', { mode: 'color', hue: 280, saturation: 70 }),
      lamp('b', { mode: 'color', hue: 281, saturation: 71 }), // close enough: the same
      lamp('c', { mode: 'color', hue: 30, saturation: 100 }),
      lamp('d', { online: false, mode: 'color', hue: 120 })
    ];
    expect(lampsApart(lamps, roomLight(bedroom, lamps)).map((l) => l.id)).toEqual(['c']);
  });

  it('treats hues either side of red as close', () => {
    const lamps = [lamp('a', { mode: 'color', hue: 359 }), lamp('b', { mode: 'color', hue: 1 })];
    expect(lampsApart(lamps, roomLight(bedroom, lamps))).toEqual([]);
  });
});
