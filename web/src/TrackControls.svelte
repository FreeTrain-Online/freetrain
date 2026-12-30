<script lang="ts">
  import ScrollFrame from './ScrollFrame.svelte';
  import {constructionFence,currentQuote} from './lib/quote-validity.ts';
  import {bundledProfiles} from './lib/content-profiles.ts';
  const stationaryTypes = bundledProfiles.stationaryTypes;
  import { signalTypes, signalDirections, signalTitle, poleTypes, poleTitle, speedTypes, specialRails, type SignalType, type CatalogCategory } from './lib/building-catalog.ts';
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import type { RenderCatalog } from './lib/content-recipes.ts';
  import ObjectProvenance from './ObjectProvenance.svelte';
  import { untrack, tick } from 'svelte';
  import { createPlacementHover } from './lib/placement-hover.ts';
  import { WorldSpace } from './lib/map-geometry.ts';
  import { primaryAction } from './lib/primary-action.ts';
  import type { Position, RailwayPreview, RailwayQuery } from './generated/contracts.ts';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  import { messages } from './lib/localization.ts';
  import { coordinateFields } from './lib/dev-mode.ts';
  import { railwayRevision, railwayReasons, railwayLossLabels, railwayStartLevel, RailwayPreviewRequestError } from './lib/railway-edit.ts';
  import { roadStyles, roadTitle } from './lib/road-art.ts';
  import RoadStyleDetails from './RoadStyleDetails.svelte';
  import RoadExtensions from './RoadExtensions.svelte';
  import { rowText } from './lib/content-localization.ts';
  import { roadCars, roadCar, roadCarTitle, roadCarColorLabel, clampRoadCarColor, roadCarQuery, swatchCss } from './lib/road-cars.ts';
  import { roadAccessories, roadAccessory, roadAccessoryTitle } from './lib/road-accessories.ts';
  import TaskPreview from './TaskPreview.svelte';
  import TaskReview from './TaskReview.svelte';
  import DirectionPictures from './DirectionPictures.svelte';
  import SignalLinkControls from './SignalLinkControls.svelte';
  import type { SignalLinkDraft } from './lib/train-signals.ts';
  import type { TaskSubject } from './lib/task-preview.ts';
  let {model,view,picked,level=$bindable(1),infrastructure='normal',onpreview,onpoints,onreveal,oncatalog,heightCut,onlinkdraft}:
    {model:ShellModel;view:ShellState;picked?:Position;level?:number;infrastructure?:'road'|'car'|'accessory'|'normal'|'bridge'|'girder'|'tunnel'|'garage'|'signal'|'pole'|'stationary'|'speed';onpreview:(p?:RailwayPreview)=>void;onpoints:(p:Position[])=>void;onreveal:()=>void;oncatalog:(category:CatalogCategory)=>void;heightCut:number;onlinkdraft?:(draft?:SignalLinkDraft)=>void}=$props();
  const text=$derived(messages[view.locale]);
  let catalog=$state<RenderCatalog>();
  $effect(()=>{let active=true;void bundledCatalog().then(c=>{if(active)catalog=c;}).catch(()=>{});return()=>{active=false;};});
  const speedLabels={low:'speedLow',medium:'speedMedium',fast:'speedFast'} as const;
  const speedOptions=['low','medium','fast'] as const;
  const positionKey=(p:Position)=>`${p.x},${p.y},${p.z}`;
  const listedSpeeds=$derived(speedOptions.map(speed=>({speed,positions:new Set(view.read?.mixed?.speedLimits?.[speed].map(positionKey))})));
  function speedNames(p:Position){return listedSpeeds.filter(s=>s.positions.has(positionKey(p))).map(s=>text[speedLabels[s.speed]]).join(' / ')||text.speedNone;}
  // P9-10: the speed value, pole type and road style are the catalog's choices.
  const speedType=$derived(speedTypes.find(s=>s.id===view.catalogSelections.speed)??speedTypes[0]);
  const speed=$derived(speedType.speed);
  let speedSlope=$state(false),speedClimb=$state<0|2|4|6>(0);
  // A car or road accessory stands on a road: one point, no design when no pack supplies one.
  const onRoad=$derived(infrastructure==='car'||infrastructure==='accessory');
  const pointTool=$derived(infrastructure==='speed'&&speedSlope||infrastructure==='stationary'||infrastructure==='signal'||infrastructure==='pole'||onRoad);
  const wording=$derived(infrastructure==='road' ? {task:'roadTask',removal:'roadRemovalHelp',confirm:'confirmRoad'} as const : infrastructure==='car' ? {task:'roadCarTask',removal:'roadCarRemovalHelp',confirm:'confirmRoadCar'} as const : infrastructure==='accessory' ? {task:'roadAccessories',removal:'roadAccessoryRemovalHelp',confirm:'confirmRoadAccessory'} as const : infrastructure==='speed' ? {task:'speedTask',removal:'speedRemovalHelp',confirm:'confirmSpeed'} as const : infrastructure==='stationary' ? {task:'stationaryTask',removal:'stationaryRemovalHelp',confirm:'confirmStationary'} as const : infrastructure==='pole' ? {task:'poleTask',removal:'poleRemovalHelp',confirm:'confirmPole'} as const : infrastructure==='signal' ? {task:'signalTask',removal:'signalRemovalHelp',confirm:'confirmSignal'} as const : infrastructure==='garage' ? {task:'garageTask',removal:'garageRemovalHelp',confirm:'confirmGarage'} as const : infrastructure==='tunnel' ? {task:'tunnelTask',removal:'tunnelRemovalHelp',confirm:'confirmTunnel'} as const : infrastructure==='girder' ? {task:'girderTask',removal:'girderRemovalHelp',confirm:'confirmGirder'} as const : infrastructure==='bridge' ? {task:'bridgeTask',removal:'bridgeRemovalHelp',confirm:'confirmBridge'} as const : {task:'trackTask',removal:'railRemovalHelp',confirm:'confirmTrack'} as const);
  const stationaryType=$derived(view.catalogSelections.stationary);
  const stationary=$derived(stationaryTypes.find(t=>t.id===stationaryType)!);
  const signalType=$derived(view.catalogSelections.signal as SignalType);
  const pole=$derived(poleTypes.find(p=>p.id===view.catalogSelections.pole)??poleTypes[0]);
  const poleType=$derived(pole.id as NonNullable<RailwayQuery['poleType']>);
  const signalDirection=$derived(view.signalDirection);
  // STRETCH-ROAD-CARS: ControllerForm's type list (the catalog) and colour index.
  const car=$derived(roadCar(view.catalogSelections.car)??roadCars[0]);
  let carColor=$state(0);
  // Adaptation: ExAV's onTypeChanged sets currentColor past the end, which
  // getSprites wraps to 0 while the selector keeps its old index. The colour
  // shown is the colour placed: keep it, or clamp it to the new type.
  $effect(()=>{const c=car;untrack(()=>{carColor=clampRoadCarColor(c,carColor);});});
  const accessory=$derived(roadAccessory(view.catalogSelections.accessory)??roadAccessories[0]);
  const missingDesign=$derived(infrastructure==='car'&&!roadCars.length||infrastructure==='accessory'&&!roadAccessories.length);
  let action=$state<'lay'|'remove'|'link'>('lay');
  // Linking pass-monitor signals to their points picks signals and points instead of a place to build.
  const linking=$derived(infrastructure==='signal'&&action==='link');
  let links=$state<ReturnType<typeof SignalLinkControls>>();
  export function linkSignal(position:Position){changeAction('link');void tick().then(()=>links?.start(position));}
  // The picture ExAV's window of the task shows, of the design chosen in the catalog. A signal or a
  // sloped speed limit shows its four directions instead.
  const pictured=$derived.by(():TaskSubject|undefined=>{switch(infrastructure){
    case 'normal':return {kind:'track'};
    case 'road':return {kind:'road',id:roadDefinition.recipeId};
    case 'car':return car&&{kind:'car',id:car.reference.recipeId,color:carColor};
    case 'accessory':return accessory&&{kind:'accessory',id:accessory.reference.recipeId};
    case 'pole':return {kind:'pole',id:pole.id};
    case 'stationary':return {kind:'design',id:stationary.id};
    case 'speed':return speedSlope?undefined:{kind:'speed',speed};
    case 'signal':return;
    default:return {kind:'specialRail',tool:infrastructure};
  }});
  const directionOptions=$derived(signalDirections.map(d=>({value:d.value,label:text[d.label]})));
  const layingTrack=$derived(infrastructure==='normal'&&action==='lay');
  const removingTrack=$derived(infrastructure==='normal'&&action==='remove');
  // Track and road share the Shift-click node route. Road legs snap to an
  // east-west or north-south line through the previous node, as the server does.
  const layingRoad=$derived(infrastructure==='road'&&action==='lay');
  const multiNode=$derived(layingTrack||layingRoad);
  // What to do on the map, by the tool's shape: a route, a slope or one point.
  const help=$derived(text[infrastructure==='speed'&&speedSlope?(action==='remove'?'taskHelpSlopeRemove':'taskHelpSlope'):!pointTool?(action==='remove'?'taskHelpLineRemove':multiNode?'taskHelpRoute':'taskHelpLine'):
    action==='remove'?'removePick':infrastructure==='signal'?'taskHelpSignal':infrastructure==='pole'?'taskHelpPole':onRoad?'taskHelpRoad':'taskHelpGround']);
  // Where the X tie-break would reverse onto the previous leg, use the other
  // axis: a pointer moved straight down or across the screen is an exact tie.
  function snap(previous:Pick<Position,'x'|'y'>,p:Position,before?:Pick<Position,'x'|'y'>):Position{
    if(!layingRoad)return p;
    const dx=p.x-previous.x,dy=p.y-previous.y;
    let alongX=Math.abs(dx)>=Math.abs(dy);
    if(before&&(alongX?Math.sign(previous.x-before.x)*dx:Math.sign(previous.y-before.y)*dy)<0&&(alongX?dy:dx)!==0)alongX=!alongX;
    return alongX?{...p,y:previous.y}:{...p,x:previous.x};
  }
  const lastNode=()=>via.at(-1)??{x:ax,y:ay};
  const beforeLastNode=()=>via.length?via.at(-2)??{x:ax,y:ay}:undefined;
  const road=$derived(roadStyles.find(s=>s.definition.contributionId===view.catalogSelections.road)??roadStyles[0]);
  const roadStyle=$derived(road.definition.contributionId);
  const roadDefinition=$derived(road.definition);
  const specialRailId=$derived(specialRails.find(r=>r.tool===infrastructure)?.id);
  const catalogCategory=$derived<CatalogCategory|undefined>(infrastructure==='road'?'road':infrastructure==='car'?'car':infrastructure==='accessory'?'accessory':infrastructure==='speed'?'speed':infrastructure==='pole'?'pole':infrastructure==='signal'?'signal':infrastructure==='stationary'?'stationary':infrastructure==='normal'?undefined:'specialRail');
  const levelLabel=$derived(infrastructure==='road'||onRoad?text.roadLevel:text.buildLevel);
  let routing=$state<'closest'|'source'|'alternate'>('closest');
  let ax=$state(0),ay=$state(0),bx=$state(0),by=$state(0);
  let via=$state<Position[]>([]),hovering=$state(false);
  let hoverTimer:ReturnType<typeof setTimeout>|undefined;
  let hoverKey='';
  let hasA=$state(false),hasB=$state(false),point=$state<'from'|'to'>('from');
  let autoLevel=$state(true),autoCoordinates=$state(true);
  let result=$state<RailwayPreview>(),status=$state<'idle'|'checking'|'ready'|'failed'|'stale'>('idle');
  const routeEnd=$derived(result&&infrastructure==='normal'&&result.query.from.x===result.query.to.x&&result.query.from.y===result.query.to.y&&result.query.from.z===result.query.to.z?result.query.to:result?.cells.at(-1)?.position??result?.query.to);
  const stationaryTarget=$derived(action==='remove'&&result?.legal?stationaryTypes.find(t=>t.id===view.read?.mixed?.voxels.find(v=>v.position.x===result?.cells[0]?.position.x&&v.position.y===result?.cells[0]?.position.y&&v.position.z===result?.cells[0]?.position.z)?.definition?.contributionId):undefined);
  let requestRejected=$state(false);
  let fence=$state<string>(),submitting=$state(false);
  let version=0,request:AbortController|undefined;
  const blocked=$derived(view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');
  function reset(){clearTimeout(hoverTimer);hoverKey='';requestRejected=false;version++;request?.abort();fence=undefined;result=undefined;status='idle';onpreview();}
  // The ghost shows a legal route, or is about to. The start and end need a mark only without it.
  function ghosted(){return action==='lay'&&(result?result.legal:status==='checking'||hoverKey!==''&&status!=='failed');}
  function points(){
    // Shift-clicked nodes always show: another Shift-click on one takes it out.
    const nodes=via.map(p=>({...p,z:level})),end=(hasB||hovering)&&!(hasA&&bx===ax&&by===ay);
    if(ghosted())onpoints(pointTool?[]:nodes);
    else if(pointTool)onpoints(hasA?[{x:ax,y:ay,z:level}]:[]);
    else onpoints([...(hasA?[{x:ax,y:ay,z:level}]:[]),...nodes,...(end?[{x:bx,y:by,z:level}]:[])]);
  }
  function edit(){reset();points();}
  function changeAction(value:string){
    if(linking||value==='link')cancelDraft();
    action=value==='remove'?'remove':value==='link'?'link':'lay';
    if(action==='remove'){
      via=[];hovering=false;
      if(removingTrack&&routing==='closest')routing='source';
    }
    edit();
  }
  export function usesSlopePick(){return infrastructure==='speed'&&speedSlope&&action==='remove';}
  export function isRemoving(){return action==='remove';}
  export function usesAutomaticPick(){return linking||autoLevel&&(point==='from'||(infrastructure==='girder'||infrastructure==='tunnel')&&action==='lay');}
  function startLevel(position:Position){if(infrastructure==='stationary'&&view.read?.terrain){const space=new WorldSpace(view.read.map.width,view.read.map.height,view.read.map.levels);if(!space.containsHorizontal(position))return;const s=space.storage(position);return view.read.terrain.cells[s.v*space.horizontalSize+s.h].ground;}return view.read?railwayStartLevel(view.read,position,heightCut,infrastructure==='girder'&&action==='lay'?1:0,infrastructure==='speed'?'traffic':infrastructure==='road'||onRoad?'road':'rail'):undefined;}
  function editLevel(){const refresh=result!==undefined||status==='checking';edit();if((infrastructure==='girder'||infrastructure==='tunnel')&&hasA&&hasB&&refresh)void check();}
  function detectCoordinateLevel(){
    if(autoLevel&&autoCoordinates&&view.read){
      const detected=startLevel({x:ax,y:ay,z:level});
      if(detected!==undefined){level=detected;autoCoordinates=false;}
    }
  }
  function editStart(){hasA=true;autoCoordinates=true;edit();}
  function changeLevelMode(enabled:boolean){const refresh=result!==undefined||status==='checking';autoLevel=enabled;reset();autoCoordinates=true;if(hasA)detectCoordinateLevel();points();if((infrastructure==='girder'||infrastructure==='tunnel')&&hasA&&hasB&&refresh)void check();}
  function choosePoint(next:'from'|'to'){reset();if(next==='to'&&hasA)detectCoordinateLevel();point=next;points();}
  export function cancelDraft(){if(linking)return links?.cancel()??false;const had=hasA||hasB||status!=='idle';reset();via=[];hovering=false;hasA=false;hasB=false;point='from';autoCoordinates=true;onpoints([]);return had;}
  async function check(live=false,place=false){
    if(blocked||linking||action==='link')return;const currentHoverKey=hoverKey;reset();if(live)hoverKey=currentHoverKey;const read=view.read,revision=railwayRevision(read);if(!read||revision===undefined)return;
    detectCoordinateLevel();
    // Each automatic tunnel quote starts from the selected column again. The
    // last resolved display level must not accumulate one-level adjustments.
    if(infrastructure==='tunnel'&&action==='lay'&&autoLevel)level=startLevel({x:ax,y:ay,z:level})??level;
    if(![ax,ay,bx,by,level].every(Number.isSafeInteger)){status='failed';points();return;}
    if(pointTool){bx=ax;by=ay;}
    hasA=true;if(!live){hasB=true;hovering=false;}
    const routeVia=via.at(-1)?.x===bx&&via.at(-1)?.y===by?via.slice(0,-1):via;
    const query:RailwayQuery={expectedWorldEpoch:read.worldEpoch,expectedMinute:read.tick,expectedGeometryRevision:revision,expectedContentVersion:read.contentVersion as RailwayQuery['expectedContentVersion'],from:{x:ax,y:ay,z:level},to:{x:bx,y:by,z:level},action,routing:infrastructure==='road'?'source':routing,infrastructure,...(infrastructure==='road'&&action==='lay'?{roadDefinition}:{}),...(multiNode&&routeVia.length?{via:routeVia.map(p=>({...p,z:level})) as RailwayQuery['via']}:{}),...(infrastructure==='speed'?{speed,speedSlope,speedClimb}:{}),...(infrastructure==='signal'?{signalType,signalDirection}:{}),...(infrastructure==='pole'?{poleType}:{}),...(infrastructure==='car'&&action==='lay'&&car?roadCarQuery(car,carColor):{}),...(infrastructure==='accessory'&&action==='lay'&&accessory?{accessoryType:accessory.reference.contributionId}:{}),...(infrastructure==='stationary'?{stationaryType}:{}),...(infrastructure==='tunnel'&&action==='lay'?{tunnelRouting:autoLevel?'portals-auto' as const:'portals' as const}:{})};
    const id=version;fence=constructionFence(read);status='checking';points();request=new AbortController();
    try{
      const preview=await model.previewRailway(query,request.signal);
      if(id!==version||fence!==constructionFence(view.read)||blocked)return;
      result=preview;status='ready';if(infrastructure==='tunnel'&&action==='lay'&&autoLevel&&preview.legal&&preview.cells.length)level=preview.cells[0].position.z;onpreview(preview);
      if(!ghosted()&&infrastructure!=='normal'&&!pointTool&&!(layingRoad&&via.length)&&preview.cells.length)onpoints([preview.cells[0].position,preview.cells.at(-1)!.position]);else points();
      if(place&&preview.legal)await commit();
    }catch(error){if(id===version){requestRejected=error instanceof RailwayPreviewRequestError;status='failed';onpreview();points();}}
  }
  async function commit(){
    if(blocked||hovering||!hasB||status!=='ready'||!result?.legal||fence!==constructionFence(view.read))return;
    const id=version,query=result.query;submitting=true;
    const accepted=await model.send({kind:'editRailway',query});submitting=false;
    if(id!==version)return;
    if(accepted){cancelDraft();if(pointTool)void tick().then(placement.resume);}
    else {reset();status='stale';points();}
  }
  // ExAV's one-voxel rail controllers (accessories, signals, poles, slope speed
  // markers) follow the mouse and place or remove on click. With a mouse, the
  // marker quote follows the pointer and a left click places or removes it;
  // touch and typed coordinates keep Check/Confirm.
  const placement=createPlacementHover({placing:()=>!blocked&&pointTool&&!linking,key:()=>hoverKey,
    clear:cancelDraft,
    quote:(p,key,place)=>{
      reset();via=[];hovering=false;if(autoLevel)level=p.z;
      ax=bx=p.x;ay=by=p.y;hasA=hasB=true;autoCoordinates=false;point='from';hoverKey=key;points();
      if(place)void check(true,true);else hoverTimer=setTimeout(()=>{void check(true);},40);
    },
    ready:()=>status==='ready'&&!!result?.legal,commit:()=>void commit()});
  export const hoverPlacement=placement.hover,placeAt=placement.place;
  // ExAV AbstractLineController / RailRoadController.onMouseMove: once A is set,
  // the route (or removal) follows the pointer; the B click applies it.
  // at reads the pointed position only while the end follows the pointer.
  export function hoverPosition(at?:()=>Position|undefined){
    if(pointTool||blocked||!hasA||hasB||point!=='to')return;
    let p=at?.();
    if(!p){if(hovering){reset();hovering=false;points();}return;}
    p=snap(lastNode(),p,beforeLastNode());
    const key=`${p.x},${p.y}`;
    if(key===hoverKey)return;
    reset();hoverKey=key;bx=p.x;by=p.y;hovering=true;points();
    hoverTimer=setTimeout(()=>{void check(true);},40);
  }
  // mouse: the B click builds or removes at once, as ExAV's onClick does; touch
  // and typed coordinates review the quote and confirm.
  export function pickPosition(p:Position,append=false,mouse=false){
    if(blocked)return;
    if(linking){links?.pick(p);return;}
    reset();hovering=false;
    // The start is the loop-closing target, never a removable waypoint.
    if(multiNode&&hasA&&p.x===ax&&p.y===ay){
      if(hasB&&(bx!==ax||by!==ay)&&!(via.at(-1)?.x===bx&&via.at(-1)?.y===by)){
        if(via.length>=8){points();return;}
        via=[...via,{x:bx,y:by,z:level}];
      }
      bx=ax;by=ay;hasB=via.length>0||!append;point='to';points();
      if(hasB)void check(false,layingTrack||layingRoad&&!append);
      return;
    }
    if(append&&multiNode&&hasA){
      const nodes=[{x:ax,y:ay,z:level},...via,...(hasB?[{x:bx,y:by,z:level}]:[])];
      const index=nodes.findIndex(node=>node.x===p.x&&node.y===p.y);
      if(index!==-1){
        const keepEndpoint=hasB&&index!==nodes.length-1;
        nodes.splice(index,1);
        if(!nodes.length){cancelDraft();return;}
        // Later road nodes may no longer line up with their new predecessor.
        for(let i=1;i<nodes.length;i++)nodes[i]=snap(nodes[i-1],nodes[i],nodes[i-2]);
        ax=nodes[0].x;ay=nodes[0].y;point='to';autoCoordinates=false;
        hasB=keepEndpoint&&nodes.length>1;
        via=nodes.slice(1,hasB?-1:undefined);
        const end=nodes.at(-1)!;bx=end.x;by=end.y;
        points();
        if(nodes.length>1)void check(!hasB);
        return;
      }
    }
    if(point==='from'||pointTool){
      via=[];hasB=false;
      if(autoLevel)level=infrastructure==='girder'&&action==='lay'?(startLevel(p)??p.z):p.z;
      ax=p.x;ay=p.y;hasA=true;autoCoordinates=false;point=pointTool?'from':'to';
      if(pointTool){hasB=true;bx=ax;by=ay;}
    }else if(append&&multiNode&&via.length<8){
      const last=lastNode();p=snap(last,p,beforeLastNode());
      if(p.x===last.x&&p.y===last.y){points();return;}
      bx=p.x;by=p.y;via=[...via,{...p,z:level}];hasB=false;
      points();void check(true);return;
    }else{p=snap(lastNode(),p,beforeLastNode());bx=p.x;by=p.y;hasB=true;}
    // A plain click after Shift-clicked nodes builds the route at once, as
    // track does; with a mouse every line task builds or removes on the B click.
    points();if(hasA&&hasB)void check(false,(layingTrack||layingRoad&&via.length>0||mouse)&&!(append&&multiNode));
  }
  $effect(()=>{const p=picked;if(p)untrack(()=>pickPosition(p));});
  $effect(()=>{
    const current=constructionFence(view.read);
    if(fence&&(fence!==current||result&&!currentQuote(view.read,result.query))&&!submitting){reset();autoCoordinates=true;status='stale';untrack(points);}
    if(view.connection!=='ready'||view.role==='observer')untrack(()=>cancelDraft());
  });
  // Changing the catalog variant or direction invalidates an outstanding quote,
  // while keeping the chosen map point ready for the next preview.
  $effect(()=>{void stationaryType;void signalType;void signalDirection;void poleType;void speed;void roadStyle;void car;void carColor;void accessory;untrack(edit);});
  $effect(()=>()=>{clearTimeout(hoverTimer);version++;request?.abort();onpreview();onpoints([]);});
</script>
<section class="tool-card track-task" use:primaryAction aria-label={text[wording.task]}>
  <h2>{text[wording.task]}</h2>
  {#if pictured}<TaskPreview subject={pictured} unavailable={text.catalogPreviewUnavailable} alt={infrastructure==='car'&&car?`${roadCarTitle(car,view.locale)} · ${roadCarColorLabel(carColor,view.locale)}`:infrastructure==='accessory'&&accessory?roadAccessoryTitle(accessory,view.locale,catalog):''}/>{/if}
  {#if action==='remove'}<p class="hint">{text[wording.removal]}</p>{/if}
  <form onsubmit={event=>{event.preventDefault();void check();}}>
    {#if infrastructure==='stationary'}
      {#if action==='lay'}<p data-testid="catalog-selection">{text.stationaryType}: {rowText(stationary,'group',view.locale)} · {stationary.variant}</p><div class="form-actions"><button type="button" onclick={()=>oncatalog('stationary')}>{text.chooseFromCatalog}</button></div><ObjectProvenance id={stationary.id} locale={view.locale}/>{/if}
      {#if action==='lay'}<p>{text.stationaryDimensions}: {stationary.sizeX} × {stationary.sizeY} × {stationary.height} · {text.price}: {stationary.price.toLocaleString(view.locale)}</p>{/if}
    {/if}
    {#if infrastructure==='road'&&action==='lay'}
      <p data-testid="catalog-selection">{text.roadStyle}: {roadTitle(road,view.locale,catalog)}</p><button type="button" disabled={view.pending} onclick={()=>oncatalog('road')}>{text.chooseFromCatalog}</button><ObjectProvenance id={roadStyle} locale={view.locale}/>
      <RoadStyleDetails definition={roadDefinition} locale={view.locale}/>
    {/if}
    {#if infrastructure==='speed'}
      <label>{text.speedSection}<select aria-label={text.speedSection} bind:value={speedSlope} disabled={view.pending} onchange={()=>{cancelDraft();}}><option value={false}>{text.speedFlat}</option><option value={true}>{text.speedSlope}</option></select></label>
      {#if action==='lay'}<label>{text.speedValue}<select aria-label={text.speedValue} value={speedType.id} disabled={view.pending} onchange={event=>model.selectCatalogItem('speed',event.currentTarget.value)}>{#each speedTypes as option}<option value={option.id}>{text[option.label]}</option>{/each}</select></label>{/if}
      {#if speedSlope}<DirectionPictures label={text.slopeDirection} options={directionOptions} value={speedClimb} subject={climb=>({kind:'slope',climb,speed})} disabled={view.pending} unavailable={text.catalogPreviewUnavailable} onchoose={d=>{speedClimb=d;edit();}}/>{/if}
    {/if}
    {#if infrastructure==='car'&&action==='lay'}
      {#if car}
        <p data-testid="catalog-selection">{text.roadCarType}: {roadCarTitle(car,view.locale)}</p><button type="button" disabled={view.pending} onclick={()=>oncatalog('car')}>{text.chooseFromCatalog}</button><ObjectProvenance id={car.reference.contributionId} locale={view.locale}/>
        <fieldset class="car-colors" disabled={view.pending}><legend>{text.roadCarColors}</legend>
          {#each car.swatches as swatch,i (i)}<button type="button" class="swatch" data-testid="road-car-color" aria-label={roadCarColorLabel(i,view.locale)} title={roadCarColorLabel(i,view.locale)} aria-pressed={carColor===i} style:--swatch={swatchCss(swatch)} onclick={()=>{carColor=i;}}></button>{/each}
        </fieldset>
      {:else}<p data-testid="catalog-selection">{text.roadCarType}: {text.roadExtensionNone}</p>{/if}
    {/if}
    {#if infrastructure==='accessory'&&action==='lay'}
      {#if accessory}
        <p data-testid="catalog-selection">{text.roadAccessoryType}: {roadAccessoryTitle(accessory,view.locale,catalog)}</p><button type="button" disabled={view.pending} onclick={()=>oncatalog('accessory')}>{text.chooseFromCatalog}</button><ObjectProvenance id={accessory.reference.contributionId} locale={view.locale}/>
      {:else}<p data-testid="catalog-selection">{text.roadAccessoryType}: {text.roadExtensionNone}</p>{/if}
    {/if}
    {#if infrastructure==='pole'&&action==='lay'}<p data-testid="catalog-selection">{text.poleType}: {poleTitle(pole.id,view.locale,catalog)}</p><button type="button" disabled={view.pending} onclick={()=>oncatalog('pole')}>{text.chooseFromCatalog}</button><ObjectProvenance id={pole.id} locale={view.locale}/>{/if}
    {#if catalogCategory==='specialRail'}<button type="button" disabled={view.pending} onclick={()=>oncatalog('specialRail')}>{text.chooseFromCatalog}</button>{#if specialRailId}<ObjectProvenance id={specialRailId} locale={view.locale}/>{/if}{/if}
    {#if infrastructure==='signal'&&!linking}
      <p data-testid="catalog-selection">{text.signalType}: {signalTitle(signalType,view.locale,catalog)}</p><button type="button" onclick={()=>oncatalog('signal')}>{text.chooseFromCatalog}</button><ObjectProvenance id={signalType} locale={view.locale}/>
      <DirectionPictures label={text.signalDirection} options={directionOptions} value={signalDirection} subject={direction=>({kind:'signal',id:signalType,direction})} disabled={view.pending} unavailable={text.catalogPreviewUnavailable} onchoose={d=>model.selectCatalogItem('signal',signalType,d)}/>
    {/if}
    <div class="form-actions">
      <label>{text[infrastructure==='road'||onRoad?'roadAction':'railAction']}<select aria-label={text[infrastructure==='road'||onRoad?'roadAction':'railAction']} value={action} disabled={view.pending||missingDesign} onchange={event=>changeAction(event.currentTarget.value)}><option value="lay">{text[infrastructure==='speed'?'speedAdd':infrastructure==='stationary'?'stationaryPlace':onRoad?'roadCarPlace':'railLay']}</option><option value="remove">{text.railRemove}</option>{#if infrastructure==='signal'}<option value="link">{text.signalLink}</option>{/if}</select></label>
      {#if !linking}<label>{levelLabel}<input aria-label={levelLabel} type="number" min="0" max={(view.read?.map.levels??1)-1} step="1" bind:value={level} disabled={view.pending} oninput={event=>{autoLevel=false;level=event.currentTarget.valueAsNumber;editLevel();}}/></label>{/if}
    </div>
    {#if !linking}<label><input type="checkbox" aria-label={text.railAutoLevel} bind:checked={autoLevel} disabled={view.pending} onchange={event=>changeLevelMode(event.currentTarget.checked)}/>{text.railAutoLevel}</label>{/if}
    {#if coordinateFields&&!linking}<fieldset disabled={view.pending}><legend>{text.railFrom}</legend><div class="form-actions">
      <label>X<input aria-label={text.railFromX} type="number" step="1" bind:value={ax} oninput={editStart}/></label>
      <label>Y<input aria-label={text.railFromY} type="number" step="1" bind:value={ay} oninput={editStart}/></label>
      <button type="button" aria-pressed={point==='from'} onclick={()=>choosePoint('from')}>{text.railPickFrom}</button>
    </div></fieldset>
    {#if !pointTool}<fieldset disabled={view.pending}><legend>{text.railTo}</legend><div class="form-actions">
      <label>X<input aria-label={text.railToX} type="number" step="1" bind:value={bx} oninput={()=>{hasB=true;edit();}}/></label>
      <label>Y<input aria-label={text.railToY} type="number" step="1" bind:value={by} oninput={()=>{hasB=true;edit();}}/></label>
      <button type="button" aria-pressed={point==='to'} onclick={()=>choosePoint('to')}>{text.railPickTo}</button>
    </div></fieldset>
    {/if}{/if}
    {#if infrastructure==='normal'}<label>{text.railRouting}<select aria-label={text.railRouting} bind:value={routing} disabled={view.pending} onchange={edit}>{#if layingTrack}<option value="closest">{text.railClosest}</option>{/if}<option value="source">{text.railSource}</option><option value="alternate">{text.railAlternate}</option></select></label>{/if}
    {#if coordinateFields&&!linking}<button disabled={blocked||status==='checking'}>{text.railCheck}</button>{/if}
  </form>
  {#if infrastructure==='road'}<RoadExtensions locale={view.locale}/>{/if}
  {#if linking}<SignalLinkControls bind:this={links} {model} {view} ondraft={draft=>onlinkdraft?.(draft)}/>{:else}<TaskReview {view} drafted={hasA||hasB||!!result} oncancel={cancelDraft} idle={status==='idle'} {help} onreveal={level>heightCut?onreveal:undefined} testid="rail-status" problem={status==='failed'||status==='stale'||!!result&&!result.legal} status={status==='checking'?text.checkingGeometry:status==='failed'?text[requestRejected?'railPreviewRequestRejected':'geometryFailed']:status==='stale'?text.railStale:result?result.legal?text.railLegal:text[infrastructure==='accessory'&&result.reason==='accessoryOccupied'?'roadAccessoryOccupied':railwayReasons[result.reason as keyof typeof railwayReasons]??'geometryFailed']:text[point==='from'?'railPickFrom':'railPickTo']}>
    {#if result}<p data-testid="rail-cost">{text.cornerCost}: {BigInt(result.cost).toLocaleString(view.locale)} · {text.railCells}: {result.cells.length}{#if infrastructure!=='road'}{' · '}{text.railPiers}: {result.addedPiers.length}{/if} · {text.railLosses}: {result.losses.length}</p>{/if}
    {#if stationaryTarget}<p>{text.stationaryTarget}: {rowText(stationaryTarget,'group',view.locale)} · {stationaryTarget.variant}</p>{/if}
    {#if infrastructure==='speed'&&(result||coordinateFields)}<p data-testid="speed-membership">{text.speedMembership}: {result ? coordinateFields ? result.cells.map(c=>`${c.position.x}, ${c.position.y}, ${c.position.z}: ${speedNames(c.position)}`).join(' · ') : [...new Set(result.cells.map(c=>speedNames(c.position)))].join(' · ') : text.speedMembershipHint}</p>{/if}
    {#if result}
      {#if coordinateFields}<p data-testid="rail-route">{result.cells[0]?.position.x??result.query.from.x}, {result.cells[0]?.position.y??result.query.from.y}, {result.cells[0]?.position.z??level} → {routeEnd?.x??result.query.to.x}, {routeEnd?.y??result.query.to.y}, {routeEnd?.z??level}{#if infrastructure==='normal'}{' · '}{result.reverseBend?text.railAlternate:text.railSource}{/if}</p>{/if}
      {#if result.cells.some(c=>c.protectedByCar)}<p>{text[infrastructure==='road'?'roadProtected':'railProtected']}</p>{/if}
      {#if coordinateFields}{#if result.losses.length}<details open><summary>{text.railLossDetails}</summary><ScrollFrame style="margin-block:1em"><ul class="rail-losses">{#each result.losses as loss}<li>{text[railwayLossLabels[loss.kind]]}: {loss.position.x}, {loss.position.y}, {loss.position.z} · {text.owner}: {loss.ownerId}{#if loss.supportedOwnerId}{' · '}{text.railwaySupportedOwner}: {loss.supportedOwnerId}{/if}</li>{/each}</ul></ScrollFrame></details>{/if}{/if}
    {/if}
    {#if multiNode&&coordinateFields}<p class="hint" data-testid="rail-nodes">{text.railNodes}: {hasA?1+via.length+(hasB?1:0):0}/10</p>{/if}
    {#if coordinateFields}<p class="hint" data-testid="rail-level-state">{autoLevel?(hasA&&!autoCoordinates?`${text.railLevelDetected}: ${level}`:text.railLevelWaiting):`${text.railLevelManual}: ${level}`}</p>{/if}
    {#snippet actions()}<button class="primary" disabled={blocked||hovering||!hasB||status!=='ready'||!result?.legal||missingDesign} onclick={commit}>{text[wording.confirm]}</button>{/snippet}
  </TaskReview>{/if}
</section>
