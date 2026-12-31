import {cityProfile,cityOwners,validCitySuccessor} from './city-state.ts';
import {fenceSelection,findFence} from './fence-edit.ts';
import {isImmutable,isRecorded,recordImmutable,retainUnchanged} from './immutable-sharing.ts';
import {entitiesById,entityPositions,shareEntityPositions} from './entity-index.ts';
import {passagePath} from './passage-edit.ts';
import {validStationSuccessor} from './station-state.ts';
import {expandTrainMotion,validTrainMotion} from './train-motion-contract.ts';
import {validFleetSuccessor} from './fleet-state.ts';
import {accountGenres} from './account-report.ts';
import Ajv from 'ajv';
import schema from '../../../protocol/schema.json' with { type: 'json' };
import type { Delta, SpatialPreview, CornerTerrainPreview, WireMessage } from '../generated/contracts.ts';
import {patchMixed,snapshotRead,type SnapshotRead as Snapshot} from './live-mixed-state.ts';
import type { ReadState } from './session-client.ts';
import { IncompatibleWorldError, isReferenceWorld, isTerrainWorld, isMixedWorld, sameIdentity, supportedIdentity, validSnapshot, shareSnapshotValidation } from './world-identity.ts';
import { maximumGameMinute } from './game-time.ts';
import { validWorldInfo, withWorldInfo } from './world-info.ts';
import { terrainById, validTerrainDelta, shareTerrainValidation, shareIdOrder } from './terrain-state.ts';
const validatedReads=new WeakSet<object>();
const ajv = new Ajv({ strict: true });
for (const [name, unsigned] of [['int64', false], ['uint63', true]] as const) {
  ajv.addFormat(name, (value: string) => /^(0|-?[1-9][0-9]*)$/.test(value) &&
    BigInt(value) >= (unsigned ? 0n : -9223372036854775808n) && BigInt(value) <= 9223372036854775807n);
}
const validate = ajv.compile(schema.$defs.WireMessage ? { ...schema, $ref: '#/$defs/WireMessage' } : schema);
// Compile a focused diagnostic only on rejection. Report schema paths/reasons,
// never message contents, credentials or the saved world.
const diagnosticValidators=new Map<string,ReturnType<typeof ajv.compile>>();
const diagnosticDefinitions=new Map([['snapshot','Snapshot'],['delta','Delta'],['join','Join'],['stateChunk','StateChunk'],['accepted','Accepted'],['rejected','Rejected']]);
function invalidMessage(value:unknown):string {
  const type=value&&typeof value==='object'&&'type' in value?value.type:undefined;
  const definition=typeof type==='string'?diagnosticDefinitions.get(type):undefined;
  if(!definition)return 'Invalid protocol message';
  let check=diagnosticValidators.get(definition);
  if(!check){check=ajv.compile({...schema,$id:undefined,$ref:`#/$defs/${definition}`});diagnosticValidators.set(definition,check);}
  check(value);
  const details=check.errors?.slice(0,3).map(e=>`${e.instancePath||'/'} ${e.message}`).join('; ');
  return `Invalid protocol message (${type})${details?': '+details:''}`;
}
const validatePreview=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/SpatialPreview'});
const validateCorner=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/CornerTerrainPreview'});
const validateSlope=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/SlopePreview'});
const validateCity=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/CityPreview'});
export function parseCityPreview(value:unknown):import('../generated/contracts.ts').CityPreview {
  if(!validateCity(value))throw new Error('Invalid city preview');
  const p=value as import('../generated/contracts.ts').CityPreview;
  if(p.query.ownerId!==p.structure.id||p.query.expectedOwnerRevision!==p.structure.revision||p.cost!=='0'||
    p.canCancel!==!!p.structure.construction.length||(p.canCancel?p.reason!==null:p.reason!=='operationUnavailable'))throw new Error('Inconsistent city preview');
  return p;
}
const validateEconomy=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/EconomyPreview'});
const economyAmounts:Record<string,string>={stadium:'10000000'};
export function parseEconomyPreview(value:unknown):import('../generated/contracts.ts').EconomyPreview {
  if(!validateEconomy(value))throw new Error('Invalid economy preview');
  const p=value as import('../generated/contracts.ts').EconomyPreview,q=p.query;
  // Exactly the inspected subject, whose identity echoes the query.
  const subjects={subsidiary:p.subsidiary?.structureId,loan:p.loan?.id,deposit:p.deposit?.id,company:p.company?.id,stadium:p.stadium?.ownerId,
    bank:p.bank&&'1'};
  const present=Object.entries(subjects).filter(([,id])=>id!==undefined);
  if(present.length!==1||present[0][0]!==q.subject||present[0][1]!==q.id||
    q.subject==='subsidiary'&&p.amount!==p.subsidiary!.marketPrice||q.subject==='company'&&p.amount!==String(p.company!.price)||
    q.subject in economyAmounts&&p.amount!==economyAmounts[q.subject]||
    (q.subject==='loan'||q.subject==='deposit')&&(p.reason===null)===(p.loan??p.deposit)!.closed||
    // P8-11: the bank quote is the debt limit; only an open counter has no reason.
    q.subject==='bank'&&(p.amount!==p.bank!.debtLimit||(p.reason===null)!==(p.bank!.status==='open')||
      p.bank!.terms.map(t=>t.years).join()!=='1,3,5'))throw new Error('Inconsistent economy preview');
  return p;
}
const validateRemoval=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/RemovalPreview'});
export function parseRemovalPreview(value:unknown):import('../generated/contracts.ts').RemovalPreview {
  if(!validateRemoval(value))throw new Error('Invalid removal preview');
  const p=value as import('../generated/contracts.ts').RemovalPreview;
  if(p.legal ? p.reason!==null||p.positions.length===0 : p.reason===null||p.positions.length!==0)throw new Error('Inconsistent removal preview');
  if(new Set(p.positions.map(p=>`${p.x},${p.y},${p.z}`)).size!==p.positions.length)throw new Error('Duplicate removal positions');
  if(new Set(p.path.map(p=>`${p.x},${p.y},${p.z}`)).size!==p.path.length)throw new Error('Duplicate removal path');
  if((p.objectKind==='line')!==!!p.query.end||p.legal&&p.path.length===0)throw new Error('Inconsistent removal mode');
  if(p.query.end ? p.query.expectedEntityId!=='0'||p.query.expectedEntityRevision!=='0' : p.query.expectedEntityId==='0')throw new Error('Invalid removal identity');
  return p;
}
export function parseSlopePreview(value:unknown):import('../generated/contracts.ts').SlopePreview {
  if(!validateSlope(value))throw new Error('Invalid slope preview');
  const p=value as import('../generated/contracts.ts').SlopePreview;
  const unique=new Set(p.members.map(m=>JSON.stringify(m.position)));
  if(BigInt(p.cost)<0n || (p.legal ? p.reason!==null||p.members.length!==8||unique.size!==8||p.rails.length!==4 : p.reason===null||p.cost!=='0'))throw new Error('Inconsistent slope preview');
  return p;
}
const validateFleetDeployment=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/FleetDeploymentPreview'});
export function parseFleetDeploymentPreview(value:unknown):import('../generated/contracts.ts').FleetDeploymentPreview {
  if(!validateFleetDeployment(value))throw new Error('Invalid deployment preview');
  const p=value as import('../generated/contracts.ts').FleetDeploymentPreview;
  if(p.legal ? p.reason!==null||p.query.action==='place'&&!p.cars.length||p.query.action==='withdraw'&&!!p.cars.length : p.reason===null||!!p.cars.length)throw new Error('Inconsistent deployment preview');
  if(new Set(p.cars.map(c=>c.carId)).size!==p.cars.length||new Set(p.cars.map(c=>JSON.stringify(c.location))).size!==p.cars.length)throw new Error('Duplicate deployment pose');
  return p;
}
const validateFleetTrade=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/FleetTradePreview'});
export function parseFleetTradePreview(value:unknown):import('../generated/contracts.ts').FleetTradePreview {
  if(!validateFleetTrade(value))throw new Error('Invalid fleet quote');
  const p=value as import('../generated/contracts.ts').FleetTradePreview;
  if([p.price,p.normalCapacity,p.seatedCapacity,p.packedCapacity].some(n=>BigInt(n)<0n)||BigInt(p.seatedCapacity)>BigInt(p.normalCapacity)||BigInt(p.packedCapacity)!==2n*BigInt(p.normalCapacity)-BigInt(p.seatedCapacity))throw new Error('Inconsistent fleet quote');
  return p;
}
const validateRailway=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/RailwayPreview'});
export function parseRailwayPreview(value:unknown):import('../generated/contracts.ts').RailwayPreview {
  if(!validateRailway(value))throw new Error('Invalid railway preview');
  const result=value as import('../generated/contracts.ts').RailwayPreview;
  if(BigInt(result.cost)<0n || (result.legal ? result.reason!==null||(result.query.infrastructure==='speed'&&result.query.speedSlope?result.cells.length!==4:result.query.infrastructure==='stationary'?result.cells.length<1:['signal','pole','car','accessory'].includes(result.query.infrastructure??'')?result.cells.length!==1:result.cells.length<2) : result.reason===null||result.cost!=='0'))throw new Error('Inconsistent railway preview');
  if(result.query.infrastructure==='road'){
    if(result.query.routing!=='source'||result.query.expectedMinute===undefined||
       (result.query.action==='lay')!==(result.query.roadDefinition!==undefined)||
       result.reverseBend||result.addedPiers.length||result.cells.some(c=>c.beforePattern!==null||c.afterPattern!==null||
         c.roadCost===undefined||c.createsCrossing===undefined||c.protectedByCar&&c.roadCost!=='0')||
       result.cells.reduce((cost,c)=>cost+BigInt(c.roadCost!),0n)!==BigInt(result.cost))
      throw new Error('Inconsistent road preview');
  }else if(result.query.roadDefinition||result.cells.some(c=>c.beforeRoad||c.afterRoad||c.roadCost!==undefined||c.createsCrossing!==undefined)){
    throw new Error('Unexpected road data in railway preview');
  }
  // STRETCH-ROAD-CARS: only a car placement names a type and colour; it is free.
  const carLay=result.query.infrastructure==='car'&&result.query.action==='lay';
  if(carLay!==(result.query.carType!==undefined)||carLay!==(result.query.carColor!==undefined)||
     result.query.infrastructure==='car'&&result.cost!=='0')throw new Error('Inconsistent car preview');
  // Only a road accessory placement names an accessory; it is free too.
  const accessory=result.query.infrastructure==='accessory';
  if((accessory&&result.query.action==='lay')!==(result.query.accessoryType!==undefined)||accessory&&result.cost!=='0')throw new Error('Inconsistent road accessory preview');
  return result;
}
export function parseCornerPreview(value:unknown):CornerTerrainPreview {
  if(!validateCorner(value))throw new Error('Invalid corner preview');
  const result=value as CornerTerrainPreview;
  if(result.cost!=='0'||(result.legal?(result.reason!==null||result.changes.length===0&&result.action!=='plantForest'):(result.reason===null||result.changes.length!==0)))throw new Error('Inconsistent corner preview');
  return result;
}
export function parseSpatialPreview(value:unknown):SpatialPreview {
  if(!validatePreview(value))throw new Error('Invalid spatial preview');
  return value as SpatialPreview;
}
export function parseMessage(text: string): WireMessage {
  // A UTF-16 unit takes at most three UTF-8 bytes, so only long texts need encoding.
  const maximum = 16 * 1024 * 1024;
  if (text.length > maximum || text.length * 3 > maximum && new TextEncoder().encode(text).byteLength > maximum) throw new Error('Message too large');
  return parseMessageValue(JSON.parse(text));
}
export function validWireShape(value:unknown):value is WireMessage { return !!validate(value); }
// The expanded motion history, null when the message carries none, undefined when invalid.
function readTrainMotion(motion:Delta['trainMotion'],minute:string) {
  if(!motion)return null;
  const read=expandTrainMotion(motion);return read&&validTrainMotion(read,minute)?read:undefined;
}
export function parseMessageValue(value:unknown):WireMessage {
  if (!validate(value)) throw new Error(invalidMessage(value));
  const message=value as WireMessage;
  const motionRead=message.type==='join'?message.snapshot:message;
  if((motionRead.type==='snapshot'||motionRead.type==='delta')&&readTrainMotion(motionRead.trainMotion,motionRead.tick)===undefined)throw new Error(`Invalid train motion history (${motionRead.type})`);
  if(message.type==='sessionOffer'&&!supportedIdentity(message))throw new IncompatibleWorldError('Incompatible world');
  if(motionRead.type==='snapshot'){
    if(motionRead.mixed&&motionRead.liveMixed)throw new IncompatibleWorldError('Ambiguous mixed projection');
    if(motionRead.liveMixed)immutable(motionRead);
    const read=snapshotRead(motionRead);
    if(!validSnapshot(read))throw new IncompatibleWorldError('Incompatible world');
    if(message.type==='join'&&(!sameIdentity(message,motionRead)||message.worldEpoch!==motionRead.worldEpoch))
      throw new IncompatibleWorldError('Incompatible world');
    validatedReads.add(read);
  }
  return value as WireMessage;
}
// Records only values that are costly to walk again; the others are simply walked.
// With every row and car position in it, the set grew by thousands of entries a second,
// and the page stopped for up to 50 ms each time V8 rebuilt the set's table.
const recordedCost=16;
export function immutable<T extends object>(value: T): T { freeze(value);return recordImmutable(value); }
// Returns about how many visits another walk of the frozen value takes. The members
// that are a frozen predecessor's own need no visit.
function freeze(value:object,before?:unknown):number {
  if(isRecorded(value))return 1;
  const old=before&&typeof before==='object'&&isRecorded(before)?before as Record<string,unknown>:undefined;
  let cost=1;
  const visit=(child:unknown,prior:unknown)=>{if(child&&typeof child==='object')cost+=child===prior?recordedCost:freeze(child,prior);};
  if(Array.isArray(value)){const rows=old as unknown as unknown[]|undefined;cost+=value.length;for(let i=0;i<value.length;i++)visit(value[i],rows?.[i]);}
  else for(const key of Object.keys(value))visit((value as Record<string,unknown>)[key],old?.[key]);
  if(cost>=recordedCost)recordImmutable(value);else Object.freeze(value);
  return cost;
}
type Accounts=NonNullable<NonNullable<ReadState['mixed']>['accounts']>;
// The retained journal slides forward. Entries both reads retain must match by
// sequence; the baseline is reused until it folds, then ends at a retained entry.
function validAccountsSuccessor(a:Accounts|undefined,b:Accounts|undefined):boolean {
  if(!a||!b||b.initialCash!==a.initialCash||b.bankruptcyIncrement!==a.bankruptcyIncrement||b.hardBankruptcy!==a.hardBankruptcy)return false;
  if(a===b||a.transactions===b.transactions&&a.baseline===b.baseline)return true;
  const first=(x:Accounts)=>x.baseline?BigInt(x.baseline.last.sequence)+1n:1n;
  const next=(x:Accounts)=>first(x)+BigInt(x.transactions.length);
  const af=first(a),bf=first(b),an=next(a);
  if(bf<af||next(b)<an)return false;
  const same=(x:unknown,y:unknown)=>x===y||JSON.stringify(x)===JSON.stringify(y);
  if(bf===af&&!same(a.baseline,b.baseline))return false;
  if(bf>af&&bf<=an&&!same(a.transactions[Number(bf-af-1n)],b.baseline!.last))return false;
  for(let q=bf;q<an;q++)if(!same(a.transactions[Number(q-af)],b.transactions[Number(q-bf)]))return false;
  return true;
}
export function applyDelta(state: ReadState, delta: Delta): ReadState | undefined {
  if (delta.worldEpoch !== state.worldEpoch || !sameIdentity(state,delta) || delta.baseRevision !== state.revision || BigInt(delta.revision) <= BigInt(delta.baseRevision)) return;
  const motion=readTrainMotion(delta.trainMotion,delta.tick);if(motion===undefined)return;
  const trainMotion=motion??undefined;
  const mixed=isMixedWorld(state);
  const terrain=isTerrainWorld(state)||mixed;
  const live=state.mixed?.journalCursor!==undefined;
  if(mixed!==!!(delta.mixed??delta.mixedPatch)||mixed&&BigInt(delta.tick)<BigInt(state.tick)||
    live!==!!delta.mixedPatch||delta.mixedPatch&&(delta.mixed||delta.cityHeatBaseRevision!==undefined))return;
  // Revision-only entity rows. The checks below see the complete rows they stand for.
  if(delta.entityRevisions) {
    const {ids,revisions}=delta.entityRevisions,entities=[...delta.entities??[]];
    if(!delta.mixedPatch||!state.entities||ids.length!==revisions.length)return;
    for(const [i,id] of ids.entries()) {
      const before=terrainById(state.entities as Snapshot['entities']&object,id,e=>e.id);
      if(!before||BigInt(revisions[i])<=BigInt(before.revision))return;
      entities.push({...before,revision:revisions[i]});
    }
    delta={...delta,entities,entityRevisions:undefined};
  }
  // Delta-only heat reuse. Never publish the empty wire
  // placeholder or infer reuse from missing/malformed buffers.
  if(delta.cityHeatBaseRevision!==undefined){
    const before=(state as Snapshot).mixed?.city?.heat,after=delta.mixed?.city?.heat;
    if(!mixed||delta.cityHeatBaseRevision!==state.revision||!before||!after||
      after.horizontalSize!==before.horizontalSize||after.verticalSize!==before.verticalSize||
      after.q.length||after.back.length||after.rho.length||!isImmutable(state)||!validSnapshot(state as Snapshot))return;
    delta={...delta,mixed:{...delta.mixed!,city:{...delta.mixed!.city!,heat:before}}};
  }
  let nextMixed: Snapshot['mixed'] = delta.mixed;
  if(delta.mixedPatch){
    if(!isImmutable(state)||!validSnapshot(state as Snapshot))return;
    try { nextMixed=patchMixed(state.mixed as NonNullable<Snapshot['mixed']>,delta.mixedPatch); }
    catch { return; }
  }else if(mixed&&isImmutable(state))nextMixed=retainUnchanged(state.mixed,delta.mixed);
  if((isReferenceWorld(state)||terrain)&&(!delta.entities||!delta.removed.entityIds))return;
  if(!isReferenceWorld(state)&&!terrain&&(delta.entities!==undefined||delta.removed.entityIds!==undefined))return;
  if(delta.entities&&(new Set(delta.entities.map(e=>e.id)).size!==delta.entities.length||
    delta.entities.some(e=>delta.removed.entityIds?.includes(e.id))))return;
  if(terrain) {
    if(!state.terrain||!delta.terrain||delta.terrain.info&&!validWorldInfo(delta.terrain.info)||BigInt(delta.terrain.nextEntityId)<BigInt(state.terrain.nextEntityId)||
      BigInt(delta.terrain.geometryRevision)<BigInt(state.terrain.geometryRevision)||
      new Set(delta.terrain.cells.map(c=>c.index)).size!==delta.terrain.cells.length||
      delta.terrain.cells.some(c=>c.index>=state.terrain!.cells.length)||
      new Set(delta.terrain.occupants.map(o=>o.entityId)).size!==delta.terrain.occupants.length||
      delta.terrain.occupants.some(o=>delta.removed.entityIds?.includes(o.entityId)))return;
    const old={get:(id:string)=>terrainById(state.entities!,id,e=>e.id)};
    // A mixed catch-up delta can span owner creation and a later fence edit,
    // including a Traffic or terrain owner. Bound new revisions by the number
    // of publications represented and retain the allocator check.
    const publicationCount=mixed?BigInt(delta.revision)-BigInt(state.revision):1n;
    let cityIds:Set<string>|undefined;const cityOwned=(id:string)=>(cityIds??=new Set(cityOwners(nextMixed?.city).map(o=>o.id))).has(id);
    for(const e of delta.entities!) {
      const before=old.get(e.id);
      if(!before?(BigInt(e.id)<BigInt(mixed?state.mixed!.nextEntityId:state.terrain.nextEntityId)||
        BigInt(e.revision)>=publicationCount&&!cityOwned(e.id)):
        (BigInt(e.revision)<BigInt(before.revision)||
          e.revision===before.revision&&JSON.stringify(e)!==JSON.stringify(before)))return;
    }
    const changedEntities=new Map(delta.entities!.map(e=>[e.id,e]));
    const oldOccupants={get:(id:string)=>terrainById(state.terrain!.occupants,id,o=>o.entityId)};
    for(const o of delta.terrain.occupants) {
      const before=oldOccupants.get(o.entityId);
      if(before&&JSON.stringify(o)!==JSON.stringify(before)&&
        (!changedEntities.has(o.entityId)||BigInt(changedEntities.get(o.entityId)!.revision)<=BigInt(old.get(o.entityId)!.revision)))return;
    }
    if(!mixed&&(delta.terrain.cells.length||delta.terrain.occupants.length||delta.entities!.length||delta.removed.entityIds!.length||
      delta.terrain.waterLevel!==state.terrain.waterLevel||delta.terrain.constructionMode!==state.terrain.constructionMode)&&
      BigInt(delta.terrain.geometryRevision)<=BigInt(state.terrain.geometryRevision))return;
  } else if(delta.terrain!==undefined)return;
  if((!mixed||nextMixed===state.mixed)&&terrain&&delta.terrain&&state.terrain&&delta.entities!.length===0&&delta.removed.entityIds!.length===0&&
    delta.terrain.cells.length===0&&delta.terrain.occupants.length===0&&
    delta.terrain.geometryRevision===state.terrain.geometryRevision&&delta.terrain.nextEntityId===state.terrain.nextEntityId&&
    delta.terrain.waterLevel===state.terrain.waterLevel&&delta.terrain.constructionMode===state.terrain.constructionMode&&
    delta.trains.length===0&&delta.stations.length===0&&delta.buildings.length===0&&delta.tracks.length===0&&
    delta.removed.trainIds.length===0&&delta.removed.stationIds.length===0&&delta.removed.buildingIds.length===0&&delta.removed.trackPositions.length===0) {
    // The unchanged graph was already checked before publication. Clock/run/pause
    // never clone or revalidate millions of terrain cells.
    if(!isRecorded(state)||!validatedReads.has(state)){if(!validSnapshot(state as Snapshot))return;}
    if(BigInt(delta.tick)<0n||BigInt(delta.tick)>maximumGameMinute||delta.cash!==(mixed?state.cash:'0')||typeof delta.paused!=='boolean')return;
    if(mixed&&(nextMixed!==state.mixed||
      state.mixed?.queue?.pending.some(a=>BigInt(a.dueMinute)<=BigInt(delta.tick))))return;
    const info=delta.terrain.info,renamed=info?{terrain:withWorldInfo(state.terrain,info)}:{};
    const next=immutable({...state,...renamed,revision:delta.revision,tick:delta.tick,paused:delta.paused,haltReason:delta.haltReason,cash:delta.cash,trainMotion,...(delta.playbackRate !== undefined || state.playbackRate !== undefined ? {playbackRate:delta.playbackRate ?? 1} : {})});
    shareTerrainValidation(state,next);shareSnapshotValidation(state,next);validatedReads.add(next);return next;
  }
  function merge<T>(before: readonly T[], changed: readonly T[], removed: readonly string[], key: (item: T) => string): T[] {
    if(!changed.length&&!removed.length)return before as T[];
    const items = new Map(before.map(item => [key(item), item]));
    for (const id of removed) items.delete(id);
    for (const item of changed) items.set(key(item), item);
    return [...items.values()];
  }
  const position = (p: { readonly x: number; readonly y: number; readonly z: number }) => `${p.x},${p.y},${p.z}`;
  // Only changed records need recursive freezing. All retained records came
  // from the immutable validated predecessor.
  if(terrain){if(nextMixed)freeze(nextMixed,state.mixed);immutable({...delta,mixed:nextMixed,mixedPatch:undefined});}
  function terrainMerge<T>(before:readonly T[],changed:readonly T[],removed:readonly string[],key:(item:T)=>string):T[] {
    if(!changed.length&&!removed.length)return before as T[];
    const changes=new Map(changed.map(item=>[key(item),item])),deleted=new Set(removed),result:T[]=[];
    for(const item of before){const id=key(item);if(!deleted.has(id))result.push(changes.get(id)??item);changes.delete(id);}
    // Removing a building or a rail removes no terrain occupant.
    if(!changed.length&&result.length===before.length)return before as T[];
    result.push(...[...changes.values()].sort((a,b)=>{const x=key(a),y=key(b);return x.length-y.length||(x<y?-1:x>y?1:0);}));
    recordImmutable(result);return result;
  }
  // Most mixed publications only revise retained entities.
  function revisedEntities(before:NonNullable<Snapshot['entities']>,changed:NonNullable<Snapshot['entities']>) {
    const positions=entityPositions(before);
    if(!changed.length||changed.some(e=>!positions.has(e.id)))return;
    const result=before.slice();for(const e of changed)result[positions.get(e.id)!]=e;
    recordImmutable(result);shareEntityPositions(before,result);shareIdOrder(before,result);return result;
  }
  const terrainCells=terrain&&delta.terrain!.cells.length?state.terrain!.cells.slice():undefined;
  if(terrainCells){for(const c of delta.terrain!.cells)terrainCells[c.index]=Object.freeze({ground:c.ground,surface:c.surface});recordImmutable(terrainCells);}

  const {info,...terrainFields}=delta.terrain??{};
  const terrainState=terrain?{...(info?withWorldInfo(state.terrain!,info):state.terrain!),...terrainFields,
    cells:delta.terrain!.cells.length?terrainCells!:state.terrain!.cells,
    occupants:terrainMerge(state.terrain!.occupants,delta.terrain!.occupants,delta.removed.entityIds!,o=>o.entityId)}:undefined;
  const next={ ...state, ...(mixed?{mixed:nextMixed}:{}), ...(terrainState?{terrain:terrainState}:{}), revision: delta.revision, tick: delta.tick, paused: delta.paused, haltReason: delta.haltReason, cash: delta.cash, trainMotion, ...(delta.playbackRate !== undefined || state.playbackRate !== undefined ? {playbackRate:delta.playbackRate ?? 1} : {}),
    ...(state.entities?{entities:mixed&&!delta.removed.entityIds!.length&&revisedEntities(state.entities as NonNullable<Snapshot['entities']>,delta.entities!)||(terrain?terrainMerge:merge)(state.entities,delta.entities??[],delta.removed.entityIds??[],e=>e.id)}:{}),
    trains: merge(state.trains, delta.trains, delta.removed.trainIds, x => x.id),
    stations: merge(state.stations, delta.stations, delta.removed.stationIds, x => x.id),
    buildings: merge(state.buildings, delta.buildings, delta.removed.buildingIds, x => x.id),
    tracks: merge(state.tracks, delta.tracks, delta.removed.trackPositions.map(position), x => position(x.position)),
  } as Snapshot;
  if(mixed) {
    if(!validSnapshot(next,state as Snapshot)||!state.mixed||!next.mixed)return;
    const before=state.mixed,after=next.mixed;
    if(!validCitySuccessor(before.city,after.city,before.nextEntityId)||!validStationSuccessor(before.stationGraph,after.stationGraph,before.nextEntityId,state as Snapshot,next)||
      !validFleetSuccessor(before.fleet,after.fleet,before.nextEntityId)||
      before.queue&&after.queue&&BigInt(after.queue.nextOrder)<BigInt(before.queue.nextOrder))return;
    if(BigInt(after.nextEntityId)<BigInt(before.nextEntityId)||BigInt(after.geometryRevision)<BigInt(before.geometryRevision))return;
    if(live){
      if(after.journalCursor===undefined||BigInt(after.journalCursor)<BigInt(before.journalCursor!)||
        after.journalCursor===before.journalCursor&&delta.cash!==state.cash)return;
    }else if(!validAccountsSuccessor(before.accounts,after.accounts))return;
    const old=entitiesById(state.entities!);
    const terrainIds={has:(id:string)=>!!terrainById(state.terrain!.occupants,id,o=>o.entityId)},nextTerrainIds={has:(id:string)=>!!terrainById(next.terrain!.occupants,id,o=>o.entityId)};
    for(const e of delta.entities!){const b=old.get(e.id);
      if(!b&&BigInt(e.id)<BigInt(before.nextEntityId)||b&&(terrainIds.has(e.id)!==nextTerrainIds.has(e.id)||
        !terrainIds.has(e.id)&&JSON.stringify(b.definition)!==JSON.stringify(e.definition)))return;
    }
    const terrainChanged=delta.terrain!.cells.length||delta.terrain!.occupants.length||
      delta.entities!.some(e=>terrainIds.has(e.id)||nextTerrainIds.has(e.id))||delta.removed.entityIds!.some(id=>terrainIds.has(id))||
      delta.terrain!.waterLevel!==state.terrain!.waterLevel;
    if(terrainChanged&&BigInt(delta.terrain!.geometryRevision)<=BigInt(state.terrain!.geometryRevision))return;
    // retainUnchanged has already compared all received fields by value and
    // preserved equal subtrees. Comparing identities here never serializes heat.
    // P8-08: the bankruptcy settings are accounts rules; changing them revises the
    // session, never the geometry (MixedSessionState.WithEconomicSettings). So does the default bell.
    // The waiting passengers follow the clock.
    const mixedChanged=Object.keys({...before,...after}).some(k=>k!=='queue'&&k!=='bankruptcyIncrement'&&k!=='hardBankruptcy'&&k!=='defaultBell'&&k!=='weather'&&k!=='waiting'&&!Object.is(before[k as keyof typeof before],after[k as keyof typeof after]));
    if((mixedChanged||terrainChanged||delta.entities!.length||delta.removed.entityIds!.length||
        delta.terrain!.constructionMode!==state.terrain!.constructionMode)&&BigInt(after.geometryRevision)<=BigInt(before.geometryRevision))return;
    // Payload changes require a revised owner even when its footprint is unchanged.
    const nextOwners=entitiesById(next.entities!),same=(a:unknown,b:unknown)=>a===b||JSON.stringify(a)===JSON.stringify(b);
    const unrevised=(id:string)=>{const e=nextOwners.get(id),b=old.get(id);return !!e&&!!b&&e.revision===b.revision;};
    if(before.voxels.length===after.voxels.length&&after.voxels.every((v,i)=>v===before.voxels[i]||v.ownerId===before.voxels[i].ownerId)){
      // Each owner keeps its rows in place, so only a replaced row can differ.
      if(after.voxels.some((v,i)=>v!==before.voxels[i]&&unrevised(v.ownerId)&&!same(v,before.voxels[i])))return;
    }else{
      const priorVoxels=new Map<string,unknown[]>(),nowVoxels=new Map<string,unknown[]>();
      for(const [rows,index] of [[before.voxels,priorVoxels],[after.voxels,nowVoxels]] as const)
        for(const v of rows){const group=index.get(v.ownerId)??[];group.push(v);index.set(v.ownerId,group);}
      for(const id of new Set([...priorVoxels.keys(),...nowVoxels.keys()]))
        if(unrevised(id)){
          const a=priorVoxels.get(id)??[],b=nowVoxels.get(id)??[];
          if(a.length!==b.length||a.some((v,i)=>!same(v,b[i])))return;
        }
    }
    if(before.slopes!==after.slopes)for(const id of new Set([...before.slopes,...after.slopes].map(s=>s.entityId)))
      if(unrevised(id)&&!same(before.slopes.find(s=>s.entityId===id),after.slopes.find(s=>s.entityId===id)))return;
    const frozen=immutable(next);validatedReads.add(frozen);return frozen;
  }
  if(terrain) {
    if(!isRecorded(state)||!validatedReads.has(state)){if(!validSnapshot(state as Snapshot))return;}
    try {if(!validTerrainDelta(state as Snapshot,next,delta))return;}catch{return;}
    const frozen=immutable(next);validatedReads.add(frozen);return frozen;
  }
  return validSnapshot(next)?immutable(next):undefined;
}

