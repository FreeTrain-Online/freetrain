/** The GPU half of the WebGL2 map: sprites and terrain polygons as instances of
 * one quad, painted in buffer order. Nothing here knows about the world. */

/** 32 bytes per instance:
 *  0-1  float x, y        origin in map pixels (a car's may be fractional)
 *  2-3  u16 w, h, u, v    a sprite's extent and atlas position; or
 *       u8 x, y (four)    a polygon's corners, clockwise from the origin
 *  4    u8 layer, kind, flags
 *  5    u16 u, v          terrain mask in the atlas, its layer in the high bits of u
 *  6-7  rgba              fill and edge color of a polygon */
export const instanceWords=8;
export const instanceKind={sprite:0,polygon:1,placeholder:2,slot:3} as const;
export const polygonFlag={segment:1,convex:2} as const;
/** The first bits of a mask's u; the rest name its atlas layer. */
const coordinateBits=11;
const atlasSize=2**coordinateBits,maximumLayers=2**(16-coordinateBits)-1;
export const noMask=0xffff_ffff;

/** A slot instance also carries where its slot lies: i16 shift x, y and i16 clip rectangle. */
export const slotWords=instanceWords+3;
export const slotSheetSize=2048;

const vertex=(slots:boolean)=>`#version 300 es
precision highp float;precision highp int;
layout(location=0) in vec2 a_origin;
layout(location=1) in uvec4 a_rect;
layout(location=2) in uvec4 a_meta;
layout(location=3) in uvec2 a_mask;
layout(location=4) in vec4 a_fill;
layout(location=5) in vec4 a_edge;
${slots?'layout(location=6) in ivec2 a_shift;layout(location=7) in ivec4 a_clip;':''}
uniform vec2 u_base,u_shift,u_size;uniform float u_scale,u_down;
flat out vec2 v_origin;flat out uvec4 v_rect;flat out uvec4 v_meta;flat out uvec2 v_mask;flat out vec4 v_fill,v_edge;
void main(){
  // Subtract whole map pixels first: 32-bit floats keep the rest exact.
  vec2 origin=a_meta.y==3u?a_origin:(a_origin-u_base)*u_scale+u_shift;
  ${slots?'origin+=vec2(a_shift);':''}
  vec2 low=origin,high=origin+vec2(a_rect.xy)*(a_meta.y==3u?1.:u_scale);
  if(a_meta.y==1u){
    uvec4 x=a_rect&255u,y=a_rect>>8u;
    high=origin+vec2(max(max(x.x,x.y),max(x.z,x.w)),max(max(y.x,y.y),max(y.z,y.w)))*u_scale;
  }
  // An edge reaches up to 1.2 map pixels past its corners, then blends over one more pixel.
  if(a_meta.y==1u||a_meta.y==2u){low-=2.*u_scale+1.;high+=2.*u_scale+1.;}
  low=floor(low);high=ceil(high);
  ${slots?'low=clamp(low,vec2(a_clip.xy),vec2(a_clip.zw));high=clamp(high,vec2(a_clip.xy),vec2(a_clip.zw));':''}
  vec2 p=mix(low,high,vec2(gl_VertexID&1,gl_VertexID>>1))/u_size*2.-1.;
  gl_Position=vec4(p.x,p.y*u_down,0,1);
  v_origin=origin;v_rect=a_rect;v_meta=a_meta;v_mask=a_mask;v_fill=a_fill;v_edge=a_edge;
}`;

