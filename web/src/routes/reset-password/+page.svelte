<!--
  Forgot your password: ask for a reset code by name (the hub writes it to its log, where only
  someone who runs the hub can read it), then the code and a new password. Signs in at the end.
-->
<script lang="ts">
  import { onMount } from 'svelte';
  import { goto } from '$app/navigation';
  import { resolve } from '$app/paths';
  import { EntryScreen, LogHint } from '#lib/components/features/index.js';
  import {
    FormError,
    PasswordField,
    SetupCodeField,
    shortCode,
    StepPage,
    TextField,
    toasts
  } from '#lib/components/ui/index.js';
  import { session } from '#lib/hub/index.js';
  import { signInError } from '#lib/hub/session.svelte.js';

  let step = $state<'name' | 'code'>('name');
  let back = $state(false);

  let name = $state(session.lastName);
  let sent = $state('');
  let code = $state('');
  let password = $state('');
  let error = $state('');
  let codeError = $state<string | undefined>();
  let passwordError = $state<string | undefined>();
  let busy = $state(false);
  let nameInput = $state<HTMLInputElement | null>(null);
  let codeInput = $state<HTMLInputElement | null>(null);
  let passwordInput = $state<HTMLInputElement | null>(null);

  onMount(() => nameInput?.focus());

  async function ask(): Promise<void> {
    if (name.trim() === '') {
      error = 'Type the name you sign in with.';
      nameInput?.focus();
      return;
    }
    busy = true;
    error = '';
    try {
      sent = await session.askForResetCode(name.trim());
      back = false;
      step = 'code';
    } catch (failure) {
      error = signInError(failure).message;
    } finally {
      busy = false;
    }
  }

  async function reset(): Promise<void> {
    codeError = shortCode(code, 'reset code');
    passwordError = password === '' ? 'Type a new password.' : undefined;
    error = '';
    if (codeError || passwordError) {
      (codeError ? codeInput : passwordInput)?.focus();
      return;
    }
    busy = true;
    try {
      await session.resetPassword(name.trim(), code, password);
      toasts.show("Password changed. You're signed in.");
      await goto(resolve('/'), { replaceState: true });
    } catch (failure) {
      const { field, message } = signInError(failure);
      if (field === 'code') {
        codeError = message;
        codeInput?.focus();
      } else if (field === 'password') {
        passwordError = message;
        passwordInput?.focus();
      } else error = message;
    } finally {
      busy = false;
    }
  }

  const lede = $derived(
    step === 'name'
      ? 'The hub writes a reset code to its log, where only someone who runs the hub can read it.'
      : sent
  );

  function previous(): void {
    back = true;
    step = 'name';
    error = '';
  }
</script>

<svelte:head><title>Reset your password · Loomyn</title></svelte:head>

<EntryScreen>
  <StepPage
    {step}
    progress={step === 'name' ? 'Step 1 of 2' : 'Step 2 of 2'}
    title={step === 'name' ? 'Reset your password' : 'Type the reset code'}
    {lede}
    action={step === 'name' ? 'Get a code' : 'Set password'}
    busyAction={step === 'name' ? 'Asking…' : 'Saving…'}
    {busy}
    reverse={back}
    back={step === 'name'
      ? { label: 'Sign in', onclick: () => void goto(resolve('/sign-in')) }
      : { label: 'Name', onclick: previous }}
    onsubmit={step === 'name' ? ask : reset}
  >
    {#if error}<FormError message={error} />{/if}
    {#if step === 'name'}
      <TextField
        label="Name"
        bind:value={name}
        bind:input={nameInput}
        autocomplete="username"
        autocapitalize="words"
        spellcheck={false}
        maxlength={40}
      />
    {:else}
      <LogHint find="reset code" when="now" />
      <!-- For password managers: whose password this is. -->
      <input
        type="text"
        class="sr-only"
        autocomplete="username"
        value={name.trim()}
        readonly
        tabindex="-1"
        aria-hidden="true"
      />
      <SetupCodeField
        label="Reset code"
        bind:value={code}
        bind:input={codeInput}
        error={codeError}
      />
      <PasswordField
        label="New password"
        autocomplete="new-password"
        bind:value={password}
        bind:input={passwordInput}
        error={passwordError}
      />
    {/if}
  </StepPage>
</EntryScreen>
