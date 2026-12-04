<!--
  Password field: a text field with a Show button inside it. No length limit and no rules (any
  password is accepted); the browser's password manager is told whether this is the current
  password or a new one, so it fills or suggests.
-->
<script lang="ts">
  import TextField from './TextField.svelte';

  interface Props {
    label?: string;
    value?: string;
    /** "current-password" to sign in, "new-password" to set one. */
    autocomplete?: 'current-password' | 'new-password';
    hint?: string;
    error?: string;
    name?: string;
    disabled?: boolean;
    input?: HTMLInputElement | null;
  }

  let {
    label = 'Password',
    value = $bindable(''),
    autocomplete = 'current-password',
    hint,
    error,
    name = 'password',
    disabled = false,
    input = $bindable(null)
  }: Props = $props();

  let shown = $state(false);
</script>

<TextField
  {label}
  bind:value
  bind:input
  type={shown ? 'text' : 'password'}
  {name}
  {autocomplete}
  {hint}
  {error}
  {disabled}
  spellcheck={false}
  autocapitalize="none"
  autocorrect="off"
>
  {#snippet end()}
    <button
      type="button"
      class="show"
      aria-pressed={shown}
      aria-label="Show password"
      {disabled}
      onclick={() => (shown = !shown)}
    >
      {shown ? 'Hide' : 'Show'}
    </button>
  {/snippet}
</TextField>

<style>
  .show {
    align-self: stretch;
    min-width: var(--target);
    margin: 4px;
    padding: 0 var(--s-3);
    border: 0;
    border-radius: calc(var(--r-control) - 2px);
    background: transparent;
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
    cursor: pointer;
    transition:
      background-color var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out);
  }
  .show:focus-visible {
    outline-offset: -2px;
  }
  .show:disabled {
    cursor: not-allowed;
    color: var(--ink-off);
  }
  @media (hover: hover) and (pointer: fine) {
    .show:hover:not(:disabled) {
      background: var(--wash);
      color: var(--ink-1);
    }
  }
</style>
