import { dotWeight, lightColor, perceivedLevel, toCss, type LampLight } from './light';
import { colorName, whiteName } from './names';

/**
 * The CSS custom properties that make an element show a lamp's light. Put them on an element
 * with class "lit" (see tokens.css).
 */
export function litStyle(lamp: LampLight): string {
  return [
    `--lamp: ${toCss(lightColor(lamp))}`,
    `--level: ${perceivedLevel(lamp).toFixed(3)}`,
    `--dot-wght: ${dotWeight(lamp)}`
  ].join('; ');
}

/** Short description of the light itself: "2700 K" or "color, blue". */
export function describeLight(
  lamp: Pick<LampLight, 'mode' | 'kelvin' | 'hue' | 'saturation'>
): string {
  return lamp.mode === 'color'
    ? `color, ${colorName(lamp.hue, lamp.saturation)}`
    : `${Math.round(lamp.kelvin / 100) * 100} K`;
}

/** Screen-reader text for a brightness control: "73 percent, warm white". */
export function brightnessText(lamp: LampLight): string {
  const light =
    lamp.mode === 'color' ? colorName(lamp.hue, lamp.saturation) : whiteName(lamp.kelvin);
  return lamp.on
    ? `${Math.round(lamp.brightness)} percent, ${light}`
    : `off, ${Math.round(lamp.brightness)} percent when on`;
}
