<!--
  The frame for setting up, signing in and resetting a password: the wordmark at the top (a way
  back to the lamps), a step page below.
-->
<script lang="ts">
  import { resolve } from '$app/paths';
  import type { Snippet } from 'svelte';

  let { children }: { children: Snippet } = $props();
</script>

<div class="entry">
  <header class="head">
    <a class="wordmark" href={resolve('/')}>Loomyn</a>
  </header>
  {@render children()}
</div>

<style>
  .entry {
    min-height: 100dvh;
    padding-bottom: env(safe-area-inset-bottom);
  }
  .head {
    padding: max(var(--s-4), env(safe-area-inset-top)) clamp(var(--s-4), 5vw, var(--s-6)) 0;
  }
  .wordmark {
    display: inline-flex;
    align-items: center;
    min-height: var(--target);
    color: var(--ink-1);
    font-size: var(--text-body);
    font-weight: 700;
    font-stretch: 112%;
    letter-spacing: -0.01em;
    text-decoration: none;
  }
  @media (width >= 64rem) {
    .head {
      padding: var(--s-6) var(--s-7) 0;
    }
  }
</style>
