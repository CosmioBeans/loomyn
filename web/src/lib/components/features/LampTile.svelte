<!--
  Lamp tile: glyph, name and metadata, switch, the dot-matrix
  brightness value and a fader. The tile is lit by the lamp: a pool of light falls from the glyph.
  Switching on blooms; switching off decays slowly like a filament.
-->
<script lang="ts">
  import { Fader, Switch } from '../ui';
  import BulbGlyph from '../icons/BulbGlyph.svelte';
  import Glyph from '../icons/Glyph.svelte';
  import { brightnessText, describeLight, litStyle } from '../../light/style';
  import type { LampTileState } from './types';

  interface Props {
    name: string;
    /** Shown before the status; leave out where the room is already clear (a room's section). */
    room?: string;
    lamp: LampTileState;
    onToggle?: (on: boolean) => void;
    /** Live, while dragging. */
    onBrightness?: (brightness: number) => void;
    /** On release. */
    onBrightnessCommit?: (brightness: number) => void;
    /** Open the lamp's detail; makes the name a button. */
    onOpen?: () => void;
    /** Its detail is open (the desktop pane). */
    selected?: boolean;
  }

  let {
    name,
    room,
    lamp,
    onToggle,
    onBrightness,
    onBrightnessCommit,
    onOpen,
    selected = false
  }: Props = $props();

  const lit = $derived(lamp.online && lamp.on);
  const status = $derived(!lamp.online ? 'not answering' : lamp.on ? describeLight(lamp) : 'off');
</script>

<article
  class="lamp lit"
  class:on={lit}
  class:offline={!lamp.online}
  class:selected
  style={litStyle({ ...lamp, on: lit })}
  aria-label={name}
>
  <span class="glyph"><BulbGlyph /></span>
  {#snippet label()}
    <b>{name}</b>
    <span class="meta">
      {#if room}{room} ·
      {/if}<span class="status">{status}</span>
    </span>
  {/snippet}
  {#if onOpen}
    <button type="button" class="name open" aria-expanded={selected} onclick={onOpen}>
      <span class="label">{@render label()}</span>
      <span class="chevron"><Glyph name="chevron-right" size={16} /></span>
    </button>
  {:else}
    <div class="name">{@render label()}</div>
  {/if}
  <span class="switch">
    <Switch label={name} checked={lamp.on} disabled={!lamp.online} onCheckedChange={onToggle} />
  </span>
  <div class="level" aria-hidden="true">
    {#if !lamp.online}––{:else if lamp.on}{Math.round(lamp.brightness)}<small>
        %
      </small>{:else}off{/if}
  </div>
  <div class="fader">
    <Fader
      label="{name} brightness"
      value={lamp.brightness}
      dimmed={!lit}
      disabled={!lamp.online}
      valueText={() => brightnessText(lamp)}
      onValueChange={onBrightness}
      onValueCommit={onBrightnessCommit}
    />
  </div>
</article>

<style>
  .lamp {
    position: relative;
    isolation: isolate;
    container-type: inline-size;
    display: grid;
    grid-template-columns: auto minmax(0, 1fr) auto;
    grid-template-areas:
      'glyph name switch'
      'level level level'
      'fader fader fader';
    align-items: center;
    column-gap: var(--s-3);
    row-gap: var(--s-4);
    padding: var(--s-4);
    border-radius: var(--r-control);
    background: var(--surface);
    overflow: hidden;
    /* Off: the light decays slowly, like a filament cooling. */
    transition:
      --lamp var(--dur-bloom) var(--ease-enter),
      --level var(--dur-decay) var(--ease-decay);
  }
  /* On: the light blooms. (A transition uses the timing of the state it moves into.) */
  .lamp.on {
    transition:
      --lamp var(--dur-bloom) var(--ease-enter),
      --level var(--dur-bloom) var(--ease-enter);
  }
  .lamp::before {
    content: '';
    position: absolute;
    inset: 0;
    z-index: -1;
    background: radial-gradient(150% 130% at 30px 30px, var(--lamp-pool) 0%, transparent 62%);
    opacity: calc(var(--level) * 0.42);
    pointer-events: none;
  }

  .glyph {
    grid-area: glyph;
    display: flex;
    color: var(--ink-3);
    transition: color var(--dur-state) var(--ease-out);
  }
  .on .glyph {
    color: var(--lamp-ink);
  }

  .name {
    grid-area: name;
    min-width: 0;
  }
  /* The name opens the lamp's detail: a quiet button, the whole name line is the target. */
  .open {
    display: flex;
    align-items: center;
    gap: var(--s-1);
    min-height: var(--target);
    margin: calc(var(--s-2) * -1) 0;
    padding: 0;
    border: 0;
    background: none;
    text-align: start;
    cursor: pointer;
  }
  .open .label {
    min-width: 0;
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
  .lamp.selected {
    box-shadow: inset 0 0 0 1px var(--ink-3);
  }
  .name b {
    display: block;
    font-size: var(--text-body);
    font-weight: 620;
    line-height: 1.25;
  }
  .meta {
    display: block;
    overflow: hidden;
    color: var(--ink-2);
    font-size: 0.8125rem;
    font-stretch: 94%;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
  .offline .status {
    color: var(--fault);
  }

  .switch {
    grid-area: switch;
    display: flex;
  }

  .level {
    grid-area: level;
    color: var(--ink-3);
    font-family: var(--font-dot);
    font-size: clamp(3.25rem, 19cqi, 4.75rem);
    font-variation-settings:
      'ROND' 100,
      'wght' var(--dot-wght, 100);
    line-height: 0.78;
    letter-spacing: -0.02em;
    transition:
      font-variation-settings var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out);
  }
  /* Units in regular type: only the value itself is dot-matrix. */
  .level small {
    margin-left: 0.12em;
    font-family: var(--font-ui);
    font-size: 0.3em;
    font-weight: 560;
    letter-spacing: 0;
    vertical-align: 0.95em;
    opacity: 0.7;
  }
  .on .level {
    color: var(--ink-1);
  }

  .fader {
    grid-area: fader;
  }
</style>
