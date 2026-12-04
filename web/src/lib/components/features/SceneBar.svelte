<!--
  A room's scenes (or the whole home's): one button per scene, which puts its lamps in its light,
  then "Save scene…" for the light the lamps have now. Each scene shows its lamps' light as a strip;
  the scene the lamps are showing now is marked. Renaming and deleting are in edit mode.
-->
<script lang="ts">
  import { Button } from '../ui';
  import { sceneShowing } from '../../hub/scenes';
  import type { LampView, Scene } from '../../hub/types';
  import LightStrip from './LightStrip.svelte';
  import { sceneLook } from './lamp';

  interface Props {
    scenes: Scene[];
    /** Every lamp's live state, to mark the scene that's showing. */
    lamps: Readonly<Record<string, LampView>>;
    /** Names the group for screen readers: "Scenes for Office". */
    label: string;
    onApply: (scene: Scene) => void;
    onSave: () => void;
  }

  let { scenes, lamps, label, onApply, onSave }: Props = $props();
</script>

<div class="scenes" role="group" aria-label={label}>
  {#each scenes as scene (scene.id)}
    {@const showing = sceneShowing(scene, lamps)}
    <button type="button" class="scene" class:showing onclick={() => onApply(scene)}>
      <span class="name">{scene.name}</span>
      <LightStrip lamps={scene.lights.map(sceneLook)} />
      {#if showing}<span class="sr-only">(showing now)</span>{/if}
    </button>
  {/each}
  <Button variant="plain" onclick={onSave}>Save scene…</Button>
</div>

<style>
  .scenes {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--s-2);
  }
  .scene {
    display: grid;
    gap: var(--s-2);
    min-width: 7rem;
    min-height: var(--target);
    padding: var(--s-2) var(--s-3) var(--s-3);
    border: 0;
    border-radius: var(--r-control);
    background: var(--surface);
    box-shadow: inset 0 0 0 1px var(--line);
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
    text-align: left;
    cursor: pointer;
    transition:
      background-color var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out),
      box-shadow var(--dur-state) var(--ease-out),
      transform var(--dur-press) var(--ease-out);
  }
  .scene:active {
    transform: scale(0.97);
  }
  /* The scene that's showing now: full ink and a firmer edge. */
  .scene.showing {
    color: var(--ink-1);
    box-shadow: inset 0 0 0 1px var(--ink-3);
  }
  @media (hover: hover) and (pointer: fine) {
    .scene:hover {
      background: var(--raised);
      color: var(--ink-1);
    }
  }
  .name {
    overflow: hidden;
    max-width: 14rem;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
</style>
