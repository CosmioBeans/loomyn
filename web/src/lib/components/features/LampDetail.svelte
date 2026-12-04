<!--
  Everything about one lamp's light: the dot-matrix level with
  the power switch, a full-width fader, then white or color. White: the temperature slider over
  the lamp's own range. Color: swatches first, then the disc, where the other lit color lamps are
  pins. Every control changes the lamp live; the container (sheet, dialog or pane) adds the title.
  A room's detail is this too, with the room's lamps as one light (room.ts, `roomLight`).
-->
<script lang="ts">
  import {
    ColorDisc,
    Fader,
    SegmentedControl,
    SwatchGroup,
    Switch,
    TemperatureSlider,
    type DiscPin,
    type Swatch
  } from '../ui';
  import { displayColor, toCss } from '../../light/light';
  import { brightnessText, litStyle } from '../../light/style';
  import type { BulbCommand, LampView } from '../../hub/types';
  import { COLOR_PRESETS, WHITE_PRESETS } from './presets';
  import { tileState } from './lamp';

  interface Props {
    lamp: LampView;
    /** Every other lamp, for the pins on the color disc. */
    others?: LampView[];
    /** A change to the lamp, live while dragging. */
    onChange: (command: BulbCommand) => void;
    /** What to say when it doesn't answer (a room says it of its lamps). */
    offlineMessage?: string;
    /** The name of the list of pins under the disc. */
    pinsLabel?: string;
  }

  let {
    lamp,
    others = [],
    onChange,
    offlineMessage,
    pinsLabel = 'Other lamps on the disc'
  }: Props = $props();

  const offline = $derived(
    offlineMessage ??
      `${lamp.name} isn't answering. It may be switched off at the wall; the hub keeps trying.`
  );

  const s = $derived(lamp.state);
  const light = $derived(tileState(lamp));
  const lit = $derived(s.online && s.power);
  const mode = $derived<'white' | 'color'>(s.mode === 'color' ? 'color' : 'white');
  const canColor = $derived(lamp.capabilities.color);

  const pins: DiscPin[] = $derived(
    others
      .filter((o) => o.id !== lamp.id && o.state.online && o.state.mode === 'color')
      .map((o) => ({
        id: o.id,
        label: o.name,
        hue: o.state.hue,
        saturation: o.state.saturation,
        dimmed: !o.state.power
      }))
  );
  const selectedPreset = $derived(
    COLOR_PRESETS.find((p) => p.hue === s.hue && p.saturation === s.saturation)?.id ?? null
  );

  function setMode(next: 'white' | 'color'): void {
    if (next === 'color')
      onChange({ hue: s.hue, saturation: s.saturation < 10 ? 100 : s.saturation });
    else onChange({ colorTempK: s.colorTempK });
  }

  function pickPreset(swatch: Swatch): void {
    onChange({ power: true, hue: swatch.hue ?? 0, saturation: swatch.saturation ?? 100 });
  }
</script>

<div class="detail lit" class:on={lit} style={litStyle(light)}>
  <div class="top">
    <div class="level" aria-hidden="true">
      {#if !s.online}––{:else if s.power}{Math.round(s.brightness)}<small>%</small>{:else}off{/if}
    </div>
    <Switch
      label="{lamp.name} power"
      checked={s.power}
      disabled={!s.online}
      onCheckedChange={(on: boolean) => onChange({ power: on })}
    />
  </div>

  <Fader
    label="{lamp.name} brightness"
    value={s.brightness}
    dimmed={!lit}
    disabled={!s.online}
    valueText={() => brightnessText(light)}
    onValueChange={(brightness: number) => onChange({ power: true, brightness })}
    onValueCommit={(brightness: number) => onChange({ power: true, brightness })}
  />

  {#if !s.online}
    <p class="offline">{offline}</p>
  {:else}
    {#if canColor}
      <SegmentedControl
        label="{lamp.name} light"
        value={mode}
        options={[
          { value: 'white', label: 'White' },
          { value: 'color', label: 'Color' }
        ]}
        onValueChange={setMode}
      />
    {/if}

    {#if mode === 'white'}
      <section class="part" aria-label="White temperature">
        <TemperatureSlider
          label="{lamp.name} white temperature"
          kelvin={s.colorTempK}
          min={lamp.capabilities.minColorTempK}
          max={lamp.capabilities.maxColorTempK}
          presets={WHITE_PRESETS}
          onKelvinChange={(colorTempK: number) => onChange({ power: true, colorTempK })}
        />
      </section>
    {:else}
      <section class="part color" aria-label="Color">
        <SwatchGroup
          label="Color presets"
          swatches={COLOR_PRESETS}
          selectedId={selectedPreset}
          onSelect={pickPreset}
        />
        <div class="disc">
          <ColorDisc
            label="{lamp.name} color"
            hue={s.hue}
            saturation={s.saturation}
            {pins}
            onChange={(hue: number, saturation: number) =>
              onChange({ power: true, hue, saturation })}
          />
          {#if pins.length > 0}
            <ul class="legend" aria-label={pinsLabel}>
              {#each pins as pin (pin.id)}
                <li class:dimmed={pin.dimmed}>
                  <span
                    class="key"
                    style:background={toCss(
                      displayColor({
                        mode: 'color',
                        kelvin: 2700,
                        hue: pin.hue,
                        saturation: pin.saturation
                      })
                    )}
                    aria-hidden="true"
                  ></span>{pin.label}
                </li>
              {/each}
            </ul>
          {/if}
        </div>
      </section>
    {/if}
  {/if}
</div>

<style>
  /* The lamp's light falls on the panel around this (Layer's `lamp`, or the desktop pane), not on
     an extra layer here: a layer reaching past these edges would overlap the title and scroll. */
  .detail {
    display: grid;
    gap: var(--s-5);
    padding: var(--s-2) 0 var(--s-2);
  }
  .top {
    display: flex;
    align-items: flex-end;
    justify-content: space-between;
    gap: var(--s-4);
  }
  .level {
    color: var(--ink-3);
    font-family: var(--font-dot);
    font-size: clamp(4rem, 3rem + 6vw, 5.5rem);
    font-variation-settings:
      'ROND' 100,
      'wght' var(--dot-wght, 100);
    line-height: 0.8;
    letter-spacing: -0.02em;
    transition:
      font-variation-settings var(--dur-state) var(--ease-out),
      color var(--dur-state) var(--ease-out);
  }
  .on .level {
    color: var(--ink-1);
  }
  .level small {
    margin-left: 0.1em;
    font-family: var(--font-ui);
    font-size: 0.28em;
    font-weight: 560;
    letter-spacing: 0;
    vertical-align: 1em;
    opacity: 0.7;
  }

  .offline {
    margin: 0;
    color: var(--fault);
    font-size: var(--text-label);
  }

  .part {
    display: grid;
    gap: var(--s-4);
  }
  .disc {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-start;
    gap: var(--s-5);
  }
  .legend {
    display: grid;
    gap: var(--s-1);
    margin: 0;
    padding: 0;
    color: var(--ink-2);
    font-size: var(--text-caption);
    list-style: none;
  }
  .legend li {
    display: flex;
    align-items: center;
    gap: var(--s-2);
  }
  .legend .key {
    width: 8px;
    height: 8px;
    border-radius: var(--r-indicator);
  }
  .legend .dimmed {
    color: var(--ink-3);
  }
  .legend .dimmed .key {
    opacity: 0.45;
  }
</style>
