import type { Position } from '../generated/contracts.ts';
import type { Layer, Recipe, RenderCatalog, View } from './content-recipes.ts';
import type { TerrainOperation, TerrainScene } from './terrain-renderer.ts';
import type { Point } from './map-geometry.ts';
import { compareTrainLayers, movingCarLayerAt, movingCarLayer, movingCarPath, movingCarReach, edgeCover, type MovingCar, type MovingCarPath } from './train-motion.ts';
import type {TerrainOperationIndex} from './terrain-operation-index.ts';
import { roadDrawOrder } from './road-art.ts';

type Bounds={left:number;top:number;right:number;bottom:number};
const overlaps=(a:Bounds,b:Bounds)=>a.left<=b.right&&a.right>=b.left&&a.top<=b.bottom&&a.bottom>=b.top;
const union=(a:Bounds,b:Bounds):Bounds=>({left:Math.min(a.left,b.left),top:Math.min(a.top,b.top),right:Math.max(a.right,b.right),bottom:Math.max(a.bottom,b.bottom)});
/** Replaying a box costs about its area plus a rim: sprites are some 32x24 px,
 * so those that only touch the edge are painted whole. */
const replayCost=(b:Bounds)=>(b.right-b.left+32)*(b.bottom-b.top+24);
/** Adds a damage box, joining it with overlapping ones only where one replay is
 * cheaper than two. Joining every overlap would chain a long train, or trains
 * passing each other, into one rectangle that is mostly untouched scenery.
 * Boxes left overlapping each replay the whole scene inside them. */
export function addDamage(damage:Bounds[],box:Bounds) {
  for(;;) {
    let best=-1,saved=0,joined=box;
    for(let i=0;i<damage.length;i++) {
      if(!overlaps(damage[i],box))continue;
      const all=union(damage[i],box),gain=replayCost(damage[i])+replayCost(box)-replayCost(all);
      if(gain>=saved){best=i;saved=gain;joined=all;}
    }
    if(best<0){damage.push(box);return;}
    damage.splice(best,1);box=joined;
  }
}
/** Scratch and mask canvases exchange many small sprites per replay. Chrome picks
 * GPU or CPU backing by size, and each copy between the two kinds synchronizes
 * them, so keep all of them, like the cached sprite crops, on the CPU. Only the
 * finished box then goes to the map canvas. */
type Surface=[canvas:OffscreenCanvas,paint:OffscreenCanvasRenderingContext2D];
function workSurface(old:Surface|undefined,width:number,height:number):Surface {
  const canvas=old?.[0]??new OffscreenCanvas(width,height),paint=old?.[1]??canvas.getContext('2d',{willReadFrequently:true})!;
  if(canvas.width<width)canvas.width=width;
  // One crowded frame must not make every later copy of the surface large.
  if(canvas.height<height||canvas.height>1024&&canvas.height>4*height)canvas.height=height;
  paint.setTransform(1,0,0,1,0,0);paint.clearRect(0,0,width,height);
  return [canvas,paint];
}
const isPlatform=(op:TerrainOperation)=>op.target.kind==='railway'&&op.target.component==='platform';
/** Crossing gates, electric poles and pole-built station roofs draw a back and
 * a front frame around the car in their own voxel. */
const isAccessory=(op:TerrainOperation)=>op.target.kind==='railway'&&op.target.component==='accessory';
/** Replays damaged sprite regions in source order. The retained terrain raster
 * remains unchanged. A spatial index bounds work to overlapping operations;
 * completed paint and alpha picks share these exact fractional operations. */
