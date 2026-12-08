<script lang="ts">
  // P9-13: Game → Installed plugins (ExAV File → プラグイン一覧, PluginListDialog "インストールされているプラグイン").
  // ExAV lists every loaded plugin (名前, 製作者, Ver., 連絡先, プラグイン名, プラグインディレクトリ) in a ListView
  // sorted by a column click. The browser lists the content sets the server selected (bundled and optional) with
  // their identity and notices, then every plugin with the set holding it and its dependencies (P9-13-A01–A03).
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import { bundledIdentity, bundledManifests, bundledPluginRows, excludedPlugins, initialPluginSort, loadPackCatalog, nextPluginSort,
    packPluginRows, pluginColumns, sortPlugins, type BundledCatalogPlugins, type PluginColumn, type PluginRow } from './lib/content-diagnostics.ts';
  import type { PluginPack } from './lib/optional-content.ts';
  let { locale, packs, onclose }: { locale: Locale; packs: readonly PluginPack[]; onclose: () => void } = $props();
  const text = $derived(messages[locale]);
  let bundled = $state<BundledCatalogPlugins>(), optional = $state<{ pack: PluginPack; rows: PluginRow[] }[]>([]);
  let failed = $state(false), sort = $state(initialPluginSort);
  $effect(() => {
    const controller = new AbortController(), selected = packs;
    failed = false;
    Promise.all([bundledCatalog(), ...selected.map(pack => loadPackCatalog(pack, controller.signal).then(catalog => ({ pack, rows: packPluginRows(pack, catalog) })))])
      .then(([catalog, ...rest]) => {
        // Rows are derived per locale; build them once here so a mismatched catalog reports as unavailable.
        bundledPluginRows(catalog as BundledCatalogPlugins, 'ja');
        if (!controller.signal.aborted) { bundled = catalog as BundledCatalogPlugins; optional = rest as { pack: PluginPack; rows: PluginRow[] }[]; }
      })
      .catch(() => { if (!controller.signal.aborted) failed = true; });
    return () => controller.abort();
  });
  const rows = $derived(bundled ? sortPlugins([...bundledPluginRows(bundled, locale), ...optional.flatMap(o => o.rows)], sort, locale) : []);
  const labels: Record<PluginColumn, keyof typeof messages.en> = { title: 'pluginColumnTitle', author: 'pluginColumnAuthor', version: 'pluginColumnVersion',
    homepage: 'pluginColumnHomepage', id: 'pluginColumnId', set: 'pluginColumnSet', dependencies: 'pluginColumnDependencies' };
  const excluded = $derived(excludedPlugins(locale).map(p => `${p.title} (${p.id})`).join(locale.startsWith('ja') ? '、' : ', '));
</script>

