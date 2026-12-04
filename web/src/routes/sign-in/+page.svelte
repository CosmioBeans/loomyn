<!--
  Sign in: name and password, one step. A failure never says which of the two was wrong. Then back
  to the page that asked (?next=), or home.
-->
<script lang="ts">
  import { onMount } from 'svelte';
  import { goto } from '$app/navigation';
  import { resolve } from '$app/paths';
  import { page } from '$app/state';
  import { EntryScreen } from '#lib/components/features/index.js';
  import { FormError, PasswordField, StepPage, TextField } from '#lib/components/ui/index.js';
  import { session } from '#lib/hub/index.js';
  import { signInError } from '#lib/hub/session.svelte.js';
  import { nextPath } from '#lib/next.js';

  const next = $derived(nextPath(page.url.searchParams.get('next')));

  let name = $state(session.lastName);
  let password = $state('');
  let error = $state('');
  let busy = $state(false);
  let nameInput = $state<HTMLInputElement | null>(null);
  let passwordInput = $state<HTMLInputElement | null>(null);

  // Signed in already, or no account to sign in to yet: go where that leads.
  onMount(() => {
    session
      .load()
      .then((info) => {
        // eslint-disable-next-line svelte/no-navigation-without-resolve -- a path on this site (nextPath)
        if (info.signedIn) void goto(next, { replaceState: true });
        else if (info.setupNeeded) void goto(resolve('/setup'), { replaceState: true });
      })
      .catch(() => {
        // The hub didn't answer; signing in will say so.
      });
    (name ? passwordInput : nameInput)?.focus();
  });

  const lede = $derived(
    session.info?.lightControlOpen === false
      ? 'This hub asks everyone to sign in before using the lamps.'
      : 'Sign in to edit rooms, lamps and scenes.'
  );

  async function submit(): Promise<void> {
    if (name.trim() === '' || password === '') {
      error = 'Type your name and your password.';
      (name.trim() === '' ? nameInput : passwordInput)?.focus();
      return;
    }
    busy = true;
    error = '';
    try {
      await session.signIn(name.trim(), password);
      // eslint-disable-next-line svelte/no-navigation-without-resolve -- a path on this site (nextPath)
      await goto(next, { replaceState: true });
    } catch (failure) {
      error = signInError(failure).message;
      passwordInput?.select();
    } finally {
      busy = false;
    }
  }
</script>

<svelte:head><title>Sign in · Loomyn</title></svelte:head>

<EntryScreen>
  <StepPage
    step="sign-in"
    title="Sign in"
    {lede}
    action="Sign in"
    busyAction="Signing in…"
    {busy}
    back={session.info?.lightControlOpen === false
      ? undefined
      : { label: 'Lamps', onclick: () => void goto(resolve('/')) }}
    onsubmit={submit}
  >
    {#if error}<FormError message={error} />{/if}
    <TextField
      label="Name"
      bind:value={name}
      bind:input={nameInput}
      autocomplete="username"
      autocapitalize="words"
      spellcheck={false}
      maxlength={40}
    />
    <PasswordField bind:value={password} bind:input={passwordInput} />
    {#snippet footer()}
      <a href={resolve('/reset-password')} onclick={() => (session.lastName = name.trim())}>
        Forgot your password?
      </a>
    {/snippet}
  </StepPage>
</EntryScreen>
