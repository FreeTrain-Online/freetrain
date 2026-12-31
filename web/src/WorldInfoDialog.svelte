<script lang="ts">
  // Game → World information: the name, author and description saved with the world. The Owner edits all
  // three and saves them together; the others read them. A change made elsewhere meanwhile is refused
  // rather than overwritten: the texts typed here stay, and the next Save replaces what is there now.
  // Below them, for everyone: the size of the map and what stands on it now.
  import { untrack } from 'svelte';
  import DecisionModal from './DecisionModal.svelte';
  import { messages } from './lib/localization.ts';
  import { forestCount, maximumAuthor, maximumDescription, maximumName, objectCount, voxelCounts, worldInfo } from './lib/world-info.ts';
  import { maximumWorldObjects } from './lib/world-limits.ts';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  let { model, view, onclose }: { model: ShellModel; view: ShellState; onclose: () => void } = $props();
  const text = $derived(messages[view.locale]);
  const current = $derived(view.read?.terrain && worldInfo(view.read.terrain));
  const editable = $derived(view.role === 'owner');
  // Unchanged lists keep their identity between publications, so a running clock counts nothing again.
  const voxels = $derived(view.read?.mixed?.voxels), onVoxels = $derived(voxelCounts(voxels));
  const occupants = $derived(view.read?.terrain?.occupants ?? []), forests = $derived(forestCount(occupants));
  const structures = $derived(view.read?.mixed?.city?.structures), sites = $derived(structures?.filter(s => s.construction.length).length ?? 0);
  const sources = $derived({ empty: text.emptySource, heightmap: text.heightmapSource, generated: text.generatedSource, imported: text.importedSource });
  // Trains and stations always, the rest only where the world has some.
  const counts = $derived.by(() => {
    const mixed = view.read?.mixed, city = mixed?.city, trains = mixed?.fleet?.trains ?? [];
    const rows: [string, number][] = [
      [text.saveCountTrains, trains.length], [text.saveCountStations, mixed?.stationGraph?.buildings.length ?? 0],
      ...([[text.saveCountCars, trains.reduce((n, t) => n + t.cars.length, 0)], [text.saveCountPlatforms, mixed?.stationGraph?.platforms.length ?? 0],
        [text.saveCountTrack, onVoxels.track], [text.saveCountSignals, onVoxels.signals], [text.saveCountRoads, onVoxels.roads],
        [text.saveCountStructures, (structures?.length ?? 0) - sites], [text.saveCountSites, sites],
        [text.saveCountLand, (city?.properties.length ?? 0) + (city?.ground.length ?? 0)], [text.saveCountForests, forests]] as [string, number][]).filter(([, n]) => n > 0),
    ];
    return rows;
  });
  const number = (n: number) => n.toLocaleString(view.locale);
  const opened = untrack(() => ({ epoch: view.read?.worldEpoch, info: current }));
  let expected = $state.raw(opened.info);
  let name = $state(opened.info?.name ?? ''), author = $state(opened.info?.author ?? ''), description = $state(opened.info?.description ?? '');
  let saving = $state(false), refused = $state(false);
  // Another world has another description.
  $effect(() => { if (!current || view.read?.worldEpoch !== opened.epoch) onclose(); });
  async function save() {
    if (!expected || saving || view.pending) return;
    saving = true; refused = false;
    const saved = await model.send({ kind: 'configureWorldInfo', expected,
      info: { name: name.trim() || text.unnamedWorld, ...(author.trim() ? { author } : {}), ...(description.trim() ? { description } : {}) } });
    saving = false;
    if (saved) onclose();
    else { refused = true; expected = current; }
  }
</script>

<DecisionModal title={text.worldInfo} oncancel={onclose}>
  {#if editable}
    <fieldset disabled={saving} data-testid="world-info-form">
      <label class="field">{text.worldName}<input maxlength={maximumName} bind:value={name} placeholder={text.unnamedWorld}/></label>
      <label class="field">{text.worldAuthor}<input maxlength={maximumAuthor} bind:value={author}/></label>
      <label class="field">{text.worldDescription}<textarea rows="6" maxlength={maximumDescription} bind:value={description}></textarea></label>
    </fieldset>
    {#if refused}<p role="alert" data-testid="world-info-refused">{text.worldInfoRefused}</p>{/if}
  {:else if current}
    <dl class="details" data-testid="world-info">
      <div><dt>{text.worldName}</dt><dd>{current.name.trim() || text.unnamedWorld}</dd></div>
      <div><dt>{text.worldAuthor}</dt><dd>{current.author ?? '—'}</dd></div>
    </dl>
    {#if current.description}<p class="description">{current.description}</p>{/if}
    <p role="status">{text.worldInfoOwnerOnly}</p>
  {/if}
  {#if view.read?.terrain}
    <dl class="details facts" data-testid="world-facts">
      <div><dt>{text.saveDimensions}</dt><dd>{view.read.map.width} × {view.read.map.height} × {view.read.map.levels}</dd></div>
      <div><dt>{text.worldWater}</dt><dd>{view.read.terrain.waterLevel}</dd></div>
      <div><dt>{text.worldSource}</dt><dd>{sources[view.read.terrain.provenance.source]}</dd></div>
      {#each counts as [label, count] (label)}<div><dt>{label}</dt><dd>{number(count)}</dd></div>{/each}
      <div><dt>{text.worldObjects}</dt><dd>{number(objectCount(view.read))} / {number(maximumWorldObjects)}</dd></div>
    </dl>
  {/if}
  {#snippet actions()}
    {#if editable}
      <button type="button" class="primary" disabled={saving || view.pending || view.connection !== 'ready'} onclick={save}>{text.worldInfoSave}</button>
      <button type="button" onclick={onclose}>{text.cancel}</button>
    {:else}<button type="button" class="primary" onclick={onclose}>{text.closeDialog}</button>{/if}
  {/snippet}
</DecisionModal>

<style>
  fieldset { border: 0; margin: 0; padding: 0; min-width: 0; }
  input, textarea { box-sizing: border-box; inline-size: 100%; }
  textarea { font: inherit; resize: vertical; }
  .facts { border-block-start: 1px solid var(--border); padding-block-start: 8px; }
  dt { flex: 0 0 auto; max-inline-size: 60%; }
  dd { min-inline-size: 0; overflow-wrap: anywhere; text-align: end; }
  .description { white-space: pre-line; overflow-wrap: anywhere; }
</style>
