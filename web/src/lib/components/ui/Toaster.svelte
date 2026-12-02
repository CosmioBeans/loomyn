<!--
  Where toasts appear: bottom center, above the safe area. Two live regions are always in the page
  (polite for status, assertive for errors), so each message is announced once and the visible
  list itself is not a live region. Each toast carries a small lit square, like an indicator LED:
  the lamp's light when it is about a lamp, the fault color for errors. Render once, in the root
  layout; show messages with `toasts.show()` and `toasts.error()`.
-->
<script lang="ts">
  import { flip } from 'svelte/animate';
  import { cubicIn, quintOut } from 'svelte/easing';
  import { fade, fly } from 'svelte/transition';
  import Button from './Button.svelte';
  import IconButton from './IconButton.svelte';
  import { tokenMs } from './motion';
  import { toasts } from './toasts.svelte';

  function leave(event: FocusEvent & { currentTarget: HTMLElement }): void {
    if (!event.currentTarget.contains(event.relatedTarget as Node | null)) toasts.resume();
  }
</script>

<div class="sr-only" role="status">{toasts.live.status}</div>
<div class="sr-only" role="alert">{toasts.live.error}</div>

<section
  class="toasts"
  aria-label="Notifications"
  onpointerenter={() => toasts.pause()}
  onpointerleave={() => toasts.resume()}
  onfocusin={() => toasts.pause()}
  onfocusout={leave}
>
  <ol>
    {#each toasts.items as toast (toast.id)}
      <li
        class={['toast', toast.tone]}
        animate:flip={{ duration: tokenMs('--dur-ui') }}
        in:fly={{ y: 16, duration: tokenMs('--dur-bloom', 280), easing: quintOut }}
        out:fade={{ duration: tokenMs('--dur-ui') * 0.75, easing: cubicIn }}
      >
        <span
          class={['led', toast.lamp && 'lit']}
          style:--lamp={toast.lamp}
          style:--level={toast.lamp ? 1 : undefined}
          aria-hidden="true"
        ></span>
        <div class="text">
          <p class="message">{toast.message}</p>
          {#if toast.detail}<p class="detail">{toast.detail}</p>{/if}
        </div>
        {#if toast.action}
          {@const action = toast.action}
          <Button
            variant="plain"
            onclick={() => {
              action.run();
              toasts.dismiss(toast.id);
            }}
          >
            {action.label}
          </Button>
        {/if}
        <IconButton glyph="close" label="Dismiss" onclick={() => toasts.dismiss(toast.id)} />
      </li>
    {/each}
  </ol>
</section>

<style>
  /* --toast-offset: set by a screen with a bottom dock, so toasts sit above it. */
  .toasts {
    position: fixed;
    inset: auto 0 calc(max(var(--s-4), env(safe-area-inset-bottom)) + var(--toast-offset, 0px));
    z-index: 30;
    padding: 0 var(--s-4);
    pointer-events: none;
  }
  ol {
    display: grid;
    justify-items: center;
    gap: var(--s-2);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .toast {
    display: flex;
    align-items: center;
    gap: var(--s-3);
    width: min(26rem, 100%);
    min-height: 52px;
    padding: var(--s-1) var(--s-1) var(--s-1) var(--s-4);
    border-radius: var(--r-tile);
    background: var(--room-2);
    box-shadow:
      var(--shadow-overlay),
      inset 0 0 0 1px var(--line);
    pointer-events: auto;
    --button-fill: var(--room-3);
    --button-fill-hover: var(--room-4);
  }

  /* The indicator: an 8px square that glows with the light it reports. */
  .led {
    flex: none;
    width: 8px;
    height: 8px;
    border-radius: var(--r-indicator);
    background: var(--ink-3);
  }
  .led.lit {
    background: var(--lamp-fill);
    box-shadow: 0 0 10px 1px var(--lamp-pool);
  }
  .error .led {
    background: var(--fault);
    box-shadow: 0 0 10px 1px oklch(from var(--fault) l c h / 0.55);
  }

  .text {
    flex: 1;
    min-width: 0;
    padding-block: var(--s-2);
  }
  .message,
  .detail {
    margin: 0;
  }
  .message {
    font-size: var(--text-label);
    font-weight: 560;
  }
  .detail {
    color: var(--ink-2);
    font-size: var(--text-caption);
  }
</style>
