<script lang="ts">
  // Links a pass-monitor signal to its monitoring points: pick the signal, then points, then confirm.
  import { untrack } from 'svelte';
  import TaskReview from './TaskReview.svelte';
  import { messages } from './lib/localization.ts';
  import { linkedPoints, maximumSignalPoints, samePosition, samePositions, signalRuleAt, type SignalLinkDraft } from './lib/train-signals.ts';
  import type { Position } from './generated/contracts.ts';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  let { model, view, ondraft }: { model: ShellModel; view: ShellState; ondraft: (draft?: SignalLinkDraft) => void } = $props();
  const text = $derived(messages[view.locale]);
  const blocked = $derived(view.pending || view.connection !== 'ready' || view.role === 'observer' || view.feedback === 'unresolved');
  let signal = $state.raw<Position>(), points = $state.raw<Position[]>([]), problem = $state<'signalLinkPickSignal' | 'signalLinkPickPoints' | 'signalLinkLimit' | 'signalLinkChanged'>();
  // The links the draft started from. The server refuses the edit when another player has changed them since.
  let expected: Position[] = [], epoch: string | undefined, submitting = false;
  const changed = $derived(!!signal && !samePositions(points, linkedPoints(view.read, signal)));
  export function start(at: Position) {
    signal = { x: at.x, y: at.y, z: at.z }; expected = linkedPoints(view.read, at); points = [...expected]; epoch = view.read?.worldEpoch; problem = undefined;
  }
  export function cancel() { const had = !!signal; signal = undefined; points = []; problem = undefined; return had; }
  export function pick(at: Position) {
    if (blocked) return;
    const rule = signalRuleAt(view.read, at);
    problem = undefined;
    if (rule === 'passmonitorsignal' && !(signal && changed)) start(at);
    else if (!signal) problem = 'signalLinkPickSignal';
    else if (rule !== 'monitoringpoint') problem = 'signalLinkPickPoints';
    else if (points.some(p => samePosition(p, at))) points = points.filter(p => !samePosition(p, at));
    else if (points.length >= maximumSignalPoints) problem = 'signalLinkLimit';
    else points = [...points, { x: at.x, y: at.y, z: at.z }];
  }
  async function commit() {
    if (blocked || !signal || !changed) return;
    submitting = true;
    const accepted = await model.send({ kind: 'linkSignal', signal, expected, points } as Parameters<ShellModel['send']>[0]);
    submitting = false;
    if (accepted) cancel();
  }
  // Another player, or an edit of the track, can change the links or take a signal or point away.
  $effect(() => {
    const read = view.read;
    untrack(() => {
      if (!signal || submitting) return;
      if (view.connection !== 'ready' || view.role === 'observer' || read?.worldEpoch !== epoch) { cancel(); return; }
      if (signalRuleAt(read, signal) !== 'passmonitorsignal') { cancel(); problem = 'signalLinkChanged'; }
      else if (!samePositions(expected, linkedPoints(read, signal)) || points.some(p => signalRuleAt(read, p) !== 'monitoringpoint')) { start(signal); problem = 'signalLinkChanged'; }
    });
  });
  $effect(() => { ondraft(signal && { signal, points }); });
  $effect(() => () => ondraft());
</script>
<TaskReview {view} drafted={!!signal} oncancel={cancel} idle={!problem} help={text[signal ? 'signalLinkPickPoints' : 'signalLinkPickSignal']} testid="signal-link-status" problem={!!problem} status={problem ? text[problem] : ''}>
  {#if signal}<p data-testid="signal-link-count">{text.signalLinkedPoints}: {points.length}</p>{/if}
  {#snippet actions()}<button class="primary" disabled={blocked || !changed} onclick={commit}>{text.confirmSignalLink}</button>{/snippet}
</TaskReview>
