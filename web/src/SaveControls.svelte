<script lang="ts">
  import DecisionModal from './DecisionModal.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { downloadSave, listSaveSlots, saveStatus, saveRequest, SaveError, type SaveFeedback, type SaveSlot } from './lib/save-transfer.ts';
  import { diagnoseSave, readSaveIdentity, type Pack, type SaveDiagnosis, type SaveIdentity } from './lib/content-diagnostics.ts';
  import { saveFormatVersion } from './lib/app-identity.ts';
  let { locale, epoch, disabled, onbusy, onmodal, installed, slot = $bindable('slot1') }: { locale: Locale; epoch?: string; disabled: boolean; onbusy: (busy: boolean) => void; onmodal: () => void; installed: readonly Pack[]; slot?: string } = $props();
  const text = $derived(messages[locale]);
  let feedback = $state<SaveFeedback>('idle');
  let busy = $state(false);
  let slots = $state<SaveSlot[]>([]);
  let savingAvailable=$state(false),loadingAvailable=$state(false),availabilityKnown=$state(false);
  let startupError=$state<SaveFeedback|null>(null);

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
  const refresh = () => Promise.all([listSaveSlots(),saveStatus()]).then(([value,status]) => {
    slots=value;availabilityKnown=true;savingAvailable=status.savingAvailable;loadingAvailable=status.loadingAvailable;startupError=status.startupError;
  }).catch(() => { feedback = 'saveFailed'; });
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
      }).catch(async error=>{feedback=error instanceof SaveError?error.code:'saveFailed';upload=undefined;if(feedback==='incompatibleSave')await explain(file);})
        .finally(()=>{busy=false;onbusy(false);});
    }
    else if(loadingAvailable)confirm();
    else void act(()=>saveRequest(upload?'upload':`${slot}/load`,epoch!,upload),'loaded');
  }
  const cancel = () => { confirmLoad = false; upload = undefined; };
  $effect(() => { if (epoch && !disabled) { void refresh(); } });
  async function act(action: () => Promise<void>, outcome: SaveFeedback) {
    if (busy || disabled) return;
    const file = upload;
    busy = true; onbusy(true); feedback = 'saving'; confirmLoad = false; diagnosis = undefined;
    try { await action(); feedback = outcome; await refresh(); }
    catch (error) { feedback = error instanceof SaveError ? error.code : 'saveFailed'; if (feedback === 'incompatibleSave' && file) await explain(file); }
    finally { busy = false; onbusy(false); upload = undefined; }
  }
</script>
<div class="save-controls">
  <p class="hint">{text.loadHint}</p><p class="hint" id="saves-help">{text.savesHint}</p>
  {#if !savingAvailable}<p data-testid="saving-unavailable">{text.savingUnavailable}</p>{/if}
  {#if startupError}<p data-testid="startup-save-error" role="alert">{text[startupError]}</p>{/if}
  <div class="form-actions" aria-describedby="saves-help">
    <label>{text.saveSlot}<select aria-label={text.saveSlot} bind:value={slot} disabled={busy || disabled} onchange={() => { confirmLoad = false; upload = undefined; }}>
      {#each ['slot1','slot2','slot3','checkpoint'] as id}<option value={id}>{id === 'checkpoint' ? text.checkpoint : `${text.saveSlot} ${id.slice(-1)}`}{slots.find(item => item.id === id)?.exists ? '' : ` (${text.emptySlot})`}</option>{/each}
    </select></label>
    <button class="primary" disabled={busy || disabled || !savingAvailable || slot === 'checkpoint'} onclick={() => act(() => saveRequest(`${slot}/save`, epoch!), 'saved')}>{text.saveGame}</button>
    <button disabled={busy || disabled || !selected?.exists} onclick={() => { upload = undefined; checkOrConfirm(); }}>{text.loadGame}</button>
    <button disabled={busy || disabled || !savingAvailable} onclick={() => act(downloadSave, 'saved')}>{text.downloadSave}</button>
    <label class="field">{text.uploadSave}<input type="file" accept=".json,application/json" disabled={busy || disabled || !availabilityKnown} onchange={event => {
      upload = event.currentTarget.files?.[0]; if (upload) checkOrConfirm(); event.currentTarget.value = '';
    }} /></label>
  </div>
  {#if confirmLoad}
    <DecisionModal title={text.replaceWorld} oncancel={cancel}>
      <p>{text.sharedReplacement}</p><p>{upload?.name ?? (slot === 'checkpoint' ? text.checkpoint : `${text.saveSlot} ${slot.slice(-1)}`)}</p>
      {#snippet actions()}
        <button class="primary" disabled={busy || disabled || epoch !== confirmationEpoch} onclick={() => act(() => saveRequest(upload ? 'upload' : `${slot}/load`, confirmationEpoch!, upload), 'loaded')}>{text.confirmLoad}</button>
        <button onclick={cancel}>{text.cancel}</button>
      {/snippet}
    </DecisionModal>
  {/if}
  <p data-testid="save-feedback" aria-live="polite">{feedback === 'idle' ? '' : text[feedback]}</p>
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
              <li data-pack={p.pack.id} data-status={p.status}><span class="pack-id">{p.pack.id} {p.pack.version}</span> <span class="hash">{p.pack.catalogHash}</span>:
                {p.status === 'installed' ? text.saveDiagnosisPackInstalled : p.status === 'missing' ? text.saveDiagnosisPackMissing
                  : p.status === 'otherVersion' ? text.saveDiagnosisPackOtherVersion.replace('{installed}', p.installed.map(q => q.version).join(', ')) : text.saveDiagnosisPackOtherCatalog}</li>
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
  .save-diagnosis h3 { margin-block: 8px 4px; }
  .save-diagnosis dt { flex: 0 0 auto; max-width: 40%; }
  .save-diagnosis dd { flex: 1 1 0; margin: 0; min-width: 0; overflow-wrap: anywhere; text-align: end; }
  .save-diagnosis-packs { margin: 4px 0; padding-inline-start: 1.2em; overflow-wrap: anywhere; }
  .hash { font-family: ui-monospace, monospace; font-size: .85em; }
</style>
