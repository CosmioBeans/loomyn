<!--
  Text field: a native input in the same recessed well as the other fields. 16px text so iOS
  doesn't zoom. A hint or an error sits under it and is tied to it for screen readers.
-->
<script lang="ts">
  import type { HTMLInputAttributes } from 'svelte/elements';

  interface Props extends Omit<HTMLInputAttributes, 'value'> {
    label: string;
    value?: string;
    /** Help under the field. */
    hint?: string;
    /** Replaces the hint and marks the field invalid. */
    error?: string;
    hideLabel?: boolean;
  }

  let {
    label,
    value = $bindable(''),
    hint,
    error,
    hideLabel = false,
    id: idProp,
    type = 'text',
    ...rest
  }: Props = $props();

  const uid = $props.id();
  const id = $derived(idProp ?? `${uid}-input`);
  const note = $derived(error ?? hint);
</script>

<div class="field">
  <label for={id} class={['label', hideLabel && 'sr-only']}>{label}</label>
  <input
    {...rest}
    {id}
    {type}
    bind:value
    class="input"
    aria-invalid={error ? 'true' : undefined}
    aria-describedby={note ? `${id}-note` : undefined}
  />
  {#if note}
    <p id="{id}-note" class={['note', error && 'error']}>{note}</p>
  {/if}
</div>

<style>
  .field {
    display: grid;
    gap: var(--s-2);
    min-width: 12rem;
  }
  .label {
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
  }
  .input {
    min-height: var(--target);
    padding: 0 var(--s-3);
    border: 0;
    border-radius: var(--r-control);
    background: var(--well);
    box-shadow: inset 0 0 0 1px var(--edge);
    color: var(--ink-1);
    font-size: var(--text-body);
    caret-color: var(--ink-1);
    outline: none;
    transition: box-shadow var(--dur-state) var(--ease-out);
  }
  .input::placeholder {
    color: var(--ink-off);
  }
  .input:focus {
    box-shadow: inset 0 0 0 1px var(--ink-3);
  }
  .input[aria-invalid='true'] {
    box-shadow: inset 0 0 0 1px var(--fault);
  }
  .input:disabled {
    cursor: not-allowed;
    opacity: 0.4;
  }
  .note {
    margin: 0;
    color: var(--ink-2);
    font-size: var(--text-caption);
  }
  .note.error {
    color: var(--fault);
  }
</style>
