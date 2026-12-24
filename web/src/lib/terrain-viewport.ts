import type { View } from './content-recipes.ts';
import type { Point } from './map-geometry.ts';
import type { TerrainOperation, TerrainScene } from './terrain-renderer.ts';
import type { RailwayPickPolicy } from './railway-renderer.ts';
import {TerrainOperationIndex} from './terrain-operation-index.ts';

// Physical-pixel scales keep sprite phases reusable even with fractional DPR or
// a reduced backing resolution on large windows.
const scales=[.125,.1875,.25,.375,.5,.75,1,1.5,2,3,4,6,8,12,16];
const maximumPixels=16_777_216;
// Half a viewport on each horizontal side, a full viewport above and below.
// Refresh after using half of the margin in either direction.
const overscanX=.5,overscanY=1;
// Zoom-out reveals new terrain before paying for the full panning buffer.
const revealOverscan=.125;
// A zoomed-out buffer holds many times more cells for the same screen area. Fill
// it in two steps, so that a pan soon after a reveal already finds some margin.
// Less than the refresh margin, so that the full buffer always follows.
const partialOverscanX=.2,partialOverscanY=.4;
// While the camera moves faster than this, in viewports per second, a small image
// moves along with it. The buffer grows again once the camera slows down.
const followSpeed=.25;
// The share of a margin moved from behind the camera to ahead of it at full lead.
// The rest must still satisfy the refresh margins, except in a small image.
const smallLead=.8,bufferLead=.3;
export function terrainRasterZoom(zoom:number):number {
  return scales.reduce((best,scale)=>Math.abs(Math.log(scale/zoom))<Math.abs(Math.log(best/zoom))?scale:best);
}
type Raster={image:OffscreenCanvas;scene:TerrainScene;view:View;cameraZoom:number;width:number;height:number;operations:readonly TerrainOperation[];index:TerrainOperationIndex;drawn:number};
type Region={view:View;width:number;height:number};
type Bounds={left:number;top:number;right:number;bottom:number};
type Work=Region&{key:string;publication:number;small:boolean;scene:TerrainScene;image:OffscreenCanvas;steps:Generator<void,Raster>};
/** The part of a new image already copied from the front, and what is left to paint. */
type Kept={operations:readonly TerrainOperation[];exposed:readonly Bounds[]};

const envelope=(a:Bounds,b:Bounds):Bounds=>({left:Math.min(a.left,b.left),top:Math.min(a.top,b.top),right:Math.max(a.right,b.right),bottom:Math.max(a.bottom,b.bottom)});
// Regions this close are cheaper to repaint together than to query and clip twice.
const damageGap=8;
// A dense construction update can fit the area budget but require thousands
// of clips to rasterize changed ground. Defer that work to the sliced reveal.
const maximumPatchMasks=6144;
/** Merges overlapping or nearly adjacent raster rectangles until all are disjoint.
 * Distant damage stays separate, so its repaint cost follows the changed area. */
export function mergeDamage(regions:readonly Bounds[]):Bounds[] {
  const merged=[...regions];
  for(let again=true;again;) {
    again=false;
    for(let i=0;i<merged.length;i++)for(let j=i+1;j<merged.length;) {
      const a=merged[i],b=merged[j];
      if(a.left<=b.right+damageGap&&b.left<=a.right+damageGap&&a.top<=b.bottom+damageGap&&b.top<=a.bottom+damageGap) {
        // A grown rectangle may now reach one already passed: scan again.
        merged[i]=envelope(a,b);merged.splice(j,1);j=i+1;again=true;
      }else j++;
    }
  }
  return merged;
}

function covers(region:Region,view:View,width:number,height:number,insetX=0,insetY=0) {
  const scale=region.view.zoom/view.zoom;
  const left=region.view.x-view.x*scale,top=region.view.y-view.y*scale;
  const xInset=width*scale*insetX,yInset=height*scale*insetY;
  return left>=xInset&&top>=yInset&&left+width*scale<=region.width-xInset&&top+height*scale<=region.height-yInset;
}

function visible(b:Bounds,v:View,width:number,height:number) {
  return v.x+b.right*v.zoom>=0&&v.y+b.bottom*v.zoom>=0&&v.x+b.left*v.zoom<=width&&v.y+b.top*v.zoom<=height;
}

/** Bounded, overscanned viewport images. Camera motion presents the last completed image
 * immediately; replacement work yields between ordered build/paint batches.
 * Only a complete image and its matching pick operations are published. */
