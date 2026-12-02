<!--
  Button. "quiet": a filled surface, the default; one level above
  whatever it sits on (room-2 on the page, room-3 inside overlays, via --button-fill).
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
    min-height: var(--target-min);
    padding: 0 var(--s-4);
    border: 0;
    border-radius: var(--r-tile);
    font-size: var(--text-label);
    font-weight: 560;
    cursor: pointer;
    transition:
      background-color var(--dur-ui) var(--ease-out),
      color var(--dur-ui) var(--ease-out),
      transform var(--dur-micro) var(--ease-out);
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
    background: var(--button-fill, var(--room-2));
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
      background: var(--button-fill-hover, var(--room-3));
    }
    .plain:hover:not(:disabled) {
      color: var(--ink-1);
    }
  }
</style>