<DecisionModal title={text.installedPluginsTitle} oncancel={onclose} widest>
  <section aria-labelledby="content-sets-title" data-testid="content-sets">
    <h3 id="content-sets-title">{text.pluginsSetsHeading}</h3>
    <dl class="details content-set" data-testid="content-set-bundled" data-pack={bundledIdentity.id}>
      <div><dt>{text.pluginsBundledSet}</dt><dd>{bundledIdentity.id} {bundledIdentity.version}</dd></div>
      <div><dt>{text.pluginsSetSource}</dt><dd>ExAV {bundledManifests.engineVersion} · {bundledManifests.sourceRevision}</dd></div>
      <div><dt>{text.pluginsSetCatalog}</dt><dd class="hash">{bundledIdentity.catalogHash}</dd></div>
      {#if bundled?.notices?.length}<div><dt>{text.pluginsSetNotices}</dt><dd><ul class="notices">{#each bundled.notices as notice}<li><a href={notice.url} target="_blank" rel="noopener noreferrer">{notice.path.replace(/^trunk\//, '')}</a></li>{/each}</ul></dd></div>{/if}
    </dl>
    {#each packs as pack (pack.id)}
      <dl class="details content-set" data-testid="content-set-optional" data-pack={pack.id}>
        <div><dt>{text.pluginsOptionalSet}</dt><dd>{pack.id} {pack.version}</dd></div>
        <div><dt>{text.pluginsSetProfile}</dt><dd>{pack.profile}</dd></div>
        <div><dt>{text.pluginsSetSource}</dt><dd>{pack.sourceRevision}</dd></div>
        <div><dt>{text.pluginsSetCatalog}</dt><dd class="hash">{pack.catalogHash}</dd></div>
        {#if pack.notices.length}<div><dt>{text.pluginsSetNotices}</dt><dd><ul class="notices">{#each pack.notices as notice}<li><a href={notice.url} target="_blank" rel="noopener noreferrer">{notice.path}</a></li>{/each}</ul></dd></div>{/if}
      </dl>
    {:else}
      <p class="hint" data-testid="content-base-only">{text.pluginsBaseOnly}</p>
    {/each}
  </section>
  <section aria-labelledby="plugin-list-title">
    <h3 id="plugin-list-title">{text.pluginsListHeading.replace('{count}', rows.length.toLocaleString(locale))}</h3>
    {#if failed}<p role="alert" data-testid="plugins-unavailable">{text.pluginsUnavailable}</p>
    {:else if !bundled}<p role="status">{text.pluginsLoading}</p>
    {:else}
      <p class="hint" id="plugin-sort-hint">{text.pluginsSortHint}</p>
      <!-- Keyboard focus lets readers scroll the wide table sideways on narrow screens. -->
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <div class="table-scroll" tabindex="0" role="region" aria-labelledby="plugin-list-title">
        <table data-testid="plugin-list" aria-describedby="plugin-sort-hint">
          <thead><tr>
            {#each pluginColumns as column}
              <th scope="col" data-column={column} aria-sort={sort.column === column ? (sort.descending ? 'descending' : 'ascending') : 'none'}>
                <button type="button" class="link" onclick={() => { sort = nextPluginSort(sort, column); }}>{text[labels[column]]}<span aria-hidden="true">{sort.column === column ? (sort.descending ? ' ▼' : ' ▲') : ''}</span></button>
              </th>
            {/each}
          </tr></thead>
          <tbody>
            {#each rows as row (row.set + '/' + row.id)}
              <tr data-plugin={row.id} data-set={row.set}>
                <th scope="row" data-column="title">{row.title}</th>
                <td data-column="author">{row.author}</td>
                <td data-column="version">{row.version}</td>
                <td data-column="homepage">{row.homepage}</td>
                <td data-column="id">{row.id}</td>
                <td data-column="set">{row.set}</td>
                <td data-column="dependencies">{row.dependencies.join(', ')}</td>
              </tr>
            {/each}
          </tbody>
        </table>
      </div>
      <p class="hint" data-testid="plugins-excluded">{text.pluginsExcluded.replace('{plugins}', excluded)}</p>
    {/if}
  </section>
  {#snippet actions()}
    <button class="primary" onclick={onclose}>{text.messageOk}</button>
  {/snippet}
</DecisionModal>

<style>
  h3 { margin-block: 8px 4px; }
  .content-set { margin-block: 4px 12px; }
  .content-set dt { flex: 0 0 auto; max-width: 40%; }
  .content-set dd { flex: 1 1 0; margin: 0; min-width: 0; text-align: end; }
  .hash { font-family: ui-monospace, monospace; font-size: .85em; overflow-wrap: anywhere; }
  .notices { margin: 0; padding-inline-start: 1.2em; }
  .table-scroll { overflow: auto; max-height: 50vh; border: 1px solid var(--border); }
  table { border-collapse: collapse; width: 100%; }
  th, td { padding: .15rem .4rem; text-align: start; white-space: nowrap; vertical-align: top; }
  thead th { position: sticky; top: 0; background: var(--ui-window-background); }
  tbody th { font-weight: normal; }
  tbody tr:nth-child(even) { background: color-mix(in srgb, currentColor 5%, transparent); }
  button.link { background: none; border: none; padding: 0; font-weight: 700; color: inherit; cursor: pointer; min-height: var(--target, 24px); text-align: start; white-space: nowrap; }
</style>
