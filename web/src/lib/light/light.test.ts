import { describe, expect, it } from 'vitest';
import {
  displayColor,
  dotWeight,
  inSrgb,
  kelvinToOklch,
  kelvinToPosition,
  ledColor,
  lightColor,
  perceivedLevel,
  positionToKelvin,
  toCss
} from './light';

describe('color temperature', () => {
  it('maps the warm end to 0 and the cool end to 1', () => {
    expect(kelvinToPosition(1800)).toBe(0);
    expect(kelvinToPosition(6500)).toBe(1);
  });

  it("spans a lamp's own range when given one", () => {
    expect(kelvinToPosition(2700, 2700, 6500)).toBe(0);
    expect(kelvinToPosition(6500, 2700, 6500)).toBe(1);
    expect(kelvinToPosition(1800, 2700, 6500)).toBe(0); // clamped to what the lamp can do
    expect(positionToKelvin(1, 2700, 6500)).toBeCloseTo(6500, 6);
  });

  it('puts every temperature in the middle of a range with no width', () => {
    expect(kelvinToPosition(3000, 3000, 3000)).toBe(0.5);
    expect(kelvinToPosition(2700, 3000, 3000)).toBe(0.5);
    expect(kelvinToPosition(3500, 4000, 3000)).toBe(0.5); // min above max
    expect(positionToKelvin(0, 3000, 3000)).toBe(3000);
    expect(positionToKelvin(0.8, 3000, 3000)).toBe(3000);
    expect(Number.isFinite(positionToKelvin(0.5, 4000, 3000))).toBe(true);
  });

  it('round-trips between kelvin and slider position', () => {
    for (const k of [1800, 2200, 2700, 3000, 4000, 5000, 6500]) {
      expect(positionToKelvin(kelvinToPosition(k))).toBeCloseTo(k, 6);
    }
  });

  it('spaces the slider in mireds, so warm temperatures get more room', () => {
    const warmSpan = kelvinToPosition(3200) - kelvinToPosition(2200);
    const coolSpan = kelvinToPosition(6500) - kelvinToPosition(5500);
    expect(warmSpan).toBeGreaterThan(coolSpan * 3);
  });

  it('clamps temperatures outside the bulb range', () => {
    expect(kelvinToOklch(1000)).toEqual(kelvinToOklch(1800));
    expect(kelvinToOklch(9000)).toEqual(kelvinToOklch(6500));
  });

  it('gets lighter and less saturated as it gets cooler', () => {
    const warm = kelvinToOklch(2700);
    const cool = kelvinToOklch(5500);
    expect(cool[0]).toBeGreaterThan(warm[0]);
    expect(cool[1]).toBeLessThan(warm[1]);
  });
});

describe('color light', () => {
  // The bulbs speak HSV; the light they make has its own (OKLCH) hue. Red, green and blue LEDs at
  // full drive are the screen's red, green and blue.
  it('turns the bulb hue into the color it makes', () => {
    const [rl, rc, rh] = ledColor(0, 100);
    expect([rl, rc, rh]).toEqual([
      expect.closeTo(0.628, 3),
      expect.closeTo(0.258, 3),
      expect.closeTo(29.2, 1)
    ]);
    expect(ledColor(120, 100)[2]).toBeCloseTo(142.5, 0);
    expect(ledColor(240, 100)[2]).toBeCloseTo(264.1, 0);
  });

  it('is white with no saturation, and wraps hues outside 0-360', () => {
    const [l, c] = ledColor(200, 0);
    expect(l).toBeCloseTo(1, 3);
    expect(c).toBeLessThan(0.001);
    expect(ledColor(-120, 100)).toEqual(ledColor(240, 100));
  });

  it('only gives colors a screen can show', () => {
    for (let hue = 0; hue < 360; hue += 5) {
      for (const saturation of [25, 60, 100]) {
        expect(inSrgb(lightColor({ mode: 'color', kelvin: 2700, hue, saturation }))).toBe(true);
        expect(inSrgb(displayColor({ mode: 'color', kelvin: 2700, hue, saturation }))).toBe(true);
      }
    }
  });

  it('draws controls with lightness held in a readable band', () => {
    for (const hue of [0, 60, 120, 240, 300]) {
      const [l] = displayColor({ mode: 'color', kelvin: 2700, hue, saturation: 100 });
      expect(l).toBeGreaterThanOrEqual(0.62);
      expect(l).toBeLessThanOrEqual(0.8);
    }
  });
});

describe('brightness', () => {
  it('is perceived as roughly the square root of output', () => {
    expect(perceivedLevel({ on: true, brightness: 25 })).toBeCloseTo(0.5);
    expect(perceivedLevel({ on: false, brightness: 100 })).toBe(0);
  });

  it('maps to Doto weight 100-900', () => {
    expect(dotWeight({ on: true, brightness: 100 })).toBe(900);
    expect(dotWeight({ on: true, brightness: 0 })).toBe(100);
    expect(dotWeight({ on: false, brightness: 80 })).toBe(100);
  });
});

describe('css', () => {
  it('formats OKLCH colors', () => {
    expect(toCss([0.84, 0.105, 68])).toBe('oklch(0.840 0.105 68.0)');
  });
});
