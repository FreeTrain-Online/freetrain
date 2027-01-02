<script lang="ts">
 // A stadium shows its catalog name here and its own name in StadiumProperties.
 import {messages,type Locale} from './lib/localization.ts';
 import type {CityStructure} from './generated/contracts.ts';
 import type {CompanyStatus} from './lib/subsidiary-market.ts';
 import {formatMoney} from './lib/account-report.ts';
 let {building,name,company,locale}:{name:string;building:Pick<CityStructure,'owned'|'height'>&{construction:readonly unknown[]};company?:CompanyStatus;locale:Locale}=$props();
 const text=$derived(messages[locale]);
 // Half-tile buildings always have development protection. Only the market
 // records whether the player's company actually owns them (ECON-D008).
 const owned=$derived(company?.owned??building.owned);
</script>
<dl class="details" data-testid="city-owner-information">
 <div><dt>{text.catalogName}</dt><dd data-testid="city-building-name">{building.construction.length?`${text.cityConstructionSite} · `:''}{name}</dd></div>
 <div><dt>{text.height}</dt><dd data-testid="city-height">{building.height}</dd></div>
 <div><dt>{text.cityOwnership}</dt><dd data-testid="city-ownership" data-owned={owned}>{owned?text.cityOwnedByCompany:building.construction.length?text.cityUnownedSite:text.cityUnowned}</dd></div>
 {#if company}
  <div><dt>{text.citySubsidiary}</dt><dd data-testid="city-subsidiary" data-owned={company.owned} data-listed={company.listed}>{company.owned?text.citySubsidiaryOwned:company.listed?text.citySubsidiaryOnSale:text.citySubsidiaryNotForSale}</dd></div>
  <div><dt>{text.marketPrice}</dt><dd data-testid="city-market-price">{formatMoney(company.marketPrice,locale)}</dd></div>
 {/if}
</dl>
