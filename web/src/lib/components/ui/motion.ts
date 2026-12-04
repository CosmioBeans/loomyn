/**
 * Read a duration token (e.g. "--dur-state") in milliseconds, for Svelte transitions that need a
 * number. Read when the transition starts, so reduced motion (which shortens the tokens) applies.
 */
export function tokenMs(name: string, fallback = 200): number {
  if (typeof document === 'undefined') return fallback;
  const raw = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  const value = parseFloat(raw);
  if (!Number.isFinite(value)) return fallback;
  return raw.endsWith('ms') ? value : value * 1000;
}

/** The Motion setting: follow the system, or always full or reduced motion on this device. */
export type MotionSetting = 'system' | 'full' | 'reduced';

const KEY = 'loomyn-motion';
const QUERY = '(prefers-reduced-motion: reduce)';

/** The Motion setting saved on this device. */
export function motionSetting(): MotionSetting {
  try {
    const saved = localStorage.getItem(KEY);
    return saved === 'full' || saved === 'reduced' ? saved : 'system';
  } catch {
    return 'system';
  }
}

/**
 * Save the Motion setting on this device and apply it at once. The page's head script applies it
 * before the first paint on later visits, as `data-motion` on the root element.
 */
export function setMotionSetting(setting: MotionSetting): void {
  try {
    if (setting === 'system') localStorage.removeItem(KEY);
    else localStorage.setItem(KEY, setting);
  } catch {
    // Private browsing without storage: the choice lasts until the page is closed.
  }
  document.documentElement.dataset.motion =
    setting === 'system' ? (matchMedia(QUERY).matches ? 'reduced' : 'full') : setting;
}

/** Whether movement should be left out: the Motion setting, or else the system's. */
export function reducedMotion(): boolean {
  if (typeof document === 'undefined') return false;
  const applied = document.documentElement.dataset.motion;
  if (applied === 'reduced' || applied === 'full') return applied === 'reduced';
  return matchMedia(QUERY).matches;
}

/** A movement's duration in milliseconds: the token, or none at all under reduced motion. */
export function movementMs(name = '--dur-move', fallback = 240): number {
  return reducedMotion() ? 0 : tokenMs(name, fallback);
}
