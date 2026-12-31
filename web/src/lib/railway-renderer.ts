import {constructionParts} from './construction-renderer.ts';
import {platformAppearance} from './passage-edit.ts';
import {platformWarningLayers,warnsAt} from './platform-warning.ts';
import {fleetRailPorts} from './fleet-state.ts';
import { speedLimitFrame, speedIcons } from './speed-limit-display.ts';
// Stable ExAV 2.1.1.12: Traffic.draw, RailRoad.drawBefore/After,
// QuarterViewDrawer.shouldDrawGround/fromABToXYZ and Disambiguators.
// Original authors; LGPL-2.1-or-later.
import type { Definition, Position, RailwayVoxel, Heading } from '../generated/contracts.ts';
import type { ReadState } from './session-client.ts';
import { WorldSpace, move, offset, type Point } from './map-geometry.ts';
import { instantiate, missingArtRecipes, variantKey, type Layer, type Recipe, type RenderCatalog, type Variant } from './content-recipes.ts';
import { catalogHasPack } from './catalog-index.ts';
import { railwayProfile } from './mixed-state.ts';
import { prepareCar, type TrainTarget } from './train-renderer.ts';
import { roadDrawOrder, roadLayer, roadMask, roadStyle } from './road-art.ts';
import { crossingFlash, isCrossing } from './crossing-art.ts';
import { bundledProfiles } from './content-profiles.ts';
import {isImmutable} from './immutable-sharing.ts';
import {isSignalRule} from './train-signals.ts';
const systemPackId = bundledProfiles.railwayProfile.trafficOwner.packId;

export interface RailwayTarget {
  kind:'railway'; id:string; position:Position;
  component:'road'|'rail'|'pier'|'support'|'accessory'|'stationary'|'speedLimit'|'platform'; definition:Definition; controllerId?:string; platformId?:string;
}
export interface RailwayOperation {target:RailwayTarget|TrainTarget;layer:Layer;tunnel?:'portal'|'interior'}
const key=(p:Position)=>`${p.x},${p.y},${p.z}`;
export type RailwayPickPolicy={kind:'thinPlatformOrGround'}|{kind:'widePlatform';direction:Heading}|{kind:'railOrGround'}|{kind:'roadOrGround'}|{kind:'trafficOrGround'}|{kind:'slopeOrGround'}|{kind:'ground'}|{kind:'stationaryOrGround'}|{kind:'sameLevel';level:number};
/** Source controller disambiguation is geometric, independent of sprite alpha.
 * The second point keeps the first point's level, including vacant elevated cells. */
export function pickRailwayLocation(read:ReadState,point:Point,heightCut:number,policy:RailwayPickPolicy):Position|undefined {
  const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
  const slopeOwners=new Set(read.mixed?.slopes.map(s=>s.entityId));
  const rails=new Set(read.mixed?.voxels.filter(v=>{
    if(policy.kind==='thinPlatformOrGround')return read.mixed?.stationGraph?.platforms.some(p=>p.kind==='thin'&&p.yards.some(y=>y.trafficOwnerId===v.ownerId));
    if(policy.kind==='widePlatform'){const ports=v.traffic?.rail&&fleetRailPorts(v.traffic.rail.pattern);return ports?.includes(policy.direction)&&ports.includes((policy.direction+4)%8);}
    return v.traffic?.rail||policy.kind==='roadOrGround'&&v.traffic?.road||policy.kind==='trafficOrGround'&&v.traffic||policy.kind==='slopeOrGround'&&slopeOwners.has(v.ownerId)||policy.kind==='stationaryOrGround'&&v.kind==='stationary';
  }).map(v=>key(v.position)));
  for(let z=Math.min(heightCut,space.levels-1);z>=0;z--) {
    const p=space.pick(point,z);if(!space.contains(p))continue;
    const d=policy.kind==='widePlatform'?offset((policy.direction+2)%8):{x:0,y:0},candidate={x:p.x+d.x,y:p.y+d.y,z};
    if(!space.contains(candidate))continue;
    const s=space.storage(candidate),ground=read.terrain!.cells[s.v*space.horizontalSize+s.h].ground;
    if(policy.kind==='sameLevel'?z===policy.level:policy.kind==='ground'?z===ground:rails.has(key(candidate))||z<=ground)return p;
  }
}
type Binding=(typeof railwayProfile.bindings)[number];
type Train=NonNullable<NonNullable<ReadState['mixed']>['fleet']>['trains'][number];
type Platform=NonNullable<NonNullable<ReadState['mixed']>['stationGraph']>['platforms'][number];
type Structure={anchor:Position;height:number;definition:Definition};
/** A value a column read outside its own voxels, as it saw it. */
type Dependency=
  {kind:'voxel';key:string;value:RailwayVoxel|undefined}|
  {kind:'car';id:string;train:Train;index:number}|
  {kind:'owner';id:string;value:object}|
  {kind:'cell';index:number;value:object}|
  {kind:'platforms';value:object};
