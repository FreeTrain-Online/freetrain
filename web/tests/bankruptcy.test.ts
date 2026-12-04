import assert from 'node:assert/strict';
import {parseMessageValue,immutable,applyDelta} from '../src/lib/protocol.ts';
import {snapshotRead} from '../src/lib/live-mixed-state.ts';
import {bankruptcyAvailable,bankruptcyMessageKey,createRescueTracker,currentBankruptcyIncrement,defaultBankruptcyIncrement,
 isOfferedIncrement,loadBankruptcyMessage,offeredBankruptcyIncrements,rescueNoticeText,saveBankruptcyMessage} from '../src/lib/bankruptcy.ts';
import {messages} from '../src/lib/localization.ts';
import fixtures from '../../doc/parity/economy-fixtures.json' with {type:'json'};
import type {AccountRescue,Delta,Snapshot} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// P8-08: the live projection's increment and rescue receipts, the per-browser
// message preference and one notification per rescuing booking (ECON-D006).
const read=async(name:string)=>JSON.parse(await Deno.readTextFile(new URL('./fixtures/economy-v13.json'+name,import.meta.url)));
const live=(value:unknown)=>immutable(snapshotRead(parseMessageValue(value) as Snapshot) as Snapshot) as ReadState;
const rescue=(sequence:string,over:Partial<AccountRescue>={}):AccountRescue=>({sequence,absoluteMinute:'0',operation:'stadiumReinforce',
 genre:'{2669F15B-66F2-4c77-8A48-1A20783EB9F5}',topUps:'1',increment:'10000000000',cashAfter:'9995000000',...over});
function memory(initial:Record<string,string>={},fail=false):Storage {
 const values=new Map(Object.entries(initial));
 return {getItem:k=>{if(fail)throw new Error('blocked');return values.get(k)??null;},setItem:(k,v)=>{if(fail)throw new Error('blocked');values.set(k,v);},
  removeItem:k=>{values.delete(k);},clear:()=>values.clear(),key:()=>null,get length(){return values.size;}} as Storage;
}

Deno.test('P8-02 bankruptcy settings: defaults and exactly the three offered increments',()=>{
 const cases=fixtures.groups.bankruptcySettings.cases;
 assert.equal(cases.length,6);
 for(const c of cases){
  assert.equal(String(c.expected.defaultIncrement),defaultBankruptcyIncrement);
  assert.equal(c.expected.defaultMessageFlag,true);
  if(c.input.stored===null)continue;
  assert.equal(isOfferedIncrement(String(c.input.stored)),c.expected.portAdmitted,c.id);
 }
 assert.deepEqual([...offeredBankruptcyIncrements],['10000000000','100000000000','1000000000000']);
});

Deno.test('the message flag is a per-browser preference, on by default and robust to storage failure',()=>{
 assert.equal(loadBankruptcyMessage(memory()),true);
 assert.equal(loadBankruptcyMessage(memory({[bankruptcyMessageKey]:'off'})),false);
 assert.equal(loadBankruptcyMessage(memory({[bankruptcyMessageKey]:'garbage'})),true);
 assert.equal(loadBankruptcyMessage(memory({},true)),true);
 const store=memory();assert.equal(saveBankruptcyMessage(false,store),true);assert.equal(loadBankruptcyMessage(store),false);
 assert.equal(saveBankruptcyMessage(true,memory({},true)),false);
});

Deno.test('live projection carries the increment and validated rescue receipts',async()=>{
 const base=live(await read('.before.json'));
 assert.equal(currentBankruptcyIncrement(base),'10000000000');assert(bankruptcyAvailable(base));
 assert.deepEqual(base.mixed!.rescues,[]);
 const good=await read('.before.json');const cursor=good.liveMixed.journalCursor,tick=good.tick;
 const ok=structuredClone(good);ok.liveMixed.rescues=[rescue(cursor,{absoluteMinute:tick})];
 assert(parseMessageValue(ok));
 for(const [name,mutate] of [
  ['missing increment',(m:any)=>{delete m.bankruptcyIncrement;}],
  ['missing rescues',(m:any)=>{delete m.rescues;}],
  ['unoffered increment',(m:any)=>{m.rescues=[rescue(cursor,{increment:'50000000000',cashAfter:'1'})];}],
  ['not minimal',(m:any)=>{m.rescues=[rescue(cursor,{cashAfter:'10000000000'})];}],
  ['beyond the cursor',(m:any)=>{m.rescues=[rescue(String(BigInt(cursor)+1n))];}],
  ['after the clock',(m:any)=>{m.rescues=[rescue(cursor,{absoluteMinute:String(BigInt(tick)+1n)})];}],
  ['order',(m:any)=>{m.rescues=[rescue(cursor),rescue('1')];}],
  ['too many',(m:any)=>{m.rescues=Array.from({length:17},(_,i)=>rescue(String(i+1)));}],
 ] as const){
  const bad=structuredClone(good);mutate(bad.liveMixed);
  assert.throws(()=>parseMessageValue(bad),undefined,name);
 }
 // The current setting is admitted even when it is not one of the offers.
 const current=structuredClone(good);current.liveMixed.bankruptcyIncrement='7';
 current.liveMixed.rescues=[rescue(cursor,{increment:'7',cashAfter:'6',topUps:'3'})];
 assert(parseMessageValue(current));
});

