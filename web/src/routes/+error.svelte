<!--
  Shown when a page isn't found or fails to load. The status code is the dot-matrix display left
  unlit: no lamp is shining on this page.
-->
<script lang="ts">
  import { page } from '$app/state';
  import { resolve } from '$app/paths';

  const missing = $derived(page.status === 404);
  const title = $derived(missing ? 'Nothing here' : 'Something went wrong');
  // SvelteKit's messages ("Internal Error") have no period; add one so the next sentence reads.
  const reason = $derived.by(() => {
    const message = page.error?.message?.trim() || 'The dashboard hit a problem loading this page';
    return /[.!?]$/.test(message) ? message : `${message}.`;
  });
</script>

<svelte:head><title>{title} · Loomyn</title></svelte:head>

<main class="error">
  <p class="code num" aria-hidden="true">{page.status}</p>
  <h1>{title}</h1>
  <p class="detail">
    {#if missing}
      There's no page at this address. Every lamp is on the home page.
    {:else}
      {reason} Reloading usually helps; if it doesn't, the hub's log has the details.
    {/if}
  </p>
  <a class="home" href={resolve('/')}>Back to the lamps</a>
</main>

<style>
  .error {
    display: grid;
    align-content: center;
    justify-items: start;
    min-height: 100svh;
    max-width: 40rem;
    margin: 0 auto;
    padding: var(--s-7) clamp(var(--s-4), 6vw, var(--s-7));
  }
  /* Doto at its thinnest: the display with no light on it. */
  .code {
    margin: 0 0 var(--s-5);
    color: var(--ink-3);
    font-family: var(--font-dot);
    font-size: clamp(5rem, 3rem + 10vw, 9rem);
    font-variation-settings:
      'ROND' 100,
      'wght' 260;
    line-height: 0.8;
    letter-spacing: -0.02em;
  }
  h1 {
    margin: 0;
    font-size: clamp(1.75rem, 1.4rem + 1.5vw, 2.5rem);
    font-weight: 700;
    font-stretch: 112%;
    letter-spacing: -0.02em;
    line-height: 1.1;
  }
  .detail {
    max-width: 42ch;
    margin: var(--s-3) 0 var(--s-6);
    color: var(--ink-2);
  }
  .home {
    display: inline-flex;
    align-items: center;
    min-height: var(--target);
    padding: 0 var(--s-4);
    border-radius: var(--r-control);
    background: var(--control);
    color: var(--ink-1);
    font-size: var(--text-label);
    font-weight: 560;
    text-decoration: none;
    transition: background-color var(--dur-state) var(--ease-out);
  }
  @media (hover: hover) and (pointer: fine) {
    .home:hover {
      background: var(--control-hover);
    }
  }
</style>
