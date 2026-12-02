<!--
  Preset swatches: 32px squares with indicator radii, each named in
  words for screen readers. Presets come before the free color picker.
-->
<script lang="ts">
  import { displayColor, toCss } from '../../light/light';
  import { capitalize, colorName, whiteName } from '../../light/names';
  import type { Swatch } from './types';

  interface Props {
    /** Accessible name for the group, e.g. "Color presets". */
    label: string;
    swatches: Swatch[];
    /** The swatch matching the current light, shown as pressed. */
    selectedId?: string | null;
    disabled?: boolean;
    onSelect?: (swatch: Swatch) => void;
  }

  let { label, swatches, selectedId = null, disabled = false, onSelect }: Props = $props();

  function color(swatch: Swatch): string {
    return toCss(
      displayColor({
        mode: swatch.mode,
        kelvin: swatch.kelvin ?? 2700,
        hue: swatch.hue ?? 0,
        saturation: swatch.saturation ?? 0
      })
    );
  }

  function name(swatch: Swatch): string {
    return capitalize(
      swatch.mode === 'color'
        ? colorName(swatch.hue ?? 0, swatch.saturation ?? 0)
        : whiteName(swatch.kelvin ?? 2700)
    );
  }
</script>

<div class="swatches" role="group" aria-label={label}>
  {#each swatches as swatch (swatch.id)}
    <button
      type="button"
      class="swatch"
      style:background={color(swatch)}
      aria-label={name(swatch)}
      aria-pressed={selectedId === swatch.id}
      {disabled}
      onclick={() => onSelect?.(swatch)}
    ></button>
  {/each}
</div>

<style>
  /* A wrapping row. Eight swatches take 312px, so they fit one line on a 375px phone. */
  .swatches {
    display: flex;
    flex-wrap: wrap;
    gap: var(--s-2);
  }
  .swatch {
    position: relative;
    width: 32px;
    height: 32px;
    padding: 0;
    border: 0;
    border-radius: var(--r-indicator);
    cursor: pointer;
    transition: transform var(--dur-micro) var(--ease-out);
  }
  /* 44px touch area around the 32px swatch, without changing the layout. */
  .swatch::before {
    content: '';
    position: absolute;
    inset: -6px;
  }
  .swatch:active:not(:disabled) {
    transform: scale(0.94);
  }
  .swatch[aria-pressed='true'] {
    box-shadow:
      0 0 0 2px var(--room-0),
      0 0 0 4px var(--ink-1);
  }
  .swatch:disabled {
    cursor: not-allowed;
    opacity: 0.4;
  }
</style>
