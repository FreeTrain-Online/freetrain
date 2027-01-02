import assert from 'node:assert/strict';
import contract from '../../protocol/fixtures/subsidiary-market.json' with {type:'json'};
import save from './fixtures/subsidiary-market-v16.json' with {type:'json'};
import market from './fixtures/subsidiary-market-v16.json.market.json' with {type:'json'};
import stepped from './fixtures/subsidiary-market-v16.json.stepped.json' with {type:'json'};
import {parseSubsidiaryMarket} from '../src/lib/protocol.ts';
import {companyStatus,currentMarket,initialMarketMode,marketModes,marketQuery,reviewedCompanyChanged,samePropertyOffer,subsidiaryMarketKey,tradeAllowed} from '../src/lib/subsidiary-market.ts';
import type {EconomyPreview,SubsidiaryMarketReport} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// P8-10: the fixture world and its two list observations are written by
// SubsidiaryMarketWindowTests (FREETRAIN_SUBSIDIARY_MARKET_OUTPUT).
type Mutable=Record<string,any>;
function read(changes?:(r:Mutable)=>void):ReadState {
 const r:Mutable={worldEpoch:'1',revision:save.revision,tick:save.clock.absoluteMinute,contentVersion:save.contentVersion,
  mixed:{city:{structures:structuredClone(save.mixed.city.structures)},economy:{subsidiaries:structuredClone(save.mixed.economy.subsidiaries)}}};
 changes?.(r);return r as unknown as ReadState;
}
const report=(lists:{sell:unknown[];buy:unknown[]},r=read()):SubsidiaryMarketReport=>parseSubsidiaryMarket({query:marketQuery(r),...lists,
 observedRevision:r.revision,observedMinute:r.tick});

Deno.test('the shared contract fixture parses and the window opens on the source 自社 mode',()=>{
 const p=parseSubsidiaryMarket(contract);
 assert.deepEqual(p.sell.map(c=>c.structureId),['1','5']);assert.deepEqual(p.buy.map(c=>c.structureId),['4','2']);
 assert.deepEqual(marketModes,['sell','buy']);assert.equal(initialMarketMode,'sell');
});

Deno.test('inconsistent or stale market observations are refused',()=>{
 const bad:((p:Mutable)=>void)[]=[
  p=>{p.sell[0].owned=false;},p=>{p.sell[0].listedMinute='1';},p=>{p.buy[0].owned=true;},p=>{p.buy[0].listedMinute=null;},
  p=>{p.buy.reverse();},p=>{p.buy.push(structuredClone(p.sell[0]));},p=>{p.sell[0].sales='1';},
  p=>{p.buy[0].listedMinute=String(BigInt(p.observedMinute)+1n);},p=>{p.observedMinute='0';},
  p=>{p.query.latest=false;p.observedRevision=String(BigInt(p.observedRevision)+1n);},p=>{p.sell[0].extra=1;}];
 for(const change of bad){const p=structuredClone(contract) as Mutable;change(p);assert.throws(()=>parseSubsidiaryMarket(p),JSON.stringify(p).slice(0,80));}
 // Negative profit and sales are legal (Parameters can be negative).
 const negative=structuredClone(contract) as Mutable;negative.sell[0].profit='-10';negative.sell[0].sales=String(BigInt(negative.sell[0].cost)-10n);
 assert.equal(parseSubsidiaryMarket(negative).sell[0].profit,'-10');
});

Deno.test('company status follows owned, ownedHalves and the BUY listing',()=>{
 const r=read();
 assert.deepEqual(companyStatus(r,'1'),{owned:true,listed:false,marketPrice:'162767530'});
 assert.deepEqual(companyStatus(r,'2'),{owned:false,listed:true,marketPrice:'101241560'});
 assert.deepEqual(companyStatus(r,'3'),{owned:false,listed:false,marketPrice:'124837210'});
 // A half owner is entity-owned (protected) but not a subsidiary until bought.
 const half=read().mixed!.city!.structures.find(s=>s.id==='4')!;
 assert.equal(half.owned,true);assert.equal(companyStatus(r,'4')!.owned,false);
 assert.equal(companyStatus(read(x=>{x.mixed.economy.subsidiaries.ownedHalves=['4'];x.mixed.economy.subsidiaries.listed=[x.mixed.economy.subsidiaries.listed[0]];}),'4')!.owned,true);
 assert.equal(companyStatus(r,'99'),undefined);
 // A world without economy state is the empty market.
 assert.deepEqual(companyStatus(read(x=>{delete x.mixed.economy;}),'2'),{owned:false,listed:false,marketPrice:'101241560'});
});