Deno.test('a patch replaces the increment and rescue list on the exact predecessor',async()=>{
 const base=live(await read('.before.json')),delta=parseMessageValue(await read('.delta.json')) as Delta;
 const next=applyDelta(base as never,delta)!;assert(next);
 assert.equal(next.mixed!.rescues,base.mixed!.rescues);
 const changed=structuredClone(delta);changed.mixedPatch!.bankruptcyIncrement='1000000000000';
 changed.mixedPatch!.rescues=[rescue(delta.mixedPatch!.journalCursor,{absoluteMinute:delta.tick,increment:'1000000000000',cashAfter:'999995000000'})];
 const patched=applyDelta(base as never,changed)!;assert(patched);
 assert.equal(currentBankruptcyIncrement(patched as ReadState),'1000000000000');
 assert.equal(patched.mixed!.rescues!.length,1);
 const unoffered=structuredClone(changed);unoffered.mixedPatch!.rescues![0].increment='3';
 assert.equal(applyDelta(base as never,unoffered),undefined);
});

Deno.test('receipts present on first sight are history; later ones notify once, oldest first',async()=>{
 const base=live(await read('.before.json')) as any;
 const at=(epoch:string,rescues:AccountRescue[])=>({...base,worldEpoch:epoch,mixed:{...base.mixed,rescues}}) as ReadState;
 const tracker=createRescueTracker();
 assert.deepEqual(tracker.observe(at('1',[rescue('3')])),[]);
 assert.deepEqual(tracker.observe(at('1',[rescue('3')])),[]);
 assert.deepEqual(tracker.observe(at('1',[rescue('3'),rescue('5'),rescue('6')])).map(r=>r.sequence),['5','6']);
 assert.deepEqual(tracker.observe(at('1',[rescue('5'),rescue('6')])),[]);
 // A new world (or reload) starts over without replaying its history.
 assert.deepEqual(tracker.observe(at('2',[rescue('9')])),[]);
 assert.deepEqual(tracker.observe(at('2',[rescue('9'),rescue('10')])).map(r=>r.sequence),['10']);
 assert.deepEqual(tracker.observe(undefined),[]);
});

Deno.test('one notice per rescuing booking names the count, increment and total in EN and JA',()=>{
 const r=rescue('4',{topUps:'2',increment:'10000000000',cashAfter:'0',genre:'{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}'});
 const en=rescueNoticeText(r,messages.en,'en'),ja=rescueNoticeText(r,messages.ja,'ja');
 assert.equal(en,'Bankrupt. Funds were increased to continue: 2 × ¥10,000,000,000 (¥20,000,000,000) for a Subsidiaries payment. Funds are now ¥0.');
 assert(ja.startsWith('破産しました。お金を増やして続行します'));
 assert(ja.includes('子会社')&&ja.includes('2回')&&ja.includes('¥20,000,000,000'));
});

Deno.test('durable accounts keep each rescue at its own increment after a change',async()=>{
 const durable=JSON.parse(await Deno.readTextFile(new URL('../../prototype/protocol/fixtures/snapshot-mixed.json',import.meta.url)));
 // The fixture's 18,000,000,000 spend was rescued once by 10^10; the setting is now 10^12.
 const changed=structuredClone(durable);changed.mixed.accounts.bankruptcyIncrement='1000000000000';
 assert(parseMessageValue(changed));
 // Any offered increment is a possible earlier setting: one 10^11 top-up from the
 // same remainder is a legal history (the increment is derived, not stored).
 const other=structuredClone(durable);other.mixed.accounts.transactions[0].cashAfter='97000000000';other.cash='97000000000';
 other.mixed.accounts.transactions[1].cashAfter='97000000000';
 assert(parseMessageValue(other));
 // Two 10^10 top-ups where one suffices is not the source loop.
 const forged=structuredClone(durable);forged.mixed.accounts.transactions[0].topUps='2';
 for(const e of forged.mixed.accounts.transactions)if(e.cashAfter==='7000000000')e.cashAfter='17000000000';forged.cash='17000000000';
 assert.throws(()=>parseMessageValue(forged));
 // A rescue by an unoffered, non-current increment (2 x 6.5 * 10^9) is refused.
 const unoffered=structuredClone(durable);unoffered.mixed.accounts.transactions[0].topUps='2';
 assert.throws(()=>parseMessageValue(unoffered));
 // Live-only members never appear on a durable projection.
 const mixedUp=structuredClone(durable);mixedUp.mixed.rescues=[];
 assert.throws(()=>parseMessageValue(mixedUp));
});

Deno.test('a settings-only delta revises the session without a geometry revision',async()=>{
 const base=live(await read('.before.json')) as any,template=await read('.delta.json');
 const m=base.mixed;
 const delta={...template,baseRevision:base.revision,revision:String(BigInt(base.revision)+1n),tick:base.tick,cash:base.cash,
  trains:[],stations:[],buildings:[],tracks:[],entities:[],terrain:{...template.terrain,cells:[],occupants:[]},
  mixedPatch:{geometryRevision:m.geometryRevision,nextEntityId:m.nextEntityId,journalCursor:m.journalCursor,bankruptcyIncrement:'100000000000'}};
 const next=applyDelta(base,parseMessageValue(delta) as Delta);
 assert(next);assert.equal(currentBankruptcyIncrement(next as ReadState),'100000000000');
 assert.equal(next.mixed!.voxels,base.mixed.voxels);
 // Any other mixed change still needs a geometry revision.
 const rescued={...delta,mixedPatch:{...delta.mixedPatch,rescues:[rescue(m.journalCursor,{absoluteMinute:base.tick})]}};
 assert.equal(applyDelta(base,parseMessageValue(rescued) as Delta),undefined);
});