export class TerrainViewport {
  private raster?:Raster;
  private spare?:OffscreenCanvas;
  private work?:Work;
  // Order publications locally: sprite and height-cut changes can share a world revision.
  private publication=0;
  private displayed=0;
  private revealUpdate=false;
  private completedKey='';
  private updateKind='full';
  private motion={x:0,y:0,zoom:0,at:-Infinity,speedX:0,speedY:0};
  constructor(private scene:TerrainScene) {}

  setScene(scene:TerrainScene) {
    const old=this.raster,columns=old&&scene.changedColumns(old.scene);
    // A large compatible diff can be too expensive to patch, but cancelling its
    // rebuild on each publication would prevent any new pixels reaching the screen.
    if(this.work) {
      const pending=this.work.scene===old?.scene?columns:scene.changedColumns(this.work.scene);
      if(!pending){this.spare=this.work.image;this.work=undefined;}
    }
    this.scene=scene;this.publication++;
    const patched=old&&columns&&this.patch(old,scene,columns);
    this.updateKind=patched?'local':'full';
    // Also when the whole map changes, as at nightfall: show the view first.
    this.revealUpdate=!!old&&!patched;
    if(patched) {
      this.raster=patched;this.displayed=this.publication;
      scene.retainViewportOperations(patched.operations);
    }
  }

  private patch(old:Raster,scene:TerrainScene,columns:readonly number[]):Raster|undefined {
    if(columns.length>2048)return;
    if(!columns.length){old.index.replace(scene,new Map());return {...old,scene};}
    const changed=new Map<number,readonly TerrainOperation[]>();let drawn=old.drawn;
    const v=old.view;
    // Each changed column damages its own raster rectangle: old AND new bounds,
    // so lowered/removed art is cleared. Unioning every column into a single box
    // made distant changes (several trains or construction sites) repaint most
    // of the viewport, or abandon the patch for a full rebuild.
    const regions:Bounds[]=[];
    let masks=0;
    for(const i of columns){
      let left=Infinity,top=Infinity,right=-Infinity,bottom=-Infinity;
      const damage=(b:Bounds)=>{
        left=Math.min(left,b.left);top=Math.min(top,b.top);right=Math.max(right,b.right);bottom=Math.max(bottom,b.bottom);
      };
      for(const op of old.index.column(i)){
        const b=old.scene.boundsFor(op);
        if(visible(b,v,old.width,old.height)){damage(b);drawn--;}
      }
      let columnMasks=0;
      const ops=scene.columnOperations(i).filter(op=>{
        const b=scene.boundsFor(op);
        if(!visible(b,v,old.width,old.height))return op.target.kind==='train';
        columnMasks+=op.terrainMasks?.length??0;
        damage(b);drawn++;return true;
      });
      if(columnMasks&&!scene.sameMaskedGround(i,old.scene)){
        masks+=columnMasks;
        if(masks>maximumPatchMasks)return;
      }
      changed.set(i,ops);
      if(left===Infinity)continue;
      const clip={left:Math.max(0,Math.floor(v.x+left*v.zoom)-2),top:Math.max(0,Math.floor(v.y+top*v.zoom)-2),
        right:Math.min(old.width,Math.ceil(v.x+right*v.zoom)+2),bottom:Math.min(old.height,Math.ceil(v.y+bottom*v.zoom)+2)};
      if(clip.right>clip.left&&clip.bottom>clip.top)regions.push(clip);
    }
    const clips=mergeDamage(regions);
    if(clips.reduce((n,c)=>n+(c.right-c.left)*(c.bottom-c.top),0)>old.width*old.height/3)return;
    // Past all budget checks, patch pixels and index together synchronously.
    old.index.replace(scene,changed);
    const patched={...old,scene,operations:old.index.operations,drawn};
    if(!clips.length)return patched;
    const paint=old.image.getContext('2d')!;paint.setTransform(1,0,0,1,0,0);paint.imageSmoothingEnabled=false;
    // Merged regions are disjoint, so each pixel is cleared and replayed once.
    // Repaint all overlapping layers, including unchanged forests/cliffs, in source order.
    for(const clip of clips) {
      paint.save();paint.beginPath();paint.rect(clip.left,clip.top,clip.right-clip.left,clip.bottom-clip.top);paint.clip();
      paint.fillStyle=scene.backgroundColor;paint.fillRect(clip.left,clip.top,clip.right-clip.left,clip.bottom-clip.top);
      const operations=old.index.query({left:(clip.left-v.x)/v.zoom,top:(clip.top-v.y)/v.zoom,right:(clip.right-v.x)/v.zoom,bottom:(clip.bottom-v.y)/v.zoom});
      scene.paintOperations(paint as unknown as CanvasRenderingContext2D,v,old.width,old.height,operations,[clip]);paint.restore();
    }
    return patched;
  }

