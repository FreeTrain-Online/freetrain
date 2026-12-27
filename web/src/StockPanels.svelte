<script lang="ts">
 // Owner direction 27 December 2026: Stock market, Stock holdings and Market news are the
 // pages of one window, as Trains holds its pages. ExAV has two windows (StockMarketForm
 // and the docked StocksWindow); View → Stock holdings opens its page here. Every page
 // stays mounted, so typed units, a review, the sorting and the selections survive a
 // look at another page.
 import {tick} from 'svelte';
 import StockHoldings from './StockHoldings.svelte';
 import StockMarket from './StockMarket.svelte';
 import StockNews from './StockNews.svelte';
 import {messages} from './lib/localization.ts';
 import type {SharesTab} from './lib/game-ui.ts';
 import type {ShellModel,ShellState} from './lib/shell-model.ts';
 let {model,view}:{model:ShellModel;view:ShellState}=$props();
 const text=$derived(messages[view.locale]);
 const pages=[{id:'market',label:'sharesMarket'},{id:'holdings',label:'sharesHoldings'},{id:'news',label:'sharesNews'}] as const satisfies readonly {id:SharesTab;label:keyof typeof messages.en}[];
 let page=$state<SharesTab>('market');
 let market=$state<ReturnType<typeof StockMarket>>(),strip=$state<HTMLElement>();
 export const current=():SharesTab=>page;
 export function enter(next:SharesTab,focus=false){
  page=next;
  if(focus)void tick().then(()=>strip?.querySelector<HTMLElement>('[aria-pressed="true"]')?.focus({preventScroll:true}));
 }
 // Trading counter and a company's link in the news: the pressed button leaves the page,
 // so focus goes to the Stock market button.
 function trade(id:string|undefined){enter('market',true);if(id)market?.select(id);}
 // Escape cancels a review on the page in view before the shell closes the panel.
 export const escape=():boolean=>page==='market'&&!!market?.escape();
</script>
<div class="shares-panels">
 <div class="form-actions shares-pages" role="group" aria-label={text.sharesMarket} bind:this={strip}>
  {#each pages as p (p.id)}<button type="button" data-testid={`shares-page-${p.id}`} aria-pressed={page===p.id} onclick={()=>enter(p.id)}>{text[p.label]}</button>{/each}
 </div>
 <div hidden={page!=='market'}><StockMarket bind:this={market} {model} {view}/></div>
 <div hidden={page!=='holdings'}><StockHoldings {view} onmarket={trade}/></div>
 <div hidden={page!=='news'}><StockNews {view} onselect={trade}/></div>
</div>
<style>
 .shares-panels{display:grid;gap:8px}
</style>
