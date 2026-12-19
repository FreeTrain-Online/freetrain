import { bundledCatalogBytes } from './helpers/prepared-content.ts';
import {stockMarket,stockMarketText,businessTypeName,companyName,businessTypeOf,stockMarketAvailable} from '../src/lib/stock-market-catalog.ts';
import {sha256} from '../src/lib/content-recipes.ts';
import mixed from '../../prototype/protocol/saves/mixed-v15.json' with {type:'json'};
import assert from 'node:assert/strict';
const assertEquals=assert.deepEqual;

async function preparedSection(){
  const bytes=bundledCatalogBytes();
  return {hash:await sha256(bytes),market:JSON.parse(new TextDecoder().decode(bytes)).stockMarket};
}

Deno.test('generated stock market names match the browser catalog in manifest load order',async()=>{
  const {market}=await preparedSection();
  assertEquals(stockMarket.binding,{id:'exav-stable-bundled',version:'2'});
  assertEquals(market.counts,{businessTypes:39,companies:71,events:9});
  assertEquals(stockMarket.businessTypes,market.businessTypes.map((t:{id:string;name:string})=>({id:t.id,name:t.name})));
  assertEquals(stockMarket.companies,market.companies.map((c:{id:string;name:string;type:string})=>({id:c.id,name:c.name,type:c.type})));
  assertEquals(stockMarket.events.map(e=>[e.id,e.frequency]),market.events.map((e:{id:string;frequency:number})=>[e.id,e.frequency]));
  assertEquals(stockMarket.events.find(e=>e.id==='s004')!.descriptions,[{key:'event/s004/actions/0/description',text:'%target%好調'}]);
  assertEquals(market.excludedFiles.map((f:{path:string})=>f.path.split('/').at(-1)),['sample.xml']);
});

Deno.test('business types translate, company names romanize and changed source text falls back',()=>{
  const fishery=stockMarket.businessTypes[0],company=stockMarket.companies[0];
  assertEquals([businessTypeName(fishery,'en'),businessTypeName(fishery,'ja')],['Fishery & Forestry','水産・林業']);
  assertEquals([companyName(company,'en'),companyName(company,'ja')],['Daisei Construction','大製建設']);
  const nnt=stockMarket.companies.find(c=>c.id==='9432')!;
  assertEquals([companyName(nnt,'en'),companyName(nnt,'ja')],['NNT',' ＮＮＴ']);
  assertEquals(businessTypeOf(company).id,'020');
  assertEquals(businessTypeName({...fishery,name:'変更'},'en'),'変更');
  assertEquals(stockMarketText('business/999/name','サンプル業種','en'),'サンプル業種');
  // P8-16 presents the event messages as market news (ECON-T008, ECON-D039).
  assertEquals(stockMarketText('event/s001/actions/0/description','好景気の波','en'),'A wave of prosperity');
  assertEquals(stockMarketText('event/s001/actions/0/description','好景気の波','ja'),'好景気の波');
});

Deno.test('stock data is available only to worlds that require the exact bundled catalog',()=>{
  const read={requiredPacks:mixed.requiredPacks} as any;
  assertEquals(stockMarketAvailable(read),true);
  assertEquals(stockMarketAvailable({requiredPacks:[{...mixed.requiredPacks[0],version:'999'}]} as any),false);
  assertEquals(stockMarketAvailable({} as any),false);
});
