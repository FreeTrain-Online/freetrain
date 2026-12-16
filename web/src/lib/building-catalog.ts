import {cityCatalogChoice,type CityCatalogChoice,fixedCityDefinitions,fixedCityCatalog} from './fixed-city-edit.ts';
import {objectOrigin} from './object-provenance.ts';
import { stationDefinitions, stationCatalog } from './station-building-edit.ts';
import type { RenderCatalog } from './content-recipes.ts';
import stationaryTypes from '../generated/stationary-types.json' with { type: 'json' };
import { messages, type Locale } from './localization.ts';
import {speedIcons} from './speed-limit-display.ts';
import {roadStyles} from './road-art.ts';
import {roadCars,roadCarModel,roadCarSourceModel,roadCarTitle} from './road-cars.ts';
import {groundCatalogDefinitions,staticGroundDefinitions,mixedGroundDefinitions,forestGroundLabels,riceGroundDefinitions,vinylGroundDefinitions} from './land-edit.ts';
import {fenceDefinitions,fenceName} from './fence-edit.ts';
import {stadiumDefinition} from './stadium-edit.ts';
import type {Tool,ToolEntry} from './game-ui.ts';

// Every selector family shares this catalog (P9-10). The order follows ExAV's
// menu bar: Rail, Road, then Construction. Entries use the same contribution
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
  { id: 'car', label: 'roadCarTask' },
  { id: 'city', label: 'cityTask' },
  { id: 'ground', label: 'menuGround' },
  { id: 'fence', label: 'fence' },
  { id: 'structure', label: 'catalogSpecialStructures' },
] as const;
export type CatalogCategory = typeof catalogCategories[number]['id'];
// P9-11 (OWNER-CATEGORY-TREE-2026-12-08): CategoryTreeWnd becomes the catalog's
// category tree. Its top level is ExAV's menu bar (Rail, Road, Construction); the
// categories follow in catalogCategories order.
export const catalogMenuGroups = [
  { id: 'rail', label: 'menuRail', categories: ['station', 'platform', 'passage', 'stationary', 'signal', 'speed', 'pole', 'specialRail'] },
  { id: 'road', label: 'menuRoad', categories: ['road', 'car'] },
  { id: 'construction', label: 'menuConstruction', categories: ['city', 'ground', 'fence', 'structure'] },
] as const satisfies readonly { id: string; label: keyof typeof messages.en; categories: readonly CatalogCategory[] }[];
// A tree node below a category: a source group and optionally its subgroup
// ('*' is every value). Values are the source's own strings, never labels.
export interface CatalogFilter { group: string; subgroup: string }
export const allCatalogFilter: CatalogFilter = Object.freeze({ group: '*', subgroup: '*' });
export const emptyCatalogFilters = (): Record<CatalogCategory, CatalogFilter> =>
  Object.fromEntries(catalogCategories.map(c => [c.id, allCatalogFilter])) as Record<CatalogCategory, CatalogFilter>;
