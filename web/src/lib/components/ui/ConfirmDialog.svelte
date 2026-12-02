<!--
  Confirm dialog: Bits UI alert dialog for anything destructive or hard to undo ("Delete the
  Evening scene?"). A tap outside does not close it; Escape and Cancel do. Cancel comes first, so
  focus lands on the safe choice. Centered on wide screens, a sheet on phones.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';
  import { AlertDialog } from 'bits-ui';
  import Button from './Button.svelte';
  import Layer from './Layer.svelte';
  import Scrim from './Scrim.svelte';
  import { narrow } from './media';

  interface Props {
    open?: boolean;
    title: string;
    /** What happens, in plain words, and whether it can be undone. */
    description: string;
    /** Names the action: "Delete scene", never "OK" or "Yes". */
    confirmLabel: string;
    cancelLabel?: string;
    /** Destructive: the confirm button uses the fault color. */
    danger?: boolean;
    trigger?: Snippet<[Record<string, unknown>]>;
    onConfirm: () => void;
  }

  let {
    open = $bindable(false),
    title,
    description,
    confirmLabel,
    cancelLabel = 'Cancel',
    danger = false,
    trigger,
    onConfirm
  }: Props = $props();

  let content = $state<HTMLElement | null>(null);

  function confirm(): void {
    onConfirm();
    open = false;
  }

  // Start on Cancel, the safe choice (Bits UI would focus the dialog box itself).
  function focusCancel(event: Event): void {
    const cancel = content?.querySelector<HTMLElement>('[data-alert-dialog-cancel]');
    if (!cancel) return;
    event.preventDefault();
    cancel.focus();
  }
</script>

<AlertDialog.Root bind:open>
  {#if trigger}
    <AlertDialog.Trigger>
      {#snippet child({ props })}{@render trigger(props)}{/snippet}
    </AlertDialog.Trigger>
  {/if}
  <AlertDialog.Portal>
    <AlertDialog.Overlay>
      {#snippet child({ props })}<Scrim {props} />{/snippet}
    </AlertDialog.Overlay>
    <AlertDialog.Content bind:ref={content} onOpenAutoFocus={focusCancel}>
      {#snippet child({ props })}
        <Layer
          kind={narrow.current ? 'sheet' : 'dialog'}
          {props}
          width="26rem"
          onDismiss={() => (open = false)}
        >
          {#snippet header()}
            <AlertDialog.Title>
              {#snippet child({ props: titleProps })}
                <h2 {...titleProps} class="title">{title}</h2>
              {/snippet}
            </AlertDialog.Title>
            <AlertDialog.Description>
              {#snippet child({ props: descriptionProps })}
                <p {...descriptionProps} class="description">{description}</p>
              {/snippet}
            </AlertDialog.Description>
          {/snippet}
          {#snippet footer()}
            <div class="actions">
              <AlertDialog.Cancel>
                {#snippet child({ props: cancelProps })}
                  <Button {...cancelProps} variant="plain">{cancelLabel}</Button>
                {/snippet}
              </AlertDialog.Cancel>
              <AlertDialog.Action onclick={confirm}>
                {#snippet child({ props: actionProps })}
                  <Button {...actionProps} variant={danger ? 'danger' : 'quiet'}>
                    {confirmLabel}
                  </Button>
                {/snippet}
              </AlertDialog.Action>
            </div>
          {/snippet}
        </Layer>
      {/snippet}
    </AlertDialog.Content>
  </AlertDialog.Portal>
</AlertDialog.Root>

<style>
  .title {
    margin: 0;
    padding: var(--s-5) var(--s-5) 0;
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
  }
  .actions {
    display: flex;
    justify-content: flex-end;
    gap: var(--s-2);
    padding: var(--s-5);
  }
  @media (width < 48rem) {
    .title {
      padding-top: var(--s-2);
    }
    .actions {
      display: grid;
      grid-auto-columns: 1fr;
      grid-auto-flow: column;
      padding-inline: var(--s-4);
    }
  }
</style>
