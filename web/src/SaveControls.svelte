<script lang="ts">
  import { onDestroy, untrack } from 'svelte';
  import ScrollFrame from './ScrollFrame.svelte';
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale, type Messages } from './lib/localization.ts';
  import { downloadSave, importRequest, listSaveSlots, maximumBytes, saveThumbnailUrl, saveStatus, saveRequest, SaveError, type ImportProgress, type ImportSource, type LegacyAnalysis, type SaveFeedback, type SaveSlot } from './lib/save-transfer.ts';
  import { openArchive } from './lib/save-archive.ts';
  import { confirmImport, discardImport, pendingImport, resumeImport, startImport, type RunningImport } from './lib/legacy-import.ts';
  import { diagnoseSave, readSaveIdentity, type Pack, type SaveDiagnosis, type SaveIdentity } from './lib/content-diagnostics.ts';
  import { formatMoney } from './lib/account-report.ts';
  import { formatGameTime } from './lib/game-time.ts';
  import { saveFormatVersion } from './lib/app-identity.ts';
  let { locale, epoch, disabled, onbusy, onmodal, onreport, ondrophandled, installed, droppedFile, slot = $bindable('slot1') }: { locale: Locale; epoch?: string; disabled: boolean; onbusy: (busy: boolean) => void; onmodal: () => void; onreport: (text: string) => void; ondrophandled: () => void; installed: readonly Pack[]; droppedFile?: File; slot?: string } = $props();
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
  let feedback = $state<SaveFeedback>('idle');
  let busy = $state(false);
  let slots = $state<SaveSlot[]>([]);
  let savingAvailable=$state(false),loadingAvailable=$state(false),availabilityKnown=$state(false);
  let startupError=$state<SaveFeedback|null>(null);
  let legacyImportBytes = $state(512 * 1024 * 1024);
  const legacyLimit = $derived(Math.max(1, Math.floor(legacyImportBytes / (1024 * 1024))).toLocaleString(locale));
  const feedbackText = $derived(feedback === 'idle' ? '' : text[feedback].replace('{limit}', legacyLimit));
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
    if (legacy.kind === 'partial' || (epoch && epoch !== legacyEpoch)) feedback = 'staleEpoch';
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
  const slotName = (id: string) => id === 'checkpoint' ? text.checkpoint : `${text.saveSlot} ${id.slice(-1)}`;
  const defaultSlots: SaveSlot[] = ['checkpoint', 'slot1', 'slot2', 'slot3'].map(id => ({ id, exists: false }));
  function slotLabel(item: SaveSlot) {
    if (!item.exists) return `${slotName(item.id)} (${text.emptySlot})`;
    if (item.id === 'checkpoint') return text.checkpoint;
    return item.preview ? item.preview.name?.trim() || text.unnamedWorld : slotName(item.id);
  }
  async function track<T>(title: string, run: (options: { onprogress: (progress: ImportProgress) => void; signal: AbortSignal }) => Promise<T>) {
    const controller = new AbortController();
    importing = { title, controller }; onmodal();
    try { return await run({ onprogress: progress => { if (importing?.controller === controller) importing = { ...importing, progress }; }, signal: controller.signal }); }
    finally { if (importing?.controller === controller) importing = undefined; }
  }
  /** Analyse; true when a candidate (importable or not) is shown, false on a refusal the caller explains. */
  async function analyse(source: ImportSource, quiet = false) {
    if (!epoch) return false;
    const captured = epoch;
    try {
      const analysis = await track(text.importAnalysing, options => importRequest('analyse', source, captured, locale, options));
      if (epoch !== captured || disabled) { feedback = 'staleEpoch'; return true; }
      legacyEpoch = captured; legacy = { kind: 'partial', source, name: typeof source === 'string' ? slotName(source) : source.name, analysis }; feedback = 'idle'; onmodal();
      return true;
    } catch (error) {
      const code = error instanceof SaveError ? error.code : 'saveFailed';
      if (quiet && code === 'incompatibleSave') return false;
      feedback = code; return true;
    }
  }
  /** Follows a legacy import to its analysis. Its conversion may take minutes, so the world it will replace is
   * the one at the end. */
  async function analyseLegacy(begin: () => RunningImport | undefined) {
    const run = begin();
    if (!run) return;
    watching = run;
    busy = true; onbusy(true); feedback = 'saving'; diagnosis = undefined;
    importing = { title: text.importAnalysing, progress: run.progress, controller: run.controller }; onmodal();
    run.onprogress = progress => { if (importing?.controller === run.controller) importing = { ...importing, progress }; };
    try {
      const analysis = await run.result;
      if (destroyed) return;
      feedback = 'idle';
      if (disabled || !epoch) resumed = false;
      else { legacyEpoch = epoch; legacy = { kind: 'legacy', name: run.name, analysis }; onmodal(); }
    } catch (error) { feedback = error instanceof SaveError ? error.code : 'saveFailed'; }
    finally {
      if (!destroyed) { importing = undefined; watching = undefined; busy = false; onbusy(false); }
    }
  }
  function declineLegacy() {
    if (legacy?.kind === 'legacy') discardImport();
    legacy = undefined;
  }
  async function chooseFile(file: File) {
    legacy = undefined; upload = undefined; stopping = undefined;
    let old = /\.(ftgd|ftgt)$/i.test(file.name);
    if (/\.zip$/i.test(file.name)) {
      if (busy || disabled) return;
      busy = true; onbusy(true); feedback = 'saving'; diagnosis = undefined;
      try { ({ file, legacy: old } = await openArchive(file, maximumBytes)); feedback = 'idle'; }
      catch (error) { feedback = error instanceof SaveError ? error.code : 'saveFailed'; return; }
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
    busy = true; onbusy(true); feedback = 'saving';
    try {
      const result = await track(text.importRunning, options => candidate.source
        ? importRequest('confirm', candidate.source, legacyEpoch!, locale, { ...options, digest: candidate.analysis.digest })
        : confirmImport(legacyEpoch!, candidate.analysis.digest, options.onprogress, options.signal));
      onreport(result.text); feedback = 'loaded'; await refresh(); onmodal();
    } catch (error) { feedback = error instanceof SaveError ? error.code : 'saveFailed'; }
    finally { busy = false; onbusy(false); }
  }
  /** D4: a save the plain load refused as incompatible may only have been written with other content. */
  async function analyseChanged(source: ImportSource) {
    busy = true; onbusy(true); feedback = 'saving';
    try { if (!await analyse(source, true)) feedback = 'incompatibleSave'; }
    finally { busy = false; onbusy(false); }
  }

  // P9-13 (MAN-A21/O10): a rejected upload is explained against this server's content before anything is
  // replaced; nothing is imported or converted. Cleared by the next save action.
  let diagnosis = $state<{ identity?: SaveIdentity; result?: SaveDiagnosis }>();
  async function explain(file: File) {
    const identity = await readSaveIdentity(file).catch(() => undefined);
    diagnosis = { identity, result: identity && diagnoseSave(identity, installed, saveFormatVersion) };
  }
  let confirmLoad = $state(false);
  let upload: File | undefined = $state();
  let confirmationEpoch = $state<string>();
  const selected = $derived(slots.find(item => item.id === slot));
  const preview = $derived(selected?.preview);
  const thumbnail = $derived(preview?.thumbnail ? saveThumbnailUrl(preview.thumbnail) : undefined);
  const savedAt = $derived(selected?.updatedAt ? new Date(selected.updatedAt) : undefined);
  let refreshSequence = 0;
  async function refresh() {
    const sequence = ++refreshSequence;
    try {
      const [value, status] = await Promise.all([listSaveSlots(), saveStatus()]);
      if (sequence !== refreshSequence) return;
      slots = value;
      availabilityKnown = true;
      savingAvailable = status.savingAvailable;
      loadingAvailable = status.loadingAvailable;
      startupError = status.startupError;
      legacyImportBytes = status.legacyImportBytes;
    } catch {
      if (sequence === refreshSequence) feedback = 'saveFailed';
    }
  }
  $effect(() => { if (confirmLoad && (disabled || epoch !== confirmationEpoch)) { feedback = epoch !== confirmationEpoch ? 'staleEpoch' : 'saveFailed'; confirmLoad = false; upload = undefined; } });
  function confirm() { confirmationEpoch = epoch; onmodal(); confirmLoad = true; }
  function checkOrConfirm() {
    if(busy||disabled||!availabilityKnown)return;
    if(loadingAvailable && upload) {
      const file=upload,capturedEpoch=epoch;
      busy=true;onbusy(true);feedback='saving';diagnosis=undefined;
      void saveRequest('validate',capturedEpoch!,file).then(()=>{
        if(upload===file&&epoch===capturedEpoch&&!disabled){feedback='idle';confirm();}
        else feedback='staleEpoch';
      }).catch(async error=>{feedback=error instanceof SaveError?error.code:'saveFailed';upload=undefined;if(feedback==='incompatibleSave')await explain(file);return feedback;})
        .finally(()=>{busy=false;onbusy(false);})
        .then(result=>{if(result==='incompatibleSave'&&diagnosis?.result?.verdict==='content')return analyseChanged(file);});
    }
    else if(loadingAvailable)confirm();
    else void act(()=>saveRequest(upload?'upload':`${slot}/load`,epoch!,upload),'loaded',upload?undefined:slot);
  }
  const cancel = () => { confirmLoad = false; upload = undefined; };
  $effect(() => { if (epoch && !disabled) { void refresh(); } });
  async function act(action: () => Promise<void>, outcome: SaveFeedback, changedSlot?: string) {
    if (busy || disabled) return;
    const file = upload;
    busy = true; onbusy(true); feedback = 'saving'; confirmLoad = false; diagnosis = undefined;
    try { await action(); feedback = outcome; await refresh(); }
    catch (error) { feedback = error instanceof SaveError ? error.code : 'saveFailed'; if (feedback === 'incompatibleSave' && file) await explain(file); }
    finally { busy = false; onbusy(false); upload = undefined; }
    // D4: a stored slot written before a content revision is analysed like an uploaded one.
    if (feedback === 'incompatibleSave' && !file && changedSlot) await analyseChanged(changedSlot);
  }
</script>
<div class="save-controls">
  {#if !savingAvailable}<p data-testid="saving-unavailable">{text.savingUnavailable}</p>{/if}
  {#if startupError}<p data-testid="startup-save-error" role="alert">{text[startupError]}</p>{/if}
  <label for="save-slot">{text.saveSlot}</label>
  <div class="form-actions save-actions">
    <select id="save-slot" bind:value={slot} disabled={busy || disabled} onchange={() => { confirmLoad = false; upload = undefined; }}>
      {#each slots.length ? slots : defaultSlots as item (item.id)}
        <option value={item.id} title={slotName(item.id)}>{slotLabel(item)}</option>
      {/each}
    </select>
    <div class="form-actions slot-buttons">
      <button class="primary" disabled={busy || disabled || !savingAvailable || slot === 'checkpoint'} onclick={() => act(() => saveRequest(`${slot}/save`, epoch!), 'saved')}>{text.saveGame}</button>
      <button disabled={busy || disabled || !selected?.exists} onclick={() => { upload = undefined; checkOrConfirm(); }}>{text.loadGame}</button>
      <button disabled={busy || disabled || !savingAvailable} onclick={() => act(downloadSave, 'saved')}>{text.downloadSave}</button>
    </div>
  </div>
  {#if availabilityKnown}
    <section class="save-details" aria-labelledby="save-details-heading" data-testid="save-details">
      <h3 id="save-details-heading">{text.saveDetails} · {slotName(slot)}</h3>
      {#if selected?.exists}
        <div class="save-preview">
          {#if thumbnail}<img src={thumbnail} alt={text.saveMinimap} />{/if}
          <dl class="details">
            {#if preview}
              <div><dt>{text.worldName}</dt><dd>{preview.name?.trim() || text.unnamedWorld}</dd></div>
              {#if preview.author}<div><dt>{text.worldAuthor}</dt><dd>{preview.author}</dd></div>{/if}
              <div><dt>{text.saveDimensions}</dt><dd>{preview.width} × {preview.height} × {preview.levels}</dd></div>
              {#if preview.cash != null}<div><dt>{text.cash}</dt><dd>{formatMoney(preview.cash, locale)}</dd></div>{/if}
              {#if preview.absoluteMinute != null}<div><dt>{text.time}</dt><dd>{formatGameTime(preview.absoluteMinute, locale, true)}</dd></div>{/if}
              {#if preview.trains != null}<div><dt>{text.saveTrainCount}</dt><dd>{preview.trains.toLocaleString(locale)}</dd></div>{/if}
              {#if preview.stations != null}<div><dt>{text.saveStationCount}</dt><dd>{preview.stations.toLocaleString(locale)}</dd></div>{/if}
            {/if}
            {#if savedAt && Number.isFinite(savedAt.getTime())}
              <div><dt>{text.saveUpdatedAt}</dt><dd><time datetime={savedAt.toISOString()}>{savedAt.toLocaleString(locale, { dateStyle: 'medium', timeStyle: 'short' })}</time></dd></div>
            {/if}
          </dl>
        </div>
        {#if preview?.description}<ScrollFrame style="margin-block-start:6px" watch={preview.description}><p class="save-description">{preview.description}</p></ScrollFrame>{/if}
        {#if !preview}<p class="hint">{text.saveDetailsUnavailable}</p>{/if}
      {:else}
        <p class="hint">{text.saveSlotEmpty}</p>
      {/if}
    </section>
  {/if}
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
      <p>{text.sharedReplacement}</p><p>{upload?.name ?? (selected ? slotLabel(selected) : slotName(slot))}</p>
      {#snippet actions()}
        <button class="primary" disabled={busy || disabled || epoch !== confirmationEpoch} onclick={() => act(() => saveRequest(upload ? 'upload' : `${slot}/load`, confirmationEpoch!, upload), 'loaded', upload ? undefined : slot)}>{text.confirmLoad}</button>
        <button onclick={cancel}>{text.cancel}</button>
      {/snippet}
    </DecisionModal>
  {/if}
  <p data-testid="save-feedback" aria-live="polite">{feedbackText}</p>
  {#if diagnosis && feedback === 'incompatibleSave'}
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
  {/if}
</div>

<style>
  .save-actions { margin-block-start: 2px; gap: 6px; }
  .save-actions select { flex: 1 1 160px; max-inline-size: 100%; text-overflow: ellipsis; }
  .slot-buttons { flex: 0 0 auto; max-inline-size: 100%; }
  .slot-buttons button { white-space: nowrap; }
  .save-details { border-block: 1px solid var(--border); margin-block: 10px; padding-block: 8px; }
  .save-details h3 { margin: 0 0 6px; }
  .save-details p { margin: 0; }
  .save-preview { display: flex; flex-wrap: wrap; align-items: flex-start; gap: 8px 12px; }
  .save-preview img { inline-size: 128px; block-size: 110px; object-fit: contain; object-position: center; image-rendering: pixelated; }
  .save-preview dl { flex: 1 1 200px; margin: 0; }
  .save-preview dt { flex-shrink: 0; max-inline-size: 45%; }
  .save-preview dd { text-align: end; }
  .save-details .save-description { max-block-size: 9em; overflow: auto; white-space: pre-line; overflow-wrap: anywhere; }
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
