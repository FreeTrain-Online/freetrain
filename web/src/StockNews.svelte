<script lang="ts">
 // ECON-D039: the owner-approved market news, newest first; each new entry is also posted
 // to the news ticker (OWNER-MARKET-NEWS-TICKER-2026-12-09). ExAV only wrote the events
 // to its Debug output.
 import {messages} from './lib/localization.ts';
 import {formatGameTime} from './lib/game-time.ts';
 import {isMixedWorld} from './lib/world-identity.ts';
 import {newsNewestFirst,newsParts,publishedMarket} from './lib/stock-market.ts';
 import type {ShellState} from './lib/shell-model.ts';
 let {view,onselect}:{view:ShellState;onselect:(id:string)=>void}=$props();
 const text=$derived(messages[view.locale]),read=$derived(view.read);
 const market=$derived(publishedMarket(read));
 const news=$derived(newsNewestFirst(market));
</script>
<section class="shares-news" aria-label={text.sharesNews} data-testid="shares-news">
 {#if !read||!isMixedWorld(read)}<p role="status">{text.sharesNotMixed}</p>
 {:else if !market}<p role="status">{text.sharesNotOpened}</p>
 {:else if news.length}
  <ol>
   {#each news as n (n.sequence)}
    <li data-sequence={n.sequence} data-event={n.event}>
     <time data-minute={n.minute}>{formatGameTime(n.minute,view.locale)}</time>
     <!-- A company's name in the news is a link to it on the Stock market page. -->
     {#each newsParts(n,view.locale) as parts,i (i)}<span class="news-line">{#each parts as p,j (j)}{#if p.company}<button type="button" class="link" data-testid={`shares-news-company-${p.company}`} onclick={()=>onselect(p.company!)}>{p.text}</button>{:else}{p.text}{/if}{/each}</span>{/each}
    </li>
   {/each}
  </ol>
 {:else}<p data-testid="shares-news-empty">{text.sharesNewsEmpty}</p>{/if}
</section>
<style>
 .shares-news{min-height:240px;border:1px solid var(--border);background:#fff}
 p{margin:0;padding:8px}
 ol{list-style:none;padding:0;margin:0}
 li{display:flex;flex-wrap:wrap;gap:4px 12px;padding:4px 8px;border-block-end:1px solid #d9ddd8}
 time{color:var(--muted);font-variant-numeric:tabular-nums}
 button.link{background:none;border:none;padding:0;text-decoration:underline;color:inherit;cursor:pointer;text-align:start;box-shadow:none;min-width:0;min-height:0;vertical-align:baseline}
</style>
