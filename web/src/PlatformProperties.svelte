<script lang="ts">
 import {onDestroy,untrack,type Snippet} from 'svelte';
 import WidePlatformLanes from './WidePlatformLanes.svelte';
 import BellControls from './BellControls.svelte';
 import {messages} from './lib/localization.ts';
 import {platformHostKey,platformPropertiesQuery,resolvedPlatformStation} from './lib/platform-properties.ts';
 import {defaultBellId,ownBellId,platformBell} from './lib/default-bell.ts';
 import {bundledProfiles} from './lib/content-profiles.ts';
 const profile = bundledProfiles.stationProfile;
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 // Everything here saves by itself: the shared name field when it loses focus, the connection and the bell when picked.
 let {model,view,id,disabled,nameField,onremove}:{model:ShellModel;view:ShellState;id:string;disabled:boolean;nameField:Snippet;onremove:()=>void}=$props();
 const text=$derived(messages[view.locale]);
 const platform=$derived(view.read?.mixed?.stationGraph?.platforms.find(p=>p.id===id));
 let hosts=$state.raw<string[]>(),failed=$state(false);
 // A pick shows at once; when its save ends, the world's own value shows again, also after a refusal.
 let picked=$state.raw<{host?:string;bell?:string}>({});
 const host=$derived(picked.host??platform?.hostId??''),bell=$derived(picked.bell??(platform?ownBellId(platform):''));
 let request:AbortController|undefined;
 const hostKey=$derived(platformHostKey(view.read,id)),connected=$derived(view.connection==='ready');
 // The connection is the one place that names the station, so a platform shows the station behind it.
 function hostName(host:string){
  const own=view.read?.mixed?.stationGraph?.platforms.find(p=>p.id===host),station=resolvedPlatformStation(view.read,host);
  return own?`${own.name} · ${host} → ${station?.name??text.platformNoHost}`:`${station?.name??text.unavailableObject} · ${host}`;
 }
 // The list stays in place while it is read again; it is never emptied under the pointer.
 async function readHosts(){
  request?.abort();const current=request=new AbortController(),read=view.read,p=platform;if(!read||!p)return;
  try{const result=await model.platformProperties(platformPropertiesQuery(read,p),current.signal);if(request===current){hosts=result.candidates.map(c=>c.id);failed=false;}}
  catch{if(request===current&&!current.signal.aborted)failed=true;}
 }
 async function pickHost(value:string){
  picked={...picked,host:value};await model.savePlatform(id,{hostId:value||null});
  if(picked.host===value)picked={...picked,host:undefined};
 }
 async function pickBell(value:string){
  const choice=platformBell(profile.bells,value);if(!choice)return;
  picked={...picked,bell:value};await model.savePlatform(id,{bell:choice});
  if(picked.bell===value)picked={...picked,bell:undefined};
 }
 $effect(()=>{if(hostKey&&connected)untrack(()=>void readHosts());});
 onDestroy(()=>{request?.abort();request=undefined;});
</script>
<section aria-label={text.platformProperties} class="platform-properties" data-testid="platform-properties" data-platform-id={id}>
 <p data-testid="railway-component">{text.platformTab}</p>
 {#if !platform?.hostId}<p role="status" data-testid="platform-disconnected">{text.platformDisconnected}</p>{/if}
 {@render nameField()}
 <fieldset disabled={disabled||!platform}>
 <label class="field">{text.platformHost}<select aria-label={text.platformHost} value={host} onchange={e=>void pickHost(e.currentTarget.value)} disabled={!hosts}>
 <option value="">{text.platformNoHost}</option>
 {#if host&&!hosts?.includes(host)}<option value={host}>{hostName(host)}</option>{/if}
 {#each hosts??[] as c(c)}<option value={c}>{hostName(c)}</option>{/each}
 </select></label>
 <BellControls locale={view.locale} selected={bell} fallback={defaultBellId(view.read)} {disabled} onchange={value=>void pickBell(value)}/>
 </fieldset>
 {#if failed}<p role="status">{text.geometryFailed}</p><button type="button" onclick={readHosts}>{text.retryNow}</button>{/if}
 {#if platform?.kind==='wide'}<WidePlatformLanes {model} {view} {id} {disabled}/>{/if}
 <button disabled={disabled||!platform} onclick={onremove}>{text.platformRemove}</button>
</section>
