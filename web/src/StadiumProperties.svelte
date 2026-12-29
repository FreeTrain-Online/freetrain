<script lang="ts">
 import {formatMonthDay} from './lib/game-time.ts';
 // P8-19 stadium properties: ExAV StadiumPropertyDialog (サッカースタジアム), opened by
 // StadiumStructure.onClick. Source order: stadium and team names, 最近の対戦成績
 // (date, opponent, score, attendance), 今後の対戦予定 (date, opponent), チーム運営
 // (チームPR強化 and チーム戦力補強, 10,000,000 each) and 今シーズン対戦成績, then OK
 // and キャンセル. Adapted for shared time (ECON-D029, D031): the panel never pauses;
 // OK sends both names fenced on the names the draft was edited from, so game phases
 // never stale it; reinforce and PR review the server's stadium quote and send only
 // on Confirm. Strength and popularity are shown (the source keeps them hidden).
 // Original authors, LGPL-2.1-or-later.
 import {onDestroy,untrack} from 'svelte';
 import {messages,interpolate} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {economyQuery,currentEconomyDraft} from './lib/economy-edit.ts';
 import {gameScore,investedLevel,maximumStadiumName,nameBasis,opponentName,publishedStadium,recentGames,renameCommand,
  sameBasis,seasonRecord,stadiumNameValue,upcomingGames,type NameBasis} from './lib/stadium-properties.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 import type {EconomyPreview} from './generated/contracts.ts';
 let {model,view,id,disabled,ondraft}:{model:ShellModel;view:ShellState;id:string;disabled:boolean;ondraft:(dirty:boolean,canApply:boolean,draft:string)=>void}=$props();
 const text=$derived(messages[view.locale]);
 const stadium=$derived(publishedStadium(view.read,id));
 const blocked=$derived(disabled||view.pending||view.connection!=='ready'||view.role==='observer'||view.feedback==='unresolved');

 // ---- Names (OK / キャンセル) -------------------------------------------------
 let basis=$state.raw<NameBasis>({stadiumName:null,teamName:null});
 let stadiumDraft=$state(''),teamDraft=$state(''),dirty=$state(false),composing=$state(false),submitting=$state(false);
 let nameStatus=$state<'idle'|'applied'|'stale'|'invalid'|'rejected'>('idle');
 const stadiumValue=$derived(stadiumNameValue(stadiumDraft)),teamValue=$derived(stadiumNameValue(teamDraft));
 const valid=$derived(stadiumValue.valid&&teamValue.valid);
 // Only a rename changes the names: game phases, decay and investments never stale a draft.
 const stale=$derived(dirty&&!!stadium&&!sameBasis(basis,nameBasis(stadium)));
 const canApply=$derived(!blocked&&!submitting&&!composing&&dirty&&!!stadium&&!stale&&valid);
 function follow(){const s=stadium;if(!s)return;basis=nameBasis(s);stadiumDraft=s.stadiumName??'';teamDraft=s.teamName??'';}
 $effect(()=>{const s=stadium;if(s&&!dirty&&!submitting)untrack(()=>{if(!sameBasis(basis,nameBasis(s))||stadiumDraft!==(s.stadiumName??'')||teamDraft!==(s.teamName??''))follow();});});
 function edit(){dirty=true;nameStatus='idle';}
 export function discardDraft(){dirty=false;nameStatus='idle';follow();}
 export async function applyDraft():Promise<boolean>{
  const s=stadium;if(!canApply||!s)return false;
  submitting=true;
  const accepted=await model.send(renameCommand(id,basis,stadiumDraft,teamDraft));
  submitting=false;
  if(accepted){
   basis={stadiumName:stadiumValue.value,teamName:teamValue.value};
   stadiumDraft=basis.stadiumName??'';teamDraft=basis.teamName??'';dirty=false;nameStatus='applied';
   return true;
  }
  nameStatus=view.feedback==='staleRevision'?'stale':view.feedback==='invalidInput'?'invalid':'rejected';
  return false;
 }
 $effect(()=>ondraft(dirty,canApply,[stadiumDraft,teamDraft].filter(Boolean).join(' · ')));

 // ---- Team management (reinforce / doPR) ------------------------------------
 type Action='publicize'|'reinforce';
 type Review={action:Action;preview:EconomyPreview;from:number;to:number};
 let review=$state.raw<Review>(),phase=$state<'idle'|'checking'|'stale'|'failed'|'done'|'rejected'>('idle'),done=$state<Action>();
 let version=0,request:AbortController|undefined,investing=$state(false);
 function clearReview(next:typeof phase='idle'){version++;request?.abort();review=undefined;phase=next;}
 async function check(action:Action){
  clearReview();const read=view.read;if(blocked||!read)return;
  const query=economyQuery(read,'stadium',id);if(!query){phase='stale';return;}
  const target=++version;request=new AbortController();phase='checking';
  try{
   const preview=await model.previewEconomy(query,request.signal);
   if(target!==version)return;
   const s=preview.stadium!;const from=action==='reinforce'?s.strength:s.popularity;
   review={action,preview,from,to:investedLevel(from)};phase='idle';
   queueMicrotask(()=>document.getElementById('stadium-invest-confirm')?.focus());
  }catch{if(target===version)phase='failed';}
 }
 async function confirm(){
  const r=review;if(!r||blocked||investing)return;
  const target=version;investing=true;
  const accepted=await model.send({kind:'investStadium',query:r.preview.query,action:r.action,expectedCost:r.preview.amount});
  investing=false;if(target!==version)return;
  clearReview(accepted?'done':view.feedback==='staleRevision'?'stale':'rejected');
  if(accepted)done=r.action;
  queueMicrotask(()=>document.getElementById(`stadium-${r.action}`)?.focus());
 }
 export function escape():boolean{
  if(!review&&phase!=='checking')return false;
  const action=review?.action;clearReview();
  if(action)queueMicrotask(()=>document.getElementById(`stadium-${action}`)?.focus());
  return true;
 }
 // The quote's fingerprint is the cost: a game day keeps the review; an expired
 // quote or a removed stadium withdraws it, as do a lost connection or role.
 $effect(()=>{
  const read=view.read,r=review;
  if(r&&!investing&&(!read||!currentEconomyDraft(read,r.preview.query)))untrack(()=>clearReview('stale'));
  if(r&&(view.connection!=='ready'||view.role==='observer'))untrack(()=>clearReview());
 });
 onDestroy(()=>{version++;request?.abort();ondraft(false,false,'');});

 const money=(v:string|bigint)=>formatMoney(v,view.locale);
 const record=$derived(stadium?seasonRecord(stadium):undefined);
 const recent=$derived(stadium?recentGames(stadium):[]),upcoming=$derived(stadium?upcomingGames(stadium):[]);
 const number=(n:number)=>n.toLocaleString(view.locale);
 const nameText=$derived(nameStatus==='applied'?text.stadiumNamesApplied:nameStatus==='stale'||stale?text.stadiumNamesStale:
  nameStatus==='invalid'||!valid?text.stadiumNamesInvalid:nameStatus==='rejected'?text[view.feedback as keyof typeof text]??'':'');
 const investText=$derived(phase==='checking'?text.stadiumChecking:phase==='stale'?text.stadiumInvestStale:phase==='failed'?text.stadiumInvestFailed:
  phase==='done'?(done==='reinforce'?text.stadiumReinforced:text.stadiumPublicized):phase==='rejected'?text[view.feedback as keyof typeof text]??'':'');
