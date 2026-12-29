// Stable ExAV soccerStadium StructureContributionImpl. Original authors, LGPL-2.1-or-later. P8-17.
// ExAV places and removes the stadium with its own controller; here it is a City buildings
// design, and the Remove tool removes it (owner direction 29 December 2026).
import {cityProfile} from './city-state.ts';

// The anonymous StructureContributionImpl: 10x6x2, price and capacity.
export const stadiumDefinition=cityProfile.structures.find(d=>d.kind==='stadium')!;
const same=(a:{packId:string;contributionId:string;recipeId:string},b:typeof a)=>a.packId===b.packId&&a.contributionId===b.contributionId&&a.recipeId===b.recipeId;
export const isStadium=(definition:{packId:string;contributionId:string;recipeId:string})=>same(definition,stadiumDefinition.reference);
