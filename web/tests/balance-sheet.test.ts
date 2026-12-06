import assert from 'node:assert/strict';
import contract from '../../prototype/protocol/fixtures/balance-sheet.json' with {type:'json'};
import record from '../../doc/parity/economy-balance-sheet.json' with {type:'json'};
import save from './fixtures/balance-sheet-v14.json' with {type:'json'};
import {parseBalanceSheet} from '../src/lib/protocol.ts';
import {assetLines,assetRows,balanceSheetKey,balanceSheetQuery,liabilityRows} from '../src/lib/balance-sheet.ts';
import {messages} from '../src/lib/localization.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// P8-21: the fixture world is written by BalanceSheetTests (FREETRAIN_BALANCE_SHEET_OUTPUT);
// the record is scripts/economy-balance-sheet.py's prediction from that save alone.
type Mutable=Record<string,any>;
function read(changes?:(r:Mutable)=>void):ReadState {
 const m=save.mixed as Mutable;
 const r:Mutable={worldEpoch:'1',revision:save.revision,tick:save.clock.absoluteMinute,contentVersion:save.contentVersion,
  mixed:{journalCursor:String(m.accounts.transactions.length),economy:structuredClone(m.economy),fleet:structuredClone(m.fleet),
   city:{properties:structuredClone(m.city.properties),structures:structuredClone(m.city.structures),settings:structuredClone(m.city.settings),heatCallback:null}}};
 changes?.(r);return r as unknown as ReadState;
}

Deno.test('the shared contract fixture is the predicted open sheet, row by row',()=>{
 const p=parseBalanceSheet(contract);
 const open=record.sheets.open;
 assert.equal(p.observedMinute,String(open.minute));
 assert.deepEqual(assetRows(p).map(r=>[r.line,r.amount.toString(),r.count]),
  [['cash',open.cash,undefined],...assetLines.map(k=>[k,open[k].amount,open[k].count])]);
 assert.deepEqual(liabilityRows(p).map(r=>[r.line,r.amount.toString(),r.count]),[['loans',open.loans.amount,open.loans.count]]);
 assert.equal(p.assets,open.assets);assert.equal(p.net,open.net);
});

Deno.test('a sheet that does not add up, or a stale or malformed one, is refused',()=>{
 const bad:((p:Mutable)=>void)[]=[
  p=>{p.assets=(BigInt(p.assets)+1n).toString();},p=>{p.land.amount=(BigInt(p.land.amount)+1n).toString();},
  p=>{p.net=p.assets;},p=>{p.liabilities='0';},p=>{p.cash=1;},p=>{p.trains.count=-1;},p=>{p.deposits.amount='01';},
  p=>{p.query.latest=false;p.observedMinute=(BigInt(p.observedMinute)+1n).toString();},p=>{p.extra=1;}];
 for(const change of bad){const p=structuredClone(contract) as Mutable;change(p);assert.throws(()=>parseBalanceSheet(p));}
 // Int128 totals beyond Int64 parse exactly.
 const wide=structuredClone(contract) as Mutable;
 wide.cash='9223372036854775807';wide.deposits.amount='9223372036854775807';
 const assets=[wide.deposits,wide.securities,wide.subsidiaries,wide.land,wide.trains].reduce((s:bigint,l:Mutable)=>s+BigInt(l.amount),BigInt(wide.cash));
 wide.assets=assets.toString();wide.net=(assets-BigInt(wide.liabilities)).toString();
 assert.equal(parseBalanceSheet(wide).net,(assets-500000000n).toString());
});

Deno.test('the refresh key moves with what the sheet reads, and not with a minute alone',()=>{
 const base=balanceSheetKey(read());
 assert.ok(base);
 assert.deepEqual(balanceSheetQuery(read()),{expectedWorldEpoch:'1',expectedRevision:save.revision,expectedMinute:save.clock.absoluteMinute,latest:true});
 // 12:59 -> 13:00 crosses the hour (station heat deposits), a minute within it does not.
 assert.equal(balanceSheetKey(read(r=>{r.tick=String(BigInt(r.tick)-1n);})),base);
 assert.notEqual(balanceSheetKey(read(r=>{r.tick=String(BigInt(r.tick)+1n);})),base);
 const changes:((r:Mutable)=>void)[]=[
  r=>{r.mixed.journalCursor='99';},r=>{r.mixed.economy.bank.totalDebt='1';},r=>{r.mixed.economy.bank.totalDeposit='1';},
  r=>{r.mixed.economy.stocks.companies.find((c:Mutable)=>c.owned>0).price+=1;},
  r=>{r.mixed.economy.subsidiaries.ownedHalves=[];},r=>{r.mixed.city.structures[0].subsidiary.marketPrice='1';},
  r=>{r.mixed.city.properties.pop();},r=>{r.mixed.city.settings.landValuePower=0.5;},r=>{r.mixed.city.heatCallback={dueMinute:'1'};},
  r=>{r.mixed.fleet.trains.pop();},
  // A train's whole years since purchase enter the key (resale is price/(years+2)).
  r=>{r.mixed.fleet.trains[0].purchaseMinute=String(BigInt(r.tick)-525_600n);}];
 for(const change of changes)assert.notEqual(balanceSheetKey(read(change)),base);
 // Unheld company prices do not matter.
 assert.equal(balanceSheetKey(read(r=>{r.mixed.economy.stocks.companies.find((c:Mutable)=>c.owned===0).price+=1;})),base);
 assert.equal(balanceSheetKey(read(r=>{delete r.mixed.journalCursor;})),undefined);
});

Deno.test('every row and count has EN and JA text',()=>{
 for(const locale of ['en','ja'] as const){
  const t=messages[locale];
  for(const k of ['balanceSheet','balanceAdaptation','balanceAssets','balanceLiabilities','balanceNet','balanceCash','balanceDeposits',
   'balanceSecurities','balanceSubsidiaries','balanceLand','balanceTrains','balanceLoans','balanceCountInstruments',
   'balanceCountCompanies','balanceCountParcels','balanceCountTrains','balanceUnavailable','balanceSheetHelp'] as const)
   assert.ok(t[k]?.length,`${locale} ${k}`);
 }
 assert.equal(messages.ja.balanceSheet,'バランスシート');
});