/** One column's prepared operations and the inputs they came from. Layers are
 * kept per voxel, so a plan lists them in saved voxel order. */
type Column={voxels:RailwayVoxel[];dependencies:Dependency[];volatile:boolean;operations:RailwayOperation[];
  layers:Layer[][];structures:[string,Structure][];signature:string};
const definitionKey=(d:Definition)=>`${d.packId}\0${d.contributionId}\0${d.recipeId}`;
const bindingIndexes=new WeakMap<readonly Binding[],{exact:Map<string,Binding>;contribution:Map<string,Binding>}>();
/** First match wins, as a linear search of the profile would. */
function bindingIndex() {
  const bindings=railwayProfile.bindings;
  let index=bindingIndexes.get(bindings);
  if(!index){
    index={exact:new Map(),contribution:new Map()};
    for(const b of bindings){
      const k=definitionKey(b.reference);
      if(!index.exact.has(k))index.exact.set(k,b);
      if(!index.contribution.has(b.reference.contributionId))index.contribution.set(b.reference.contributionId,b);
    }
    bindingIndexes.set(bindings,index);
  }
  return index;
}
// Live reads are deeply frozen and keep unchanged rows across publications, so
// the same frozen row has the same contents. Test fixtures are mutable: never reuse them.
const frozen=(value:unknown)=>value===undefined||isImmutable(value);
/** Thin platform art reads each platform's kind, direction, yards and whether it
 * has a host, and the yards of its neighbors. Equal inputs keep the previous plan's token. */
function samePlatformYards(a:readonly Platform[]|undefined,b:readonly Platform[]|undefined) {
  if(a===b)return frozen(a);
  if(!a||!b||a.length!==b.length)return false;
  return a.every((p,i)=>{const q=b[i];return p.id===q.id&&p.kind===q.kind&&p.direction===q.direction&&(p.hostId===null)===(q.hostId===null)&&p.yards===q.yards&&isImmutable(p.yards);});
}
/** Preflight every saved binding, including offscreen and cut voxels. A car
 * requires its exact fleet pose and recipe; missing art never gains a fallback.
 * With the previous publication's plan, a column whose voxels and outside
 * inputs are the same frozen rows keeps its operations, layers and signature. */
