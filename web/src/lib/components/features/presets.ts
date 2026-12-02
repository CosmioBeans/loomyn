import type { Swatch } from '../ui';

/**
 * Color presets, in the bulbs' own HSV (hue degrees, saturation percent). Swatches come first.
 * Eight, so they fit one row in a 375px phone sheet and in the desktop pane.
 */
export const COLOR_PRESETS: Swatch[] = [
  [0, 100],
  [22, 100],
  [42, 100],
  [120, 100],
  [165, 100],
  [240, 100],
  [275, 90],
  [320, 60]
].map(([hue, saturation]) => ({ id: `color-${hue}`, mode: 'color', hue, saturation }));

/** White presets on the temperature slider (the slider leaves out any the lamp can't make). */
export const WHITE_PRESETS = [1800, 2200, 2700, 3000, 4000, 6500];
