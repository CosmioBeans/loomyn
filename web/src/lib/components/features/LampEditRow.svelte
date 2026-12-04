<!--
  One lamp in edit mode: its light as a small square, its name, Blink (to tell which bulb
  this is), the room it's in, and a menu to rename it or move it up and down. Compact rows rather
  than tiles: editing is about naming and sorting, not light.
-->
<script lang="ts">
  import { Button, Menu, Select, type MenuEntry, type SelectOption } from '../ui';
  import { litStyle } from '../../light/style';
  import type { LampView } from '../../hub/types';
  import { tileState } from './lamp';

  interface Props {
    lamp: LampView;
    /** Every room, for the room picker. */
    rooms: SelectOption[];
    first?: boolean;
    last?: boolean;
    blinking?: boolean;
    onIdentify: () => void;
    /** Into a room, or out of any room (null); settles once the hub has answered. */
    onMove: (roomId: string | null) => Promise<unknown>;
    onRename: () => void;
    onOrder: (by: -1 | 1) => void;
  }

  let {
    lamp,
    rooms,
    first = false,
    last = false,
    blinking = false,
    onIdentify,
    onMove,
    onRename,
    onOrder
  }: Props = $props();

  /** The picker's value for "no room" (a select needs a value for every choice). */
  const NO_ROOM = '__none';

  const light = $derived(tileState(lamp));
  const lit = $derived(light.online && light.on);
  const options: SelectOption[] = $derived([...rooms, { value: NO_ROOM, label: 'No room' }]);
  // If the hub refuses a move, the picker is rebuilt so it shows where the lamp really is.
  let picker = $state(0);
  async function move(value: string): Promise<void> {
    const roomId = value === NO_ROOM ? null : value;
    await onMove(roomId);
    if (lamp.roomId !== roomId) picker++;
  }

  const entries: MenuEntry[] = $derived([
    { id: 'rename', label: 'Rename…', onSelect: onRename },
    { id: 'up', label: 'Move up', disabled: first, onSelect: () => onOrder(-1) },
    { id: 'down', label: 'Move down', disabled: last, onSelect: () => onOrder(1) }
  ]);
</script>

<div class="row lit" class:on={lit} style={litStyle(light)}>
  <span class="led" aria-hidden="true"></span>
  <span class="name">
    <b>{lamp.name}</b>
    {#if !lamp.state.online}<span class="offline">not answering</span>{/if}
  </span>
  <span class="blink">
    <Button variant="plain" onclick={onIdentify} disabled={blinking || !lamp.state.online}>
      {blinking ? 'Blinking…' : 'Blink'}
    </Button>
  </span>
  <span class="room">
    {#key picker}
      <Select
        label="Room for {lamp.name}"
        hideLabel
        {options}
        value={lamp.roomId ?? NO_ROOM}
        onValueChange={move}
      />
    {/key}
  </span>
  <span class="more"><Menu label="{lamp.name} options" {entries} /></span>
</div>

<style>
  .row {
    display: grid;
    grid-template-columns: auto minmax(0, 1fr) auto auto auto;
    grid-template-areas: 'led name blink room more';
    align-items: center;
    gap: var(--s-3);
    min-height: 56px;
    padding: var(--s-2) var(--s-2) var(--s-2) var(--s-4);
    border-radius: var(--r-control);
    background: var(--surface);
  }
  .led {
    grid-area: led;
    width: 8px;
    height: 8px;
    border-radius: var(--r-indicator);
    background: var(--ink-3);
    transition:
      background-color var(--dur-state) var(--ease-out),
      box-shadow var(--dur-state) var(--ease-out);
  }
  .on .led {
    background: var(--lamp-fill);
    box-shadow: 0 0 10px 1px var(--lamp-pool);
  }
  .name {
    grid-area: name;
    display: grid;
    min-width: 0;
  }
  .name b {
    overflow: hidden;
    font-weight: 600;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
  .offline {
    color: var(--fault);
    font-size: var(--text-caption);
  }
  .blink {
    grid-area: blink;
  }
  .room {
    grid-area: room;
  }
  .room :global(.select) {
    min-width: 11rem;
  }
  .more {
    grid-area: more;
  }

  /* Phones: name on the first line, the controls on the second. */
  @media (width < 48rem) {
    .row {
      grid-template-columns: auto minmax(0, 1fr) auto;
      grid-template-areas:
        'led name more'
        'room room blink';
      row-gap: var(--s-2);
      padding-block: var(--s-3);
    }
    .room :global(.select) {
      min-width: 0;
    }
  }
</style>
