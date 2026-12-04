<!--
  Component gallery (development only): every component in every state, for review.
  Sample data only; nothing here talks to the lamps.
-->
<script lang="ts">
  import {
    Button,
    ColorDisc,
    ConfirmDialog,
    Dialog,
    Fader,
    IconButton,
    Menu,
    Popover,
    SegmentedControl,
    Select,
    SwatchGroup,
    Switch,
    TemperatureSlider,
    TextField,
    PasswordField,
    SetupCodeField,
    StepPage,
    groupedCode,
    shortCode,
    toasts,
    motionSetting,
    setMotionSetting,
    type DiscPin,
    type MotionSetting,
    type MenuEntry,
    type SelectOption,
    type Swatch
  } from '#lib/components/ui/index.js';
  import { LampTile, type LampTileState } from '#lib/components/features/index.js';
  import { lightColor, toCss } from '#lib/light/light.js';
  import { litStyle } from '#lib/light/style.js';
  import { capitalize, colorName, whiteName } from '#lib/light/names.js';

  // ---- Lamp tiles ----
  let warm = $state<LampTileState>({
    online: true,
    on: true,
    mode: 'white',
    brightness: 73,
    kelvin: 2700,
    hue: 30,
    saturation: 80
  });
  let blue = $state<LampTileState>({
    online: true,
    on: true,
    mode: 'color',
    brightness: 46,
    kelvin: 3000,
    hue: 240,
    saturation: 75
  });
  let dark = $state<LampTileState>({
    online: true,
    on: false,
    mode: 'white',
    brightness: 30,
    kelvin: 4000,
    hue: 20,
    saturation: 90
  });
  const gone: LampTileState = {
    online: false,
    on: false,
    mode: 'white',
    brightness: 50,
    kelvin: 2700,
    hue: 0,
    saturation: 0
  };

  // ---- Switches and faders ----
  let switchOff = $state(false);
  let switchWarm = $state(true);
  let switchBlue = $state(true);
  let faderWarm = $state(73);
  let faderBlue = $state(46);
  let faderOff = $state(30);
  let strips = $state([73, 46, 30]);

  // ---- Segmented controls ----
  let mode = $state<'white' | 'color'>('white');
  let room = $state<'living' | 'bedroom' | 'all'>('living');

  // ---- Color ----
  let kelvin = $state(2700);
  let hue = $state(240);
  let saturation = $state(100);
  let lastCommit = $state('none yet');
  const pins: DiscPin[] = [
    { id: 'a', label: 'Lamp A', hue: 40, saturation: 85 },
    { id: 'c', label: 'Lamp C', hue: 150, saturation: 60, dimmed: true }
  ];
  const whites: Swatch[] = [2200, 2700, 3000, 4000, 5000, 6500].map((k) => ({
    id: `k${k}`,
    mode: 'white',
    kelvin: k
  }));
  const colors: Swatch[] = [
    [0, 100],
    [20, 100],
    [50, 100],
    [120, 100],
    [175, 100],
    [240, 100],
    [275, 90],
    [320, 70]
  ].map(([h, s]) => ({ id: `h${h}`, mode: 'color', hue: h, saturation: s }));
  // A swatch shows as pressed when it matches the current light, however that light was set.
  const selectedWhite = $derived(whites.find((s) => s.kelvin === kelvin)?.id ?? null);
  const selectedColor = $derived(
    colors.find((s) => s.hue === hue && s.saturation === saturation)?.id ?? null
  );

  function pickSwatch(swatch: Swatch): void {
    if (swatch.mode === 'white') kelvin = swatch.kelvin ?? kelvin;
    else {
      hue = swatch.hue ?? hue;
      saturation = swatch.saturation ?? saturation;
    }
  }

  const sample = (patch: Partial<LampTileState>): string =>
    litStyle({ ...warm, on: true, ...patch });

  // ---- Text and choices ----
  let lampName = $state('Lamp A');
  let lampRoom = $state('living');
  let noRoom = $state('');
  const rooms: SelectOption[] = [
    { value: 'living', label: 'Living room', hint: '2 lamps' },
    { value: 'bedroom', label: 'Bedroom', hint: '1 lamp' },
    { value: 'office', label: 'Office', hint: 'empty' },
    { value: 'hallway', label: 'Hallway', hint: 'no wiring yet', disabled: true }
  ];
  const roomName = (value: string): string =>
    rooms.find((r) => r.value === value)?.label ?? 'no room';

  // ---- Buttons ----
  let saving = $state(false);
  function save(): void {
    saving = true;
    setTimeout(() => (saving = false), 1600);
  }

  // ---- Sign-in parts ----
  let password = $state('');
  let newPassword = $state('');
  let code = $state('');
  let wrongCode = $state('4827195306');
  let stepIndex = $state(0);
  let stepBack = $state(false);
  let stepName = $state('');
  let stepBusy = $state(false);
  let stepError = $state<string | undefined>(undefined);
  function nextStep(): void {
    if (stepIndex === 0) {
      stepError = shortCode(code);
      if (stepError) return;
      stepBack = false;
      stepIndex = 1;
      return;
    }
    stepBusy = true;
    setTimeout(() => {
      stepBusy = false;
      toasts.show(`Set up as ${stepName.trim() || 'Cameron'}`);
    }, 1200);
  }
  function previousStep(): void {
    stepBack = true;
    stepIndex = 0;
  }

  // ---- Overlays and toasts ----
  const warmLight = $derived(toCss(lightColor(warm)));
  const blueLight = $derived(toCss(lightColor(blue)));
  let renameOpen = $state(false);
  let removeOpen = $state(false);
  let sleepOpen = $state(false);
  let renameDraft = $state('');
  let sleepAfter = $state<'15' | '30' | '60'>('30');
  const draftError = $derived(renameDraft.trim() === '' ? 'A lamp needs a name.' : undefined);

  function openRename(): void {
    renameDraft = lampName;
    renameOpen = true;
  }

  function saveRename(): void {
    if (draftError) return;
    const before = lampName;
    lampName = renameDraft.trim();
    renameOpen = false;
    toasts.show(`Renamed to ${lampName}`, {
      lamp: warmLight,
      action: { label: 'Undo', run: () => (lampName = before) }
    });
  }

  const lampMenu: MenuEntry[] = [
    { id: 'rename', label: 'Rename', onSelect: openRename },
    {
      id: 'move',
      label: 'Move to bedroom',
      onSelect: () => {
        const before = lampRoom;
        lampRoom = 'bedroom';
        toasts.show(`${lampName} moved to Bedroom`, {
          lamp: warmLight,
          action: { label: 'Undo', run: () => (lampRoom = before) }
        });
      }
    },
    {
      id: 'identify',
      label: 'Blink to identify',
      hint: '3 s',
      onSelect: () => toasts.show(`${lampName} is blinking`, { lamp: warmLight })
    },
    { id: 'separator', separator: true },
    { id: 'remove', label: 'Remove lamp', danger: true, onSelect: () => (removeOpen = true) }
  ];

  // The in-app Motion setting, here to try reduced motion without changing the system's.
  let motion = $state<MotionSetting>(motionSetting());
  $effect(() => setMotionSetting(motion));

  function startSleep(): void {
    sleepOpen = false;
    const label = sleepAfter === '60' ? '1 hour' : `${sleepAfter} minutes`;
    toasts.show(`Living room turns off in ${label}`, {
      detail: 'Lamps dim slowly for the last minute.'
    });
  }
