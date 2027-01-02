<script lang="ts">
  import ScrollFrame from './ScrollFrame.svelte';
  import FleetControllerManager from './FleetControllerManager.svelte';
  import FleetControllerAssignment from './FleetControllerAssignment.svelte';
  import FleetDeploymentControls from './FleetDeploymentControls.svelte';
  import {onDestroy,tick} from 'svelte';
  import {messages} from './lib/localization.ts';
  import type {ShellModel,ShellState} from './lib/shell-model.ts';
  import {MoneyLimitError} from './lib/session-client.ts';
  import type {Position} from './generated/contracts.ts';
  import type {Selection} from './lib/map-renderer.ts';
  import {stocks,stockText,stockAvailable,stockChoices,stockSpeedLabel,stockTripLabel,formationCars,formationTerms,resaleValue,tradeQuery} from './lib/stock-catalog.ts';
  import {trainInformation} from './lib/train-information.ts';
  import CatalogPreview from './CatalogPreview.svelte';
  import FormationPreview from './FormationPreview.svelte';
  import DecisionModal from './DecisionModal.svelte';
  import SearchIcon from './SearchIcon.svelte';
  let {model,view,busy,ondraft,ondiagram,requestNavigation,ontrain,onmove,onoutline,ontab}:{model:ShellModel;view:ShellState;busy:boolean;ontab?:(tab:'purchase'|'owned'|'controllers')=>void;
    /** The train selected on the Owned trains page; the map marks its direction. */
    ontrain:(id:string|undefined)=>void;
    /** Bring the train into view, as the Train information panel does. */
    onmove:(id:string)=>void;
    /** Where a click under the pointer would place the selected train. */
    onoutline:(outline:import('./lib/map-renderer.ts').PlacementOutline|undefined)=>void;
    /** The diagram being set up by clicks on the map. */
    ondiagram:(id:string|undefined)=>void;
    ondraft:(dirty:boolean,canApply:boolean,draft:string)=>void;requestNavigation:(action:()=>void)=>void}=$props();
  // A derived locale keeps a publication from sorting and filtering every train again.
  const locale=$derived(view.locale),text=$derived(messages[locale]), read=$derived(view.read!);
  // P9-03: Rail → 車両配置 / 車両購入 / ダイヤ設定 open this panel on their page.
  export function enter(next:'purchase'|'owned'|'controllers'){
    if(tab===next||submitting)return;
    requestNavigation(()=>{failed=false;if(next==='owned'){trainId=trains[0]?.id??'';dirty=false;}tab=next;});
  }
  let tab=$state<'purchase'|'owned'|'controllers'>('purchase');
  $effect(()=>{ontab?.(tab);}); // P9-03-A12: the strip's train buttons show the open page.
  // P9-10: the browsed train, its length, search and filters are retained shell
  // catalog choices (TrainTradingDialog), so closing the panel keeps them.
  const company=$derived(view.trainCatalog.company),type=$derived(view.trainCatalog.type),search=$derived(view.trainCatalog.query),stockId=$derived(view.trainCatalog.stock);
  let quantity=$state(1),trainId=$state(''),draft=$state(''),draftRevision=$state(''),dirty=$state(false),composing=$state(false);
  let failed=$state(false),moneyLimit=$state(false),submitting=$state(false);
  let deploymentControls=$state<FleetDeploymentControls>(),deploying=$state(false);
  /** A click on the map while the Owned trains page is open. */
  export function pickOnMap(position:Position|undefined,trainId?:string){deploymentControls?.pick(position,trainId);}
  export function hoverOnMap(position?:Position){deploymentControls?.hover(position);}
  let diagramManager=$state<FleetControllerManager>();
  /** A click on the map while a diagram is being set up. */
  export function pickDiagramTarget(picked:Selection|undefined,location:Position|undefined){diagramManager?.pick(picked,location);}
  let ownedTab=$state<HTMLButtonElement>();
  /** The train whose sale is waiting for the player's answer. */
  let selling=$state<string>();
  const disabled=$derived(busy||view.pending||submitting||view.connection!=='ready'||view.role==='observer');
  const stock=$derived(stocks.find(s=>s.id===stockId)??stocks[0]);
  const length=$derived(view.trainCatalog.lengths[stock.id]??stock.lengths[0]);
  const available=$derived(stockAvailable(stock,read));
  const companies=$derived(stockChoices(stocks,'company',locale));
  const ofCompany=$derived(stocks.filter(s=>!company||s.company===company));
  const types=$derived(company?stockChoices(ofCompany,'type',locale):[]);
  const visible=$derived(ofCompany.filter(s=>(!type||s.type===type)&&
    [s.id,...(['company','type','name','author','description'] as const).flatMap(f=>[s[f],stockText(s,f,locale)])].join(' ').toLocaleLowerCase(locale).includes(search.trim().toLocaleLowerCase(locale))));
  const trains=$derived(read.mixed?.fleet?.trains??[]);
  const train=$derived(trains.find(t=>t.id===trainId));
  const conflict=$derived(dirty&&(!train||train.revision!==draftRevision));
  const validName=$derived(!!draft.trim()&&draft.trim().length<=256&&!/[\u0000-\u001f\u007f-\u009f]/u.test(draft));
  const stockName=$derived(`${stockText(stock,'type',locale)} ${stockText(stock,'name',locale)}`);
  const terms=$derived(formationTerms(stock,length));
  // No price for a quantity that cannot be bought, as TrainTradingDialog's "---".
  const total=$derived(terms&&Number.isInteger(quantity)&&quantity>=1&&quantity<=100?BigInt(terms.price)*BigInt(quantity):undefined);
  let tripLabel=$state<Awaited<ReturnType<typeof stockTripLabel>>>(),tripFailed=$state(false),quantityInput=$state<HTMLInputElement>();
  $effect(()=>{const current=tab==='owned'?ownedStock:stock;let active=true;tripLabel=undefined;tripFailed=false;
    if(!current)return;
    void stockTripLabel(current).then(value=>{if(active)tripLabel=value;}).catch(()=>{if(active)tripFailed=true;});
    return ()=>{active=false;};
  });
  const ownedStock=$derived(train?stocks.find(s=>s.id===train.definition.contributionId):undefined);
  // Shown while the train is placed too; only an unplaced train can be sold.
  const salePrice=$derived(train&&ownedStock?resaleValue(ownedStock,train.cars.length,train.purchaseMinute,read.tick):undefined);
  const sellable=$derived(!disabled&&!deploying&&!dirty&&train?.state==='unplaced'&&salePrice!==undefined);
  const ownedCapacity=$derived(train?trainInformation(train)?.normal:undefined);
  $effect(()=>ontrain(tab==='owned'?train?.id:undefined));
  const fmt=(value:string|number)=>new Intl.NumberFormat(locale).format(typeof value==='string'?BigInt(value):value);
  $effect(()=>{if(!dirty){draft=train?.name??'';draftRevision=train?.revision??'';}});
  $effect(()=>ondraft(dirty,!disabled&&!!train&&dirty&&!conflict&&validName&&!composing,draft));
  $effect(()=>{if(trainId&&!trains.some(t=>t.id===trainId)){trainId='';dirty=false;}});
  let epoch:string|undefined;
  $effect(()=>{if(epoch!==read.worldEpoch){epoch=read.worldEpoch;selling=undefined;trainId='';dirty=false;failed=false;}});
  onDestroy(()=>{ondraft(false,false,'');ontrain(undefined);});
  export function discardDraft(){dirty=false;}
  export async function applyDraft(){return rename();}
  // TrainTradingDialog.updatePreview: choosing another train after a purchase starts again at one.
  function selectStock(id:string){model.selectTrain(id);failed=false;if(!quantity)quantity=1;}
  function selectLength(n:number){failed=false;model.setTrainLength(stock.id,n);}
  // TrainTradingDialog.buttonOK_Click buys at once. The server quote first gives a purchase in a running
  // world its 12-hour validity; the price sent is the one on screen, so the player never pays another.
  // Closing the panel does not take back a purchase the player has made.
  async function buy(){
    if(disabled||!available||total===undefined)return;
    const price=String(total);submitting=true;failed=false;moneyLimit=false;
    try{
      const {query}=await model.previewFleetTrade(tradeQuery(read,stock,length,quantity),new AbortController().signal);
      // As in ExAV, zero afterwards prevents an accidental second purchase.
      if(await model.send({kind:'tradeFleet',query,expectedPrice:price})){quantity=0;void tick().then(()=>quantityInput?.focus({preventScroll:true}));}
    }catch(error){failed=true;moneyLimit=error instanceof MoneyLimitError;}
    finally{submitting=false;}
  }
  // TrainPlacementController.executeSell, after 売却しますか？ The price on screen is the one sent, and the server refuses any other.
  async function sell(){
    if(!sellable||!train)return;
    selling=undefined;const id=train.id,price=String(salePrice);submitting=true;failed=false;moneyLimit=false;
    try{
      const {query}=await model.previewFleetTrade({...tradeQuery(read,stock,0,0),action:'sell',definition:null,trainId:id},new AbortController().signal);
      // No other train is selected, so a repeated press cannot sell a second one.
      if(await model.send({kind:'tradeFleet',query,expectedPrice:price})){if(trainId===id)trainId='';void tick().then(()=>ownedTab?.focus({preventScroll:true}));}
    }catch(error){failed=true;moneyLimit=error instanceof MoneyLimitError;}
    finally{submitting=false;}
  }
  async function rename(){
    if(disabled||!train||!dirty||conflict||!validName||composing)return;
    const id=train.id,value=draft,revision=draftRevision;
    const ok=await model.send({kind:'renameFleet',trainId:id,expectedRevision:revision,name:value});
    if(ok&&trainId===id&&draft===value){dirty=false;return true;}
    return false;
  }
