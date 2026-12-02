/**
 * Read a duration token (e.g. "--dur-ui") in milliseconds, for Svelte transitions that need a
 * number. Read when the transition starts, so reduced motion (which shortens the tokens) applies.
 */
export function tokenMs(name: string, fallback = 200): number {
  if (typeof document === 'undefined') return fallback;
  const raw = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  const value = parseFloat(raw);
  if (!Number.isFinite(value)) return fallback;
  return raw.endsWith('ms') ? value : value * 1000;
}
