<!--
  Time field: Bits UI time field. Hour, minute and AM/PM are separate
  spinbuttons: type digits (focus moves on by itself) or use the arrow keys. No scroll wheels.
  12- or 24-hour follows the browser's language unless `hourCycle` is given.
-->
<script lang="ts">
  import { TimeField } from 'bits-ui';
  import type { Time } from '@internationalized/date';
  import FieldSegment from './FieldSegment.svelte';
  import FieldWell from './FieldWell.svelte';
  import { locale } from './locale';

  interface Props {
    label: string;
    value?: Time;
    hourCycle?: 12 | 24;
    disabled?: boolean;
    hideLabel?: boolean;
    onValueChange?: (value: Time | undefined) => void;
  }

  let {
    label,
    value = $bindable(),
    hourCycle,
    disabled = false,
    hideLabel = false,
    onValueChange
  }: Props = $props();
</script>

<TimeField.Root
  bind:value
  {locale}
  {hourCycle}
  {disabled}
  granularity="minute"
  onValueChange={(next) => onValueChange?.(next as Time | undefined)}
>
  <div class="field">
    <TimeField.Label>
      {#snippet child({ props })}
        <span {...props} class={['label', hideLabel && 'sr-only']}>{label}</span>
      {/snippet}
    </TimeField.Label>
    <TimeField.Input>
      {#snippet child({ props, segments })}
        <FieldWell {props}>
          {#each segments as { part, value: text }, i (i)}
            <TimeField.Segment {part}>
              {#snippet child({ props: segmentProps })}
                <FieldSegment props={segmentProps} {part}>{text}</FieldSegment>
              {/snippet}
            </TimeField.Segment>
          {/each}
        </FieldWell>
      {/snippet}
    </TimeField.Input>
  </div>
</TimeField.Root>

<style>
  .field {
    display: grid;
    gap: var(--s-2);
    min-width: 9rem;
  }
  .label {
    color: var(--ink-2);
    font-size: var(--text-label);
    font-weight: 560;
  }
</style>
