<!--
  Dialog: Bits UI dialog (focus moves in and back, Tab stays inside,
  Escape and a tap outside close it, the page behind is inert). Centered on wide screens, a bottom
  sheet on phones. Always has a visible Close button, so dragging is never the only way out.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import { Dialog } from 'bits-ui';
  import IconButton from './IconButton.svelte';
  import Layer from './Layer.svelte';
  import Scrim from './Scrim.svelte';
  import { narrow } from './media';

  interface Props {
    open?: boolean;
    title: string;
    /** One or two sentences under the title; also the dialog's accessible description. */
    description?: string;
    /** Preferred width on wide screens (CSS length). */
    width?: string;
    /** A trigger; it must spread `props` on a button. Without one, bind `open`. */
    trigger?: Snippet<[Record<string, unknown>]>;
    children: Snippet;
    /** Buttons along the bottom, e.g. Cancel and Save. */
    actions?: Snippet;
    onOpenChange?: (open: boolean) => void;
    /** Over any other dialog that's open (the sign-in sheet, which can open over one). */
    above?: boolean;
    /** Where focus starts, when not the first field (the password, when the name is filled in). */
    initialFocus?: () => HTMLElement | null | undefined;
    /** A lamp's light falling on the dialog (see Layer). */
    lamp?: string;
    level?: number;
  }

  let {
    open = $bindable(false),
    title,
    description,
    width,
    trigger,
    children,
    actions,
    onOpenChange,
    initialFocus,
    above = false,
    lamp,
    level
  }: Props = $props();

  let content = $state<HTMLElement | null>(null);

  // Open on the first field, its text selected, instead of on Close: a dialog with a field is
  // opened to type into it. Without a field, Bits UI's default (first focusable) applies.
  function focusFirstField(event: Event): void {
    const field =
      initialFocus?.() ??
      content?.querySelector<HTMLElement>(
        'input:not([disabled]), textarea:not([disabled]), [role="spinbutton"]'
      );
    if (!field) return;
    event.preventDefault();
    field.focus();
    if (field instanceof HTMLInputElement) field.select();
  }
</script>

<Dialog.Root bind:open {onOpenChange}>
  {#if trigger}
    <Dialog.Trigger>
      {#snippet child({ props })}{@render trigger(props)}{/snippet}
    </Dialog.Trigger>
  {/if}
  <Dialog.Portal>
    <Dialog.Overlay>
      {#snippet child({ props })}<Scrim {props} {above} />{/snippet}
    </Dialog.Overlay>
    <Dialog.Content bind:ref={content} onOpenAutoFocus={focusFirstField}>
      {#snippet child({ props })}
        <Layer
          kind={narrow.current ? 'sheet' : 'dialog'}
          {props}
          {width}
          {lamp}
          {level}
          {above}
          onDismiss={() => {
            // Bits UI calls onOpenChange only for closes it makes itself; a drag isn't one.
            open = false;
            onOpenChange?.(false);
          }}
        >
          {#snippet header()}
            <div class="head">
              <Dialog.Title>
                {#snippet child({ props: titleProps })}
                  <h2 {...titleProps} class="title">{title}</h2>
                {/snippet}
              </Dialog.Title>
              <Dialog.Close>
                {#snippet child({ props: closeProps })}
                  <IconButton {...closeProps} glyph="close" label="Close" />
                {/snippet}
              </Dialog.Close>
            </div>
            {#if description}
              <Dialog.Description>
                {#snippet child({ props: descriptionProps })}
                  <p {...descriptionProps} class="description">{description}</p>
                {/snippet}
              </Dialog.Description>
            {/if}
          {/snippet}
          <div class="content">{@render children()}</div>
          {#snippet footer()}
            {#if actions}<div class="actions">{@render actions()}</div>{/if}
          {/snippet}
        </Layer>
      {/snippet}
    </Dialog.Content>
  </Dialog.Portal>
</Dialog.Root>

<style>
  .head {
    display: flex;
    align-items: flex-start;
    justify-content: space-between;
    gap: var(--s-3);
    padding: var(--s-3) var(--s-2) 0 var(--s-5);
  }
  .title {
    margin: 0;
    padding-top: 8px;
    font-size: var(--text-title);
    font-weight: 640;
    letter-spacing: -0.01em;
    line-height: 1.2;
  }
  .description {
    max-width: 52ch;
    margin: var(--s-2) 0 0;
    padding: 0 var(--s-5);
    color: var(--ink-2);
    font-size: var(--text-label);
  }
  .content {
    padding: var(--s-4) var(--s-5) var(--s-5);
  }
  .content:empty {
    display: none;
  }
  .actions {
    display: flex;
    justify-content: flex-end;
    gap: var(--s-2);
    padding: var(--s-3) var(--s-5) var(--s-5);
  }
  /* Phones: equal buttons across the sheet, in thumb reach. */
  @media (width < 48rem) {
    .actions {
      display: grid;
      grid-auto-columns: 1fr;
      grid-auto-flow: column;
      padding-inline: var(--s-4);
    }
  }
</style>
