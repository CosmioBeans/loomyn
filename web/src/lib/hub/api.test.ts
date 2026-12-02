import { describe, expect, it } from 'vitest';
import { HubError, moved, swapped } from './api';

describe('moved', () => {
  it('swaps an item with its neighbor', () => {
    expect(moved(['a', 'b', 'c'], 1, -1)).toEqual(['b', 'a', 'c']);
    expect(moved(['a', 'b', 'c'], 1, 1)).toEqual(['a', 'c', 'b']);
  });

  it('leaves the list alone at the ends', () => {
    expect(moved(['a', 'b'], 0, -1)).toEqual(['a', 'b']);
    expect(moved(['a', 'b'], 1, 1)).toEqual(['a', 'b']);
  });
});

describe('swapped', () => {
  it('swaps two items wherever they are', () => {
    expect(swapped(['a', 'b', 'c', 'd'], 'a', 'c')).toEqual(['c', 'b', 'a', 'd']);
    expect(swapped(['a', 'b'], 'a', 'x')).toEqual(['a', 'b']);
  });
});

describe('HubError', () => {
  it('gives the message for a field, and the best single explanation', () => {
    const error = new HubError('One or more validation errors occurred.', 400, {
      errors: { name: ['"Office" is already used.'] }
    });
    expect(error.fieldError('name')).toBe('"Office" is already used.');
    expect(error.explanation).toBe('"Office" is already used.');
    expect(new HubError('Not found', 404, { detail: 'There is no room "x".' }).explanation).toBe(
      'There is no room "x".'
    );
  });
});
