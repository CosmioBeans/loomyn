import { applyCommand } from './commands';
import type { BulbCommand, HomeLayout, LampView, Room } from './types';

/**
 * How long a local change wins over what the hub reports. The bulbs are polled every few
 * seconds and commands echo back; without this a late answer would pull a slider back mid-drag.
 */
export const HOLD_MS = 1500;

export type Connection = 'connecting' | 'live' | 'offline';

/** A room with its lamps, in display order. `room` is null for lamps that aren't in a room. */
export interface RoomGroup {
  room: Room | null;
  lamps: LampView[];
}

/**
 * The dashboard's picture of the home: the layout and every lamp's live state, kept current by the
 * hub's events. Local changes show at once and are held briefly (HOLD_MS) against stale reports.
 */
export class HubState {
  layout = $state<HomeLayout | null>(null);
  lamps = $state<Record<string, LampView>>({});
  connection = $state<Connection>('connecting');

  // Bookkeeping only (not rendered): when each lamp's local change stops winning.
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  #heldUntil = new Map<string, number>();
  // Set when the event stream opens: the next layout is taken whatever its revision, since the
  // hub's layout file may have been restored or recreated, which restarts the count.
  #takeAnyRevision = false;

  /** True once the layout has arrived. */
  readonly ready = $derived(this.layout !== null);

  /** Rooms in order with their lamps; then lamps in no room, if there are any. */
  readonly groups: RoomGroup[] = $derived.by(() => {
    const layout = this.layout;
    if (!layout) return [];
    // Names and rooms come from the layout (the source of truth); state from the lamp events.
    const known = layout.lamps
      .map((l) => {
        const view = this.lamps[l.id];
        return view ? { ...view, name: l.name, roomId: l.roomId } : null;
      })
      .filter((v): v is LampView => v !== null);
    const groups: RoomGroup[] = layout.rooms.map((room) => ({
      room,
      lamps: known.filter((l) => l.roomId === room.id)
    }));
    const loose = known.filter(
      (l) => l.roomId === null || !layout.rooms.some((r) => r.id === l.roomId)
    );
    if (loose.length > 0) groups.push({ room: null, lamps: loose });
    return groups;
  });

  /** Every lamp with state, in layout order. */
  readonly allLamps: LampView[] = $derived(this.groups.flatMap((g) => g.lamps));

  /** Lamps that are on and answering. */
  readonly lampsOn: number = $derived(
    this.allLamps.filter((l) => l.state.online && l.state.power).length
  );

  /** A layout from the hub; an older one is ignored, except right after `streamOpened`. */
  applyHome(layout: HomeLayout): void {
    if (this.layout === null || this.#takeAnyRevision || layout.revision >= this.layout.revision) {
      this.layout = layout;
      this.#takeAnyRevision = false;
    }
  }

  /** The event stream has (re)opened: take the next layout even if its revision is lower. */
  streamOpened(): void {
    this.#takeAnyRevision = true;
  }

  /** A lamp's state from the hub. While a local change is held, only "online" is taken from it. */
  applyLamp(view: LampView, now = Date.now()): void {
    const current = this.lamps[view.id];
    const held = (this.#heldUntil.get(view.id) ?? 0) > now;
    this.lamps[view.id] =
      held && current ? { ...view, state: { ...current.state, online: view.state.online } } : view;
  }

  /** Show a change at once, before the hub confirms it. */
  applyLocal(lampIds: readonly string[], command: BulbCommand, now = Date.now()): void {
    for (const id of lampIds) {
      const lamp = this.lamps[id];
      if (!lamp) continue;
      this.lamps[id] = { ...lamp, state: applyCommand(lamp.state, command) };
      this.#heldUntil.set(id, now + HOLD_MS);
    }
  }

  /** Stop holding a lamp's local state (its command failed): the next report wins. */
  release(lampIds: readonly string[]): void {
    for (const id of lampIds) this.#heldUntil.delete(id);
  }

  /** The lamps a room holds (a room id), or every lamp in no room (null). */
  lampsIn(roomId: string | null): LampView[] {
    return this.groups.find((g) => (g.room?.id ?? null) === roomId)?.lamps ?? [];
  }
}
