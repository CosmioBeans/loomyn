<!--
  Interface glyphs, drawn for Loomyn on a 20px grid: 1.5px strokes with square ends and mitered
  corners, no fills except the dots. Decorative: the control holding a glyph carries the name.
-->
<script lang="ts">
  import type { GlyphName } from './types';

  interface Props {
    name: GlyphName;
    /** Rendered size in px. */
    size?: number;
  }

  let { name, size = 20 }: Props = $props();
</script>

<svg
  class="glyph"
  viewBox="0 0 20 20"
  width={size}
  height={size}
  fill="none"
  stroke="currentColor"
  stroke-width="1.5"
  stroke-linecap="square"
  stroke-linejoin="miter"
  aria-hidden="true"
  focusable="false"
>
  {#if name === 'chevron-down'}
    <path d="M6 8.25 10 12.25 14 8.25" />
  {:else if name === 'chevron-left'}
    <path d="M11.75 6 7.75 10 11.75 14" />
  {:else if name === 'chevron-right'}
    <path d="M8.25 6 12.25 10 8.25 14" />
  {:else if name === 'close'}
    <path d="M6 6 14 14M14 6 6 14" />
  {:else if name === 'calendar'}
    <path d="M4 5.75h12v10.5H4zM4 9.25h12M7.25 3.75v3M12.75 3.75v3" />
  {:else if name === 'more'}
    <g fill="currentColor" stroke="none">
      <rect x="3.5" y="8.75" width="2.5" height="2.5" />
      <rect x="8.75" y="8.75" width="2.5" height="2.5" />
      <rect x="14" y="8.75" width="2.5" height="2.5" />
    </g>
  {/if}
</svg>

<style>
  .glyph {
    flex: none;
  }
</style>