const fragment=(slots:boolean)=>`#version 300 es
precision highp float;precision highp int;precision highp sampler2DArray;precision highp sampler2D;
flat in vec2 v_origin;flat in uvec4 v_rect;flat in uvec4 v_meta;flat in uvec2 v_mask;flat in vec4 v_fill,v_edge;
uniform sampler2DArray u_atlas;${slots?'':'uniform sampler2D u_slots;'}
uniform vec2 u_size;uniform float u_scale,u_down;
out vec4 color;
// The share of a pixel inside a border that lies d pixels past its center.
float cover(float d){return clamp(d+.5,0.,1.);}
float band(float d,float half_){return cover(half_-d)-cover(-half_-d);}
/** Signed distance to the line through a and b; positive outside a clockwise polygon. */
float side(vec2 p,vec2 a,vec2 b){vec2 e=b-a;float l=length(e);return l<1e-4?-1e4:dot(p-a,vec2(e.y,-e.x))/l;}
float segment(vec2 p,vec2 a,vec2 b){vec2 e=b-a,q=p-a;return length(q-e*clamp(dot(q,e)/max(dot(e,e),1e-6),0.,1.));}
bool masked(ivec2 at,ivec2 size){
  if(v_mask.y==65535u||any(lessThan(at,ivec2(0)))||any(greaterThanEqual(at,size)))return false;
  return texelFetch(u_atlas,ivec3(ivec2(int(v_mask.x&${atlasSize-1}u),int(v_mask.y))+at,int(v_mask.x>>${coordinateBits}u)),0).a>.5;
}
void main(){
  vec2 pixel=vec2(gl_FragCoord.x,u_down<0.?u_size.y-gl_FragCoord.y:gl_FragCoord.y),p=pixel-v_origin;
  color=vec4(0);
  ${slots?'':'if(v_meta.y==3u){color=texelFetch(u_slots,ivec2(v_rect.zw)+ivec2(floor(p)),0);return;}'}
  // Pixel centers can fall exactly on a texel border at some scales. Take the texel before
  // it, like Canvas 2D in Chrome at every scale and in Safari at most.
  vec2 local=p/u_scale-1e-4;
  if(v_meta.y==0u){
    ivec2 at=ivec2(floor(local)),size=ivec2(v_rect.xy);
    if(any(lessThan(at,ivec2(0)))||any(greaterThanEqual(at,size))||masked(at,size))return;
    color=texelFetch(u_atlas,ivec3(ivec2(v_rect.zw)+at,int(v_meta.x)),0);return;
  }
  if(v_meta.y==2u){
    vec2 c[6]=vec2[6](vec2(16,0),vec2(32,8),vec2(32,24),vec2(16,32),vec2(0,24),vec2(0,8));
    float d=min(segment(p,vec2(0,8)*u_scale,vec2(32,24)*u_scale),segment(p,vec2(32,8)*u_scale,vec2(0,24)*u_scale));
    for(int i=0;i<6;i++)d=min(d,segment(p,c[i]*u_scale,c[(i+1)%6]*u_scale));
    float a=band(d,max(1.,1.5*u_scale)*.5);color=vec4(v_edge.rgb*a,a);return;
  }
  vec2 a=vec2(v_rect.x&255u,v_rect.x>>8u)*u_scale,b=vec2(v_rect.y&255u,v_rect.y>>8u)*u_scale,
    c=vec2(v_rect.z&255u,v_rect.z>>8u)*u_scale,d=vec2(v_rect.w&255u,v_rect.w>>8u)*u_scale;
  ivec2 extent=ivec2(max(max(v_rect.x&255u,v_rect.y&255u),max(v_rect.z&255u,v_rect.w&255u)),
    max(max(v_rect.x>>8u,v_rect.y>>8u),max(v_rect.z>>8u,v_rect.w>>8u)))+4;
  if(masked(ivec2(floor(local+2.)),extent))return;
  float half_=.5*u_scale;
  if((v_meta.z&1u)!=0u){
    vec2 e=normalize(b-a),q=p-a;float along=dot(q,e);
    float s=band(abs(dot(q,vec2(e.y,-e.x))),half_)*cover(along)*cover(length(b-a)-along)*v_edge.a;
    color=vec4(v_edge.rgb*s,s);return;
  }
  float ab=side(p,a,b),bc=side(p,b,c),cd=side(p,c,d),da=side(p,d,a),inside,line;
  if((v_meta.z&2u)!=0u)inside=line=max(max(ab,bc),max(cd,da));
  else{
    // A slope's corners a and c share one column, so it splits there into two triangles.
    inside=p.x<a.x?max(max(da,cd),-p.x):max(max(ab,bc),p.x-b.x);
    line=min(min(segment(p,a,b),segment(p,b,c)),min(segment(p,c,d),segment(p,d,a)));
  }
  float f=cover(-inside)*v_fill.a,s=band(line,half_)*v_edge.a;
  color=vec4(v_fill.rgb*f,f)*(1.-s)+vec4(v_edge.rgb*s,s);
}`;