const validateFixedCity=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/FixedCityPreview'});
export function parseFixedCityPreview(value:unknown):import('../generated/contracts.ts').FixedCityPreview {
  if(!validateFixedCity(value))throw new Error('Invalid city preview');
  const p=value as import('../generated/contracts.ts').FixedCityPreview;
  if(BigInt(p.cost)<0n || (p.legal ? p.reason!==null||!p.positions.length : p.reason===null||p.cost!=='0'))throw new Error('Inconsistent city preview');
  if(new Set(p.positions.map(p=>`${p.x},${p.y},${p.z}`)).size!==p.positions.length)throw new Error('Duplicate city positions');
  return p;
}

const validateStationBuilding=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/StationBuildingPreview'});
export function parseStationBuildingPreview(value:unknown):import('../generated/contracts.ts').StationBuildingPreview {
  if(!validateStationBuilding(value))throw new Error('Invalid station preview');
  const p=value as import('../generated/contracts.ts').StationBuildingPreview;
  if(BigInt(p.cost)<0n || (p.legal ? p.reason!==null||!p.positions.length : p.reason===null||p.cost!=='0'))throw new Error('Inconsistent station preview');
  if(new Set(p.positions.map(p=>`${p.x},${p.y},${p.z}`)).size!==p.positions.length)throw new Error('Duplicate station positions');
  return p;
}

