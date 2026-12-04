<!--
  A step page: for setup, signing in and other short flows. Back at the top (a plain button), then
  "Step 1 of 2", a headline, one lede sentence, the fields, and one primary button. It's a form, so
  Enter sends it. A new step slides in 16px and fades; going back reverses the direction. The
  headline takes focus when the step changes, so a screen reader hears the new step.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import { fly } from 'svelte/transition';
  import { cubicOut } from 'svelte/easing';
  import Button from './Button.svelte';
  import { movementMs, reducedMotion } from './motion';

  interface Props {
    /** Identifies the step: a change animates in and moves focus to the headline. */
    step: string;
    /** "Step 1 of 2"; leave out for a single page. */
    progress?: string;
    title: string;
    lede?: string;
    /** The primary button's label, its busy verb, and whether it's busy. */
    action: string;
    busyAction?: string;
    busy?: boolean;
    /** Going back: true to slide the way back. */
    back?: { label: string; onclick: () => void };
    reverse?: boolean;
    onsubmit: () => void;
    /** Under the button: a link to another way through (Forgot your password?). */
    footer?: Snippet;
    children?: Snippet;
  }

  let {
    step,
    progress,
    title,
    lede,
    action,
    busyAction,
    busy = false,
    back,
    reverse = false,
    onsubmit,
    footer,
    children
  }: Props = $props();

  let heading = $state<HTMLElement | null>(null);
  let first = true;

  $effect(() => {
    void step;
    if (first) {
      first = false;
      return;
    }
    // After the new step is in the page.
    queueMicrotask(() => heading?.focus());
  });

  const slide = (node: Element, direction: 1 | -1) =>
    fly(node, {
      x: reducedMotion() ? 0 : 16 * direction,
      duration: movementMs(),
      easing: cubicOut
    });
</script>

<div class="page">
  <div class="top">
    {#if back}
      <Button variant="plain" class="back" onclick={back.onclick}>‹ {back.label}</Button>
    {/if}
  </div>
  {#key step}
    <form
      class="step"
      novalidate
      in:slide={reverse ? -1 : 1}
      onsubmit={(event) => {
        event.preventDefault();
        if (!busy) onsubmit();
      }}
    >
      <header>
        {#if progress}<p class="progress">{progress}</p>{/if}
        <h1 tabindex="-1" bind:this={heading}>{title}</h1>
        {#if lede}<p class="lede">{lede}</p>{/if}
      </header>
      {#if children}
        <div class="fields">{@render children()}</div>
      {/if}
      <div class="actions">
        <Button type="submit" variant="primary" {busy} busyLabel={busyAction}>{action}</Button>
      </div>
      {#if footer}
        <div class="footer">{@render footer()}</div>
      {/if}
    </form>
  {/key}
</div>

<style>
  .page {
    width: min(100%, var(--measure));
    margin: 0 auto;
    padding: var(--s-5) var(--margin) var(--s-8);
  }
  .top {
    min-height: var(--target);
    margin: 0 0 var(--s-6) calc(var(--s-4) * -1);
  }
  .step {
    display: grid;
    gap: var(--s-6);
  }
  header {
    display: grid;
    gap: var(--s-3);
  }
  .progress {
    margin: 0;
    color: var(--ink-3);
    font-size: var(--text-caption);
    font-weight: 500;
  }
  h1 {
    margin: 0;
    font-size: var(--text-headline);
    font-weight: 680;
    font-stretch: 110%;
    line-height: 1.15;
    letter-spacing: var(--track-title);
    outline: none;
  }
  .lede {
    margin: 0;
    color: var(--ink-2);
    font-size: var(--text-body);
    line-height: var(--lh-text);
  }
  .fields {
    display: grid;
    gap: var(--s-5);
  }
  .fields:empty {
    display: none;
  }
  .actions {
    display: flex;
  }
  .actions :global(.button) {
    min-width: 10rem;
  }
  .footer {
    color: var(--ink-2);
    font-size: var(--text-label);
  }
  @media (min-width: 64rem) {
    .page {
      padding-top: var(--s-7);
    }
    h1 {
      font-size: var(--text-display);
      font-weight: 720;
      font-stretch: 116%;
      letter-spacing: var(--track-display);
      line-height: var(--lh-tight);
    }
  }
</style>
