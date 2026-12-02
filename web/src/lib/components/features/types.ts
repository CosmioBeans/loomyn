import type { LampLight } from '../../light/light';

/** Everything a lamp tile shows: the light model plus whether the bulb answers. */
export interface LampTileState extends LampLight {
  online: boolean;
}
