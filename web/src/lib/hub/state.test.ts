import { describe, expect, it } from 'vitest';
import { HOLD_MS, HubState } from './state.svelte';
import type { HomeLayout, LampView } from './types';

function lamp(id: string, roomId: string | null, brightness = 50): LampView {
  return {
    id,
    name: `Lamp ${id.toUpperCase()}`,
    roomId,
    driver: 'fake',
    capabilities: { minColorTempK: 2700, maxColorTempK: 6500, color: true },
    state: {
      online: true,
      power: true,
      mode: 'white',
      brightness,
      colorTempK: 2700,
      hue: 0,
      saturation: 0,
      updatedAt: ''
    }
  };
}

const layout: HomeLayout = {
  version: 1,
  revision: 4,
  rooms: [
    { id: 'office', name: 'Office' },
    { id: 'hall', name: 'Hall' }
  ],
  lamps: [
    { id: 'c', name: 'Reading lamp', roomId: 'office', deviceId: 'dc' },
    { id: 'a', name: 'Lamp A', roomId: null, deviceId: 'da' },
    { id: 'b', name: 'Lamp B', roomId: 'office', deviceId: 'db' }
  ],
  zones: [],
  scenes: []
};

function loaded(): HubState {
  const state = new HubState();
  state.applyHome(layout);
  for (const id of ['a', 'b', 'c']) state.applyLamp(lamp(id, null), 0);
  return state;
}

describe('HubState', () => {
  it('groups lamps by room in layout order, then lamps in no room', () => {
    const groups = loaded().groups;
    expect(groups.map((g) => g.room?.id ?? null)).toEqual(['office', 'hall', null]);
    expect(groups[0]?.lamps.map((l) => l.id)).toEqual(['c', 'b']);
    expect(groups[1]?.lamps).toEqual([]);
    expect(groups[2]?.lamps.map((l) => l.id)).toEqual(['a']);
  });

  it('takes names and rooms from the layout, not from older lamp reports', () => {
    const c = loaded().groups[0]?.lamps[0];
    expect(c?.name).toBe('Reading lamp');
    expect(c?.roomId).toBe('office');
  });

  it('ignores an older layout', () => {
    const state = loaded();
    state.applyHome({ ...layout, revision: 3, rooms: [] });
    expect(state.layout?.rooms).toHaveLength(2);
  });

  it('takes the first layout after the stream opens, even with a lower revision', () => {
    // A restored layout file starts counting again.
    const state = loaded();
    state.streamOpened();
    state.applyHome({ ...layout, revision: 1, rooms: [] });
    expect(state.layout?.revision).toBe(1);
    expect(state.layout?.rooms).toEqual([]);

    // After that, the guard is back.
    state.applyHome({ ...layout, revision: 0 });
    expect(state.layout?.revision).toBe(1);
    state.applyHome({ ...layout, revision: 2 });
    expect(state.layout?.revision).toBe(2);
  });

  it('shows a local change at once and holds it against stale reports', () => {
    const state = loaded();
    state.applyLocal(['a'], { brightness: 90 }, 1000);
    expect(state.lamps.a?.state.brightness).toBe(90);

    const stale = lamp('a', null, 50);
    stale.state.online = false;
    state.applyLamp(stale, 1000 + HOLD_MS - 1);
    expect(state.lamps.a?.state.brightness).toBe(90); // held
    expect(state.lamps.a?.state.online).toBe(false); // but online always comes through

    state.applyLamp(lamp('a', null, 55), 1000 + HOLD_MS + 1);
    expect(state.lamps.a?.state.brightness).toBe(55); // hold over
  });

  it('lets the next report win once a change is released', () => {
    const state = loaded();
    state.applyLocal(['b'], { power: false }, 1000);
    state.release(['b']);
    state.applyLamp(lamp('b', null), 1001);
    expect(state.lamps.b?.state.power).toBe(true);
  });

  it('counts lamps that are on and answering', () => {
    const state = loaded();
    state.applyLocal(['a'], { power: false }, 0);
    expect(state.lampsOn).toBe(2);
  });
});
