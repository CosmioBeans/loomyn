<!--
  Select: the select-only combobox pattern from Bits UI (focus stays
  on the trigger; arrows, Home/End, type-ahead, Enter, Escape). Wide screens: a list floating under
  the trigger. Phones: the same list in a bottom sheet.
-->
<script lang="ts">
  import { Select } from 'bits-ui';
  import Glyph from '../icons/Glyph.svelte';
  import Layer from './Layer.svelte';
  import ListRow from './ListRow.svelte';
  import { narrow } from './media';
  import type { SelectOption } from './types';

  interface Props {
    /** Visible label, and the trigger's accessible name. */
    label: string;
    options: SelectOption[];
    value?: string;
    placeholder?: string;
    disabled?: boolean;
    /** Keep the label for screen readers only. */
    hideLabel?: boolean;
    onValueChange?: (value: string) => void;
  }

  let {
    label,
    options,
    value = $bindable(''),
    placeholder = 'Choose',
    disabled = false,
    hideLabel = false,
    onValueChange
  }: Props = $props();

  const id = $props.id();
  let open = $state(false);
  const selected = $derived(options.find((option) => option.value === value));
  const items = $derived(
    options.map(({ value, label, disabled }) => ({ value, label, disabled: disabled ?? false }))
  );
</script>

{#snippet list()}
  <Select.Viewport>
    {#snippet child({ props })}
      <div {...props} class="list">
        {#each options as option (option.value)}
          <Select.Item
            value={option.value}
            label={option.label}
            disabled={option.disabled ?? false}
          >
            {#snippet child({ props: itemProps, selected: isSelected })}
              <ListRow props={itemProps} selected={isSelected} hint={option.hint}>
                {option.label}
              </ListRow>
            {/snippet}
          </Select.Item>
        {/each}
      </div>
    {/snippet}
  </Select.Viewport>
{/snippet}

<div class="select">
  <label class={['label', hideLabel && 'sr-only']} id="{id}-label" for="{id}-trigger">
    {label}
  </label>
  <Select.Root type="single" bind:value bind:open {items} {disabled} {onValueChange}>
    <!-- Named by the label and the chosen value, so the value is read out with the name. -->
    <Select.Trigger id="{id}-trigger" aria-labelledby="{id}-label {id}-value">
      {#snippet child({ props })}
        <button {...props} class="trigger">
          <span class={['value', !selected && 'placeholder']} id="{id}-value">
            {selected?.label ?? placeholder}
          </span>
          <span class="chevron"><Glyph name="chevron-down" /></span>
        </button>
      {/snippet}
    </Select.Trigger>
    <Select.Portal>
      {#if narrow.current}
        <Select.ContentStatic preventScroll aria-labelledby="{id}-label">
          {#snippet child({ props })}
            <Layer kind="sheet" {props} scrim title={label} onDismiss={() => (open = false)}>
              {@render list()}
            </Layer>
          {/snippet}
        </Select.ContentStatic>
      {:else}
        <Select.Content
          strategy="fixed"
          side="bottom"
          align="start"
          sideOffset={6}
          collisionPadding={12}
          aria-labelledby="{id}-label"
        >
          {#snippet child({ wrapperProps, props })}
            <div {...wrapperProps}>
              <Layer kind="popover" {props} width="max(var(--bits-floating-anchor-width), 12rem)">
                {@render list()}
              </Layer>
            </div>
          {/snippet}
        </Select.Content>
      {/if}
    </Select.Portal>
  </Select.Root>
</div>

<style>
  .select {
    display: grid;
    gap: var(--s-2);
    min-width: 14rem;
  }
  .label {
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
  }

  /* The trigger is a recessed well, like the fader's, so it reads as a changeable value. */
  .trigger {
    display: flex;
    align-items: center;
    gap: var(--s-3);
    min-height: var(--target);
    padding: 0 var(--s-2) 0 var(--s-4);
    border: 0;
    border-radius: var(--r-control);
    background: var(--well);
    box-shadow: inset 0 0 0 1px var(--edge);
    text-align: start;
    cursor: pointer;
    transition: box-shadow var(--dur-state) var(--ease-out);
  }
  .trigger[data-state='open'] {
    box-shadow: inset 0 0 0 1px var(--ink-3);
  }
  .trigger[data-disabled] {
    cursor: not-allowed;
    opacity: 0.4;
  }
  @media (hover: hover) and (pointer: fine) {
    .trigger:hover:not([data-disabled]) {
      box-shadow: inset 0 0 0 1px var(--ink-3);
    }
  }
  .value {
    flex: 1;
    min-width: 0;
    overflow: hidden;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
  .placeholder {
    color: var(--ink-off);
  }
  .chevron {
    display: flex;
    color: var(--ink-3);
    transition: transform var(--dur-state) var(--ease-out);
  }
  .trigger[data-state='open'] .chevron {
    transform: rotate(180deg);
  }

  .list {
    display: grid;
    gap: 2px;
    padding: var(--s-1);
  }
  @media (width < 48rem) {
    .list {
      padding: 0 var(--s-2) var(--s-3);
    }
  }
</style>
