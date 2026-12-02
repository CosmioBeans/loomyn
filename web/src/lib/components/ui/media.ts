import { MediaQuery } from 'svelte/reactivity';

/**
 * Narrow screens (phones): below 48rem every popover, menu, select and dialog opens as a bottom
 * sheet instead.
 */
export const narrow = new MediaQuery('(width < 48rem)');

/** Desktop: wide, with a fine pointer. The home screen shows a lamp's detail in a side pane. */
export const desktop = new MediaQuery('(width >= 64rem) and (pointer: fine)');
