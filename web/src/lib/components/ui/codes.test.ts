import { describe, expect, it } from 'vitest';
import { codeDigits, groupedCode, shortCode } from './codes';

describe('codeDigits', () => {
  it('keeps the digits of a code typed or pasted in any form', () => {
    expect(codeDigits('4827-1953-0644')).toBe('482719530644');
    expect(codeDigits(' 4827 1953 0644 ')).toBe('482719530644');
    expect(codeDigits('48a27')).toBe('4827');
  });

  it('stops at the code length', () => {
    expect(codeDigits('4827-1953-0644-99')).toBe('482719530644');
    expect(codeDigits('123456', 4)).toBe('1234');
  });

  it('gives nothing for no digits', () => {
    expect(codeDigits('')).toBe('');
    expect(codeDigits('----')).toBe('');
  });
});

describe('shortCode', () => {
  it('says how many digits are still to type', () => {
    expect(shortCode('48271953')).toBe('Type all 12 digits of the setup code. 4 to go.');
    expect(shortCode('4827-19', 'reset code')).toBe(
      'Type all 12 digits of the reset code. 6 to go.'
    );
  });

  it('asks for the code when none is typed, and nothing when it is whole', () => {
    expect(shortCode('')).toBe('Type the setup code.');
    expect(shortCode('4827-1953-0644')).toBeUndefined();
  });
});

describe('groupedCode', () => {
  it('puts the digits in groups of four, as the hub log shows them', () => {
    expect(groupedCode('482719530644')).toBe('4827-1953-0644');
  });

  it('leaves a partial last group as typed', () => {
    expect(groupedCode('48271')).toBe('4827-1');
    expect(groupedCode('4827')).toBe('4827');
    expect(groupedCode('')).toBe('');
  });
});
