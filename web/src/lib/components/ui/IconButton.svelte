<!--
  A button showing only a glyph. The label is required: it is the accessible name.
  44px square; "plain" (default) sits on any surface, "quiet" has a control fill. `waiting` adds a
  small dot when something behind it needs attention (an update, say); say so in the label too.
-->
<script lang="ts">
  import type { HTMLButtonAttributes } from 'svelte/elements';
  import Glyph from '../icons/Glyph.svelte';
  import type { GlyphName } from '../icons/types';

  interface Props extends HTMLButtonAttributes {
    glyph: GlyphName;
    label: string;
    variant?: 'plain' | 'quiet';
    waiting?: boolean;
  }

  let {
    glyph,
    label,
    variant = 'plain',
    waiting = false,
    type = 'button',
    class: className,
    ...rest
  }: Props = $props();
</script>

<button {...rest} {type} class={['icon-button', variant, className]} aria-label={label}>
  <Glyph name={glyph} />
  {#if waiting}<span class="dot" aria-hidden="true"></span>{/if}
</button>

<style>
  .icon-button {
    position: relative;
    display: inline-grid;
    place-items: center;
    flex: none;
    width: var(--target);
    height: var(--target);
    padding: 0;
    border: 0;
    border-radius: var(--r-control);
    cursor: pointer;
    transition:
      background-color var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out),
      transform var(--dur-press) var(--ease-out);
  }
  .icon-button:active:not(:disabled) {
    transform: scale(0.97);
    background: var(--press);
  }
  .icon-button:disabled {
    cursor: not-allowed;
    color: var(--ink-off);
  }
  .dot {
    position: absolute;
    top: 9px;
    right: 9px;
    width: 7px;
    height: 7px;
    border-radius: var(--r-indicator);
    background: var(--ink-1);
    box-shadow: 0 0 0 2px var(--room);
  }
  .plain {
    background: transparent;
    color: var(--ink-2);
  }
  .quiet {
    background: var(--control);
    color: var(--ink-1);
  }
  .icon-button[data-state='open'] {
    background: var(--wash);
    color: var(--ink-1);
  }
  @media (hover: hover) and (pointer: fine) {
    .icon-button:hover:not(:disabled) {
      background: var(--wash);
      color: var(--ink-1);
    }
  }
</style>