export type AtlasPlace={layer:number;u:number;v:number};
type Entry=AtlasPlace&{width:number;height:number;pixels:TexImageSource|Uint8Array};
/** Sprite sheets and terrain masks, placed once and read texel by texel. */
export class SpriteAtlas {
  private texture:WebGLTexture;
  private entries=new Map<unknown,Entry>();
  private layers=1;private layer=0;private x=0;private y=0;private row=0;
  constructor(private gl:WebGL2RenderingContext) {this.texture=this.allocate();}
  private allocate():WebGLTexture {
    const gl=this.gl,texture=gl.createTexture()!;
    gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D_ARRAY,texture);
    gl.texStorage3D(gl.TEXTURE_2D_ARRAY,1,gl.RGBA8,atlasSize,atlasSize,this.layers);
    // Sampling is by texelFetch, but an incomplete texture would still read as black.
    gl.texParameteri(gl.TEXTURE_2D_ARRAY,gl.TEXTURE_MIN_FILTER,gl.NEAREST);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
    return texture;
  }
  /** True once so much was placed that a rebuilt map should start afresh. */
  get crowded():boolean {return this.layers>4;}
  bind() {const gl=this.gl;gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D_ARRAY,this.texture);}
  dispose() {this.gl.deleteTexture(this.texture);this.entries.clear();}
  private upload(e:Entry) {
    const gl=this.gl;
    // Decoded bitmaps are premultiplied already and ignore this; canvases need it.
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,!(e.pixels instanceof Uint8Array));
    if(e.pixels instanceof Uint8Array)gl.texSubImage3D(gl.TEXTURE_2D_ARRAY,0,e.u,e.v,e.layer,e.width,e.height,1,gl.RGBA,gl.UNSIGNED_BYTE,e.pixels);
    else gl.texSubImage3D(gl.TEXTURE_2D_ARRAY,0,e.u,e.v,e.layer,e.width,e.height,1,gl.RGBA,gl.UNSIGNED_BYTE,e.pixels);
  }
  /** `key` identifies the pixels: the same key is placed once. */
  place(key:unknown,width:number,height:number,pixels:()=>TexImageSource|Uint8Array):AtlasPlace {
    const known=this.entries.get(key);if(known)return known;
    if(width>atlasSize||height>atlasSize)throw new Error('Sprite sheet too large for WebGL');
    if(this.x+width>atlasSize){this.x=0;this.y+=this.row;this.row=0;}
    if(this.y+height>atlasSize){this.layer++;this.x=this.y=this.row=0;}
    const e:Entry={layer:this.layer,u:this.x,v:this.y,width,height,pixels:pixels()};
    this.x+=width;this.row=Math.max(this.row,height);this.entries.set(key,e);
    if(e.layer>=this.layers) {
      if(this.layers>=maximumLayers)throw new Error('Too many sprite sheets for WebGL');
      this.gl.deleteTexture(this.texture);this.layers=Math.min(maximumLayers,this.layers*2);
      this.texture=this.allocate();
      for(const entry of this.entries.values())this.upload(entry);
    }else {this.bind();this.upload(e);}
    return e;
  }
}
export const maskWord=({layer,u,v}:AtlasPlace)=>(u|layer<<coordinateBits|v<<16)>>>0;

type Program={program:WebGLProgram;uniform:(name:string)=>WebGLUniformLocation|null};
function compile(gl:WebGL2RenderingContext,slots:boolean):Program {
  const program=gl.createProgram()!;
  for(const [type,source] of [[gl.VERTEX_SHADER,vertex(slots)],[gl.FRAGMENT_SHADER,fragment(slots)]] as const) {
    const shader=gl.createShader(type)!;gl.shaderSource(shader,source);gl.compileShader(shader);
    gl.attachShader(program,shader);gl.deleteShader(shader);
  }
  gl.linkProgram(program);
  if(!gl.getProgramParameter(program,gl.LINK_STATUS)&&!gl.isContextLost())
    throw new Error('Map shader failed: '+[gl.getProgramInfoLog(program),...(gl.getAttachedShaders(program)??[]).map(s=>gl.getShaderInfoLog(s))].join('\n'));
  gl.useProgram(program);gl.uniform1i(gl.getUniformLocation(program,'u_atlas'),0);
  if(!slots)gl.uniform1i(gl.getUniformLocation(program,'u_slots'),1);
  const known=new Map<string,WebGLUniformLocation|null>();
  return {program,uniform:name=>{let at=known.get(name);if(at===undefined)known.set(name,at=gl.getUniformLocation(program,name));return at;}};
}

