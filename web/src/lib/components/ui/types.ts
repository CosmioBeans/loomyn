import type { LightMode } from '../../light/light';

/** Another lamp shown on the color disc (the lamp being edited is the disc's own marker). */
export interface DiscPin {
  id: string;
  /** Lamp name, for the legend. */
  label: string;
  hue: number;
  /** 0-100 */
  saturation: number;
  /** Shown faint: the lamp is off or in white mode. */
  dimmed?: boolean;
}

/** One choice in a Select. */
export interface SelectOption {
  value: string;
  label: string;
  /** Short trailing text, e.g. "3 lamps". */
  hint?: string;
  disabled?: boolean;
}

/** An entry in a Menu: an action, or a separator between groups of actions. */
export type MenuEntry =
  | {
      id: string;
      label: string;
      hint?: string;
      /** Destructive ("Remove lamp"): shown in the fault color. */
      danger?: boolean;
      disabled?: boolean;
      onSelect: () => void;
    }
  | { id: string; separator: true };

/** A preset light: a white temperature or a color. */
export interface Swatch {
  id: string;
  mode: LightMode;
  kelvin?: number;
  hue?: number;
  /** 0-100 */
  saturation?: number;
}
