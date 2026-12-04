<!--
  A problem with the form as a whole, over its fields: a sign-in that didn't match, too many tries,
  a hub that can't be reached. Read out as soon as it appears. A problem with one field goes under
  that field's label instead.
-->
<script lang="ts">
  let { message }: { message: string } = $props();
</script>

<p class="form-error" role="alert"><span class="sr-only">Error: </span>{message}</p>

<style>
  .form-error {
    margin: 0;
    padding: var(--s-3) var(--s-4);
    border-radius: var(--r-control);
    background: var(--fault-wash);
    color: var(--fault);
    font-size: var(--text-label);
    font-weight: 560;
    line-height: var(--lh-text);
  }
</style>
