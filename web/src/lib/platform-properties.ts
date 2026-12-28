import type {CommandPayload,PlatformPropertiesQuery,StationPlatform} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {railwayRevision} from './railway-edit.ts';
import type {PlatformBell} from './default-bell.ts';
export function platformPropertiesQuery(read:ReadState,p:Pick<StationPlatform,'id'|'revision'>):PlatformPropertiesQuery {
 return {expectedWorldEpoch:read.worldEpoch,expectedGeometryRevision:railwayRevision(read)!,expectedContentVersion:read.contentVersion as PlatformPropertiesQuery['expectedContentVersion'],platformId:p.id,expectedPlatformRevision:p.revision};
}
const member=(read:ReadState,id:string|null)=>read.mixed?.stationGraph?.buildings.find(b=>b.id===id)??read.mixed?.stationGraph?.platforms.find(p=>p.id===id);
/** One command sets all properties: what is not changed keeps its current value, and every revision is current. */
export function platformPropertiesCommand(read:ReadState,p:Pick<StationPlatform,'id'|'revision'|'name'|'bell'|'ownBell'|'hostId'>,change:{name?:string;hostId?:string|null;bell?:PlatformBell}):Extract<CommandPayload,{kind:'editPlatformProperties'}> {
 const hostId=change.hostId===undefined?p.hostId:change.hostId;
 return {kind:'editPlatformProperties',query:platformPropertiesQuery(read,p),name:change.name??p.name,...(change.bell??{bell:p.bell,...(p.ownBell?{ownBell:true as const}:{})}),
  hostId,expectedHostRevision:member(read,hostId)?.revision??'0',expectedStationRevision:hostId?resolvedPlatformStation(read,hostId)?.revision??'0':'0'};
}
export function resolvedPlatformStation(read:ReadState|undefined,id:string|undefined){
 const graph=read?.mixed?.stationGraph,seen=new Set<string>();
 while(id){if(seen.has(id))return;seen.add(id);const station=graph?.buildings.find(b=>b.id===id);if(station)return station;id=graph?.platforms.find(p=>p.id===id)?.hostId??undefined;}
}
/**
 * What the list of possible connections depends on: where stations and platforms are, how they are
 * connected, and the platform's own revision, which the query names. Trains, passengers and the clock
 * revise stations too, but never the list, so an open dialog asks again only when this changes.
 */
export function platformHostKey(read:ReadState|undefined,id:string):string|undefined {
 const g=read?.mixed?.stationGraph,own=g?.platforms.find(p=>p.id===id);
 return own&&JSON.stringify([read!.worldEpoch,own.revision,g!.buildings.map(b=>[b.id,b.location]),g!.platforms.map(p=>[p.id,p.location,p.hostId,p.lane0,p.lane1])]);
}
