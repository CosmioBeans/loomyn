import { describe, expect, it } from 'vitest';
import type { LampLight } from './light';
import { brightnessText, describeLight, litStyle } from './style';

const warm: LampLight = {
  on: true,
  mode: 'white',
  brightness: 73,
  kelvin: 2700,
  hue: 0,
  saturation: 0
};
const blue: LampLight = {
  on: true,
  mode: 'color',
  brightness: 46,
  kelvin: 2700,
  hue: 240,
  saturation: 75
};

describe('litStyle', () => {
  it('sets the lamp color, perceived level and dot weight', () => {
    expect(litStyle(warm)).toBe('--lamp: oklch(0.840 0.105 68.0); --level: 0.854; --dot-wght: 684');
  });

  it('turns the light off but keeps the color', () => {
    expect(litStyle({ ...warm, on: false })).toContain('--level: 0.000');
    expect(litStyle({ ...warm, on: false })).toContain('--dot-wght: 100');
  });
});

describe('describeLight', () => {
  it('describes whites in kelvin, rounded to 100', () => {
    expect(describeLight({ ...warm, kelvin: 2740 })).toBe('2700 K');
  });

  it('describes colors by name', () => {
    expect(describeLight(blue)).toBe('color, blue');
  });
});

describe('brightnessText', () => {
  it('reads value and light in words', () => {
    expect(brightnessText(warm)).toBe('73 percent, warm white');
    expect(brightnessText(blue)).toBe('46 percent, blue');
  });

  it('says when the lamp is off', () => {
    expect(brightnessText({ ...warm, on: false })).toBe('off, 73 percent when on');
  });
});
