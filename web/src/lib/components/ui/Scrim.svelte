<!--
  The scrim behind a dialog or sheet: it dims the room rather than blurring it. Tapping it counts
  as a tap outside, which closes the overlay. Fades with the overlay it belongs to.
-->
<script lang="ts">
  interface Props {
    /** Bits UI overlay props, when the library renders the scrim (dialogs). */
    props?: Record<string, unknown>;
    /** "open" or "closed", when the scrim belongs to content that has no overlay part. */
    state?: string;
    /** Over other overlays (the sign-in sheet, which can open over a dialog). */
    above?: boolean;
  }

  let { props = {}, state, above = false }: Props = $props();
</script>

<div
  {...props}
  class={['scrim', above && 'above']}
  data-state={state ?? props['data-state']}
  aria-hidden="true"
></div>

<style>
  .scrim {
    position: fixed;
    inset: 0;
    z-index: 20;
    background: var(--scrim);
  }
  .scrim.above {
    z-index: 25;
  }
  .scrim[data-state='open'] {
    animation: fade-in var(--dur-bloom) var(--ease-out);
  }
  .scrim[data-state='closed'] {
    animation: fade-out calc(var(--dur-bloom) * 0.75) var(--ease-exit) forwards;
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