export class TrainCompositor {
  private source?:readonly TerrainOperation[];
  private scene?:TerrainScene;
  private spatial?:TerrainOperationIndex;
  private buckets=new Map<string,Set<TerrainOperation>>();
  private order=new Map<TerrainOperation,number>();
  private cars=new Map<string,TerrainOperation>();
  private dynamic:TerrainOperation[]=[];
  /** Every moving car: its raster sprite is left out of each replay. */
  private hidden=new Set<string>();
  private centerX=0;
  private width=0;
  private scratch?:Surface;
  private maskedImage?:Surface;
  private carMasks:Surface[]=[];
  private catalog?:RenderCatalog;
  private recipes=new Map<string,Recipe>();
  private positions=new Map<string,Position>();
  /** Moving cars outside the view, posed only if something asks where they are. */
  private culled=new Map<string,{recipe:Recipe;car:MovingCar}>();
  private paths=new Map<string,MovingCarPath>();
  private routes=new Map<string,MovingCar>();
  /** What lies past the edge of the map, for each car that crosses it. */
  private edges=new Map<TerrainOperation,TerrainOperation>();
  private keys(b:Bounds) {const keys:string[]=[];for(let y=Math.floor(b.top/64);y<=Math.floor(b.bottom/64);y++)for(let x=Math.floor(b.left/64);x<=Math.floor(b.right/64);x++)keys.push(`${x},${y}`);return keys;}
  private query(b:Bounds) {if(this.spatial)return this.spatial.query(b);const result=new Set<TerrainOperation>();for(const key of this.keys(b))for(const op of this.buckets.get(key)??[])if(overlaps(this.scene!.boundsFor(op),b))result.add(op);return [...result];}
  private setSource(scene:TerrainScene,source:readonly TerrainOperation[],width:number,centerX:number,spatial?:TerrainOperationIndex) {
    if(spatial) {
      if(!this.spatial){this.buckets.clear();this.order.clear();}
      this.spatial=spatial;this.scene=scene;this.source=source;this.width=width;this.centerX=centerX;this.cars=spatial.cars;
      return;
    }
    if(this.spatial){this.spatial=undefined;this.source=undefined;this.cars=new Map();}
    if(this.scene===scene&&this.source===source)return;
    this.scene=scene;this.width=width;this.centerX=centerX;
    // Most operations retain their identity after a train move. Keep their
    // spatial entries instead of rebuilding the entire zoomed-out terrain index.
    const present=new Set(source),previous=new Set(this.source);
    for(const op of previous)if(!present.has(op))for(const key of this.keys(scene.boundsFor(op))) {
      const bucket=this.buckets.get(key);bucket?.delete(op);if(!bucket?.size)this.buckets.delete(key);
    }
    this.source=source;this.order.clear();this.cars.clear();
    source.forEach((op,index)=>{
      this.order.set(op,index);
      if(op.target.kind==='train')this.cars.set(op.target.carId,op);
      if(!previous.has(op))for(const key of this.keys(scene.boundsFor(op))){const bucket=this.buckets.get(key)??new Set<TerrainOperation>();bucket.add(op);this.buckets.set(key,bucket);}
    });
  }
  private rank(op:TerrainOperation):number {
    let p=op.target.position;
    if(this.isMoving(op)&&'layer' in op) {
      const car=op.target.kind==='train'?this.routes.get(op.target.carId):undefined;
      p={x:Math.round(op.layer.position[0]+this.centerX),y:Math.round(op.layer.position[1]),
        z:car?(car.progress<.5?car.from:car.to).position.z:p.z};
    }
    const x=p.x-this.centerX,column=(p.y-x)*this.width+Math.floor((x+p.y)/2);
    let pass=0;
    if(op.target.kind==='train')pass=30;
    else if(op.target.kind==='railway'&&op.target.component==='road')pass=roadDrawOrder;
    else if(op.target.kind==='railway')pass=op.target.component==='speedLimit'?60:op.target.component==='accessory'?((('layer' in op?op.layer.frame.stage:20)??20)>=30?50:10):((('layer' in op?op.layer.frame.stage:20)??20)>=30?40:20);
    else if(op.target.kind==='fence')pass=op.target.side<2?5:70;
    return column*100000+p.z*100+pass;
  }
  private compose(ops:TerrainOperation[],dynamic:TerrainOperation[]) {
    const staticOps=ops.filter(op=>op.target.kind!=='train'||!this.hidden.has(op.target.carId));
    // The shared index already answers in source order.
    if(!this.spatial)staticOps.sort((a,b)=>this.order.get(a)!-this.order.get(b)!);
    // A fractional car overlaps sprites from multiple track cells. It keeps its
    // own depth slot; tunnel and platform foregrounds that precede that slot are
    // cut out of the car instead. Moving the car ahead of them would also move it
    // ahead of unrelated neighbors, such as station buildings beside the track.
    const ranks=staticOps.map(op=>this.rank(op));
    for(const op of dynamic){
      const rank=this.rank(op);let i=0;while(i<ranks.length&&ranks[i]<=rank)i++;
      staticOps.splice(i,0,op);ranks.splice(i,0,rank);
    }
    return staticOps;
  }
  private isBed(op:TerrainOperation) {
    if(op.tunnel)return op.tunnel==='portal'&&'layer' in op&&(op.layer.frame.stage??20)<30;
    return op.target.kind==='terrain'&&op.target.surface==='ground'||
      op.target.kind==='railway'&&op.target.component==='rail'&&'layer' in op&&(op.layer.frame.stage??20)<30;
  }
  private isMoving(op:TerrainOperation) {return op.target.kind==='train'&&this.hidden.has(op.target.carId);}
  private tunnelCovers(op:TerrainOperation,car:TerrainOperation) {
    return !!op.tunnel&&op.target.position.z===car.target.position.z&&
      (op.tunnel==='interior'||'layer' in op&&(op.layer.frame.stage??20)>=30);
  }
  private platformPass(op:TerrainOperation,car:TerrainOperation) {
    if(!isPlatform(op)||!('layer' in op)||car.target.kind!=='train')return;
    const {from,to}=this.routes.get(car.target.carId)!;
    const a=from.position,b=to.position,p=op.target.position;
    const sameLevel=p.z===a.z&&p.z===b.z;
    const alongX=a.y===b.y&&a.x!==b.x,alongY=a.x===b.x&&a.y!==b.y;
    if(op.widePlatformAxis) {
      // A wide center lies between two parallel lanes. Its walls and roof
      // stay in front of the far lane and behind the near lane.
      if(sameLevel&&alongX&&op.widePlatformAxis==='x'&&Math.abs(p.y-a.y)===1)return p.y>a.y?'foreground':'background';
      if(sameLevel&&alongY&&op.widePlatformAxis==='y'&&Math.abs(p.x-a.x)===1)return p.x<a.x?'foreground':'background';
      return;
    }
    const atEndpoint=(end:Position)=>p.x===end.x&&p.y===end.y&&p.z===end.z;
    // Include adjoining sprites along a straight platform run. Its end
    // sprites can still overlap the car after its center has left the yard.
    const alongTrack=sameLevel&&(alongX&&p.y===a.y||alongY&&p.x===a.x);
    if(alongTrack||atEndpoint(a)||atEndpoint(b))return (op.layer.frame.stage??20)>=30?'foreground':'background';
  }
  /** Cells beside a straight run on its far side (lower y-x) are behind the
   * whole car. Its rounded depth slot can still precede a same-row neighbor,
   * e.g. a station building, while the car spans two track cells. */
  private behindTrack(op:TerrainOperation,car:TerrainOperation) {
    if(car.target.kind!=='train'||this.isMoving(op))return false;
    const {from,to}=this.routes.get(car.target.carId)!;
    const a=from.position,b=to.position,p=op.target.position;
    const near=(v:number,s:number,t:number)=>v>=Math.min(s,t)-1&&v<=Math.max(s,t)+1;
    if(a.y===b.y&&a.x!==b.x)return p.y<a.y&&near(p.x,a.x,b.x);
    if(a.x===b.x&&a.y!==b.y)return p.x>a.x&&near(p.y,a.y,b.y);
    return false;
  }
  /** Cells beside a straight run on its near side (higher y-x) are in front of
   * the whole car, apart from ground/beds and lower structures below the track
   * plane. Its rounded depth slot can otherwise follow a same-row neighbor,
   * e.g. a station building along x-1 while the car spans y..y+1. */
  private inFrontOfTrack(op:TerrainOperation,car:TerrainOperation) {
    if(car.target.kind!=='train'||this.isMoving(op))return false;
    const route=this.routes.get(car.target.carId)!;
    const a=route.from.position,b=route.to.position,p=op.target.position;
    const near=(v:number,s:number,t:number)=>v>=Math.min(s,t)-1&&v<=Math.max(s,t)+1;
    const ahead=a.y===b.y&&a.x!==b.x?p.y>a.y&&near(p.x,a.x,b.x):
      a.x===b.x&&a.y!==b.y?p.x<a.x&&near(p.y,a.y,b.y):false;
    if(!ahead)return false;
    const pose=route.from.slope?route.from:route.to,slope=pose.slope;
    const base=slope?pose.position.z-Math.floor(slope.level/2):route.from.position.z;
    if(this.isBed(op)&&p.z<=base+(slope?1:0))return false;
    if(this.belowTrack(op,route,base))return false;
    if(!('layer' in op))return p.z>base||p.z===base&&op.target.kind==='terrain'&&op.target.surface==='mountain';
    if(op.target.kind==='terrain'&&p.z<=base&&['ground','water','underground','creek'].includes(op.target.surface))return false;
    if(op.target.kind==='railway'&&p.z<=base&&(
      op.target.component==='road'&&op.layer.position[2]+(op.layer.frame.anchor?.[1]??0)/16<=base||
      op.target.component==='platform'&&op.layer.recipeId==='system:yard'))return false;
    return true;
  }
  private foregroundCovers(op:TerrainOperation,car:TerrainOperation) {
    return this.tunnelCovers(op,car)||this.platformPass(op,car)==='foreground'||
      this.tracksidePass(op,car)==='foreground'||this.inFrontOfTrack(op,car);
  }
  private tracksidePass(op:TerrainOperation,car:TerrainOperation) {
    const road=op.target.kind==='railway'&&op.target.component==='road';
    if(car.target.kind!=='train'||op.target.kind!=='fence'&&!road&&!isAccessory(op))return;
    const route=this.routes.get(car.target.carId);
    const p=op.target.position;
    if(!route||![route.from.position,route.to.position].some(q=>q.x===p.x&&q.y===p.y&&q.z===p.z))return;
    if(road)return 'background';
    if(op.target.kind==='fence')
      return op.target.side<2?'background':'foreground';
    if('layer' in op)return (op.layer.frame.stage??20)>=30?'foreground':'background';
  }
  /** Viaducts, causeways and piers under a raised track fill at most their own
   * voxel, so they end at the plane that carries the car and never hide it.
   * Taller artwork anchored at a lower level can, and keeps its source order. */
  private belowTrack(op:TerrainOperation,route:MovingCar,base:number) {
    if(!('layer' in op)||op.target.kind==='train'||!op.layer.frame.anchor)return false;
    const [x,y,z]=op.layer.position,top=z+op.layer.frame.anchor[1]/16;
    // Beside a ramp, the flat end of the step still carries the car higher.
    return z<base&&top<=base||[route.from,route.to].some(({slope,position:p})=>!slope&&
      p.x===x+this.centerX&&p.y===y&&z<p.z&&top<=p.z);
  }
  private maskedBy(op:TerrainOperation,car:TerrainOperation) {
    if(!this.isMoving(car)||car.target.kind!=='train')return false;
    if(this.isMoving(op)&&'layer' in op&&'layer' in car)return compareTrainLayers(op.layer,car.layer)<0;
    const pass=this.tracksidePass(op,car);
    if(this.platformPass(op,car)==='background'||pass==='background')return true;
    if(pass==='foreground')return false;
    if(this.behindTrack(op,car))return true;
    const route=this.routes.get(car.target.carId)!;
    const pose=route.from.slope?route.from:route.to,slope=pose.slope;
    const base=slope?pose.position.z-Math.floor(slope.level/2):route.from.position.z;
    if(this.belowTrack(op,route,base))return true;
    if(slope&&op.target.kind==='railway'&&op.target.component==='support'&&'layer' in op&&
      op.layer.recipeId.startsWith('system:pattern/slope-support-')&&op.target.position.z===base) {
      // The supporting half of this ramp is below its train, including the
      // overhang beyond a rounded column. Underground walls stay foregrounds.
      const [dx,dy]=[[0,-1],[1,0],[0,1],[-1,0]][slope.climb/2];
      for(const level of [2,3])if(op.target.position.x===pose.position.x+(level-slope.level)*dx&&
        op.target.position.y===pose.position.y+(level-slope.level)*dy)return true;
    }
    // Both storage levels of a ramp form one bed under the whole car.
    return this.isBed(op)&&op.target.position.z>=base&&op.target.position.z<=base+(slope?1:0);
  }
  /** Paints on a work surface, whose own scale is always 1. */
  private paintSource(ctx:CanvasRenderingContext2D,view:View,width:number,height:number,ops:readonly TerrainOperation[]) {
    this.scene!.paintOperations(ctx,view,width,height,ops,undefined,1);
  }
  /** Keep source terrain/structure order, while roadbeds stay below whole cars
   * and overlapping cars use continuous depth instead of rounded voxel slots.
   * Pixel masks leave the surrounding terrain and structural foregrounds intact. */
  paintOperations(ctx:CanvasRenderingContext2D,view:View,width:number,height:number,ops:readonly TerrainOperation[]) {
    // Flat roadbeds are below whole moving cars, irrespective of their voxel
    // traversal slots. Paint them once, then the cars in continuous depth order.
    // Structural foregrounds and mixed elevations keep the general mask path.
    const moving=ops.filter(op=>this.isMoving(op));
    const level=moving[0]?.target.position.z;
    const tunnels=ops.filter(op=>op.tunnel);
    if(moving.length&&moving.every(car=>'layer' in car&&car.layer.position[2]===level&&!this.edges.has(car))&&ops.every(op=>this.isMoving(op)||(this.isBed(op)||op.tunnel)&&op.target.position.z===level)) {
      this.paintSource(ctx,view,width,height,ops.filter(op=>!this.isMoving(op)));
      moving.sort((a,b)=>'layer' in a&&'layer' in b?compareTrainLayers(a.layer,b.layer):0);
      const blockers=tunnels.filter(op=>this.tunnelCovers(op,moving[0]));
      if(!blockers.length)this.paintSource(ctx,view,width,height,moving);
      else {
        // Paint the bed once, then clip the complete consist once. Repeating
        // tunnel masks for every ground tile floods the canvas command queue.
        const bounds=moving.map(car=>this.scene!.boundsFor(car)).reduce(union);
        const left=Math.max(0,Math.floor(view.x+bounds.left*view.zoom)-1),top=Math.max(0,Math.floor(view.y+bounds.top*view.zoom)-1);
        const w=Math.min(width,Math.ceil(view.x+bounds.right*view.zoom)+1)-left,h=Math.min(height,Math.ceil(view.y+bounds.bottom*view.zoom)+1)-top;
        if(w>0&&h>0) {
          const [mask,ink]=this.carMasks[0]=workSurface(this.carMasks[0],w,h);
          const local={...view,x:view.x-left,y:view.y-top};
          this.paintSource(ink as unknown as CanvasRenderingContext2D,local,w,h,moving);
          ink.globalCompositeOperation='destination-out';
          this.paintSource(ink as unknown as CanvasRenderingContext2D,local,w,h,blockers);
          ink.globalCompositeOperation='source-over';ctx.drawImage(mask,0,0,w,h,left,top,w,h);
        }
      }
      return;
    }
    // General foregrounds keep source order. Clip each car in its own small
    // surface once per replay, then reuse that mask for every overlapping bed.
    const masks=new Map<TerrainOperation,{image:OffscreenCanvas;left:number;top:number;width:number;height:number}|undefined>();
    const staticOps=ops.filter(op=>!this.isMoving(op));
    const blockers=new Map(moving.map(car=>{
      const edge=this.edges.get(car);
      return [car,[...edge?[edge]:[],...staticOps.filter(op=>overlaps(this.scene!.boundsFor(op),this.scene!.boundsFor(car))&&this.foregroundCovers(op,car))]];
    }));
    let maskCount=0;
    const clip=(car:TerrainOperation,covers:readonly TerrainOperation[])=>{
      const b=this.scene!.boundsFor(car),left=Math.max(0,Math.floor(view.x+b.left*view.zoom)-1),top=Math.max(0,Math.floor(view.y+b.top*view.zoom)-1);
      const w=Math.min(width,Math.ceil(view.x+b.right*view.zoom)+1)-left,h=Math.min(height,Math.ceil(view.y+b.bottom*view.zoom)+1)-top;
      if(w<=0||h<=0)return;
      const [image,ink]=this.carMasks[maskCount]=workSurface(this.carMasks[maskCount],w,h);maskCount++;
      const local={...view,x:view.x-left,y:view.y-top};
      this.paintSource(ink as unknown as CanvasRenderingContext2D,local,w,h,[car]);
      ink.globalCompositeOperation='destination-out';
      this.paintSource(ink as unknown as CanvasRenderingContext2D,local,w,h,covers);
      ink.globalCompositeOperation='source-over';
      return {image,left,top,width:w,height:h};
    };
    const maskFor=(car:TerrainOperation)=>{
      if(!masks.has(car))masks.set(car,clip(car,blockers.get(car)!));
      return masks.get(car);
    };
    const cars:TerrainOperation[]=[],painted=new Set<TerrainOperation>(this.edges.values());
    for(const op of ops) {
      // Foregrounds already painted below this car's slot stay visible.
      const covers=this.isMoving(op)?blockers.get(op)!.filter(o=>painted.has(o)):[];
      const sprite=covers.length?clip(op,covers):undefined;
      painted.add(op);
      const covered=cars.filter(car=>overlaps(this.scene!.boundsFor(car),this.scene!.boundsFor(op))&&this.maskedBy(op,car));
      if(covered.length) {
        const b=this.scene!.boundsFor(op),left=Math.max(0,Math.floor(view.x+b.left*view.zoom)-1),top=Math.max(0,Math.floor(view.y+b.top*view.zoom)-1);
        const w=Math.min(width,Math.ceil(view.x+b.right*view.zoom)+1)-left,h=Math.min(height,Math.ceil(view.y+b.bottom*view.zoom)+1)-top;
        if(w<=0||h<=0)continue;
        const local={...view,x:view.x-left,y:view.y-top};
        const [image,paint]=this.maskedImage=workSurface(this.maskedImage,w,h);
        if(!covers.length)this.paintSource(paint as unknown as CanvasRenderingContext2D,local,w,h,[op]);
        else if(sprite)paint.drawImage(sprite.image,0,0,sprite.width,sprite.height,sprite.left-left,sprite.top-top,sprite.width,sprite.height);
        paint.globalCompositeOperation='destination-out';
        for(const car of covered) {
          if(!blockers.get(car)?.length){this.paintSource(paint as unknown as CanvasRenderingContext2D,local,w,h,[car]);continue;}
          const mask=maskFor(car);
          if(mask)paint.drawImage(mask.image,0,0,mask.width,mask.height,mask.left-left,mask.top-top,mask.width,mask.height);
        }
        paint.globalCompositeOperation='source-over';ctx.drawImage(image,0,0,w,h,left,top,w,h);
      }else if(!covers.length)this.paintSource(ctx,view,width,height,[op]);
      else if(sprite)ctx.drawImage(sprite.image,0,0,sprite.width,sprite.height,sprite.left,sprite.top,sprite.width,sprite.height);
      if(this.isMoving(op))cars.push(op);
    }
  }
  /** Places the moving cars and returns the areas they and their raster sprites cover. */
  private pose(view:View,width:number,height:number,scene:TerrainScene,source:readonly TerrainOperation[],catalog:RenderCatalog,cars:readonly MovingCar[],mapWidth:number,centerX:number,index?:TerrainOperationIndex):Bounds[] {
    this.setSource(scene,source,mapWidth,centerX,index);this.dynamic=[];this.hidden.clear();this.positions.clear();this.routes.clear();this.edges.clear();
    if(this.catalog!==catalog){this.catalog=catalog;this.recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));}
    this.culled.clear();
    const damage:Bounds[]=[],paths=new Map<string,MovingCarPath>();
    // A two-pixel margin covers nearest-neighbor rasterization at all scales.
    const pad=2/view.zoom;
    const outside=(b:Bounds)=>view.x+(b.right+pad)*view.zoom<0||view.y+(b.bottom+pad)*view.zoom<0||
      view.x+(b.left-pad)*view.zoom>width||view.y+(b.top-pad)*view.zoom>height;
    for(const car of cars) {
      const original=this.cars.get(car.carId);if(original&&!('layer' in original))continue;
      const definition=car.definition,recipe=this.recipes.get(original?original.layer.recipeId:definition?.recipeId??'');if(!recipe)continue;
      const reach=movingCarReach(recipe,car,centerX),before=original?scene.boundsFor(original):undefined;
      // The scene no longer holds a car that has left. It shows if the track under it does,
      // which a height cut or the ground above can hide.
      const track=(car.edge==='entering'?car.to:car.from).position;
      if(!original&&!outside(reach)&&!this.query(reach).some(({target:t})=>t.kind==='railway'&&t.component==='rail'&&
        t.position.x===track.x&&t.position.y===track.y&&t.position.z===track.z))continue;
      this.hidden.add(car.carId);
      if(outside(before?union(before,reach):reach)){this.culled.set(car.carId,{recipe,car});continue;}
      // Steps are immutable, so the same poses are the same travel.
      let path=this.paths.get(car.carId);
      if(!path||path.from!==car.from||path.to!==car.to||path.recipe!==recipe||path.centerX!==centerX)path=movingCarPath(recipe,car,centerX);
      paths.set(car.carId,path);
      const layer=movingCarLayerAt(path,car.progress);
      const target=original?.target??{kind:'train' as const,id:car.trainId,carId:car.carId,position:track,definition:definition!},op={target,layer};
      if(car.edge)this.edges.set(op,{target,points:edgeCover(car,centerX),color:'#000000'});
      this.dynamic.push(op);this.routes.set(car.carId,car);
      this.positions.set(car.carId,this.locate(layer));
      const now=scene.boundsFor(op),b=before?union(before,now):now;if(outside(b))continue;
      addDamage(damage,{left:b.left-pad,top:b.top-pad,right:b.right+pad,bottom:b.bottom+pad});
    }
    this.paths=paths;
    return damage;
  }
  /** For a painter that draws the scene without the moving cars and then each car
   * in this order, except where one of its covers has a pixel. Gives the same
   * picture as paintOperations. */
  layers(view:View,width:number,height:number,scene:TerrainScene,source:readonly TerrainOperation[],catalog:RenderCatalog,cars:readonly MovingCar[],mapWidth:number,centerX:number,index:TerrainOperationIndex) {
    this.pose(view,width,height,scene,source,catalog,cars,mapWidth,centerX,index);
    let operations=0;
    const seen=(b:Bounds)=>view.x+b.right*view.zoom>=0&&view.y+b.bottom*view.zoom>=0&&view.x+b.left*view.zoom<=width&&view.y+b.top*view.zoom<=height;
    const layers=this.dynamic.filter(op=>seen(scene.boundsFor(op)))
      .sort((a,b)=>'layer' in a&&'layer' in b?compareTrainLayers(a.layer,b.layer):0)
      .map(op=>{
        const ops=this.compose(this.query(scene.boundsFor(op)),[op]),slot=ops.indexOf(op);operations+=ops.length;
        const covers=ops.filter((o,i)=>i!==slot&&(i>slot&&!this.maskedBy(o,op)||this.foregroundCovers(o,op))),edge=this.edges.get(op);
        return {op,covers:edge?[...covers,edge]:covers};
      });
    return {layers,hidden:this.hidden as ReadonlySet<string>,operations};
  }
  draw(ctx:CanvasRenderingContext2D,view:View,width:number,height:number,scene:TerrainScene,source:readonly TerrainOperation[],catalog:RenderCatalog,cars:MovingCar[],mapWidth:number,centerX:number,raster?:{view:View;width:number;height:number;index?:TerrainOperationIndex}) {
    const damage=this.pose(view,width,height,scene,source,catalog,cars,mapWidth,centerX,raster?.index);
    let operations=0;
    const density=ctx.getTransform().a;
    const rasterRegion=raster??{view:{x:view.x*density,y:view.y*density,zoom:view.zoom*density},width:Math.ceil(width*density),height:Math.ceil(height*density)};
    // Render a halo around the copied rectangle. Clipping a stroked terrain
    // polygon at the damage edge can otherwise change antialias coverage.
    const halo=2,v=rasterRegion.view,boxes:{left:number;top:number;w:number;h:number;x:number;y:number}[]=[];
    // Lay all boxes out side by side on one surface. Copying from a CPU surface
    // to the map canvas uploads the whole surface each time it was drawn on.
    let sheet=1024,x=0,y=0,row=0;
    for(const box of damage) {
      const left=Math.max(0,Math.floor(v.x+box.left*v.zoom)),top=Math.max(0,Math.floor(v.y+box.top*v.zoom));
      const w=Math.min(rasterRegion.width,Math.ceil(v.x+box.right*v.zoom))-left,h=Math.min(rasterRegion.height,Math.ceil(v.y+box.bottom*v.zoom))-top;
      if(w<=0||h<=0)continue;
      if(x+w+2*halo>sheet){x=0;y+=row;row=0;}
      boxes.push({left,top,w,h,x,y});
      x+=w+2*halo;row=Math.max(row,h+2*halo);sheet=Math.max(sheet,w+2*halo);
    }
    if(boxes.length) {
      const [scratch,paint]=this.scratch=workSurface(this.scratch,sheet,y+row);
      for(const {left,top,w,h,x,y} of boxes) {
        const region={left:(left-halo-v.x)/v.zoom,top:(top-halo-v.y)/v.zoom,right:(left+w+halo-v.x)/v.zoom,bottom:(top+h+halo-v.y)/v.zoom};
        const ops=this.compose(this.query(region),this.dynamic.filter(o=>overlaps(scene.boundsFor(o),region)));operations+=ops.length;
        const right=x+w+2*halo,bottom=y+h+2*halo;
        paint.save();paint.beginPath();paint.rect(x,y,w+2*halo,h+2*halo);paint.clip();
        paint.fillStyle=scene.backgroundColor;paint.fillRect(x,y,w+2*halo,h+2*halo);
        this.paintOperations(paint as unknown as CanvasRenderingContext2D,{x:v.x-left+halo+x,y:v.y-top+halo+y,zoom:v.zoom},right,bottom,ops);
        paint.restore();
      }
      // Preserve the retained raster's scale and phase while the camera moves.
      const scale=view.zoom/v.zoom;ctx.imageSmoothingEnabled=false;
      for(const {left,top,w,h,x,y} of boxes)
        ctx.drawImage(scratch,x+halo,y+halo,w,h,view.x+(left-v.x)*scale,view.y+(top-v.y)*scale,w*scale,h*scale);
    }
    return {cars:this.hidden.size,operations};
  }
  private locate({position:[x,y,z]}:Layer):Position {return {x:x+this.centerX,y,z};}
  position(carId:string) {
    const away=this.culled.get(carId);
    if(away&&!this.positions.has(carId))this.positions.set(carId,this.locate(movingCarLayer(away.recipe,away.car,this.centerX)));
    return this.positions.get(carId);
  }
  pick(point:Point,view:View) {
    if(!this.scene)return;
    const x=(point.x-view.x)/view.zoom,y=(point.y-view.y)/view.zoom,box={left:x,top:y,right:x,bottom:y};
    const ops=this.compose(this.query(box),this.dynamic.filter(o=>overlaps(this.scene!.boundsFor(o),box)));
    const hits=new Map<TerrainOperation,ReturnType<TerrainScene['pickOperations']>>();
    const hit=(op:TerrainOperation)=>{
      const edge=this.edges.get(op);
      if(!hits.has(op))hits.set(op,edge&&this.scene!.pickOperations(point,view,[edge])?undefined:this.scene!.pickOperations(point,view,[op]));
      return hits.get(op);
    };
    for(let i=ops.length-1;i>=0;i--) {
      const op=ops[i];
      if(ops.some((car,j)=>j<i&&this.maskedBy(op,car)&&hit(car)&&!ops.some(o=>this.foregroundCovers(o,car)&&hit(o))))continue;
      // The painted car is cut where foregrounds below its slot cover it.
      if(this.isMoving(op)&&ops.some((o,j)=>j<i&&this.foregroundCovers(o,op)&&hit(o)))continue;
      const target=hit(op);if(target)return target;
    }
  }
}
