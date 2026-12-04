import { describe, expect, it } from 'vitest';
import { nextPath } from './next';

describe('nextPath', () => {
  it('goes back to a page on this site', () => {
    expect(nextPath('/')).toBe('/');
    expect(nextPath('/dev/gallery')).toBe('/dev/gallery');
  });

  it('goes home for anything else', () => {
    expect(nextPath(null)).toBe('/');
    expect(nextPath('')).toBe('/');
    expect(nextPath('https://example.com/')).toBe('/');
    expect(nextPath('//example.com')).toBe('/');
    expect(nextPath('/\\example.com')).toBe('/');
    expect(nextPath('javascript:alert(1)')).toBe('/');
  });
});
