<script lang="ts">
  // The card of a signal that holds trains, or of a monitoring point.
  import { messages } from './lib/localization.ts';
  import { anyOccupied, linkedPoints, watchingSignals, type SignalRule } from './lib/train-signals.ts';
  import type { Position, SignalStatus } from './generated/contracts.ts';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  let { model, view, position, rule, disabled, onlink }: { model: ShellModel; view: ShellState; position: Position; rule: SignalRule; disabled: boolean; onlink: () => void } = $props();
  const text = $derived(messages[view.locale]);
  const points = $derived(rule === 'passmonitorsignal' ? linkedPoints(view.read, position) : []);
  const occupied = $derived(anyOccupied(view.read, points));
  const signals = $derived(rule === 'monitoringpoint' ? watchingSignals(view.read, position) : []);
  let result = $state.raw<SignalStatus>(), failed = $state(false);
  const trains = $derived(new Map(view.read?.mixed?.fleet?.trains.map(t => [t.id, t.name])));
  const name = (id: string) => trains.get(id) ?? `#${id}`;
  const identity = $derived(rule === 'blocksystemsignal' && view.connection === 'ready' && view.read ? JSON.stringify([view.read.worldEpoch, position.x, position.y, position.z]) : undefined);
  $effect(() => {
    const key = identity; result = undefined; failed = false;
    if (!key) return;
    const [expectedWorldEpoch, x, y, z] = JSON.parse(key) as [string, number, number, number];
    const controller = new AbortController(); let timer: ReturnType<typeof setTimeout> | undefined;
    async function refresh() {
      try { const value = await model.signalStatus({ expectedWorldEpoch, signal: { x, y, z } }, controller.signal); if (!controller.signal.aborted) { result = value; failed = false; } }
      catch { if (!controller.signal.aborted) failed = true; }
      if (!controller.signal.aborted) timer = setTimeout(refresh, 500);
    }
    void refresh();
    return () => { controller.abort(); clearTimeout(timer); };
  });
  const waiting = $derived(result?.trainId && result.waitingFor.length ? text.signalWaitingFor.replace('{train}', () => name(result!.trainId!))
    .replace('{others}', () => new Intl.ListFormat(view.locale, { type: 'conjunction' }).format(result!.waitingFor.map(name))) : undefined);
</script>
<section class="signal-information" data-testid="signal-information" data-rule={rule}>
  {#if rule === 'blocksystemsignal'}
    {#if result}
      <p data-testid="signal-state">{waiting ?? (result.trainId ? text.signalMayGo.replace('{train}', () => name(result!.trainId!)) : text.signalNoTrain)}</p>
      {#if !result.complete}<p class="warning" data-testid="signal-no-end">{text.signalNoEnd}</p>{/if}
      <dl class="details"><div><dt>{text.signalCars}</dt><dd data-testid="signal-cars">{result.cars}</dd></div></dl>
    {:else if failed}<p role="status">{text.signalStatusUnavailable}</p>{/if}
  {:else if rule === 'passmonitorsignal'}
    <dl class="details"><div><dt>{text.signalLinkedPoints}</dt><dd data-testid="signal-points">{points.length}</dd></div></dl>
    <p data-testid="signal-state" class:warning={!points.length}>{text[!points.length ? 'signalLinkNone' : occupied ? 'signalMonitorPasses' : 'signalMonitorHolds']}</p>
    {#if view.role !== 'observer'}<button {disabled} onclick={onlink}>{text.signalLink}</button>{/if}
  {:else}
    <dl class="details"><div><dt>{text.signalPointSignals}</dt><dd data-testid="signal-watchers">{signals.length}</dd></div></dl>
    {#if !signals.length}<p class="warning" data-testid="signal-state">{text.signalPointNone}</p>{/if}
  {/if}
</section>
<style>
  .warning { color: var(--danger); font-weight: 600; }
</style>
