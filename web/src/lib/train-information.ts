import {bundledProfiles} from './content-profiles.ts';
const profile = bundledProfiles.fleetProfile;
import type {ReadState} from './session-client.ts';
import {loadNameLabels,resolveNameLabels,saveNameLabels,type NameLabels} from './name-labels.ts';
export type ReadFleet=NonNullable<NonNullable<ReadState['mixed']>['fleet']>;
export type ReadTrain=ReadFleet['trains'][number];

/** Source TrainInformationWindow: stored group member order, normal capacity,
 * integer passenger percentage (packed occupancy may exceed 100%). */
export function trainInformation(train:ReadTrain){
 const cars=train.cars.map(car=>profile.cars.find(c=>c.reference.packId===car.definition.packId&&c.reference.contributionId===car.definition.contributionId));
 if(cars.some(c=>!c))return undefined;
 const normal=cars.reduce((n,c)=>n+c!.normal,0),seated=cars.reduce((n,c)=>n+(c!.seated>=0&&c!.seated<=c!.normal?c!.seated:c!.normal),0);
 return {normal,seated,packed:seated+2*(normal-seated),passengers:train.passengers,percent:normal===0?undefined:Math.trunc(train.passengers*100/normal)};
}
export function trainSelectionOptions(fleet:ReadFleet,rootLabel:string){
 const groups=new Map(fleet.groups.map(g=>[g.id,g])),trains=new Map(fleet.trains.map(t=>[t.id,t]));
 const rows:{id:string;name:string;depth:number;group:boolean}[]=[],seen=new Set<string>(),stack=[{id:fleet.rootGroupId,depth:0}];
 while(stack.length){
  const {id,depth}=stack.pop()!;if(seen.has(id))continue;seen.add(id);
  const group=groups.get(id),train=trains.get(id);if(!group&&!train)continue;
  rows.push({id,name:group?(id===fleet.rootGroupId&&group.name==='Root'?rootLabel:group.name):train!.name,depth,group:!!group});
  if(group)for(const member of [...group.members].reverse())stack.push({id:member,depth:depth+1});
 }
 return rows;
}
export function trainLocation(read:ReadState|undefined,id:string|undefined){
 if(!id)return undefined;
 const train=read?.mixed?.fleet?.trains.find(t=>t.id===id);
 return train?train.cars[0].state.location??undefined:read?.trains?.find(t=>t.id===id)?.position;
}
// P9-14: points, as fontstringTrainNames (v1 stored CSS pixels; see name-labels.ts).
export const trainLabelKey='freetrain-online.train-labels.v2';
export const legacyTrainLabelKey='freetrain-online.train-labels.v1';
export type TrainLabels=NameLabels;
/** GlobalOptions drawTrainNames false, "ＭＳ Ｐゴシック, 8pt", yellow (P9-14-F001: opaque). */
export const defaultTrainLabels:TrainLabels={visible:false,font:'sans-serif',size:8,color:'#ffff00'};
export const resolveTrainLabels=(value:unknown):TrainLabels=>resolveNameLabels(value,defaultTrainLabels);
export const initialTrainLabels=(storage?:Pick<Storage,'getItem'>):TrainLabels=>loadNameLabels(trainLabelKey,legacyTrainLabelKey,defaultTrainLabels,storage);
export const persistTrainLabels=(value:TrainLabels,storage?:Pick<Storage,'setItem'>):boolean=>saveNameLabels(trainLabelKey,value,defaultTrainLabels,storage);
