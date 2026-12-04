<!--
  Segmented control. It sets a value, so it is a radio group, not
  tabs: Bits UI provides role="radiogroup"/"radio", roving focus and arrow keys.
-->
<script lang="ts" generics="T extends string">
  import { RadioGroup } from 'bits-ui';

  interface Option {
    value: T;
    label: string;
  }

  interface Props {
    /** Accessible name for the group, e.g. "Light mode". */
    label: string;
    options: Option[];
    value?: T;
    disabled?: boolean;
    onValueChange?: (value: T) => void;
  }

  let { label, options, value = $bindable(), disabled = false, onValueChange }: Props = $props();

  const index = $derived(
    Math.max(
      0,
      options.findIndex((option) => option.value === value)
    )
  );

  // Bits UI reports a plain string; map it back to the option so the value keeps its type.
  function change(next: string): void {
    const option = options.find((o) => o.value === next);
    if (!option) return;
    value = option.value;
    onValueChange?.(option.value);
  }
</script>

<RadioGroup.Root value={value ?? ''} onValueChange={change} orientation="horizontal" {disabled}>
  {#snippet child({ props })}
    <div
      {...props}
      class="segmented"
      aria-label={label}
      style:--n={options.length}
      style:--i={index}
    >
      <span class="thumb" aria-hidden="true"></span>
      {#each options as option (option.value)}
        <RadioGroup.Item value={option.value}>
          {#snippet child({ props: itemProps })}
            <button {...itemProps} class="option">{option.label}</button>
          {/snippet}
        </RadioGroup.Item>
      {/each}
    </div>
  {/snippet}
</RadioGroup.Root>

<style>
  .segmented {
    position: relative;
    display: inline-grid;
    grid-auto-flow: column;
    grid-auto-columns: 1fr;
    padding: 3px;
    border-radius: var(--r-control);
    background: var(--well);
    box-shadow: inset 0 0 0 1px var(--edge);
  }
  .thumb {
    position: absolute;
    top: 3px;
    bottom: 3px;
    left: 3px;
    width: calc((100% - 6px) / var(--n));
    border-radius: 4px;
    background: var(--control);
    transform: translateX(calc(var(--i) * 100%));
    transition: transform var(--dur-move) var(--ease-out);
  }
  .option {
    position: relative;
    z-index: 1;
    min-height: 40px;
    padding: 0 var(--s-4);
    border: 0;
    border-radius: 4px;
    background: none;
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
    white-space: nowrap;
    cursor: pointer;
    transition: color var(--dur-state) var(--ease-out);
  }
  .option[data-state='checked'] {
    color: var(--ink-1);
  }
  @media (hover: hover) and (pointer: fine) {
    .option:not([data-state='checked']):hover {
      color: var(--ink-1);
    }
  }
  .segmented[data-disabled] {
    opacity: 0.4;
  }
  .segmented[data-disabled] .option {
    cursor: not-allowed;
  }
</style>
