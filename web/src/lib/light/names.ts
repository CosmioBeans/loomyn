/**
 * Human names for light, used for screen-reader labels and metadata text ("Warm white", "Blue").
 * The bulb's HSV hue is turned into the light it makes (light.ts), then named by OKLCH hue bands
 * (red is about 29, yellow about 100, green about 142, blue about 264).
 */
import { ledColor } from './light';

const HUE_BANDS: ReadonlyArray<readonly [upTo: number, name: string]> = [
  [15, 'pink'],
  [45, 'red'],
  [75, 'orange'],
  [95, 'amber'],
  [115, 'yellow'],
  [135, 'lime'],
  [170, 'green'],
  [200, 'teal'],
  [230, 'cyan'],
  [255, 'sky blue'],
  [280, 'blue'],
  [305, 'violet'],
  [320, 'purple'],
  [350, 'magenta'],
  [360, 'pink']
];

/** Name of a bulb's color: HSV hue in degrees, saturation 0-100. */
export function colorName(hue: number, saturation: number): string {
  if (saturation < 10) return 'white';
  // Named at full saturation, so the name follows the hue chosen; 'pale' says the rest.
  const h = ledColor(hue, 100)[2];
  const name = HUE_BANDS.find(([upTo]) => h < upTo)?.[1] ?? 'pink';
  return saturation < 35 ? `pale ${name}` : name;
}

const WHITE_NAMES: ReadonlyArray<readonly [upTo: number, name: string]> = [
  [2450, 'candlelight'],
  [2850, 'warm white'],
  [3400, 'soft white'],
  [4500, 'neutral white'],
  [5600, 'cool white'],
  [Infinity, 'daylight']
];

/** Name of white light at a color temperature in kelvin. */
export function whiteName(kelvin: number): string {
  return WHITE_NAMES.find(([upTo]) => kelvin < upTo)?.[1] ?? 'daylight';
}

/** Capitalize the first letter, for labels that start a sentence. */
export const capitalize = (text: string): string => text.charAt(0).toUpperCase() + text.slice(1);