export class RailwayRenderPlan {
  readonly layers:Layer[]=[];
  private columns=new Map<number,RailwayOperation[]>();
  private voxels=new Map<string,RailwayVoxel>();
  private signatures=new Map<number,string>();
  private space:WorldSpace;
  private columnStructures=new Map<number,Set<string>>();
  private structures=new Map<string,Structure>();
  private records=new Map<number,Column>();
  private context:readonly unknown[];
  private recipes:Map<string,Recipe>;
  private platformRows?:readonly Platform[];
  private platformToken:object;
  constructor(read:ReadState,catalog:RenderCatalog,variant:Variant,previous?:RailwayRenderPlan) {
    const space=new WorldSpace(read.map.width,read.map.height,read.map.levels);
    this.space=space;
    const limitSource=read.mixed!.speedLimits;
    this.context=[catalog,variantKey(variant),variant.drawPoles!==false,variant.drawSpeedLimits!==false,limitSource,read.map.width,read.map.height,read.map.levels];
    const reuse=previous&&frozen(limitSource)&&previous.context.every((v,i)=>v===this.context[i])?previous:undefined;
    const recipes=this.recipes=reuse?reuse.recipes:new Map(catalog.renderRecipes.map(r=>[r.id,r]));
    const cars=new Map(read.mixed!.fleet?.trains.flatMap(train=>train.cars.map((car,index)=>[car.id,{train,index}] as const)));
    const ownerIds=new Set(read.mixed!.voxels.filter(v=>v.kind==='stationary').map(v=>v.ownerId));
    const owners=new Map(read.entities!.filter(e=>ownerIds.has(e.id)).map(e=>[e.id,e]));
    const platforms=read.mixed!.stationGraph?.platforms;
    this.platformRows=platforms;
    this.platformToken=previous&&samePlatformYards(previous.platformRows,platforms)?previous.platformToken:{};
    const bindings=bindingIndex();
    const binding=(d:Definition)=>{
      const b=bindings.exact.get(definitionKey(d));
      if(!b)throw new Error('Railway binding unavailable: '+d.recipeId);return b;
    };
    const limits=new Map<string,('low'|'medium'|'fast')[]>();
    for(const speed of ['low','medium','fast'] as const)for(const p of limitSource?.[speed]??[]){
      const k=key(p),values=limits.get(k)??[];if(!values.includes(speed))values.push(speed);limits.set(k,values);
    }
    const states=new Map<number,RailwayVoxel[]>(),slots:number[]=[],indices:number[]=[];
    for(const v of read.mixed!.voxels) {
      this.voxels.set(key(v.position),v);
      const s=space.storage(v.position),index=s.v*space.horizontalSize+s.h,column=states.get(index)??[];
      states.set(index,column);indices.push(index);slots.push(column.length);column.push(v);
    }
    const current=(d:Dependency)=>{
      if(d.kind==='voxel')return this.voxels.get(d.key)===d.value&&frozen(d.value);
      if(d.kind==='car'){const owner=cars.get(d.id);return owner?.train===d.train&&owner.index===d.index&&isImmutable(d.train);}
      if(d.kind==='owner')return owners.get(d.id)===d.value&&isImmutable(d.value);
      if(d.kind==='cell')return read.terrain!.cells[d.index]===d.value&&isImmutable(d.value);
      return this.platformToken===d.value;
    };
    const built=new Set<Column>();
    for(const [index,voxels] of states) {
      const old=reuse?.records.get(index);
      let record:Column;
      if(old&&!old.volatile&&old.voxels.length===voxels.length&&old.voxels.every((v,i)=>v===voxels[i]&&isImmutable(v))&&old.dependencies.every(current)) {
        record=old;
        for(const [id,structure] of old.structures) {
          this.structures.set(id,structure);
          const members=this.columnStructures.get(index)??new Set<string>();members.add(id);this.columnStructures.set(index,members);
        }
      }else {
        record={voxels,dependencies:[],volatile:false,operations:[],layers:voxels.map(()=>[]),structures:[],signature:''};
        built.add(record);
      }
      this.records.set(index,record);this.columns.set(index,record.operations);
    }
    read.mixed!.voxels.forEach((v,i)=>{
      const index=indices[i],record=this.records.get(index)!,layers=record.layers[slots[i]];
      if(!built.has(record)){this.layers.push(...layers);return;}
      const ops=record.operations,dependencies=record.dependencies;
      const add=(d:Definition,component:RailwayTarget['component'],selectors?:Record<string,number|boolean>,controllerId?:string,targetDefinition=d,cell?:number[])=>{
        binding(d);
        const recipe=recipes.get(d.recipeId);
        if(!recipe){
          if(catalog[missingArtRecipes]?.has(d.recipeId)){
            const target:RailwayTarget={kind:'railway',id:v.ownerId,position:v.position,component,definition:targetDefinition,...(controllerId?{controllerId}:{})};
            const layer:Layer={entityId:v.ownerId,recipeId:d.recipeId,frame:{key:'placeholder',cell:[0,0,0],status:'invalid-source-crop',selector:{}},position:[v.position.x-space.centerX,v.position.y,v.position.z]};
            layers.push(layer);ops.push({target,layer});return;
          }
          throw new Error('Railway recipe unavailable: '+d.recipeId);
        }
        const pier=binding(d);
        const selected=d.contributionId.startsWith('system:bridge-pier/')
          ? recipe.frames.filter(f=>f.key===`pier/${(pier.variant-2)%2}/${Math.floor((pier.variant-2)/2)}`)
          : selectors?recipe.frames.filter(f=>Object.entries(selectors).every(([k,value])=>f.selector[k]===value)):recipe.frames;
        const frames=cell?selected.filter(f=>f.cell.every((n,i)=>n===cell[i])).map(f=>({...f,cell:[0,0,0] as [number,number,number]})):selected;
        const allowDiagnostic=d.packId!==catalog.packId&&recipe.status==='source-diagnostic';
        if(!frames.length||frames.some(f=>f.status!=='invisible'&&!(allowDiagnostic&&f.status==='invalid-source-crop')&&(f.status!=='ready'||!f.masks?.[variantKey(variant)])))throw new Error('Railway frame unavailable: '+d.recipeId);
        const target:RailwayTarget={kind:'railway',id:v.ownerId,position:v.position,component,definition:targetDefinition,...(controllerId?{controllerId}:{})};
        const front=v.traffic?.rail?.variant===1?{...v.position,y:v.position.y+1}:{...v.position,x:v.position.x-1};
        if(pier.handler==='tunnel')dependencies.push({kind:'voxel',key:key(front),value:this.voxels.get(key(front))});
        for(const layer of instantiate({...recipe,handler:d.contributionId.startsWith('system:bridge-pier/')?'source-geometry':recipe.handler,frames},v.ownerId,[v.position.x-space.centerX,v.position.y,v.position.z],{selectors})) {
          if(recipe.handler==='electric-pole'&&variant.drawPoles===false)continue;
          // P2's signal stages describe needsToDrawAfter's name. GEO-007
          // follows SignalRailRoad's actual inverted calls in the live world.
          if(recipe.handler==='signal')layer.frame={...layer.frame,stage:layer.frame.stage===40?10:40};
          // Only the frontmost S/W tunnel background belongs behind a car.
          // Interior backgrounds also close the gaps between authored foregrounds.
          const next=pier.handler==='tunnel'?this.voxels.get(key(front))?.traffic?.rail:undefined;
          const tunnel=pier.handler==='tunnel'?(next&&binding(next.definition).handler==='tunnel'?'interior':'portal'):undefined;
          layers.push(layer);ops.push({target,layer,...(tunnel?{tunnel}:{})});
        }
      };
      if(v.kind==='stationary'){
        const owner=owners.get(v.ownerId)!;
        dependencies.push({kind:'owner',id:v.ownerId,value:owner});
        const d=v.definition!,c=v.construction;
        if(c){
          const type=bindings.contribution.get(d.contributionId)!;
          if(!('stationary' in type)||!type.stationary)throw new Error('Missing stationary dimensions');
          const x=v.position.x-owner.anchor.x,y=v.position.y-owner.anchor.y;
          dependencies.push({kind:'cell',index,value:read.terrain!.cells[index]});
          for(const part of constructionParts(x,y,type.stationary.sizeX,type.stationary.sizeY,v.position.z===read.terrain!.cells[index].ground,c))
            add({packId:systemPackId,contributionId:`system:construction/${part}`,recipeId:`system:construction/${part}`},'stationary',undefined,undefined,d);
        }else {
          const type=binding(d);if(!('stationary' in type)||!type.stationary)throw new Error('Missing stationary dimensions');
          const structure={anchor:owner.anchor,height:type.stationary.height,definition:d};
          this.structures.set(v.ownerId,structure);record.structures.push([v.ownerId,structure]);
          const members=this.columnStructures.get(index)??new Set<string>();members.add(v.ownerId);this.columnStructures.set(index,members);
          add(d,'stationary',undefined,undefined,d,[v.position.x-owner.anchor.x,v.position.y-owner.anchor.y,v.position.z-owner.anchor.z]);
        }
        this.layers.push(...layers);return;
      }
      if(v.kind==='slopefiller')return; // Explicit invisible occupancy still controls holes.
      if(v.kind!=='traffic'){add(v.definition!,v.kind==='pier'?'pier':'support');this.layers.push(...layers);return;}
      const c=v.traffic!;
      if(c.road){
        const {definition,edges}=c.road;
        if(!catalogHasPack(catalog,definition.packId)||!roadStyle(definition))throw new Error('Road binding unavailable: '+definition.recipeId);
        const recipe=recipes.get(definition.recipeId);
        if(!recipe&&catalog[missingArtRecipes]?.has(definition.recipeId)){
          const layer:Layer={entityId:v.ownerId,recipeId:definition.recipeId,frame:{key:'placeholder',cell:[0,0,0],status:'invalid-source-crop',selector:{}},position:[v.position.x-space.centerX,v.position.y,v.position.z]};
          layers.push(layer);ops.push({target:{kind:'railway',component:'road',id:v.ownerId,position:v.position,definition},layer});
        }else{
          const layer=roadLayer(recipe,v.ownerId,[v.position.x-space.centerX,v.position.y,v.position.z],roadMask(edges),(dx,dy)=>{
            // A diagonal road's tile follows its neighbours, so a change there draws this column again.
            const k=key({...v.position,x:v.position.x+dx,y:v.position.y+dy}),near=this.voxels.get(k);
            dependencies.push({kind:'voxel',key:k,value:near});
            const other=near?.traffic?.road;
            return other?.definition.recipeId===definition.recipeId?roadMask(other.edges):0;
          });
          if(!layer.frame.masks?.[variantKey(variant)])throw new Error('Road variant unavailable: '+definition.recipeId);
          layers.push(layer);ops.push({target:{kind:'railway',component:'road',id:v.ownerId,position:v.position,definition},layer});
        }
      }
      if(c.platform){
        dependencies.push({kind:'platforms',value:this.platformToken});
        const platform=platforms?.find(p=>p.yards.some(y=>y.trafficOwnerId===v.ownerId&&key(y.location)===key(v.position)));
        const yard=platform?.yards.find(y=>y.trafficOwnerId===v.ownerId);
        const recipe=recipes.get(c.platform.recipeId);
        if(!platform||!yard||!recipe||
          recipe.frames.some(f=>f.status!=='ready'||!f.masks?.[variantKey(variant)]))throw new Error('Platform recipe unavailable');
        const target:RailwayTarget={kind:'railway',id:v.ownerId,position:v.position,component:'platform',definition:c.platform,platformId:platform.id};
        for(const art of platformAppearance(platform,yard!,platforms!)){
          const recipe=recipes.get(art.recipeId);
          if(!recipe||recipe.frames.some(f=>f.status!=='ready'||!f.masks?.[variantKey(variant)]))throw new Error('Platform outlook recipe unavailable');
          for(const layer of instantiate(recipe,v.ownerId,[v.position.x-space.centerX,v.position.y,v.position.z])){
            layer.frame={...layer.frame,stage:art.stage};
            layers.push(layer);ops.push({target,layer});
          }
        }
        // A wide platform's icon is on its center, which StationRenderPlan draws.
        if(platform.kind==='thin'&&warnsAt(platform,yard.index))
          for(const layer of platformWarningLayers(recipes,variant,v.ownerId,[v.position.x-space.centerX,v.position.y,v.position.z])){
            layers.push(layer);ops.push({target,layer});
          }
      }
      if(c.car) {
        const owner=cars.get(c.car.carId),recipe=recipes.get(c.car.definition.recipeId);
        if(!owner||!c.rail)throw new Error('Car binding unavailable');
        dependencies.push({kind:'car',id:c.car.carId,train:owner.train,index:owner.index});
        if(!recipe){
          if(catalog[missingArtRecipes]?.has(c.car.definition.recipeId)){
            const layer:Layer={entityId:c.car.carId,recipeId:c.car.definition.recipeId,frame:{key:'placeholder',cell:[0,0,0],status:'invalid-source-crop',selector:{}},position:[v.position.x-space.centerX,v.position.y,v.position.z]};
            const target:TrainTarget={kind:'train',id:owner.train.id,carId:c.car.carId,position:v.position,definition:c.car.definition};
            layers.push(layer);ops.push({target,layer});
          }else throw new Error('Car binding unavailable');
        }else{
          const op=prepareCar(read,owner.train,owner.index,c.rail,binding(c.rail.definition).handler,recipe,variant,space.centerX);
          layers.push(op.layer);ops.push(op);
        }
      }
      if(c.accessory) {
        const definition=c.accessory.definition;
        if(binding(definition).handler==='crossing') {
          // Neighboring cars and the clock flash the barrier: rebuild every publication.
          record.volatile=true;
          const ports=fleetRailPorts(c.rail!.pattern);
          const trainAt=(voxel:RailwayVoxel|undefined)=>{
            const car=voxel?.traffic?.car;
            return car!=null&&cars.has(car.carId);
          };
          const state=trainAt(v)?2+crossingFlash(read.tick):
            ports.some(port=>trainAt(this.voxels.get(key(move(v.position,port)))))?1:0;
          add(definition,'accessory',{axis:ports[0]%4/2,state});
        }else if(binding(definition).handler==='dummycar'){
          // DummyCar.drawAfter: sprites[color,index], after the rail/car pass.
          add(definition,'accessory',{axis:c.accessory.direction,color:c.accessory.color??0});
        }else add(definition,'accessory',{axis:c.accessory.direction}); // A pole, or a road accessory's drawBefore and drawAfter.
      }
      if(c.rail) {
        const r=c.rail,b=binding(r.definition);
        if(isSignalRule(b.handler)) {
          add(r.definition,'rail',{direction:r.direction},r.controllerId??undefined);
          add({packId:systemPackId,contributionId:`system:pattern/${r.pattern}`,recipeId:`system:pattern/${r.pattern}`},'rail',undefined,r.controllerId??undefined,r.definition);
        }else add(r.definition,'rail',['bridge','girder','tunnel','garage'].includes(b.handler)?{index:r.variant}:undefined,r.controllerId??undefined);
      }
      if(variant.drawSpeedLimits!==false)for(const speed of limits.get(key(v.position))??[]){
        const icon=speedIcons[speed],definition={packId:systemPackId,contributionId:icon.id,recipeId:icon.id};
        const layer:Layer={entityId:v.ownerId,recipeId:icon.id,frame:speedLimitFrame(speed),position:[v.position.x-space.centerX,v.position.y,v.position.z]};
        layers.push(layer);ops.push({target:{kind:'railway',id:v.ownerId,position:v.position,component:'speedLimit',definition},layer});
      }
      this.layers.push(...layers);
    });
    // Traffic: road, accessory-before, rail-before, car, rail-after, accessory-after.
    // The sort is stable, so one pass per column keeps each voxel's own order.
    for(const record of built)record.operations.sort((a,b)=>a.target.position.z-b.target.position.z||this.order(a)-this.order(b));
    for(const [index,record] of this.records) {
      if(built.has(record)) {
        const voxels=record.voxels,ops=record.operations;
        record.signature=JSON.stringify([voxels,voxels.map(v=>limits.get(key(v.position))),
          ops.map(o=>o.tunnel),ops.filter(o=>o.target.kind==='railway'&&o.target.component==='platform').map(o=>[o.target,o.layer.recipeId,o.layer.frame.stage]),
          ops.filter(o=>o.target.kind==='railway'&&o.target.component==='accessory'&&isCrossing(o.target.definition)).map(o=>o.layer.frame.key),
          ops.filter(o=>o.target.kind==='railway'&&o.target.component==='road').map(o=>o.layer.frame.key),
          ops.filter(o=>o.target.kind==='train').map(o=>[o.target,o.layer.recipeId,o.layer.frame.key,o.layer.frame.anchor])]);
      }
      this.signatures.set(index,record.signature);
    }
  }
  signature(index:number):string|undefined {return this.signatures.get(index);}
  /** A column's prepared operations: the same array while the plan reuses the column. */
  column(index:number):readonly RailwayOperation[]|undefined {return this.columns.get(index);}
  changedColumns(previous:RailwayRenderPlan):number[] {
    // TunnelRail.invalidateVoxel suppresses a car update behind another S/W
    // tunnel. Keep conservative damage here so retained pick/state operations
    // remain current too; source foreground occlusion still hides the car.
    return [...new Set([...this.signatures.keys(),...previous.signatures.keys()])].filter(i=>this.signature(i)!==previous.signature(i));
  }
  private order(op:RailwayOperation):number {
    if(op.target.kind==='train')return 30;
    if(op.target.component==='road')return roadDrawOrder;
    if(op.target.component==='speedLimit')return 60;
    if(op.target.component==='platform')return op.layer.frame.stage===15?19:(op.layer.frame.stage??20)>=30?41:21;
    const after=(op.layer.frame.stage??20)>=30;
    return op.target.component==='accessory'?(after?50:10):(after?40:20);
  }
  drawGround(p:Position,levels:number):boolean {
    // Retain the source ceiling/floor exceptions exactly.
    const above=p.z===levels-1?undefined:this.voxels.get(key(p));
    const below=p.z===0?undefined:this.voxels.get(key({...p,z:p.z-1}));
    return above?.drawGroundBelow!==false&&below?.drawGroundAbove!==false;
  }
  operations(index:number,cut:number,water:number,full:boolean,ground:number):(RailwayOperation|{target:RailwayTarget;points:Point[];color:string})[] {
    const p=this.space.location({h:index%this.space.horizontalSize,v:Math.floor(index/this.space.horizontalSize),z:water});
    const minimum=full?(water<=ground&&!this.drawGround(p,this.space.levels)?Math.max(0,water-1):water):0;
    const result:(RailwayOperation|{target:RailwayTarget;points:Point[];color:string})[]=(this.columns.get(index)??[]).filter(op=>{
      const structure=this.structures.get(op.target.id);
      return op.target.position.z<=cut&&op.target.position.z>=minimum&&(!structure||full||cut>=structure.anchor.z+structure.height);
    });
    if(!full)for(const id of this.columnStructures.get(index)??[]){
      const s=this.structures.get(id)!;
      const storage=this.space.storage(s.anchor);
      if(storage.v*this.space.horizontalSize+storage.h!==index||s.anchor.z<minimum||s.anchor.z>cut||cut>=s.anchor.z+s.height)continue;
      const q=this.space.project(s.anchor);
      result.push({target:{kind:'railway',id,position:s.anchor,component:'stationary',definition:s.definition},
        points:[{x:16,y:0},{x:32,y:8},{x:16,y:16},{x:0,y:8}].map(p=>({x:q.x+p.x,y:q.y+p.y})),color:'#808080'});
    }
    return result.sort((a,b)=>a.target.position.z-b.target.position.z);
  }
}
