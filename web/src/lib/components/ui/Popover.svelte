<!--
  Popover: a small panel of controls opened from a button, e.g. a
  sleep timer. Wide screens: Bits UI popover floating next to the trigger (light dismiss, Escape,
  focus returns). Phones: the same content in a bottom sheet (the Dialog component).
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import { Popover } from 'bits-ui';
  import Dialog from './Dialog.svelte';
  import Layer from './Layer.svelte';
  import { narrow } from './media';

  interface Props {
    title: string;
    open?: boolean;
    /** Preferred width (CSS length). */
    width?: string;
    /** The trigger; it must spread `props` on a button. */
    trigger: Snippet<[Record<string, unknown>]>;
    children: Snippet;
  }

  let { title, open = $bindable(false), width = '18rem', trigger, children }: Props = $props();
</script>

{#if narrow.current}
  <Dialog bind:open {title} {trigger}>
    {@render children()}
  </Dialog>
{:else}
  <Popover.Root bind:open>
    <Popover.Trigger>
      {#snippet child({ props })}{@render trigger(props)}{/snippet}
    </Popover.Trigger>
    <Popover.Portal>
      <Popover.Content
        strategy="fixed"
        side="bottom"
        align="start"
        sideOffset={8}
        collisionPadding={12}
        aria-label={title}
      >
        {#snippet child({ wrapperProps, props })}
          <div {...wrapperProps}>
            <Layer kind="popover" {props} {width} {title}>
              <div class="content">{@render children()}</div>
            </Layer>
          </div>
        {/snippet}
      </Popover.Content>
    </Popover.Portal>
  </Popover.Root>
{/if}

<style>
  .content {
    padding: var(--s-1) var(--s-4) var(--s-4);
  }
</style>
