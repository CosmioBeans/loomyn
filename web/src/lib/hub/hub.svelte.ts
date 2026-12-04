import { dev } from '$app/env';
import { toasts } from '../components/ui/toasts.svelte';
import { api, HubError } from './api';
import { latestOnly, mergeCommands } from './commands';
import { session } from './session.svelte';
import { HubState } from './state.svelte';
import { sceneCommand } from './scenes';
import type { BulbCommand, HomeLayout, LampTarget, LampView, Scene } from './types';

/** Waits before reopening the event stream after the hub closed it: 1 s, 2 s, 5 s, then 10 s. */
const RETRY_MS = [1000, 2000, 5000, 10000];

/**
 * The hub sends `event: ping` every 15 s. This long without any event means the connection is dead
 * even if the browser hasn't noticed (a proxy holding it open, a phone that changed networks).
 */
const SILENCE_MS = 40_000;

/**
 * The dashboard's connection to the hub: live events in (layout and lamp state), commands out.
 * Changes show at once; while dragging, a lamp gets about ten updates a second and the last value
 * always lands. Failures become toasts. Screens call `connect()` while they're shown.
 */
class Hub {
  readonly state = new HubState();

  #users = 0;
  #source: EventSource | null = null;
  #retries = 0;
  #retryTimer: ReturnType<typeof setTimeout> | undefined;
  #lastHeard = 0;
  #watchdog: ReturnType<typeof setInterval> | undefined;
  #senders = new Map<string, ReturnType<typeof latestOnly<BulbCommand>>>();

  /** Start live updates (counted: the stream stays open while anyone is connected). */
  connect(): () => void {
    if (this.#users++ === 0) this.#open();
    let connected = true;
    return () => {
      if (!connected) return;
      connected = false;
      if (--this.#users === 0) this.#close();
    };
  }

  /** Change one lamp, e.g. while dragging its fader. */
  change(lampId: string, command: BulbCommand): void {
    this.state.applyLocal([lampId], command);
    this.#sender(lampId).push(command);
  }

  /**
   * Change every lamp in a room at once, e.g. while dragging the room's fader: shown at once, sent
   * as one group command (the latest only, while one is on its way).
   */
  changeRoom(roomId: string, command: BulbCommand): void {
    this.state.applyLocal(
      this.state.lampsIn(roomId).map((l) => l.id),
      command
    );
    this.#groupSender(`room:${roomId}`, { roomId }, () => this.state.lampsIn(roomId)).push(command);
  }

  /** Switch a room's lamps, or (null) the lamps that aren't in a room. */
  setRoomPower(roomId: string | null, on: boolean): Promise<void> {
    const lamps = this.state.lampsIn(roomId);
    const ids = lamps.map((l) => l.id);
    return this.#setPower(lamps, roomId === null ? { lampIds: ids } : { roomId }, on);
  }

  /** Switch every lamp. */
  setAllPower(on: boolean): Promise<void> {
    return this.#setPower(this.state.allLamps, { all: true }, on);
  }

  /** Switch a zone's lamps. */
  setZonePower(zoneId: string, on: boolean): Promise<void> {
    const zone = this.state.layout?.zones.find((z) => z.id === zoneId);
    const lamps = (zone?.lampIds ?? [])
      .map((id) => this.state.lamps[id])
      .filter((l): l is LampView => l !== undefined);
    return this.#setPower(lamps, { zoneId }, on);
  }

  /** Put a scene's lamps in its light; shown at once, lamps that don't answer become a toast. */
  async applyScene(scene: Scene): Promise<void> {
    const ids = scene.lights.map((l) => l.lampId).filter((id) => this.state.lamps[id]);
    for (const light of scene.lights) this.state.applyLocal([light.lampId], sceneCommand(light));
    try {
      const results = await api.applyScene(scene.id);
      const silent = results.filter((r) => !r.state.online);
      if (silent.length > 0) {
        this.state.release(silent.map((l) => l.id));
        toasts.error(silentMessage(silent), { detail: 'They may be switched off at the wall.' });
      }
    } catch (error) {
      this.state.release(ids);
      report(error);
    }
  }

  /**
   * Change the home layout (add a room, rename a lamp, reorder…). The new layout is fetched as
   * soon as the hub says yes, so it shows even while the live stream is down.
   * With `field` ("name"), a refusal comes back as text for that field instead of a toast.
   * Resolves to what went wrong, or undefined when it worked.
   */
  async editLayout(change: () => Promise<unknown>, field?: string): Promise<string | undefined> {
    try {
      await change();
    } catch (error) {
      if (field)
        return error instanceof HubError
          ? (error.fieldError(field) ?? error.explanation)
          : String(error);
      report(error);
      return error instanceof HubError ? error.explanation : String(error);
    }
    try {
      this.state.applyHome(await api.home());
    } catch {
      // The live `home` event brings it instead.
    }
    return undefined;
  }

  /** Blink a lamp three times to show which bulb it is; its light comes back as it was. */
  async identify(lampId: string): Promise<void> {
    try {
      await api.identify(lampId);
    } catch (error) {
      report(error, this.state.lamps[lampId]?.name);
    }
  }

  async #setPower(lamps: LampView[], where: LampTarget, on: boolean): Promise<void> {
    if (lamps.length === 0) return;
    const command: BulbCommand = { power: on };
    const ids = lamps.map((l) => l.id);
    this.state.applyLocal(ids, command);
    try {
      const results = await api.group(where, command);
      const silent = results.filter((r) => !r.state.online);
      if (silent.length > 0) {
        this.state.release(silent.map((l) => l.id));
        toasts.error(silentMessage(silent), { detail: 'They may be switched off at the wall.' });
      }
    } catch (error) {
      this.state.release(ids);
      report(error);
    }
  }

  #groupSender(
    key: string,
    where: LampTarget,
    lamps: () => LampView[]
  ): ReturnType<typeof latestOnly<BulbCommand>> {
    let sender = this.#senders.get(key);
    if (!sender) {
      sender = latestOnly<BulbCommand>(async (command) => {
        try {
          const results = await api.group(where, command);
          const silent = results.filter((r) => !r.state.online);
          if (silent.length > 0) {
            this.state.release(silent.map((l) => l.id));
            toasts.error(silentMessage(silent), {
              detail: 'They may be switched off at the wall.'
            });
          }
        } catch (error) {
          this.state.release(lamps().map((l) => l.id));
          report(error);
        }
      }, mergeCommands);
      this.#senders.set(key, sender);
    }
    return sender;
  }

