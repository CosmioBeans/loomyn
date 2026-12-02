<!--
  A room's light as a rule across the page: one segment per lamp, glowing with that lamp's light
  and dimming with it. A room with nothing on is a plain hairline. Rooms tell themselves apart by
  their own light, not by a color assigned to them.
-->
<script lang="ts">
  import { litStyle } from '../../light/style';
  import type { LampTileState } from './types';

  interface Props {
    lamps: LampTileState[];
  }

  let { lamps }: Props = $props();
</script>

<div class="strip" aria-hidden="true">
  {#each lamps as lamp, i (i)}
    {@const lit = lamp.online && lamp.on}
    <span class="segment lit" class:on={lit} style={litStyle({ ...lamp, on: lit })}></span>
  {:else}
    <span class="segment"></span>
  {/each}
</div>

<style>
  .strip {
    display: flex;
    gap: 2px;
    height: 2px;
  }
  .segment {
    flex: 1;
    border-radius: 1px;
    background: var(--line);
    /* Off: the light decays like a filament. */
    transition:
      --lamp var(--dur-bloom) var(--ease-enter),
      --level var(--dur-decay) var(--ease-decay);
  }
  .segment.on {
    background: oklch(from var(--lamp-fill) l c h / calc(0.3 + var(--level) * 0.7));
    box-shadow: 0 0 10px oklch(from var(--lamp-pool) l c h / calc(var(--level) * 0.55));
    /* On: it blooms. */
    transition:
      --lamp var(--dur-bloom) var(--ease-enter),
      --level var(--dur-bloom) var(--ease-enter);
  }
</style>
