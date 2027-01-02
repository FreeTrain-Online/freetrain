<script lang="ts">
  import { onDestroy, tick, untrack } from 'svelte';
  import ScrollFrame from './ScrollFrame.svelte';
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale, type Messages } from './lib/localization.ts';
  import { downloadSave, importRequest, listSaveSlots, maximumBytes, readSlot, saveThumbnailUrl, saveNewSlot, saveStatus, saveRequest, SaveError, type ImportProgress, type ImportSource, type LegacyAnalysis, type SaveFailure, type SaveSlot } from './lib/save-transfer.ts';
  import { openArchive } from './lib/save-archive.ts';
  import { confirmImport, discardImport, pendingImport, resumeImport, startImport, type RunningImport } from './lib/legacy-import.ts';
  import { diagnoseSave, readSaveIdentity, type Pack, type SaveDiagnosis, type SaveIdentity } from './lib/content-diagnostics.ts';
  import { formatMoney } from './lib/account-report.ts';
  import { formatGameTime } from './lib/game-time.ts';
  import { saveFormatVersion } from './lib/app-identity.ts';
  let { locale, epoch, disabled, onbusy, onmodal, onreport, ondrophandled, installed, droppedFile }: { locale: Locale; epoch?: string; disabled: boolean; onbusy: (busy: boolean) => void; onmodal: () => void; onreport: (text: string) => void; ondrophandled: () => void; installed: readonly Pack[]; droppedFile?: File } = $props();
  const text = $derived(messages[locale]);
  // The object kinds the server counts in an import analysis.
  const countNames = {
    track:'saveCountTrack', signals:'saveCountSignals', stations:'saveCountStations', platforms:'saveCountPlatforms',
    trains:'saveCountTrains', cars:'saveCountCars', roads:'saveCountRoads', land:'saveCountLand',
    structures:'saveCountStructures', sites:'saveCountSites', PlacedObject:'saveCountObjectPlacedObject',
    Voxel:'saveCountObjectVoxel', DerivedVoxel:'saveCountObjectDerivedVoxel', Signal:'saveCountObjectSignal',
    Road:'saveCountObjectRoad', Accessory:'saveCountObjectAccessory', Land:'saveCountObjectLand',
    Fence:'saveCountObjectFence', Bell:'saveCountObjectBell', Station:'saveCountObjectStation',
    Platform:'saveCountObjectPlatform', Listener:'saveCountObjectListener', Structure:'saveCountObjectStructure',
    ConstructionSite:'saveCountObjectConstructionSite', Subsidiary:'saveCountObjectSubsidiary',
    Train:'saveCountObjectTrain', TrainController:'saveCountObjectTrainController',
    TransactionHistory:'saveCountObjectTransactionHistory', Debt:'saveCountObjectDebt',
    BankInstrument:'saveCountObjectBankInstrument', SearchPlan:'saveCountObjectSearchPlan',
    DevelopmentPlan:'saveCountObjectDevelopmentPlan', ClockEntry:'saveCountObjectClockEntry',
    RepeatedTimer:'saveCountObjectRepeatedTimer', fleet:'saveCountFleet', city:'saveCountCity',
    definitions:'saveCountDefinitions',
  } as const satisfies Record<string, keyof Messages>;
  const countName = (key: string) => Object.hasOwn(countNames, key) ? text[countNames[key as keyof typeof countNames]] : key;
  // Shown in a popup until it is closed. Success needs no message: the list or the game shows it.
  let failure = $state<SaveFailure>(), failureDetail = $state<string>();
  let busy = $state(false);
  let slots = $state<SaveSlot[]>([]);
  let slot = $state<string>();
  let maximumSlots = $state(0);
  let list = $state<HTMLElement>(), details = $state<HTMLElement>(), newButton = $state<HTMLButtonElement>();
  let savingAvailable=$state(false),loadingAvailable=$state(false),availabilityKnown=$state(false);
  let startupError=$state<SaveFailure|null>(null);
  let legacyImportBytes = $state(512 * 1024 * 1024);
  const legacyLimit = $derived(Math.max(1, Math.floor(legacyImportBytes / (1024 * 1024))).toLocaleString(locale));
  const failureText = $derived(failure ? text[failure].replace('{limit}', legacyLimit) : '');
  function dismiss() { failure = undefined; failureDetail = undefined; diagnosis = undefined; }
  function fail(error: unknown) {
    const code = error instanceof SaveError ? error.code : 'saveFailed';
    failure = code === 'importCancelled' ? undefined : code;
    failureDetail = code === 'invalidSave' ? (error as SaveError).detail : undefined;
    return code;
  }
  $effect(() => { if (failure && !busy) untrack(onmodal); });
  // P10-08/09: one analyse → confirm flow for legacy ExAV files (jobs, without a source) and (D4) current-format saves
  // written with other content, uploaded or in a server slot. The analysis shows what is kept and omitted
  // before anything is replaced.
  let legacy = $state<{ kind: 'legacy' | 'partial'; source?: ImportSource; name: string; analysis: LegacyAnalysis }>();
  let legacyEpoch = $state<string>();
  // The running request: its phase (upload, then the server's), and the abort that cancels it. Cancel is
  // offered until the server reports "apply", when the replacement is already in the host's hands.
  let importing = $state<{ title: string; progress?: ImportProgress; controller: AbortController }>();
  let handledDrop: File | undefined;
  $effect(() => { if (droppedFile && droppedFile !== handledDrop) { const file = droppedFile; handledDrop = file; resumed = true; ondrophandled(); void chooseFile(file); } });
  $effect(() => {
    if (!legacy || (!disabled && epoch === legacyEpoch)) return;
    // The server keeps a converted import. It is offered again once this page can act on it.
    if (legacy.kind === 'partial' || (epoch && epoch !== legacyEpoch)) failure = 'staleEpoch';
    legacy = undefined;
  });
  // An import of this tab outlives the panel, the connection and the page (legacy-import.ts).
  let resumed = false, destroyed = false, watching: RunningImport | undefined;
  $effect(() => {
    if (disabled || !epoch) { resumed = false; return; }
    untrack(() => {
      if (resumed || busy || legacy) return;
      resumed = true;
      if (pendingImport()) void analyseLegacy(resumeImport);
    });
  });
  onDestroy(() => {
    destroyed = true;
    if (watching) { watching.onprogress = undefined; onbusy(false); }
  });
  const slotName = (id: string) => id === 'checkpoint' ? text.checkpoint : `${text.saveSlot} ${id.slice('slot'.length)}`;
  const worldName = (item: SaveSlot) => item.preview ? item.preview.name?.trim() || text.unnamedWorld : slotName(item.id);
  const slotTitle = (item: SaveSlot) => item.preview ? `${slotName(item.id)} · ${worldName(item)}` : slotName(item.id);
  async function track<T>(title: string, run: (options: { onprogress: (progress: ImportProgress) => void; signal: AbortSignal }) => Promise<T>) {
    const controller = new AbortController();
    importing = { title, controller }; onmodal();
    try { return await run({ onprogress: progress => { if (importing?.controller === controller) importing = { ...importing, progress }; }, signal: controller.signal }); }
    finally { if (importing?.controller === controller) importing = undefined; }
  }
  /** D4: a save the plain load refused as incompatible may only have been written with other content. Then the
   * candidate (importable or not) replaces the failure. Returns the code of a new refusal. */
  async function analyseChanged(source: ImportSource) {
    if (!epoch) return;
    const captured = epoch;
    try {
      const analysis = await track(text.importAnalysing, options => importRequest('analyse', source, captured, locale, options));
      if (epoch !== captured || disabled) { failure = 'staleEpoch'; return; }
      legacyEpoch = captured; legacy = { kind: 'partial', source, name: typeof source === 'string' ? slotName(source) : source.name, analysis }; dismiss(); onmodal();
    } catch (error) { return fail(error); }
  }
  /** Follows a legacy import to its analysis. Its conversion may take minutes, so the world it will replace is
   * the one at the end. */
  async function analyseLegacy(begin: () => RunningImport | undefined) {
    const run = begin();
    if (!run) return;
    watching = run;
    busy = true; onbusy(true); dismiss();
    importing = { title: text.importAnalysing, progress: run.progress, controller: run.controller }; onmodal();
    run.onprogress = progress => { if (importing?.controller === run.controller) importing = { ...importing, progress }; };
    try {
      const analysis = await run.result;
      if (destroyed) return;
      if (disabled || !epoch) resumed = false;
      else { legacyEpoch = epoch; legacy = { kind: 'legacy', name: run.name, analysis }; onmodal(); }
    } catch (error) { fail(error); }
    finally {
      if (!destroyed) { importing = undefined; watching = undefined; busy = false; onbusy(false); }
    }
  }
  function declineLegacy() {
    if (legacy?.kind === 'legacy') discardImport();
    legacy = undefined;
  }
  async function chooseFile(file: File) {
    legacy = undefined; upload = undefined; stopping = undefined; dismiss();
    let old = /\.(ftgd|ftgt)$/i.test(file.name);
    if (/\.zip$/i.test(file.name)) {
      if (busy || disabled) return;
      busy = true; onbusy(true);
      try { ({ file, legacy: old } = await openArchive(file, maximumBytes)); }
      catch (error) { fail(error); return; }
      finally { busy = false; onbusy(false); }
      if (destroyed) return;
    }
    if (old) {
      if (busy || disabled || !epoch) return;
      confirmLoad = false; stopping = file; substitute = { trains: false, objects: false }; onmodal();
      return;
    }
    upload = file; checkOrConfirm();
  }
  // Converting stops the shared game, so the Owner agrees before the file is sent.
  let stopping = $state<File>();
  // Missing content is removed unless the Owner asks for something similar, for each file anew.
  let substitute = $state({ trains: false, objects: false });
  function startLegacy() {
    const file = stopping, captured = epoch, replace = { ...substitute };
    stopping = undefined;
    if (!file || !captured || busy || disabled) return;
    void analyseLegacy(() => startImport(file, captured, locale, Math.min(maximumBytes, legacyImportBytes), replace));
  }
  async function importLegacy() {
    if (!legacy || busy || disabled || epoch !== legacyEpoch || !legacy.analysis.importable) return;
    const candidate = legacy;
    legacy = undefined;
    busy = true; onbusy(true); dismiss();
    try {
      const result = await track(text.importRunning, options => candidate.source
        ? importRequest('confirm', candidate.source, legacyEpoch!, locale, { ...options, digest: candidate.analysis.digest })
        : confirmImport(legacyEpoch!, candidate.analysis.digest, options.onprogress, options.signal));
      onreport(result.text); await refresh(); onmodal();
    } catch (error) { fail(error); }
    finally { busy = false; onbusy(false); }
  }

  // P9-13 (MAN-A21/O10): a rejected upload or slot is explained against this server's content before anything is
  // replaced; nothing is imported or converted. Cleared by the next save action.
  let diagnosis = $state<{ identity?: SaveIdentity; result?: SaveDiagnosis }>();
  async function explain(source: ImportSource) {
    const save = typeof source === 'string' ? await readSlot(source).catch(() => undefined) : source;
    if (!save) return;
    const identity = await readSaveIdentity(save).catch(() => undefined);
    diagnosis = { identity, result: identity && diagnoseSave(identity, installed, saveFormatVersion) };
  }
  let confirmLoad = $state(false);
  let upload: File | undefined = $state();
  let confirmationEpoch = $state<string>();
  const cards = $derived(slots.map(item => {
    const savedAt = item.updatedAt ? new Date(item.updatedAt) : undefined;
    return { item, savedAt: savedAt && Number.isFinite(savedAt.getTime()) ? savedAt : undefined,
      thumbnail: item.preview?.thumbnail ? saveThumbnailUrl(item.preview.thumbnail) : undefined };
  }));
  const selectedCard = $derived(cards.find(card => card.item.id === slot && card.item.exists));
  const selected = $derived(selectedCard?.item);
  const preview = $derived(selected?.preview);
  const slotsFull = $derived(slots.filter(item => item.id !== 'checkpoint').length >= maximumSlots);
  let refreshSequence = 0;
  async function refresh() {
    const sequence = ++refreshSequence;
    try {
      const [value, status] = await Promise.all([listSaveSlots(), saveStatus()]);
      if (sequence !== refreshSequence) return;
      slots = value;
      // The panel opens with the checkpoint selected. Later readings of the list leave the selection alone.
      if (!availabilityKnown && value.some(item => item.id === 'checkpoint' && item.exists)) slot = 'checkpoint';
      availabilityKnown = true;
      savingAvailable = status.savingAvailable;
      loadingAvailable = status.loadingAvailable;
      startupError = status.startupError;
      legacyImportBytes = status.legacyImportBytes;
      maximumSlots = status.maximumSlots;
    } catch {
      if (sequence === refreshSequence) failure ??= 'saveFailed';
    }
  }
  $effect(() => { if (confirmLoad && (disabled || epoch !== confirmationEpoch)) { failure = epoch !== confirmationEpoch ? 'staleEpoch' : 'saveFailed'; confirmLoad = false; upload = undefined; } });
  function confirm() { confirmationEpoch = epoch; onmodal(); confirmLoad = true; }
  function checkOrConfirm() {
    if(busy||disabled||!availabilityKnown)return;
    if(loadingAvailable && upload)void validate(upload,epoch!);
    else if(loadingAvailable)confirm();
    else void act(()=>saveRequest(upload?'upload':`${slot}/load`,epoch!,upload),upload?undefined:slot);
  }
  async function validate(file: File, captured: string) {
    busy = true; onbusy(true); dismiss();
    try {
      await saveRequest('validate', captured, file);
      if (upload === file && epoch === captured && !disabled) confirm();
      else failure = 'staleEpoch';
    } catch (error) {
      upload = undefined;
      if (fail(error) === 'incompatibleSave') {
        await explain(file);
        if (diagnosis?.result?.verdict === 'content') await analyseChanged(file);
      }
    } finally { busy = false; onbusy(false); }
  }
  const cancel = () => { confirmLoad = false; upload = undefined; };
  $effect(() => { if (epoch && !disabled) { void refresh(); } });
  /** Runs a save action and reads the list again; true when both succeeded. */
  async function act(action: () => Promise<unknown>, changedSlot?: string) {
    if (busy || disabled) return false;
    const file = upload;
    busy = true; onbusy(true); confirmLoad = false; dismiss();
    try { await action(); await refresh(); return !failure; }
    catch (error) {
      const code = fail(error);
      if (code === 'missingSave') await refresh(); // Deleted elsewhere since the list was read.
      else if (code === 'incompatibleSave' && file) await explain(file);
      // D4: a stored slot written before a content revision is analysed like an uploaded one.
      else if (code === 'incompatibleSave' && changedSlot && await analyseChanged(changedSlot) === 'incompatibleSave') await explain(changedSlot);
      return false;
    } finally { busy = false; onbusy(false); upload = undefined; }
  }
  async function select(id: string) {
    slot = id; confirmLoad = false; upload = undefined;
    await tick();
    // In a narrow panel the details are below the list.
    details?.scrollIntoView({ block: 'nearest' });
  }
  async function saveNew() {
    await act(async () => { slot = await saveNewSlot(epoch!); });
    await tick();
    list?.querySelector('[aria-pressed="true"]')?.scrollIntoView({ block: 'nearest' });
  }
  let deleting = $state<SaveSlot>();
  async function deleteSlot({ id }: SaveSlot) {
    const cardButtons = () => [...list?.querySelectorAll<HTMLButtonElement>('button.save-card') ?? []];
    const index = cardButtons().findIndex(button => button.dataset.slot === id);
    deleting = undefined;
    const deleted = await act(async () => { await saveRequest(`${id}/delete`, epoch!); slot = undefined; });
    await tick();
    // The Delete button is disabled now, so the card in this place takes the focus. Nothing is selected.
    if (deleted) (cardButtons()[index] ?? cardButtons().at(-1) ?? newButton)?.focus();
  }
