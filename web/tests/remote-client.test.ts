import { applyDelta, parseMessage } from '../src/lib/protocol.ts';
import { isImmutable } from '../src/lib/immutable-sharing.ts';
import fixture from '../../protocol/fixtures/snapshot.json' with { type: 'json' };
import removal from '../../protocol/fixtures/delta-removal.json' with { type: 'json' };
import type { Delta, Snapshot } from '../src/generated/contracts.ts';
import {connectRefusal, reconnectSchedule, sessionCloseReason} from '../src/lib/session-close.ts';
import { locales } from '../src/lib/localization.ts';
import { railwayReasons } from '../src/lib/railway-edit.ts';
function assert(condition: unknown): asserts condition { if (!condition) throw new Error('Assertion failed'); }
Deno.test('delta applies complete scalar/entity/track changes immutably with explicit removals', () => {
  const state = structuredClone(fixture) as Snapshot;
  const changed = { ...removal, paused: false,
    removed: { ...removal.removed, trackPositions: [], entityIds: [] },
  } as Delta;
  const result = applyDelta(state, changed)!;
  assert(result.revision === '1' && !result.paused);
  assert(isImmutable(result) && isImmutable(result.tracks));
  assert(state.revision === '0' && state.paused);
});
Deno.test('money limit (ECON-D033) is a halt reason and rejection code with text in every locale', () => {
  const halted = parseMessage(JSON.stringify({ ...removal, paused: true, haltReason: 'moneyLimit' })) as Delta;
  assert(applyDelta(structuredClone(fixture) as Snapshot, halted)!.haltReason === 'moneyLimit');
  const rejected = parseMessage(JSON.stringify({ type: 'rejected', requestId: 'r1', code: 'moneyLimit', arguments: {} }));
  assert(rejected.type === 'rejected' && rejected.code === 'moneyLimit');
  assert(railwayReasons.moneyLimit === 'moneyLimit');
  const full = parseMessage(JSON.stringify({ type: 'rejected', requestId: 'r2', code: 'worldObjectLimit', arguments: {} }));
  assert(full.type === 'rejected' && full.code === 'worldObjectLimit' && railwayReasons.worldObjectLimit === 'worldObjectLimit');
  for (const locale of Object.values(locales))
    assert(locale.messages.moneyLimit.includes('9,223,372,036,854,775,807') && locale.messages.haltMoneyLimit.trim().length > 0);
});
Deno.test('host halt reason parses, applies with its delta and clears when a later delta omits it', () => {
  const state = structuredClone(fixture) as Snapshot;
  const halted = parseMessage(JSON.stringify({ ...removal, paused: true, haltReason: 'cityConsumerUnavailable' })) as Delta;
  const result = applyDelta(state, halted)!;
  assert(result.paused && result.haltReason === 'cityConsumerUnavailable');
  const resumed = applyDelta(result, { ...removal, baseRevision: result.revision, revision: '2', paused: false } as Delta)!;
  assert(!resumed.paused && resumed.haltReason === undefined);
  let rejected = false; try { parseMessage(JSON.stringify({ ...removal, haltReason: 'unknown' })); } catch { rejected = true; }
  assert(rejected);
});
Deno.test('missing base, wrong epoch, and nonadvancing delta require snapshot resync', () => {
  const state = structuredClone(fixture) as Snapshot;
  for (const patch of [{ baseRevision: '99' }, { worldEpoch: '2' }, { revision: '0' }]) {
    assert(applyDelta(state, { ...removal, ...patch } as Delta) === undefined);
  }
});
Deno.test('runtime wire validation rejects numeric loss, unknown fields, and unsupported messages', () => {
  for (const value of [{ ...fixture, cash: 9007199254740992 }, { ...fixture, extra: true }, { type: 'join', protocolVersion: 2 }, { ...removal, cash: '9223372036854775808' }]) {
    let rejected = false; try { parseMessage(JSON.stringify(value)); } catch { rejected = true; }
    assert(rejected);
  }
  assert(parseMessage(JSON.stringify(fixture)).type === 'snapshot');
  assert(parseMessage(JSON.stringify(removal)).type === 'delta');
});
Deno.test('rejected packet diagnostics identify the schema field without including payload values',()=>{
 const value={type:'accepted',requestId:'DO_NOT_ECHO_REQUEST_CONTENT',worldEpoch:1,sequence:'1',tick:'0',revision:'0'};
 let reason='';try{parseMessage(JSON.stringify(value));}catch(error){reason=(error as Error).message;}
 assert(reason.includes('(accepted)')&&reason.includes('/worldEpoch')&&reason.includes('string'));
 assert(!reason.includes(value.requestId));
 for(const type of ['constructor','toString','DO_NOT_ECHO_REQUEST_CONTENT']) {
  let rejected='';try{parseMessage(JSON.stringify({type}));}catch(error){rejected=(error as Error).message;}
  assert(rejected==='Invalid protocol message');
 }
});
Deno.test('an early command can receive a synchronizing rejection without invalidating the session', () => {
  const receipt = parseMessage(JSON.stringify({
    type: 'rejected', requestId: 'early-command', code: 'synchronizing', arguments: {},
  }));
  assert(receipt.type === 'rejected' && receipt.code === 'synchronizing');
});
Deno.test('session close reasons stay within the browser UTF-8 limit and preserve complete characters',()=>{
 for(const source of ['ASCII '.repeat(100),'列車'.repeat(100),'🚆'.repeat(100),'reason\nwith\rcontrols\tend']) {
  const reason=sessionCloseReason(source);assert(new TextEncoder().encode(reason).length<=123);
  assert(!/[\r\n\t\uFFFD]/u.test(reason));
  assert(new TextDecoder('utf-8',{fatal:true}).decode(new TextEncoder().encode(reason))===reason);
 }
 assert(sessionCloseReason('commandAcknowledgementTimeout/controllerInput')==='commandAcknowledgementTimeout/controllerInput');
});
Deno.test('failure backoff grows to its cap and resets only after ten seconds of readiness',()=>{
  let attempts=0;const delays=[];
  for(let i=0;i<8;i++){const next=reconnectSchedule(attempts,1500);delays.push(next.delay);attempts=next.attempts;}
  assert(delays.join()==='250,500,1000,2000,4000,5000,5000,5000');
  const reset=reconnectSchedule(attempts,10_000);assert(reset.delay===250&&reset.attempts===1);
  const unready=reconnectSchedule(3,undefined);assert(unready.delay===2000&&unready.attempts===4);
});
Deno.test('only the refusal close codes explain why a connection was refused',()=>{
  assert(connectRefusal(4003)==='participantConnected'&&connectRefusal(4004)==='sessionFull');
  for(const code of [1000,1006,4001,4002])assert(connectRefusal(code)===undefined);
});
Deno.test('planned profile re-bootstraps reconnect promptly and never escalate the failure backoff',()=>{
  // Repeated whole-profile save loads, each ready for well under ten seconds.
  let attempts=0;
  for(let i=0;i<10;i++){const next=reconnectSchedule(attempts,1000,true);assert(next.delay===250);attempts=next.attempts;}
  assert(attempts===0);
  // A later genuine failure still starts the ordinary backoff.
  assert(reconnectSchedule(attempts,1000).delay===250&&reconnectSchedule(5,1000).delay===5000);
});
