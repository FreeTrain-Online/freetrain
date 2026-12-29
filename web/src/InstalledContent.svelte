<script lang="ts">
  // P9-13: Game → Plugin list (ExAV File → プラグイン一覧, PluginListDialog "インストールされているプラグイン").
  // ExAV lists every loaded plugin (名前, 製作者, Ver., 連絡先, プラグイン名, プラグインディレクトリ) in a ListView
  // sorted by a column click. The browser shows the localized titles of the server's content sets,
  // then every plugin with the set holding it and its dependencies.
  import ScrollFrame from './ScrollFrame.svelte';
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { baseCatalog } from './lib/bundled-catalog.ts';
  import { bundledPluginRows, initialPluginSort, loadPackCatalog, nextPluginSort,
    packPluginRows, pluginColumns, sortPlugins, type BundledCatalogPlugins, type PackCatalogPlugins, type PluginColumn } from './lib/content-diagnostics.ts';
  import { pluginSetTitle, type PluginPack } from './lib/optional-content.ts';
  import { getActiveBundledPack } from './lib/content-profiles.ts';
  import { missingAssets, type MissingAsset } from './lib/missing-assets.ts';
  let { locale, packs, onclose }: { locale: Locale; packs: readonly PluginPack[]; onclose: () => void } = $props();
  const text = $derived(messages[locale]);
  let bundled = $state.raw<BundledCatalogPlugins>(), optional = $state.raw<PackCatalogPlugins[]>([]);
  let failed = $state(false), sort = $state(initialPluginSort);
  const bundledCredits = getActiveBundledPack()?.credits;
  const setTitles = $derived.by(() => {
    const titles = packs.map(pack => pluginSetTitle(pack.credits, locale));
    if (bundledCredits) titles.unshift(pluginSetTitle(bundledCredits, locale));
    return titles.join(', ');
  });
  // P10-10: media this page could not load. Their objects draw as a red X placeholder; sounds are silent.
  let missing = $state<readonly MissingAsset[]>([]);
  $effect(() => missingAssets.subscribe(entries => { missing = entries; }));
  $effect(() => {
    const controller = new AbortController(), selected = packs;
    failed = false;
    Promise.all([baseCatalog(), Promise.all(selected.map(pack => loadPackCatalog(pack, controller.signal)))])
      .then(([catalog, rest]) => {
        if (controller.signal.aborted) return;
        // Check the plugin lists before publishing them so invalid catalogs report as unavailable.
        bundledPluginRows(catalog, 'en');
        for (const pack of rest) packPluginRows(pack, 'en');
        bundled = catalog;
        optional = rest;
      })
      .catch(() => { if (!controller.signal.aborted) failed = true; });
    return () => controller.abort();
  });
  const rows = $derived(bundled ? sortPlugins([...bundledPluginRows(bundled, locale), ...optional.flatMap(pack => packPluginRows(pack, locale))], sort, locale) : []);
  const labels: Record<PluginColumn, keyof typeof messages.en> = { id: 'pluginColumnId', title: 'pluginColumnTitle', author: 'pluginColumnAuthor',
    homepage: 'pluginColumnHomepage', set: 'pluginColumnSet', dependencies: 'pluginColumnDependencies' };
</script>

