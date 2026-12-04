<!--
  One room on the home screen: its light strip as the rule above it, the name and how many lamps
  are on, a switch for the whole room (lit by the room's brightest lamp), then a tile per lamp.
  The name opens the room's detail: one set of controls for every lamp in it.
  Not wrapped in a card: space and the strip separate rooms.
  `room: null` is the section for lamps that aren't in a room yet.
-->
<script lang="ts">
  import { Switch } from '../ui';
  import Glyph from '../icons/Glyph.svelte';
  import { litStyle } from '../../light/style';
  import type { RoomGroup } from '../../hub/state.svelte';
  import LampTile from './LampTile.svelte';
  import LightStrip from './LightStrip.svelte';
  import { onSummary, tileState } from './lamp';

  interface Props {
    group: RoomGroup;
    /** False while a lamp is still waiting for its turn in the entrance. */
    revealed?: (lampId: string) => boolean;
    onRoomPower: (on: boolean) => void;
    onLampPower: (lampId: string, on: boolean) => void;
    /** Live while dragging, and on release. */
    onBrightness: (lampId: string, brightness: number) => void;
    /** Open a lamp's detail. */
    onOpen?: (lampId: string) => void;
    /** The lamp whose detail is open, if any. */
    openId?: string | null;
    /** Open the room's detail (rooms only, not the lamps in no room). */
    onOpenRoom?: () => void;
    /** Whether the room's detail is open. */
    roomOpen?: boolean;
  }

  let {
    group,
    revealed = () => true,
    onRoomPower,
    onLampPower,
    onBrightness,
    onOpen,
    openId = null,
    onOpenRoom,
    roomOpen = false
  }: Props = $props();

  const id = $derived(group.room?.id ?? 'no-room');
  const name = $derived(group.room?.name ?? 'Not in a room');
  const tiles = $derived(group.lamps.map((l) => ({ view: l, tile: tileState(l, revealed(l.id)) })));
  const answering = $derived(tiles.filter((t) => t.tile.online));
  const on = $derived(answering.filter((t) => t.tile.on));
  const brightest = $derived(on.toSorted((a, b) => b.tile.brightness - a.tile.brightness)[0]);

  const summary = $derived(onSummary(tiles.length, answering.length, on.length));
</script>

<section class="room" id="room-{id}" aria-labelledby="room-{id}-name">
  <LightStrip lamps={tiles.map((t) => t.tile)} />
  <header class="head">
    <div class="title">
      {#if onOpenRoom && group.room && tiles.length > 0}
        <h2 id="room-{id}-name">
          <button type="button" class="open" aria-expanded={roomOpen} onclick={onOpenRoom}>
            {name}<span class="chevron"><Glyph name="chevron-right" size={20} /></span>
          </button>
        </h2>
      {:else}
        <h2 id="room-{id}-name">{name}</h2>
      {/if}
      <p class="summary">{summary}</p>
    </div>
    {#if tiles.length > 0}
      <span class="room-switch lit" style={brightest ? litStyle(brightest.tile) : undefined}>
        <Switch
          label="All lamps in {name}"
          checked={on.length > 0}
          disabled={answering.length === 0}
          onCheckedChange={onRoomPower}
        />
      </span>
    {/if}
  </header>
  {#if tiles.length > 0}
    <div class="tiles">
      {#each tiles as { view, tile } (view.id)}
        <LampTile
          name={view.name}
          lamp={tile}
          onToggle={(value: boolean) => onLampPower(view.id, value)}
          onBrightness={(value: number) => onBrightness(view.id, value)}
          onBrightnessCommit={(value: number) => onBrightness(view.id, value)}
          onOpen={onOpen ? () => onOpen(view.id) : undefined}
          selected={openId === view.id}
        />
      {/each}
    </div>
  {/if}
</section>

<style>
  .room {
    display: grid;
    align-content: start;
    gap: var(--s-4);
    scroll-margin-top: var(--s-5);
  }
  .head {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: var(--s-4);
    padding-top: var(--s-2);
  }
  h2 {
    margin: 0;
    font-size: var(--text-title);
    font-weight: 640;
    letter-spacing: -0.015em;
    line-height: 1.15;
  }
  /* The name opens the room's detail: a quiet button, like a lamp's name on its tile. */
  .open {
    display: inline-flex;
    align-items: center;
    gap: var(--s-1);
    min-height: var(--target);
    margin: calc(var(--s-2) * -1) 0;
    padding: 0;
    border: 0;
    background: none;
    color: inherit;
    font: inherit;
    letter-spacing: inherit;
    text-align: start;
    cursor: pointer;
  }
  .chevron {
    display: flex;
    color: var(--ink-3);
    transition:
      transform var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out);
  }
  @media (hover: hover) and (pointer: fine) {
    .open:hover .chevron {
      color: var(--ink-1);
      transform: translateX(2px);
    }
  }
  .open[aria-expanded='true'] .chevron {
    color: var(--ink-1);
  }
  .summary {
    margin: var(--s-1) 0 0;
    color: var(--ink-2);
    font-size: var(--text-label);
  }
  .room-switch {
    display: flex;
  }
  .tiles {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(min(100%, 16rem), 1fr));
    gap: var(--s-3);
  }
</style>
