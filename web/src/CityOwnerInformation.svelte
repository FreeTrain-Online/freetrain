<script lang="ts">
 // Source-grounded city entity facts: Structure.name (definition name, or
 // ConstructionSite's 建設現場) and Entity.isOwned. Population, land value and
 // construction progress have their own rows in the inspector.
 import {messages,type Locale} from './lib/localization.ts';
 import {bundledCatalog} from './lib/bundled-catalog.ts';
 import {bundledPackId} from './lib/object-provenance.ts';
 import {cityDefinitionName} from './lib/fixed-city-edit.ts';
 import type {CityStructure} from './generated/contracts.ts';
 let {building,locale}:{building:Pick<CityStructure,'definition'|'owned'>&{construction:readonly unknown[]};locale:Locale}=$props();
 const text=$derived(messages[locale]);
 let name=$state<string>();
 $effect(()=>{
  const id=building.definition.contributionId,pack=building.definition.packId,language=locale;let active=true;name=undefined;
  if(pack===bundledPackId)void bundledCatalog().then(catalog=>{if(active)name=cityDefinitionName(catalog,id,language);}).catch(()=>{});
  return()=>{active=false;};
 });
</script>
<dl class="details" data-testid="city-owner-information">
 <div><dt>{text.cityBuildingName}</dt><dd data-testid="city-building-name">{building.construction.length?`${text.cityConstructionSite} · `:''}{name??building.definition.contributionId}</dd></div>
 <div><dt>{text.cityOwnership}</dt><dd data-testid="city-ownership" data-owned={building.owned}>{building.owned?text.cityOwnedByCompany:building.construction.length?text.cityUnownedSite:text.cityUnowned}</dd></div>
</dl>