/** Where map pixels land: device pixel = (map pixel - base) * scale + shift. */
export type Projection={baseX:number;baseY:number;shiftX:number;shiftY:number;scale:number};
/** An instance buffer that grows with slack and accepts partial updates. */
export class InstanceBuffer {
  readonly buffer:WebGLBuffer;private capacity=0;
  constructor(private gl:WebGL2RenderingContext) {this.buffer=gl.createBuffer()!;}
  upload(data:Uint32Array,words=data.length,stream=false) {
    const gl=this.gl;gl.bindBuffer(gl.ARRAY_BUFFER,this.buffer);
    // New storage each frame, so that the GPU never waits for the last one.
    if(stream||words>this.capacity){this.capacity=Math.ceil(words*1.25);gl.bufferData(gl.ARRAY_BUFFER,this.capacity*4,stream?gl.STREAM_DRAW:gl.DYNAMIC_DRAW);}
    if(words)gl.bufferSubData(gl.ARRAY_BUFFER,0,data,0,words);
  }
  patch(data:Uint32Array,first:number,words:number) {
    const gl=this.gl;gl.bindBuffer(gl.ARRAY_BUFFER,this.buffer);gl.bufferSubData(gl.ARRAY_BUFFER,first*4,data,first,words);
  }
  dispose() {this.gl.deleteBuffer(this.buffer);}
}