Deno.test('the refresh key moves with listings, trades and repricing but not with the clock',()=>{
 const key=subsidiaryMarketKey(read())!;
 assert.equal(subsidiaryMarketKey(read(x=>{x.tick=String(BigInt(x.tick)+1n);x.revision=String(BigInt(x.revision)+1n);})),key);
 for(const change of [(x:Mutable)=>{x.mixed.economy.subsidiaries.listed.pop();},(x:Mutable)=>{x.mixed.city.structures[0].owned=false;},
  (x:Mutable)=>{x.mixed.city.structures[2].subsidiary.marketPrice='1';},(x:Mutable)=>{x.mixed.city.structures[2].subsidiary.totalLandValue='1';},
  (x:Mutable)=>{x.mixed.economy.subsidiaries.ownedHalves=['4'];},(x:Mutable)=>{x.mixed.city.structures.pop();},(x:Mutable)=>{x.worldEpoch='2';}])
  assert.notEqual(subsidiaryMarketKey(read(change)),key);
 assert.equal(subsidiaryMarketKey(read(x=>{delete x.mixed;})),undefined);
});

Deno.test('an observation is current only while it shows the read rows, order and prices',()=>{
 const r=read(),initial=report(market,r);
 assert(currentMarket(initial,r));
 // The stepped observation lists company 3 newest first; the initial read does not.
 const listed=read(x=>{const s=x.mixed.city.structures.find((s:Mutable)=>s.id==='3');s.subsidiary.marketPrice=stepped.buy[0].marketPrice;
  x.mixed.economy.subsidiaries.listed.push({structureId:'3',listedMinute:stepped.buy[0].listedMinute});x.tick=stepped.buy[0].listedMinute;});
 assert(!currentMarket(initial,listed));assert(!currentMarket(report(stepped,listed),r));
 assert(currentMarket(report(stepped,listed),listed));
 assert(!currentMarket(initial,read(x=>{x.mixed.city.structures[0].subsidiary.marketPrice='1';})));
 assert(!currentMarket(initial,read(x=>{x.worldEpoch='2';})));
 assert(!currentMarket(undefined,r));
});

Deno.test('a review is invalidated by any change of the reviewed company and offers only the window trade',()=>{
 const r=read(),row=market.buy[1];
 const preview:EconomyPreview={query:{expectedWorldEpoch:'1',expectedRevision:r.revision,expectedMinute:r.tick,expectedContentVersion:r.contentVersion,subject:'subsidiary',id:'2'},
  reason:null,amount:row.marketPrice,subsidiary:row};
 assert(!reviewedCompanyChanged(r,preview));
 assert(reviewedCompanyChanged(read(x=>{x.worldEpoch='2';}),preview));
 assert(!reviewedCompanyChanged(read(x=>{x.tick=String(BigInt(x.tick)+60n);x.mixed.city.structures[0].owned=false;}),preview));
 // listed[0] is company 2 (listed a day earlier).
 assert(reviewedCompanyChanged(read(x=>{x.mixed.economy.subsidiaries.listed.shift();}),preview));
 assert(!reviewedCompanyChanged(read(x=>{x.mixed.economy.subsidiaries.listed.pop();}),preview));
 assert(reviewedCompanyChanged(read(x=>{x.mixed.city.structures[1].owned=true;}),preview));
 assert(reviewedCompanyChanged(read(x=>{x.mixed.city.structures[1].subsidiary.marketPrice='1';}),preview));
 assert(reviewedCompanyChanged(read(x=>{x.mixed.city.structures.splice(1,1);}),preview));
 assert(tradeAllowed(preview,'buy'));assert(!tradeAllowed(preview,'sell'));
 const owned={...preview,query:{...preview.query,id:'1'},amount:market.sell[0].marketPrice,subsidiary:market.sell[0]};
 assert(tradeAllowed(owned,'sell'));assert(!tradeAllowed(owned,'buy'));
 assert(!tradeAllowed({...preview,reason:'operationUnavailable'},'buy'));
});

Deno.test('a fresh property quote may change the clock and revision but no part of the offer',()=>{
 const r=read(),row=market.buy[1];
 const preview:EconomyPreview={query:{expectedWorldEpoch:r.worldEpoch,expectedRevision:r.revision,expectedMinute:r.tick,
  expectedContentVersion:r.contentVersion,subject:'subsidiary',id:row.structureId},reason:null,amount:row.marketPrice,subsidiary:row};
 const later=read(x=>{x.tick=String(BigInt(x.tick)+1440n);x.revision=String(BigInt(x.revision)+1440n);});
 const fresh={...preview,query:{...preview.query,expectedMinute:later.tick,expectedRevision:later.revision}};
 assert(!reviewedCompanyChanged(later,preview));
 assert(samePropertyOffer(preview,fresh));
 assert(!samePropertyOffer(preview,{...fresh,amount:'1'}));
 for(const change of [{structureId:'1'},{owned:true},{listed:false},{listedMinute:later.tick},
  {marketPrice:'1'},{profit:'1'},{sales:'1'},{cost:'1'}]){
  assert(!samePropertyOffer(preview,{...fresh,subsidiary:{...row,...change}}));
 }
});
