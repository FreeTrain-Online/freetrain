import {landPropertyArt,landPropertyRecipe} from './land-property-art.ts';
// Stable ExAV PThreeDimStructure.VoxelImpl.draw, Commercial.heightCutColor,
// ConstructionSite.VoxelImpl.draw and QuarterViewDrawer. LGPL-2.1-or-later.
import type {Definition,Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {WorldSpace,type Point} from './map-geometry.ts';
import { instantiate, missingArtRecipes, variableFrames, variantKey, type Layer, type RecipeOptions, type RenderCatalog, type Variant } from './content-recipes.ts';
import {cityProfile,cityStructure,cityStructureByRecipe} from './city-state.ts';
import {constructionParts} from './construction-renderer.ts';
import {fenceLayer} from './fence-edit.ts';
import {isImmutable} from './immutable-sharing.ts';
import {diamond,groundChip,type TerrainMask} from './ground-chip.ts';
export type CityTarget = {kind:'building';id:string;position:Position;definition:Definition} | {kind:'terrain';id:string;position:Position;surface:'ground'};
export type FenceTarget={kind:'fence';id:string;hostOwnerId:string;position:Position;side:number};
type FenceOperation={target:FenceTarget;layer:Layer};
export type CityOperation={target:CityTarget;layer:Layer;halfHeight?:number}|{target:CityTarget;points:Point[];color:string;terrainMasks?:readonly TerrainMask[]};
const key=(p:Position)=>`${p.x},${p.y},${p.z}`;
/** Live reads are deeply frozen and keep unchanged rows, so the same frozen row
 * has the same contents. A mutable fixture row is never trusted by identity. */
function sameFrozenRows(a:unknown,b:unknown):boolean {
  if(!Array.isArray(a)||!Array.isArray(b))return a===b&&(typeof a!=='object'||a===null||isImmutable(a));
  if(a===b&&isImmutable(a))return true;
  return a.length===b.length&&a.every((row,i)=>row===b[i]&&isImmutable(row));
}
type Structure=NonNullable<NonNullable<ReadState['mixed']>['city']>['structures'][number];
/** Some building's price, rent or population changes in most publications. The
 * plan reads none of them, so compare what it does read. */
function sameStructure(x:Structure,y:Structure):boolean {
  const same=(a:unknown,b:unknown)=>a===b||JSON.stringify(a)===JSON.stringify(b);
  return isImmutable(x)&&(x===y||isImmutable(y)&&x.id===y.id&&x.height===y.height&&
    same(x.definition,y.definition)&&same(x.location,y.location)&&same(x.construction,y.construction)&&same(x.halves,y.halves));
}
function sameStructures(a:readonly Structure[]|undefined,b:readonly Structure[]|undefined):boolean {
  return sameFrozenRows(a,b)||!!a&&!!b&&a.length===b.length&&a.every((x,i)=>sameStructure(x,b[i]));
}
type Column={operations:CityOperation[];bases:CityTarget[]};
/** What one saved row adds to the plan, in drawing order. */
type Part={row:object;cells?:object;layers:Layer[];columns:Map<number,Column>;fence?:[number,FenceOperation]};
const sameItems=(a:readonly unknown[]=[],b:readonly unknown[]=[])=>a.length===b.length&&a.every((v,i)=>v===b[i]);
export class CityRenderPlan {
  readonly layers:Layer[]=[];
  readonly columnIndices=new Set<number>();
  private columns=new Map<number,Column>();
  private parts=new Map<string,Part>();
  private fences=new Map<number,FenceOperation[]>();
  private halves=new Set<string>();
  private tops=new Map<string,number>();
  private colors=new Map<string,string>();
  private occupied=new Set<string>();
  private signatures=new Map<number,string>();
  private space:WorldSpace;
  private night:boolean;
  private catalog:RenderCatalog;
  private inputs:readonly unknown[];
  private structures?:readonly Structure[];
  /** The previous plan for the same catalog when every other input is the same
   * value or the same frozen rows. */
  static prepare(read:ReadState,catalog:RenderCatalog,variant:Variant,previous?:CityRenderPlan):CityRenderPlan {
    const inputs=CityRenderPlan.inputs(read,variant),structures=read.mixed?.city?.structures;
    if(!previous||previous.catalog!==catalog||!previous.inputs.every((v,i)=>sameFrozenRows(v,inputs[i]))||!sameStructures(previous.structures,structures))
      return new CityRenderPlan(read,catalog,variant,previous);
    // Compare the next publication with these rows, not with ever older ones.
    previous.structures=structures;
    return previous;
  }
  private static inputs(read:ReadState,variant:Variant):readonly unknown[] {
    const city=read.mixed?.city;
    // Terrain cells give a construction site its ground level.
    return [variantKey(variant),read.map.width,read.map.height,read.map.levels,city?.ground,city?.properties,city?.fences,read.terrain?.cells];
  }
  /** With the previous plan, rows that draw the same keep their operations. */
  constructor(read:ReadState,catalog:RenderCatalog,variant:Variant,previous?:CityRenderPlan) {
    this.catalog=catalog;this.inputs=CityRenderPlan.inputs(read,variant);this.structures=read.mixed?.city?.structures;
    // The appearance and map size come first in the inputs.
    const reuse=previous?.catalog===catalog&&sameItems(previous.inputs.slice(0,4),this.inputs.slice(0,4))?previous:undefined;
    const cells=read.terrain?.cells;
    let part!:Part;
    /** Starts a row's part, or takes the previous plan's. False if nothing is left to build. */
    const begin=<T extends object>(name:string,row:T,same:(old:T,row:T)=>boolean=(a,b)=>a===b&&isImmutable(b),ground?:object):boolean=>{
      const old=reuse?.parts.get(name),kept=old&&same(old.row as T,row)&&old.cells===ground&&(!ground||isImmutable(ground));
      part=kept?{...old,row}:{row,cells:ground,layers:[],columns:new Map()};
      this.parts.set(name,part);
      return !kept;
    };
    const at=(index:number):Column=>{
      let column=part.columns.get(index);
      if(!column)part.columns.set(index,column={operations:[],bases:[]});
      return column;
    };
    const finish=()=>{
      for(const layer of part.layers)this.layers.push(layer);
      for(const [index,add] of part.columns) {
        this.columnIndices.add(index);
        const column=this.columns.get(index)??{operations:[],bases:[]};this.columns.set(index,column);
        column.operations.push(...add.operations);column.bases.push(...add.bases);
      }
      if(part.fence) {
        const [index,op]=part.fence,column=this.fences.get(index)??[];
        this.columnIndices.add(index);column.push(op);this.fences.set(index,column);
      }
    };
    catalog=landPropertyArt(catalog);
    this.night=variant.night;
    const space=this.space=new WorldSpace(read.map.width,read.map.height,read.map.levels),recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));
    const placeholderLayer=(id:string,recipeId:string,p:Position):Layer=>({entityId:id,recipeId,frame:{key:'placeholder',cell:[0,0,0],status:'invalid-source-crop',selector:{}},position:[p.x-space.centerX,p.y,p.z]});
    const checked=(id:string,packId?:string)=>{
      const r=recipes.get(id);
      if(!r){
        if(catalog[missingArtRecipes]?.has(id))return undefined;
        throw new Error('City recipe unavailable: '+id);
      }
      const allowDiagnostic=!!packId&&packId!==catalog.packId&&r.status==='source-diagnostic';
      if(!r.frames.length||r.frames.some(f=>f.status!=='invisible'&&!(allowDiagnostic&&f.status==='invalid-source-crop')&&(f.status!=='ready'||!f.masks?.[variantKey(variant)]||!catalog.masks[f.masks[variantKey(variant)]])))throw new Error('City recipe unavailable: '+id);
      return r;
    };
    for(const b of read.mixed?.city?.structures??[]) {
      const d=cityStructure(b.definition);
      if(!d)throw new Error('Unknown city definition');
      if(d.kind==='half'){
        const p=b.location,s=space.storage(p),index=s.v*space.horizontalSize+s.h;
        this.halves.add(b.id);this.occupied.add(key(p));
        if(!begin('structure/'+b.id,b,sameStructure)){finish();continue;}
        const target:CityTarget={kind:'building',id:b.id,position:p,definition:b.definition};
        const column=at(index);column.bases.push(target);
        const add=(recipe:NonNullable<ReturnType<typeof checked>>,halfHeight?:number)=>{
          for(const layer of instantiate(recipe,b.id,[p.x-space.centerX,p.y,p.z])){part.layers.push(layer);column.operations.push({target,layer,halfHeight});}
        };
        // Source paints Back before Fore; recipe Side uses Fore=0, Back=1.
        for(const half of [...b.halves].sort((a,b)=>(a.side==='back'?0:1)-(b.side==='back'?0:1))){
          const recipe=checked(half.definition.recipeId,half.definition.packId),height=cityStructureByRecipe(half.definition.recipeId)!.minimumHeight;
          if(!recipe){const layer=placeholderLayer(b.id,half.definition.recipeId,p);part.layers.push(layer);column.operations.push({target,layer,halfHeight:height});continue;}
          const frames=recipe.frames.filter(f=>f.selector.direction===half.direction&&f.selector.side===(half.side==='fore'?0:1)&&f.selector.color===half.color);
          if(recipe.handler!=='half-voxel'||frames.length!==1)throw new Error('Half recipe unavailable');
          add({...recipe,handler:'fixed-3d',frames},height);
        }
        finish();continue;
      }
      this.tops.set(b.id,b.location.z+b.height);this.colors.set(b.id,d.kind==='variable'?'#808080':d.kind==='stadium'?'#3373b3':'#b37333'); // StadiumStructure.hcColor (51,115,179)
      for(let x=0;x<d.sizeX;x++)for(let y=0;y<d.sizeY;y++)for(let z=0;z<b.height;z++)this.occupied.add(key({x:b.location.x+x,y:b.location.y+y,z:b.location.z+z}));
      // A construction site also reads the ground level below it.
      if(!begin('structure/'+b.id,b,sameStructure,b.construction.length?cells:undefined)){finish();continue;}
      const recipe=checked(b.definition.recipeId,b.definition.packId),constructing=b.construction.length>0;
      if(recipe&&recipe.handler!==(d.kind==='variable'?'variable-height':'fixed-3d'))throw new Error('City footprint recipe unavailable: '+b.definition.recipeId);
      const expanded=recipe?(d.kind==='variable'?variableFrames(recipe,b.height):recipe.frames):undefined;
      const construction=new Map(b.construction.map(c=>[key(c.offset),c.cell]));
      for(let x=0;x<d.sizeX;x++)for(let y=0;y<d.sizeY;y++)for(let z=0;z<b.height;z++) {
        const p={x:b.location.x+x,y:b.location.y+y,z:b.location.z+z},s=space.storage(p),index=s.v*space.horizontalSize+s.h;
        const column=at(index),target:CityTarget={kind:'building',id:b.id,position:p,definition:b.definition};
        const add=(r:NonNullable<typeof recipe>)=>{for(const layer of instantiate(r,b.id,[p.x-space.centerX,p.y,p.z])){part.layers.push(layer);column.operations.push({target,layer});}};
        if(constructing){
          for(const piece of constructionParts(x,y,d.sizeX,d.sizeY,p.z===read.terrain!.cells[index].ground,construction.get(key({x,y,z}))!))add(checked(`system:construction/${piece}`)!);
        }else if(!recipe){
          if(z===0)column.bases.push(target);
          const layer=placeholderLayer(b.id,b.definition.recipeId,p);part.layers.push(layer);column.operations.push({target,layer});
        }else{
          const frames=expanded!.filter(f=>f.cell[0]===x&&f.cell[1]===y&&f.cell[2]===z);
          if(!frames.length)throw new Error('City cell unavailable: '+b.definition.recipeId);
          if(z===0)column.bases.push(target);
          add({...recipe,handler:'fixed-3d',frames:frames.map(f=>({...f,cell:[0,0,0]}))});
        }
      }
      finish();
    }
    for(const ground of read.mixed?.city?.ground??[]){
      const d=cityProfile.ground.find(d=>d.reference.recipeId===ground.definition.recipeId);
      if(!d||!['land-0d','rice','vinyl'].includes(d.handler))continue;
      if(!begin('ground/'+ground.id,ground)){finish();continue;}
      const p=ground.location,hv=space.storage(p),index=hv.v*space.horizontalSize+hv.h;
      const target:CityTarget={kind:'terrain',id:ground.id,position:p,surface:'ground'};
      // LandVoxel.transparent: QuarterViewDrawer draws the ground chip first, so
      // the land sprite's keyed holes show ground, not the map backdrop.
      const column=at(index);
      const options:RecipeOptions=d.handler==='rice'?{selectors:{x:Math.floor(ground.variant/3),y:ground.variant%3}}:
        d.handler==='vinyl'?{selectors:{index:ground.variant}}:{};
      const recipe=checked(ground.definition.recipeId,ground.definition.packId);
      if(!recipe){const layer=placeholderLayer(ground.id,ground.definition.recipeId,p);part.layers.push(layer);column.operations.push({target,layer});}
      else for(const layer of instantiate(recipe,ground.id,[p.x-space.centerX,p.y,p.z],options)){part.layers.push(layer);column.operations.push({target,layer});}
      finish();
    }
    for(const property of read.mixed?.city?.properties??[]){
      if(!begin('property/'+property.id,property)){finish();continue;}
      const p=property.location,hv=space.storage(p),index=hv.v*space.horizontalSize+hv.h;
      const target:CityTarget={kind:'terrain',id:property.id,position:p,surface:'ground'};
      const column=at(index); // LandPropertyVoxel is a transparent LandVoxel too.
      for(const layer of instantiate(checked(landPropertyRecipe)!,property.id,[p.x-space.centerX,p.y,p.z])){part.layers.push(layer);column.operations.push({target,layer});}
      finish();
    }
    for(const fence of read.mixed?.city?.fences??[]){
      const p=fence.location,s=space.storage(p),index=s.v*space.horizontalSize+s.h;
      const id=`${fence.hostOwnerId}/${key(p)}/${fence.side}`;
      if(!begin('fence/'+id,fence)){finish();continue;}
      const target:FenceTarget={kind:'fence',id,hostOwnerId:fence.hostOwnerId,position:p,side:fence.side};
      const recipe=checked(fence.definition.recipeId,fence.definition.packId);
      if(!recipe){
        const layer=placeholderLayer(id,fence.definition.recipeId,p);
        part.fence=[index,{target,layer}];part.layers.push(layer);
      }else{
        const layer=fenceLayer(recipe,id,p,space.centerX,fence.side);
        if(recipe.handler!=='fence'||!layer)throw new Error('Fence recipe unavailable: '+recipe.id);
        part.fence=[index,{target,layer}];part.layers.push(layer);
      }
      finish();
    }
    for(const index of this.columnIndices){
      const column=this.columns.get(index),fences=this.fences.get(index);
      fences?.sort((a,b)=>a.target.position.z-b.target.position.z||a.target.side-b.target.side);
      // The same operations and bases come from rows that draw the same.
      const old=reuse?.columns.get(index),kept=sameItems(column?.operations,old?.operations)&&sameItems(column?.bases,old?.bases)&&sameItems(fences,reuse?.fences.get(index));
      this.signatures.set(index,kept&&reuse?.signature(index)||JSON.stringify([column,column?.bases.map(t=>this.tops.get(t.id)),fences]));
    }
  }
  fenceOperations(index:number,cut:number,water:number,full:boolean):FenceOperation[]{
    return (this.fences.get(index)??[]).filter(({target:{position}})=>position.z<=cut&&(!full||position.z>=water));
  }
  /** Opaque city voxels only; transparent land voxels keep their ground chip. */
  contains(p:Position):boolean{return this.occupied.has(key(p));}
  signature(index:number):string|undefined{return this.signatures.get(index);}
  changedColumns(previous:CityRenderPlan):number[]{return [...new Set([...this.columnIndices,...previous.columnIndices])].filter(i=>this.signature(i)!==previous.signature(i));}
  private face(position:Position):Point[]{const q=this.space.project(position);return diamond.map(p=>({x:q.x+p.x,y:q.y+p.y}));}
  operations(index:number,cut:number,water:number,full:boolean):CityOperation[]{
    const column=this.columns.get(index);if(!column)return [];
    const halfOps:CityOperation[]=[];
    for(const target of column.bases)if(this.halves.has(target.id)&&target.position.z<=cut&&(!full||target.position.z>=water)){
      // Half-tile buildings stand on the spring chip in every season, as in ExAV.
      if(full)for(const shape of groundChip('spring',this.night,this.space.project(target.position)))halfOps.push({target,...shape});
      else halfOps.push({target,points:this.face(target.position),color:'#925e2a'});
      halfOps.push(...column.operations.filter(op=>op.target.id===target.id&&'layer' in op&&(full||op.halfHeight!==undefined&&op.halfHeight<cut-target.position.z)));
    }

    const normal=(id:string)=>full||cut>=this.tops.get(id)!;
    // Construction ignores heightCutDiff; it draws every traversed voxel.
    const built=new Set(column.bases.map(t=>t.id));
    const result=column.operations.filter(op=>!this.halves.has(op.target.id)&&(!built.has(op.target.id)||normal(op.target.id))&&op.target.position.z<=cut&&(!full||op.target.position.z>=water));
    for(const target of column.bases)if(!this.halves.has(target.id)&&!normal(target.id)&&target.position.z<=cut){
      result.push({target,points:this.face(target.position),color:this.colors.get(target.id)!});
    }
    return [...halfOps,...result].sort((a,b)=>a.target.position.z-b.target.position.z);
  }
}