</script>

{#snippet renameTrigger(props: Record<string, unknown>)}
  <Button {...props}>Rename {lampName}</Button>
{/snippet}
{#snippet sleepTrigger(props: Record<string, unknown>)}
  <Button {...props}>Sleep timer</Button>
{/snippet}
{#snippet removeTrigger(props: Record<string, unknown>)}
  <Button {...props} variant="danger">Remove {lampName}</Button>
{/snippet}

<svelte:head><title>Component gallery · Loomyn</title></svelte:head>

<main class="gallery">
  <header class="masthead">
    <p class="kicker">Development only · sample data · nothing here talks to the lamps</p>
    <h1>Component gallery</h1>
    <p class="thesis">Every Loomyn component in every state, before any screen uses it.</p>
    <div class="labeled motion">
      <span class="caption">Motion on this device</span>
      <SegmentedControl
        label="Motion"
        bind:value={motion}
        options={[
          { value: 'system', label: 'System' },
          { value: 'full', label: 'Full' },
          { value: 'reduced', label: 'Reduced' }
        ]}
      />
    </div>
  </header>

  <section class="part" aria-labelledby="g-lamp">
    <div class="part-head">
      <h2 id="g-lamp">Lamp tile</h2>
      <p>
        Composition of glyph, switch, dot-matrix value and fader. On, colored, off, and a bulb that
        doesn't answer.
      </p>
    </div>
    <div class="tiles">
      <LampTile
        name="Lamp A"
        room="Living room"
        lamp={warm}
        onToggle={(on: boolean) => (warm.on = on)}
        onBrightness={(b: number) => {
          warm.brightness = b;
          warm.on = true;
        }}
      />
      <LampTile
        name="Lamp B"
        room="Living room"
        lamp={blue}
        onToggle={(on: boolean) => (blue.on = on)}
        onBrightness={(b: number) => {
          blue.brightness = b;
          blue.on = true;
        }}
      />
      <LampTile
        name="Lamp C"
        room="Bedroom"
        lamp={dark}
        onToggle={(on: boolean) => (dark.on = on)}
        onBrightness={(b: number) => {
          dark.brightness = b;
          dark.on = true;
        }}
      />
      <LampTile name="Porch" room="Outside" lamp={gone} />
    </div>
  </section>

  <section class="part" aria-labelledby="g-switch">
    <div class="part-head">
      <h2 id="g-switch">Switch</h2>
      <p>Takes the lamp's light when on. The label never changes with state.</p>
    </div>
    <div class="row">
      <figure>
        <Switch label="Off example" bind:checked={switchOff} />
        <figcaption>Off</figcaption>
      </figure>
      <figure class="lit" style={sample({ kelvin: 2700 })}>
        <Switch label="Warm example" bind:checked={switchWarm} />
        <figcaption>On, warm</figcaption>
      </figure>
      <figure class="lit" style={sample({ mode: 'color', hue: 240, saturation: 75 })}>
        <Switch label="Blue example" bind:checked={switchBlue} />
        <figcaption>On, color</figcaption>
      </figure>
      <figure>
        <Switch label="Disabled example" checked disabled />
        <figcaption>Disabled</figcaption>
      </figure>
    </div>
  </section>

  <section class="part" aria-labelledby="g-fader">
    <div class="part-head">
      <h2 id="g-fader">Fader</h2>
      <p>
        Tap jumps, drag follows, arrows step 1, Page Up/Down step 10. Vertical on desks and tablets.
      </p>
    </div>
    <div class="stack">
      <div class="lit fader-demo" style={sample({ kelvin: 2700, brightness: faderWarm })}>
        <span class="caption num">Warm · {faderWarm}%</span>
        <Fader label="Warm example" bind:value={faderWarm} />
      </div>
      <div
        class="lit fader-demo"
        style={sample({ mode: 'color', hue: 240, saturation: 75, brightness: faderBlue })}
      >
        <span class="caption num">Color · {faderBlue}%</span>
        <Fader label="Color example" bind:value={faderBlue} />
      </div>
      <div class="lit fader-demo" style={sample({ on: false, brightness: faderOff })}>
        <span class="caption num">Lamp off (dimmed) · {faderOff}%</span>
        <Fader label="Off example" bind:value={faderOff} dimmed />
      </div>
      <div class="fader-demo">
        <span class="caption">Disabled</span>
        <Fader label="Disabled example" value={50} disabled />
      </div>
      <div class="strips">
        {#each strips as value, i (i)}
          <div
            class="strip lit"
            style={sample(
              i === 1
                ? { mode: 'color', hue: 240, saturation: 75, brightness: value }
                : { kelvin: 2700 + i * 1300, brightness: value }
            )}
          >
            <span class="caption num">{value}</span>
            <Fader label="Strip {i + 1}" orientation="vertical" bind:value={strips[i]} />
          </div>
        {/each}
      </div>
    </div>
  </section>

  <section class="part" aria-labelledby="g-segmented">
    <div class="part-head">
      <h2 id="g-segmented">Segmented control</h2>
      <p>A radio group: it sets a value. Arrow keys move the selection.</p>
    </div>
    <div class="stack">
      <div class="labeled">
        <span class="caption">Two options · {mode}</span>
        <SegmentedControl
          label="Light mode"
          bind:value={mode}
          options={[
            { value: 'white', label: 'White' },
            { value: 'color', label: 'Color' }
          ]}
        />
      </div>
      <div class="labeled">
        <span class="caption">Three options · {room}</span>
        <SegmentedControl
          label="Room"
          bind:value={room}
          options={[
            { value: 'living', label: 'Living room' },
            { value: 'bedroom', label: 'Bedroom' },
            { value: 'all', label: 'All' }
          ]}
        />
      </div>
      <div class="labeled">
        <span class="caption">Disabled</span>
        <SegmentedControl
          label="Disabled example"
          value="white"
          disabled
          options={[
            { value: 'white', label: 'White' },
            { value: 'color', label: 'Color' }
          ]}
        />
      </div>
    </div>
  </section>

  <section class="part" aria-labelledby="g-temperature">
    <div class="part-head">
      <h2 id="g-temperature">Temperature slider</h2>
      <p>Spaced in mireds so warm whites get room. Presets sit at their true positions.</p>
    </div>
    <div class="labeled wide">
      <span class="caption num">{kelvin} K · {capitalize(whiteName(kelvin))}</span>
      <TemperatureSlider bind:kelvin onKelvinCommit={(k: number) => (lastCommit = `${k} K`)} />
      <span class="caption num">Last committed: {lastCommit}</span>
    </div>
  </section>

  <section class="part" aria-labelledby="g-color">
    <div class="part-head">
      <h2 id="g-color">Color disc and swatches</h2>
      <p>
        Hue around from the top, saturation outward. The ringed marker is the lamp being edited;
        other lamps are pins. Swatches come first.
      </p>
    </div>
    <div class="color">
      <div class="labeled disc">
        <span class="caption num">
          {capitalize(colorName(hue, saturation))} · {hue}° · {saturation}%
        </span>
        <ColorDisc
          bind:hue
          bind:saturation
          {pins}
          label="Example color"
          onCommit={(h: number, s: number) => (lastCommit = `hue ${h}, saturation ${s}`)}
        />
      </div>
      <div class="stack">
        <div class="labeled">
          <span class="caption">Whites</span><SwatchGroup
            label="White presets"
            swatches={whites}
            selectedId={selectedWhite}
            onSelect={pickSwatch}
          />
        </div>
        <div class="labeled">
          <span class="caption">Colors</span><SwatchGroup
            label="Color presets"
            swatches={colors}
            selectedId={selectedColor}
            onSelect={pickSwatch}
          />
        </div>
        <div class="labeled">
          <span class="caption">Disabled</span><SwatchGroup
            label="Disabled presets"
            swatches={colors.slice(0, 4)}
            disabled
          />
        </div>
      </div>
    </div>
  </section>

  <section class="part" aria-labelledby="g-button">
    <div class="part-head">
      <h2 id="g-button">Button</h2>
      <p>
        One primary per screen, quiet for actions, plain for low emphasis, danger to confirm
        something destructive. Busy keeps the width and shows the verb.
      </p>
    </div>
    <div class="stack">
      <div class="row tight">
        <Button variant="primary">Sign in</Button>
        <Button>Rename</Button>
        <Button variant="plain">Not now</Button>
        <Button variant="danger">Remove lamp</Button>
      </div>
      <div class="row tight">
        <Button variant="primary" busy={saving} busyLabel="Saving…" onclick={save}>Save</Button>
        <Button busy={saving} busyLabel="Saving…" onclick={save}>Save</Button>
        <span class="caption">Press either: busy for a moment</span>
      </div>
      <div class="row tight">
        <Button variant="primary" disabled>Sign in</Button>
        <Button disabled>Rename</Button>
        <Button variant="plain" disabled>Not now</Button>
        <Button variant="danger" disabled>Remove lamp</Button>
      </div>
      <div class="explained">
        <Button explained>Update all</Button>
        <span class="caption">
          Every lamp is up to date. (Still focusable, so this can be read.)
        </span>
      </div>
      <div class="row tight">
        <IconButton glyph="more" label="More options" />
        <IconButton glyph="chevron-down" label="Show more" variant="quiet" />
        <IconButton glyph="more" label="Menu, an update is waiting" waiting />
        <IconButton glyph="close" label="Close" />
        <IconButton glyph="close" label="Close (disabled)" disabled />
      </div>
    </div>
  </section>

  <section class="part" aria-labelledby="g-text">
    <div class="part-head">
      <h2 id="g-text">Text field</h2>
      <p>
        A native input in the same recessed well as every other field. 16px so phones don't zoom.
      </p>
    </div>
    <div class="fields">
      <TextField label="Lamp name" bind:value={lampName} hint="Shown on tiles and in the menu." />
      <TextField label="Empty, with a placeholder" placeholder="e.g. Reading lamp" />
      <TextField label="With an error" value="" error="A lamp needs a name." />
      <TextField label="Disabled" value="Porch" disabled />
    </div>
  </section>

  <section class="part" aria-labelledby="g-sign-in">
    <div class="part-head">
      <h2 id="g-sign-in">Password and code</h2>
      <p>
        Passwords have no rules and no limit; Show reveals one. Codes from the hub's log take digits
        only, pasted with or without dashes.
      </p>
    </div>
    <div class="stack">
      <div class="fields">
        <PasswordField bind:value={password} />
        <PasswordField
          label="New password"
          autocomplete="new-password"
          bind:value={newPassword}
          hint="Any password works. Your browser can suggest one."
        />
        <PasswordField label="With an error" error="That name and password don't match." />
        <PasswordField label="Disabled" value="lights" disabled />
      </div>
      <div class="row tight codes">
        <div class="labeled">
          <SetupCodeField label="Setup code" bind:value={code} hint="In the hub's log." />
          <span class="caption">Value: {code === '' ? 'empty' : groupedCode(code)}</span>
        </div>
        <SetupCodeField label="With an error" bind:value={wrongCode} error={shortCode(wrongCode)} />
        <SetupCodeField label="Disabled" value="482719530644" disabled />
      </div>
    </div>
  </section>

  <section class="part" aria-labelledby="g-step">
    <div class="part-head">
      <h2 id="g-step">Step page</h2>
      <p>
        First run, signing in and resetting a password. One headline, one sentence, the fields, one
        primary button. Enter sends it; a new step slides in and takes focus.
      </p>
    </div>
    <div class="step-frame">
      <StepPage
        step={stepIndex === 0 ? 'code' : 'account'}
        progress="Step {stepIndex + 1} of 2"
        title={stepIndex === 0 ? 'Set up this hub' : 'Your name and a password'}
        lede={stepIndex === 0
          ? "Type the setup code from the hub's log. It proves you can reach the hub."
          : "You'll sign in with these to change lamps and rooms."}
        action={stepIndex === 0 ? 'Continue' : 'Set up'}
        busyAction="Setting up…"
        busy={stepBusy}
        back={stepIndex === 0 ? undefined : { label: 'Setup code', onclick: previousStep }}
        reverse={stepBack}
        onsubmit={nextStep}
      >
        {#if stepIndex === 0}
          <SetupCodeField label="Setup code" bind:value={code} error={stepError} />
        {:else}
          <TextField label="Name" bind:value={stepName} autocomplete="username" />
          <PasswordField label="Password" autocomplete="new-password" />
        {/if}
      </StepPage>
    </div>
  </section>

  <section class="part" aria-labelledby="g-select">
    <div class="part-head">
      <h2 id="g-select">Select</h2>
      <p>
        Floats under the field on wide screens; a sheet on phones. Arrows, Home/End and type-ahead;
        the chosen row carries a cap line, not a tick.
      </p>
    </div>
    <div class="fields">
      <div class="labeled">
        <Select label="Room" options={rooms} bind:value={lampRoom} />
        <span class="caption">Chosen: {roomName(lampRoom)}</span>
      </div>
      <Select
        label="Nothing chosen yet"
        options={rooms}
        bind:value={noRoom}
        placeholder="Choose a room"
      />
      <Select label="Disabled" options={rooms} value="living" disabled />
    </div>
  </section>

  <section class="part" aria-labelledby="g-menu">
    <div class="part-head">
      <h2 id="g-menu">Menu</h2>
      <p>
        Actions only; picking a value is a select. Opens as a sheet on phones. Each action here
        answers with a toast.
      </p>
    </div>
    <div class="row">
      <div class="menu-demo">
        <span>{lampName} · {roomName(lampRoom)}</span>
        <Menu label="{lampName} options" entries={lampMenu} />
      </div>
    </div>
  </section>

  <section class="part" aria-labelledby="g-popover">
    <div class="part-head">
      <h2 id="g-popover">Popover</h2>
      <p>A few controls next to the button that opened them. On phones it becomes a sheet.</p>
    </div>
    <div class="row">
      <Popover title="Sleep timer" bind:open={sleepOpen} trigger={sleepTrigger}>
        <div class="popover-body">
          <SegmentedControl
            label="Turn off after"
            bind:value={sleepAfter}
            options={[
              { value: '15', label: '15 min' },
              { value: '30', label: '30 min' },
              { value: '60', label: '1 hour' }
            ]}
          />
          <Button onclick={startSleep}>Start</Button>
        </div>
      </Popover>
    </div>
  </section>

  <section class="part" aria-labelledby="g-dialog">
    <div class="part-head">
      <h2 id="g-dialog">Dialog and confirm</h2>
      <p>
        Centered on wide screens, a sheet on phones (drag it down by the top). Focus moves in and
        back. A confirm doesn't close on a tap outside, and Cancel comes first.
      </p>
    </div>
    <div class="row">
      <Dialog
        title="Rename lamp"
        description="The name shows on its tile, in menus and in schedules."
        bind:open={renameOpen}
        trigger={renameTrigger}
        onOpenChange={(isOpen: boolean) => {
          if (isOpen) renameDraft = lampName;
        }}
      >
        <form
          id="rename-form"
          onsubmit={(event) => {
            event.preventDefault();
            saveRename();
          }}
        >
          <TextField label="Name" bind:value={renameDraft} error={draftError} />
        </form>
        {#snippet actions()}
          <Button variant="plain" onclick={() => (renameOpen = false)}>Cancel</Button>
          <Button type="submit" form="rename-form" disabled={draftError !== undefined}>Save</Button>
        {/snippet}
      </Dialog>
      <ConfirmDialog
        bind:open={removeOpen}
        title="Remove {lampName}?"
        description="It disappears from the dashboard and its schedules. The bulb keeps working; you can add it again later."
        confirmLabel="Remove lamp"
        danger
        trigger={removeTrigger}
        onConfirm={() =>
          toasts.show(`${lampName} removed`, { detail: 'Sample only: nothing changed.' })}
      />
    </div>
  </section>

  <section class="part" aria-labelledby="g-toast">
    <div class="part-head">
      <h2 id="g-toast">Toast</h2>
      <p>
        Bottom center. A lit square shows which lamp a message is about. Errors stay until
        dismissed; timers pause while you point at or focus a toast.
      </p>
    </div>
    <div class="row">
      <Button onclick={() => toasts.show(`${lampName} turned on`, { lamp: warmLight })}>
        Lamp status
      </Button>
      <Button
        onclick={() =>
          toasts.show('Living room set to Evening', {
            lamp: blueLight,
            action: { label: 'Undo', run: () => toasts.show('Back to how it was') }
          })}
      >
        With undo
      </Button>
      <Button
        onclick={() =>
          toasts.error("Lamp C didn't respond", {
            detail: 'It may be switched off at the wall. The hub keeps trying.'
          })}
      >
        Error
      </Button>
      <Button variant="plain" onclick={() => toasts.show('A plain message, about no lamp')}>
        Plain
      </Button>
    </div>
  </section>

  <section class="part" aria-labelledby="g-error">
    <div class="part-head">
      <h2 id="g-error">Error page</h2>
      <p>The status in unlit dots. Open any unknown address to see it.</p>
    </div>
    <p class="caption">Try <code>/dev/nowhere</code>.</p>
  </section>
</main>

<style>
  .gallery {
    max-width: 74rem;
    margin: 0 auto;
    padding: var(--s-7) clamp(var(--s-4), 5vw, var(--s-7))
      max(var(--s-8), env(safe-area-inset-bottom));
  }
  .masthead {
    padding-bottom: var(--s-7);
  }
  .kicker {
    margin: 0 0 var(--s-3);
    color: var(--ink-3);
    font-size: var(--text-caption);
  }
  h1 {
    margin: 0;
    font-size: clamp(2.25rem, 1.8rem + 2vw, 3.25rem);
    font-weight: 720;
    font-stretch: 118%;
    letter-spacing: -0.025em;
    line-height: 1;
  }
  .thesis {
    margin: var(--s-4) 0 0;
    color: var(--ink-2);
    font-size: 1.125rem;
    font-weight: 340;
  }

  .part {
    display: grid;
    grid-template-columns: 14rem minmax(0, 1fr);
    gap: var(--s-6);
    padding-block: var(--s-7);
    border-top: 1px solid var(--line);
  }
  .part-head h2 {
    margin: 0;
    font-size: 1.25rem;
    font-weight: 640;
    letter-spacing: -0.01em;
  }
  .part-head p {
    margin: var(--s-2) 0 0;
    max-width: 30ch;
    color: var(--ink-2);
    font-size: var(--text-label);
  }
  @media (max-width: 72rem) {
    .part {
      grid-template-columns: minmax(0, 1fr);
      gap: var(--s-5);
      padding-block: var(--s-6);
    }
    .part-head p {
      max-width: 52ch;
    }
  }

  .tiles {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(min(100%, 15.5rem), 1fr));
    gap: var(--s-3);
  }
  .row {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--s-6);
  }
  figure {
    display: grid;
    justify-items: start;
    gap: var(--s-2);
    margin: 0;
  }
  figcaption,
  .caption {
    color: var(--ink-3);
    font-size: var(--text-caption);
  }
  .stack {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: var(--s-5);
  }
  .labeled {
    display: grid;
    gap: var(--s-2);
    justify-items: start;
  }
  .motion {
    margin-top: var(--s-5);
  }
  .row.tight {
    gap: var(--s-3);
  }
  .row.codes {
    align-items: start;
    gap: var(--s-5);
  }
  .explained {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--s-3);
  }
  .step-frame {
    max-width: 36rem;
    border-radius: var(--r-overlay);
    background: var(--room);
    box-shadow: inset 0 0 0 1px var(--line);
  }
  .labeled.wide {
    justify-items: stretch;
    max-width: 36rem;
  }
  .fader-demo {
    display: grid;
    gap: var(--s-2);
    max-width: 30rem;
  }
  .strips {
    display: flex;
    gap: var(--s-3);
    height: 14rem;
  }
  .strip {
    display: grid;
    grid-template-rows: auto 1fr;
    justify-items: center;
    gap: var(--s-2);
  }
  .color {
    display: flex;
    flex-wrap: wrap;
    gap: var(--s-7);
    align-items: flex-start;
  }
  .disc {
    width: 220px;
  }
  .fields {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(min(100%, 15rem), 1fr));
    align-items: start;
    gap: var(--s-5);
    max-width: 52rem;
  }
  .fields > .labeled {
    justify-items: stretch;
  }
  .menu-demo {
    display: flex;
    align-items: center;
    gap: var(--s-2);
    min-width: 18rem;
    padding: var(--s-1) var(--s-1) var(--s-1) var(--s-4);
    border-radius: var(--r-control);
    background: var(--surface);
    font-size: var(--text-label);
    font-weight: 560;
  }
  .menu-demo span {
    flex: 1;
  }
  .popover-body {
    display: grid;
    justify-items: start;
    gap: var(--s-4);
  }
  code {
    padding: 1px 4px;
    border-radius: var(--r-indicator);
    background: var(--raised);
    color: var(--ink-1);
    font-size: 0.95em;
  }
</style>
