// What covers the ground at a selected terrain voxel, for the Selected object panel.
import type { Position } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
import type { TerrainTarget } from './terrain-renderer.ts';
import { groundCatalogDefinitions } from './land-edit.ts';
import { groundGroup } from './building-catalog.ts';
import { same } from './map-display.ts';
import { surfaceOccupant } from './terrain-edit.ts';
import { messages, type Locale } from './localization.ts';
import type { RenderCatalog } from './content-recipes.ts';

const terrainLabels = { ground: 'terrainGround', mountain: 'terrainMountain', water: 'terrainWater', underground: 'terrainUnderground', terrace: 'terrainTerrace', cliff: 'terrainCliff' } as const;

/** The terrain's own shape, and its ground cover: undefined where none can lie (sea, cuts, terrace walls), null for bare ground. */
export function terrainDescription(read: ReadState, position: Position, surface: TerrainTarget['surface'], locale: Locale, content?: RenderCatalog): { terrain: string; cover?: string | null } {
  const text = messages[locale], occupant = surfaceOccupant(read, position);
  // Forests and creeks are covers. The ground below them is flat or a slope.
  const sloped = occupant?.kind === 'mountain' && !!(occupant.ne || occupant.se || occupant.sw || occupant.nw);
  const terrain = text[terrainLabels[surface === 'forest' || surface === 'creek' ? sloped ? 'mountain' : 'ground' : surface]];
  if (surface === 'water' || surface === 'underground' || surface === 'terrace') return { terrain };
  const recipeId = (read.mixed?.city?.ground.find(g => same(g.location, position))?.definition ?? occupant?.forest?.definition ??
    (occupant?.kind === 'creek' ? read.entities?.find(e => e.id === occupant.entityId)?.definition : undefined))?.recipeId;
  if (!recipeId) return { terrain, cover: null };
  const definition = groundCatalogDefinitions.find(d => d.reference.recipeId === recipeId);
  if (!definition) return { terrain, cover: text[occupant?.kind === 'creek' ? 'terrainCreek' : occupant?.forest ? 'terrainForest' : 'groundCover'] };
  const { title, label } = groundGroup(definition, text, locale, content);
  return { terrain, cover: definition.handler === 'forest' && title !== label ? `${text.terrainForest} · ${label}` : label };
}
