import {cityCatalogChoice,type CityCatalogChoice,fixedCityDefinitions,fixedCityDefinition,fixedCityCatalog} from './fixed-city-edit.ts';
import {bundledPackId,objectOrigin} from './object-provenance.ts';
import { stationDefinitions, stationCatalog } from './station-building-edit.ts';
import type { RenderCatalog } from './content-recipes.ts';
import { catalogContribution } from './catalog-index.ts';
import { contentText, rowText } from './content-localization.ts';
import { matchLocale } from './locale-matching.ts';
import { bundledProfiles } from './content-profiles.ts';
const stationaryTypes = bundledProfiles.stationaryTypes;
import { messages, type Locale } from './localization.ts';
import {speedIcons} from './speed-limit-display.ts';
import {roadDescription,roadDiagonal,roadGroupText,roadStyles,roadTitle} from './road-art.ts';
import {roadCars,roadCarModel,roadCarSourceModel,roadCarTitle} from './road-cars.ts';
import {roadAccessories,roadAccessoryTitle} from './road-accessories.ts';
import {groundCatalogDefinitions,staticGroundDefinitions,mixedGroundDefinitions,forestGroundLabels,riceGroundDefinitions,vinylGroundDefinitions} from './land-edit.ts';
import {fenceDefinitions,fenceLabel} from './fence-edit.ts';
import {isSignalRule,signalRules,type SignalRule} from './train-signals.ts';
import type {Tool,ToolEntry} from './game-ui.ts';
const exavCategories = bundledProfiles.categoryTree;
const genericStructures = bundledProfiles.genericStructures;
const railwayBindings = bundledProfiles.railwayProfile.bindings;

// Every selector family shares this catalog (P9-10). Entries use the same contribution
// identities as the authoritative preview requests of their tools.
export const catalogCategories = [
  { id: 'station', label: 'stationTask' },
  { id: 'platform', label: 'platformTab' },
  { id: 'passage', label: 'passageTab' },
  { id: 'stationary', label: 'stationaryTask' },
  { id: 'signal', label: 'signalTask' },
  { id: 'speed', label: 'speedTask' },
  { id: 'pole', label: 'poleTask' },
  { id: 'specialRail', label: 'catalogSpecialRails' },
  { id: 'road', label: 'roadTask' },
  { id: 'accessory', label: 'roadAccessories' },
  { id: 'car', label: 'roadCarTask' },
  { id: 'city', label: 'cityTask' },
  { id: 'ground', label: 'menuGround' },
  { id: 'fence', label: 'fence' },
  { id: 'structure', label: 'catalogSpecialStructures' },
] as const;
export type CatalogCategory = typeof catalogCategories[number]['id'];
export const catalogBrowsableCategories = catalogCategories.filter(c => !(['platform', 'passage', 'speed'] as string[]).includes(c.id));
// Filters identify ExAV category IDs. The source group fields remain available
// to callers that inspect the original plugin metadata.
export interface CatalogFilter { group: string; subgroup: string }
export const allCatalogFilter: CatalogFilter = Object.freeze({ group: '*', subgroup: '*' });
export const emptyCatalogFilters = (): Record<CatalogCategory, CatalogFilter> =>
  Object.fromEntries(catalogCategories.map(c => [c.id, allCatalogFilter])) as Record<CatalogCategory, CatalogFilter>;
const bundledSignalLabels: Record<string, keyof typeof messages.en> = {
  '{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}': 'signalThreeAspect',
  '{6FA55842-E693-414f-A120-0A3D0C613B21}': 'signalShunting',
  '{3FCB1229-C7F2-4CF4-A1E6-AC27636CAFA0}': 'signalBlock',
  '{39356D8C-87AB-479B-AD30-4F46892D6DFE}': 'signalPassMonitor',
  '{6295C4D1-899D-4CB4-BCF6-BE9DFCA840BC}': 'signalMonitoringPoint',
};
const signalDescriptions: Record<SignalRule, keyof typeof messages.en> = {
  signal: 'signalDescription', blocksystemsignal: 'signalBlockDescription',
  passmonitorsignal: 'signalPassMonitorDescription', monitoringpoint: 'signalMonitoringPointDescription',
};
export const signalTypes = railwayBindings
  .flatMap(b => isSignalRule(b.handler) ? [{ id: b.reference.contributionId, label: bundledSignalLabels[b.reference.contributionId], rule: b.handler }] : [])
  // The ones that follow the diagram first, as before the others existed.
  .sort((a, b) => signalRules.indexOf(a.rule) - signalRules.indexOf(b.rule));
