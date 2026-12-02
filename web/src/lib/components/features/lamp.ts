import type { LampView, SceneLight } from '../../hub/types';
import type { LampTileState } from './types';

/**
 * A lamp from the hub as a tile shows it. `revealed: false` shows it unlit (the entrance, where
 * lamps light up one after another).
 */
export function tileState(view: LampView, revealed = true): LampTileState {
  const s = view.state;
  return {
    online: s.online,
    on: revealed && s.power,
    mode: s.mode === 'color' ? 'color' : 'white',
    brightness: s.brightness,
    kelvin: s.colorTempK,
    hue: s.hue,
    saturation: s.saturation
  };
}

/**
 * How many lamps are on, in words, out of the lamps that answer. A lamp that doesn't answer is
 * never counted as off: a bulb that drops off the WiFi keeps its light on.
 *
 *   all answer:   "all on", "all off", "3 of 7 on"
 *   some silent:  "6 on · 1 not answering", "6 off · 1 not answering", "3 of 6 on · 1 not answering"
 *   none answer:  "7 not answering"
 */
export function onSummary(total: number, answering: number, on: number): string {
  if (total === 0) return 'No lamps here yet';
  const silent = total - answering;
  let heard = '';
  if (answering > 0) {
    if (on === answering) heard = silent === 0 ? 'all on' : `${on} on`;
    else if (on === 0) heard = silent === 0 ? 'all off' : `${answering} off`;
    else heard = `${on} of ${answering} on`;
  }
  if (silent === 0) return heard;
  return heard ? `${heard} · ${silent} not answering` : `${silent} not answering`;
}

/** A scene's saved light for one lamp, drawn like a lamp that answers. */
export function sceneLook(light: SceneLight): LampTileState {
  return {
    online: true,
    on: light.power,
    mode: light.mode === 'color' ? 'color' : 'white',
    brightness: light.brightness,
    kelvin: light.colorTempK ?? 2700,
    hue: light.hue ?? 0,
    saturation: light.saturation ?? 0
  };
}
