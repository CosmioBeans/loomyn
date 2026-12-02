import { describe, expect, it } from 'vitest';
import { onSummary } from './lamp';

describe('onSummary', () => {
  it('counts every lamp when all of them answer', () => {
    expect(onSummary(7, 7, 7)).toBe('all on');
    expect(onSummary(7, 7, 0)).toBe('all off');
    expect(onSummary(7, 7, 3)).toBe('3 of 7 on');
  });

  it('never counts a lamp that does not answer as off', () => {
    // One lamp off the WiFi, still lit, the other six on.
    expect(onSummary(7, 6, 6)).toBe('6 on · 1 not answering');
    expect(onSummary(7, 6, 0)).toBe('6 off · 1 not answering');
    expect(onSummary(7, 6, 3)).toBe('3 of 6 on · 1 not answering');
  });

  it('says so when nothing answers, and when a room is empty', () => {
    expect(onSummary(7, 0, 0)).toBe('7 not answering');
    expect(onSummary(0, 0, 0)).toBe('No lamps here yet');
  });
});
