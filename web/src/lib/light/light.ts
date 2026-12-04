/**
 * The Loomyn light model: how a lamp's state becomes the
 * light the interface shows. Pure functions only, so they are easy to test.
 */

export type LightMode = 'white' | 'color';

/** What the light model needs to know about a lamp. Brightness and saturation are 0-100. */
export interface LampLight {
  on: boolean;
  mode: LightMode;
  brightness: number;
  kelvin: number;
  hue: number;
  saturation: number;
}

/** An OKLCH color: lightness 0-1, chroma, hue in degrees. */
export type Oklch = readonly [l: number, c: number, h: number];

export const KELVIN_MIN = 1800;
export const KELVIN_MAX = 6500;

/** Approximate blackbody colors in OKLCH, interpolated evenly in mireds. */
const BLACKBODY: ReadonlyArray<readonly [kelvin: number, color: Oklch]> = [
  [1800, [0.76, 0.145, 56]],
  [2200, [0.8, 0.125, 62]],
  [2700, [0.84, 0.105, 68]],
  [3500, [0.89, 0.07, 76]],
  [4500, [0.93, 0.035, 84]],
  [5500, [0.95, 0.012, 95]],
  [6500, [0.955, 0.018, 255]]
];

export const clamp = (value: number, min: number, max: number): number =>
  Math.min(max, Math.max(min, value));

/** Mireds (1,000,000 / K): color temperature steps that look even to the eye. */
export const mired = (kelvin: number): number => 1e6 / kelvin;

/**
 * Position 0-1 of a temperature on a mired-spaced slider (0 = warmest). The range is the lamp's
 * own (its capabilities), defaulting to the widest the light model draws. A range with no width
 * (min >= max) puts every temperature in the middle.
 */
export function kelvinToPosition(kelvin: number, min = KELVIN_MIN, max = KELVIN_MAX): number {
  if (min >= max) return 0.5;
  const k = clamp(kelvin, min, max);
  return (mired(min) - mired(k)) / (mired(min) - mired(max));
}

/** Inverse of kelvinToPosition. A range with no width gives `min` everywhere. */
export function positionToKelvin(position: number, min = KELVIN_MIN, max = KELVIN_MAX): number {
  if (min >= max) return min;
  const p = clamp(position, 0, 1);
  return 1e6 / (mired(min) - p * (mired(min) - mired(max)));
}

/** The color of white light at a temperature, as OKLCH. */
export function kelvinToOklch(kelvin: number): Oklch {
  const k = clamp(kelvin, KELVIN_MIN, KELVIN_MAX);
  for (let i = 0; i < BLACKBODY.length - 1; i++) {
    const [k0, a] = BLACKBODY[i];
    const [k1, b] = BLACKBODY[i + 1];
    if (k <= k1) {
      const t = (mired(k0) - mired(k)) / (mired(k0) - mired(k1));
      return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
    }
  }
  return BLACKBODY[BLACKBODY.length - 1][1];
}

// ---------------------------------------------------------------- color light
//
// The bulbs speak HSV: hue (0 red, 120 green, 240 blue) and saturation, which they turn into drive
// levels for a red, a green and a blue LED. That hue is not an OKLCH hue: HSV 0 is OKLCH 29 (red),
// HSV 120 is OKLCH 142 (green), HSV 240 is OKLCH 264 (blue). So a color is worked out as the bulb
// mixes it: drive levels as linear light with screen (sRGB) primaries, then OKLab (Björn Ottosson).
// A green LED looks a touch bluer than a screen's green; measured primaries could refine this.

type Vec3 = readonly [number, number, number];
type Mat3 = readonly [Vec3, Vec3, Vec3];

const mul = (m: Mat3, v: Vec3): Vec3 => [
  m[0][0] * v[0] + m[0][1] * v[1] + m[0][2] * v[2],
  m[1][0] * v[0] + m[1][1] * v[1] + m[1][2] * v[2],
  m[2][0] * v[0] + m[2][1] * v[1] + m[2][2] * v[2]
];

// OKLab: linear sRGB to LMS, and the cube-rooted LMS to Lab; and back, to check what a screen shows.
const SRGB_TO_LMS: Mat3 = [
  [0.4122214708, 0.5363325363, 0.0514459929],
  [0.2119034982, 0.6806995451, 0.1073969566],
  [0.0883024619, 0.2817188376, 0.6299787005]
];
const LMS_TO_LAB: Mat3 = [
  [0.2104542553, 0.793617785, -0.0040720468],
  [1.9779984951, -2.428592205, 0.4505937099],
  [0.0259040371, 0.7827717662, -0.808675766]
];
const LAB_TO_LMS_: Mat3 = [
  [1, 0.3963377774, 0.2158037573],
  [1, -0.1055613458, -0.0638541728],
  [1, -0.0894841775, -1.291485548]
];
const LMS_TO_SRGB: Mat3 = [
  [4.0767416621, -3.3077115913, 0.2309699292],
  [-1.2684380046, 2.6097574011, -0.3413193965],
  [-0.0041960863, -0.7034186147, 1.707614701]
];

