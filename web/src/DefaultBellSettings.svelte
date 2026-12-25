<script lang="ts">
 // The world's default departure bell (owner request, 25 December 2026; lib/default-bell.ts).
 // It sits in the Sound effects outline in place of the bell preview (owner direction, same
 // day): a shared world rule, unlike the rest of this panel, so only the Owner chooses it.
 // Like the bankruptcy amount, a choice applies at once against the bell shown, and a
 // refused one falls back to the current bell.
 import {tick} from 'svelte';
 import {messages} from './lib/localization.ts';
 import {bundledProfiles} from './lib/content-profiles.ts';
 import {defaultBellAvailable,defaultBellId,platformBell} from './lib/default-bell.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import BellControls from './BellControls.svelte';
 let {model,view,volume}:{model:ShellModel;view:ShellState;volume:number}=$props();
 const text=$derived(messages[view.locale]);
 const available=$derived(defaultBellAvailable(view.read));
 const current=$derived(defaultBellId(view.read));
 const owner=$derived(view.role==='owner');
 // The bell being applied, shown until the server answers.
 let sending=$state<string>(),section=$state<HTMLElement>();
 const editable=$derived(available&&owner&&view.connection==='ready'&&!view.pending&&sending===undefined);
 async function choose(value:string){
  const bells=bundledProfiles.stationProfile.bells,expected=platformBell(bells,current)?.bell,bell=platformBell(bells,value)?.bell;
  if(!expected||!bell)return;
  // The drop-down is disabled meanwhile, which drops the keyboard focus.
  const focused=document.activeElement;
  sending=value;
  await model.send({kind:'configureDefaultBell',expected,bell});
  sending=undefined;
  await tick();
  if(document.activeElement===document.body&&focused instanceof HTMLElement&&section?.contains(focused))focused.focus();
 }
</script>
<div bind:this={section} data-testid="default-bell-settings">
 {#if !available}<p role="status" data-testid="default-bell-unavailable">{text.defaultBellUnavailable}</p>
 {:else}
  <BellControls locale={view.locale} label={text.defaultBell} selected={sending??current} disabled={!editable} {volume} onchange={value=>void choose(value)}/>
  {#if !owner}<p role="status" data-testid="default-bell-owner-only">{text.defaultBellOwnerOnly}</p>{/if}
 {/if}
</div>
