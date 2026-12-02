<!--
  The bulb glyph: drawn for this product. Inside a `.lit` element the bulb fills with the lamp's light at its level.
-->
<script lang="ts">
  let { size = 28 }: { size?: number } = $props();
</script>

<svg class="glyph" width={size} height={size} viewBox="0 0 28 28" aria-hidden="true">
  <path
    class="bulb"
    d="M14 4.5a7 7 0 0 0-4.1 12.67c.55.4.85 1.03.85 1.71V20h6.5v-1.12c0-.68.3-1.31.85-1.71A7 7 0 0 0 14 4.5Z"
  />
  <path d="M11.25 23.5h5.5" />
</svg>

<style>
  .glyph {
    flex: none;
    color: inherit;
  }
  path {
    fill: none;
    stroke: currentColor;
    stroke-width: 1.5;
    stroke-linecap: round;
    stroke-linejoin: round;
  }
  .bulb {
    fill: oklch(from var(--lamp, oklch(0.5 0 0)) l c h / calc(var(--level, 0) * 0.9));
  }
</style>