/** The LED drive levels for an HSV hue (degrees) and saturation (0-1), at full value. */
function hsvToDrive(hue: number, saturation: number): Vec3 {
  const h = (((hue % 360) + 360) % 360) / 60;
  const s = clamp(saturation, 0, 1);
  const f = (n: number): number => {
    const k = (n + h) % 6;
    return 1 - s * Math.max(0, Math.min(k, 4 - k, 1));
  };
  return [f(5), f(3), f(1)];
}

function linearSrgbToOklch(rgb: Vec3): Oklch {
  const lms = mul(SRGB_TO_LMS, rgb).map((v) => Math.cbrt(v)) as unknown as Vec3;
  const [l, a, b] = mul(LMS_TO_LAB, lms);
  const c = Math.hypot(a, b);
  const h = c < 1e-4 ? 0 : ((Math.atan2(b, a) * 180) / Math.PI + 360) % 360;
  return [l, c, h];
}

/** Linear-light sRGB channels for an OKLCH color (outside 0-1 when a screen can't show it). */
export function oklchToLinearSrgb([l, c, h]: Oklch): readonly [number, number, number] {
  const rad = (h * Math.PI) / 180;
  const lms_ = mul(LAB_TO_LMS_, [l, c * Math.cos(rad), c * Math.sin(rad)]);
  return mul(LMS_TO_SRGB, lms_.map((v) => v ** 3) as unknown as Vec3);
}

/** Whether a screen (sRGB) can show this color. */
export function inSrgb(color: Oklch, tolerance = 1e-4): boolean {
  return oklchToLinearSrgb(color).every((v) => v >= -tolerance && v <= 1 + tolerance);
}

/** The color with its chroma reduced just enough for a screen to show it (hue and lightness kept). */
export function fitToSrgb([l, c, h]: Oklch): Oklch {
  const lightness = clamp(l, 0, 1);
  if (inSrgb([lightness, c, h])) return [lightness, c, h];
  let low = 0;
  let high = c;
  for (let i = 0; i < 20; i++) {
    const mid = (low + high) / 2;
    if (inSrgb([lightness, mid, h])) low = mid;
    else high = mid;
  }
  return [lightness, low, h];
}

/** The color a bulb makes for an HSV hue and saturation (0-100), as a screen can show it. */
export function ledColor(hue: number, saturation: number): Oklch {
  return fitToSrgb(linearSrgbToOklch(hsvToDrive(hue, clamp(saturation, 0, 100) / 100)));
}

/** The color of a lamp's light (ignores whether it is on). */
export function lightColor(lamp: Pick<LampLight, 'mode' | 'kelvin' | 'hue' | 'saturation'>): Oklch {
  return lamp.mode === 'color' ? ledColor(lamp.hue, lamp.saturation) : kelvinToOklch(lamp.kelvin);
}

/**
 * A lamp's color for drawing a control (the color disc, swatches): true hue and chroma, with the
 * lightness kept in a readable band so a blue doesn't vanish into the dark and a green doesn't glare.
 */
export function displayColor(
  lamp: Pick<LampLight, 'mode' | 'kelvin' | 'hue' | 'saturation'>
): Oklch {
  const [l, c, h] = lightColor(lamp);
  return lamp.mode === 'color' ? fitToSrgb([clamp(l, 0.62, 0.8), c, h]) : [l, c, h];
}

/** Perceived brightness 0-1: roughly the square root of output. 0 when off. */
export function perceivedLevel(lamp: Pick<LampLight, 'on' | 'brightness'>): number {
  return lamp.on ? Math.sqrt(clamp(lamp.brightness, 0, 100) / 100) : 0;
}

/** Doto weight for a live value: dots grow with brightness (100-900). */
export function dotWeight(lamp: Pick<LampLight, 'on' | 'brightness'>): number {
  return lamp.on ? Math.round(100 + clamp(lamp.brightness, 0, 100) * 8) : 100;
}

/** CSS text for an OKLCH color. */
export function toCss([l, c, h]: Oklch): string {
  return `oklch(${l.toFixed(3)} ${c.toFixed(3)} ${h.toFixed(1)})`;
}
