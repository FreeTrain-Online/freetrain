import {bundledProfiles} from './content-profiles.ts';
const market = bundledProfiles.stockMarket;
import {nameText,type Locale} from './localization.ts';
import type {ReadState} from './session-client.ts';

// P8-13 prepared stock market, in manifest load order (ECON-D020). Names are in each language's
// names.json. Prices, trends and events are server-side economy state (P8-14).
export type StockBusinessType = typeof market.businessTypes[number];
export type StockCompany = typeof market.companies[number];
export const stockMarket = market;

export const businessTypeName = (t:Pick<StockBusinessType,'id'>, locale:Locale) => nameText(locale, `business/${t.id}/name`);
/** Company names are fictional proper nouns: romanized in English, as written in Japanese (ECON-T007). */
export const companyName = (c:Pick<StockCompany,'id'>, locale:Locale) => nameText(locale, `company/${c.id}/name`);
export const businessTypeOf = (c:StockCompany) => market.businessTypes.find(t => t.id === c.type)!;
/** The stock data belongs to the exact bundled catalog a world requires. */
export function stockMarketAvailable(read:ReadState):boolean {
  const b = market.binding;
  return !!read.requiredPacks?.some(p => p.id === b.id && p.version === b.version);
}