const validateThinPlatform=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/ThinPlatformPreview'});
export function parseThinPlatformPreview(value:unknown):import('../generated/contracts.ts').ThinPlatformPreview {
  if(!validateThinPlatform(value))throw new Error('Invalid station preview');
  const p=value as import('../generated/contracts.ts').ThinPlatformPreview;
  if(BigInt(p.cost)<0n || (p.legal ? p.reason!==null||!p.positions.length : p.reason===null||p.cost!=='0'))throw new Error('Inconsistent station preview');
  if(new Set(p.positions.map(p=>`${p.x},${p.y},${p.z}`)).size!==p.positions.length)throw new Error('Duplicate station positions');
  const q=p.query;
  if(q.action==='place'?(q.platformId!=='0'||q.expectedPlatformRevision!=='0'):q.platformId==='0')throw new Error('Invalid platform identity');
  if(p.legal&&q.action==='place'){
    const dx=q.direction===2?1:q.direction===6?-1:0,dy=q.direction===4?1:q.direction===0?-1:0;
    if(p.positions.length!==q.length||p.positions.some((v,i)=>v.x!==q.position.x+dx*i||v.y!==q.position.y+dy*i||v.z!==q.position.z))throw new Error('Invalid platform geometry');
  }
  return p;
}

const validateLandValueMap=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/LandValueMap'});
export function parseLandValueMap(value:unknown):import('../generated/contracts.ts').LandValueMap {
 if(!validateLandValueMap(value))throw new Error('Invalid land value map');
 const p=value as import('../generated/contracts.ts').LandValueMap;
 // CityHeat.Value truncates before multiplying by ten.
 if(p.values.length!==p.horizontalSize*p.verticalSize||p.values.some(v=>v%10!==0))throw new Error('Inconsistent land value map');
 return p;
}
const validateSignalStatus=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/SignalStatus'});
export function parseSignalStatus(value:unknown):import('../generated/contracts.ts').SignalStatus {
 if(!validateSignalStatus(value))throw new Error('Invalid signal status');
 const p=value as import('../generated/contracts.ts').SignalStatus;
 if(p.trainId===null&&(p.waitingFor.length||p.routeLength||!p.complete)||p.waitingFor.includes(p.trainId!))throw new Error('Inconsistent signal status');
 return p;
}
const validateStationInformation=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/StationInformation'});
export function parseStationInformation(value:unknown):import('../generated/contracts.ts').StationInformation {
 if(!validateStationInformation(value))throw new Error('Invalid station information');
 const p=value as import('../generated/contracts.ts').StationInformation;
 const absent=p.query.stationId==='0';
 if(BigInt(p.observedRevision)<BigInt(p.query.expectedRevision)||BigInt(p.observedMinute)<BigInt(p.query.expectedMinute)||!p.query.latest&&(p.observedRevision!==p.query.expectedRevision||p.observedMinute!==p.query.expectedMinute))throw new Error('Stale station observation');
 if([p.demand,p.waiting,p.averageBoarded,p.averageAlighted].some(n=>absent?n!==null:n===null)||
   (p.reason==='disconnected')!==absent||p.waiting!==null&&p.waiting>p.demand!||
   (p.reason==='wait'?p.waitMinutes<=0:p.waitMinutes!==0)||
   ['wait','pass','forwarding','ready'].includes(p.reason)&&(p.stopIndex===null||p.stopIndex<0||p.yardIndex!==p.stopIndex||!p.controllerId||p.controllerId==='0'))throw new Error('Inconsistent station information');
 return p;
}
const validateAccountReport=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/AccountReport'});
// P8-06: one entry per genre in registration order; recorder totals nest
// (month = day + completed days, year = month + completed months).
export function parseAccountReport(value:unknown):import('../generated/contracts.ts').AccountReport {
 if(!validateAccountReport(value))throw new Error('Invalid account report');
 const p=value as import('../generated/contracts.ts').AccountReport;
 if(BigInt(p.observedRevision)<BigInt(p.query.expectedRevision)||BigInt(p.observedMinute)<BigInt(p.query.expectedMinute)||
   !p.query.latest&&(p.observedRevision!==p.query.expectedRevision||p.observedMinute!==p.query.expectedMinute))throw new Error('Stale account report');
 if(p.genres.some((g,i)=>g.genre!==accountGenres[i]||[g.sales,g.expenditures].some(r=>
   BigInt(r.thisMonth)<BigInt(r.today)||BigInt(r.thisYear)<BigInt(r.thisMonth))))throw new Error('Inconsistent account report');
 return p;
}
const validateAccountHistory=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/AccountHistoryReport'});
// P8-07: one entry per genre in registration order, observed no earlier than asked.
export function parseAccountHistory(value:unknown):import('../generated/contracts.ts').AccountHistoryReport {
 if(!validateAccountHistory(value))throw new Error('Invalid account history');
 const p=value as import('../generated/contracts.ts').AccountHistoryReport;
 if(BigInt(p.observedRevision)<BigInt(p.query.expectedRevision)||BigInt(p.observedMinute)<BigInt(p.query.expectedMinute)||
   !p.query.latest&&(p.observedRevision!==p.query.expectedRevision||p.observedMinute!==p.query.expectedMinute))throw new Error('Stale account history');
 if(p.genres.some((g,i)=>g.genre!==accountGenres[i]))throw new Error('Inconsistent account history');
 return p;
}
const validateSubsidiaryMarket=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/SubsidiaryMarketReport'});
// P8-10: SELL rows are owned and unlisted (in city structure order); BUY rows
// are listed and unowned, newest listing first (ECON-D009); each company once.
export function parseSubsidiaryMarket(value:unknown):import('../generated/contracts.ts').SubsidiaryMarketReport {
 if(!validateSubsidiaryMarket(value))throw new Error('Invalid subsidiary market');
 const p=value as import('../generated/contracts.ts').SubsidiaryMarketReport;
 if(BigInt(p.observedRevision)<BigInt(p.query.expectedRevision)||BigInt(p.observedMinute)<BigInt(p.query.expectedMinute)||
   !p.query.latest&&(p.observedRevision!==p.query.expectedRevision||p.observedMinute!==p.query.expectedMinute))throw new Error('Stale subsidiary market');
 const ids=[...p.sell,...p.buy].map(c=>c.structureId);
 const newest=()=>p.buy.every((c,i)=>i===0||BigInt(p.buy[i-1].listedMinute!)>BigInt(c.listedMinute!)||
  p.buy[i-1].listedMinute===c.listedMinute&&BigInt(p.buy[i-1].structureId)>BigInt(c.structureId));
 if(new Set(ids).size!==ids.length||p.sell.some(c=>!c.owned||c.listed||c.listedMinute!==null)||
   p.buy.some(c=>c.owned||!c.listed||c.listedMinute===null||BigInt(c.listedMinute)>BigInt(p.observedMinute))||
   [...p.sell,...p.buy].some(c=>BigInt(c.sales)!==BigInt(c.cost)+BigInt(c.profit))||
   !newest())throw new Error('Inconsistent subsidiary market');
 return p;
}
const validateBalanceSheet=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/BalanceSheet'});
// P8-21: the sheet adds up exactly (BigInt, as the Int128 totals need): assets are
// cash plus the five asset lines, liabilities are the loans, net their difference.
export function parseBalanceSheet(value:unknown):import('../generated/contracts.ts').BalanceSheet {
 if(!validateBalanceSheet(value))throw new Error('Invalid balance sheet');
 const p=value as import('../generated/contracts.ts').BalanceSheet;
 if(BigInt(p.observedRevision)<BigInt(p.query.expectedRevision)||BigInt(p.observedMinute)<BigInt(p.query.expectedMinute)||
   !p.query.latest&&(p.observedRevision!==p.query.expectedRevision||p.observedMinute!==p.query.expectedMinute))throw new Error('Stale balance sheet');
 const assets=[p.deposits,p.securities,p.subsidiaries,p.land,p.trains].reduce((sum,l)=>sum+BigInt(l.amount),BigInt(p.cash));
 if(assets!==BigInt(p.assets)||BigInt(p.liabilities)!==BigInt(p.loans.amount)||BigInt(p.net)!==assets-BigInt(p.liabilities))
  throw new Error('Inconsistent balance sheet');
 return p;
}
const validateProperties=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/PlatformProperties'});
export function parsePlatformProperties(value:unknown):import('../generated/contracts.ts').PlatformProperties {
 if(!validateProperties(value))throw new Error('Invalid platform properties');
 const p=value as import('../generated/contracts.ts').PlatformProperties;
 if(new Set(p.candidates.map(c=>c.id)).size!==p.candidates.length||p.candidates.some(c=>c.id==='0'||c.stationId==='0'||c.id===p.query.platformId||c.isStation&&(c.id!==c.stationId||c.revision!==c.stationRevision||JSON.stringify(c.location)!==JSON.stringify(c.stationLocation))))throw new Error('Invalid platform host candidates');
 return p;
}
const validateWidePlatform=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/WidePlatformPreview'});
export function parseWidePlatformPreview(value:unknown):import('../generated/contracts.ts').WidePlatformPreview {
  if(!validateWidePlatform(value))throw new Error('Invalid station preview');
  const p=value as import('../generated/contracts.ts').WidePlatformPreview;
  if(BigInt(p.cost)<0n || (p.legal ? p.reason!==null||!p.positions.length : p.reason===null||p.cost!=='0'))throw new Error('Inconsistent station preview');
  if(new Set(p.positions.map(p=>`${p.x},${p.y},${p.z}`)).size!==p.positions.length)throw new Error('Duplicate station positions');
  const q=p.query;
  if(q.action==='place'?(q.platformId!=='0'||q.expectedPlatformRevision!=='0'):q.platformId==='0')throw new Error('Invalid platform identity');
  if(p.legal&&q.action==='place'){
    const dx=q.direction===2?1:q.direction===6?-1:0,dy=q.direction===4?1:q.direction===0?-1:0;
    const expected=Array.from({length:q.secondLane?3:2},(_,lane)=>Array.from({length:q.length},(_,i)=>({x:q.position.x+dx*i-dy*(lane===2?-1:lane),y:q.position.y+dy*i+dx*(lane===2?-1:lane),z:q.position.z}))).flat();
    if(p.positions.length!==expected.length||p.positions.some((v,i)=>v.x!==expected[i].x||v.y!==expected[i].y||v.z!==expected[i].z))throw new Error('Invalid platform geometry');
  }
  if(p.legal&&(q.action==='addLane'||q.action==='removeLane')){
    const d={x:q.direction===2?1:q.direction===6?-1:0,y:q.direction===4?1:q.direction===0?-1:0},side=q.secondLane?-1:1;
    if(p.cost!=='0'||p.positions.length!==q.length||p.positions.some((v,i)=>v.x!==q.position.x+d.x*i-d.y*side||v.y!==q.position.y+d.y*i+d.x*side||v.z!==q.position.z))throw new Error('Invalid lane geometry');
  }
  return p;
}