export type SignalType = string;
export function signalTitle(id: string, locale: Locale, content?: RenderCatalog): string {
  const key = bundledSignalLabels[id];
  if (key) return messages[locale][key];
  const c = content && catalogContribution(content, id);
  return (c && (contentText(content, c, 'name', c.name ?? '', locale) || contentText(content, c, 'group', c.group ?? '', locale))) || id;
}
export const signalDirections = [
  { value: 0, label: 'signalNorth' }, { value: 2, label: 'signalEast' },
  { value: 4, label: 'signalSouth' }, { value: 6, label: 'signalWest' },
] as const;
export type SignalDirection = typeof signalDirections[number]['value'];
// ElectricPole ControllerForm typeBox, in plugin order (bundled plus any enabled optional packs).
const bundledPoleLabels: Record<string, keyof typeof messages.en> = {
  '{DDF7F835-8100-45fd-8AE7-EC498796D387}': 'poleDouble1',
  '{DD7D4548-5E0E-48e4-AB6E-64A443C240F7}': 'poleDouble2',
  '{86E56A60-19DF-4ba7-BFE8-ABFBDF5DFA0A}': 'poleSingle1',
  '{FD1635C1-05BF-41af-9185-4891B983E2A4}': 'poleSingle2',
};
export const poleTypes = railwayBindings
  .filter(b => b.handler === 'pole')
  .map(b => ({ id: b.reference.contributionId, label: bundledPoleLabels[b.reference.contributionId] }));
export type PoleType = string;
export function poleTitle(id: string, locale: Locale, content?: RenderCatalog): string {
  const key = bundledPoleLabels[id];
  if (key) return messages[locale][key];
  const c = content && catalogContribution(content, id);
  return (c && (contentText(content, c, 'name', c.name ?? '', locale) || contentText(content, c, 'group', c.group ?? '', locale))) || id;
}
// The four SpecialRailContributions. ExAV adds one Rail menu item each, all
// served by one SpecialPurposeRailController; the port keeps one task per kind.
// Order follows the Rail menu (garage before the three rail-plugin kinds, P9-F011).
export const specialRails = [
  { id: '{93481807-D998-46d7-B1BE-CB2B5D086D67}', tool: 'garage', label: 'garageTask', description: 'garageDescription' },
  { id: '{874B8BFD-1EF4-4828-9C5A-D0EA1049D28D}', tool: 'bridge', label: 'bridgeTask', description: 'bridgeDescription' },
  { id: '{7FD493FF-D6A7-4a13-A471-FB737641D8A0}', tool: 'girder', label: 'girderTask', description: 'girderDescription' },
  { id: '{3E66FC7A-2B58-4182-8A8E-2D5A01BE78E5}', tool: 'tunnel', label: 'tunnelTask', description: 'tunnelDescription' },
] as const;
export type SpecialRailTool = typeof specialRails[number]['tool'];
// SpeedLimitRailRoadController comboBoxSpeed: low, medium, fast.
export const speedTypes = (['low', 'medium', 'fast'] as const).map(speed => ({ id: speedIcons[speed].id, speed, label: ({ low: 'speedLow', medium: 'speedMedium', fast: 'speedFast' } as const)[speed] }));
export type Speed = typeof speedTypes[number]['speed'];
// PlatformController platform page: slim roofed/unroofed and wide (fat) platforms.
export const platformStyles = [
  { id: 'thin-roofed', label: 'platformRoofed', wide: false, roof: true },
  { id: 'thin', label: 'platformUnroofed', wide: false, roof: false },
  { id: 'wide', label: 'platformWide', wide: true, roof: false },
] as const;
export type PlatformStyle = typeof platformStyles[number];
// StationPassagewayController typeCombo.
export const passageMaterials = [
  { id: 'concrete', label: 'passageConcrete' }, { id: 'brown', label: 'passageBrown' }, { id: 'green', label: 'passageGreen' },
] as const;
export type PassageMaterial = typeof passageMaterials[number]['id'];
// SpecialStructureContributions. The terrace builder opens the terrain task in its terrace
// scope (Mountain2 was retired into core); the soccer stadium is a City buildings card.
export const specialStructures = [
  { id: '{28AF2E4F-AAF2-4007-84B8-5CCBD1DB10B0}', label: 'terraceTool', description: 'catalogTerraceDescription', preview: '{28AF2E4F-AAF2-4007-84B8-5CCBD1DB10B0}', tool: { tool: 'terrain', entry: { tool: 'terrain', scope: 'terrace' } } },
] as const satisfies readonly { id: string; label: keyof typeof messages.en; description: keyof typeof messages.en; preview: string; tool: { tool: Tool; entry?: ToolEntry } }[];
export const initialCatalogSelection: Record<CatalogCategory, string> = {
  city: fixedCityDefinitions[0].reference.recipeId, signal: signalTypes[0].id, stationary: stationaryTypes[0].id, station: stationDefinitions[0].reference.recipeId,
  platform: platformStyles[0].id, passage: passageMaterials[0].id, speed: speedTypes[0].id, pole: poleTypes[0].id, specialRail: specialRails[1].id,
  road: roadStyles[0].definition.contributionId, car: roadCars[0]?.reference.contributionId ?? '', accessory: roadAccessories[0]?.reference.contributionId ?? '', ground: staticGroundDefinitions[0].reference.recipeId,
  fence: fenceDefinitions.find(d => !d.remover)!.reference.recipeId, structure: specialStructures[0].id,
};
export const emptyCatalogQueries = (): Record<CatalogCategory, string> =>
  Object.fromEntries(catalogCategories.map(c => [c.id, ''])) as Record<CatalogCategory, string>;
