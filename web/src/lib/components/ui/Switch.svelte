<!--
  On/off switch. Bits UI provides role="switch", aria-checked and
  keyboard support; the styling is local. Inside a `.lit` element the "on" track takes the lamp's light.
-->
<script lang="ts">
  import { Switch } from 'bits-ui';

  interface Props {
    /** Accessible name. Never changes with state (say "Lamp A", not "On"). */
    label: string;
    checked?: boolean;
    disabled?: boolean;
    onCheckedChange?: (checked: boolean) => void;
  }

  let { label, checked = $bindable(false), disabled = false, onCheckedChange }: Props = $props();
</script>

<Switch.Root bind:checked {disabled} {onCheckedChange}>
  {#snippet child({ props })}
    <button {...props} class="switch" aria-label={label}>
      <span class="knob" aria-hidden="true"></span>
    </button>
  {/snippet}
</Switch.Root>

<style>
  .switch {
    position: relative;
    flex: none;
    width: 46px;
    height: 28px;
    padding: 0;
    border: 0;
    border-radius: var(--r-round);
    background: var(--room-3);
    cursor: pointer;
    transition: background-color var(--dur-ui) var(--ease-out);
  }
  /* 62 x 44 touch area around the 46 x 28 visual. */
  .switch::before {
    content: '';
    position: absolute;
    inset: -8px;
  }
  .knob {
    position: absolute;
    top: 4px;
    left: 4px;
    width: 20px;
    height: 20px;
    border-radius: 50%;
    background: var(--ink-2);
    transition:
      transform var(--dur-micro) var(--ease-out),
      background-color var(--dur-ui) var(--ease-out);
  }
  .switch[data-state='checked'] {
    background: var(--lamp-fill, var(--ink-2));
  }
  .switch[data-state='checked'] .knob {
    transform: translateX(18px);
    background: var(--room-0);
  }
  .switch:active .knob {
    scale: 0.92;
  }
  .switch:disabled {
    cursor: not-allowed;
    opacity: 0.4;
  }
</style>
