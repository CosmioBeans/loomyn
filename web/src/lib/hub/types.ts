// The hub's API as the dashboard sees it. Field names follow the
// JSON exactly.

export type BulbMode = 'white' | 'color' | 'other';

/** A bulb's live state. Brightness and saturation in percent, temperature in kelvin, hue in degrees. */
export interface BulbState {
  online: boolean;
  power: boolean;
  mode: BulbMode;
  brightness: number;
  colorTempK: number;
  hue: number;
  saturation: number;
  updatedAt: string;
}

/** A change for a lamp; fields left out stay as they are. */
export interface BulbCommand {
  power?: boolean;
  brightness?: number;
  colorTempK?: number;
  hue?: number;
  saturation?: number;
}

/** What a bulb can do. */
export interface BulbCapabilities {
  minColorTempK: number;
  maxColorTempK: number;
  color: boolean;
}

/** A lamp with its live state (GET /api/lamps, event: lamp). */
export interface LampView {
  id: string;
  name: string;
  roomId: string | null;
  driver: string;
  capabilities: BulbCapabilities;
  state: BulbState;
}

export interface Room {
  id: string;
  name: string;
}

export interface LayoutLamp {
  id: string;
  name: string;
  roomId: string | null;
  deviceId: string;
}

export interface Zone {
  id: string;
  name: string;
  lampIds: string[];
}

export interface SceneLight {
  lampId: string;
  power: boolean;
  mode: 'white' | 'color';
  brightness: number;
  colorTempK: number | null;
  hue: number | null;
  saturation: number | null;
}

export interface Scene {
  id: string;
  name: string;
  roomId: string | null;
  lights: SceneLight[];
}

/** The home layout (GET /api/home, event: home). Array order is display order. */
export interface HomeLayout {
  version: number;
  revision: number;
  rooms: Room[];
  lamps: LayoutLamp[];
  zones: Zone[];
  scenes: Scene[];
}

/** Who a group command is for: exactly one of these. */
export type LampTarget =
  { lampIds: string[] } | { roomId: string } | { zoneId: string } | { all: true };

/** An RFC 9457 problem from the hub. */
export interface Problem {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
  /** Seconds to wait after too many tries (429). */
  retryAfter?: number;
}

/** A person who can sign in (decision 0015). */
export interface Account {
  id: string;
  name: string;
  created: string;
  passwordChanged: string | null;
}

/** This browser's session, and what the dashboard needs to know before anyone signs in. */
export interface SessionInfo {
  signedIn: boolean;
  /** No account yet: the first one is made with the setup code from the hub's log. */
  setupNeeded: boolean;
  /** Seeing and switching the lamps works without signing in (Hub:SignInForLightControl off). */
  lightControlOpen: boolean;
  account: Account | null;
  sessionId: string | null;
}
