<!--
  The recessed well a segmented field sits in (date, time), matching the fader's and the select
  trigger's. Bits UI's input part passes `props` (role="group", ids, invalid and disabled state).
-->
<script lang="ts">
  import type { Snippet } from 'svelte';

  interface Props {
    props: Record<string, unknown>;
    children: Snippet;
    /** Pinned to the right end, e.g. the calendar button. */
    end?: Snippet;
  }

  let { props, children, end }: Props = $props();
</script>

<div {...props} class="well">
  <span class="segments">{@render children()}</span>
  {#if end}<span class="end">{@render end()}</span>{/if}
</div>

<style>
  .well {
    display: flex;
    align-items: center;
    min-height: var(--target-min);
    padding: 0 0 0 var(--s-3);
    border-radius: var(--r-tile);
    background: var(--room-0);
    box-shadow: inset 0 0 0 1px var(--line);
    font-size: var(--text-body); /* 16px: iOS zooms into anything smaller */
    cursor: text;
    transition: box-shadow var(--dur-ui) var(--ease-out);
  }
  .well:focus-within {
    box-shadow: inset 0 0 0 1px var(--ink-3);
  }
  .well[data-invalid] {
    box-shadow: inset 0 0 0 1px var(--fault);
  }
  .well[data-disabled] {
    cursor: not-allowed;
    opacity: 0.4;
  }
  .segments {
    display: flex;
    flex: 1;
    align-items: center;
    padding-right: var(--s-3);
  }
  .end {
    display: flex;
    margin-left: auto;
  }
</style>
