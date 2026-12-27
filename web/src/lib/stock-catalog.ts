import {bundledProfiles, type StockCatalogEntry} from './content-profiles.ts';
const stocks = bundledProfiles.stockCatalog;
const profile = bundledProfiles.fleetProfile;
import type {Locale} from './localization.ts';
import type {ReadState} from './session-client.ts';
import type {FleetTradeQuery} from '../generated/contracts.ts';
import {bundledCatalog} from './bundled-catalog.ts';
import {withRecipes} from './pack-catalogs.ts';
export type Stock = StockCatalogEntry;
export {stocks};
export function stockText(stock:Stock,field:'company'|'type'|'name'|'author'|'description',locale:Locale):string {
  if (locale === 'ja') return stock[`${field}Ja`] ?? stock[field];
  return stock[field];
}
export function stockAvailable(stock:Stock,read:ReadState):boolean {
  return ['terrain-state-1','mixed-railway-1'].includes(read.ruleset??'') && !!read.requiredPacks?.some(p=>p.id===stock.binding.packId&&p.version===stock.binding.version);
}
export function formationCars(stock:Stock,length:number):string[] {
  if(!stock.lengths.includes(length))return [];
  const row=profile.trains.find(t=>t.binding.contributionId===stock.id)!;
  if(!row.body)return (row.patterns as string[][]).find(p=>p.length===length)??[];
  const cars=Array<string>(length).fill(row.body);
  if(row.head)cars[0]=row.head;if(row.tail)cars[length-1]=row.tail;
  return cars;
}
/** TrainContribution.createPreview: a five-car train, or the nearest declared length, longer ones first.
 * It shows at most five cars, whatever length is being bought. */
export function previewCars(stock:Stock):string[] {
  const length=[5,6,7,8,9,10,11,12,13,14,15,16,17,4,3,2,1].find(n=>stock.lengths.includes(n));
  return length===undefined?[]:formationCars(stock,length).slice(0,5);
}
/** TrainTradingDialog.onAmountChanged: the price and the passenger capacity (定員) of one formation.
 * The server prices the purchase itself and refuses one that differs from the price shown. */
export function formationTerms(stock:Stock,length:number):{price:number;capacity:number}|undefined {
  const cars=formationCars(stock,length);
  if(!cars.length)return;
  const row=profile.trains.find(t=>t.binding.contributionId===stock.id)!;
  let capacity=0;
  for(const id of cars)capacity+=profile.cars.find(c=>c.reference.contributionId===id)!.normal;
  return {price:row.pricePerCar*length,capacity};
}
const minutesPerYear=365n*24n*60n;
/** Train.sell: the price over the completed years plus two; nothing for a train without a purchase date.
 * StockTrain.ResaleValue decides the sale, and the server refuses one at any other price. */
export function resaleValue(stock:Stock,length:number,purchaseMinute:string|null,now:string):bigint|undefined {
  const terms=formationTerms(stock,length);
  if(!terms)return;
  return purchaseMinute===null?0n:BigInt(terms.price)/((BigInt(now)-BigInt(purchaseMinute))/minutesPerYear+2n);
}
/** TrainContribution.speedDisplayName */
export const stockSpeedLabel=(stock:Stock)=>
  (['stockSpeedVeryHigh','speedFast','speedMedium','speedLow'] as const)[stock.minutes-1]??'stockSpeedVeryLow';
/** TrainContribution.triprangeDisplayName. The range is only in the train's recipe, which an optional pack loads on demand. */
export async function stockTripLabel(stock:Stock) {
  const recipe=(await withRecipes(await bundledCatalog(),[stock.id])).renderRecipes.find(r=>r.id===stock.id);
  if(!recipe)throw new Error('Train recipe unavailable');
  return (['stockTripShort','stockTripMiddle','stockTripLong'] as const)[Number(recipe.fields.triprange)]??'stockTripShort';
}
/** A filter's choices in the reader's alphabetical order. */
export function stockChoices(rows:readonly Stock[],field:'company'|'type',locale:Locale):{value:string;label:string}[] {
  const choices=new Map<string,string>();
  for(const row of rows)if(!choices.has(row[field]))choices.set(row[field],stockText(row,field,locale));
  const collator=new Intl.Collator(locale,{numeric:true});
  return [...choices].map(([value,label])=>({value,label})).sort((a,b)=>collator.compare(a.label,b.label));
}
export function tradeQuery(read:ReadState,stock:Stock,length:number,quantity:number):FleetTradeQuery {
  return {expectedWorldEpoch:read.worldEpoch,expectedRevision:read.revision,expectedMinute:read.tick,
    expectedContentVersion:read.contentVersion!,action:'buy',definition:stock.binding,length,quantity,trainId:'0'};
}
export {currentQuote} from './quote-validity.ts';