export interface CatalogVariant {
  id: string;
  title: string;
  label: string;
  detail: string;
  // Omitted when the source shows no fixed price (cost depends on the placement).
  price?: number;
  // Source art drawn for this variant; null when the source has none to show.
  previewId?: string | null;
  // Contribution whose plugin supplies the author/plugin line; null for core parts.
  originId?: string | null;
  group?:string;
  subgroup?:string;
  sourceGroup?:string;
  sourceSubgroup?:string;
  categoryIds?:string[];
  search?:string;
  /** A short property shown as a label on the card. */
  tag?:string;
  /** A GenericStructure child: its parent, color and sprite (the card shows color and facing rows). */
  generic?:{parent:string;color:number;sprite:number;colors:number;sprites:number};
}
export interface CatalogItem {
  id: string;
  title: string;
  variants: CatalogVariant[];
}
export interface CatalogOptions {
  cityChoices?: Record<string, CityCatalogChoice>;
  platformDirection?: SignalDirection;
}
type Text = typeof messages.en;
type GroundDefinition = typeof groundCatalogDefinitions[number];
// LandController groupBox/indexSelector: one card per source <group>, numbered
// choices within it.
export function groundGroup(d: GroundDefinition, text: Text, locale: Locale = 'en', content?: RenderCatalog): { key: string; title: string; label: string } {
  if (d.reference.packId !== bundledPackId) {
    const c = content && catalogContribution(content, d.reference.contributionId);
    const groupText = c ? contentText(content, c, 'group', c.group ?? '', locale) : '';
    const nameText = c ? contentText(content, c, 'name', c.name ?? '', locale) : '';
    const title = groupText || nameText || d.reference.contributionId;
    const label = nameText || title;
    const key = `${d.reference.packId}/${c?.pluginId ?? ''}/${d.handler}/${c?.group || c?.name || d.reference.contributionId}`;
    return { key, title, label };
  }
  switch (d.handler) {
    case 'creek': return { key: 'creek', title: text.groundCreek, label: text.groundCreek };
    case 'vinyl': return { key: 'vinyl', title: text.groundVinyl, label: text[vinylGroundDefinitions.indexOf(d) === 0 ? 'groundVinylX' : 'groundVinylY'] };
    case 'forest': { const labels = forestGroundLabels(d.reference.recipeId); return { key: `forest/${labels.ground}`, title: `${text.terrainForest} · ${text[labels.ground]}`, label: text[labels.species] }; }
    case 'rice': return { key: 'rice', title: text.groundRicefield, label: `${text.groundRicefield} ${riceGroundDefinitions.indexOf(d) + 1}` };
    case 'random-land': return { key: 'mixed', title: text.groundMixed, label: `${text.groundMixed} ${mixedGroundDefinitions.indexOf(d) + 1}` };
    default: { const i = staticGroundDefinitions.indexOf(d); return { key: 'farmland', title: text.groundFarmland, label: `${text.groundFarmland} ${i % 4 + 1} / ${Math.floor(i / 4) + 1}` }; }
  }
}
export function groundLabel(d: GroundDefinition, text: Text, locale: Locale = 'en', content?: RenderCatalog): string { return groundGroup(d, text, locale, content).label; }
const single = (id: string, title: string, detail: string, extra: Partial<CatalogVariant> = {}): CatalogItem =>
  ({ id, title, variants: [{ id, title, label: '', detail, ...extra }] });
