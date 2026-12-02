<!--
  White temperature slider. The track is drawn from the blackbody
  table and spaced evenly in mireds; preset ticks sit at their true positions underneath. `min` and
  `max` are the lamp's own range (its capabilities): it never offers a white the bulb can't make.
-->
<script lang="ts">
  import { Slider } from 'bits-ui';
  import {
    KELVIN_MAX,
    KELVIN_MIN,
    kelvinToOklch,
    kelvinToPosition,
    positionToKelvin,
    toCss
  } from '../../light/light';
  import { whiteName } from '../../light/names';

  interface Props {
    kelvin?: number;
    label?: string;
    /** Presets; any outside min-max are left out. */
    presets?: number[];
    /** The lamp's warmest and coolest white, in kelvin. */
    min?: number;
    max?: number;
    disabled?: boolean;
    onKelvinChange?: (kelvin: number) => void;
    onKelvinCommit?: (kelvin: number) => void;
  }

  let {
    kelvin = $bindable(2700),
    label = 'White temperature',
    presets: allPresets = [1800, 2200, 2700, 3000, 4000, 6500],
    min = KELVIN_MIN,
    max = KELVIN_MAX,
    disabled = false,
    onKelvinChange,
    onKelvinCommit
  }: Props = $props();

  const STEPS = 1000;
  const snap = (k: number): number => Math.min(max, Math.max(min, Math.round(k / 50) * 50));
  const toPosition = (k: number): number => kelvinToPosition(k, min, max);
  const toKelvin = (p: number): number => positionToKelvin(p, min, max);
  const presets = $derived(allPresets.filter((k) => k >= min && k <= max));
  // A range with no width has nothing to slide: the cap stays in the middle.
  const fixed = $derived(min >= max);

  /**
   * On a narrow track, a preset label closer than this (as a fraction of the track) to a shown
   * neighbor is hidden; its tick and tap target stay. The end labels always show.
   */
  const MIN_LABEL_GAP = 0.16;

  const position = $derived(Math.round(toPosition(kelvin) * STEPS));
  const placed = $derived.by(() => {
    const at = presets.map((preset) => toPosition(preset));
    const end = at.at(-1) ?? 1;
    let lastShown = -Infinity;
    return at.map((x, i) => {
      const inner = i > 0 && i < at.length - 1;
      const minor = inner && (x - lastShown < MIN_LABEL_GAP || end - x < MIN_LABEL_GAP);
      if (!minor) lastShown = x;
      return { kelvin: presets[i] ?? 0, at: x, minor };
    });
  });
  const track = $derived(
    `linear-gradient(90deg, ${Array.from(
      { length: 13 },
      (_, i) => `${toCss(kelvinToOklch(toKelvin(i / 12)))} ${((i / 12) * 100).toFixed(1)}%`
    ).join(', ')})`
  );

  function change(next: number): void {
    kelvin = snap(toKelvin(next / STEPS));
    onKelvinChange?.(kelvin);
  }

  function commit(next: number): void {
    onKelvinCommit?.(snap(toKelvin(next / STEPS)));
  }

  function pick(preset: number): void {
    kelvin = preset;
    onKelvinChange?.(preset);
    onKelvinCommit?.(preset);
  }
</script>

<div class="temperature">
  <Slider.Root
    type="single"
    value={position}
    onValueChange={change}
    onValueCommit={commit}
    min={0}
    max={STEPS}
    step={5}
    disabled={disabled || fixed}
    thumbPositioning="exact"
  >
    {#snippet child({ props })}
      <span {...props} class="track" style:background={track}>
        <Slider.Thumb index={0}>
          {#snippet child({ props: thumbProps })}
            <span
              {...thumbProps}
              class="cap"
              aria-label={label}
              aria-valuetext="{kelvin} kelvin, {whiteName(kelvin)}"
            ></span>
          {/snippet}
        </Slider.Thumb>
      </span>
    {/snippet}
  </Slider.Root>

  <div class="presets" role="group" aria-label="{label} presets">
    {#each placed as preset (preset.kelvin)}
      <button
        type="button"
        class={['preset', 'num', preset.minor && 'minor']}
        style:left="{(preset.at * 100).toFixed(2)}%"
        aria-pressed={kelvin === preset.kelvin}
        aria-label="{preset.kelvin} kelvin, {whiteName(preset.kelvin)}"
        {disabled}
        onclick={() => pick(preset.kelvin)}
      >
        <span class="text">{preset.kelvin}</span>
      </button>
    {/each}
  </div>
</div>

<style>
  .temperature {
    container-type: inline-size;
    padding-bottom: var(--s-1);
  }
  .track {
    position: relative;
    display: block;
    height: 44px;
    border-radius: var(--r-tile);
    cursor: ew-resize;
    touch-action: pan-y;
    user-select: none;
  }
  .cap {
    position: absolute;
    top: -4px;
    bottom: -4px;
    width: 4px;
    border-radius: var(--r-indicator);
    background: var(--ink-1);
    box-shadow: 0 0 0 2px var(--room-0);
    outline: none;
    transition: left var(--dur-ui) var(--ease-out);
  }
  .cap[data-active] {
    transition: none;
  }
  .cap:focus-visible {
    box-shadow:
      0 0 0 2px var(--room-0),
      0 0 0 4px var(--ink-1);
  }

  .presets {
    position: relative;
    height: 40px;
    margin-top: var(--s-2);
  }
  .preset {
    position: absolute;
    top: 0;
    min-width: 44px;
    height: 40px;
    padding: 6px 4px 0;
    border: 0;
    background: none;
    color: var(--ink-3);
    font-size: var(--text-caption);
    transform: translateX(-50%);
    cursor: pointer;
    transition: color var(--dur-ui) var(--ease-out);
  }
  .preset::before {
    content: '';
    display: block;
    width: 1px;
    height: 6px;
    margin: 0 auto 4px;
    background: currentColor;
  }
  /* Keep the end labels inside the track. */
  .preset:first-child {
    transform: translateX(-8px);
  }
  .preset:last-child {
    transform: translateX(calc(-100% + 8px));
  }
  .preset[aria-pressed='true'] {
    color: var(--ink-1);
  }
  /* Phones: about 48px between labels is the least that reads as separate numbers. */
  @container (max-width: 28rem) {
    .preset.minor .text {
      visibility: hidden;
    }
  }
  @media (hover: hover) and (pointer: fine) {
    .preset:hover:not(:disabled) {
      color: var(--ink-1);
    }
  }
  .track[data-disabled],
  .preset:disabled {
    cursor: not-allowed;
    opacity: 0.4;
  }
</style>
