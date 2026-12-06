// Stable ExAV soccerStadium ContributionImpl and PlacementController (a
// FixedSizeStructController). Original authors, LGPL-2.1-or-later. P8-17.
import type {FixedCityQuery,Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {cityProfile} from './city-state.ts';
import {railwayRevision} from './railway-edit.ts';

// The anonymous StructureContributionImpl: 10x6x2, price and capacity.
export const stadiumDefinition=cityProfile.structures.find(d=>d.kind==='stadium')!;
const same=(a:{packId:string;contributionId:string;recipeId:string},b:typeof a)=>a.packId===b.packId&&a.contributionId===b.contributionId&&a.recipeId===b.recipeId;
export const isStadium=(definition:{packId:string;contributionId:string;recipeId:string})=>same(definition,stadiumDefinition.reference);
// PlacementController.isSelectable/remove in remove mode: only a completed
// StadiumStructure (a construction site is not one).
export function stadiumAt(read:ReadState|undefined,p:Position){
 const d=stadiumDefinition;
 return read?.mixed?.city?.structures.find(b=>isStadium(b.definition)&&!b.construction.length&&
  p.x>=b.location.x&&p.x<b.location.x+d.sizeX&&p.y>=b.location.y&&p.y<b.location.y+d.sizeY&&p.z>=b.location.z&&p.z<b.location.z+b.height);
}
// The shared city command reviews the stadium with its own legacy-player rules
// (level ground, silently reclaimable occupants, no spend until completion).
export function stadiumQuery(read:ReadState,position:Position,remove:boolean):FixedCityQuery|undefined{
 const revision=railwayRevision(read);if(revision===undefined)return;
 const b=remove?stadiumAt(read,position):undefined;if(remove&&!b)return;
 return {expectedWorldEpoch:read.worldEpoch,expectedGeometryRevision:revision,expectedMinute:read.tick,
  expectedContentVersion:read.contentVersion as FixedCityQuery['expectedContentVersion'],action:remove?'remove':'place',position,
  definition:remove?null:{...stadiumDefinition.reference},ownerId:b?.id??'0',expectedOwnerRevision:b?.revision??'0'};
}