export class SpritePainter {
  private main:Program;private slot:Program;
  private sheet?:{texture:WebGLTexture;frame:WebGLFramebuffer};
  private mainArrays:WebGLVertexArrayObject;private slotArrays:WebGLVertexArrayObject;
  constructor(readonly gl:WebGL2RenderingContext) {
    this.main=compile(gl,false);this.slot=compile(gl,true);
    this.mainArrays=gl.createVertexArray()!;this.slotArrays=gl.createVertexArray()!;
    gl.disable(gl.DEPTH_TEST);gl.disable(gl.CULL_FACE);gl.enable(gl.BLEND);
  }
  dispose() {
    const gl=this.gl;
    for(const {program} of [this.main,this.slot])gl.deleteProgram(program);
    for(const arrays of [this.mainArrays,this.slotArrays])gl.deleteVertexArray(arrays);
    if(this.sheet){gl.deleteTexture(this.sheet.texture);gl.deleteFramebuffer(this.sheet.frame);}
  }
  private point(buffer:InstanceBuffer,words:number,first:number) {
    const gl=this.gl,stride=words*4,at=first*stride;
    gl.bindVertexArray(words===slotWords?this.slotArrays:this.mainArrays);gl.bindBuffer(gl.ARRAY_BUFFER,buffer.buffer);
    gl.vertexAttribPointer(0,2,gl.FLOAT,false,stride,at);
    gl.vertexAttribIPointer(1,4,gl.UNSIGNED_SHORT,stride,at+8);
    gl.vertexAttribIPointer(2,4,gl.UNSIGNED_BYTE,stride,at+16);
    gl.vertexAttribIPointer(3,2,gl.UNSIGNED_SHORT,stride,at+20);
    gl.vertexAttribPointer(4,4,gl.UNSIGNED_BYTE,true,stride,at+24);
    gl.vertexAttribPointer(5,4,gl.UNSIGNED_BYTE,true,stride,at+28);
    if(words===slotWords) {
      gl.vertexAttribIPointer(6,2,gl.SHORT,stride,at+32);gl.vertexAttribIPointer(7,4,gl.SHORT,stride,at+36);
    }
    for(let i=0;i<(words===slotWords?8:6);i++){gl.enableVertexAttribArray(i);gl.vertexAttribDivisor(i,1);}
  }
  private use({program,uniform}:Program,p:Projection,width:number,height:number,down:number) {
    const gl=this.gl;gl.useProgram(program);
    gl.uniform2f(uniform('u_base'),p.baseX,p.baseY);gl.uniform2f(uniform('u_shift'),p.shiftX,p.shiftY);
    gl.uniform1f(uniform('u_scale'),p.scale);gl.uniform2f(uniform('u_size'),width,height);gl.uniform1f(uniform('u_down'),down);
  }
  begin(width:number,height:number,background:readonly number[]) {
    const gl=this.gl;gl.bindFramebuffer(gl.FRAMEBUFFER,null);gl.viewport(0,0,width,height);
    gl.clearColor(background[0]/255,background[1]/255,background[2]/255,1);gl.clear(gl.COLOR_BUFFER_BIT);
  }
  /** Paints instances in buffer order on the screen. */
  paint(atlas:SpriteAtlas,buffer:InstanceBuffer,first:number,count:number,p:Projection,width:number,height:number) {
    if(count<=0)return;
    const gl=this.gl;gl.bindFramebuffer(gl.FRAMEBUFFER,null);gl.viewport(0,0,width,height);
    this.use(this.main,p,width,height,-1);atlas.bind();
    gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,this.sheet?.texture??null);
    this.point(buffer,instanceWords,first);
    gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);gl.drawArraysInstanced(gl.TRIANGLE_STRIP,0,4,count);
    gl.bindVertexArray(null);
  }
  /** Paints cars in their slots, then erases whatever covers them. */
  cut(atlas:SpriteAtlas,buffer:InstanceBuffer,cars:number,covers:number,usedHeight:number,p:Projection) {
    const gl=this.gl,size=slotSheetSize;
    gl.activeTexture(gl.TEXTURE1);
    if(!this.sheet) {
      const texture=gl.createTexture()!,frame=gl.createFramebuffer()!;
      gl.bindTexture(gl.TEXTURE_2D,texture);gl.texStorage2D(gl.TEXTURE_2D,1,gl.RGBA8,size,size);
      gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
      gl.bindFramebuffer(gl.FRAMEBUFFER,frame);gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,texture,0);
      this.sheet={texture,frame};
    }
    // Never leave the sheet bound for reading while it is painted.
    gl.bindTexture(gl.TEXTURE_2D,null);
    gl.bindFramebuffer(gl.FRAMEBUFFER,this.sheet.frame);gl.viewport(0,0,size,size);
    gl.enable(gl.SCISSOR_TEST);gl.scissor(0,0,size,usedHeight);gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT);gl.disable(gl.SCISSOR_TEST);
    this.use(this.slot,p,size,size,1);atlas.bind();
    this.point(buffer,slotWords,0);gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);gl.drawArraysInstanced(gl.TRIANGLE_STRIP,0,4,cars);
    this.point(buffer,slotWords,cars);gl.blendFunc(gl.ZERO,gl.ONE_MINUS_SRC_ALPHA);gl.drawArraysInstanced(gl.TRIANGLE_STRIP,0,4,covers);
    gl.bindVertexArray(null);
  }
}

const colors=new Map<string,readonly number[]>();
/** The canvas color notations that the map uses, as bytes. */
export function colorBytes(color:string):readonly number[] {
  let known=colors.get(color);if(known)return known;
  const hex=/^#([0-9a-f]{6})([0-9a-f]{2})?$/i.exec(color),call=/^rgba?\(([^)]+)\)$/i.exec(color);
  if(color==='transparent')known=[0,0,0,0];
  else if(hex)known=[...[0,2,4].map(i=>parseInt(hex[1].slice(i,i+2),16)),hex[2]?parseInt(hex[2],16):255];
  else if(call) {
    const n=call[1].split(/[\s,/]+/).filter(Boolean).map(Number);
    known=[n[0],n[1],n[2],Math.round((n[3]??1)*255)];
  }
  if(!known||known.some(n=>!Number.isFinite(n)))throw new Error('Unsupported map color '+color);
  if(colors.size>4096)colors.clear();
  colors.set(color,known);return known;
}
export const colorWord=(color:string)=>{const [r,g,b,a]=colorBytes(color);return (r|g<<8|b<<16|a<<24)>>>0;};
