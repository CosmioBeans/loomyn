/**
 * Contrast between two colors, two ways. WCAG 2's ratio is the floor the dashboard must meet; APCA
 * (the method proposed for WCAG 3) is the design target, because WCAG 2 overstates the contrast of
 * light text on dark backgrounds.
 */
import { clamp, oklchToLinearSrgb, type Oklch } from './light.js';

type Rgb = readonly [number, number, number];

/** Gamma-encoded sRGB channels (0-1) for an OKLCH color, clipped to what a screen shows. */
export function oklchToSrgb(color: Oklch): Rgb {
  const [r, g, b] = oklchToLinearSrgb(color).map((v) => {
    const x = clamp(v, 0, 1);
    return x <= 0.0031308 ? 12.92 * x : 1.055 * x ** (1 / 2.4) - 0.055;
  });
  return [r, g, b];
}

/** WCAG 2 contrast ratio (1 to 21), the same whichever color is the text. */
export function wcagContrast(a: Oklch, b: Oklch): number {
  const luminance = (color: Oklch): number => {
    const [r, g, bl] = oklchToSrgb(color).map((v) =>
      v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4
    );
    return 0.2126 * r + 0.7152 * g + 0.0722 * bl;
  };
  const x = luminance(a);
  const y = luminance(b);
  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
}

/**
 * APCA lightness contrast (Lc), as APCA-W3 0.0.98G computes it: positive for dark text on a light
 * background, negative for light text on a dark one. Compare its absolute value with the targets.
 */
export function apcaContrast(text: Oklch, background: Oklch): number {
  const y = (color: Oklch): number => {
    const [r, g, b] = oklchToSrgb(color);
    const raw = 0.2126729 * r ** 2.4 + 0.7151522 * g ** 2.4 + 0.072175 * b ** 2.4;
    return raw < 0.022 ? raw + (0.022 - raw) ** 1.414 : raw;
  };
  const yt = y(text);
  const yb = y(background);
  if (Math.abs(yb - yt) < 0.0005) return 0;
  if (yb > yt) {
    const s = (yb ** 0.56 - yt ** 0.57) * 1.14;
    return s < 0.1 ? 0 : (s - 0.027) * 100;
  }
  const s = (yb ** 0.65 - yt ** 0.62) * 1.14;
  return s > -0.1 ? 0 : (s + 0.027) * 100;
}
