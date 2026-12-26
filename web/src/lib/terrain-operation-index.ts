import type {TerrainOperation,TerrainScene} from './terrain-renderer.ts';

type Bounds={left:number;top:number;right:number;bottom:number};
const overlaps=(a:Bounds,b:Bounds)=>a.left<=b.right&&a.right>=b.left&&a.top<=b.bottom&&a.bottom>=b.top;
const size=64,stride=2**26;
/** Numeric bucket names: joining strings dominated index builds and queries. */
const bucketKey=(x:number,y:number)=>(y+stride/2)*stride+x+stride/2;

/** Shared by retained terrain and animated damage replay. Local publications
 * change only their columns; spatial queries preserve exact source paint order.
 * Operations are in column order. A large map's index fills each bucket when a
 * query first needs it: a zoomed-out raster holds some 300,000 operations, and
 * moving trains ask for very few of them. */
export class TerrainOperationIndex {
 readonly cars=new Map<string,TerrainOperation>();
 private buckets=new Map<number,Set<TerrainOperation>>();
 private lazy:boolean;
 constructor(private scene:TerrainScene,public operations:readonly TerrainOperation[]) {
  this.lazy=scene.boundedCells;
  for(const op of operations) {
   if(op.target.kind==='train')this.cars.set(op.target.carId,op);
   if(!this.lazy)this.add(op);
  }
 }
 private *keys(b:Bounds) {
  for(let y=Math.floor(b.top/size);y<=Math.floor(b.bottom/size);y++)for(let x=Math.floor(b.left/size);x<=Math.floor(b.right/size);x++)yield bucketKey(x,y);
 }
 private add(op:TerrainOperation) {
  for(const key of this.keys(this.scene.boundsFor(op))) {
   let bucket=this.buckets.get(key);
   // A bucket nothing has asked for yet will find this operation itself.
   if(!bucket){if(this.lazy)continue;this.buckets.set(key,bucket=new Set());}
   bucket.add(op);
  }
 }
 private bucket(x:number,y:number):ReadonlySet<TerrainOperation>|undefined {
  const key=bucketKey(x,y),known=this.buckets.get(key);
  if(known||!this.lazy)return known;
  const bucket=new Set<TerrainOperation>(),box={left:x*size,top:y*size,right:(x+1)*size,bottom:(y+1)*size};
  for(const [first,end] of this.scene.viewportCells({x:0,y:0,zoom:1},[box])!.ranges())
   for(let i=this.lower(first);i<this.operations.length;i++) {
    const op=this.operations[i];
    if(this.scene.columnIndex(op)>=end)break;
    // The same half-open edges as keys(), or removal would miss an entry.
    const b=this.scene.boundsFor(op);
    if(b.left<box.right&&b.right>=box.left&&b.top<box.bottom&&b.bottom>=box.top)bucket.add(op);
   }
  this.buckets.set(key,bucket);
  return bucket;
 }
 /** Where a column's operations start. */
 private lower(column:number,operations=this.operations):number {
  let lo=0,hi=operations.length;
  while(lo<hi){const mid=(lo+hi)>>>1;if(this.scene.columnIndex(operations[mid])<column)lo=mid+1;else hi=mid;}
  return lo;
 }
 /** Where a column's operations start and end. */
 range(column:number):[start:number,end:number] {return [this.lower(column),this.lower(column+1)];}
 column(column:number):readonly TerrainOperation[] {return this.operations.slice(...this.range(column));}
 position(op:TerrainOperation):number {return this.operations.indexOf(op,this.lower(this.scene.columnIndex(op)));}
 /** The operations touching a box, in source paint order. */
 query(bounds:Bounds):TerrainOperation[] {
  const found=new Set<TerrainOperation>();
  for(let y=Math.floor(bounds.top/size);y<=Math.floor(bounds.bottom/size);y++)for(let x=Math.floor(bounds.left/size);x<=Math.floor(bounds.right/size);x++)
   for(const op of this.bucket(x,y)??[])if(overlaps(this.scene.boundsFor(op),bounds))found.add(op);
  const starts=new Map<number,number>(),ranked:{op:TerrainOperation;rank:number}[]=[];
  for(const op of found) {
   const column=this.scene.columnIndex(op);let start=starts.get(column);
   if(start===undefined)starts.set(column,start=this.lower(column));
   ranked.push({op,rank:this.operations.indexOf(op,start)});
  }
  return ranked.sort((a,b)=>a.rank-b.rank).map(r=>r.op);
 }
 replace(scene:TerrainScene,changed:ReadonlyMap<number,readonly TerrainOperation[]>) {
  if(!changed.size){this.scene=scene;return;}
  const operations=[...this.operations];
  // Descending replacements keep earlier source ranges stable. Copy the array
  // once so the previous scene's immutable operations remain available to picks.
  for(const [column,next] of [...changed].sort(([a],[b])=>b-a)) {
   const start=this.lower(column,operations),end=this.lower(column+1,operations);
   for(const op of operations.splice(start,end-start,...next)) {
    if(op.target.kind==='train')this.cars.delete(op.target.carId);
    for(const key of this.keys(this.scene.boundsFor(op)))this.buckets.get(key)?.delete(op);
   }
  }
  this.scene=scene;this.operations=operations;
  // Remove all old car entries before adding any: a car may move between two
  // changed columns, whose numeric order is unrelated to its travel direction.
  for(const next of changed.values())for(const op of next) {
   if(op.target.kind==='train')this.cars.set(op.target.carId,op);
   this.add(op);
  }
 }
}
