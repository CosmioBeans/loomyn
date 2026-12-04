<!--
  Button. "quiet": a filled control surface, the default; it reads as a control on the page and on
  raised surfaces alike.
  "plain": text only, for low-emphasis actions next to other controls.
  "danger": a quiet button in the fault color, for confirming something destructive.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import type { HTMLButtonAttributes } from 'svelte/elements';

  interface Props extends HTMLButtonAttributes {
    variant?: 'quiet' | 'plain' | 'danger';
    children: Snippet;
  }

  let { variant = 'quiet', type = 'button', children, class: className, ...rest }: Props = $props();
</script>

<button {...rest} {type} class={['button', variant, className]}>
  {@render children()}
</button>

<style>
  .button {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    gap: var(--s-2);
    min-height: var(--target);
    padding: 0 var(--s-4);
    border: 0;
    border-radius: var(--r-control);
    font-size: var(--text-label);
    font-weight: 560;
    cursor: pointer;
    transition:
      background-color var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out),
      transform var(--dur-press) var(--ease-out);
  }
  .button:active:not(:disabled) {
    transform: scale(0.97);
  }
  .button:disabled {
    cursor: not-allowed;
    opacity: 0.4;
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
  @media (hover: hover) and (pointer: fine) {
    .quiet:hover:not(:disabled),
    .danger:hover:not(:disabled) {
      background: var(--control-hover);
    }
    .plain:hover:not(:disabled) {
      color: var(--ink-1);
    }
  }
</style>