  private complete(work:Work,candidate:Raster) {
    const front=this.raster;
    let publication=work.publication;
    if(publication!==this.publication) {
      const columns=this.scene.changedColumns(candidate.scene);
      const latest=columns&&this.patch(candidate,this.scene,columns);
      if(latest) {
        candidate=latest;publication=this.publication;
      }else if(front&&publication<this.displayed) {
        // A local patch advanced the front during a camera rebuild. Salvage
        // its new coverage only if we can at least match the displayed scene.
        const diff=front.scene!==this.scene&&front.scene.changedColumns(candidate.scene);
        const current=diff&&this.patch(candidate,front.scene,diff);
        if(!current){this.spare=candidate.image;return;}
        candidate=current;publication=this.displayed;
      }
    }
    this.spare=front?.image;this.raster=candidate;this.displayed=publication;
    this.completedKey=work.key;this.revealUpdate=publication!==this.publication;
    candidate.scene.retainViewportOperations(candidate.operations);
  }

  /** Copies the front pixels a new image shares with it. Both have the same scale
   * and scene and lie a whole number of pixels apart, so the copy is exactly what
   * painting would give. Do this at once: the next publication patches the front. */
  private keep(image:OffscreenCanvas,view:View,width:number,height:number):Kept|undefined {
    const front=this.raster;
    if(!front||front.scene!==this.scene||front.view.zoom!==view.zoom)return;
    const dx=Math.round(view.x-front.view.x),dy=Math.round(view.y-front.view.y);
    const left=Math.max(0,dx),top=Math.max(0,dy),right=Math.min(width,front.width+dx),bottom=Math.min(height,front.height+dy);
    if(right<=left||bottom<=top)return;
    const paint=image.getContext('2d')!;
    paint.setTransform(1,0,0,1,0,0);paint.imageSmoothingEnabled=false;
    paint.fillStyle=this.scene.backgroundColor;paint.fillRect(0,0,width,height);
    paint.drawImage(front.image,dx,dy);
    return {operations:front.operations,exposed:[
      {left:0,top:0,right:width,bottom:top},{left:0,top:bottom,right:width,bottom:height},
      {left:0,top,right:left,bottom},{left:right,top,right:width,bottom},
    ].filter(b=>b.right>b.left&&b.bottom>b.top)};
  }

