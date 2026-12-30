// Signals that hold a train (STRETCH-TRAIN-SIGNALS): what a signal voxel is, the pass-monitor links,
// and what the map shows of both.
import type {Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {bundledProfiles} from './content-profiles.ts';

/** `signal` follows the diagram. The other three act on every train, whatever its diagram. */
export const signalRules=['signal','singletracksignal','passmonitorsignal','monitoringpoint'] as const;
export type SignalRule=typeof signalRules[number];
export const isSignalRule=(handler:string|undefined):handler is SignalRule=>(signalRules as readonly (string|undefined)[]).includes(handler);
/** SessionHost.MaximumSignalPoints. */
export const maximumSignalPoints=64;
const rules=new Map(bundledProfiles.railwayProfile.bindings.flatMap(b=>isSignalRule(b.handler)?[[b.reference.contributionId,b.handler] as const]:[]));
export const signalRule=(contributionId:string|undefined)=>contributionId===undefined?undefined:rules.get(contributionId);
export const samePosition=(a:Position,b:Position)=>a.x===b.x&&a.y===b.y&&a.z===b.z;
export const positionKey=(p:Position)=>`${p.x},${p.y},${p.z}`;
export const samePositions=(a:readonly Position[],b:readonly Position[])=>a.length===b.length&&a.every(p=>b.some(q=>samePosition(p,q)));
const voxelAt=(read:ReadState|undefined,p:Position)=>read?.mixed?.voxels.find(v=>samePosition(v.position,p));
export const signalRuleAt=(read:ReadState|undefined,p:Position)=>signalRule(voxelAt(read,p)?.traffic?.rail?.definition.contributionId);
export const linkedPoints=(read:ReadState|undefined,signal:Position)=>(read?.mixed?.signalLinks??[]).filter(l=>samePosition(l.signal,signal)).map(l=>l.point);
export const watchingSignals=(read:ReadState|undefined,point:Position)=>(read?.mixed?.signalLinks??[]).filter(l=>samePosition(l.point,point)).map(l=>l.signal);
/** Whether a car stands on any of these points, which is when a pass-monitor signal lets trains pass. */
export const anyOccupied=(read:ReadState|undefined,points:readonly Position[])=>points.some(p=>!!voxelAt(read,p)?.traffic?.car);

/** The points a signal will watch once the draft is confirmed. */
export interface SignalLinkDraft {signal:Position;points:readonly Position[]}
export interface SignalOverlay {links:readonly {signal:Position;point:Position}[];/** Track reserved to the next single-track signal. */reserved:readonly Position[]}
/** The Signals task shows everything; a selected signal or point shows what concerns it. */
export function signalOverlay(read:ReadState|undefined,task:boolean,selected:Position|undefined,draft?:SignalLinkDraft):SignalOverlay|undefined {
  const mixed=read?.mixed;if(!mixed)return;
  const rule=!task&&selected?signalRuleAt(read,selected):undefined;
  if(!task&&(rule===undefined||rule==='signal'))return;
  let links:readonly {signal:Position;point:Position}[]=mixed.signalLinks??[];
  if(!task)links=links.filter(l=>samePosition(l.signal,selected!)||samePosition(l.point,selected!));
  if(draft)links=[...links.filter(l=>!samePosition(l.signal,draft.signal)),...draft.points.map(point=>({signal:draft.signal,point}))];
  const reserved=task||rule==='singletracksignal'?(mixed.routeReservations??[]).flatMap(r=>r.voxels):[];
  return links.length||reserved.length?{links,reserved}:undefined;
}
