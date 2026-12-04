<!--
  First run: the setup code from the hub's log (it proves you run the hub), then your name and a
  password. The code is checked with the rest at the end; a wrong one brings the first step back
  with the hub's message. Then "You're set up", signed in.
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
  import { HubError } from '#lib/hub/index.js';
  import { signInError } from '#lib/hub/session.svelte.js';

  type Step = 'code' | 'account' | 'done';
  let step = $state<Step>('code');
  let back = $state(false);

  let code = $state('');
  let name = $state('');
  let password = $state('');
  let error = $state('');
  let codeError = $state<string | undefined>();
  let nameError = $state<string | undefined>();
  let passwordError = $state<string | undefined>();
  let busy = $state(false);
  let codeInput = $state<HTMLInputElement | null>(null);
  let nameInput = $state<HTMLInputElement | null>(null);
  let passwordInput = $state<HTMLInputElement | null>(null);

  // Set up already: sign in instead (or go home, signed in).
  onMount(() => {
    session
      .load()
      .then((info) => {
        if (!info.setupNeeded && step !== 'done')
          void goto(info.signedIn ? resolve('/') : resolve('/sign-in'), { replaceState: true });
      })
      .catch(() => {
        // The hub didn't answer; Set up will say so.
      });
    codeInput?.focus();
  });

  function go(to: Step, reverse = false): void {
    back = reverse;
    step = to;
    error = '';
  }

  function checkCode(): void {
    codeError = shortCode(code);
    if (codeError) {
      codeInput?.focus();
      return;
    }
    go('account');
  }

  interface PageText {
    progress?: string;
    title: string;
    lede: string;
    action: string;
    busyAction?: string;
  }
  const text: Record<Step, PageText> = {
    code: {
      progress: 'Step 1 of 2',
      title: 'Set up this hub',
      lede: 'Type the setup code. The hub wrote it to its log when it started, so only someone who runs the hub can read it.',
      action: 'Continue'
    },
    account: {
      progress: 'Step 2 of 2',
      title: 'Your name and a password',
      lede: 'You sign in with these to edit rooms, lamps and scenes.',
      action: 'Set up',
      busyAction: 'Setting up…'
    },
    done: {
      title: "You're set up",
      lede: 'This browser stays signed in until you sign out, or until it goes unused for 90 days.',
      action: 'Open the dashboard'
    }
  };
  const current = $derived(text[step]);

  function submit(): void {
    if (step === 'code') checkCode();
    else if (step === 'account') void setUp();
    else void goto(resolve('/'), { replaceState: true });
  }

  async function setUp(): Promise<void> {
    nameError = name.trim() === '' ? 'Type your name.' : undefined;
    passwordError = password === '' ? 'Choose a password.' : undefined;
    error = '';
    if (nameError || passwordError) {
      (nameError ? nameInput : passwordInput)?.focus();
      return;
    }
    busy = true;
    try {
      await session.setUp(code, name.trim(), password);
      go('done');
    } catch (failure) {
      if (failure instanceof HubError && failure.status === 409) {
        toasts.show('This hub is set up already. Sign in instead.');
        await goto(resolve('/sign-in'), { replaceState: true });
        return;
      }
      const { field, message } = signInError(failure);
      if (field === 'code') {
        codeError = message;
        go('code', true);
      } else if (field === 'name') {
        nameError = message;
        nameInput?.focus();
      } else if (field === 'password') {
        passwordError = message;
        passwordInput?.focus();
      } else error = message;
    } finally {
      busy = false;
    }
  }
</script>

<svelte:head><title>Set up · Loomyn</title></svelte:head>

<EntryScreen>
  <StepPage
    {step}
    progress={current.progress}
    title={current.title}
    lede={current.lede}
    action={current.action}
    busyAction={current.busyAction}
    {busy}
    reverse={back}
    back={step === 'account' ? { label: 'Setup code', onclick: () => go('code', true) } : undefined}
    onsubmit={submit}
  >
    {#if step === 'code'}
      <LogHint find="setup code" when="start" />
      <SetupCodeField
        label="Setup code"
        bind:value={code}
        bind:input={codeInput}
        error={codeError}
      />
    {:else if step === 'account'}
      {#if error}<FormError message={error} />{/if}
      <TextField
        label="Name"
        bind:value={name}
        bind:input={nameInput}
        error={nameError}
        autocomplete="username"
        autocapitalize="words"
        spellcheck={false}
        maxlength={40}
      />
      <PasswordField
        label="Password"
        autocomplete="new-password"
        bind:value={password}
        bind:input={passwordInput}
        error={passwordError}
      />
    {/if}
  </StepPage>
</EntryScreen>
