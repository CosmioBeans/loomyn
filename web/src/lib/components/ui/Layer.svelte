<!--
  The surface every overlay sits on.
    popover  a panel floating next to its trigger (Bits UI positions the wrapper around it)
    dialog   centered on wide screens
    sheet    a bottom sheet on phones: drag it down by the top edge to dismiss
  Bits UI passes `props` (role, ids, data-state, handlers) and waits for this element's exit
  animation before unmounting it, so all motion is CSS driven by the motion tokens.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import Scrim from './Scrim.svelte';

  interface Props {
    kind: 'popover' | 'dialog' | 'sheet';
    /** Props from the Bits UI content part. */
    props: Record<string, unknown>;
    /** Preferred width (CSS length) for popovers and dialogs. */
    width?: string;
    /** Draw a scrim behind it (for content parts that have no overlay of their own). */
    scrim?: boolean;
    /** Sheet only: called when it is dragged down far or fast enough. */
    onDismiss?: () => void;
    /** A plain heading for the top (select and menu sheets). */
    title?: string;
    /** Top of the layer, after the title; on a sheet the top is where it can be dragged from. */
    header?: Snippet;
    children?: Snippet;
    /** Below the scrolling body, always visible (dialog buttons). */
    footer?: Snippet;
    /** A lamp's light (any CSS color) falling on the surface from its top-left, as on a tile. */
    lamp?: string;
    /** That light's perceived level, 0-1. */
    level?: number;
    /** Over other overlays (the sign-in sheet, which can open over a dialog). */
    above?: boolean;
  }

  let {
    kind,
    props,
    width,
    scrim = false,
    onDismiss,
    title,
    header,
    children,
    footer,
    lamp,
    level = 0,
    above = false
  }: Props = $props();

  const dataState = $derived(
    typeof props['data-state'] === 'string' ? props['data-state'] : 'open'
  );

  // ---- Drag to dismiss (sheets) ----
  // Pointer capture on the top edge; the sheet follows 1:1 (no easing while dragging). Released past
  // 30% of its height, or flicked down, it closes; otherwise it springs back.
  let element = $state<HTMLElement | null>(null);
  let offset = $state(0);
  let drag: { id: number; startY: number; lastY: number; lastT: number; speed: number } | null =
    null;
  let height = 0;
  let dragging = $state(false);

  function down(event: PointerEvent): void {
    if (kind !== 'sheet' || !element || event.button !== 0) return;
    // Buttons in the header (Close) keep working as buttons.
    if ((event.target as Element).closest('button, a, input, [role="button"]')) return;
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    height = element.offsetHeight;
    drag = {
      id: event.pointerId,
      startY: event.clientY,
      lastY: event.clientY,
      lastT: event.timeStamp,
      speed: 0
    };
    dragging = true;
  }

  function move(event: PointerEvent): void {
    if (!drag || event.pointerId !== drag.id) return;
    const dt = Math.max(1, event.timeStamp - drag.lastT);
    drag.speed = (event.clientY - drag.lastY) / dt;
    drag.lastY = event.clientY;
    drag.lastT = event.timeStamp;
    offset = Math.max(0, event.clientY - drag.startY);
  }

  function up(event: PointerEvent): void {
    if (!drag || event.pointerId !== drag.id) return;
    const far = offset > height * 0.3;
    const flicked = drag.speed > 0.6 && offset > 32;
    drag = null;
    dragging = false;
    if (far || flicked) onDismiss?.();
    else offset = 0;
  }

  function cancel(): void {
    drag = null;
    dragging = false;
    offset = 0;
  }
</script>