function unclassifiedCatalogItems(category: CatalogCategory, locale: Locale, content?: RenderCatalog, options: CatalogOptions | Record<string, CityCatalogChoice> = {}): CatalogItem[] {
  const text = messages[locale];
  // Older callers pass the city choices directly.
  const opts: CatalogOptions = 'cityChoices' in options || 'platformDirection' in options ? options as CatalogOptions : { cityChoices: options as Record<string, CityCatalogChoice> };
  const choices = opts.cityChoices ?? {};
  if(category==='city'){
    const groups=new Map<string,CatalogItem>();
    const generic=new Map(genericStructures.map(g=>[g.reference.contributionId,g]));
    for(const d of content?fixedCityCatalog(content,locale):[]){
      // G2: one card per GenericStructure parent; its children are chosen by color and facing.
      const parent=d.generatedFrom?generic.get(d.generatedFrom):undefined;
      const key=parent?JSON.stringify(['generic',parent.reference.packId,parent.reference.contributionId])
        :JSON.stringify([d.pluginId,d.kind,d.sourceGroup,d.sourceSubgroup,d.title,[d.sizeX,d.sizeY].sort((a,b)=>a-b),d.minimumHeight,d.maximumHeight,d.unitPrice,d.computerCannotBuild]);
      let group=groups.get(key);if(!group){group={id:key,title:parent&&d.orientation?`${d.title} · ${d.orientation}`:d.title,variants:[]};groups.set(key,group);}
      const label=parent?`${d.color!+1}·${d.sprite!+1}`:String(group.variants.length+1),choice=cityCatalogChoice(d.reference.recipeId,choices);
      const height=d.kind==='variable'?choice.height:d.minimumHeight;
      group.variants.push({id:d.reference.recipeId,title:`${d.title} · ${label}`,label,
        group:d.group,subgroup:d.subgroup,sourceGroup:d.sourceGroup,sourceSubgroup:d.sourceSubgroup,
        search:[d.reference.contributionId,d.reference.recipeId,d.pluginId,d.sourceGroup,d.sourceSubgroup,d.description,...Object.values(objectOrigin(content!,d.reference.recipeId,locale)??{})].join(' '),
        // Automatic-development eligibility, author and plugin stay in the placement dialog.
        detail:[d.group,d.subgroup,d.orientation,`${d.sizeX} × ${d.sizeY} × ${height}`].filter(Boolean).join(' · '),
        price:Number(d.unitPrice)*(d.kind==='variable'?choice.height:1),
        ...(parent?{generic:{parent:parent.reference.contributionId,color:d.color!,sprite:d.sprite!,colors:parent.colors,sprites:parent.sprites}}:{})});
    }
    return [...groups.values()];
  }
  if (category === 'signal') return signalTypes.map(type => single(type.id, signalTitle(type.id, locale, content), text[signalDescriptions[type.rule]], { price: 0 }));
  if (category === 'station') {
    const groups = new Map<string, CatalogItem>();
    for (const type of content ? stationCatalog(content, locale) : []) {
      // Authored orientations may swap X/Y. Keep their exact footprints while
      // grouping the same source family, plugin and construction economics.
      const footprint = [type.sizeX, type.sizeY].sort((a, b) => a - b);
      const key = JSON.stringify([type.pluginId, type.familyId, footprint, type.height, type.price, type.upkeep]);
      let group = groups.get(key);
      if (!group) { group = { id: key, title: type.familyTitle, variants: [] }; groups.set(key, group); }
      const label = (group.variants.length + 1).toLocaleString(locale);
      const name = [type.title, type.orientation].filter(Boolean).join(' · ');
      group.variants.push({ id: type.reference.recipeId, title: `${name} · ${label}`, label,
        detail: `${name} · ${type.description ? `${type.description} · ` : ''}${text.stationaryDimensions}: ${type.sizeX} × ${type.sizeY} × ${type.height} · ${text.stationUpkeep}: ¥${BigInt(type.upkeep).toLocaleString(locale)}`, price: Number(type.price) });
    }
    return [...groups.values()];
  }
  if (category === 'platform') {
    // ThinPlatform draws system:thin-<direction+roof>; FatPlatform system:fat-<axis>.
    const direction = opts.platformDirection ?? 2;
    return platformStyles.map(style => single(style.id, text[style.label], text[style.wide ? 'platformWideHelp' : 'platformHelp'], {
      previewId: style.wide ? `system:fat-${direction / 2 % 2}` : `system:thin-${direction + (style.roof ? 1 : 0)}`, originId: null,
      search: style.wide ? 'fat wide' : `thin slim ${style.roof ? 'roof' : ''}` }));
  }
  if (category === 'passage') return passageMaterials.map(m => single(m.id, text[m.label], text.passageSummary, { previewId: `system:${m.id}-passage-3`, originId: null }));
  if (category === 'speed') return speedTypes.map(s => single(s.id, text[s.label], text.speedDescription));
  if (category === 'pole') return poleTypes.map(p => single(p.id, poleTitle(p.id, locale, content), text.poleDescription));
  if (category === 'specialRail') return specialRails.map(r => single(r.id, text[r.label], text[r.description], { search: r.tool }));
  if (category === 'road') return roadStyles.map(s => single(s.definition.contributionId, roadTitle(s, locale, content),
    [roadGroupText(s, locale, content), roadDescription(s, locale, content)].filter(Boolean).join(' · '),
    // Either language finds the styles that suit diagonal roads.
    roadDiagonal(content, s.definition) ? { tag: text.roadDiagonalTag, search: Object.values(messages).map(m => m.roadDiagonalTag).join(' ') } : {}));
  // DummyCars ControllerForm lists every declaration (sorted); one card per declared
  // type, grouped under its vehicle in the tree. Placement is free.
  if (category === 'car') return roadCars.map(c => {
    const model = roadCarModel(c, locale);
    return single(c.reference.contributionId, roadCarTitle(c, locale), `${text.roadCarDescription} · ${text.roadCarColors}: ${c.colors.toLocaleString(locale)}`,
      { price: 0, group: model, sourceGroup: roadCarSourceModel(c), search: [c.name, model, c.pluginId].join(' ') });
  });
  // RoadAccessory ControllerForm lists every declaration by name. Placement is free.
  if (category === 'accessory') return roadAccessories.map(a => single(a.reference.contributionId, roadAccessoryTitle(a, locale, content), text.roadAccessoryDescription,
    { price: 0, search: [a.name, a.pluginId].join(' ') }));
  if (category === 'structure') return specialStructures.map(s => single(s.id, text[s.label], text[s.description], {
    previewId: s.preview }));
  if (category === 'fence') return fenceDefinitions.map(d => single(d.reference.recipeId, fenceLabel(d.reference.recipeId, locale, content), text.fence));
  if (category === 'ground') {
    const groups = new Map<string, CatalogItem>();
    for (const d of groundCatalogDefinitions) {
      const g = groundGroup(d, text, locale, content);
      let group = groups.get(g.key);
      if (!group) { group = { id: `ground/${g.key}`, title: g.title, variants: [] }; groups.set(g.key, group); }
      group.variants.push({ id: d.reference.recipeId, title: `${g.title} · ${g.label}`, label: (group.variants.length + 1).toLocaleString(locale),
        detail: g.label, price: Number(d.price), group: g.title, sourceGroup: g.key });
    }
    return [...groups.values()];
  }
  const groups = new Map<string, CatalogItem>();
  for (const type of stationaryTypes) {
    // Match the sister fork's family boundary: distinct plugins, footprints,
    // heights and prices remain separate. IDs and baked orientations stay exact.
    const key = JSON.stringify([type.pluginId, type.group, type.sizeX, type.sizeY, type.height, type.price]);
    const title = rowText(type, 'group', locale);
    let group = groups.get(key);
    if (!group) { group = { id: key, title, variants: [] }; groups.set(key, group); }
    group.variants.push({ id: type.id, title: `${title} · ${type.variant}`, label: type.variant.toLocaleString(locale),
      detail: `${text.stationaryDimensions}: ${type.sizeX} × ${type.sizeY} × ${type.height}`, price: type.price });
  }
  return [...groups.values()];
}
const recipeIndexes = new WeakMap<object, Map<string, { reference: { contributionId: string } }>>();
function definitionByRecipe(rows: readonly { reference: { recipeId: string; contributionId: string } }[]) {
  let index = recipeIndexes.get(rows);
  if (!index) { index = new Map(rows.map(d => [d.reference.recipeId, d])); recipeIndexes.set(rows, index); }
  return index;
}
export function catalogItems(category: CatalogCategory, locale: Locale, content?: RenderCatalog, options: CatalogOptions | Record<string, CityCatalogChoice> = {}): CatalogItem[] {
  if (!content || category === 'platform' || category === 'passage' || category === 'speed') return [];
  const contributions = new Map(content.contributions?.map(c => [c.id, c]) ?? []);
  const contributionId = (id: string) => {
    // A GenericStructure child's categories are its parent's.
    if (category === 'city') { const d = fixedCityDefinition(id); return d?.generatedFrom ?? d?.reference.contributionId; }
    if (category === 'station') return definitionByRecipe(stationDefinitions).get(id)?.reference.contributionId;
    if (category === 'ground') return definitionByRecipe(groundCatalogDefinitions).get(id)?.reference.contributionId;
    if (category === 'fence') return definitionByRecipe(fenceDefinitions).get(id)?.reference.contributionId;
    return id;
  };
  return unclassifiedCatalogItems(category, locale, content, options).flatMap(item => {
    const variants = item.variants.flatMap(variant => {
      const contrib = contributions.get(contributionId(variant.id) ?? '');
      const categoryIds = contrib?.categories
        ? contrib.categories.filter(c => !c.hide).map(c => c.byid).filter(Boolean)
        : contrib?.declaration?.children.filter(c => c.tag === 'category' && c.attributes.hide !== 'true').map(c => c.attributes.byid).filter(Boolean) ?? [];
      return categoryIds.length ? [{...variant, categoryIds}] : [];
    });
    return variants.length ? [{...item, variants}] : [];
  });
}
const staticIds: Partial<Record<CatalogCategory, readonly string[]>> = {
  signal: signalTypes.map(t => t.id), stationary: stationaryTypes.map(t => t.id), platform: platformStyles.map(s => s.id),
  passage: passageMaterials.map(m => m.id), speed: speedTypes.map(s => s.id), pole: poleTypes.map(p => p.id),
  specialRail: specialRails.map(r => r.id), road: roadStyles.map(s => s.definition.contributionId),
  car: roadCars.map(c => c.reference.contributionId), accessory: roadAccessories.map(a => a.reference.contributionId),
  ground: groundCatalogDefinitions.map(d => d.reference.recipeId), fence: fenceDefinitions.map(d => d.reference.recipeId),
  structure: specialStructures.map(s => s.id),
};
export function isCatalogItem(category: CatalogCategory, id: string): boolean {
  if(category==='city')return !!fixedCityDefinition(id);
  if (category === 'station') return stationDefinitions.some(type => type.reference.recipeId === id);
  return staticIds[category]?.includes(id) ?? false;
}
// The task a catalog choice opens (the catalog never changes a tool's command).
export function catalogTool(category: CatalogCategory, id: string): { tool: Tool; entry?: ToolEntry } {
  switch (category) {
    case 'platform': return { tool: 'station', entry: { tool: 'station', tab: 'platform' } };
    case 'passage': return { tool: 'station', entry: { tool: 'station', tab: 'passage' } };
    case 'specialRail': return { tool: specialRails.find(r => r.id === id)?.tool ?? 'bridge' };
    case 'structure': return (specialStructures.find(s => s.id === id) ?? specialStructures[0]).tool;
    case 'ground': return { tool: 'land', entry: { tool: 'land', action: 'cover' } };
    case 'fence': return { tool: 'land', entry: { tool: 'land', action: 'fence' } };
    default: return { tool: category };
  }
}
// The category a task's selector belongs to, for the tools whose choice is a
// catalog entry. Station and land tasks name their page's category themselves.
export function toolCategory(tool: Tool): CatalogCategory | undefined {
  if (tool === 'land') return 'ground';
  if (specialRails.some(r => r.tool === tool)) return 'specialRail';
  return (['city', 'signal', 'stationary', 'station', 'speed', 'pole', 'road', 'car', 'accessory'] as const).find(c => c === tool);
}
export const specialRailId = (tool: Tool) => specialRails.find(r => r.tool === tool)?.id;
/** The designs Random design draws from after a card's choice: every numbered design, or for a
 * GenericStructure card every color at the chosen facing (ExAV's random color; the facing stays). */
