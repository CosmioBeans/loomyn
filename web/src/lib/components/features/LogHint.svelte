<!--
  "Where is the log?": how to find a code the hub wrote to its log, shown on request.
-->
<script lang="ts">
  interface Props {
    /** The words to look for in the log, as the hub writes them: "setup code", "reset code". */
    find: string;
    /** Written when the hub started (the setup code), or just now (a reset code). */
    when: 'start' | 'now';
  }

  let { find, when }: Props = $props();
</script>

<details class="log-hint">
  <summary>Where is the log?</summary>
  <ul>
    <li>
      Installed as a service on Linux: on the hub's computer, run
      <code>sudo journalctl -u loomyn | grep "{find}"</code>
    </li>
    <li>
      Started in a terminal: it's in the terminal's output, {when === 'start'
        ? 'among the first lines'
        : 'at the end'}.
    </li>
    <li>It's also in the hub's log files (<code>/var/log/loomyn</code> on Linux).</li>
  </ul>
</details>

<style>
  .log-hint {
    color: var(--ink-2);
    font-size: var(--text-label);
    line-height: var(--lh-text);
  }
  summary {
    display: inline-flex;
    align-items: center;
    gap: var(--s-2);
    min-height: var(--target);
    margin-block: calc(var(--s-3) * -1);
    color: var(--ink-1);
    font-weight: 560;
    cursor: pointer;
    list-style: none;
  }
  summary::-webkit-details-marker {
    display: none;
  }
  /* A small chevron, turning down when open. */
  summary::after {
    content: '';
    width: 6px;
    height: 6px;
    margin-top: -3px;
    border: solid currentColor;
    border-width: 0 1.5px 1.5px 0;
    transform: rotate(45deg);
    transition: transform var(--dur-state) var(--ease-out);
  }
  .log-hint:not([open]) summary::after {
    margin-top: 0;
    transform: rotate(-45deg);
  }
  ul {
    display: grid;
    gap: var(--s-2);
    margin: var(--s-4) 0 0;
    padding-left: var(--s-5);
  }
  code {
    padding: 1px 4px;
    border-radius: var(--r-indicator);
    background: var(--raised);
    color: var(--ink-1);
    font-size: 0.95em;
    overflow-wrap: anywhere;
  }
</style>