{#snippet top()}
  {#if title}<p class="title">{title}</p>{/if}
  {@render header?.()}
{/snippet}

{#if scrim}<Scrim state={dataState} {above} />{/if}
<div
  {...props}
  bind:this={element}
  class={['layer', kind, dragging && 'dragging', lamp && 'lit', above && 'above']}
  style:translate={offset > 0 ? `0 ${offset}px` : undefined}
  style:--layer-width={width}
  style:--lamp={lamp}
  style:--level={lamp ? level : undefined}
>
  {#if kind === 'sheet'}
    <div
      class="grip-zone"
      role="presentation"
      onpointerdown={down}
      onpointermove={move}
      onpointerup={up}
      onpointercancel={cancel}
    >
      <span class="grip" aria-hidden="true"></span>
      {@render top()}
    </div>
  {:else}
    {@render top()}
  {/if}
  {#if children}
    <div class="body">
      {@render children()}
    </div>
  {/if}
  {@render footer?.()}
</div>

<style>
  .layer {
    z-index: 20;
    display: flex;
    flex-direction: column;
    min-height: 0;
    color: var(--ink-1);
    background: var(--raised);
    box-shadow:
      var(--shadow-overlay),
      inset 0 0 0 1px var(--line);
    outline: none;
  }
  .layer.above {
    z-index: 25;
  }
  /* Lit by a lamp: its pool falls from the top-left corner, behind everything, inside the edges. */
  .layer.lit {
    isolation: isolate;
  }
  .popover.lit {
    position: relative;
  }
  .layer.lit::before {
    content: '';
    position: absolute;
    inset: 0;
    z-index: -1;
    border-radius: inherit;
    background: radial-gradient(130% 80% at 32px 40px, var(--lamp-pool), transparent 65%);
    opacity: calc(var(--level) * 0.32);
    pointer-events: none;
    transition: opacity var(--dur-bloom) var(--ease-enter);
  }
  .body {
    min-height: 0;
    overflow: auto;
    overscroll-behavior: contain;
  }
  .title {
    margin: 0;
    padding: var(--s-3) var(--s-4) var(--s-2);
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
  }

  /* ---- Popover: floats next to its trigger ---- */
  .popover {
    width: var(--layer-width, auto);
    max-width: calc(100vw - 2 * var(--s-3));
    max-height: var(--bits-floating-available-height, 70svh);
    border-radius: var(--r-control);
    transform-origin: var(--bits-floating-transform-origin, top center);
  }

  /* ---- Dialog: centered ---- */
  .dialog {
    position: fixed;
    inset: 0;
    width: min(var(--layer-width, 28rem), 100vw - 2 * var(--s-4));
    height: fit-content;
    max-height: 85svh;
    margin: auto;
    border-radius: var(--r-control);
  }

  /* ---- Sheet: rises from the bottom edge on phones ---- */
  .sheet {
    position: fixed;
    inset: auto 0 0;
    max-height: 85svh;
    padding-bottom: env(safe-area-inset-bottom);
    border-radius: var(--r-control) var(--r-control) 0 0;
    box-shadow:
      var(--shadow-sheet),
      inset 0 1px 0 var(--line);
    transition: translate var(--dur-move) var(--ease-out);
  }
  .sheet.dragging {
    transition: none;
  }
  .grip-zone {
    flex: none;
    padding-top: var(--s-2);
    touch-action: none;
    cursor: grab;
  }
  .grip-zone:active {
    cursor: grabbing;
  }
  .grip-zone .title {
    padding-top: var(--s-1);
  }
  /* The grip: a short cap line, like the fader's. */
  .grip {
    display: block;
    width: 32px;
    height: 3px;
    margin: 0 auto var(--s-1);
    border-radius: var(--r-indicator);
    background: var(--ink-3);
  }

  /* ---- Motion: enter decelerating, exit about 25% quicker, never from scale(0) ---- */
  .popover[data-state='open'],
  .dialog[data-state='open'] {
    animation: pop-in var(--dur-move) var(--ease-enter);
  }
  .popover[data-state='closed'],
  .dialog[data-state='closed'] {
    animation: pop-out calc(var(--dur-move) * 0.75) var(--ease-exit) forwards;
  }
  .sheet[data-state='open'] {
    animation: rise var(--dur-bloom) var(--ease-enter);
  }
  .sheet[data-state='closed'] {
    animation: sink calc(var(--dur-bloom) * 0.75) var(--ease-exit) forwards;
  }
  /* Reduced motion: no movement, only a fade. */
  :global(:root[data-motion='reduced']) .layer[data-state='open'] {
    animation-name: fade-in;
  }
  :global(:root[data-motion='reduced']) .layer[data-state='closed'] {
    animation-name: fade-out;
  }

  @keyframes pop-in {
    from {
      opacity: 0;
      transform: scale(0.97);
    }
  }
  @keyframes pop-out {
    to {
      opacity: 0;
      transform: scale(0.97);
    }
  }
  @keyframes rise {
    from {
      transform: translateY(100%);
    }
  }
  @keyframes sink {
    to {
      transform: translateY(100%);
    }
  }
  @keyframes fade-in {
    from {
      opacity: 0;
    }
  }
  @keyframes fade-out {
    to {
      opacity: 0;
    }
  }
</style>
