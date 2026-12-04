<!--
  Text field: a label above a native input in a recessed well. Under the label, in this order: the
  hint, then the error, both tied to the input for screen readers. 16px text so phones don't zoom.
  An error is shown when the form is sent, not while typing; it says what to do.
  `end` puts a small control inside the well, after the input (the password field's Show).
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import type { HTMLInputAttributes } from 'svelte/elements';

  interface Props extends Omit<HTMLInputAttributes, 'value'> {
    label: string;
    value?: string;
    /** Help under the label. */
    hint?: string;
    /** What to do to fix the value; marks the field invalid. */
    error?: string;
    hideLabel?: boolean;
    /** The input element, for focusing it. */
    input?: HTMLInputElement | null;
    end?: Snippet;
  }

  let {
    label,
    value = $bindable(''),
    hint,
    error,
    hideLabel = false,
    input = $bindable(null),
    end,
    id: idProp,
    type = 'text',
    disabled,
    ...rest
  }: Props = $props();

  const uid = $props.id();
  const id = $derived(idProp ?? `${uid}-input`);
  const described = $derived(
    [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined
  );
</script>

<div class="field">
  <label for={id} class={['label', hideLabel && 'sr-only']}>{label}</label>
  {#if hint}
    <p id="{id}-hint" class="hint">{hint}</p>
  {/if}
  {#if error}
    <p id="{id}-error" class="error"><span class="sr-only">Error: </span>{error}</p>
  {/if}
  <div class="well" class:invalid={!!error} class:disabled>
    <input
      {...rest}
      {id}
      {type}
      {disabled}
      bind:value
      bind:this={input}
      class="input"
      aria-invalid={error ? 'true' : undefined}
      aria-describedby={described}
    />
    {#if end}{@render end()}{/if}
  </div>
</div>

<style>
  .field {
    display: grid;
    gap: var(--s-2);
    min-width: 12rem;
  }
  .label {
    color: var(--ink-1);
    font-size: var(--text-label);
    font-weight: 560;
  }
  .hint {
    margin: calc(var(--s-1) * -1) 0 0;
    color: var(--ink-2);
    font-size: var(--text-label);
  }
  .error {
    margin: calc(var(--s-1) * -1) 0 0;
    color: var(--fault);
    font-size: var(--text-label);
    font-weight: 560;
  }
  .well {
    display: flex;
    align-items: center;
    min-height: 48px;
    border-radius: var(--r-control);
    background: var(--well);
    box-shadow: inset 0 0 0 1px var(--edge);
    transition: box-shadow var(--dur-state) var(--ease-out);
  }
  .well:has(.input:focus) {
    box-shadow: inset 0 0 0 2px var(--ink-1);
  }
  .well.invalid {
    box-shadow: inset 0 0 0 2px var(--fault);
  }
  .well.invalid:has(.input:focus) {
    box-shadow:
      inset 0 0 0 2px var(--fault),
      0 0 0 2px var(--room),
      0 0 0 4px var(--ink-1);
  }
  .well.disabled {
    box-shadow: inset 0 0 0 1px var(--line);
  }
  /* Zero width and grow: the input's own default width never pushes the well wider than the
     column. */
  .input {
    flex: 1;
    width: 0;
    min-width: 0;
    align-self: stretch;
    padding: 0 var(--s-3);
    border: 0;
    background: transparent;
    color: var(--ink-1);
    font-size: var(--text-body);
    caret-color: var(--ink-1);
    outline: none;
  }
  .input::placeholder {
    color: var(--ink-off);
  }
  .input:disabled {
    cursor: not-allowed;
    color: var(--ink-off);
  }
</style>
