// ExAV TATModalController: a click on a junction, platform or station opens its settings in the chosen diagram,
// and an arrow on every junction shows the way it sends trains.
import type {Heading,Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import type {Selection} from './map-renderer.ts';
import {fleetRailPorts} from './fleet-state.ts';
import {resolvedPlatformStation} from './platform-properties.ts';
import {signalTypes} from './building-catalog.ts';

type Voxel=NonNullable<ReadState['mixed']>['voxels'][number];
/** Settings belong to a location: the station building's for all its platforms, or the signal's or junction's own. */
export interface DiagramTarget {kind:'harbor'|'junction';object:'station'|'signal'|'junction';name?:string;location:Position}
export interface JunctionArrow {position:Position;heading:Heading;/** Rules can send trains another way. */ruled:boolean}
type Diagram={readonly junctions?:readonly {readonly location:Position;readonly defaultRoute:'straight'|'curve';readonly rules?:readonly unknown[]}[]};
const same=(a:Position,b:Position)=>a.x===b.x&&a.y===b.y&&a.z===b.z;
const signals=new Set(signalTypes.filter(s=>s.rule==='signal').map(s=>s.id));
const isJunction=(pattern:number|undefined):pattern is number=>pattern!==undefined&&pattern>=12&&pattern<28;

/** What a click sets up. `picked` is the picture under the pointer; `location` is the rail or ground there, so that a
 * junction can be picked under a train or behind a building, as ExAV's LocationDisambiguator allows. */
export function diagramTarget(read:ReadState,picked:Selection|undefined,location:Position|undefined):DiagramTarget|'disconnected'|undefined {
  const graph=read.mixed?.stationGraph;
  const station=(id:string|undefined):DiagramTarget|'disconnected'=>{
    const building=resolvedPlatformStation(read,id);
    return building?{kind:'harbor',object:'station',name:building.name,location:{...building.location}}:'disconnected';
  };
  if(picked?.kind==='station')return station(picked.id);
  if(picked?.kind==='railway'&&picked.component==='platform')return station(picked.platformId);
  for(const at of [picked?.kind==='railway'?picked.position:undefined,location]){
    if(!at)continue;
    const rail=read.mixed?.voxels.find(v=>same(v.position,at))?.traffic?.rail;
    if(isJunction(rail?.pattern))return {kind:'junction',object:'junction',location:{...at}};
    if(rail&&signals.has(rail.definition.contributionId))return {kind:'harbor',object:'signal',location:{...at}};
    // The track along a platform stands for the platform.
    const platform=graph?.platforms.find(p=>p.yards.some(y=>same(y.location,at)));
    if(platform)return station(platform.id);
  }
}
export const junctionVoxels=(voxels:readonly Voxel[])=>voxels.filter(v=>isJunction(v.traffic?.rail?.pattern));
/** JunctionRailRoad.straightDirection and curveDirection: with rails to N, NE and S, N is straight on and NE is the curve. */
export function junctionHeading(pattern:number,route:'straight'|'curve'):Heading {
  const ports=fleetRailPorts(pattern),has=(h:number)=>ports.includes((h+8)%8);
  return ports.find(h=>route==='curve'?!has(h+4):has(h+4)&&(has(h+1)||has(h-1))) as Heading;
}
export function junctionArrows(junctions:readonly Voxel[],diagram:Diagram|undefined):JunctionArrow[] {
  const key=(p:Position)=>`${p.x},${p.y},${p.z}`,settings=new Map(diagram?.junctions?.map(j=>[key(j.location),j]));
  return junctions.map(v=>{
    const setting=settings.get(key(v.position));
    return {position:v.position,heading:junctionHeading(v.traffic!.rail!.pattern,setting?.defaultRoute??'straight'),ruled:!!setting?.rules?.length};
  });
}
