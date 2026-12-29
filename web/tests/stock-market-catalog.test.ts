import { bundledCatalogBytes } from './helpers/prepared-content.ts';
import {stockMarket,businessTypeName,companyName,businessTypeOf,stockMarketAvailable} from '../src/lib/stock-market-catalog.ts';
import {nameText} from '../src/lib/localization.ts';
import {sha256} from '../src/lib/content-recipes.ts';
import mixed from '../../protocol/saves/mixed-v16.json' with {type:'json'};
import assert from 'node:assert/strict';
const assertEquals=assert.deepEqual;

async function preparedSection(){
  const bytes=bundledCatalogBytes();
  return {hash:await sha256(bytes),market:JSON.parse(new TextDecoder().decode(bytes)).stockMarket};
}

Deno.test('the generated stock market matches the browser catalog in manifest load order',async()=>{
  const {market}=await preparedSection();
  assertEquals(stockMarket.binding,{id:'fto-bundled',version:'2'});
  assertEquals(market.counts,{businessTypes:39,companies:71,events:9});
  assertEquals(stockMarket.businessTypes,market.businessTypes.map((t:{id:string})=>({id:t.id})));
  assertEquals(stockMarket.companies,market.companies.map((c:{id:string;type:string})=>({id:c.id,type:c.type})));
  assertEquals(stockMarket.events.map(e=>[e.id,e.frequency]),market.events.map((e:{id:string;frequency:number})=>[e.id,e.frequency]));
  assertEquals(stockMarket.events.find(e=>e.id==='s004')!.news,['event/s004/actions/0/description']);
  assertEquals(market.excludedFiles,[]);
});

Deno.test('business types translate, company names romanize and event messages keep their target',()=>{
  const company=stockMarket.companies[0];
  assertEquals([businessTypeName({id:'010'},'en'),businessTypeName({id:'010'},'ja')],['Fishery and Forestry','水産・林業']);
  assertEquals([companyName(company,'en'),companyName(company,'ja')],['Daisei Construction','大製建設']);
  assertEquals([companyName({id:'9432'},'en'),companyName({id:'9432'},'ja')],['NNT','ＮＮＴ']);
  assertEquals(businessTypeOf(company).id,'020');
  // P8-16 presents the event messages as market news (ECON-T008, ECON-D039).
  assertEquals([nameText('en','event/s004/actions/0/description'),nameText('ja','event/s004/actions/0/description')],['%target%: off to a flying start','%target%好調']);
});

Deno.test('stock data is available only to worlds that require the exact bundled catalog',()=>{
  const read={requiredPacks:mixed.requiredPacks} as any;
  assertEquals(stockMarketAvailable(read),true);
  assertEquals(stockMarketAvailable({requiredPacks:[{...mixed.requiredPacks[0],version:'999'}]} as any),false);
  assertEquals(stockMarketAvailable({} as any),false);
});