  #sender(lampId: string): ReturnType<typeof latestOnly<BulbCommand>> {
    let sender = this.#senders.get(lampId);
    if (!sender) {
      sender = latestOnly<BulbCommand>(async (command) => {
        try {
          await api.command(lampId, command);
        } catch (error) {
          this.state.release([lampId]);
          report(error, this.state.lamps[lampId]?.name);
        }
      }, mergeCommands);
      this.#senders.set(lampId, sender);
    }
    return sender;
  }

  #open(): void {
    clearTimeout(this.#retryTimer);
    const source = new EventSource('/api/events');
    this.#source = source;
    this.#lastHeard = Date.now();
    const heard = (): void => {
      this.#lastHeard = Date.now();
    };
    source.addEventListener('open', () => {
      heard();
      this.#retries = 0;
      this.state.streamOpened();
      this.state.connection = 'live';
    });
    source.addEventListener('home', (event) => {
      heard();
      const layout = parseEvent<HomeLayout>(event);
      if (layout) this.state.applyHome(layout);
    });
    source.addEventListener('lamp', (event) => {
      heard();
      const lamp = parseEvent<LampView>(event);
      if (lamp) this.state.applyLamp(lamp);
    });
    source.addEventListener('ping', heard);
    source.addEventListener('error', () => {
      this.state.connection = 'offline';
      // The browser retries a dropped stream by itself; one the hub refused stays closed. Refused
      // may mean the lamps need a sign-in now: asking again lets the screen send people to sign in.
      if (source.readyState === EventSource.CLOSED) {
        this.#retry();
        session.load().catch(() => {
          // The hub isn't answering at all; the retries carry on.
        });
      }
    });
    this.#watchdog ??= setInterval(() => this.#checkSilence(), 5000);
  }

  // A connection that has gone quiet is dead: drop it and start again.
  #checkSilence(): void {
    const source = this.#source;
    if (!source || Date.now() - this.#lastHeard < SILENCE_MS) return;
    source.close();
    this.state.connection = 'offline';
    this.#retry();
  }

  #retry(): void {
    this.#source = null;
    const wait = RETRY_MS[Math.min(this.#retries++, RETRY_MS.length - 1)];
    this.#retryTimer = setTimeout(() => {
      if (this.#users > 0) this.#open();
    }, wait);
  }

  #close(): void {
    clearTimeout(this.#retryTimer);
    clearInterval(this.#watchdog);
    this.#watchdog = undefined;
    this.#source?.close();
    this.#source = null;
    this.state.connection = 'connecting';
  }
}

/** An event's JSON data, or undefined (logged in development) when it can't be parsed. */
function parseEvent<T>(event: Event): T | undefined {
  try {
    return JSON.parse((event as MessageEvent<string>).data) as T;
  } catch (error) {
    if (dev) console.warn(`Ignored a malformed "${event.type}" event`, error);
    return undefined;
  }
}

function silentMessage(lamps: LampView[]): string {
  const [first, second] = lamps;
  if (lamps.length === 1 && first) return `${first.name} didn't respond`;
  if (lamps.length === 2 && first && second)
    return `${first.name} and ${second.name} didn't respond`;
  return `${lamps.length} lamps didn't respond`;
}

function report(error: unknown, lampName?: string): void {
  if (error instanceof HubError && error.lampDidNotAnswer) {
    toasts.error(`${lampName ?? 'The lamp'} didn't respond`, {
      detail: 'It may be switched off at the wall. The hub keeps trying.'
    });
  } else if (error instanceof HubError && error.status === 0) {
    toasts.error("Couldn't reach the hub", {
      detail: 'Is it running? The dashboard keeps trying.'
    });
  } else {
    toasts.error(error instanceof Error ? error.message : 'Something went wrong');
  }
}

/** The dashboard's one hub connection. */
export const hub = new Hub();
