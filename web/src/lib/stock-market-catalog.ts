import market from '../generated/stock-market.json' with {type:'json'};
import english from '../../../content/localization/exav-stable-bundled/stock-market-en.json' with {type:'json'};
import type {Locale} from './localization.ts';
import type {ReadState} from './session-client.ts';

// P8-13 prepared stock market names, in manifest load order (ECON-D020). Prices,
// trends and events are server-side economy state (P8-14).
export type StockBusinessType = typeof market.businessTypes[number];
export type StockCompany = typeof market.companies[number];
export const stockMarket = market;
type Entry = {original:string; text:string|null; status:string};
const entries = english.entries as Record<string, Entry>;
const presented = new Set(['wording-reviewed', 'retained-source-name']);

/** English uses reviewed wording only while it still matches the exact source text; Japanese shows the source. */
export function stockMarketText(key:string, original:string, locale:Locale):string {
  const e = entries[key];
  return locale === 'en' && e?.original === original && typeof e.text === 'string' && presented.has(e.status) ? e.text : original;
}
export const businessTypeName = (t:StockBusinessType, locale:Locale) => stockMarketText(`business/${t.id}/name`, t.name, locale);
/** Company names are fictional proper nouns: romanized in English, as written in Japanese (ECON-T007). */
export const companyName = (c:StockCompany, locale:Locale) => stockMarketText(`company/${c.id}/name`, c.name, locale);
export const businessTypeOf = (c:StockCompany) => market.businessTypes.find(t => t.id === c.type)!;
/** The stock data belongs to the exact bundled catalog a world requires. */
export function stockMarketAvailable(read:ReadState):boolean {
  const b = market.binding;
  return !!read.requiredPacks?.some(p => p.id === b.id && p.version === b.version && p.catalogHash === b.catalogHash);
}