const validatePassage=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/PassagePreview'});
export function parsePassagePreview(value:unknown):import('../generated/contracts.ts').PassagePreview {
 if(!validatePassage(value))throw new Error('Invalid passage preview');
 const p=value as import('../generated/contracts.ts').PassagePreview;
 const path=p.query.part==='stairs'?(JSON.stringify(p.query.from)===JSON.stringify(p.query.to)?[p.query.from]:[]):passagePath(p.query.from,p.query.to);
 if(p.cost!=='0'||(p.legal?p.reason!==null||!path.length||JSON.stringify(path)!==JSON.stringify(p.positions):p.reason===null||p.positions.length!==0))throw new Error('Inconsistent passage preview');
 return p;
}

const validateLand=ajv.compile({...schema,$id:undefined,$ref:'#/$defs/LandPreview'});
export function parseLandPreview(value:unknown):import('../generated/contracts.ts').LandPreview {
 if(!validateLand(value))throw new Error('Invalid land preview');
 const p=value as import('../generated/contracts.ts').LandPreview;
 const key=(p:{x:number;y:number;z:number})=>`${p.x},${p.y},${p.z}`;
 if(BigInt(p.amount)<0n || (p.legal?p.reason!==null:p.reason===null||p.amount!=='0') ||
   new Set(p.cells.map(c=>key(c.position))).size!==p.cells.length || new Set(p.positions.map(key)).size!==p.positions.length ||
   new Set(p.reclaimed.map(r=>r.ownerId)).size!==p.reclaimed.length || p.cells.length>4096 ||
   p.cells.some(c=>BigInt(c.value)<0n||c.ownerId!==null&&BigInt(c.ownerId)<1n) ||
   p.reclaimed.some(r=>BigInt(r.ownerId)<1n||BigInt(r.value)<0n||BigInt(r.removalCost)<0n))throw new Error('Inconsistent land preview');
 const q=p.query,sx=Math.abs(q.end.x-q.anchor.x)+1,sy=Math.abs(q.end.y-q.anchor.y)+1;
 if(q.action==='fence'){
  const d=findFence(q.definition), selection=fenceSelection(q.anchor,q.end,q.fenceSide);
  if(!d||p.reclaimed.length||p.positions.length!==p.cells.length)throw new Error('Invalid fence review');
  if(!p.legal&&p.reason==='invalidPlacement'&&!p.cells.length)return p;
  if(!selection||p.cells.length!==selection.cells.length||p.cells.some((c,i)=>{
   const expected=selection.cells[i],edges=c.fenceEdges;
   if(key(c.position)!==key(expected.position)||key(c.position)!==key(p.positions[i])||c.value!=='0'||c.definition||c.creekConnections!==undefined)return true;
   if(c.status==='outside')return edges!==undefined||c.ownerId!==null;
   return edges?.length!==expected.sides.length||edges.some((e,j)=>e.side!==expected.sides[j]||
    e.previous!==null&&(!c.ownerId||findFence(e.previous)?.remover!==false))||
    c.status!==(d.remover?edges.some(e=>e.previous!==null)?'removable':'notCover':'placeable');
  }))throw new Error('Invalid fence edges');
  const legal=q.fenceSide===undefined||p.cells.some(c=>c.status==='placeable'||c.status==='removable');
  const amount=legal&&q.fenceSide===undefined?BigInt(d.price)*BigInt(selection.area):0n;
  if(legal!==p.legal||amount!==BigInt(p.amount)||!legal&&p.reason!=='noEligibleCells')throw new Error('Invalid fence amount');
  return p;
 }
 if(q.fenceSide!==undefined||p.cells.some(c=>c.fenceEdges!==undefined))throw new Error('Unexpected fence selection');
 const d=cityProfile.ground.find(d=>d.reference.packId===q.definition?.packId&&d.reference.contributionId===q.definition?.contributionId&&d.reference.recipeId===q.definition?.recipeId);
 if(q.action==='cover'&&d?.handler==='creek'){
  if(!p.legal){if(p.cells.length||p.reclaimed.length||p.positions.length)throw new Error('Invalid creek rejection');return p;}
  const x=Math.min(q.anchor.x,q.end.x),y=Math.min(q.anchor.y,q.end.y),z=q.anchor.z;
  const bit=(a:typeof q.anchor,b:typeof q.anchor)=>b.x>a.x?4:b.x<a.x?1:b.y>a.y?2:8;
  if(q.end.z!==z||p.cells.length!==sx+sy-1||p.cells.length>64||p.cells[0].position.x!==x||p.cells[0].position.y!==y||
    BigInt(p.amount)!==BigInt(d.price)*BigInt(sx*sy)||p.reclaimed.some(r=>r.removalCost!=='0')||
    p.cells.some((c,i)=>{
      const pos=c.position,previous=p.cells[i-1]?.position,next=p.cells[i+1]?.position;
      const bits=(previous?bit(pos,previous):0)|(next?bit(pos,next):0);
      return pos.z!==z||pos.x<x||pos.x>=x+sx||pos.y<y||pos.y>=y+sy||
        previous&&(pos.x-previous.x<0||pos.y-previous.y<0||pos.x-previous.x+pos.y-previous.y!==1)||
        !['placeable','outside','uneven','protected'].includes(c.status)||c.value!=='0'||
        (c.status==='placeable'?c.creekConnections===undefined||(c.creekConnections&bits)!==bits||
          c.definition?.recipeId!==d.reference.recipeId||c.definition?.contributionId!==d.reference.contributionId||c.definition?.packId!==d.reference.packId:
          c.definition!==undefined||c.creekConnections!==undefined);
    }))throw new Error('Invalid creek review');
  return p;
 }
 if(p.cells.some(c=>c.creekConnections!==undefined))throw new Error('Unexpected creek connections');
 if(p.cells.length&&(sx*sy!==p.cells.length||q.end.z!==q.anchor.z||p.cells.some((c,i)=>
   c.position.x!==Math.min(q.anchor.x,q.end.x)+Math.floor(i/sy)||c.position.y!==Math.min(q.anchor.y,q.end.y)+i%sy||c.position.z!==q.anchor.z||
   q.action==='buy'&&c.status==='sellable'||q.action==='sell'&&c.status==='buyable')))throw new Error('Inconsistent land traversal');
 if(q.action==='bulldoze'){
  const removed=p.cells.filter(c=>c.status==='removable');
  if(q.definition||p.cells.some(c=>c.definition||!['removable','outside','uneven','protected','notCover'].includes(c.status)||
    (c.value!=='0'&&(c.status!=='removable'||c.value!=='5000000')))||p.reclaimed.some(r=>r.removalCost!=='0')||
    (p.legal?removed.length===0||p.amount!==removed.reduce((n,c)=>n+BigInt(c.value),0n).toString():removed.length!==0))
   throw new Error('Invalid bulldozer review');
  return p;
 }
 if(q.action==='cover'||q.action==='removeCover'){
  if(q.action==='cover'?(!d||!['land-0d','random-land','forest','rice','vinyl'].includes(d.handler)):!!q.definition)throw new Error('Invalid ground definition');
  const allowed=q.action==='cover'?['placeable','outside','uneven','protected']:['removable','outside','uneven','notCover'];
  if(p.cells.some(c=>!allowed.includes(c.status)||c.value!=='0'||(c.status==='placeable'?
    !c.definition||!(d!.handler==='random-land'?d!.selections:[d!.reference]).some(r=>r.packId===c.definition!.packId&&r.contributionId===c.definition!.contributionId&&r.recipeId===c.definition!.recipeId):!!c.definition))||p.reclaimed.some(r=>r.removalCost!=='0')||
   p.legal&&(q.action==='cover'?BigInt(p.amount)!==BigInt(d!.price)*BigInt(sx*sy+(['rice','vinyl'].includes(d!.handler)?p.cells.filter(c=>c.status==='placeable').length:0)):p.amount!=='0'||!p.cells.some(c=>c.status==='removable')))throw new Error('Invalid ground review');
  return p;
 }
 if(q.definition)throw new Error('Unexpected ground definition');
 const statuses=q.action==='buy'?['buyable','outside','underground','owned','protected']:q.action==='sell'?['sellable','outside','underground','notProperty']:['owned','vacant','protected'];
 if(p.cells.some(c=>!statuses.includes(c.status)))throw new Error('Unexpected land classification');
 const eligible=p.cells.filter(c=>c.status===(q.action==='buy'?'buyable':'sellable'));
 const total=eligible.reduce((n,c)=>n+BigInt(c.value),0n)+p.reclaimed.reduce((n,r)=>n+BigInt(r.value)+BigInt(r.removalCost),0n);
 if(p.query.action==='inspect'?p.amount!=='0'||p.legal&&p.cells.length!==1:p.legal&&(!eligible.length||total!==BigInt(p.amount)))throw new Error('Inconsistent land amount');
 return p;
}
