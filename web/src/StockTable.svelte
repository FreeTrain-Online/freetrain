<script lang="ts" module>
 import type {StockCompany,StockSortValue} from './lib/stock-market.ts';
 export interface StockColumn {key:string;label:string;text:(c:StockCompany)=>string;sort:(c:StockCompany)=>StockSortValue;
  /** Text starts at the row's start edge and is cut with an ellipsis; numbers end-align. */
  words?:boolean;tone?:(c:StockCompany)=>number|bigint}
</script>
<script lang="ts">
 // ExAV StocksListHelper's list, shared by StockMarketForm and StocksWindow: a flat,
 // full-row-select list in company ID order whose headings sort it (onColumnClick:
 // text ascending, numbers descending). Pressing the same heading again reverses the
 // order, which the source cannot do. The hidden ID column is the row's data attribute.
 import type {Snippet} from 'svelte';
 import type {Locale} from './lib/localization.ts';
 import {nextSort,sortStocks,type StockSort} from './lib/stock-market.ts';
 let {companies,columns,locale,caption,testid,rowTestid,selected,onselect,foot}:{companies:readonly StockCompany[];columns:readonly StockColumn[];locale:Locale;
  caption:string;testid:string;rowTestid:string;selected?:string;onselect:(id:string)=>void;foot?:Snippet}=$props();
 let sort=$state.raw<StockSort>();
 let body=$state<HTMLElement>();
 // A company selected elsewhere (Trading counter, a news link) comes into view in the list.
 $effect(()=>{if(selected)body?.querySelector(`tr[data-id="${CSS.escape(selected)}"]`)?.scrollIntoView({block:'nearest'});});
 const rows=$derived(sortStocks(companies,columns.find(c=>c.key===sort?.key)?.sort,!!sort?.descending,locale));
</script>
<table data-testid={testid}>
 <caption class="visually-hidden">{caption}</caption>
 <thead><tr>
  {#each columns as column (column.key)}
   <th scope="col" class:words={column.words} aria-sort={sort?.key===column.key?(sort.descending?'descending':'ascending'):undefined}><button type="button" data-testid={`${testid}-sort-${column.key}`}
    onclick={()=>{sort=nextSort(sort,column.key,!column.words);}}>{column.label}{#if sort?.key===column.key}<span aria-hidden="true"> {sort.descending?'▾':'▴'}</span>{/if}</button></th>
  {/each}
 </tr></thead>
 <tbody bind:this={body}>
  {#each rows as c (c.id)}
   <!-- The row is a larger pointer target for the button in its first cell. -->
   <!-- svelte-ignore a11y_click_events_have_key_events a11y_no_noninteractive_element_interactions -->
   <tr data-id={c.id} class:selected={selected===c.id} onclick={()=>onselect(c.id)}>
    {#each columns as column,i (column.key)}
     {@const tone=column.tone?.(c)??0}
     {#if i===0}<th scope="row" class="words" data-column={column.key}><button type="button" data-testid={`${rowTestid}-${c.id}`} title={column.text(c)} aria-pressed={selected===c.id}>{column.text(c)}</button></th>
     {:else}<td class:words={column.words} class:up={tone>0} class:down={tone<0} data-column={column.key} title={column.words?column.text(c):undefined}>{column.text(c)}</td>{/if}
    {/each}
   </tr>
  {/each}
 </tbody>
 {#if foot}<tfoot>{@render foot()}</tfoot>{/if}
</table>
<style>
 table{width:100%;border-collapse:separate;border-spacing:0;font-variant-numeric:tabular-nums}
 th,td,table :global(tfoot :is(th,td)){padding:0 6px;text-align:end;white-space:nowrap;border-block-end:1px solid #d9ddd8}
 th:not(:last-child),td:not(:last-child){border-inline-end:1px solid #d9ddd8}
 .words{max-width:13em;overflow:hidden;text-overflow:ellipsis;text-align:start}
 td.words{max-width:8em}
 thead th{position:sticky;inset-block-start:0;z-index:1;padding:0;background:var(--ui-window-background);border-color:var(--border);vertical-align:bottom}
 button{display:block;width:100%;min-width:0;min-height:24px;padding:0;border:0;background:none;box-shadow:none;text-align:inherit}
 thead button{padding:2px 6px;white-space:normal;overflow-wrap:normal;word-break:keep-all;font-weight:400}
 thead button:focus-visible,tbody button:focus-visible{outline-offset:-2px}
 tbody th{font-weight:400}
 tbody button{overflow:hidden;text-overflow:ellipsis}
 /* Clears the sticky headings when a row is scrolled into view. */
 tbody tr{cursor:pointer;scroll-margin-block:48px 28px}
 tbody tr:hover :is(th,td){background:#eef3f0}
 tbody tr.selected :is(th,td){background:var(--ui-button-primary);color:#fff}
 .up{color:var(--chart-up,#2563eb)}
 .down{color:var(--chart-down,#dc2626)}
 table :global(tfoot :is(th,td)){position:sticky;inset-block-end:0;background:var(--ui-window-background);border-block:1px solid var(--border);font-weight:700}
 .visually-hidden{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
 @media (pointer:coarse){button{min-height:44px}}
</style>
