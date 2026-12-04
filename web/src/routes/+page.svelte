<!--
  Home: every room with its lamps, live from the hub.
    Phone and tablet: one column (tiles in a grid when there's room); "All off" in a dock at the
    bottom, in thumb reach.
    Desktop: a rail with the house's light, the rooms and "All off"; rooms in the middle; a lamp's
    detail in a pane on the right when one is open.
  A lamp's detail opens from its name. It is a history entry (shallow routing), so Back closes it:
  a sheet on phones, a centered dialog on tablets, the pane on desktop.
  On first load the lamps light up one after another (the --stagger token).
  Edit (next to the wordmark) switches the rooms to editing: add, rename, sort and delete rooms;
  rename, sort and move lamps; blink a lamp to find which bulb it is. Changes save as they're made.
  Editing needs someone signed in: Edit asks first. The person's name opens Sign out.
  A hub with no account yet sends people to set it up; one that keeps the lamps behind a sign-in
  sends them to sign in.
-->
<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { flip } from 'svelte/animate';
  import { fade } from 'svelte/transition';
  import { SvelteSet } from 'svelte/reactivity';
  import { goto, pushState, replaceState } from '$app/navigation';
  import { resolve } from '$app/paths';
  import { page } from '$app/state';
  import {
    LampDetail,
    LightStrip,
    NameDialog,
    RoomEditor,
    RoomSection,
    lampsApart,
    onSummary,
    roomLight,
    tileState
  } from '#lib/components/features/index.js';
  import {
    Button,
    ConfirmDialog,
    desktop,
    Dialog,
    IconButton,
    Menu,
    movementMs,
    reducedMotion,
    toasts,
    tokenMs,
    type SelectOption
  } from '#lib/components/ui/index.js';
  import {
    api,
    hub,
    moved,
    session,
    swapped,
    type BulbCommand,
    type LampView,
    type Room
  } from '#lib/hub/index.js';
  import { lightColor, perceivedLevel, toCss } from '#lib/light/light.js';
  import { describeLight, litStyle } from '#lib/light/style.js';

  const house = hub.state;

  $effect(() => hub.connect());

  // ---- Who's signed in ----
  $effect(() => {
    session.load().catch(() => {
      // The hub isn't answering; the connection line says so.
    });
  });
  // No account yet: set the hub up. Lamps behind a sign-in, and nobody signed in: sign in. (Not
  // while the sign-in sheet is open over the screen.)
  $effect(() => {
    if (session.info?.setupNeeded) void goto(resolve('/setup'), { replaceState: true });
    else if (session.locked && !session.asking)
      void goto(resolve('/sign-in'), { replaceState: true });
  });

  async function signOut(): Promise<void> {
    try {
      await session.signOut();
      setEditing(false);
      toasts.show('Signed out');
    } catch {
      toasts.error("Couldn't sign out", { detail: 'The hub may be unreachable. Try again.' });
    }
  }

  // ---- A lamp's or a room's detail ----
  const openId = $derived(page.state.lamp ?? null);
  const openLamp = $derived(openId ? house.allLamps.find((l) => l.id === openId) : undefined);
  const openRoomId = $derived(page.state.room ?? null);
  const openGroup = $derived(
    openRoomId ? house.groups.find((g) => g.room?.id === openRoomId) : undefined
  );

  /** What the pane, dialog or sheet shows: one lamp, or a room's lamps as one light. */
  interface DetailSubject {
    view: LampView;
    subtitle: string;
    others: LampView[];
    change: (command: BulbCommand) => void;
    offlineMessage?: string;
    pinsLabel?: string;
  }
  const detail = $derived.by((): DetailSubject | undefined => {
    if (openLamp) {
      const id = openLamp.id;
      return {
        view: openLamp,
        subtitle: subtitle(openLamp),
        others: house.allLamps,
        change: (command) => hub.change(id, command)
      };
    }
    const room = openGroup?.room;
    if (!openGroup || !room) return undefined;
    const view = roomLight(room, openGroup.lamps);
    const apart = lampsApart(openGroup.lamps, view);
    return {
      view,
      subtitle: roomSubtitle(openGroup.lamps, view, apart.length > 0),
      others: apart,
      change: (command) => hub.changeRoom(room.id, command),
      offlineMessage: `None of the lamps in ${room.name} are answering. They may be switched off at the wall; the hub keeps trying.`,
      pinsLabel: 'Lamps showing another color'
    };
  });
  const openLight = $derived(detail ? tileState(detail.view) : undefined);

  // The desktop pane isn't modal, so focus is moved by hand: into the pane's heading when a lamp
  // opens, back to the lamp's name when it closes. (Dialogs and sheets do this themselves.)
  let paneTitle = $state<HTMLElement | null>(null);
  let opener: HTMLElement | null = null;

  function openDetail(lampId: string): void {
    if (openId === lampId) return;
    show({ lamp: lampId });
  }

  function openRoomDetail(roomId: string): void {
    if (openRoomId === roomId) return;
    show({ room: roomId });
  }

  function show(state: App.PageState): void {
    if (document.activeElement instanceof HTMLElement) opener = document.activeElement;
    // Switching what's open replaces the entry rather than stacking it, so one Back always closes.
    if (page.state.lamp || page.state.room) void replaceState('', state);
    else void pushState('', state);
  }

  function closeDetail(): void {
    if (!page.state.lamp && !page.state.room) return;
    const returnTo = desktop.current ? opener : null;
    history.back();
    returnTo?.focus({ preventScroll: true });
  }

  $effect(() => {
    if ((openId || openRoomId) && desktop.current) paneTitle?.focus({ preventScroll: true });
  });

  function subtitle(lamp: LampView): string {
    const room = house.layout?.rooms.find((r) => r.id === lamp.roomId)?.name ?? 'Not in a room';
    const light = !lamp.state.online
      ? 'not answering'
      : lamp.state.power
        ? describeLight(tileState(lamp))
        : 'off';
    return `${room} · ${light}`;
  }

  function roomSubtitle(lamps: LampView[], light: LampView, mixed: boolean): string {
    const answering = lamps.filter((l) => l.state.online);
    const on = answering.filter((l) => l.state.power);
    const summary = onSummary(lamps.length, answering.length, on.length);
    if (on.length === 0) return summary;
    return `${summary} · ${mixed ? 'mixed' : describeLight(tileState(light))}`;
  }

  // ---- The entrance: lamps light up in sequence the first time they arrive ----
  let lit = $state(0);
  let entranceDone = $state(false);
  let started = false;
  let timers: ReturnType<typeof setTimeout>[] = [];
  // Starts once, when the lamps first arrive. (This effect re-runs on every lamp update, so it
  // must not own the timers' cleanup: that would cancel the entrance.)
  $effect(() => {
    const total = house.allLamps.length;
    if (started || total === 0) return;
    started = true;
    const step = untrack(() => tokenMs('--stagger', 30));
    timers = Array.from({ length: total }, (_, i) =>
      setTimeout(() => (lit = i + 1), 160 + i * step)
    );
    timers.push(setTimeout(() => (entranceDone = true), 160 + total * step));
  });
  $effect(() => () => timers.forEach(clearTimeout)); // only when the page goes away
  const order = $derived(house.allLamps.map((l) => l.id));
  const revealed = (lampId: string): boolean => entranceDone || order.indexOf(lampId) < lit;

  // ---- The house as a whole ----
  const total = $derived(house.allLamps.length);
  const onLamps = $derived(
    house.allLamps.filter((l) => l.state.online && l.state.power && revealed(l.id))
  );
  // A lamp that doesn't answer may well be lit, so it's counted apart, never as off.
  const silentLamps = $derived(house.allLamps.filter((l) => !l.state.online).length);
  const heroLine = $derived(
    silentLamps === 0
      ? `of ${total} ${total === 1 ? 'lamp' : 'lamps'} on`
      : `${onLamps.length === 1 ? 'lamp' : 'lamps'} on · ${silentLamps} not answering`
  );
  // The hero's dots grow with the average brightness of what's on, like a lamp tile's.
  const heroWeight = $derived(
    onLamps.length === 0
      ? 100
      : Math.round(
          100 + (onLamps.reduce((sum, l) => sum + l.state.brightness, 0) / onLamps.length) * 8
        )
  );
  const anyOn = $derived(house.lampsOn > 0);
  const allLabel = $derived(anyOn ? 'All off' : 'All on');

  const setAll = (): Promise<void> => hub.setAllPower(!anyOn);

  // ---- Editing: rooms and lamps ----
  let editing = $state(false);
  // Set on the first switch between viewing and editing: from then on, what appears fades in.
  let switched = $state(false);
  const blinking = new SvelteSet<string>();

  const rooms = $derived(house.layout?.rooms ?? []);
  const roomOptions: SelectOption[] = $derived(rooms.map((r) => ({ value: r.id, label: r.name })));
  const flipMs = (): number => movementMs();

  function setEditing(on: boolean): void {
    if (on) closeDetail();
    editing = on;
    switched = true;
  }

  /** Edit asks for a sign-in first, over the screen. */
  async function startEditing(): Promise<void> {
    if (!session.signedIn && !(await session.requestSignIn('Sign in to edit rooms and lamps.')))
      return;
    setEditing(true);
  }

  // Signed out while editing (the sheet closed without signing in): back to the lamps.
  $effect(() => {
    if (editing && session.info && !session.signedIn && !session.asking) setEditing(false);
  });

  // One name dialog for every "name this" question; what it saves depends on who asked.
  interface NameQuestion {
    title: string;
    label: string;
    value: string;
    confirmLabel: string;
    save: (name: string) => Promise<string | undefined>;
  }
  let question = $state<NameQuestion | null>(null);
  let naming = $state(false);
  function askName(q: NameQuestion): void {
    question = q;
    naming = true;
  }

  function addRoom(): void {
    askName({
      title: 'Add a room',
      label: 'Room name',
      value: '',
      confirmLabel: 'Add room',
      save: async (name) => {
        let added: Room | undefined;
        const problem = await hub.editLayout(async () => (added = await api.addRoom(name)), 'name');
        if (!problem && added) void reveal(`room-${added.id}`);
        return problem;
      }
    });
  }

  function renameRoom(room: Room): void {
    askName({
      title: `Rename ${room.name}`,
      label: 'Room name',
      value: room.name,
      confirmLabel: 'Rename',
      save: (name) => hub.editLayout(() => api.renameRoom(room.id, name), 'name')
    });
  }

  function orderRoom(roomId: string, by: -1 | 1): void {
    const ids = rooms.map((r) => r.id);
    void hub.editLayout(() => api.orderRooms(moved(ids, ids.indexOf(roomId), by)));
  }

  let editTitle = $state<HTMLElement | null>(null);
  let doomed = $state<Room | null>(null);
  let confirming = $state(false);
  function askDeleteRoom(room: Room): void {
    doomed = room;
    confirming = true;
  }
  const doomedSummary = $derived.by(() => {
    if (!doomed) return '';
    const id = doomed.id;
    const lampCount = house.layout?.lamps.filter((l) => l.roomId === id).length ?? 0;
    const sceneCount = house.layout?.scenes.filter((s) => s.roomId === id).length ?? 0;
    const lamps =
      lampCount === 0
        ? ''
        : lampCount === 1
          ? 'Its lamp moves to "Not in a room". '
          : `Its ${lampCount} lamps move to "Not in a room". `;
    const scenes =
      sceneCount === 0
        ? ''
        : sceneCount === 1
          ? 'Its scene is deleted too. '
          : `Its ${sceneCount} scenes are deleted too. `;
    return `${lamps}${scenes}This can't be undone.`;
  });

  function renameLamp(lampId: string): void {
    const name = house.layout?.lamps.find((l) => l.id === lampId)?.name ?? '';
    askName({
      title: `Rename ${name}`,
      label: 'Lamp name',
      value: name,
      confirmLabel: 'Rename',
      save: (next) => hub.editLayout(() => api.renameLamp(lampId, next), 'name')
    });
  }

  async function moveLamp(lampId: string, roomId: string | null): Promise<void> {
    const problem = await hub.editLayout(() => api.moveLamp(lampId, roomId));
    // The row is rebuilt in its new room: keep focus on its room picker there.
    if (!problem) {
      const row = `li[data-lamp="${CSS.escape(lampId)}"]:not([inert])`;
      void reveal(null, `${row} [data-select-trigger]`);
    }
  }

  function orderLamp(lampId: string, by: -1 | 1): void {
    // Lamps are sorted as one list; within a room, a lamp swaps with its neighbor in that room.
    const group = house.groups.find((g) => g.lamps.some((l) => l.id === lampId));
    const lamps = group?.lamps ?? [];
    const neighbor = lamps[lamps.findIndex((l) => l.id === lampId) + by];
    if (!neighbor || !house.layout) return;
    const ids = house.layout.lamps.map((l) => l.id);
    void hub.editLayout(() => api.orderLamps(swapped(ids, lampId, neighbor.id)));
  }

  async function identify(lampId: string): Promise<void> {
    if (blinking.has(lampId)) return;
    blinking.add(lampId);
    try {
      await hub.identify(lampId);
    } finally {
      blinking.delete(lampId);
    }
  }

  /** Once the page has caught up: bring an element into view, or put focus on a control. */
  async function reveal(elementId: string | null, focusSelector?: string): Promise<void> {
    await tick();
    if (focusSelector) {
      document.querySelector<HTMLElement>(focusSelector)?.focus();
      return;
    }
    const still = reducedMotion();
    document
      .getElementById(elementId ?? '')
      ?.scrollIntoView({ block: 'nearest', behavior: still ? 'auto' : 'smooth' });
  }
</script>

<svelte:head><title>{detail ? `${detail.view.name} · ` : ''}Home · Loomyn</title></svelte:head>

<svelte:window
  onkeydown={(event: KeyboardEvent) => {
    if (event.key === 'Escape' && detail && desktop.current) closeDetail();
  }}
/>

<div class="app" class:with-pane={detail && desktop.current}>
  <aside class="rail">
    <div class="brand">
      <span class="wordmark">Loomyn</span>
      <div class="brand-actions">
        {#if house.ready && total > 0}
          <Button
            variant="plain"
            onclick={() => (editing ? setEditing(false) : void startEditing())}
          >
            {editing ? 'Done' : 'Edit'}
          </Button>
        {/if}
        {#if session.signedIn && session.name}
          <Menu
            label="Signed in as {session.name}"
            entries={[{ id: 'sign-out', label: 'Sign out', onSelect: () => void signOut() }]}
          >
            {#snippet trigger(props)}
              <Button {...props} variant="plain" class="account">{session.name}</Button>
            {/snippet}
          </Menu>
        {/if}
      </div>
    </div>

    {#if house.ready}
      <!-- Live only once the entrance is over, so lamps lighting up one by one aren't announced. -->
      <div class="house" aria-live={entranceDone ? 'polite' : undefined}>
        <span class="count num" class:none={onLamps.length === 0} style:--dot-wght={heroWeight}>
          {onLamps.length}
        </span>
        <span class="of">{heroLine}</span>
      </div>
    {/if}

    {#if house.groups.length > 0}
      <nav class="rooms-nav" aria-label="Rooms">
        {#each house.groups as group (group.room?.id ?? 'no-room')}
          {@const states = group.lamps.map((l) => tileState(l, revealed(l.id)))}
          {@const heard = states.filter((s) => s.online)}
          {@const litCount = heard.filter((s) => s.on).length}
          <a href="#room-{group.room?.id ?? 'no-room'}" class="room-link">
            <span class="room-name">{group.room?.name ?? 'Not in a room'}</span>
            <!-- Out of the lamps that answer, like the room's own line; the words for screen readers. -->
            <span class="room-count num" aria-hidden="true">
              {heard.length === 0 ? '––' : `${litCount}/${heard.length}`}
            </span>
            <span class="sr-only">{onSummary(states.length, heard.length, litCount)}</span>
            <LightStrip lamps={states} />
          </a>
        {/each}
      </nav>
      <div class="rail-action">
        <Button onclick={setAll} disabled={total === 0}>{allLabel}</Button>
      </div>
    {/if}
  </aside>

  <main class="rooms" class:switched>
    {#if !house.ready}
      <p class="waiting">
        {house.connection === 'offline'
          ? "The hub isn't answering. The dashboard keeps trying."
          : 'Connecting to the hub…'}
      </p>
    {:else if house.groups.length === 0}
      <p class="waiting">No lamps yet. Lamps appear here as soon as the hub knows a bulb.</p>
    {:else if editing}
      <header class="edit-head">
        <div>
          <h1 tabindex="-1" bind:this={editTitle}>Rooms and lamps</h1>
          <p>
            Name and sort your rooms and lamps, and move lamps between rooms. Not sure which bulb is
            which? Blink it. Changes save as you make them.
          </p>
        </div>
        <div class="edit-actions">
          <Button onclick={addRoom}>Add room</Button>
          <!-- Phones have Done in the dock, in thumb reach. -->
          <span class="wide-only">
            <Button variant="plain" onclick={() => setEditing(false)}>Done</Button>
          </span>
        </div>
      </header>
      {#each house.groups as group (group.room?.id ?? 'no-room')}
        {@const index = group.room ? rooms.findIndex((r) => r.id === group.room?.id) : -1}
        <div
          class="edit-room"
          animate:flip={{ duration: flipMs() }}
          out:fade={{ duration: tokenMs('--dur-state', 160) }}
        >
          <RoomEditor
            {group}
            rooms={roomOptions}
            first={index === 0}
            last={index === rooms.length - 1}
            {blinking}
            onRename={() => group.room && renameRoom(group.room)}
            onOrder={(by: -1 | 1) => group.room && orderRoom(group.room.id, by)}
            onDelete={() => group.room && askDeleteRoom(group.room)}
            onIdentify={identify}
            onMoveLamp={moveLamp}
            onRenameLamp={renameLamp}
            onOrderLamp={orderLamp}
          />
        </div>
      {/each}
    {:else}
      {#if rooms.length === 0}
        <div class="setup">
          <div>
            <h2>Your lamps aren't in rooms yet</h2>
            <p>Put them in rooms to switch a whole room at once, and to save scenes for it.</p>
          </div>
          <Button onclick={() => setEditing(true)}>Set up rooms</Button>
        </div>
      {/if}
      {#each house.groups as group (group.room?.id ?? 'no-room')}
        {@const room = group.room}
        <RoomSection
          {group}
          {revealed}
          onRoomPower={(on: boolean) => hub.setRoomPower(group.room?.id ?? null, on)}
          onLampPower={(lampId: string, on: boolean) => hub.change(lampId, { power: on })}
          onBrightness={(lampId: string, brightness: number) =>
            hub.change(lampId, { power: true, brightness })}
          onOpen={openDetail}
          {openId}
          onOpenRoom={room ? () => openRoomDetail(room.id) : undefined}
          roomOpen={room !== null && openRoomId === room.id}
        />
      {/each}
    {/if}
  </main>

  {#if detail && desktop.current}
    <aside
      class="pane lit"
      style={openLight ? litStyle(openLight) : undefined}
      aria-labelledby="pane-title"
    >
      <header class="pane-head">
        <div>
          <h2 id="pane-title" tabindex="-1" bind:this={paneTitle}>{detail.view.name}</h2>
          <p class="pane-sub">{detail.subtitle}</p>
        </div>
        <IconButton glyph="close" label="Close {detail.view.name}" onclick={closeDetail} />
      </header>
      <LampDetail
        lamp={detail.view}
        others={detail.others}
        onChange={detail.change}
        offlineMessage={detail.offlineMessage}
        pinsLabel={detail.pinsLabel}
      />
    </aside>
  {/if}

  {#if !desktop.current}
    <Dialog
      open={detail !== undefined}
      title={detail?.view.name ?? ''}
      description={detail?.subtitle}
      width="30rem"
      lamp={openLight ? toCss(lightColor(openLight)) : undefined}
      level={openLight ? perceivedLevel(openLight) : 0}
      onOpenChange={(isOpen: boolean) => {
        if (!isOpen) closeDetail();
      }}
    >
      {#if detail}
        <LampDetail
          lamp={detail.view}
          others={detail.others}
          onChange={detail.change}
          offlineMessage={detail.offlineMessage}
          pinsLabel={detail.pinsLabel}
        />
      {/if}
    </Dialog>
  {/if}

  {#if total > 0}
    <div class="dock">
      {#if editing}
        <span class="dock-label">Editing rooms and lamps</span>
        <Button onclick={() => setEditing(false)}>Done</Button>
      {:else}
        <span class="dock-label">Every lamp</span>
        <Button onclick={setAll}>{allLabel}</Button>
      {/if}
    </div>
  {/if}
</div>

{#if question}
  <NameDialog
    bind:open={naming}
    title={question.title}
    label={question.label}
    value={question.value}
    confirmLabel={question.confirmLabel}
    onSave={question.save}
  />
{/if}

<ConfirmDialog
  bind:open={confirming}
  title={doomed ? `Delete ${doomed.name}?` : ''}
  description={doomedSummary}
  confirmLabel="Delete room"
  danger
  onConfirm={() => {
    const room = doomed;
    if (!room) return;
    // The menu that asked goes with the room, so focus moves to the editor's heading.
    void hub.editLayout(() => api.deleteRoom(room.id)).then(() => editTitle?.focus());
  }}
/>

<style>
  /* ---- Phone first: one column, the dock at the bottom ---- */
  .app {
    --dock-height: 68px;
    min-height: 100dvh;
    /* Nothing pokes out sideways, even mid-animation (the pane slides in from the right edge).
       clip, not hidden: it makes no scroll container, so the sticky rail and pane still work. */
    overflow-x: clip;
    padding: max(var(--s-4), env(safe-area-inset-top)) clamp(var(--s-4), 5vw, var(--s-6))
      calc(var(--dock-height) + var(--s-6) + env(safe-area-inset-bottom));
  }
  /* Toasts sit above the dock, and a focused field scrolls clear of it. */
  :global(:root:has(.dock)) {
    --toast-offset: var(--dock-height, 68px);
    scroll-padding-bottom: calc(68px + var(--s-5) + env(safe-area-inset-bottom));
  }

  .brand {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: var(--s-4);
  }
  .brand-actions {
    display: flex;
    align-items: center;
    min-width: 0;
  }
  /* A long name gives way: it ends in an ellipsis instead of pushing Edit out. */
  .brand-actions :global(.account) {
    min-width: 0;
    max-width: 9rem;
  }
  .brand-actions :global(.account .label) {
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }
  .wordmark {
    font-size: var(--text-body);
    font-weight: 700;
    font-stretch: 112%;
    letter-spacing: -0.01em;
  }

  /* The hero: how many lamps are on, in dots that grow with how bright the house is. */
  .house {
    display: flex;
    align-items: baseline;
    gap: var(--s-3);
    padding: var(--s-6) 0 var(--s-7);
  }
  .count {
    font-family: var(--font-dot);
    font-size: clamp(4.5rem, 3.5rem + 5vw, 6.5rem);
    font-variation-settings:
      'ROND' 100,
      'wght' var(--dot-wght, 100);
    line-height: 0.8;
    letter-spacing: -0.02em;
    transition:
      font-variation-settings var(--dur-bloom) var(--ease-enter),
      color var(--dur-state) var(--ease-out);
  }
  .count.none {
    color: var(--ink-3);
  }
  .of {
    color: var(--ink-2);
    font-size: var(--text-body);
  }

  .rooms-nav,
  .rail-action {
    display: none;
  }

  /* The rooms fill the space between the rail and the edge (or the pane), so the tile grid gains
     columns on wide screens instead of leaving the spare width on one side. Beyond 100rem the
     content stops growing and is centered, so the margins stay equal. */
  .rooms {
    display: grid;
    align-content: start;
    gap: var(--s-7);
    width: 100%;
    max-width: 100rem;
    margin-inline: auto;
  }
  .waiting {
    margin: 0;
    color: var(--ink-2);
  }

  /* Switching between viewing and editing cross-fades the content (no fade-up). */
  .rooms.switched > :global(*) {
    animation: appear var(--dur-move) var(--ease-enter) both;
  }
  @keyframes appear {
    from {
      opacity: 0;
    }
  }

  /* ---- Editing ---- */
  /* Rows read across: name on the left, controls on the right. Capped, so they stay together. */
  .edit-head,
  .edit-room {
    width: 100%;
    max-width: 60rem;
  }
  .edit-head,
  .setup {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-end;
    justify-content: space-between;
    gap: var(--s-4);
  }
  .edit-head h1,
  .setup h2 {
    margin: 0;
    outline: none;
    font-size: var(--text-title);
    font-weight: 640;
    letter-spacing: -0.015em;
    line-height: 1.15;
  }
  .edit-head p,
  .setup p {
    max-width: 56ch;
    margin: var(--s-2) 0 0;
    color: var(--ink-2);
  }
  .edit-actions {
    display: flex;
    gap: var(--s-2);
  }
  /* The set-up prompt: a quiet card above the lamps, never in the way of switching them. */
  .setup {
    align-items: center;
    padding: var(--s-5);
    border-radius: var(--r-control);
    background: var(--surface);
    box-shadow: inset 0 0 0 1px var(--line);
  }
  .setup p {
    margin-top: var(--s-1);
    font-size: var(--text-label);
  }
  @media (width < 48rem) {
    .wide-only {
      display: none;
    }
    .setup {
      padding: var(--s-4);
    }
    .setup h2 {
      font-size: var(--text-body);
    }
  }

  .dock {
    position: fixed;
    inset: auto 0 0;
    z-index: 10;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: var(--s-4);
    min-height: var(--dock-height);
    padding: var(--s-3) clamp(var(--s-4), 5vw, var(--s-6))
      max(var(--s-3), env(safe-area-inset-bottom));
    background: var(--surface);
    box-shadow: inset 0 1px 0 var(--line);
  }
  .dock-label {
    color: var(--ink-2);
    font-size: var(--text-label);
  }

  /* ---- Desktop: a rail on the left, rooms on the right, no dock ---- */
  @media (width >= 64rem) and (pointer: fine) {
    .app {
      display: grid;
      grid-template-columns: 17rem minmax(0, 1fr);
      gap: var(--s-7);
      padding: 0 var(--s-7) 0 0;
    }
    :global(:root:has(.dock)) {
      --toast-offset: 0px;
      scroll-padding-bottom: var(--s-5);
    }
    .dock {
      display: none;
    }
    .rail {
      position: sticky;
      top: 0;
      display: flex;
      flex-direction: column;
      height: 100dvh;
      padding: var(--s-6) var(--s-5) var(--s-5);
      background: var(--surface);
      box-shadow: inset -1px 0 0 var(--line);
    }
    .house {
      padding: var(--s-6) 0 var(--s-6);
    }
    .count {
      font-size: 5rem;
    }
    .rooms-nav {
      display: grid;
      gap: var(--s-1);
      margin: 0 calc(var(--s-3) * -1);
    }
    .room-link {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto;
      gap: var(--s-2) var(--s-3);
      padding: var(--s-3);
      border-radius: var(--r-control);
      color: var(--ink-1);
      font-size: var(--text-label);
      font-weight: 560;
      text-decoration: none;
      transition: background-color var(--dur-state) var(--ease-out);
    }
    .room-link :global(.strip) {
      grid-column: 1 / -1;
    }
    .room-link:hover {
      background: var(--wash);
    }
    .room-name {
      overflow: hidden;
      white-space: nowrap;
      text-overflow: ellipsis;
    }
    .room-count {
      color: var(--ink-3);
      font-size: var(--text-caption);
    }
    .rail-action {
      display: block;
      margin-top: auto;
    }
    .rail-action :global(.button) {
      width: 100%;
    }
    .rooms {
      padding: var(--s-7) 0 var(--s-8);
    }

    /* A lamp's detail: a third column that slides in, sticky like the rail. */
    .app.with-pane {
      grid-template-columns: 17rem minmax(0, 1fr) 24rem;
      padding-right: 0;
    }
    .pane {
      position: sticky;
      top: 0;
      display: grid;
      align-content: start;
      gap: var(--s-5);
      height: 100dvh;
      overflow-y: auto;
      overscroll-behavior: contain;
      padding: var(--s-6) var(--s-5) var(--s-6);
      background: var(--raised);
      box-shadow: inset 1px 0 0 var(--line);
      isolation: isolate;
      animation: pane-in var(--dur-move) var(--ease-enter);
    }
    /* The open lamp's light falls on the pane from its top-left corner, behind everything. */
    .pane::before {
      content: '';
      position: absolute;
      inset: 0;
      z-index: -1;
      background: radial-gradient(130% 60% at 32px 40px, var(--lamp-pool), transparent 65%);
      opacity: calc(var(--level) * 0.32);
      pointer-events: none;
      transition: opacity var(--dur-bloom) var(--ease-enter);
    }
    .pane-head {
      display: flex;
      align-items: flex-start;
      justify-content: space-between;
      gap: var(--s-3);
    }
    .pane-head h2 {
      margin: 0;
      outline: none;
      font-size: var(--text-title);
      font-weight: 640;
      letter-spacing: -0.015em;
      line-height: 1.15;
    }
    .pane-sub {
      margin: var(--s-1) 0 0;
      color: var(--ink-2);
      font-size: var(--text-label);
    }
    @keyframes pane-in {
      from {
        opacity: 0;
        transform: translateX(12px);
      }
    }
    /* Reduced motion: no movement, only a fade. */
    :global(:root[data-motion='reduced']) .pane {
      animation-name: fade-in;
    }
    @keyframes fade-in {
      from {
        opacity: 0;
      }
    }
  }
</style>
