import type {ReadState} from './session-client.ts';
import {WorldSpace} from './map-geometry.ts';
import {loadNameLabels,resolveNameLabels,saveNameLabels,type NameLabels} from './name-labels.ts';
export type StationLabels=NameLabels;
// P9-14: points, as fontstringStationNames (v1 stored CSS pixels; see name-labels.ts).
export const stationLabelKey='freetrain-online.station-labels.v2';
export const legacyStationLabelKey='freetrain-online.station-labels.v1';
/** GlobalOptions drawStationNames true, "ＭＳ Ｐゴシック, 10pt", white (P9-14-F001: opaque). */
export const defaultStationLabels:StationLabels={visible:true,font:'sans-serif',size:10,color:'#ffffff'};
export const resolveStationLabels=(value:unknown):StationLabels=>resolveNameLabels(value,defaultStationLabels);
export const initialStationLabels=(storage?:Pick<Storage,'getItem'>):StationLabels=>loadNameLabels(stationLabelKey,legacyStationLabelKey,defaultStationLabels,storage);
export const persistStationLabels=(value:StationLabels,storage?:Pick<Storage,'setItem'>):boolean=>saveNameLabels(stationLabelKey,value,defaultStationLabels,storage);
/** Source labels use the base projection (not footprint center), Y-16,
 * after world art and before train names. The source does not filter by cut. */
export function stationNamePositions(read:ReadState) {
  const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
  return (read.mixed?.stationGraph?.buildings??[]).map(b=>{const p=space.project(b.location);return {id:b.id,name:b.name,x:p.x,y:p.y-16};});
}
