<script lang="ts">
  // P9-13: Game → Installed plugins (ExAV File → プラグイン一覧, PluginListDialog "インストールされているプラグイン").
  // ExAV lists every loaded plugin (名前, 製作者, Ver., 連絡先, プラグイン名, プラグインディレクトリ) in a ListView
  // sorted by a column click. The browser lists the content sets the server selected (bundled and optional) with
  // their identity, then every plugin with the set holding it and its dependencies (P9-13-A01–A03). Each set's row
  // opens its plugin-set.xml credits and notices in the reader's language.
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import { bundledIdentity, bundledManifests, bundledPluginRows, initialPluginSort, loadPackCatalog, nextPluginSort,
    packPluginRows, pluginColumns, sortPlugins, type BundledCatalogPlugins, type PluginColumn, type PluginRow } from './lib/content-diagnostics.ts';
  import { creditFor, type PluginPack } from './lib/optional-content.ts';
  import { getActiveBundledPack } from './lib/content-profiles.ts';
  import { missingAssets, type MissingAsset } from './lib/missing-assets.ts';
  let { locale, packs, onclose }: { locale: Locale; packs: readonly PluginPack[]; onclose: () => void } = $props();
  const text = $derived(messages[locale]);
  let bundled = $state<BundledCatalogPlugins>(), optional = $state<{ pack: PluginPack; rows: PluginRow[] }[]>([]);
  let failed = $state(false), sort = $state(initialPluginSort);
  type CreditedSet = Pick<PluginPack, 'credits' | 'notices'>;
  const bundledPack = getActiveBundledPack();
  const bundledCredits: CreditedSet | undefined = bundledPack?.credits ? { credits: bundledPack.credits, notices: bundledPack.notices ?? [] } : undefined;
  let credited = $state<CreditedSet>();
  // P10-10: media this page could not load. Their objects draw as a red X placeholder; sounds are silent.
  let missing = $state<readonly MissingAsset[]>([]);
  $effect(() => missingAssets.subscribe(entries => { missing = entries; }));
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
</script>

{#snippet creditsButton(set: CreditedSet)}
  <div class="set-credits"><button type="button" aria-haspopup="dialog" data-testid="content-set-credits" onclick={() => { credited = set; }}>{creditFor(set, locale).button}</button></div>
{/snippet}

<DecisionModal title={text.installedPluginsTitle} oncancel={onclose} widest>
  <section aria-labelledby="content-sets-title" data-testid="content-sets">
    <h3 id="content-sets-title">{text.pluginsSetsHeading}</h3>
    <div class="content-set" data-testid="content-set-bundled" data-pack={bundledIdentity.id}>
      <dl class="details">
        <div><dt>{text.pluginsBundledSet}</dt><dd>{bundledIdentity.id} {bundledIdentity.version}</dd></div>
        <div><dt>{text.pluginsSetSource}</dt><dd>ExAV {bundledManifests.engineVersion} · {bundledManifests.sourceRevision}</dd></div>
      </dl>
      {#if bundledCredits}{@render creditsButton(bundledCredits)}{/if}
    </div>
    {#each packs as pack (pack.id)}
      <div class="content-set" data-testid="content-set-optional" data-pack={pack.id}>
        <dl class="details">
          <div><dt>{text.pluginsOptionalSet}</dt><dd>{pack.id} {pack.version}</dd></div>
          <div><dt>{text.pluginsSetProfile}</dt><dd>{pack.profile}</dd></div>
          <div><dt>{text.pluginsSetSource}</dt><dd>{pack.sourceRevision}</dd></div>
          <div><dt>{text.pluginsSetCatalog}</dt><dd class="hash">{pack.catalogHash}</dd></div>
        </dl>
        {@render creditsButton(pack)}
      </div>
    {:else}
      <p class="hint" data-testid="content-base-only">{text.pluginsBaseOnly}</p>
    {/each}
  </section>
  <section aria-labelledby="plugin-list-title">
    <h3 id="plugin-list-title">{text.pluginsListHeading.replace('{count}', rows.length.toLocaleString(locale))}</h3>
    {#if failed}<p role="alert" data-testid="plugins-unavailable">{text.pluginsUnavailable}</p>
    {:else if !bundled}<p role="status">{text.pluginsLoading}</p>
    {:else}
      <!-- Keyboard focus lets readers scroll the wide table sideways on narrow screens. -->
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <div class="table-scroll" tabindex="0" role="region" aria-labelledby="plugin-list-title">
        <table data-testid="plugin-list">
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
    {/if}
  </section>
  {#if missing.length}
    <section aria-labelledby="missing-assets-title" data-testid="missing-assets">
      <h3 id="missing-assets-title">{text.pluginsMissingHeading.replace('{count}', missing.length.toLocaleString(locale))}</h3>
      <p class="hint">{text.pluginsMissingHint}</p>
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <div class="table-scroll" tabindex="0" role="region" aria-labelledby="missing-assets-title">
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
      </div>
    </section>
  {/if}
  {#snippet actions()}
    <button class="primary" onclick={onclose}>{text.closeDialog}</button>
  {/snippet}
</DecisionModal>
{#if credited}
  <DecisionModal title={creditFor(credited, locale).title} oncancel={() => { credited = undefined; }} wide>
    <p class="credits-text">{creditFor(credited, locale).text}</p>
    {#each credited.notices as notice}<p><a href={notice.url} target="_blank" rel="noopener noreferrer">{notice.path}</a></p>{/each}
    {#snippet actions()}<button class="primary" onclick={() => { credited = undefined; }}>{text.closeDialog}</button>{/snippet}
  </DecisionModal>
{/if}

<style>
  h3 { margin-block: 8px 4px; }
  .content-set { margin-block: 4px 12px; }
  .content-set .details { margin-block: 0 4px; }
  .content-set dt { flex: 0 0 auto; max-width: 40%; }
  .content-set dd { flex: 1 1 0; margin: 0; min-width: 0; text-align: end; }
  .set-credits { display: flex; justify-content: flex-end; }
  .credits-text { white-space: pre-wrap; overflow-wrap: anywhere; }
  .hash { font-family: ui-monospace, monospace; font-size: .85em; overflow-wrap: anywhere; }
  .table-scroll { overflow: auto; max-height: 50vh; border: 1px solid var(--border); }
  [data-testid='missing-assets'] .table-scroll { max-height: 25vh; }
  .file { font-family: ui-monospace, monospace; font-size: .85em; }
  table { border-collapse: collapse; width: 100%; }
  th, td { padding: .15rem .4rem; text-align: start; white-space: nowrap; vertical-align: top; }
  thead th { position: sticky; top: 0; background: var(--ui-window-background); }
  tbody th { font-weight: normal; }
  tbody tr:nth-child(even) { background: color-mix(in srgb, currentColor 5%, transparent); }
  button.link { background: none; border: none; padding: 0; font-weight: 700; color: inherit; cursor: pointer; min-height: var(--target, 24px); text-align: start; white-space: nowrap; }
</style>
