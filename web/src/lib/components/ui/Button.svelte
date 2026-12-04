<!--
  Button.
  - "primary": the one bright action on a screen (sign in, set up, update): white, at most one per
    screen.
  - "quiet": a filled control surface, the default; it reads as a control on the page and on raised
    surfaces alike.
  - "plain": text only, for Edit, Not now, Back and other low-emphasis actions.
  - "danger": a quiet button in the fault color, for confirming something destructive.

  `busy` with a `busyLabel` ("Signing in…") swaps the label for the verb, keeps the button's width,
  and ignores presses while it lasts. `explained` disables a button that stays focusable, so the
  sentence next to it that says why can still be reached (aria-disabled instead of disabled).
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import type { HTMLButtonAttributes } from 'svelte/elements';

  interface Props extends HTMLButtonAttributes {
    variant?: 'primary' | 'quiet' | 'plain' | 'danger';
    /** Working on it: the busy label shows and presses are ignored. */
    busy?: boolean;
    /** The verb shown while busy, e.g. "Signing in…". */
    busyLabel?: string;
    /** Disabled, but still focusable (aria-disabled), for a button whose reason is written beside it. */
    explained?: boolean;
    children: Snippet;
  }

  let {
    variant = 'quiet',
    type = 'button',
    busy = false,
    busyLabel,
    explained = false,
    disabled,
    onclick,
    children,
    class: className,
    ...rest
  }: Props = $props();

  const inert = $derived(busy || explained);
</script>

<button
  {...rest}
  {type}
  {disabled}
  class={['button', variant, className]}
  aria-disabled={inert ? 'true' : undefined}
  aria-busy={busy ? 'true' : undefined}
  onclick={(event) => {
    // A busy or explained button keeps focus but does nothing; a submit button doesn't submit.
    if (inert) {
      event.preventDefault();
      return;
    }
    onclick?.(event);
  }}
>
  <span class="labels">
    <span class="label" class:hidden={busy && !!busyLabel}>{@render children()}</span>
    {#if busyLabel}
      <span class="label" class:hidden={!busy}>{busyLabel}</span>
    {/if}
  </span>
</button>

<style>
  .button {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    min-height: var(--target);
    padding: 0 var(--s-4);
    border: 0;
    border-radius: var(--r-control);
    font-size: var(--text-label);
    font-weight: 560;
    line-height: 1.25;
    cursor: pointer;
    transition:
      background-color var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out),
      transform var(--dur-press) var(--ease-out);
  }
  /* Both labels share one cell, so the button is as wide as the longer and never jumps. */
  .labels {
    display: inline-grid;
  }
  .label {
    grid-area: 1 / 1;
  }
  .label.hidden {
    visibility: hidden;
  }

  .primary {
    background: var(--primary);
    color: var(--on-primary);
    font-weight: 640;
  }
  .quiet,
  .danger {
    background: var(--control);
    color: var(--ink-1);
  }
  .danger {
    color: var(--fault);
  }
  .plain {
    background: transparent;
    color: var(--ink-2);
  }

  .button:active:not(:disabled, [aria-disabled='true']) {
    transform: scale(0.97);
  }
  .plain:active:not(:disabled, [aria-disabled='true']) {
    background: var(--press);
  }

  /* Disabled: off ink, no fill change, no press. Busy keeps its look: it's working, not unavailable. */
  .button:disabled,
  .button[aria-disabled='true']:not([aria-busy='true']) {
    cursor: not-allowed;
    color: var(--ink-off);
  }
  .primary:disabled,
  .primary[aria-disabled='true']:not([aria-busy='true']) {
    background: var(--control);
  }
  .button[aria-busy='true'] {
    cursor: progress;
  }

  @media (hover: hover) and (pointer: fine) {
    .primary:hover:not(:disabled, [aria-disabled='true']) {
      background: var(--primary-hover);
    }
    .quiet:hover:not(:disabled, [aria-disabled='true']),
    .danger:hover:not(:disabled, [aria-disabled='true']) {
      background: var(--control-hover);
    }
    .plain:hover:not(:disabled, [aria-disabled='true']) {
      background: var(--wash);
      color: var(--ink-1);
    }
  }
</style>
