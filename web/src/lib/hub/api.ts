import type {
  BulbCommand,
  HomeLayout,
  LampTarget,
  LampView,
  Problem,
  Room,
  Scene,
  Zone
} from './types';

/** A request the hub refused or couldn't do; `problem` is its RFC 9457 answer when there is one. */
export class HubError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly problem?: Problem
  ) {
    super(message);
    this.name = 'HubError';
  }

  /** The hub answered, but the bulb didn't (502). */
  get lampDidNotAnswer(): boolean {
    return this.status === 502;
  }

  /** The hub's message for one field of a request it refused (e.g. "name": "already used"). */
  fieldError(field: string): string | undefined {
    return this.problem?.errors?.[field]?.[0];
  }

  /** The most useful single sentence about what went wrong. */
  get explanation(): string {
    const fields = Object.values(this.problem?.errors ?? {}).flat();
    return fields[0] ?? this.problem?.detail ?? this.message;
  }
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body)
    });
  } catch (cause) {
    throw new HubError("Couldn't reach the hub", 0, { detail: String(cause) });
  }
  if (response.ok) {
    return response.status === 204 ? (undefined as T) : ((await response.json()) as T);
  }
  const problem = response.headers.get('content-type')?.includes('json')
    ? ((await response.json()) as Problem)
    : undefined;
  throw new HubError(
    problem?.title ?? `The hub answered ${response.status}`,
    response.status,
    problem
  );
}

const at = (path: string, id: string): string => `${path}/${encodeURIComponent(id)}`;

/** The hub's REST API. Each call throws HubError when it fails. */
export const api = {
  home: () => request<HomeLayout>('GET', '/api/home'),
  lamps: () => request<LampView[]>('GET', '/api/lamps'),

  /** Change one lamp. A 502 means the bulb didn't answer. */
  command: (lampId: string, command: BulbCommand) =>
    request<LampView>('POST', `/api/lamps/${encodeURIComponent(lampId)}/command`, command),

  /** Change a group: a room, a zone, a list of lamps, or every lamp. */
  group: (target: LampTarget, command: BulbCommand) =>
    request<LampView[]>('POST', '/api/lamps/command', { ...target, command }),

  /** Blink a lamp three times; its light comes back as it was. */
  identify: (lampId: string) => request<LampView>('POST', `${at('/api/lamps', lampId)}/identify`),

  // ---- The home layout. Changes come back through the live `home` event too. ----

  addRoom: (name: string) => request<Room>('POST', '/api/rooms', { name }),
  renameRoom: (roomId: string, name: string) =>
    request<Room>('PATCH', at('/api/rooms', roomId), { name }),
  /** Its lamps become unassigned; its scenes are deleted. */
  deleteRoom: (roomId: string) => request<undefined>('DELETE', at('/api/rooms', roomId)),
  /** Every room id, in the new order. */
  orderRooms: (roomIds: string[]) => request<Room[]>('PUT', '/api/rooms/order', { ids: roomIds }),

  renameLamp: (lampId: string, name: string) =>
    request<LampView>('PATCH', at('/api/lamps', lampId), { name }),
  /** Into a room, or out of any room (null). */
  moveLamp: (lampId: string, roomId: string | null) =>
    request<LampView>('PATCH', at('/api/lamps', lampId), { roomId }),
  // ---- Scenes: a room's (or the whole home's) saved light ----

  /** Save the light the room's lamps have now (roomId null: every lamp) as a new scene. */
  saveScene: (name: string, roomId: string | null) =>
    request<Scene>('POST', '/api/scenes', { name, roomId, capture: true }),
  renameScene: (sceneId: string, name: string) =>
    request<Scene>('PATCH', at('/api/scenes', sceneId), { name }),
  /** Save the light its lamps have now over what it had. */
  resaveScene: (sceneId: string) =>
    request<Scene>('PATCH', at('/api/scenes', sceneId), { capture: true }),
  deleteScene: (sceneId: string) => request<undefined>('DELETE', at('/api/scenes', sceneId)),
  /** Put its lamps in its light. Each lamp comes back with its state (offline if it didn't answer). */
  applyScene: (sceneId: string) =>
    request<LampView[]>('POST', `${at('/api/scenes', sceneId)}/activate`),

  // ---- Zones: lamps grouped across rooms ----

  addZone: (name: string, lampIds: string[]) =>
    request<Zone>('POST', '/api/zones', { name, lampIds }),
  /** Change the name, the lamps, or both. */
  updateZone: (zoneId: string, change: { name?: string; lampIds?: string[] }) =>
    request<Zone>('PATCH', at('/api/zones', zoneId), change),
  deleteZone: (zoneId: string) => request<undefined>('DELETE', at('/api/zones', zoneId)),

  /** Every lamp id, in the new order. */
  orderLamps: (lampIds: string[]) => request<string[]>('PUT', '/api/lamps/order', { ids: lampIds })
};

/** A list with the items at two places swapped. */
function swapAt<T>(items: readonly T[], i: number, j: number): T[] {
  const next = [...items];
  [next[i], next[j]] = [next[j], next[i]];
  return next;
}

/** A list with the item at `index` swapped with its neighbor `by` places away (or unchanged). */
export function moved<T>(items: readonly T[], index: number, by: -1 | 1): T[] {
  const target = index + by;
  if (index < 0 || index >= items.length || target < 0 || target >= items.length) return [...items];
  return swapAt(items, index, target);
}

/** A list with two items swapped, wherever they are (or unchanged if either is missing). */
export function swapped<T>(items: readonly T[], a: T, b: T): T[] {
  const i = items.indexOf(a);
  const j = items.indexOf(b);
  return i < 0 || j < 0 ? [...items] : swapAt(items, i, j);
}
