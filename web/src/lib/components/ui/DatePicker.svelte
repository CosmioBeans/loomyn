<!--
  Date picker: Bits UI date picker. Type the date into the segments,
  or open the calendar (the APG date picker dialog: arrows move by day and week, Page Up/Down by
  month, Shift + Page by year; it opens on the selected date or today). The calendar floats under
  the field on wide screens and opens as a sheet on phones.
-->
<script lang="ts">
  import { DatePicker } from 'bits-ui';
  import type { DateValue } from '@internationalized/date';
  import FieldSegment from './FieldSegment.svelte';
  import FieldWell from './FieldWell.svelte';
  import IconButton from './IconButton.svelte';
  import Layer from './Layer.svelte';
  import { locale } from './locale';
  import { narrow } from './media';

  interface Props {
    label: string;
    value?: DateValue;
    minValue?: DateValue;
    maxValue?: DateValue;
    disabled?: boolean;
    hideLabel?: boolean;
    onValueChange?: (value: DateValue | undefined) => void;
  }

  let {
    label,
    value = $bindable(),
    minValue,
    maxValue,
    disabled = false,
    hideLabel = false,
    onValueChange
  }: Props = $props();

  let open = $state(false);
  let content = $state<HTMLElement | null>(null);

  // Open on the selected day (or today), like Bits UI does, but without scrolling the page:
  // the panel is focused before it has been positioned, and a plain focus() scrolls to it.
  function focusDay(event: Event): void {
    const day = content?.querySelector<HTMLElement>('[data-bits-day][data-focused]');
    if (!day) return;
    event.preventDefault();
    day.focus({ preventScroll: true });
  }
</script>