export const signalTypes = [
  { id: '{5349DE2A-DF3E-49B4-87A0-973105B7E6A4}', label: 'signalThreeAspect' },
  { id: '{6FA55842-E693-414f-A120-0A3D0C613B21}', label: 'signalShunting' },
] as const;
export type SignalType = typeof signalTypes[number]['id'];
export const signalDirections = [
  { value: 0, label: 'signalNorth' }, { value: 2, label: 'signalEast' },
  { value: 4, label: 'signalSouth' }, { value: 6, label: 'signalWest' },
] as const;
export type SignalDirection = typeof signalDirections[number]['value'];
// ElectricPole ControllerForm typeBox, in plugin order.
export const poleTypes = [
  { id: '{DDF7F835-8100-45fd-8AE7-EC498796D387}', label: 'poleDouble1' },
  { id: '{DD7D4548-5E0E-48e4-AB6E-64A443C240F7}', label: 'poleDouble2' },
  { id: '{86E56A60-19DF-4ba7-BFE8-ABFBDF5DFA0A}', label: 'poleSingle1' },
  { id: '{FD1635C1-05BF-41af-9185-4891B983E2A4}', label: 'poleSingle2' },
] as const;
export type PoleType = typeof poleTypes[number]['id'];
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
// SpecialStructureContributions in Construction menu order. Mountain2 and the
// terrace builder are the terrain task's rectangle and terrace scopes.
export const specialStructures = [
  { id: '{458C17B4-9426-4060-97B5-9A7090664175}', label: 'stadiumTask', description: 'stadiumDescription', preview: stadiumDefinition.reference.recipeId, tool: { tool: 'stadium' } },
  { id: '{67F02513-0FAE-49ec-8821-B1B90928B053}', label: 'rectangleTool', description: 'catalogMountainDescription', preview: null, tool: { tool: 'terrain', entry: { tool: 'terrain', scope: 'rectangle' } } },
  { id: '{28AF2E4F-AAF2-4007-84B8-5CCBD1DB10B0}', label: 'terraceTool', description: 'catalogTerraceDescription', preview: '{28AF2E4F-AAF2-4007-84B8-5CCBD1DB10B0}', tool: { tool: 'terrain', entry: { tool: 'terrain', scope: 'terrace' } } },
] as const satisfies readonly { id: string; label: keyof typeof messages.en; description: keyof typeof messages.en; preview: string | null; tool: { tool: Tool; entry?: ToolEntry } }[];
export const roadPreviewPatterns = 3;
export const initialCatalogSelection: Record<CatalogCategory, string> = {
  city: fixedCityDefinitions[0].reference.recipeId, signal: signalTypes[0].id, stationary: stationaryTypes[0].id, station: stationDefinitions[0].reference.recipeId,
  platform: platformStyles[0].id, passage: passageMaterials[0].id, speed: speedTypes[0].id, pole: poleTypes[0].id, specialRail: specialRails[1].id,
  road: roadStyles[0].definition.contributionId, car: roadCars[0]?.reference.contributionId ?? '', ground: staticGroundDefinitions[0].reference.recipeId,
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
  search?:string;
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
export function groundGroup(d: GroundDefinition, text: Text): { key: string; title: string; label: string } {
  switch (d.handler) {
    case 'creek': return { key: 'creek', title: text.groundCreek, label: text.groundCreek };
    case 'vinyl': return { key: 'vinyl', title: text.groundVinyl, label: text[vinylGroundDefinitions.indexOf(d) === 0 ? 'groundVinylX' : 'groundVinylY'] };
    case 'forest': { const labels = forestGroundLabels(d.reference.recipeId); return { key: `forest/${labels.ground}`, title: `${text.terrainForest} · ${text[labels.ground]}`, label: text[labels.species] }; }
    case 'rice': return { key: 'rice', title: text.groundRicefield, label: `${text.groundRicefield} ${riceGroundDefinitions.indexOf(d) + 1}` };
    case 'random-land': return { key: 'mixed', title: text.groundMixed, label: `${text.groundMixed} ${mixedGroundDefinitions.indexOf(d) + 1}` };
    default: { const i = staticGroundDefinitions.indexOf(d); return { key: 'farmland', title: text.groundFarmland, label: `${text.groundFarmland} ${i % 4 + 1} / ${Math.floor(i / 4) + 1}` }; }
  }
}
export function groundLabel(d: GroundDefinition, text: Text): string { return groundGroup(d, text).label; }
const single = (id: string, title: string, detail: string, extra: Partial<CatalogVariant> = {}): CatalogItem =>
  ({ id, title, variants: [{ id, title, label: '', detail, ...extra }] });
export function catalogItems(category: CatalogCategory, locale: Locale, content?: RenderCatalog, options: CatalogOptions | Record<string, CityCatalogChoice> = {}): CatalogItem[] {
  const text = messages[locale];
  // Older callers pass the city choices directly.
  const opts: CatalogOptions = 'cityChoices' in options || 'platformDirection' in options ? options as CatalogOptions : { cityChoices: options as Record<string, CityCatalogChoice> };
  const choices = opts.cityChoices ?? {};
  if(category==='city'){
    const groups=new Map<string,CatalogItem>();
    for(const d of content?fixedCityCatalog(content,locale):[]){
      const key=JSON.stringify([d.pluginId,d.kind,d.sourceGroup,d.sourceSubgroup,d.title,[d.sizeX,d.sizeY].sort((a,b)=>a-b),d.minimumHeight,d.maximumHeight,d.unitPrice,d.computerCannotBuild]);
      let group=groups.get(key);if(!group){group={id:key,title:d.title,variants:[]};groups.set(key,group);}
      const label=String(group.variants.length+1),choice=cityCatalogChoice(d.reference.recipeId,choices);
      const height=d.kind==='variable'?choice.height:d.minimumHeight;
      group.variants.push({id:d.reference.recipeId,title:`${d.title} · ${label}`,label,
        group:d.group,subgroup:d.subgroup,sourceGroup:d.sourceGroup,sourceSubgroup:d.sourceSubgroup,
        search:[d.reference.contributionId,d.reference.recipeId,d.pluginId,d.sourceGroup,d.sourceSubgroup,d.description,...Object.values(objectOrigin(content!,d.reference.recipeId,locale)??{})].join(' '),
        // Automatic-development eligibility, author and plugin stay in the placement dialog.
        detail:[d.group,d.subgroup,d.orientation,`${d.sizeX} × ${d.sizeY} × ${height}`].filter(Boolean).join(' · '),
        price:Number(d.unitPrice)*(d.kind==='variable'?choice.height:1)});
    }
    return [...groups.values()];
  }
  if (category === 'signal') return signalTypes.map(type => single(type.id, text[type.label], text.signalDescription, { price: 0 }));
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
  if (category === 'pole') return poleTypes.map(p => single(p.id, text[p.label], text.poleDescription));
  if (category === 'specialRail') return specialRails.map(r => single(r.id, text[r.label], text[r.description], { search: r.tool }));
  if (category === 'road') return roadStyles.map(s => single(s.definition.contributionId, text[s.label], `${text[s.group]} · ${text[s.description]}`));
  // DummyCars ControllerForm lists every declaration (sorted); one card per declared
  // type, grouped under its vehicle in the tree. Placement is free.
  if (category === 'car') return roadCars.map(c => {
    const model = roadCarModel(c, locale);
    return single(c.reference.contributionId, roadCarTitle(c, locale), `${text.roadCarDescription} · ${text.roadCarColors}: ${c.colors.toLocaleString(locale)}`,
      { price: 0, group: model, sourceGroup: roadCarSourceModel(c), search: [c.name, model, c.pluginId].join(' ') });
  });
  if (category === 'structure') return specialStructures.map(s => single(s.id, text[s.label], text[s.description], {
    previewId: s.preview, ...(s.id === specialStructures[0].id ? { price: Number(stadiumDefinition.unitPrice) } : {}) }));
  if (category === 'fence') return fenceDefinitions.map(d => single(d.reference.recipeId, text[fenceName(d.reference.recipeId)], text.fence));
  if (category === 'ground') {
    const groups = new Map<string, CatalogItem>();
    for (const d of groundCatalogDefinitions) {
      const g = groundGroup(d, text);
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
    const key = JSON.stringify([type.pluginId, type.groupJa, type.sizeX, type.sizeY, type.height, type.price]);
    const title = locale === 'ja' ? type.groupJa : type.groupEn;
    let group = groups.get(key);
    if (!group) { group = { id: key, title, variants: [] }; groups.set(key, group); }
    group.variants.push({ id: type.id, title: `${title} · ${type.variant}`, label: type.variant.toLocaleString(locale),
      detail: `${text.stationaryDimensions}: ${type.sizeX} × ${type.sizeY} × ${type.height}`, price: type.price });
  }
  return [...groups.values()];
}
const staticIds: Partial<Record<CatalogCategory, readonly string[]>> = {
  signal: signalTypes.map(t => t.id), stationary: stationaryTypes.map(t => t.id), platform: platformStyles.map(s => s.id),
  passage: passageMaterials.map(m => m.id), speed: speedTypes.map(s => s.id), pole: poleTypes.map(p => p.id),
  specialRail: specialRails.map(r => r.id), road: roadStyles.map(s => s.definition.contributionId),
  car: roadCars.map(c => c.reference.contributionId),
  ground: groundCatalogDefinitions.map(d => d.reference.recipeId), fence: fenceDefinitions.map(d => d.reference.recipeId),
  structure: specialStructures.map(s => s.id),
};
export function isCatalogItem(category: CatalogCategory, id: string): boolean {
  if(category==='city')return fixedCityDefinitions.some(d=>d.reference.recipeId===id);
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
  if (tool === 'stadium') return 'structure';
  if (specialRails.some(r => r.tool === tool)) return 'specialRail';
  return (['city', 'signal', 'stationary', 'station', 'speed', 'pole', 'road', 'car'] as const).find(c => c === tool);
}
export const specialRailId = (tool: Tool) => specialRails.find(r => r.tool === tool)?.id;
// P9-11: the cards a tree node shows. A card belongs to a node when one of its
// choices does; the search matches any of the card's text, as before.
export function inCatalogFilter(variant: CatalogVariant, filter: CatalogFilter): boolean {
  return (filter.group === '*' || (variant.sourceGroup ?? '') === filter.group) &&
    (filter.subgroup === '*' || (variant.sourceSubgroup ?? '') === filter.subgroup);
}
export function visibleCatalogItems(items: readonly CatalogItem[], filter: CatalogFilter, query: string, locale: Locale): CatalogItem[] {
  const q = query.trim().toLocaleLowerCase(locale);
  return items.filter(item => item.variants.some(v => inCatalogFilter(v, filter)) &&
    `${item.title} ${item.variants.map(v => `${v.title} ${v.detail} ${v.search ?? ''}`).join(' ')}`.toLocaleLowerCase(locale).includes(q));
}
export interface CatalogTreeNode {
  // Stable identity: the menu group, or the category and source values (never a label).
  id: string;
  kind: 'menu' | 'category' | 'group' | 'subgroup';
  label: string;
  // Cards under this node that match the category's search.
  count: number;
  category?: CatalogCategory;
  filter?: CatalogFilter;
  children: CatalogTreeNode[];
}
export const catalogNodeId = (category: CatalogCategory, filter: CatalogFilter = allCatalogFilter): string =>
  filter.group === '*' ? category : JSON.stringify(filter.subgroup === '*' ? [category, filter.group] : [category, filter.group, filter.subgroup]);
// The deepest node holding a choice: its category, source group and subgroup.
export function catalogVariantFilter(variant: CatalogVariant, tree: readonly CatalogTreeNode[], category: CatalogCategory): CatalogFilter {
  const node = catalogNodePath(tree, catalogNodeId(category, { group: variant.sourceGroup ?? '', subgroup: variant.sourceSubgroup ?? '' })).at(-1) ??
    catalogNodePath(tree, catalogNodeId(category, { group: variant.sourceGroup ?? '', subgroup: '*' })).at(-1);
  return node?.filter ?? allCatalogFilter;
}
// Every category in menu order. Categories whose choices carry a source group
// (City buildings' XML <group>/<subgroup>, ground cover's LandController group)
// get one child per group in source order; a group gets subgroups only when one
// of its choices names a subgroup. An empty value is the "Not specified" node.
export function catalogTree(locale: Locale, itemsOf: (category: CatalogCategory) => readonly CatalogItem[],
  queries: Partial<Record<CatalogCategory, string>> = {}): CatalogTreeNode[] {
  const text = messages[locale];
  return catalogMenuGroups.map(menu => {
    const children = menu.categories.map((category): CatalogTreeNode => {
      const items = itemsOf(category), query = queries[category] ?? '';
      const count = (filter: CatalogFilter) => visibleCatalogItems(items, filter, query, locale).length;
      const variants = items.flatMap(i => i.variants).filter(v => v.sourceGroup !== undefined);
      const groups = new Map<string, { label: string; subgroups: Map<string, string> }>();
      for (const v of variants) {
        const key = v.sourceGroup!;
        if (!groups.has(key)) groups.set(key, { label: v.group || text.cityUngrouped, subgroups: new Map() });
        const subgroups = groups.get(key)!.subgroups, sub = v.sourceSubgroup ?? '';
        if (!subgroups.has(sub)) subgroups.set(sub, v.subgroup || text.cityUngrouped);
      }
      const groupNodes = [...groups].map(([group, g]): CatalogTreeNode => {
        const filter = { group, subgroup: '*' };
        const named = [...g.subgroups.keys()].some(s => s !== '');
        return { id: catalogNodeId(category, filter), kind: 'group', label: g.label, count: count(filter), category, filter,
          children: named ? [...g.subgroups].map(([subgroup, label]) => {
            const f = { group, subgroup };
            return { id: catalogNodeId(category, f), kind: 'subgroup', label, count: count(f), category, filter: f, children: [] };
          }) : [] };
      });
      const label = text[catalogCategories.find(c => c.id === category)!.label];
      return { id: catalogNodeId(category), kind: 'category', label, count: count(allCatalogFilter), category, filter: allCatalogFilter, children: groupNodes };
    });
    return { id: `menu:${menu.id}`, kind: 'menu', label: text[menu.label], count: children.reduce((n, c) => n + c.count, 0), children };
  });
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
// CategoryTreeWnd 全表示 (Show all), on by default. Off, EraseBlankNodes removes
// every node with no entries; here "entries" are the cards matching the search.
// The selected node and its ancestors stay, so the current choice is never lost
// (ExAV would remove it and leave nothing selected).
export function prunedCatalogTree(tree: readonly CatalogTreeNode[], showAll: boolean, keep: string): CatalogTreeNode[] {
  if (showAll) return [...tree];
  const kept = new Set(catalogNodePath(tree, keep).map(n => n.id));
  const prune = (nodes: readonly CatalogTreeNode[]): CatalogTreeNode[] =>
    nodes.filter(n => n.count > 0 || kept.has(n.id)).map(n => ({ ...n, children: prune(n.children) }));
  return prune(tree);
}
