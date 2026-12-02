/**
 * Toasts: short messages about
 * something that just happened. Status messages are announced politely and leave after a few
 * seconds; errors are announced at once and stay until dismissed. Timers pause while the pointer
 * or focus is on a toast. A toast is never the only place an action can be done.
 */

export type ToastTone = 'status' | 'error';

export interface ToastOptions {
  /** A short second line. */
  detail?: string;
  /** A lamp's light (any CSS color): the message is about that lamp. */
  lamp?: string;
  /** A shortcut, e.g. "Undo"; it must also be possible elsewhere. */
  action?: { label: string; run: () => void };
  /** Milliseconds on screen. Status: 5000. Errors stay until dismissed. */
  duration?: number;
}

export interface Toast {
  id: number;
  tone: ToastTone;
  message: string;
  detail?: string;
  lamp?: string;
  action?: { label: string; run: () => void };
}

/** At most this many on screen; the oldest goes first. */
const MAX_VISIBLE = 3;
const STATUS_DURATION = 5000;

interface Timer {
  remaining: number;
  started: number;
  handle?: ReturnType<typeof setTimeout>;
}

/** A queue of toasts. The app uses the one instance below; tests make their own. */
export class ToastQueue {
  /** Toasts on screen, oldest first. */
  items = $state<Toast[]>([]);
  /** Text for the two live regions (rendered by Toaster.svelte). */
  live = $state<Record<ToastTone, string>>({ status: '', error: '' });

  #next = 1;
  // Bookkeeping only: nothing renders from the timers, so they stay a plain (non-reactive) Map.
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  #timers = new Map<number, Timer>();
  #paused = false;

  /** Show a status message. Returns its id. */
  show(message: string, options: ToastOptions = {}): number {
    return this.#add('status', message, options);
  }

  /** Show an error. It stays until dismissed unless a duration is given. */
  error(message: string, options: ToastOptions = {}): number {
    return this.#add('error', message, options);
  }

  dismiss(id: number): void {
    const timer = this.#timers.get(id);
    if (timer?.handle) clearTimeout(timer.handle);
    this.#timers.delete(id);
    this.items = this.items.filter((toast) => toast.id !== id);
  }

  /** Stop the clocks while someone is reading or using a toast. */
  pause(): void {
    if (this.#paused) return;
    this.#paused = true;
    const now = performance.now();
    for (const timer of this.#timers.values()) {
      if (timer.handle) clearTimeout(timer.handle);
      timer.handle = undefined;
      timer.remaining -= now - timer.started;
    }
  }

  resume(): void {
    if (!this.#paused) return;
    this.#paused = false;
    for (const id of this.#timers.keys()) this.#start(id);
  }

  #add(tone: ToastTone, message: string, options: ToastOptions): number {
    // The same message again (a lamp failing during a drag) replaces the earlier one.
    for (const same of this.items.filter((t) => t.tone === tone && t.message === message)) {
      this.dismiss(same.id);
    }
    const id = this.#next++;
    const { detail, lamp, action } = options;
    this.items = [...this.items, { id, tone, message, detail, lamp, action }];
    while (this.items.length > MAX_VISIBLE) {
      const oldest = this.items[0];
      if (oldest) this.dismiss(oldest.id);
    }

    const duration = options.duration ?? (tone === 'error' ? Infinity : STATUS_DURATION);
    if (Number.isFinite(duration)) {
      this.#timers.set(id, { remaining: duration, started: 0 });
      if (!this.#paused) this.#start(id);
    }

    this.#announce(tone, detail ? `${message}. ${detail}` : message);
    return id;
  }

  #start(id: number): void {
    const timer = this.#timers.get(id);
    if (!timer) return;
    timer.started = performance.now();
    timer.handle = setTimeout(() => this.dismiss(id), Math.max(0, timer.remaining));
  }

  // Clearing first means a repeated message is announced again.
  #announce(tone: ToastTone, text: string): void {
    this.live[tone] = '';
    setTimeout(() => (this.live[tone] = text), 100);
  }
}

/** The app's toasts. Render <Toaster /> once, in the root layout. */
export const toasts = new ToastQueue();
