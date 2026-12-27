<script lang="ts">
  // Options → smooth train movement, local to this browser for every role (smooth-trains.ts).
  let { enabled = $bindable(), text }: { enabled: boolean; text: { smoothTrainSettings: string; smoothTrains: string } } = $props();
</script>

<fieldset class="smooth-train-settings" data-testid="smooth-train-settings">
  <legend>{text.smoothTrainSettings}</legend>
  <label><input type="checkbox" bind:checked={enabled}/>{text.smoothTrains}</label>
</fieldset>
