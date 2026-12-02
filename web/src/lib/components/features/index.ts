// Feature components: compositions of the ui layer for the dashboard's own concepts.
export { default as LampDetail } from './LampDetail.svelte';
export { default as LampEditRow } from './LampEditRow.svelte';
export { default as LampTile } from './LampTile.svelte';
export { default as LightStrip } from './LightStrip.svelte';
export { default as NameDialog } from './NameDialog.svelte';
export { default as RoomEditor } from './RoomEditor.svelte';
export { default as RoomSection } from './RoomSection.svelte';
export { onSummary, tileState } from './lamp';
export { COLOR_PRESETS, WHITE_PRESETS } from './presets';
export { lampsApart, roomLight } from './room';
export type { LampTileState } from './types';
