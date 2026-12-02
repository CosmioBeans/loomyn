import type { BulbCommand, LampView, Scene, SceneLight } from './types';

/** The command that puts a lamp in a scene's light: what the hub sends when the scene is applied. */
export function sceneCommand(light: SceneLight): BulbCommand {
  if (!light.power) return { power: false };
  return light.mode === 'color'
    ? {
        power: true,
        brightness: light.brightness,
        hue: light.hue ?? 0,
        saturation: light.saturation ?? 100
      }
    : { power: true, brightness: light.brightness, colorTempK: light.colorTempK ?? 2700 };
}

/** How far a lamp may be from a scene's light and still count as showing it (bulbs round values). */
const NEAR = { brightness: 2, kelvin: 60, hue: 4, saturation: 3 };

const hueGap = (a: number, b: number): number => {
  const gap = Math.abs(a - b) % 360;
  return Math.min(gap, 360 - gap);
};

/** True when one lamp shows this scene light now. */
export function lampShows(lamp: LampView, light: SceneLight): boolean {
  const s = lamp.state;
  if (!s.online || s.power !== light.power) return false;
  if (!light.power) return true;
  if (Math.abs(s.brightness - light.brightness) > NEAR.brightness) return false;
  if (light.mode === 'color') {
    return (
      s.mode === 'color' &&
      hueGap(s.hue, light.hue ?? 0) <= NEAR.hue &&
      Math.abs(s.saturation - (light.saturation ?? 100)) <= NEAR.saturation
    );
  }
  return s.mode === 'white' && Math.abs(s.colorTempK - (light.colorTempK ?? 2700)) <= NEAR.kelvin;
}

/** True when every lamp in the scene shows its light now (a scene with no lamps never is). */
export function sceneShowing(scene: Scene, lamps: Readonly<Record<string, LampView>>): boolean {
  return (
    scene.lights.length > 0 &&
    scene.lights.every((light) => {
      const lamp = lamps[light.lampId];
      return lamp !== undefined && lampShows(lamp, light);
    })
  );
}
