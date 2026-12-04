<script lang="ts">
  import '#lib/styles/tokens.css';
  import '#lib/styles/global.css';
  import { SignInSheet } from '#lib/components/features/index.js';
  import { Toaster } from '#lib/components/ui/index.js';
  import type { LayoutProps } from './$types';

  let { children }: LayoutProps = $props();
</script>

<svelte:head>
  <link rel="icon" href="/favicon.svg" type="image/svg+xml" />
  <title>Loomyn</title>
</svelte:head>

{@render children()}
<SignInSheet />
<Toaster />
