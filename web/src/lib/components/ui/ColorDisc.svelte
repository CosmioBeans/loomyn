<!--
  Color disc: hue around (0 at the top, clockwise), saturation
  outward. A tap picks a color; dragging follows the pointer; arrow keys adjust (left/right hue,
  up/down saturation, Page Up/Down hue in big steps, Home/End saturation 0/100).
  Other lamps appear as pins. Custom-built: no headless library offers a polar hue/saturation picker.
-->
<script lang="ts">
  import { displayColor, toCss } from '../../light/light';
  import { colorName } from '../../light/names';
  import type { DiscPin } from './types';

  interface Props {
    hue?: number;
    /** 0-100 */
    saturation?: number;
    pins?: DiscPin[];
    label?: string;
    disabled?: boolean;
    /** Fires live while dragging or on each key press. */
    onChange?: (hue: number, saturation: number) => void;
    /** Fires when a drag ends or after a key press. */
    onCommit?: (hue: number, saturation: number) => void;
  }

  let {
    hue = $bindable(0),
    saturation = $bindable(100),
    pins = [],
    label = 'Color',
    disabled = false,
    onChange,
    onCommit
  }: Props = $props();

  let disc: HTMLDivElement | undefined = $state();
  let dragging = $state(false);
  let rect: DOMRect | null = null;
  let frame = 0;
  let pending: PointerEvent | null = null;

  const colorOf = (h: number, s: number): string =>
    toCss(displayColor({ mode: 'color', kelvin: 2700, hue: h, saturation: s }));

  // The ring: the color the bulb makes at each hue (0 at the top, clockwise), every 15 degrees,
  // fading to white at the center (saturation 0).
  const ring = `conic-gradient(in oklch, ${Array.from({ length: 25 }, (_, i) => `${colorOf(i * 15, 100)} ${i * 15}deg`).join(', ')})`;
  const background = `radial-gradient(closest-side, oklch(0.95 0.006 90), oklch(0.95 0.006 90 / 0)), ${ring}`;

  /** Position of a hue/saturation on the disc, as percentages from the top-left. */
  function place(h: number, s: number): { left: string; top: string } {
    const angle = ((h - 90) * Math.PI) / 180;
    const radius = (Math.min(100, Math.max(0, s)) / 100) * 50;
    return {
      left: `${(50 + Math.cos(angle) * radius).toFixed(2)}%`,
      top: `${(50 + Math.sin(angle) * radius).toFixed(2)}%`
    };
  }

  function fromPoint(event: PointerEvent): [number, number] {
    const box = rect!;
    const x = event.clientX - (box.left + box.width / 2);
    const y = event.clientY - (box.top + box.height / 2);
    const h = ((Math.atan2(y, x) * 180) / Math.PI + 450) % 360;
    const s = Math.min(1, Math.hypot(x, y) / (box.width / 2));
    return [Math.round(h) % 360, Math.round(s * 100)];
  }

  function set(h: number, s: number): void {
    hue = h;
    saturation = s;
    onChange?.(h, s);
  }

  function pointerDown(event: PointerEvent): void {
    if (disabled || event.button !== 0 || !disc) return;
    rect = disc.getBoundingClientRect(); // read layout once per drag
    disc.setPointerCapture(event.pointerId);
    dragging = true;
    set(...fromPoint(event));
  }

  function pointerMove(event: PointerEvent): void {
    if (!dragging) return;
    pending = event;
    if (!frame) {
      frame = requestAnimationFrame(() => {
        frame = 0;
        if (pending) set(...fromPoint(pending));
      });
    }
  }

  function pointerEnd(): void {
    if (!dragging) return;
    dragging = false;
    // A move still waiting for its frame is applied first, so the commit has the final position.
    if (frame) {
      cancelAnimationFrame(frame);
      frame = 0;
      if (pending) set(...fromPoint(pending));
    }
    pending = null;
    onCommit?.(hue, saturation);
  }

  $effect(() => () => cancelAnimationFrame(frame)); // on destroy

  function keyDown(event: KeyboardEvent): void {
    if (disabled) return;
    const step = event.shiftKey ? 15 : 5;
    let h = hue;
    let s = saturation;
    switch (event.key) {
      case 'ArrowRight':
        h += step;
        break;
      case 'ArrowLeft':
        h -= step;
        break;
      case 'ArrowUp':
        s += step;
        break;
      case 'ArrowDown':
        s -= step;
        break;
      case 'PageUp':
        h += 30;
        break;
      case 'PageDown':
        h -= 30;
        break;
      case 'Home':
        s = 0;
        break;
      case 'End':
        s = 100;
        break;
      default:
        return;
    }
    event.preventDefault();
    set(((h % 360) + 360) % 360, Math.min(100, Math.max(0, s)));
    onCommit?.(hue, saturation);
  }

  const marker = $derived(place(hue, saturation));
</script>

<div
  bind:this={disc}
  style:background
  class="disc"
  class:dragging
  class:disabled
  role="slider"
  tabindex={disabled ? -1 : 0}
  aria-label={label}
  aria-roledescription="color disc"
  aria-valuemin={0}
  aria-valuemax={359}
  aria-valuenow={hue}
  aria-valuetext="{colorName(hue, saturation)}, hue {hue} degrees, saturation {saturation} percent"
  aria-disabled={disabled}
  onpointerdown={pointerDown}
  onpointermove={pointerMove}
  onpointerup={pointerEnd}
  onpointercancel={pointerEnd}
  onkeydown={keyDown}
>
  {#each pins as pin (pin.id)}
    {@const at = place(pin.hue, pin.saturation)}
    <span
      class="pin"
      class:dimmed={pin.dimmed}
      style:left={at.left}
      style:top={at.top}
      style:background={colorOf(pin.hue, pin.saturation)}
      title={pin.label}
      aria-hidden="true"
    ></span>
  {/each}
  <span
    class="marker"
    style:left={marker.left}
    style:top={marker.top}
    style:background={colorOf(hue, saturation)}
    aria-hidden="true"
  ></span>
</div>

<style>
  .disc {
    position: relative;
    width: min(100%, 220px);
    aspect-ratio: 1;
    border-radius: 50%;
    cursor: crosshair;
    touch-action: none;
    user-select: none;
    outline: none;
  }
  .disc:focus-visible {
    box-shadow:
      0 0 0 3px var(--room),
      0 0 0 5px var(--ink-1);
  }
  .disc.disabled {
    cursor: not-allowed;
    opacity: 0.4;
  }

  .pin,
  .marker {
    position: absolute;
    border-radius: 50%;
    translate: -50% -50%;
    pointer-events: none;
  }
  .pin {
    width: 14px;
    height: 14px;
    box-shadow: 0 0 0 2px var(--room);
    transition:
      left var(--dur-state) var(--ease-out),
      top var(--dur-state) var(--ease-out),
      opacity var(--dur-state) var(--ease-out);
  }
  .pin.dimmed {
    opacity: 0.35;
  }
  .marker {
    width: 22px;
    height: 22px;
    box-shadow:
      0 0 0 2px var(--room),
      0 0 0 4px var(--ink-1);
    transition:
      left var(--dur-state) var(--ease-out),
      top var(--dur-state) var(--ease-out);
  }
  .dragging .marker {
    transition: none;
  }
</style>
