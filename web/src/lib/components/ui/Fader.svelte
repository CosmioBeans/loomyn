<!--
  Fader: the brightness control. Bits UI provides the slider role,
  pointer dragging (tap jumps, drag follows), and keys (arrows, Page Up/Down, Home/End).
  `onValueChange` fires live while dragging; `onValueCommit` fires on release.
-->
<script lang="ts">
  import { Slider } from 'bits-ui';

  interface Props {
    /** Accessible name, e.g. "Lamp A brightness". */
    label: string;
    value?: number;
    min?: number;
    max?: number;
    step?: number;
    orientation?: 'horizontal' | 'vertical';
    disabled?: boolean;
    /** Show the fill dimmed (lamp off) while keeping the control usable. */
    dimmed?: boolean;
    /** Tick marks at 25, 50 and 75 percent. */
    ticks?: boolean;
    /** Screen-reader text for a value, in words and units. */
    valueText?: (value: number) => string;
    onValueChange?: (value: number) => void;
    onValueCommit?: (value: number) => void;
  }

  let {
    label,
    value = $bindable(50),
    min = 1,
    max = 100,
    step = 1,
    orientation = 'horizontal',
    disabled = false,
    dimmed = false,
    ticks = true,
    valueText = (v: number) => `${v} percent`,
    onValueChange,
    onValueCommit
  }: Props = $props();

  const position = $derived((value - min) / (max - min));
</script>

<Slider.Root
  type="single"
  bind:value
  {min}
  {max}
  {step}
  {orientation}
  {disabled}
  {onValueChange}
  {onValueCommit}
  thumbPositioning="exact"
>
  {#snippet child({ props })}
    <span
      {...props}
      class="fader"
      class:vertical={orientation === 'vertical'}
      class:dimmed
      style:--pos={position}
    >
      <span class="fill" aria-hidden="true"></span>
      {#if ticks}<span class="ticks" aria-hidden="true"></span>{/if}
      <Slider.Thumb index={0}>
        {#snippet child({ props: thumbProps })}
          <span {...thumbProps} class="cap" aria-label={label} aria-valuetext={valueText(value)}
          ></span>
        {/snippet}
      </Slider.Thumb>
    </span>
  {/snippet}
</Slider.Root>

<style>
  /* A recessed well: darker than the surface it sits on. */
  .fader {
    position: relative;
    display: block;
    width: 100%;
    height: var(--fader-thickness);
    border-radius: var(--r-tile);
    background: var(--room-0);
    box-shadow: inset 0 0 0 1px var(--line);
    overflow: hidden;
    cursor: ew-resize;
    touch-action: pan-y;
    user-select: none;
  }
  .fader.vertical {
    width: 44px;
    height: 100%;
    min-height: 10rem;
    cursor: ns-resize;
    touch-action: none;
  }

  .fill {
    position: absolute;
    inset: 0;
    background: var(--lamp-fill, var(--ink-2));
    opacity: 0.92;
    clip-path: inset(0 calc((1 - var(--pos)) * 100%) 0 0);
    transition:
      clip-path var(--dur-ui) var(--ease-out),
      opacity var(--dur-ui) var(--ease-out);
  }
  .vertical .fill {
    clip-path: inset(calc((1 - var(--pos)) * 100%) 0 0 0);
  }
  .dimmed .fill {
    opacity: 0.3;
  }

  .ticks {
    position: absolute;
    inset: auto 0 0 0;
    height: 8px;
    opacity: 0.5;
    pointer-events: none;
    background:
      linear-gradient(var(--ink-3), var(--ink-3)) 25% 100% / 1px 8px no-repeat,
      linear-gradient(var(--ink-3), var(--ink-3)) 50% 100% / 1px 8px no-repeat,
      linear-gradient(var(--ink-3), var(--ink-3)) 75% 100% / 1px 8px no-repeat;
  }
  .vertical .ticks {
    inset: 0 auto 0 0;
    width: 8px;
    height: auto;
    background:
      linear-gradient(var(--ink-3), var(--ink-3)) 0 25% / 8px 1px no-repeat,
      linear-gradient(var(--ink-3), var(--ink-3)) 0 50% / 8px 1px no-repeat,
      linear-gradient(var(--ink-3), var(--ink-3)) 0 75% / 8px 1px no-repeat;
  }

  /* The cap: the focusable thumb, drawn as a fader cap line across the well. */
  .cap {
    position: absolute;
    top: 0;
    bottom: 0;
    width: 3px;
    background: var(--ink-1);
    opacity: 0.85;
    outline: none;
    transition:
      left var(--dur-ui) var(--ease-out),
      bottom var(--dur-ui) var(--ease-out);
  }
  .vertical .cap {
    top: auto;
    left: 0;
    right: 0;
    width: auto;
    height: 3px;
  }
  .cap:focus-visible {
    opacity: 1;
    box-shadow:
      0 0 0 2px var(--room-0),
      0 0 0 4px var(--ink-1);
  }

  /* While dragging, follow the pointer exactly. */
  .fader:has(.cap[data-active]) .fill,
  .fader:has(.cap[data-active]) .cap {
    transition: none;
  }

  .fader[data-disabled] {
    cursor: not-allowed;
    opacity: 0.4;
  }
</style>