</script>
<div class="fleet-controls">
  <div class="form-actions fleet-tabs" role="group" aria-label={text.fleet}>
    <button bind:this={ownedTab} aria-pressed={tab==='owned'} disabled={submitting} onclick={()=>{if(tab!=='owned')requestNavigation(()=>{trainId=trains[0]?.id??'';dirty=false;failed=false;tab='owned';});}}>{text.ownedStock} ({fmt(trains.length)})</button>
    <button aria-pressed={tab==='purchase'} disabled={submitting} onclick={()=>requestNavigation(()=>{failed=false;tab='purchase';})}>{text.stockPurchase}</button>
    <button aria-pressed={tab==='controllers'} disabled={submitting} onclick={()=>requestNavigation(()=>{failed=false;tab='controllers';})}>{text.controllerManager}</button>
  </div>
  {#if tab==='controllers'}
    <FleetControllerManager bind:this={diagramManager} {model} {view} {disabled} {ondiagram}/>
  {:else if tab==='purchase'}
    <div class="fleet-layout">
      <div class="fleet-sidebar">
        <div class="fleet-filters">
          <label class="field">{text.stockCompany}<select aria-label={text.stockCompany} value={company} onchange={event=>model.setTrainSearch({company:event.currentTarget.value})}><option value="">{text.stockAll}</option>{#each companies as c (c.value)}<option value={c.value}>{c.label}</option>{/each}</select></label>
          <label class="field">{text.stockType}<select aria-label={text.stockType} disabled={!company} value={type} onchange={event=>model.setTrainSearch({type:event.currentTarget.value})}><option value="">{text.stockAll}</option>{#each types as t (t.value)}<option value={t.value}>{t.label}</option>{/each}</select></label>
          <label class="field catalog-search fleet-search"><input type="search" aria-label={text.catalogSearch} title={text.catalogSearch} placeholder={text.stockSearch} value={search} oninput={event=>model.setTrainSearch({query:event.currentTarget.value})}/><SearchIcon/></label>
        </div>
        <ScrollFrame><ul class="catalog fleet-catalog" aria-label={text.stockPurchase}>
          {#each visible as item (item.id)}
            <li class="catalog-item" class:catalog-active={stock.id===item.id}>
              <button class="catalog-item-main" aria-pressed={stock.id===item.id} disabled={submitting} onclick={()=>selectStock(item.id)}>
                <CatalogPreview id={formationCars(item,item.lengths[0])[0]} unavailable={text.catalogPreviewUnavailable}/>
                <span><small>{stockText(item,'company',locale)} · {stockText(item,'type',locale)}</small><strong>{stockText(item,'name',locale)}</strong></span>
              </button>
            </li>
          {/each}
        </ul></ScrollFrame>
        {#if !visible.length}<p role="status">{text.stockNoResults}</p>{/if}
      </div>
      <div class="fleet-details">
        <h3>{stockName}</h3>
        <FormationPreview {stock} label={stockName} locale={locale}/>
        <dl class="stock-facts">
          <dt>{text.objectAuthor}</dt><dd>{stockText(stock,'author',locale)}</dd>
          <dt>{text.stockDescription}</dt><dd><ScrollFrame watch={stockText(stock,'description',locale)}><div class="stock-description">{stockText(stock,'description',locale)}</div></ScrollFrame></dd>
          <dt>{text.stockSpeed}</dt><dd>{text[stockSpeedLabel(stock)]}</dd>
          <dt>{text.stockTripRange}</dt><dd data-testid="stock-trip-range">{tripLabel?text[tripLabel]:tripFailed?'—':'…'}</dd>
        </dl>
        <form class="stock-order" onsubmit={event=>{event.preventDefault();void buy();}}>
          <div class="stock-amount">
            <label class="field">{text.stockLength}<select aria-label={text.stockLength} value={length} disabled={submitting} onchange={event=>selectLength(Number(event.currentTarget.value))}>{#each stock.lengths as n}<option value={n}>{fmt(n)}</option>{/each}</select></label>
            <span aria-hidden="true">×</span>
            <label class="field">{text.stockQuantity}<input type="number" min="0" max="100" step="1" required bind:this={quantityInput} bind:value={quantity} oninput={()=>{failed=false;}} disabled={submitting}/></label>
          </div>
          <dl class="stock-facts stock-terms">
            <dt>{text.stockCost}</dt><dd data-testid="stock-total">{total===undefined?'---':`¥${fmt(String(total))}`}</dd>
            <dt>{text.stockCapacity}</dt><dd data-testid="stock-capacity">{total===undefined?'---':text.stockCapacityValue.replace('{count}',fmt(terms!.capacity))}</dd>
          </dl>
          {#if !available}<p role="status">{text.stockUnavailable}</p>{/if}
          <div class="form-actions"><button type="submit" class="primary" disabled={disabled||!available||total===undefined}>{submitting?text.waiting:text.stockBuy}</button></div>
        </form>
      </div>
    </div>
  {:else}
    <div class="fleet-layout fleet-placement">
      <div class="fleet-sidebar">
        {#if !trains.length}<p role="status">{text.stockEmpty}</p>{/if}
        <ScrollFrame><ul class="catalog fleet-owned" aria-label={text.ownedStock}>
          {#each trains as item (item.id)}
            <li class="catalog-item" class:catalog-active={item.id===trainId}><button class="catalog-item-main" aria-pressed={item.id===trainId} disabled={submitting} onclick={()=>{if(item.id!==trainId)requestNavigation(()=>{trainId=item.id;dirty=false;failed=false;});}}>
              <CatalogPreview id={item.cars[0].definition.recipeId} unavailable={text.catalogPreviewUnavailable}/>
              <span><strong>{item.name}</strong><small>#{item.id} · {fmt(item.cars.length)} {text.stockCarsUnit} · {item.state==='unplaced'?text.stockUnplaced:text.stockPlaced}</small></span>
            </button></li>
          {/each}
        </ul></ScrollFrame>
      </div>
      <div class="fleet-details">
        {#if train}
          <form class="fleet-rename" onsubmit={event=>{event.preventDefault();void rename();}}>
            <label class="field">{text.stockName}<input maxlength="256" required value={draft} oncompositionstart={()=>{composing=true;}} oncompositionend={()=>{composing=false;}} oninput={event=>{if(!dirty)draftRevision=train!.revision;dirty=true;draft=event.currentTarget.value;}} disabled={disabled}/></label>
            {#if conflict}<p role="status">{text.stockRenameConflict}</p>{:else if dirty&&!validName}<p role="status">{text.stockRenameInvalid}</p>{/if}
            {#if dirty}<div class="form-actions"><button class="primary" type="submit" disabled={disabled||conflict||!validName||composing}>{text.stockRename}</button><button type="button" disabled={submitting} onclick={()=>{dirty=false;composing=false;}}>{text.resetDraft}</button></div>{/if}
          </form>
          <FleetControllerAssignment {model} {view} targetId={train.id} effectiveLine="whenDifferent" disabled={disabled||dirty}/>
          <!-- TrainPlacementController.onTrainChange: 種類, 速度, 乗車距離, 両数, 定員. -->
          <dl class="stock-facts">
            <dt>{text.stockType}</dt><dd data-testid="owned-type">{ownedStock?`${stockText(ownedStock,'type',locale)} ${stockText(ownedStock,'name',locale)}`:text.stockUnavailable}</dd>
            <dt>{text.stockSpeed}</dt><dd data-testid="owned-speed">{ownedStock?text[stockSpeedLabel(ownedStock)]:'—'}</dd>
            <dt>{text.stockTripRange}</dt><dd data-testid="owned-trip-range">{tripLabel?text[tripLabel]:tripFailed||!ownedStock?'—':'…'}</dd>
            <dt>{text.cars}</dt><dd data-testid="owned-cars">{fmt(train.cars.length)}</dd>
            <dt>{text.stockCapacity}</dt><dd data-testid="owned-capacity">{ownedCapacity===undefined?'—':fmt(ownedCapacity)}</dd>
          </dl>
          <FleetDeploymentControls bind:this={deploymentControls} bind:acting={deploying} {onmove} {onoutline} {model} {view} trainId={train.id} disabled={disabled} unsaved={dirty} placement/>
          <dl class="stock-facts stock-terms"><dt>{text.stockSalePrice}</dt><dd data-testid="owned-sale-price">{salePrice===undefined?'---':`¥${fmt(String(salePrice))}`}</dd></dl>
          <div class="form-actions">
            <button disabled={disabled||deploying||dirty||train.state==='unplaced'} onclick={()=>deploymentControls?.withdraw()}>{text.deploymentWithdraw}</button>
            <button disabled={!sellable} title={train.state==='unplaced'?undefined:text.stockWithdrawFirst} onclick={()=>{selling=train!.id;}}>{text.stockSell}</button>
          </div>
        {/if}
      </div>
    </div>
  {/if}
  {#if failed}<p role="alert">{moneyLimit?text.moneyLimit:tab==='purchase'?text.stockBuyFailed:text.stockSellFailed}</p>{/if}
</div>
{#if train&&selling===train.id}
  <DecisionModal overPanel title={text.stockSellTitle} oncancel={()=>{selling=undefined;}}>
    <p>{text.stockSellConfirm.replace('{price}',salePrice===undefined?'---':`¥${fmt(String(salePrice))}`).replace('{name}',()=>train!.name)}</p>
    {#if train.state!=='unplaced'}<p role="alert">{text.stockWithdrawFirst}</p>{/if}
    {#snippet actions()}<button class="primary" disabled={!sellable} onclick={sell}>{text.stockSell}</button><button onclick={()=>{selling=undefined;}}>{text.cancel}</button>{/snippet}
  </DecisionModal>
{/if}
