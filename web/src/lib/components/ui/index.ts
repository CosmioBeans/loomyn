// The Loomyn component layer. Feature code imports from here, never
// from Bits UI or other libraries directly.

// Controls
export { default as Button } from './Button.svelte';
export { default as ColorDisc } from './ColorDisc.svelte';
export { default as Fader } from './Fader.svelte';
export { default as IconButton } from './IconButton.svelte';
export { default as SegmentedControl } from './SegmentedControl.svelte';
export { default as Select } from './Select.svelte';
export { default as SwatchGroup } from './SwatchGroup.svelte';
export { default as Switch } from './Switch.svelte';
export { default as TemperatureSlider } from './TemperatureSlider.svelte';
export { default as TextField } from './TextField.svelte';
export { default as PasswordField } from './PasswordField.svelte';
export { default as SetupCodeField } from './SetupCodeField.svelte';
export { codeDigits, groupedCode, shortCode } from './codes';
export { default as FormError } from './FormError.svelte';

// Pages
export { default as StepPage } from './StepPage.svelte';

// Overlays (sheets on phones)
export { default as ConfirmDialog } from './ConfirmDialog.svelte';
export { default as Dialog } from './Dialog.svelte';
export { default as Menu } from './Menu.svelte';
export { default as Popover } from './Popover.svelte';

// Screen size: phones (sheets) and desktop (panes)
export { desktop, narrow } from './media';

// Motion: read a duration token as milliseconds (for Svelte transitions and timers)
export {
  tokenMs,
  movementMs,
  motionSetting,
  setMotionSetting,
  reducedMotion,
  type MotionSetting
} from './motion';

// Toasts
export { default as Toaster } from './Toaster.svelte';
export { toasts, type ToastOptions } from './toasts.svelte';

export type { DiscPin, MenuEntry, SelectOption, Swatch } from './types';
