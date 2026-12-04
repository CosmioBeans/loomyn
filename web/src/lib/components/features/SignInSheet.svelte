<!--
  Signing in over the current screen: opened when the hub refuses a change for want of a sign-in
  (a session that ended mid-edit) or when someone signed out taps Edit. The screen and the change
  stay as they were; once signed in, the change goes through. Closing it gives the change up.
-->
<script lang="ts">
  import { untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { resolve } from '$app/paths';
  import { Button, Dialog, FormError, PasswordField, TextField } from '../ui';
  import { session, signInError } from '../../hub/session.svelte';

  const id = $props.id();
  let name = $state('');
  let password = $state('');
  let error = $state('');
  let busy = $state(false);
  let passwordInput = $state<HTMLInputElement | null>(null);

  // Every time it opens: the name last used here, no password, no old error.
  $effect(() => {
    if (!session.asking) return;
    untrack(() => {
      name = session.lastName;
      password = '';
      error = '';
    });
  });

  async function submit(event: SubmitEvent): Promise<void> {
    event.preventDefault();
    if (busy) return;
    if (name.trim() === '' || password === '') {
      error = 'Type your name and your password.';
      return;
    }
    busy = true;
    error = '';
    try {
      await session.signIn(name.trim(), password);
    } catch (failure) {
      error = signInError(failure).message;
      passwordInput?.select();
    } finally {
      busy = false;
    }
  }

  function forgot(event: MouseEvent): void {
    event.preventDefault();
    session.lastName = name.trim();
    session.dismiss();
    void goto(resolve('/reset-password'));
  }
</script>

<Dialog
  bind:open={() => session.asking !== null, (open) => !open && session.dismiss()}
  title="Sign in"
  description={session.asking?.reason}
  width="26rem"
  above
  initialFocus={() => (name ? passwordInput : undefined)}
>
  <form id="{id}-form" class="form" onsubmit={submit}>
    {#if error}<FormError message={error} />{/if}
    <TextField
      label="Name"
      bind:value={name}
      autocomplete="username"
      autocapitalize="words"
      spellcheck={false}
      maxlength={40}
    />
    <PasswordField bind:value={password} bind:input={passwordInput} />
    <a href={resolve('/reset-password')} class="forgot" onclick={forgot}>Forgot your password?</a>
  </form>
  {#snippet actions()}
    <Button variant="plain" onclick={() => session.dismiss()}>Cancel</Button>
    <Button type="submit" form="{id}-form" variant="primary" {busy} busyLabel="Signing in…">
      Sign in
    </Button>
  {/snippet}
</Dialog>

<style>
  .form {
    display: grid;
    gap: var(--s-5);
  }
  .forgot {
    justify-self: start;
    font-size: var(--text-label);
  }
</style>
