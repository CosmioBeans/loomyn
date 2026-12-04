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
  import { movementMs, reducedMotion, tokenMs } from './motion';
  import { toasts } from './toasts.svelte';

  // The timers run only while neither the pointer nor focus is on the toasts.
  let pointerInside = false;
  let focusInside = false;
  // Where focus was before it came to the toasts, to give it back when the last one closes.
  let returnFocus: HTMLElement | null = null;

  function sync(): void {
    if (pointerInside || focusInside) toasts.pause();
    else toasts.resume();
  }

  function pointer(inside: boolean): void {
    pointerInside = inside;
    sync();
  }

  function focusIn(event: FocusEvent): void {
    if (!focusInside) {
      returnFocus = event.relatedTarget instanceof HTMLElement ? event.relatedTarget : null;
    }
    focusInside = true;
    sync();
  }

  function focusOut(event: FocusEvent & { currentTarget: HTMLElement }): void {
    if (event.currentTarget.contains(event.relatedTarget as Node | null)) return;
    focusInside = false;
    returnFocus = null;
    sync();
  }

  /** Close a toast from its Close button; focus goes to a neighbor's Close, or back where it was. */
  function close(id: number, event: MouseEvent & { currentTarget: HTMLElement }): void {
    const item = event.currentTarget.closest('li');
    const hadFocus = item?.contains(document.activeElement) ?? false;
    let next: HTMLElement | undefined;
    if (item && hadFocus) {
      // A toast that is leaving (inert while it fades) is skipped.
      next =
        [item.nextElementSibling, item.previousElementSibling]
          .map((li) =>
            li && !li.hasAttribute('inert') ? li.querySelector('[data-toast-close]') : null
          )
          .find((button): button is HTMLElement => button instanceof HTMLElement) ??
        (returnFocus?.isConnected ? returnFocus : undefined);
      next?.focus();
    }
    toasts.dismiss(id);
    // Focus left on the closing toast is lost with it, so it no longer counts as inside.
    if (hadFocus && !next) {
      focusInside = false;
      returnFocus = null;
      sync();
    }
  }
</script>

<div class="sr-only" role="status">{toasts.live.status}</div>
<div class="sr-only" role="alert">{toasts.live.error}</div>

<section
  class="toasts"
  aria-label="Notifications"
  onpointerenter={() => pointer(true)}
  onpointerleave={() => pointer(false)}
  onfocusin={focusIn}
  onfocusout={focusOut}
>
  <ol>
    {#each toasts.items as toast (toast.id)}
      <li
        class={['toast', toast.tone]}
        animate:flip={{ duration: movementMs() }}
        in:fly={{
          y: reducedMotion() ? 0 : 16,
          duration: tokenMs('--dur-bloom', 280),
          easing: quintOut
        }}
        out:fade={{ duration: tokenMs('--dur-state', 160), easing: cubicIn }}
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
        <IconButton
          glyph="close"
          label="Dismiss"
          data-toast-close
          onclick={(event: MouseEvent & { currentTarget: HTMLElement }) => close(toast.id, event)}
        />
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
    border-radius: var(--r-control);
    background: var(--raised);
    box-shadow:
      var(--shadow-overlay),
      inset 0 0 0 1px var(--line);
    pointer-events: auto;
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
