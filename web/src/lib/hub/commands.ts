import type { BulbCommand, BulbState } from './types';

/**
 * Combine two commands, the later one winning. White and color exclude each other: a later
 * temperature drops an earlier hue and saturation, and the other way round.
 */
export function mergeCommands(earlier: BulbCommand, later: BulbCommand): BulbCommand {
  const merged: BulbCommand = { ...earlier, ...later };
  if (later.colorTempK !== undefined && later.hue === undefined && later.saturation === undefined) {
    delete merged.hue;
    delete merged.saturation;
  }
  if (
    (later.hue !== undefined || later.saturation !== undefined) &&
    later.colorTempK === undefined
  ) {
    delete merged.colorTempK;
  }
  return merged;
}

/** What a bulb's state will be once it has carried out a command (for showing it straight away). */
export function applyCommand(state: BulbState, command: BulbCommand): BulbState {
  const next = { ...state };
  if (command.power !== undefined) next.power = command.power;
  if (command.brightness !== undefined) next.brightness = command.brightness;
  if (command.hue !== undefined || command.saturation !== undefined) {
    next.mode = 'color';
    next.hue = command.hue ?? next.hue;
    next.saturation = command.saturation ?? next.saturation;
  } else if (command.colorTempK !== undefined) {
    next.mode = 'white';
    next.colorTempK = command.colorTempK;
  }
  return next;
}

/**
 * Sends the latest value with at most one request in flight and at least `minGapMs` between
 * starts. Values pushed meanwhile are merged and sent next. While dragging, this gives about ten
 * live updates a second without ever queueing commands at the bulb; the last value always lands.
 */
export function latestOnly<T>(
  send: (value: T) => Promise<unknown>,
  merge: (earlier: T, later: T) => T,
  minGapMs = 100,
  now: () => number = () => performance.now()
): { push(value: T): void; readonly busy: boolean } {
  let pending: T | undefined;
  let busy = false;
  let lastStart = -Infinity;
  let timer: ReturnType<typeof setTimeout> | undefined;

  function pump(): void {
    if (busy || pending === undefined) return;
    const wait = lastStart + minGapMs - now();
    if (wait > 0) {
      timer ??= setTimeout(() => {
        timer = undefined;
        pump();
      }, wait);
      return;
    }
    const value = pending;
    pending = undefined;
    busy = true;
    lastStart = now();
    void send(value)
      .catch(() => undefined) // the sender reports its own failures
      .finally(() => {
        busy = false;
        pump();
      });
  }

  return {
    push(value: T): void {
      pending = pending === undefined ? value : merge(pending, value);
      pump();
    },
    get busy(): boolean {
      return busy || pending !== undefined;
    }
  };
}
