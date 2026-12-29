import {stocks,formationCars,previewCars,formationTerms,resaleValue,stockChoices,stockSpeedLabel,stockText,currentQuote,tradeQuery,stockAvailable} from '../src/lib/stock-catalog.ts';
import {parseFleetTradePreview} from '../src/lib/protocol.ts';
import fleet from '../../protocol/fixtures/snapshot-fleet.json' with {type:'json'};
import assert from 'node:assert/strict';
const assertEquals=assert.deepEqual,assertThrows=assert.throws;

Deno.test('the purchase preview is a five-car train, or the nearest declared length with longer ones first',()=>{
  const raicho=stocks.find(s=>s.name==='Raicho')!;
  assertEquals(previewCars(raicho),formationCars(raicho,5));
  assertEquals(previewCars({...raicho,lengths:[2,3,7,9]}),formationCars(raicho,7).slice(0,5));
  assertEquals(previewCars({...raicho,lengths:[2,3,20]}),formationCars(raicho,3));
  assertEquals(previewCars({...raicho,lengths:[20]}),[]);
});
Deno.test('the inline price and capacity cover one formation of a permitted length',()=>{
  const raicho=stocks.find(s=>s.name==='Raicho')!;
  assertEquals(formationTerms(raicho,3),{price:150_000_000,capacity:200});
  assertEquals(formationTerms(raicho,0),undefined);
  for(const s of stocks)for(const length of s.lengths)assert.ok(formationTerms(s,length)!.price>0);
  assertEquals([1,2,3,4,5,9].map(minutes=>stockSpeedLabel({...raicho,minutes})),
    ['stockSpeedVeryHigh','speedFast','speedMedium','speedLow','stockSpeedVeryLow','stockSpeedVeryLow']);
});
Deno.test('the sale price falls with each completed year and is nothing without a purchase date',()=>{
  const raicho=stocks.find(s=>s.name==='Raicho')!,day=1440,at=(days:number)=>resaleValue(raicho,3,'100',String(100+days*day));
  assertEquals([0,364,365,729,730].map(at),[75_000_000n,75_000_000n,50_000_000n,50_000_000n,37_500_000n]);
  assertEquals(resaleValue(raicho,3,null,'100'),0n);
  assertEquals(resaleValue(raicho,0,'100','100'),undefined);
});
Deno.test('filter choices sort by the shown name',()=>{
  const row=(company:string,companyJa:string)=>({...stocks[0],company,translations:{ja:{company:companyJa}}});
  const rows=[row('Tokyo','東京'),row('Series 10','いろは'),row('Series 9','あいう'),row('JNR','国鉄'),row('JNR','国鉄')];
  assertEquals(stockChoices(rows,'company','en').map(c=>c.label),['JNR','Series 9','Series 10','Tokyo']);
  const ja=stockChoices(rows,'company','ja');
  assertEquals(ja.slice(0,2),[{value:'Series 9',label:'あいう'},{value:'Series 10',label:'いろは'}]);
  assertEquals(ja.length,4);
});

Deno.test('stock catalog retains six exact identities, source labels and permitted formation endpoints',()=>{
  assertEquals(stocks.length,6);
  assertEquals(new Set(stocks.map(s=>s.id)).size,6);
  const raicho=stocks.find(s=>s.name==='Raicho')!;
  assertEquals(stockText(raicho,'name','en'),'Raicho');assertEquals(stockText(raicho,'name','ja'),'雷鳥');
  assertEquals(stockText(raicho,'company','en'),'JR West');assertEquals(stockText(raicho,'company','ja'),'JR西日本');
  assertEquals(stockText({...raicho,name:'changed'},'name','en'),'changed');
  assertEquals(formationCars(raicho,1),['{3983B298-ADB1-4905-94E5-03B7AAE5A221}-t']);
  assertEquals(formationCars(raicho,3),['{3983B298-ADB1-4905-94E5-03B7AAE5A221}-h','{3983B298-ADB1-4905-94E5-03B7AAE5A221}-m','{3983B298-ADB1-4905-94E5-03B7AAE5A221}-t']);
  assertEquals(formationCars(raicho,0),[]);assertEquals(formationCars(raicho,43),[]);
  for(const s of stocks)for(const length of s.lengths)assertEquals(formationCars(s,length).length,length);
});
Deno.test('fleet quote identity covers world, clock, revision, content and registered pack bytes',()=>{
  const read=fleet as any,stock=stocks[0],q=tradeQuery(read,stock,3,2);
  assertEquals(stockAvailable(stock,read),true);assertEquals(currentQuote(read,q),true);
  for(const k of ['worldEpoch','contentVersion'])assertEquals(currentQuote({...read,[k]:k==='contentVersion'?'other':String(BigInt(read[k])+1n)},q),false);
  assertEquals(currentQuote({...read,revision:String(BigInt(read.revision)+100n),tick:String(BigInt(read.tick)+720n)},q),true);
  assertEquals(currentQuote({...read,tick:String(BigInt(read.tick)+721n)},q),false);
  assertEquals(currentQuote(read,{...q,expectedMinute:String(BigInt(read.tick)+1n)}),false);
  assertEquals(stockAvailable(stock,{...read,requiredPacks:[]}),false);
  assertEquals(q.definition,stock.binding);
});
Deno.test('untrusted trade quotes retain exact Int64 prices and reject malformed totals',()=>{
  const query=tradeQuery(fleet as any,stocks[0],3,2);
  const p={query,price:'9007199254740993',normalCapacity:'792',seatedCapacity:'396',packedCapacity:'1188'};
  assertEquals(parseFleetTradePreview(p).price,'9007199254740993');
  for(const bad of [{...p,price:1},{...p,price:'-1'},{...p,packedCapacity:'1189'},{...p,seatedCapacity:'793'},{...p,extra:0}])assertThrows(()=>parseFleetTradePreview(bad));
});

Deno.test('deployment previews preserve exact car IDs and reject duplicate, malformed and inconsistent footprints',async()=>{
  const {parseFleetDeploymentPreview}=await import('../src/lib/protocol.ts');
  const q=tradeQuery(fleet as any,stocks[0],3,2);
  const {definition,length,quantity,...base}=q;
  const query={...base,trainId:'9007199254740993',action:'place',tail:{x:10,y:10,z:1},reverse:false};
  const p={query,legal:true,reason:null,isReversed:false,cars:[{carId:'9007199254740994',location:{x:10,y:10,z:1},heading:2}]};
  assertEquals(parseFleetDeploymentPreview(p).cars[0].carId,'9007199254740994');
  assertEquals(parseFleetDeploymentPreview({...p,legal:false,reason:'missingRail',cars:[]}).legal,false);
  for(const bad of [{...p,cars:[]},{...p,reason:'missingRail'},{...p,legal:false},{...p,cars:[...p.cars,...p.cars]},
    {...p,cars:[{...p.cars[0],heading:8}]},{...p,cars:[{...p.cars[0],carId:9007199254740994}]},
    {...p,query:{...query,action:'sell'}},{...p,query:{...query,action:'withdraw'}}])assertThrows(()=>parseFleetDeploymentPreview(bad));
});
