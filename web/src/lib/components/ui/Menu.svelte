<!--
  Menu: a menu button from Bits UI (arrows, Home/End, type-ahead;
  Escape returns focus; Tab closes). Wide screens: floating under the trigger. Phones: a sheet.
  Only for actions; choosing a value is a Select or a segmented control.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import { DropdownMenu } from 'bits-ui';
  import IconButton from './IconButton.svelte';
  import Layer from './Layer.svelte';
  import ListRow from './ListRow.svelte';
  import { narrow } from './media';
  import type { MenuEntry } from './types';

  interface Props {
    /** Accessible name of the default trigger and the sheet's title, e.g. "Lamp A options". */
    label: string;
    entries: MenuEntry[];
    disabled?: boolean;
    /** A custom trigger; it must spread `props` on a button. Default: a "more" icon button. */
    trigger?: Snippet<[Record<string, unknown>]>;
  }

  let { label, entries, disabled = false, trigger }: Props = $props();

  let open = $state(false);
</script>

{#snippet list()}
  <div class="list">
    {#each entries as entry (entry.id)}
      {#if 'separator' in entry}
        <DropdownMenu.Separator>
          {#snippet child({ props })}<div {...props} class="separator"></div>{/snippet}
        </DropdownMenu.Separator>
      {:else}
        <DropdownMenu.Item
          textValue={entry.label}
          disabled={entry.disabled ?? false}
          onSelect={entry.onSelect}
        >
          {#snippet child({ props })}
            <ListRow {props} danger={entry.danger ?? false} hint={entry.hint}>
              {entry.label}
            </ListRow>
          {/snippet}
        </DropdownMenu.Item>
      {/if}
    {/each}
  </div>
{/snippet}

<DropdownMenu.Root bind:open>
  <DropdownMenu.Trigger {disabled}>
    {#snippet child({ props })}
      {#if trigger}
        {@render trigger(props)}
      {:else}
        <IconButton {...props} glyph="more" {label} />
      {/if}
    {/snippet}
  </DropdownMenu.Trigger>
  <DropdownMenu.Portal>
    {#if narrow.current}
      <DropdownMenu.ContentStatic preventScroll>
        {#snippet child({ props })}
          <Layer kind="sheet" {props} scrim title={label} onDismiss={() => (open = false)}>
            {@render list()}
          </Layer>
        {/snippet}
      </DropdownMenu.ContentStatic>
    {:else}
      <DropdownMenu.Content
        strategy="fixed"
        side="bottom"
        align="end"
        sideOffset={6}
        collisionPadding={12}
      >
        {#snippet child({ wrapperProps, props })}
          <div {...wrapperProps}>
            <Layer kind="popover" {props} width="14rem">
              {@render list()}
            </Layer>
          </div>
        {/snippet}
      </DropdownMenu.Content>
    {/if}
  </DropdownMenu.Portal>
</DropdownMenu.Root>

<style>
  .list {
    display: grid;
    gap: 2px;
    padding: var(--s-1);
  }
  .separator {
    height: 1px;
    margin: var(--s-1) var(--s-2);
    background: var(--line);
  }
  @media (width < 48rem) {
    .list {
      padding: 0 var(--s-2) var(--s-3);
    }
  }
</style>
