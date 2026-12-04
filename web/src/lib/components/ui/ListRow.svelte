<!--
  A row in a list overlay: select options and menu items. Bits UI supplies the role and the
  highlighted and disabled states; the selected row carries a cap line, like the fader's cap,
  instead of a tick.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';

  interface Props {
    /** Props from the Bits UI item part. */
    props: Record<string, unknown>;
    selected?: boolean;
    /** A destructive action ("Remove lamp"): shown in the fault color. */
    danger?: boolean;
    /** Short trailing text, e.g. a room's lamp count. */
    hint?: string;
    children: Snippet;
  }

  let { props, selected = false, danger = false, hint, children }: Props = $props();
</script>

<div {...props} class={['row', danger && 'danger']} data-selected={selected ? '' : undefined}>
  <span class="cap" aria-hidden="true"></span>
  <span class="label">{@render children()}</span>
  {#if hint}<span class="hint num">{hint}</span>{/if}
</div>

<style>
  .row {
    position: relative;
    display: flex;
    align-items: center;
    gap: var(--s-3);
    min-height: 40px;
    padding: 0 var(--s-3) 0 var(--s-5);
    border-radius: var(--r-indicator);
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 520;
    cursor: pointer;
    user-select: none;
    outline: none;
    transition:
      background-color var(--dur-press) var(--ease-out),
      color var(--dur-press) var(--ease-out);
  }
  .row[data-highlighted] {
    background: var(--control-hover);
    color: var(--ink-1);
  }
  .row[data-selected] {
    color: var(--ink-1);
  }
  .row[data-disabled] {
    cursor: not-allowed;
    opacity: 0.4;
  }
  .danger,
  .danger[data-highlighted] {
    color: var(--fault);
  }

  .cap {
    position: absolute;
    top: 50%;
    left: var(--s-2);
    width: 3px;
    height: 16px;
    margin-top: -8px;
    border-radius: 1px;
    background: var(--ink-1);
    opacity: 0;
    transform: scaleY(0.4);
    transition:
      opacity var(--dur-state) var(--ease-out),
      transform var(--dur-state) var(--ease-out);
  }
  .row[data-selected] .cap {
    opacity: 1;
    transform: none;
  }

  .label {
    flex: 1;
    min-width: 0;
    overflow: hidden;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
  .hint {
    color: var(--ink-3);
    font-size: var(--text-caption);
  }

  /* Phones: rows in a sheet are thumb-sized. */
  @media (width < 48rem) {
    .row {
      min-height: 48px;
      font-size: var(--text-body);
    }
  }
</style>
