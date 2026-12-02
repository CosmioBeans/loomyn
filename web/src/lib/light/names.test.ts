import { describe, expect, it } from 'vitest';
import { capitalize, colorName, whiteName } from './names';

describe('colorName', () => {
  it('names the color a bulb makes for its hue', () => {
    expect(colorName(0, 100)).toBe('red');
    expect(colorName(15, 100)).toBe('orange');
    expect(colorName(55, 100)).toBe('yellow');
    expect(colorName(120, 100)).toBe('green');
    expect(colorName(180, 100)).toBe('teal');
    expect(colorName(240, 100)).toBe('blue');
    expect(colorName(270, 100)).toBe('purple');
    expect(colorName(310, 100)).toBe('magenta');
  });

  it('wraps hues outside 0-360', () => {
    expect(colorName(-120, 100)).toBe('blue');
    expect(colorName(480, 100)).toBe('green');
  });

  it('calls low saturation pale, and very low saturation white', () => {
    expect(colorName(240, 25)).toBe('pale blue');
    expect(colorName(240, 5)).toBe('white');
  });
});

describe('whiteName', () => {
  it('names color temperatures from warm to cool', () => {
    expect(whiteName(2200)).toBe('candlelight');
    expect(whiteName(2700)).toBe('warm white');
    expect(whiteName(3000)).toBe('soft white');
    expect(whiteName(4000)).toBe('neutral white');
    expect(whiteName(5000)).toBe('cool white');
    expect(whiteName(6500)).toBe('daylight');
  });
});

describe('capitalize', () => {
  it('capitalizes the first letter only', () => {
    expect(capitalize('warm white')).toBe('Warm white');
    expect(capitalize('')).toBe('');
  });
});