<DecisionModal title={text.installedPluginsTitle} oncancel={onclose} widest>
  <section aria-labelledby="content-sets-title" data-testid="content-sets">
    <h3 id="content-sets-title">{text.pluginsSetsHeading}</h3>
    <p class="content-set-titles" data-testid="content-set-titles">{setTitles}</p>
  </section>
  <section aria-labelledby="plugin-list-title">
    <h3 id="plugin-list-title">{text.pluginsListHeading.replace('{count}', rows.length.toLocaleString(locale))}</h3>
    {#if failed}<p role="alert" data-testid="plugins-unavailable">{text.pluginsUnavailable}</p>
    {:else if !bundled}<p role="status">{text.pluginsLoading}</p>
    {:else}
      <!-- Keyboard focus lets readers scroll the wide table sideways on narrow screens. -->
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <ScrollFrame><div class="table-scroll" tabindex="0" role="region" aria-labelledby="plugin-list-title">
        <table class="plugin-list" data-testid="plugin-list">
          <thead><tr>
            {#each pluginColumns as column}
              <th scope="col" data-column={column} aria-sort={sort.column === column ? (sort.descending ? 'descending' : 'ascending') : 'none'}>
                <button type="button" class="link" onclick={() => { sort = nextPluginSort(sort, column); }}>{text[labels[column]]}<span aria-hidden="true">{sort.column === column ? (sort.descending ? ' ▼' : ' ▲') : ''}</span></button>
              </th>
            {/each}
          </tr></thead>
          <tbody>
            {#each rows as row (row.set + '/' + row.id)}
              {@const dependencies = row.dependencies.join(', ')}
              <tr data-plugin={row.id} data-set={row.set}>
                <td data-column="id" title={row.id}>{row.id}</td>
                <th scope="row" data-column="title" title={row.title}>{row.title}</th>
                <td data-column="author" title={row.author}>{row.author}</td>
                <td data-column="homepage" title={row.homepage}>{row.homepage}</td>
                <td data-column="set" title={row.set}>{row.set}</td>
                <td data-column="dependencies" title={dependencies}>{dependencies}</td>
              </tr>
            {/each}
          </tbody>
        </table>
      </div></ScrollFrame>
    {/if}
  </section>
  {#if missing.length}
    <section aria-labelledby="missing-assets-title" data-testid="missing-assets">
      <h3 id="missing-assets-title">{text.pluginsMissingHeading.replace('{count}', missing.length.toLocaleString(locale))}</h3>
      <p class="hint">{text.pluginsMissingHint}</p>
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <ScrollFrame><div class="table-scroll" tabindex="0" role="region" aria-labelledby="missing-assets-title">
        <table>
          <thead><tr>
            <th scope="col">{text.pluginsMissingKind}</th><th scope="col">{text.pluginColumnSet}</th><th scope="col">{text.pluginColumnId}</th>
            <th scope="col">{text.pluginsMissingContribution}</th><th scope="col">{text.pluginsMissingFile}</th><th scope="col">{text.pluginsMissingReason}</th>
          </tr></thead>
          <tbody>
            {#each missing as entry (entry.kind + entry.packId + entry.contributionId + entry.url)}
              <tr data-missing={entry.contributionId} data-plugin={entry.pluginId} data-kind={entry.kind} data-reason={entry.reason}>
                <td>{entry.kind === 'picture' ? text.pluginsMissingPicture : text.pluginsMissingSound}</td>
                <td>{entry.packId === 'core' ? text.pluginsMissingCore : entry.packId}</td>
                <td>{entry.pluginId ? (rows.find(row => row.id === entry.pluginId)?.title ?? entry.pluginId) : ''}</td>
                <th scope="row">{entry.contributionId}</th>
                <td class="file">{entry.url.slice(entry.url.lastIndexOf('/') + 1)}</td>
                <td>{text[`pluginsMissing_${entry.reason}`]}</td>
              </tr>
            {/each}
          </tbody>
        </table>
      </div></ScrollFrame>
    </section>
  {/if}
  {#snippet actions()}
    <button class="primary" onclick={onclose}>{text.closeDialog}</button>
  {/snippet}
</DecisionModal>

<style>
  h3 { margin-block: 8px 4px; }
  .content-set-titles { margin: 0 0 8px; overflow-wrap: anywhere; }
  .table-scroll { overflow: auto; max-height: 50vh; border: 1px solid var(--border); }
  [data-testid='missing-assets'] .table-scroll { max-height: 25vh; }
  .file { font-family: ui-monospace, monospace; font-size: .85em; }
  table { border-collapse: collapse; width: 100%; }
  th, td { padding: .15rem .4rem; text-align: start; white-space: nowrap; vertical-align: top; }
  .plugin-list { table-layout: fixed; width: 130.2rem; }
  .plugin-list thead [data-column='id'] { width: 22.4rem; }
  .plugin-list thead [data-column='title'] { width: 28rem; }
  .plugin-list thead [data-column='author'] { width: 18.2rem; }
  .plugin-list thead [data-column='homepage'] { width: 23.8rem; }
  .plugin-list thead [data-column='set'] { width: 16.8rem; }
  .plugin-list thead [data-column='dependencies'] { width: 21rem; }
  .plugin-list tbody :is(th, td), .plugin-list button.link { overflow: hidden; text-overflow: ellipsis; }
  .plugin-list button.link { max-width: 100%; }
  thead th { position: sticky; top: 0; background: var(--ui-window-background); }
  tbody th { font-weight: normal; }
  tbody tr:nth-child(even) { background: color-mix(in srgb, currentColor 5%, transparent); }
  button.link { background: none; border: none; padding: 0; font-weight: 700; color: inherit; cursor: pointer; min-height: var(--target, 24px); text-align: start; white-space: nowrap; }
</style>
