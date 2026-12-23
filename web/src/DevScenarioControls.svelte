<script lang="ts">
  import DecisionModal from './DecisionModal.svelte';
  import { messages, interpolate, type Locale } from './lib/localization.ts';
  import { activeJob, cancelDevScenario, DevScenarioError, jobFeedback, readDevScenarios, startDevScenario,
    type DevScenarioFeedback, type DevScenarioJob, type DevScenarioOffer } from './lib/dev-scenarios.ts';
  // Shown only when the server offers developer scenarios; otherwise renders nothing.
  // The build is a server job: this browser may keep playing or leave while it runs.
  let { locale, epoch, disabled, onmodal }: { locale: Locale; epoch?: string; disabled: boolean; onmodal: () => void } = $props();
  const text = $derived(messages[locale]);
  let offer = $state<DevScenarioOffer>();
  let size = $state('small'), seed = $state<number | undefined>(), complete = $state(true);
  let job = $state<DevScenarioJob>(), feedback = $state<DevScenarioFeedback>('idle'), confirmation = $state(false), requesting = $state(false);
  const active = $derived(Boolean(job && activeJob(job)));
  const sizeKeys: Record<string, 'devScenarioSmall' | 'devScenarioMedium' | 'devScenarioLarge'> =
    { small: 'devScenarioSmall', medium: 'devScenarioMedium', large: 'devScenarioLarge' };
  const sizeLabel = (id: string | null) => id && sizeKeys[id] ? text[sizeKeys[id]] : id ?? '';
  const valid = $derived(Boolean(offer?.sizes.includes(size)) && Number.isInteger(seed) && seed! >= -2147483648 && seed! <= 2147483647);
  const message = $derived(feedback === 'idle' ? '' : feedback === 'devScenarioBuilding'
    ? interpolate(text.devScenarioBuilding, { size: sizeLabel(job?.size ?? size), percent: Math.round(100 * (job?.progress ?? 0)) })
    : text[feedback]);
  $effect(() => {
    const controller = new AbortController();
    void readDevScenarios(controller.signal).then(result => {
      if (controller.signal.aborted || !result) return;
      offer = result; seed = result.defaultSeed; size = result.sizes[0] ?? size;
      // Follow a build that is already running (another tab or Owner started it).
      if (activeJob(result.job)) { job = result.job; feedback = jobFeedback(result.job); }
    });
    return () => controller.abort();
  });
  // Poll while a build runs; the loaded world itself arrives over the session.
  $effect(() => {
    if (!active) return;
    const controller = new AbortController();
    const timer = setInterval(() => void readDevScenarios(controller.signal).then(result => {
      if (controller.signal.aborted || !result) return;
      job = result.job; feedback = jobFeedback(result.job);
    }), 500);
    return () => { clearInterval(timer); controller.abort(); };
  });
  async function build() {
    confirmation = false;
    if (disabled || active || requesting || !valid || !epoch) return;
    requesting = true;
    try { job = await startDevScenario({ size, seed: seed!, complete, epoch }); feedback = jobFeedback(job); }
    catch (error) { feedback = error instanceof DevScenarioError ? error.code : 'devScenarioFailed'; }
    finally { requesting = false; }
  }
  async function cancel() {
    try { job = await cancelDevScenario(); feedback = jobFeedback(job); }
    catch (error) { feedback = error instanceof DevScenarioError ? error.code : 'devScenarioFailed'; }
  }
</script>
{#if offer}
  <section data-testid="dev-scenarios">
    <h3>{text.devScenarioTitle}</h3>
    <p class="hint">{text.devScenarioHelp}</p>
    <fieldset disabled={disabled || active || requesting}>
      <label class="field">{text.devScenarioSize}<select aria-label={text.devScenarioSize} bind:value={size}>{#each offer.sizes as id}<option value={id}>{sizeLabel(id)}</option>{/each}</select></label>
      <label class="field">{text.devScenarioSeed}<input type="number" min="-2147483648" max="2147483647" step="1" bind:value={seed}/></label>
      <label class="check"><input type="checkbox" bind:checked={complete}/>{text.devScenarioComplete}</label>
    </fieldset>
    <div class="form-actions">
      <button disabled={disabled || active || requesting || !valid || !epoch} onclick={() => { onmodal(); confirmation = true; }}>{text.devScenarioBuild}</button>
      {#if job?.state === 'building'}<button disabled={disabled} onclick={cancel}>{text.cancel}</button>{/if}
    </div>
    {#if active && job}<progress aria-label={message} max="1" value={job.state === 'loading' ? undefined : job.progress}></progress>{/if}
    <p aria-live="polite" data-testid="dev-scenario-feedback">{message}</p>
  </section>
{/if}
{#if confirmation}
  <DecisionModal title={text.devScenarioConfirm} oncancel={() => { confirmation = false; }}>
    <p>{text.devScenarioReplacement}</p>
    <p>{sizeLabel(size)} · {text.devScenarioSeed}: {seed} · {complete ? text.devScenarioCompleted : text.devScenarioUnfinished}</p>
    {#snippet actions()}<button class="primary" disabled={disabled || active || requesting} onclick={build}>{text.devScenarioBuild}</button><button onclick={() => { confirmation = false; }}>{text.cancel}</button>{/snippet}
  </DecisionModal>
{/if}
<style>section{margin-top:1rem;border-top:1px solid var(--border);padding-top:.5rem}fieldset{border:0;padding:0;min-width:0}input[type=number],select{max-width:100%;box-sizing:border-box}.check{display:flex;align-items:center;gap:.35rem;min-height:44px}progress{width:100%}</style>
