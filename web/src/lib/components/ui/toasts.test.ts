import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ToastQueue } from './toasts.svelte';

let queue: ToastQueue;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'performance', 'Date'] });
  queue = new ToastQueue();
});

afterEach(() => {
  vi.useRealTimers();
});

const messages = (): string[] => queue.items.map((toast) => toast.message);

describe('ToastQueue', () => {
  it('lets a status message go after five seconds', () => {
    queue.show('Lamp A turned on');
    vi.advanceTimersByTime(4900);
    expect(messages()).toEqual(['Lamp A turned on']);
    vi.advanceTimersByTime(200);
    expect(messages()).toEqual([]);
  });

  it('keeps an error until it is dismissed', () => {
    const id = queue.error("Lamp C didn't respond");
    vi.advanceTimersByTime(60_000);
    expect(messages()).toEqual(["Lamp C didn't respond"]);
    queue.dismiss(id);
    expect(messages()).toEqual([]);
  });

  it('stops the clock while paused and resumes with the time that was left', () => {
    queue.show('Renamed');
    vi.advanceTimersByTime(3000);
    queue.pause();
    vi.advanceTimersByTime(10_000);
    expect(messages()).toEqual(['Renamed']);
    queue.resume();
    vi.advanceTimersByTime(1900);
    expect(messages()).toEqual(['Renamed']);
    vi.advanceTimersByTime(200);
    expect(messages()).toEqual([]);
  });

  it('shows at most three, dropping the oldest first', () => {
    for (const n of [1, 2, 3, 4]) queue.show(`Message ${n}`);
    expect(messages()).toEqual(['Message 2', 'Message 3', 'Message 4']);
  });

  it('announces status politely and errors in the alert region, detail included', () => {
    queue.show('Living room set to Evening');
    queue.error("Lamp C didn't respond", { detail: 'The hub keeps trying.' });
    vi.advanceTimersByTime(100);
    expect(queue.live.status).toBe('Living room set to Evening');
    expect(queue.live.error).toBe("Lamp C didn't respond. The hub keeps trying.");
  });

  it('replaces a repeated message instead of stacking it', () => {
    queue.error("Lamp C didn't respond");
    queue.show('Renamed');
    queue.error("Lamp C didn't respond");
    expect(messages()).toEqual(['Renamed', "Lamp C didn't respond"]);
  });

  it('honors a custom duration, even for errors', () => {
    queue.error('Short-lived error', { duration: 1000 });
    vi.advanceTimersByTime(1100);
    expect(messages()).toEqual([]);
  });
});
