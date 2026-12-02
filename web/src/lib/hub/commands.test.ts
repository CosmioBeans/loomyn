import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { applyCommand, latestOnly, mergeCommands } from './commands';
import type { BulbCommand, BulbState } from './types';

const warm: BulbState = {
  online: true,
  power: true,
  mode: 'white',
  brightness: 50,
  colorTempK: 2700,
  hue: 0,
  saturation: 0,
  updatedAt: ''
};

describe('mergeCommands', () => {
  it('lets the later value win', () => {
    expect(mergeCommands({ brightness: 20, power: true }, { brightness: 60 })).toEqual({
      brightness: 60,
      power: true
    });
  });

  it('drops color when a temperature comes later, and the other way around', () => {
    expect(mergeCommands({ hue: 200, saturation: 80 }, { colorTempK: 3000 })).toEqual({
      colorTempK: 3000
    });
    expect(mergeCommands({ colorTempK: 3000, brightness: 40 }, { hue: 10 })).toEqual({
      brightness: 40,
      hue: 10
    });
  });
});

describe('applyCommand', () => {
  it('switches mode with color or temperature', () => {
    expect(applyCommand(warm, { hue: 240, saturation: 90 })).toMatchObject({
      mode: 'color',
      hue: 240,
      saturation: 90
    });
    expect(applyCommand({ ...warm, mode: 'color' }, { colorTempK: 4000 })).toMatchObject({
      mode: 'white',
      colorTempK: 4000
    });
  });

  it('changes only what the command names', () => {
    expect(applyCommand(warm, { brightness: 80 })).toEqual({ ...warm, brightness: 80 });
    expect(applyCommand(warm, { power: false })).toEqual({ ...warm, power: false });
  });
});

describe('latestOnly', () => {
  let clock = 0;
  let sent: BulbCommand[];
  let finish: (() => void)[];

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    clock = 0;
    sent = [];
    finish = [];
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  function make(): ReturnType<typeof latestOnly<BulbCommand>> {
    return latestOnly<BulbCommand>(
      (command) => {
        sent.push(command);
        return new Promise<void>((resolve) => finish.push(resolve));
      },
      mergeCommands,
      100,
      () => clock
    );
  }

  async function complete(): Promise<void> {
    finish.shift()?.();
    await Promise.resolve();
    await Promise.resolve();
    await Promise.resolve();
  }

  it('sends the first value at once and holds later ones while a request is in flight', async () => {
    const sender = make();
    sender.push({ brightness: 10 });
    sender.push({ brightness: 20 });
    sender.push({ brightness: 30 });
    expect(sent).toEqual([{ brightness: 10 }]);

    clock = 150;
    await complete();
    expect(sent).toEqual([{ brightness: 10 }, { brightness: 30 }]); // 20 was overtaken
  });

  it('keeps at least the gap between starts', async () => {
    const sender = make();
    sender.push({ brightness: 10 });
    clock = 20;
    await complete(); // answered fast
    sender.push({ brightness: 40 });
    expect(sent).toHaveLength(1);

    clock = 100;
    vi.advanceTimersByTime(80);
    expect(sent).toEqual([{ brightness: 10 }, { brightness: 40 }]);
  });

  it('merges what was held, so nothing from the drag is lost', async () => {
    const sender = make();
    sender.push({ power: true, brightness: 10 });
    sender.push({ colorTempK: 3000 });
    sender.push({ brightness: 70 });
    clock = 200;
    await complete();
    expect(sent[1]).toEqual({ colorTempK: 3000, brightness: 70 });
  });

  it('reports busy until the last value has gone', async () => {
    const sender = make();
    sender.push({ brightness: 10 });
    expect(sender.busy).toBe(true);
    await complete();
    expect(sender.busy).toBe(false);
  });
});
