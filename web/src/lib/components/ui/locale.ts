/** The browser's language, for formatting dates and times (12- or 24-hour clocks follow it). */
export const locale: string = typeof navigator === 'undefined' ? 'en-US' : navigator.language;
