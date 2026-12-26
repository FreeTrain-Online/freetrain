<script lang="ts">
 // Source-grounded city entity facts: Structure.name (definition name, or
 // ConstructionSite's 建設現場), its height and Entity.isOwned. Population, land value and
 // construction progress have their own rows in the inspector. P8-10 adds the
 // company's subsidiary status (SubsidiaryCompany.isOwned, on sale) and its
 // current market price (評価額), which can differ from Entity.isOwned for a
 // half-voxel owner (ECON-D008). P8-19: a named stadium shows its own name
 // (StadiumStructure.name); an unnamed one the localized contribution name (ECON-D029).
 import {messages,type Locale} from './lib/localization.ts';
 import {bundledCatalog} from './lib/bundled-catalog.ts';
 import {catalogHasPack} from './lib/catalog-index.ts';
 import {cityDefinitionName} from './lib/fixed-city-edit.ts';
 import type {CityStructure} from './generated/contracts.ts';
 import type {CompanyStatus} from './lib/subsidiary-market.ts';
 import {formatMoney} from './lib/account-report.ts';
 let {building,company,locale,name:ownName}:{building:Pick<CityStructure,'definition'|'owned'|'height'>&{construction:readonly unknown[]};company?:CompanyStatus;locale:Locale;name?:string}=$props();
 const text=$derived(messages[locale]);
 let name=$state<string>();
 $effect(()=>{
  const id=building.definition.contributionId,pack=building.definition.packId,language=locale;let active=true;name=undefined;
  void bundledCatalog().then(catalog=>{if(active&&catalogHasPack(catalog,pack))name=cityDefinitionName(catalog,id,language);}).catch(()=>{});
  return()=>{active=false;};
 });
</script>
<dl class="details" data-testid="city-owner-information">
 <div><dt>{ownName === undefined ? text.catalogName : text.cityBuildingName}</dt><dd data-testid="city-building-name">{building.construction.length?`${text.cityConstructionSite} · `:''}{ownName??name??building.definition.contributionId}</dd></div>
 <div><dt>{text.height}</dt><dd data-testid="city-height">{building.height}</dd></div>
 <div><dt>{text.cityOwnership}</dt><dd data-testid="city-ownership" data-owned={building.owned}>{building.owned?text.cityOwnedByCompany:building.construction.length?text.cityUnownedSite:text.cityUnowned}</dd></div>
 {#if company}
  <div><dt>{text.citySubsidiary}</dt><dd data-testid="city-subsidiary" data-owned={company.owned} data-listed={company.listed}>{company.owned?text.marketOwnCompanies:company.listed?text.citySubsidiaryOnSale:text.marketOtherCompanies}</dd></div>
  <div><dt>{text.marketPrice}</dt><dd data-testid="city-market-price">{formatMoney(company.marketPrice,locale)}</dd></div>
 {/if}
</dl>
