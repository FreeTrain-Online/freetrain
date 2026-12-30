// Stable ExAV 2.1.1.12: Platform.warningIcon and its drawing in FatPlatformVoxel.draw and
// ThinPlatform.RailRoadImpl.drawAfter. Original authors; LGPL-2.1-or-later.
import type {StationPlatform} from '../generated/contracts.ts';
import {instantiate,variantKey,type Layer,type Recipe,type Variant} from './content-recipes.ts';

export const platformWarningRecipe='system:platform-warning';
/** A platform with no host shows the icon on its first voxel. */
export const warnsAt=(platform:Pick<StationPlatform,'hostId'>,index:number)=>platform.hostId===null&&index===0;
/** The icon, in front of the platform's own art and of a car on its track. */
export function platformWarningLayers(recipes:ReadonlyMap<string,Recipe>,variant:Variant,entityId:string,position:[number,number,number]):Layer[] {
  const recipe=recipes.get(platformWarningRecipe);
  if(!recipe||recipe.frames.some(f=>f.status!=='ready'||!f.masks?.[variantKey(variant)]))throw new Error('Platform warning recipe unavailable');
  return instantiate(recipe,entityId,position).map(layer=>({...layer,frame:{...layer.frame,stage:40}}));
}