{#snippet calendar()}
  <DatePicker.Calendar>
    {#snippet child({ props, months, weekdays })}
      <div {...props} class="calendar">
        <DatePicker.Header>
          {#snippet child({ props: headerProps })}
            <div {...headerProps} class="header">
              <DatePicker.PrevButton>
                {#snippet child({ props: prevProps })}
                  <IconButton {...prevProps} glyph="chevron-left" label="Previous month" />
                {/snippet}
              </DatePicker.PrevButton>
              <DatePicker.Heading>
                {#snippet child({ props: headingProps, headingValue })}
                  <div {...headingProps} class="heading">{headingValue}</div>
                {/snippet}
              </DatePicker.Heading>
              <DatePicker.NextButton>
                {#snippet child({ props: nextProps })}
                  <IconButton {...nextProps} glyph="chevron-right" label="Next month" />
                {/snippet}
              </DatePicker.NextButton>
            </div>
          {/snippet}
        </DatePicker.Header>
        {#each months as month (month.value.toString())}
          <DatePicker.Grid>
            {#snippet child({ props: gridProps })}
              <table {...gridProps} class="grid">
                <DatePicker.GridHead>
                  <DatePicker.GridRow>
                    {#each weekdays as day, i (i)}
                      <DatePicker.HeadCell>
                        {#snippet child({ props: headCellProps })}
                          <th {...headCellProps} class="weekday">{day}</th>
                        {/snippet}
                      </DatePicker.HeadCell>
                    {/each}
                  </DatePicker.GridRow>
                </DatePicker.GridHead>
                <DatePicker.GridBody>
                  {#each month.weeks as week, w (w)}
                    <DatePicker.GridRow>
                      {#each week as date (date.toString())}
                        <DatePicker.Cell {date} month={month.value}>
                          {#snippet child({ props: cellProps })}
                            <td {...cellProps} class="cell">
                              <DatePicker.Day>
                                {#snippet child({ props: dayProps, day })}
                                  <span {...dayProps} class="day num">{day}</span>
                                {/snippet}
                              </DatePicker.Day>
                            </td>
                          {/snippet}
                        </DatePicker.Cell>
                      {/each}
                    </DatePicker.GridRow>
                  {/each}
                </DatePicker.GridBody>
              </table>
            {/snippet}
          </DatePicker.Grid>
        {/each}
      </div>
    {/snippet}
  </DatePicker.Calendar>
{/snippet}

<DatePicker.Root
  bind:value
  bind:open
  {locale}
  {minValue}
  {maxValue}
  {disabled}
  weekdayFormat="short"
  fixedWeeks
  onValueChange={(next) => onValueChange?.(next)}
>
  <div class="field">
    <DatePicker.Label>
      {#snippet child({ props })}
        <span {...props} class={['label', hideLabel && 'sr-only']}>{label}</span>
      {/snippet}
    </DatePicker.Label>
    <DatePicker.Input>
      {#snippet child({ props, segments })}
        <FieldWell {props}>
          {#each segments as { part, value: text }, i (i)}
            <DatePicker.Segment {part}>
              {#snippet child({ props: segmentProps })}
                <FieldSegment props={segmentProps} {part}>{text}</FieldSegment>
              {/snippet}
            </DatePicker.Segment>
          {/each}
          {#snippet end()}
            <DatePicker.Trigger>
              {#snippet child({ props: triggerProps })}
                <IconButton
                  {...triggerProps}
                  glyph="calendar"
                  label="Choose {label} from a calendar"
                />
              {/snippet}
            </DatePicker.Trigger>
          {/snippet}
        </FieldWell>
      {/snippet}
    </DatePicker.Input>
  </div>
  <DatePicker.Portal>
    {#if narrow.current}
      <DatePicker.ContentStatic bind:ref={content} onOpenAutoFocus={focusDay}>
        {#snippet child({ props })}
          <Layer kind="sheet" {props} scrim title={label} onDismiss={() => (open = false)}>
            {@render calendar()}
          </Layer>
        {/snippet}
      </DatePicker.ContentStatic>
    {:else}
      <DatePicker.Content
        bind:ref={content}
        onOpenAutoFocus={focusDay}
        strategy="fixed"
        side="bottom"
        align="end"
        sideOffset={6}
        collisionPadding={12}
      >
        {#snippet child({ wrapperProps, props })}
          <div {...wrapperProps}>
            <Layer kind="popover" {props}>
              {@render calendar()}
            </Layer>
          </div>
        {/snippet}
      </DatePicker.Content>
    {/if}
  </DatePicker.Portal>
</DatePicker.Root>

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

  .calendar {
    padding: var(--s-2) var(--s-3) var(--s-3);
  }
  .header {
    display: flex;
    align-items: center;
    justify-content: space-between;
    margin-bottom: var(--s-2);
  }
  .heading {
    font-weight: 600;
  }

  .grid {
    border-collapse: collapse;
    margin: 0 auto;
  }
  .weekday {
    height: 28px;
    color: var(--ink-3);
    font-size: var(--text-caption);
    font-weight: 450;
  }
  .cell {
    padding: 1px;
  }

  .day {
    position: relative;
    display: grid;
    place-items: center;
    width: 40px;
    height: 40px;
    border-radius: var(--r-tile);
    font-size: var(--text-label);
    cursor: pointer;
    user-select: none;
    transition:
      background-color var(--dur-micro) var(--ease-out),
      color var(--dur-micro) var(--ease-out);
  }
  .day[data-outside-month] {
    color: var(--ink-3);
  }
  /* Today: a short cap line under the number. */
  .day[data-today]::after {
    content: '';
    position: absolute;
    bottom: 6px;
    width: 10px;
    height: 2px;
    border-radius: 1px;
    background: currentColor;
  }
  .day[data-selected] {
    background: var(--ink-1);
    color: var(--room-0);
    font-weight: 640;
  }
  .day[data-disabled],
  .day[data-unavailable] {
    color: var(--ink-3);
    cursor: not-allowed;
    opacity: 0.5;
  }
  .day[data-unavailable] {
    text-decoration: line-through;
  }
  @media (hover: hover) and (pointer: fine) {
    .day:hover:not([data-selected], [data-disabled], [data-unavailable]) {
      background: var(--wash);
    }
  }

  /* Phones: thumb-sized days in the sheet. */
  @media (width < 48rem) {
    .day {
      width: 44px;
      height: 44px;
      font-size: var(--text-body);
    }
  }
</style>
