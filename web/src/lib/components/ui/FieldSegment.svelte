<!--
  One segment of a date or time field (month, day, hour, minute, AM/PM, or a literal separator).
  Bits UI makes each editable segment a spinbutton: arrows step it, digits type into it and move on.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';

  interface Props {
    props: Record<string, unknown>;
    part: string;
    children: Snippet;
  }

  let { props, part, children }: Props = $props();
</script>

<span {...props} class={['segment', part === 'literal' && 'literal']}>{@render children()}</span>

<style>
  .segment {
    padding: 2px 2px;
    border-radius: var(--r-indicator);
    font-variant-numeric: tabular-nums;
    caret-color: transparent;
    outline: none;
    transition:
      background-color var(--dur-micro) var(--ease-out),
      color var(--dur-micro) var(--ease-out);
  }
  .segment:focus {
    background: var(--room-3);
    color: var(--ink-1);
  }
  .segment[aria-valuetext='Empty'] {
    color: var(--ink-3);
  }
  /* Separators (the colon in 07:30) in ink-2: ink-3 is too faint between bright digits. */
  .literal {
    padding: 0;
    color: var(--ink-2);
  }
</style>