export function cityDesigns(item: CatalogItem | undefined, chosen: string): string[] {
  const generic = item?.variants.find(v => v.id === chosen)?.generic;
  return item?.variants.filter(v => !generic || v.generic?.sprite === generic.sprite).map(v => v.id) ?? [];
}
/** The child of a GenericStructure card at another color or facing. */
export function genericVariant(item: CatalogItem, chosen: CatalogVariant, patch: { color?: number; sprite?: number }): string | undefined {
  const g = chosen.generic;
  if (!g) return;
  const color = patch.color ?? g.color, sprite = patch.sprite ?? g.sprite;
  return item.variants.find(v => v.generic?.color === color && v.generic.sprite === sprite)?.id;
}
// P9-11: the cards a tree node shows. A card belongs to a node when one of its
// choices does; the search matches any of the card's text, as before.
export function inCatalogFilter(variant: CatalogVariant, filter: CatalogFilter): boolean {
  if (filter.group.startsWith('tax:')) return variant.categoryIds?.some(id => id.startsWith(filter.group.slice(4))) ?? false;
  return (filter.group === '*' || (variant.sourceGroup ?? '') === filter.group) &&
    (filter.subgroup === '*' || (variant.sourceSubgroup ?? '') === filter.subgroup);
}
const searchTexts = new WeakMap<object,{locale:Locale;text:string}>();
const searchText = (key: object, locale: Locale, make: () => string): string => {
  let cached = searchTexts.get(key);
  if (cached?.locale !== locale) { cached = {locale,text:make().toLocaleLowerCase(locale)}; searchTexts.set(key,cached); }
  return cached!.text;
};
const catalogText = (item: CatalogItem, variants: readonly CatalogVariant[], locale: Locale): string =>
  `${item.title.toLocaleLowerCase(locale)} ${variants.map(v => searchText(v,locale,() => `${v.title} ${v.detail} ${v.search ?? ''}`)).join(' ')}`;
