// The 12-digit codes the hub writes to its log (the setup code, a reset code).

/** The digits of a code as typed or pasted ("4827-1953 0644" → "482719530644"), at most 12. */
export function codeDigits(text: string, length = 12): string {
  return text.replace(/\D/g, '').slice(0, length);
}

/** A code in its groups of four, as the hub's log shows it: "4827-1953-0644". */
export function groupedCode(digits: string): string {
  return (digits.match(/.{1,4}/g) ?? []).join('-');
}

/** What to do about a code that's too short ("…4 to go."), or undefined when it's whole. */
export function shortCode(digits: string, what = 'setup code', length = 12): string | undefined {
  const left = length - codeDigits(digits, length).length;
  if (left === 0) return undefined;
  if (left === length) return `Type the ${what}.`;
  return `Type all ${length} digits of the ${what}. ${left} to go.`;
}