  private *render(scene:TerrainScene,image:OffscreenCanvas,view:View,width:number,height:number,cameraZoom:number,kept?:Kept):Generator<void,Raster> {
    const paint=image.getContext('2d')!;
    if(!kept) {
      paint.setTransform(1,0,0,1,0,0);paint.imageSmoothingEnabled=false;
      paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,width,height);
    }
    yield;
    // Only index the raster's contents, plus car sources that may interpolate
    // into the view. A small map yields all its operations in one batch.
    const wanted=(op:TerrainOperation)=>op.target.kind==='train'||visible(scene.boundsFor(op),view,width,height);
    const cells=kept&&scene.viewportCells(view,kept.exposed);
    const built:TerrainOperation[]=[];
    for(const batch of cells?cells.operations():scene.viewportOperations(view,width,height)) {
      for(let i=0;i<batch.length;i++) {
        if(wanted(batch[i]))built.push(batch[i]);
        if(i%512===511)yield;
      }
      yield;
    }
    let operations=built;
    if(cells) {
      // Every operation that reaches an exposed strip was just built. The front
      // holds the rest: merge the two in column order.
      operations=[];let next=0;
      const old=kept.operations;
      for(let i=0;i<old.length;i++) {
        const op=old[i];
        if(wanted(op)) {
          const column=scene.columnIndex(op);
          if(!cells.contains(column)) {
            while(next<built.length&&scene.columnIndex(built[next])<column)operations.push(built[next++]);
            operations.push(op);
          }
        }
        if(i%2048===2047)yield;
      }
      while(next<built.length)operations.push(built[next++]);
    }
    for(const clip of kept?.exposed??[undefined]) {
      for(let i=0;i<built.length;i+=64) {
        const batch=built.slice(i,i+64);
        if(!clip)scene.paintOperations(paint as unknown as CanvasRenderingContext2D,view,width,height,batch);
        else {
          // Clip each batch: abandoned work must not leave a clip on its canvas.
          paint.save();paint.beginPath();paint.rect(clip.left,clip.top,clip.right-clip.left,clip.bottom-clip.top);paint.clip();
          scene.paintOperations(paint as unknown as CanvasRenderingContext2D,view,width,height,batch,[clip]);paint.restore();
        }
        yield;
      }
    }
    let drawn=0;
    for(const op of operations)if(op.target.kind!=='train'||visible(scene.boundsFor(op),view,width,height))drawn++;
    return {image,scene,view,cameraZoom,width,height,operations,index:new TerrainOperationIndex(scene,operations),drawn};
  }
  /** Measures the camera's speed over at least a tenth of a second, in viewports per second. */
  private track(view:View,width:number,height:number) {
    const m=this.motion,now=performance.now(),seconds=(now-m.at)/1000;
    if(view.zoom!==m.zoom||seconds>.5)this.motion={x:view.x,y:view.y,zoom:view.zoom,at:now,speedX:0,speedY:0};
    else if(seconds>=.1)this.motion={x:view.x,y:view.y,zoom:view.zoom,at:now,speedX:(view.x-m.x)/width/seconds,speedY:(view.y-m.y)/height/seconds};
  }
  /** Whether to finish pending work for this camera instead of starting over. */
  private useful(work:Work,view:View,width:number,height:number):boolean {
    if(covers(work,view,width,height))
      // Do not leave a hole on screen until a whole panning buffer is complete.
      return work.small||!this.raster||covers(this.raster,view,width,height);
    // A fast pan outruns every reveal. Finish one that still shows part of the
    // view: the next one then only has to add what is missing.
    const scale=work.view.zoom/view.zoom,left=work.view.x-view.x*scale,top=work.view.y-view.y*scale;
    return work.small&&!!this.raster&&!covers(this.raster,view,width,height)&&
      left<work.width&&top<work.height&&left+width*scale>0&&top+height*scale>0;
  }
  /** Starts the next image: which part of the map it covers, and what it keeps. */
  private start(view:View,width:number,height:number,zoom:number,key:string) {
    const front=this.raster,ratio=zoom/view.zoom;
    // Reveal newly exposed terrain before filling the much larger panning
    // buffer. This matters for cold views and long pans as well as zoom-out.
    const reveal=this.revealUpdate||!front||view.zoom!==front.cameraZoom||!covers(front,view,width,height);
    const partial=!reveal&&!covers(front,view,width,height,overscanX/4,overscanY/4);
    const {speedX,speedY}=this.motion,follow=partial&&Math.max(Math.abs(speedX),Math.abs(speedY))>followSpeed,small=reveal||follow;
    const marginX=small?revealOverscan:partial?partialOverscanX:overscanX,marginY=small?revealOverscan:partial?partialOverscanY:overscanY;
    const pixelWidth=Math.max(1,Math.floor(width*(1+2*marginX)*ratio)),pixelHeight=Math.max(1,Math.floor(height*(1+2*marginY)*ratio));
    // The map moves against the camera, so its direction needs the smaller margin.
    const lead=(speed:number)=>1+Math.max(-1,Math.min(1,speed/(2*followSpeed)))*(small?smallLead:bufferLead);
    // Whole-pixel margins: later images keep this one's sprite phase, so it must be the camera's.
    const target={x:view.x*ratio+Math.round((pixelWidth-width*ratio)/2*lead(speedX)),y:view.y*ratio+Math.round((pixelHeight-height*ratio)/2*lead(speedY)),zoom};
    if(front?.view.zoom===zoom) {
      // A whole-pixel distance keeps every sprite phase, so pixels can be copied.
      target.x=front.view.x+Math.round(target.x-front.view.x);
      target.y=front.view.y+Math.round(target.y-front.view.y);
    }
    // Following in tiny steps would copy the image more than it paints.
    if(follow&&Math.abs(target.x-front!.view.x)<width*ratio*.04&&Math.abs(target.y-front!.view.y)<height*ratio*.04) {
      if(this.work){this.spare=this.work.image;this.work=undefined;}
      return;
    }
    const image=this.work?.image??this.spare??new OffscreenCanvas(pixelWidth,pixelHeight);
    this.spare=undefined;
    if(image.width!==pixelWidth)image.width=pixelWidth;
    if(image.height!==pixelHeight)image.height=pixelHeight;
    const kept=this.keep(image,target,pixelWidth,pixelHeight);
    this.work={key,publication:this.publication,small,scene:this.scene,image,view:target,width:pixelWidth,height:pixelHeight,steps:this.render(this.scene,image,target,pixelWidth,pixelHeight,view.zoom,kept)};
  }
  draw(ctx:CanvasRenderingContext2D,view:View,width:number,height:number,dpr:number) {
    this.track(view,width,height);
    // The nearest-scale ratio squared is at most 1.5. Reserve that headroom
    // once per window so effective sprite scale stays fixed throughout a gesture.
    const paddedWidth=width*(1+2*overscanX),paddedHeight=height*(1+2*overscanY);
    const density=Math.min(dpr,Math.sqrt(maximumPixels/(paddedWidth*paddedHeight*1.5)));
    let zoom=terrainRasterZoom(view.zoom*density);
    while(paddedWidth*paddedHeight*(zoom/view.zoom)**2>maximumPixels)zoom/=2;
    // Translation is handled by coverage, so small pans keep the same work.
    const key=JSON.stringify([view.zoom,width,height,dpr,zoom]);
    const outdated=this.displayed!==this.publication;
    // A background refill of the same or an older scene can delay fresh
    // visible pixels. Keep work that advances the front or restores coverage.
    const obsolete=this.work&&outdated&&this.work.publication<=this.displayed&&this.raster&&
      key===this.completedKey&&covers(this.raster,view,width,height);
    if(!outdated&&key===this.completedKey&&this.raster&&covers(this.raster,view,width,height,overscanX/2,overscanY/2)) {
      // Returning to the safe interior cancels an obsolete edge refresh too.
      if(this.work){this.spare=this.work.image;this.work=undefined;}
    }else if(!this.work||obsolete||key!==this.work.key||!this.useful(this.work,view,width,height)) {
      this.start(view,width,height,zoom,key);
      // Give the camera's first frame to the cached image before doing refinement.
    }else if(this.work) {
      // Leave half a 60 Hz frame for presentation and incoming publications,
      // or a quarter while part of the view is missing or outdated.
      const deadline=performance.now()+(this.work.small?12:8);
      do {
        const step=this.work.steps.next();
        if(step.done) {
          this.complete(this.work,step.value);this.work=undefined;
          break;
        }
      }while(performance.now()<deadline);
    }
    const raster=this.raster;
    if(raster) {
      const scale=view.zoom/raster.view.zoom;
      ctx.imageSmoothingEnabled=false;
      ctx.drawImage(raster.image,view.x-raster.view.x*scale,view.y-raster.view.y*scale,raster.width*scale,raster.height*scale);
    }
    // A completed reveal still needs frames to expand into the panning buffer.
    const needsBuffer=raster&&!covers(raster,view,width,height,overscanX/2,overscanY/2);
    const settled=!!raster&&this.completedKey===key&&this.displayed===this.publication&&covers(raster,view,width,height);
    return {ready:!!raster,settled,pending:!!this.work||!!needsBuffer||!settled,drawn:raster?.drawn??0,renderZoom:(raster?.view.zoom??zoom)/dpr,updateKind:this.updateKind};
  }
  get presentation() {return this.raster?{scene:this.raster.scene,operations:this.raster.operations,index:this.raster.index,view:this.raster.view,width:this.raster.width,height:this.raster.height}:undefined;}
  pick(p:Point,view:View) {
    const raster=this.raster;if(!raster)return;
    const scale=view.zoom/raster.view.zoom,x=(p.x-view.x)/scale+raster.view.x,y=(p.y-view.y)/scale+raster.view.y;
    // Newly exposed background has no visible terrain yet. Do not pick an
    // offscreen overhang retained in the old image's operation array.
    if(x<0||y<0||x>=raster.width||y>=raster.height)return;
    return raster.scene.pickOperations(p,view,raster.operations);
  }
  pickLocation(p:Point,view:View,policy:RailwayPickPolicy) {
    const raster=this.raster;if(!raster)return;
    const scale=view.zoom/raster.view.zoom,x=(p.x-view.x)/scale+raster.view.x,y=(p.y-view.y)/scale+raster.view.y;
    if(x<0||y<0||x>=raster.width||y>=raster.height)return;
    return raster.scene.pickLocation(p,view,policy);
  }
}
