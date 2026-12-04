<!--
  Ask for a name (a new room, renaming a room or a lamp). Opens on the field with its text
  selected; Enter saves. The hub checks the name: its message ("already used") shows under the
  field and the dialog stays open.
-->
<script lang="ts">
  import { Button, Dialog, TextField } from '../ui';

  interface Props {
    open?: boolean;
    title: string;
    label?: string;
    /** The name the field starts with. */
    value?: string;
    confirmLabel?: string;
    /** Save the name; resolve to a message to show under the field, or nothing when it worked. */
    onSave: (name: string) => Promise<string | undefined>;
  }

  let {
    open = $bindable(false),
    title,
    label = 'Name',
    value = '',
    confirmLabel = 'Save',
    onSave
  }: Props = $props();

  const id = $props.id();
  let draft = $state('');
  let error = $state<string | undefined>();
  let saving = $state(false);

  // Every time it opens: start from the given name, no old error.
  $effect(() => {
    if (open) {
      draft = value;
      error = undefined;
    }
  });

  async function save(event: SubmitEvent): Promise<void> {
    event.preventDefault();
    if (saving) return;
    const name = draft.trim();
    if (name === '') {
      error = 'A name is needed.';
      return;
    }
    saving = true;
    try {
      error = await onSave(name);
      if (!error) open = false;
    } finally {
      saving = false;
    }
  }
</script>

<Dialog bind:open {title} width="26rem">
  <form id="{id}-form" onsubmit={save}>
    <TextField {label} bind:value={draft} {error} autocomplete="off" maxlength={40} />
  </form>
  {#snippet actions()}
    <Button variant="plain" onclick={() => (open = false)}>Cancel</Button>
    <Button type="submit" form="{id}-form" busy={saving} busyLabel="Saving…">{confirmLabel}</Button>
  {/snippet}
</Dialog>