</script>
{#snippet time(savedAt: Date)}<time datetime={savedAt.toISOString()}>{savedAt.toLocaleString(locale, { dateStyle: 'medium', timeStyle: 'short' })}</time>{/snippet}
{#snippet picture(thumbnail?: string)}<span class="save-thumbnail">{#if thumbnail}<img src={thumbnail} alt="" />{/if}</span>{/snippet}
{#snippet explanation(diagnosis: { identity?: SaveIdentity; result?: SaveDiagnosis })}
  <section class="save-diagnosis" aria-labelledby="save-diagnosis-title" data-testid="save-diagnosis" data-verdict={diagnosis.result?.verdict ?? 'unreadable'}>
    <h3 id="save-diagnosis-title">{text.saveDiagnosisHeading}</h3>
    {#if !diagnosis.identity || !diagnosis.result}<p>{text.saveDiagnosisUnreadable}</p>
    {:else}
      {@const id = diagnosis.identity}
      {@const result = diagnosis.result}
      <dl class="details">
        <div><dt>{text.aboutSaveFormat}</dt><dd data-testid="save-diagnosis-format">{id.saveVersion ?? '—'}</dd></div>
        <div><dt>{text.aboutWorldRules}</dt><dd>{id.ruleset ? `${id.ruleset} · ${id.contentVersion ?? '—'}` : '—'}</dd></div>
      </dl>
      {#if result.packs.length}
        <ul class="save-diagnosis-packs" aria-label={text.aboutRequiredContent}>
          {#each result.packs as p}
            <li data-pack={p.pack.id} data-status={p.status}><span class="pack-id">{p.pack.id} {p.pack.version}</span>:
              {p.status === 'installed' ? text.saveDiagnosisPackInstalled : p.status === 'missing' ? text.saveDiagnosisPackMissing
                : text.saveDiagnosisPackOtherVersion.replace('{installed}', p.installed.map(q => q.version).join(', '))}</li>
          {/each}
        </ul>
      {/if}
      <p data-testid="save-diagnosis-verdict">{result.verdict === 'format'
        ? text[result.format === 'older' ? 'saveDiagnosisFormatOlder' : 'saveDiagnosisFormatNewer'].replace('{save}', String(id.saveVersion)).replace('{current}', String(saveFormatVersion))
        : result.verdict === 'rules' ? text.saveDiagnosisRules.replace('{rules}', `${id.ruleset} · ${id.contentVersion ?? '—'}`)
        : result.verdict === 'content' ? text.saveDiagnosisContent : text.saveDiagnosisContents}</p>
    {/if}
  </section>
{/snippet}
<div class="save-controls">
  {#if !savingAvailable}<p data-testid="saving-unavailable">{text.savingUnavailable}</p>{/if}
  {#if startupError}<p data-testid="startup-save-error" role="alert">{text[startupError]}</p>{/if}
  <div class="save-browser">
    <div class="save-slots">
      <ScrollFrame><ul class="save-list" aria-label={text.savedGames} bind:this={list}>
        {#each cards as { item, savedAt, thumbnail } (item.id)}
          <li>
            {#if item.exists}
              <button class="save-card" data-slot={item.id} title={slotTitle(item)} aria-pressed={selected?.id === item.id} disabled={busy || disabled} onclick={() => void select(item.id)}>
                {@render picture(thumbnail)}
                <span class="save-summary">
                  {#if item.id === 'checkpoint'}<span class="save-kind">{text.checkpoint}</span>{/if}
                  {#if item.preview || item.id !== 'checkpoint'}<strong>{worldName(item)}</strong>{/if}
                  {#if savedAt}{@render time(savedAt)}{/if}
                </span>
              </button>
            {:else}
              <div class="save-card save-placeholder" data-slot={item.id}>
                {@render picture()}
                <span class="save-summary"><span class="save-kind">{text.checkpoint}</span><span>{text.noCheckpoint}</span></span>
              </div>
            {/if}
          </li>
        {/each}
      </ul></ScrollFrame>
      <button class="save-new" bind:this={newButton} disabled={busy || disabled || !savingAvailable || slotsFull} aria-describedby={availabilityKnown && slotsFull ? 'save-slots-full' : undefined} onclick={() => void saveNew()}>{text.saveNewSlot}</button>
      {#if availabilityKnown && slotsFull}<p class="hint" id="save-slots-full">{text.slotLimit}</p>{/if}
    </div>
    <section class="save-details" aria-labelledby="save-details-heading" data-testid="save-details" bind:this={details}>
      <h3 id="save-details-heading" title={selected && slotTitle(selected)}>{selected ? worldName(selected) : text.saveDetails}</h3>
      {#if selected}
        <div class="save-preview">
          {#if selectedCard?.thumbnail}<img src={selectedCard.thumbnail} alt={text.saveMinimap} />{/if}
          <dl class="details">
            {#if preview}
              <div><dt>{text.worldAuthor}</dt><dd>{preview.author || '—'}</dd></div>
              <div><dt>{text.saveDimensions}</dt><dd>{preview.width} × {preview.height} × {preview.levels}</dd></div>
              {#if preview.cash != null}<div><dt>{text.cash}</dt><dd>{formatMoney(preview.cash, locale)}</dd></div>{/if}
              {#if preview.absoluteMinute != null}<div><dt>{text.time}</dt><dd>{formatGameTime(preview.absoluteMinute, locale, true)}</dd></div>{/if}
              {#if preview.trains != null}<div><dt>{text.saveTrainCount}</dt><dd>{preview.trains.toLocaleString(locale)}</dd></div>{/if}
              {#if preview.stations != null}<div><dt>{text.saveStationCount}</dt><dd>{preview.stations.toLocaleString(locale)}</dd></div>{/if}
            {/if}
            {#if selectedCard?.savedAt}<div><dt>{text.saveUpdatedAt}</dt><dd>{@render time(selectedCard.savedAt)}</dd></div>{/if}
            {#if preview && !preview.description}<div><dt>{text.worldDescription}</dt><dd>—</dd></div>{/if}
          </dl>
        </div>
        {#if preview?.description}<p class="save-description-label">{text.worldDescription}</p><ScrollFrame watch={preview.description}><p class="save-description">{preview.description}</p></ScrollFrame>{/if}
        {#if !preview}<p class="hint">{text.saveDetailsUnavailable}</p>{/if}
      {:else}
        <p class="hint">{text.selectSave}</p>
      {/if}
      <div class="form-actions slot-buttons">
        <button class="primary" disabled={busy || disabled || !savingAvailable || !selected || selected.id === 'checkpoint'} onclick={() => act(() => saveRequest(`${slot}/save`, epoch!))}>{text.saveGame}</button>
        <button disabled={busy || disabled || !selected} onclick={() => { upload = undefined; checkOrConfirm(); }}>{text.loadGame}</button>
        <button disabled={busy || disabled || !selected || selected.id === 'checkpoint'} onclick={() => { onmodal(); deleting = selected; }}>{text.deleteSlot}</button>
        <button disabled={busy || disabled || !selected} onclick={() => act(() => downloadSave(selected!.id))}>{text.downloadSave}</button>
      </div>
    </section>
  </div>
  <label class="field upload-field">{text.uploadSave}<input type="file" accept=".json,.ftgd,.ftgt,.zip,application/json,application/zip" aria-describedby="upload-save-help" disabled={busy || disabled || !availabilityKnown} onchange={event => {
    const file = event.currentTarget.files?.[0]; if (file) void chooseFile(file); event.currentTarget.value = '';
  }} /></label>
  <p class="hint" id="upload-save-help">{text.uploadSaveFormats}</p>
  {#if stopping}
    <DecisionModal title={text.legacyStopTitle} oncancel={() => { stopping = undefined; }}>
      <p>{stopping.name}</p><p>{text.legacyStopHint}</p>
      <p>{text.legacySubstituteHint}</p>
      <label class="substitute"><input type="checkbox" bind:checked={substitute.trains} disabled={busy || disabled} />{text.legacySubstituteTrains}</label>
      <label class="substitute"><input type="checkbox" bind:checked={substitute.objects} disabled={busy || disabled} />{text.legacySubstituteObjects}</label>
      {#snippet actions()}
        <button class="primary" disabled={busy || disabled} onclick={startLegacy}>{text.legacyStart}</button>
        <button onclick={() => { stopping = undefined; }}>{text.cancel}</button>
      {/snippet}
    </DecisionModal>
  {/if}
  {#if legacy}
    {@const candidate = legacy}
    <DecisionModal title={candidate.kind === 'legacy' ? text.legacyImportTitle : text.changedContentTitle} oncancel={declineLegacy}>
      <p>{candidate.name}</p>
      {#if candidate.kind === 'partial'}<p>{text.changedContentHint}</p>{/if}
      {#if candidate.analysis.importable}<p>{text.legacyImportWarning}</p>{:else}<p role="alert">{text.changedContentBlocked}</p>{/if}
      <ScrollFrame><div class="legacy-counts"><h3>{text.legacyKept}</h3><ul>{#each candidate.analysis.kept as item}<li>{countName(item.key)}: {item.count}</li>{/each}</ul></div></ScrollFrame>
      {#if candidate.analysis.substituted?.length}
        <ScrollFrame><div class="legacy-counts"><h3>{text.legacySubstituted}</h3><ul>{#each candidate.analysis.substituted as item}<li>{countName(item.key)}: {item.count}</li>{/each}</ul></div></ScrollFrame>
      {/if}
      <ScrollFrame><div class="legacy-counts"><h3>{text.legacyOmitted}</h3><ul>{#each candidate.analysis.removed as item}<li>{countName(item.key)}: {item.count}</li>{:else}<li>{text.legacyNothingOmitted}</li>{/each}</ul></div></ScrollFrame>
      {#snippet actions()}
        {#if candidate.analysis.importable}
          <button class="primary" disabled={busy || disabled || epoch !== legacyEpoch} onclick={importLegacy}>{candidate.kind === 'legacy' ? text.legacyImport : text.confirmLoad}</button>
        {:else}
          <!-- Read the report first: {@const candidate} follows legacy, so it is undefined once legacy is cleared. -->
          <button onclick={() => { const report = candidate.analysis.text; legacy = undefined; onreport(report); }}>{text.legacyReportTitle}</button>
        {/if}
        <button onclick={declineLegacy}>{text.cancel}</button>
      {/snippet}
    </DecisionModal>
  {/if}
  {#if importing}
    {@const current = importing}
    {@const applying = current.progress?.phase === 'apply'}
    <DecisionModal title={current.title} oncancel={() => { if (!applying) current.controller.abort(); }}>
      <p aria-live="polite" data-testid="import-phase">{current.progress ? (text[`importPhase_${current.progress.phase}` as keyof typeof text] ?? current.progress.phase) : text.importStarting}{current.progress?.step ? ` (${text.importStep.replace('{step}', String(current.progress.step)).replace('{steps}', String(current.progress.steps))})` : ''}</p>
      <progress class="import-progress" max="1" value={current.progress?.fraction ?? 0} aria-label={current.title}></progress>
      <p class="hint">{applying ? text.importApplying : text.importCancelHint}</p>
      {#snippet actions()}<button disabled={applying} onclick={() => current.controller.abort()}>{text.cancel}</button>{/snippet}
    </DecisionModal>
  {/if}
  {#if confirmLoad}
    <DecisionModal title={text.replaceWorld} oncancel={cancel}>
      <p>{text.sharedReplacement}</p><p>{upload?.name ?? (selected ? slotTitle(selected) : '')}</p>
      {#snippet actions()}
        <button class="primary" disabled={busy || disabled || epoch !== confirmationEpoch} onclick={() => act(() => saveRequest(upload ? 'upload' : `${slot}/load`, confirmationEpoch!, upload), upload ? undefined : slot)}>{text.confirmLoad}</button>
        <button onclick={cancel}>{text.cancel}</button>
      {/snippet}
    </DecisionModal>
  {/if}
  {#if deleting}
    {@const target = deleting}
    <DecisionModal title={text.deleteSlotTitle} oncancel={() => { deleting = undefined; }}>
      <p>{slotTitle(target)}</p>
      {#if selectedCard?.savedAt}<p>{text.saveUpdatedAt}: {@render time(selectedCard.savedAt)}</p>{/if}
      <p>{text.deleteSlotHint}</p>
      {#snippet actions()}
        <button class="primary" disabled={busy || disabled} onclick={() => void deleteSlot(target)}>{text.deleteSlot}</button>
        <button onclick={() => { deleting = undefined; }}>{text.cancel}</button>
      {/snippet}
    </DecisionModal>
  {/if}
  <p data-testid="save-feedback" aria-live="polite">{busy ? text.saving : ''}</p>
  {#if failure && !busy}
    <DecisionModal title={text.errorTitle} wide={diagnosis !== undefined} oncancel={dismiss}>
      <p data-testid="save-error" role="alert">{failureText}</p>
      {#if failureDetail}<p class="hint">{text.errorDetailsLabel}: <span lang="en" data-testid="save-error-detail">{failureDetail}</span></p>{/if}
      {#if diagnosis && failure === 'incompatibleSave'}{@render explanation(diagnosis)}{/if}
      {#snippet actions()}<button class="primary" onclick={dismiss}>{text.close}</button>{/snippet}
    </DecisionModal>
  {/if}
</div>

<style>
  /* Side by side in a wide panel, otherwise the list above the details. */
  .save-browser { container-type: inline-size; display: flex; flex-wrap: wrap; gap: 8px 12px; margin-block-end: 10px; padding-block-end: 10px; border-block-end: 1px solid var(--border); }
  .save-slots { flex: 1 1 240px; }
  .save-list { list-style: none; margin: 0; padding: 4px; border: 1px solid var(--border); overflow: hidden auto; overscroll-behavior: contain; scroll-padding-block: 4px;
    /* Always the same number of 66px cards with their gaps, however many saves there are; less only where that would fill the screen. */
    --cards: 4; block-size: min(calc(var(--cards) * 70px - 4px + 10px), 60vh); }
  .save-list li + li { margin-block-start: 4px; }
  .save-card { display: flex; align-items: center; gap: 8px; inline-size: 100%; block-size: 66px; padding: 4px; text-align: start; }
  .save-card[aria-pressed="true"] { outline: 2px solid var(--focus); outline-offset: -2px; }
  .save-placeholder { border: 1px dashed var(--border); color: var(--muted); }
  .save-thumbnail { flex: 0 0 64px; block-size: 56px; background: #17241e22; }
  .save-thumbnail img { display: block; inline-size: 100%; block-size: 100%; object-fit: contain; image-rendering: pixelated; }
  .save-summary { flex: 1; display: grid; grid-template-columns: minmax(0, 1fr); }
  /* One line each, so that every card has the same size. The tooltip has the whole name. */
  .save-summary > * { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .save-kind { font-size: 12px; }
  .save-new { inline-size: 100%; margin-block-start: 6px; }
  #save-slots-full { margin-block: 4px 0; }
  .slot-buttons { flex-wrap: wrap; margin-block-start: 8px; }
  .slot-buttons button { white-space: nowrap; }
  .save-details { flex: 1 1 300px; min-inline-size: 0; }
  .save-details h3 { margin: 0 0 6px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .save-details p { margin: 0; }
  .save-preview { display: flex; flex-wrap: wrap; align-items: flex-start; gap: 8px 12px; }
  .save-preview img { inline-size: 128px; block-size: 110px; object-fit: contain; object-position: center; image-rendering: pixelated; }
  .save-preview dl { flex: 1 1 200px; margin: 0; }
  .save-preview dt { flex-shrink: 0; max-inline-size: 45%; }
  .save-preview dd { text-align: end; }
  .save-details .save-description-label { margin-block-start: 6px; color: var(--muted); }
  .save-details .save-description { max-block-size: 9em; overflow: auto; white-space: pre-line; overflow-wrap: anywhere; }
  /* Side by side (240px + 12px + 300px), a fifth card fills the height of details with a full-length description,
     which takes the pixels left over, so that both columns end on the same line. */
  @container (min-width: 552px) {
    .save-list { --cards: 5; }
    .save-details .save-description { max-block-size: calc(9em + 30px); }
  }
  .upload-field { margin-block-end: 4px; }
  #upload-save-help { margin-block-start: 0; }
  [data-testid="save-feedback"]:empty { margin: 0; }

  .save-diagnosis h3 { margin-block: 8px 4px; }
  .save-diagnosis dt { flex: 0 0 auto; max-width: 40%; }
  .save-diagnosis dd { flex: 1 1 0; margin: 0; min-width: 0; overflow-wrap: anywhere; text-align: end; }
  .save-diagnosis-packs { margin: 4px 0; padding-inline-start: 1.2em; overflow-wrap: anywhere; }
  .substitute { display: flex; align-items: center; gap: 6px; }
  .legacy-counts { max-height: 18vh; overflow: auto; }
  .legacy-counts h3 { margin: 0; }
  .legacy-counts ul { margin-block: 4px; }
  .import-progress { inline-size: 100%; block-size: 1rem; }
</style>
