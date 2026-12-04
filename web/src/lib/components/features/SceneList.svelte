<!--
  Scenes in edit mode: each one's light as a strip, its name and how many lamps it sets, and a menu
  to rename it, save the light its lamps have now over it, or delete it.
-->
<script lang="ts">
  import { Menu, type MenuEntry } from '../ui';
  import type { Scene } from '../../hub/types';
  import LightStrip from './LightStrip.svelte';
  import { sceneLook } from './lamp';

  interface Props {
    scenes: Scene[];
    /** A heading for the list; leave out when the section already says it. */
    heading?: string;
    onRename: (scene: Scene) => void;
    onResave: (scene: Scene) => void;
    onDelete: (scene: Scene) => void;
  }

  let { scenes, heading, onRename, onResave, onDelete }: Props = $props();

  const entries = (scene: Scene): MenuEntry[] => [
    { id: 'rename', label: 'Rename…', onSelect: () => onRename(scene) },
    { id: 'resave', label: 'Save the current light', onSelect: () => onResave(scene) },
    { id: 'separator', separator: true },
    { id: 'delete', label: 'Delete scene…', danger: true, onSelect: () => onDelete(scene) }
  ];
</script>

<div class="scene-list">
  {#if heading}<h3>{heading}</h3>{/if}
  <ul>
    {#each scenes as scene (scene.id)}
      {@const count = scene.lights.length}
      <li class="row">
        <span class="name">
          <b>{scene.name}</b>
          <span class="meta">{count} {count === 1 ? 'lamp' : 'lamps'}</span>
        </span>
        <span class="strip"><LightStrip lamps={scene.lights.map(sceneLook)} /></span>
        <Menu label="{scene.name} options" entries={entries(scene)} />
      </li>
    {:else}
      <li class="empty">No scenes yet. Set the lamps how you like them, then "Save scene…".</li>
    {/each}
  </ul>
</div>

<style>
  .scene-list {
    display: grid;
    gap: var(--s-2);
  }
  h3 {
    margin: 0;
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
  }
  ul {
    display: grid;
    gap: var(--s-2);
    margin: 0;
    padding: 0;
    list-style: none;
  }
  .row {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(4rem, 10rem) auto;
    align-items: center;
    gap: var(--s-4);
    min-height: 56px;
    padding: var(--s-2) var(--s-2) var(--s-2) var(--s-4);
    border-radius: var(--r-control);
    box-shadow: inset 0 0 0 1px var(--line);
  }
  .name {
    display: grid;
    min-width: 0;
  }
  .name b {
    overflow: hidden;
    font-weight: 600;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
  .meta,
  .empty {
    color: var(--ink-2);
    font-size: var(--text-caption);
  }
  .empty {
    font-size: var(--text-label);
  }
</style>