export function visibleCatalogItems(items: readonly CatalogItem[], filter: CatalogFilter, query: string, locale: Locale): CatalogItem[] {
  const q = query.trim().toLocaleLowerCase(locale);
  return items.flatMap(item => {
    const variants = item.variants.filter(v => inCatalogFilter(v, filter));
    if (!variants.length || q && !catalogText(item,variants,locale).includes(q)) return [];
    return [{...item,variants}];
  });
}
export interface CatalogTreeNode {
  // Stable identity: the ExAV category ID, never its translated label.
  id: string;
  kind: 'category' | 'group' | 'subgroup';
  label: string;
  // Cards under this node that match the category's search.
  count: number;
  members: number;
  category?: CatalogCategory;
  filter?: CatalogFilter;
  children: CatalogTreeNode[];
}
export const catalogNodeId = (category: CatalogCategory, filter: CatalogFilter = allCatalogFilter): string =>
  filter.group === '*' ? category : JSON.stringify(filter.subgroup === '*' ? [category, filter.group] : [category, filter.group, filter.subgroup]);

// Category IDs are the stable ExAV IDs; no source-group or name inference is used.
export const catalogTaxonomyIcons = Object.fromEntries(exavCategories.filter(c => c.icon).map(c => [`tax:${c.id}`, c.icon!]));
export function catalogVariantFilter(variant: CatalogVariant, tree: readonly CatalogTreeNode[], category: CatalogCategory): CatalogFilter {
  const id = [...(variant.categoryIds ?? [])].sort((a,b) => b.length-a.length).find(id => catalogNodePath(tree, `tax:${id}`).length);
  return id ? {group:`tax:${id}`,subgroup:'*'} : allCatalogFilter;
}
export function catalogTree(locale: Locale, itemsOf: (category: CatalogCategory) => readonly CatalogItem[],
  queries: Partial<Record<CatalogCategory, string>> = {}): CatalogTreeNode[] {
  const text = messages[locale];
  const families = catalogBrowsableCategories.map(({id}) => ({id,items:itemsOf(id),query:queries[id] ?? ''}));
  // Visit each card once, with only the nodes its variants name: a scan of every card per node
  // costs (nodes x cards), which stalls on thousands of optional-pack cards.
  const known = new Set([...exavCategories.map(c => c.id), '00']);
  const memberCounts = new Map<string,number>(), matchCounts = new Map<string,number>();
  for (const {items,query} of families) {
    const q = query.trim().toLocaleLowerCase(locale);
    for (const item of items) {
      const byNode = new Map<string,CatalogVariant[]>();
      for (const variant of item.variants) {
        const ids = new Set<string>();
        for (const id of variant.categoryIds ?? []) for (let end=1; end<=id.length; end++) if (known.has(id.slice(0,end))) ids.add(id.slice(0,end));
        for (const id of ids) { const list=byNode.get(id); if (list) list.push(variant); else byNode.set(id,[variant]); }
      }
      for (const [id,variants] of byNode) {
        memberCounts.set(id,(memberCounts.get(id) ?? 0)+1);
        if (!q || catalogText(item,variants,locale).includes(q)) matchCounts.set(id,(matchCounts.get(id) ?? 0)+1);
      }
    }
  }
  const count = (filter: CatalogFilter, searching: boolean) => (searching ? matchCounts : memberCounts).get(filter.group.slice(4)) ?? 0;
  const nodes = new Map<string,CatalogTreeNode>();
  for (const source of exavCategories) {
    const filter = {group:`tax:${source.id}`,subgroup:'*'};
    const members = count(filter,false);
    if (!members) continue;
    nodes.set(source.id,{id:`tax:${source.id}`,kind:'category',label:source.names[matchLocale(locale,Object.keys(source.names)) ?? 'en'],
      count:count(filter,true),members,filter,children:[]});
  }
  const uncategorizedFilter = {group:'tax:00',subgroup:'*'};
  const uncategorized = count(uncategorizedFilter,false);
  if (uncategorized) nodes.set('00',{id:'tax:00',kind:'category',label:text.cityUngrouped,
    count:count(uncategorizedFilter,true),members:uncategorized,filter:uncategorizedFilter,children:[]});
  const roots:CatalogTreeNode[]=[];
  for (const [id,node] of nodes) {
    const parent = nodes.get(id.slice(0,-2));
    if (parent) parent.children.push(node); else roots.push(node);
  }
  const toolChildren = catalogBrowsableCategories.flatMap(({id,label}) => {
    const items = itemsOf(id);
    if (!items.length) return [];
    return [{id,kind:'category' as const,label:text[label],count:visibleCatalogItems(items,allCatalogFilter,queries[id] ?? '',locale).length,
      members:items.length,category:id,filter:allCatalogFilter,children:[]}];
  });
  roots.push({id:'tools',kind:'category',label:text.catalogByTool,
    count:toolChildren.reduce((sum,node)=>sum+node.count,0),members:toolChildren.reduce((sum,node)=>sum+node.members,0),
    filter:allCatalogFilter,children:toolChildren});
  return roots;
}
// The nodes from the top level down to the node with this id (empty when absent).
export function catalogNodePath(tree: readonly CatalogTreeNode[], id: string): CatalogTreeNode[] {
  for (const node of tree) {
    if (node.id === id) return [node];
    const path = catalogNodePath(node.children, id);
    if (path.length) return [node, ...path];
  }
  return [];
}
// Hides every node with no cards matching the search, as CategoryTreeWnd's EraseBlankNodes
// does for nodes with no entries. ExAV makes this optional (全表示, Show all); the port has no
// such switch, because the tree never contains empty categories and a search is easily cleared.
// The selected node and its ancestors stay, so the selection is never lost
// (ExAV would remove it and leave nothing selected).
export function prunedCatalogTree(tree: readonly CatalogTreeNode[], keep: string): CatalogTreeNode[] {
  const kept = new Set(catalogNodePath(tree, keep).map(n => n.id));
  const prune = (nodes: readonly CatalogTreeNode[]): CatalogTreeNode[] =>
    nodes.filter(n => n.count > 0 || kept.has(n.id)).map(n => ({ ...n, children: prune(n.children) }));
  return prune(tree);
}