</script>
{#if stadium}
<section class="stadium-properties" aria-label={text.stadiumProperties} data-testid="stadium-properties">
 <form id="stadium-names-form" onsubmit={e=>{e.preventDefault();void applyDraft();}}>
  <fieldset disabled={disabled||!stadium}>
   <label class="field">{text.stadiumNameLabel}<input data-testid="stadium-name" maxlength={maximumStadiumName*2} value={stadiumDraft} readonly={view.role==='observer'}
    oninput={e=>{stadiumDraft=e.currentTarget.value;edit();}} oncompositionstart={()=>{composing=true;}} oncompositionend={()=>{composing=false;}} onblur={()=>{composing=false;}}
    onkeydown={e=>{if(e.key==='Enter'&&(e.isComposing||e.keyCode===229||composing))e.preventDefault();}}/></label>
   <label class="field">{text.stadiumTeamLabel}<input data-testid="stadium-team" maxlength={maximumStadiumName*2} value={teamDraft} readonly={view.role==='observer'}
    oninput={e=>{teamDraft=e.currentTarget.value;edit();}} oncompositionstart={()=>{composing=true;}} oncompositionend={()=>{composing=false;}} onblur={()=>{composing=false;}}
    onkeydown={e=>{if(e.key==='Enter'&&(e.isComposing||e.keyCode===229||composing))e.preventDefault();}}/></label>
  </fieldset>
  <p class="hint">{dirty?text.draft:text.stadiumNamesHelp}</p>
  <p role="status" data-testid="stadium-names-status">{nameText}</p>
  <div class="form-actions">
   <button type="submit" class="primary" data-testid="stadium-ok" disabled={!canApply}>{text.stadiumOk}</button>
   <button type="button" data-testid="stadium-cancel" disabled={!dirty||submitting} onclick={discardDraft}>{text.stadiumCancel}</button>
  </div>
 </form>

 <dl class="details">
  <div><dt>{text.stadiumStrength}</dt><dd data-testid="stadium-strength">{interpolate(text.stadiumLevelValue,{value:stadium.strength})}</dd></div>
  <div><dt>{text.stadiumPopularity}</dt><dd data-testid="stadium-popularity">{interpolate(text.stadiumLevelValue,{value:stadium.popularity})}</dd></div>
 </dl>
 <p data-testid="stadium-record">{interpolate(text.stadiumSeasonRecord,record!)}</p>

 <h3 id="stadium-recent">{text.stadiumRecentResults}</h3>
 {#if recent.length}
 <table class="stadium-games" aria-labelledby="stadium-recent" data-testid="stadium-recent">
  <thead><tr><th scope="col">{text.stadiumDate}</th><th scope="col">{text.stadiumOpponent}</th><th scope="col">{text.stadiumScore}</th><th scope="col" class="number">{text.stadiumAttendance}</th></tr></thead>
  <tbody>{#each recent as g (g.id)}<tr data-game={g.id}><td>{formatMonthDay(g.dateMinute,view.locale)}</td><td>{opponentName(g.opponent,view.locale)}</td><td class="score">{gameScore(g)}</td><td class="number">{number(g.result!.audience)}</td></tr>{/each}</tbody>
 </table>
 {:else}<p data-testid="stadium-recent-empty">{text.stadiumNoResults}</p>{/if}

 <h3 id="stadium-upcoming">{text.stadiumUpcoming}</h3>
 {#if upcoming.length}
 <table class="stadium-games" aria-labelledby="stadium-upcoming" data-testid="stadium-upcoming">
  <thead><tr><th scope="col">{text.stadiumDate}</th><th scope="col">{text.stadiumOpponent}</th></tr></thead>
  <tbody>{#each upcoming as g (g.id)}<tr data-game={g.id}><td>{formatMonthDay(g.dateMinute,view.locale)}</td><td>{opponentName(g.opponent,view.locale)}</td></tr>{/each}</tbody>
 </table>
 {:else}<p data-testid="stadium-upcoming-empty">{text.stadiumNoUpcoming}</p>{/if}

 <fieldset class="stadium-management">
  <legend>{text.stadiumManagement}</legend>
  <div class="form-actions">
   <button type="button" id="stadium-publicize" data-testid="stadium-publicize" disabled={blocked||phase==='checking'||!!review} onclick={()=>check('publicize')}>{text.stadiumPublicize}</button>
   <button type="button" id="stadium-reinforce" data-testid="stadium-reinforce" disabled={blocked||phase==='checking'||!!review} onclick={()=>check('reinforce')}>{text.stadiumReinforce}</button>
  </div>
  {#if review}
   {@const r=review}
   <div class="stadium-review" role="group" aria-labelledby="stadium-review-text" data-testid="stadium-review" data-action={r.action}>
    <p id="stadium-review-text">{interpolate(r.action==='reinforce'?text.stadiumReviewReinforce:text.stadiumReviewPublicize,{cost:money(r.preview.amount),from:r.from,to:r.to})}</p>
    {#if r.from===100}<p data-testid="stadium-review-cap">{text.stadiumReviewAtCap}</p>{/if}
    <div class="form-actions">
     <button type="button" class="primary" id="stadium-invest-confirm" data-testid="stadium-invest-confirm" disabled={blocked||investing} onclick={confirm}>{text.stadiumConfirmInvest}</button>
     <button type="button" data-testid="stadium-invest-cancel" disabled={investing} onclick={()=>escape()}>{text.stadiumCancel}</button>
    </div>
   </div>
  {/if}
  <p role="status" data-testid="stadium-invest-status">{investText}</p>
 </fieldset>
</section>
{/if}

<style>
 .stadium-games{width:100%;border-collapse:collapse;margin:.25rem 0 .75rem}
 .stadium-games th,.stadium-games td{padding:.15rem .4rem;text-align:start;border-bottom:1px solid var(--border,currentColor)}
 .stadium-games .number{text-align:end}
 .stadium-games .score{text-align:center}
 .stadium-management{margin:.5rem 0}
 .stadium-review{border:1px solid var(--border,currentColor);border-radius:.4rem;padding:.5rem .75rem;margin:.5rem 0}
</style>
