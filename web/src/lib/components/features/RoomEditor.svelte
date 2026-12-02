<!--
  One room in edit mode: its name and lamp count, a menu (rename, move up or down, delete), and its
  lamps as edit rows. `room: null` is the lamps that aren't in a room yet.
  Rows slide when they're reordered, and a lamp moved to another room travels there.
-->
<script module lang="ts">
  import { flip } from 'svelte/animate';
  import { crossfade, fade } from 'svelte/transition';
  import { tokenMs } from '../ui';

  // Shared by every room, so a row leaving one room lands in the other.
  const [send, receive] = crossfade({
    duration: () => tokenMs('--dur-ui', 200) * 1.4,
    fallback: (node) => fade(node, { duration: tokenMs('--dur-ui', 200) })
  });
</script>

<script lang="ts">
  import { Menu, type MenuEntry, type SelectOption } from '../ui';
  import type { RoomGroup } from '../../hub/state.svelte';
  import LampEditRow from './LampEditRow.svelte';

  interface Props {
    group: RoomGroup;
    rooms: SelectOption[];
    first?: boolean;
    last?: boolean;
    /** Lamps blinking right now. */
    blinking: ReadonlySet<string>;
    onRename: () => void;
    onOrder: (by: -1 | 1) => void;
    onDelete: () => void;
    onIdentify: (lampId: string) => void;
    onMoveLamp: (lampId: string, roomId: string | null) => Promise<unknown>;
    onRenameLamp: (lampId: string) => void;
    onOrderLamp: (lampId: string, by: -1 | 1) => void;
  }

  let {
    group,
    rooms,
    first = false,
    last = false,
    blinking,
    onRename,
    onOrder,
    onDelete,
    onIdentify,
    onMoveLamp,
    onRenameLamp,
    onOrderLamp
  }: Props = $props();

  const id = $derived(group.room?.id ?? 'no-room');
  const name = $derived(group.room?.name ?? 'Not in a room');
  const count = $derived(group.lamps.length);
  const entries: MenuEntry[] = $derived([
    { id: 'rename', label: 'Rename…', onSelect: onRename },
    { id: 'up', label: 'Move up', disabled: first, onSelect: () => onOrder(-1) },
    { id: 'down', label: 'Move down', disabled: last, onSelect: () => onOrder(1) },
    { id: 'separator', separator: true },
    { id: 'delete', label: 'Delete room…', danger: true, onSelect: onDelete }
  ]);
</script>

<section class="room" id="room-{id}" aria-labelledby="edit-{id}-name">
  <header class="head">
    <div>
      <h2 id="edit-{id}-name">{name}</h2>
      <p class="count">
        {count === 0 ? 'No lamps yet' : `${count} ${count === 1 ? 'lamp' : 'lamps'}`}
      </p>
    </div>
    {#if group.room}<Menu label="{name} options" {entries} />{/if}
  </header>
  <!-- Always there (even empty), so the first row arriving and the last leaving animate. -->
  <ul class="rows">
    {#each group.lamps as lamp, i (lamp.id)}
      <li
        data-lamp={lamp.id}
        animate:flip={{ duration: tokenMs('--dur-ui', 200) * 1.4 }}
        in:receive={{ key: lamp.id }}
        out:send={{ key: lamp.id }}
      >
        <LampEditRow
          {lamp}
          {rooms}
          first={i === 0}
          last={i === count - 1}
          blinking={blinking.has(lamp.id)}
          onIdentify={() => onIdentify(lamp.id)}
          onMove={(roomId: string | null) => onMoveLamp(lamp.id, roomId)}
          onRename={() => onRenameLamp(lamp.id)}
          onOrder={(by: -1 | 1) => onOrderLamp(lamp.id, by)}
        />
      </li>
    {/each}
  </ul>
  {#if count === 0}
    <p class="empty">To put a lamp here, choose this room in the lamp's room picker.</p>
  {/if}
</section>

<style>
  .room {
    display: grid;
    align-content: start;
    padding-top: var(--s-4);
    border-top: 1px solid var(--line);
    scroll-margin-top: var(--s-5);
  }
  .head {
    display: flex;
    margin-bottom: var(--s-3);
    align-items: center;
    justify-content: space-between;
    gap: var(--s-4);
  }
  h2 {
    margin: 0;
    font-size: var(--text-title);
    font-weight: 640;
    letter-spacing: -0.015em;
    line-height: 1.15;
  }
  .count {
    margin: var(--s-1) 0 0;
    color: var(--ink-2);
    font-size: var(--text-label);
  }
  .rows {
    display: grid;
    gap: var(--s-2);
    margin: 0;
    padding: 0;
    list-style: none;
  }
  .empty {
    margin: 0;
    color: var(--ink-3);
    font-size: var(--text-label);
  }
</style>
