<!--
  A 12-digit code read off the hub's log (the setup code, a reset code): one numeric input, drawn
  as three groups of four. Typed or pasted, with or without dashes or spaces, it keeps the digits
  only. Each digit lights up as it's typed. The real input sits over the drawing, so typing, pasting,
  selecting and screen readers all work as in any field.
-->
<script lang="ts">
  import { codeDigits, groupedCode } from './codes';

  interface Props {
    label: string;
    /** The digits typed so far (no dashes). */
    value?: string;
    hint?: string;
    error?: string;
    name?: string;
    disabled?: boolean;
    input?: HTMLInputElement | null;
  }

  let {
    label,
    value = $bindable(''),
    hint,
    error,
    name = 'code',
    disabled = false,
    input = $bindable(null)
  }: Props = $props();

  const LENGTH = 12;
  const uid = $props.id();
  const id = `${uid}-code`;
  const described = $derived(
    [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined
  );

  // What the input shows: the digits in groups, so the caret and selection line up with the drawing.
  const text = $derived(groupedCode(value));
  let focused = $state(false);

  function onInput(event: Event & { currentTarget: HTMLInputElement }): void {
    const field = event.currentTarget;
    const caret = field.selectionStart ?? field.value.length;
    const before = codeDigits(field.value.slice(0, caret), LENGTH).length;
    const digits = codeDigits(field.value, LENGTH);
    value = digits;
    const grouped = groupedCode(digits);
    if (field.value === grouped) return;
    // Regrouped (a dash added or removed, a letter dropped): keep the caret after the same digit.
    field.value = grouped;
    let position = 0;
    for (let seen = 0; position < grouped.length && seen < before; position++) {
      if (grouped[position] !== '-') seen++;
    }
    field.setSelectionRange(position, position);
  }

  const cells = $derived(
    Array.from({ length: LENGTH }, (_, i) => ({
      digit: value[i] ?? '',
      next: focused && i === Math.min(value.length, LENGTH - 1) && value.length < LENGTH
    }))
  );
</script>

<div class="field">
  <label for={id} class="label">{label}</label>
  {#if hint}
    <p id="{id}-hint" class="hint">{hint}</p>
  {/if}
  {#if error}
    <p id="{id}-error" class="error"><span class="sr-only">Error: </span>{error}</p>
  {/if}
  <div class="code" class:invalid={!!error} class:focused class:disabled>
    <div class="cells" aria-hidden="true">
      {#each [0, 1, 2] as group (group)}
        <span class="group">
          {#each cells.slice(group * 4, group * 4 + 4) as cell, i (group * 4 + i)}
            <span class="cell" class:filled={cell.digit !== ''} class:next={cell.next}>
              {cell.digit}
            </span>
          {/each}
        </span>
      {/each}
    </div>
    <input
      {id}
      {name}
      {disabled}
      bind:this={input}
      value={text}
      oninput={onInput}
      onfocus={() => (focused = true)}
      onblur={() => (focused = false)}
      class="input"
      type="text"
      inputmode="numeric"
      autocomplete="one-time-code"
      spellcheck={false}
      maxlength={LENGTH + 4}
      aria-invalid={error ? 'true' : undefined}
      aria-describedby={described}
    />
  </div>
</div>

<style>
  .field {
    display: grid;
    gap: var(--s-2);
    justify-items: start;
  }
  .label {
    color: var(--ink-1);
    font-size: var(--text-label);
    font-weight: 560;
  }
  .hint,
  .error {
    margin: calc(var(--s-1) * -1) 0 0;
    font-size: var(--text-label);
  }
  .hint {
    color: var(--ink-2);
  }
  .error {
    color: var(--fault);
    font-weight: 560;
  }

  .code {
    position: relative;
    max-width: 100%;
    border-radius: var(--r-control);
    background: var(--well);
    box-shadow: inset 0 0 0 1px var(--edge);
    transition: box-shadow var(--dur-state) var(--ease-out);
  }
  .code.focused {
    box-shadow: inset 0 0 0 2px var(--ink-1);
  }
  .code.invalid {
    box-shadow: inset 0 0 0 2px var(--fault);
  }
  .code.invalid.focused {
    box-shadow:
      inset 0 0 0 2px var(--fault),
      0 0 0 2px var(--room),
      0 0 0 4px var(--ink-1);
  }
  .code.disabled {
    box-shadow: inset 0 0 0 1px var(--line);
  }

  /* 314px wide at most; on the narrowest phones the cells give a little. */
  .cells {
    display: flex;
    gap: var(--s-3);
    padding: var(--s-3) var(--s-4);
  }
  .group {
    display: flex;
    gap: 2px;
    min-width: 0;
  }
  .cell {
    position: relative;
    display: grid;
    place-items: center;
    flex: 0 1 auto;
    width: 1.25rem;
    min-width: 1rem;
    height: 2.25rem;
    color: var(--ink-3);
    font-size: var(--text-title);
    font-weight: 560;
    font-variant-numeric: tabular-nums;
    transition: color var(--dur-state) var(--ease-out);
  }
  .cell.filled {
    color: var(--ink-1);
  }
  /* An empty slot is a short line; the next one to type is brighter while the field has focus. */
  .cell:not(.filled)::after {
    content: '';
    position: absolute;
    inset: auto 4px 6px;
    height: 2px;
    border-radius: 1px;
    background: var(--line);
    transition: background-color var(--dur-state) var(--ease-out);
  }
  .cell.next::after {
    background: var(--ink-1);
  }
  .disabled .cell {
    color: var(--ink-off);
  }

  /* The real input covers the drawing: it takes the typing, pasting and selecting, and shows
     nothing itself. */
  .input {
    position: absolute;
    inset: 0;
    width: 100%;
    padding: 0 var(--s-4);
    border: 0;
    background: transparent;
    color: transparent;
    caret-color: transparent;
    font-size: var(--text-body);
    outline: none;
  }
  .input::selection {
    background: transparent;
  }
  .input:disabled {
    cursor: not-allowed;
  }
</style>
