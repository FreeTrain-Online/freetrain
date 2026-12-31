<script lang="ts">
  import ScrollFrame from './ScrollFrame.svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { catalogCategories, catalogBrowsableCategories, catalogItems, cityDesigns, genericVariant, catalogTree, catalogNodePath, catalogVariantFilter, prunedCatalogTree, allCatalogFilter, visibleCatalogItems, signalDirections, type SignalDirection, type CatalogCategory, type CatalogFilter, type CatalogItem } from './lib/building-catalog.ts';
  import { bundledCatalog } from './lib/bundled-catalog.ts';
  import {cityCatalogChoice,fixedCityDefinition,halfDiamondSvgPoints,type CityCatalogChoice} from './lib/fixed-city-edit.ts';
  import {compactPlacement} from './lib/compact-placement.svelte.ts';
  import CatalogPreview from './CatalogPreview.svelte';
  import CatalogTree from './CatalogTree.svelte';
  import SearchIcon from './SearchIcon.svelte';
  import { untrack } from 'svelte';
  let { locale: localeProp, category, selections: selectionsProp, signalDirection: signalDirectionProp, platformDirection: platformDirectionProp = 2, randomDesign: randomDesignProp = false, cityChoices: cityChoicesProp, queries: queriesProp, filters, treeOpen = $bindable(false), reveal = 0, pending: pendingProp, onquery, onfilter, oncategory, onselect, oncitychoice, onrandomdesign, onrandomize, onreduce, task = false, onclose }:
    { locale: Locale; category: CatalogCategory; selections: Record<CatalogCategory, string>; signalDirection: SignalDirection; platformDirection?: SignalDirection; randomDesign?: boolean; pending: boolean;cityChoices:Record<string,CityCatalogChoice>;queries:Record<CatalogCategory,string>;filters:Record<CatalogCategory,CatalogFilter>;treeOpen?:boolean;reveal?:number;onquery:(category:CatalogCategory,query:string)=>void;onfilter:(category:CatalogCategory,group:string,subgroup?:string)=>void;
      oncategory: (category: CatalogCategory) => void; onselect: (category: CatalogCategory, id: string, direction?: SignalDirection, /** Go on to the map. */ place?: boolean) => void;
      oncitychoice?: (id: string, patch: Partial<CityCatalogChoice>) => void;
      onrandomdesign?: (enabled: boolean) => void; onrandomize?: (designs: string[]) => void; /** A phone shrinks the catalog to its strip. */ onreduce?: () => void; /** A task card is open, whose options the strip can show. */ task?: boolean; onclose: () => void } = $props();
  // The shell replaces its view on every publication. A derived value stops an unchanged member
  // from invalidating the catalog's lists and cards.
  const locale = $derived(localeProp), selections = $derived(selectionsProp), cityChoices = $derived(cityChoicesProp), queries = $derived(queriesProp);
  const signalDirection = $derived(signalDirectionProp), platformDirection = $derived(platformDirectionProp);
  const randomDesign = $derived(randomDesignProp), pending = $derived(pendingProp);
  const text = $derived(messages[locale]);
  let content = $state.raw<Awaited<ReturnType<typeof bundledCatalog>>>();
  $effect(() => { let active = true; void bundledCatalog().then(value => { if (active) content = value; }); return () => { active = false; }; });
  const itemsByCategory = $derived(Object.fromEntries(catalogCategories.map(c => [c.id, catalogItems(c.id, locale, content, { cityChoices, platformDirection })])) as Record<CatalogCategory, CatalogItem[]>);
  const items = $derived(itemsByCategory[category]);
  // The taxonomy spans construction tools. A broad node collects matching cards
  // from every plugin family; each card still activates its own tool.
  const tree = $derived(catalogTree(locale, c => itemsByCategory[c],
    Object.fromEntries(catalogCategories.map(c => [c.id, queries[category]]))));
  const chosenVariant = $derived(items.flatMap(i => i.variants).find(v => v.id === selections[category]));
  const currentNode = $derived(chosenVariant ? catalogVariantFilter(chosenVariant, tree, category).group : tree[0]?.id);
  let browsedNode = $state<string>();
  const selectedNode = $derived(browsedNode && catalogNodePath(tree,browsedNode).length ? browsedNode : currentNode ?? '');
  const selectedEntry = $derived(catalogNodePath(tree,selectedNode).at(-1));
  const selectedFilter = $derived(selectedEntry?.filter ?? allCatalogFilter);
  const visible = $derived(catalogBrowsableCategories.filter(({id}) => !selectedEntry?.category || selectedEntry.category===id).flatMap(({id}) =>
    visibleCatalogItems(itemsByCategory[id],selectedFilter,queries[category],locale).map(item => ({category:id,item}))));
  const total = $derived(catalogBrowsableCategories.filter(({id}) => !selectedEntry?.category || selectedEntry.category===id).reduce((sum,{id}) => sum + visibleCatalogItems(itemsByCategory[id],selectedFilter,'',locale).length,0));
  // Thousands of cards cost style and layout on every frame: add a page as the list's end nears.
  const pageSize = 60;
  let limit = $state(pageSize), more = $state<HTMLElement>(), list = $state<HTMLElement>();
  const listKey = $derived(`${selectedNode}\n${queries[category]}\n${locale}`);
  $effect.pre(() => { void listKey; untrack(() => { limit = pageSize; if (list) list.scrollTop = 0; }); });
  const shownCards = $derived(visible.slice(0, limit));
  $effect(() => {
    if (!more || typeof IntersectionObserver === 'undefined') return;
    void limit;
    const observer = new IntersectionObserver(entries => { if (entries.some(e => e.isIntersecting)) limit += pageSize; }, { root: list, rootMargin: '1200px' });
    observer.observe(more);
    return () => observer.disconnect();
  });
  const shownTree = $derived(prunedCatalogTree(tree, selectedNode));
  let catalogTreeView = $state<ReturnType<typeof CatalogTree>>();
  export function focusTree() { return catalogTreeView?.focusSelected(); }
  // A task opening its category shows its current choice: a source group that
  // hides it widens to the whole category.
  // Only a new reveal request does this, never the user choosing a node; it waits
  // for the content when the choice is a city building.
  let revealed = 0;
  $effect(() => {
    const variant = chosenVariant;
    if (!reveal || reveal === revealed || !variant) return;
    revealed = reveal;
    untrack(() => { browsedNode = category; });
  });
  // Directions offered inline by a card (signals, platforms and half-voxel fronts).
  const directionOf = (cardCategory: CatalogCategory, active: boolean) => cardCategory === 'platform' ? platformDirection : active ? signalDirection : 0;
  const halfSides = ['back', 'fore'] as const;
  // A phone goes to the map as soon as a card is pressed. Back in the catalog, changing the chosen
  // card's options leaves it open: "Place on map" returns.
  const hasOptions = (cardCategory: CatalogCategory, item: CatalogItem, id: string) => item.variants.length > 1
    || ['signal', 'platform', 'passage', 'speed', 'car'].includes(cardCategory)
    || cardCategory === 'city' && ['half', 'variable'].includes(fixedCityDefinition(id)?.kind ?? '');
  // The strip shows what the open task places.
  const chosenItem = $derived(items.find(item => item.variants.some(variant => variant.id === selections[category])));
  // Back from the strip, the list shows the chosen card.
  let wasMinimized = false;
  $effect(() => {
    const back = wasMinimized && !compactPlacement.minimized;
    wasMinimized = compactPlacement.minimized;
    if (back) list?.querySelector('.catalog-active')?.scrollIntoView({ block: 'nearest' });
  });
</script>
{#snippet options(cardCategory: CatalogCategory, item: CatalogItem, chosen: CatalogItem['variants'][number])}
  {@const half = cardCategory === 'city' && fixedCityDefinition(chosen.id)?.kind === 'half' ? fixedCityDefinition(chosen.id) : undefined}
  {@const choice = cardCategory === 'city' ? cityCatalogChoice(chosen.id, cityChoices) : undefined}
  {@const generic = cardCategory === 'city' ? chosen.generic : undefined}
  {#if generic}
    <!-- MultiSelectorController: a color selector and a direction (sprite) selector per GenericStructure. -->
    {#each [{ key: 'color', label: text.catalogGenericColor, count: generic.colors, current: generic.color }, { key: 'sprite', label: text.catalogGenericFacing, count: generic.sprites, current: generic.sprite }] as row (row.key)}
      {#if row.count > 1}
        <div class="catalog-options" role="group" aria-label={`${item.title} · ${row.label}`}>
          <span class="hint">{row.label}</span>
          <div class="catalog-option-buttons">
            {#each Array.from({ length: row.count }, (_, i) => i) as index}
              {@const target = genericVariant(item, chosen, { [row.key]: index })}
              <button aria-pressed={row.current === index} disabled={pending || !target} data-catalog-variant={target}
                onclick={() => target && onselect(cardCategory, target)}>{(index + 1).toLocaleString(locale)}</button>
            {/each}
          </div>
        </div>
      {/if}
    {/each}
  {:else if item.variants.length > 1}
    <div class="catalog-options" role="group" aria-label={`${item.title} · ${text.catalogVariants}`}>
      <div class="catalog-option-buttons">
        {#each item.variants as variant (variant.id)}
          <button aria-label={variant.title} title={`${variant.title} · ${variant.detail}`} aria-pressed={chosen.id === variant.id} data-catalog-variant={variant.id} disabled={pending} onclick={() => onselect(cardCategory, variant.id)}>{variant.label}</button>
        {/each}
      </div>
    </div>
  {/if}
  {#if half && choice}
    <div class="catalog-options" role="group" aria-label={`${item.title} · ${text.cityHalfSide}`}>
      <span class="hint">{text.cityHalfSide}</span>
      <div class="catalog-option-buttons">
        {#each halfSides.filter(s => half.halfVariants.some(v => v.side === (s === 'fore' ? 1 : 0))) as side}
          <button aria-pressed={choice.side === side} disabled={pending} onclick={() => {
            // Keep a front direction the chosen side supports (halfvoxel ControllerForm).
            const fits = (d: number) => half.halfVariants.some(v => v.side === (side === 'fore' ? 1 : 0) && v.direction === d && v.color === choice.color);
            const direction = fits(choice.direction) ? choice.direction : (signalDirections.find(d => fits(d.value))?.value ?? choice.direction);
            oncitychoice?.(chosen.id, { side, direction }); onselect(cardCategory, chosen.id);
          }}><svg class="half-diamond-icon" viewBox="0 0 20 12" aria-hidden="true"><polygon points="10,1 19,6 10,11 1,6" fill="none" stroke="currentColor" stroke-width="1.2"/><polygon points={halfDiamondSvgPoints(choice.direction,side)} fill="currentColor" fill-opacity="0.72"/></svg>{text[side === 'fore' ? 'cityHalfFore' : 'cityHalfBack']}</button>
        {/each}
      </div>
    </div>
    <div class="catalog-options" role="group" aria-label={`${item.title} · ${text.cityHalfDirection}`}>
      <span class="hint">{text.cityHalfDirection}</span>
      <div class="catalog-option-buttons">
        {#each signalDirections.filter(d => half.halfVariants.some(v => v.direction === d.value && v.side === (choice.side === 'fore' ? 1 : 0) && v.color === choice.color)) as direction}
          <button aria-pressed={choice.direction === direction.value} disabled={pending} onclick={() => onselect(cardCategory, chosen.id, direction.value)}>{text[direction.label]}</button>
        {/each}
      </div>
    </div>
  {/if}
  {#if cardCategory === 'signal' || cardCategory === 'platform'}
    <div class="catalog-options" role="group" aria-label={`${item.title} · ${text[cardCategory === 'signal' ? 'signalDirection' : 'platformDirection']}`}>
      <span class="hint">{text[cardCategory === 'signal' ? 'signalDirection' : 'platformDirection']}</span>
      <div class="catalog-option-buttons">
        {#each signalDirections as direction}
          <button aria-pressed={directionOf(cardCategory,true) === direction.value} disabled={pending} onclick={() => onselect(cardCategory, chosen.id, direction.value)}>{text[direction.label]}</button>
        {/each}
      </div>
    </div>
  {/if}
{/snippet}
<aside id="building-catalog" class="building-catalog" aria-label={text.buildings}>
  <div class="panel-title">
    <h2 tabindex="-1">{text.buildings}</h2>
    <div class="panel-actions">
      {#if compactPlacement.available}<button class="catalog-reduce" onclick={onreduce}>{text.collapsePanel}</button>{/if}
      <button aria-label={text.closeCatalog} onclick={onclose}>×</button>
    </div>
  </div>
  <div class="catalog-filters">
    <CatalogTree bind:this={catalogTreeView} bind:open={treeOpen} {locale} tree={shownTree} selected={selectedNode} current={currentNode} {pending}
      onselect={node => { browsedNode = node.id; if(node.category) oncategory(node.category); }}/>
    <label class="field catalog-search"><input type="search" aria-label={text.catalogSearch} title={text.catalogSearch} placeholder={text.stockSearch} value={queries[category]} oninput={event=>{ for(const {id} of selectedEntry?.category ? [{id:selectedEntry.category}] : catalogBrowsableCategories) onquery(id,event.currentTarget.value); }}/>
      <SearchIcon/></label>
    {#if category==='city'}
    <!-- MultiSelectorController cbRandDesign (ランダム). -->
    <label class="catalog-random" title={text.catalogRandomDesignHelp}><input type="checkbox" checked={randomDesign} disabled={pending} onchange={event=>onrandomdesign?.(event.currentTarget.checked)}/>{text.catalogRandomDesign}</label>
    {/if}
  </div>
  <!-- The status region stays mounted while empty so screen readers announce the first search result. -->
  <p class="catalog-count" role="status">{queries[category].trim() ? text.catalogResults.replace('{count}', visible.length.toLocaleString(locale)).replace('{total}', total.toLocaleString(locale)) : ''}</p>
  <ScrollFrame><div id="catalog-content" class="catalog-content" bind:this={list}>
    <ul class="catalog" aria-label={text.buildings}>
      {#each shownCards as entry (`${entry.category}:${entry.item.id}`)}
        {@const item = entry.item}
        {@const cardCategory = entry.category}
        {@const active = item.variants.some(variant => variant.id === selections[cardCategory])}
        <!-- Options show only on the chosen card of the category in use; every other card is just its picture and title. -->
        {@const open = active && cardCategory === category}
        {@const chosen = item.variants.find(variant => variant.id === selections[cardCategory]) ?? item.variants[0]}
        {@const choice = cardCategory === 'city' ? cityCatalogChoice(chosen.id, cityChoices) : undefined}
        {@const random = cardCategory === 'city' && randomDesign && item.variants.length > 1}
        <li class="catalog-item" class:catalog-active={active} data-variant={chosen.id} data-variants={item.variants.map(variant => variant.id).join(' ')}>
          <button class="catalog-item-main" aria-label={item.variants.length === 1 ? chosen.title : item.title} aria-pressed={active} data-catalog-variant={item.variants.length === 1 ? chosen.id : undefined} disabled={pending} onclick={() => random ? onrandomize?.(cityDesigns(item, chosen.id)) : onselect(cardCategory, chosen.id, undefined, true)}>
            <!-- A card always shows its lowest form; the task's own picture follows the chosen height. -->
            {#if chosen.previewId !== null}<CatalogPreview id={chosen.previewId ?? chosen.id} choice={choice && { ...choice, height: fixedCityDefinition(chosen.id)!.minimumHeight }} direction={cardCategory === 'signal' ? directionOf(cardCategory,active) : undefined} unavailable={text.catalogPreviewUnavailable}/>{/if}
            <span><strong>{item.variants.length === 1 ? chosen.title : item.title}</strong><small>{chosen.detail}</small>{#if chosen.tag}<small><span class="catalog-tag">{chosen.tag}</span></small>{/if}{#if chosen.price !== undefined}<small>{text.price}: ¥{chosen.price.toLocaleString(locale)}</small>{/if}</span>
          </button>
          {#if open}
            {@render options(cardCategory, item, chosen)}
            {#if compactPlacement.available && hasOptions(cardCategory, item, chosen.id)}
              <div class="catalog-place"><button class="primary" disabled={pending} onclick={() => onselect(cardCategory, chosen.id, undefined, true)}>{text.placeOnMap}</button></div>
            {/if}
          {/if}
        </li>
      {/each}
    </ul>
    {#if shownCards.length < visible.length}<div bind:this={more} class="catalog-more" aria-hidden="true"></div>{/if}
    {#if !visible.length}<p>{text.catalogNoResults}</p>{/if}
  </div></ScrollFrame>
</aside>
{#if compactPlacement.minimized}
  <div class="catalog-strip" role="group" aria-label={text.buildings}>
    <div class="catalog-strip-main">
      <button class="catalog-strip-open" aria-expanded="false" aria-controls="building-catalog" onclick={() => compactPlacement.stop()}>
        {#if chosenItem && chosenVariant}
          {#if chosenVariant.previewId !== null}<CatalogPreview id={chosenVariant.previewId ?? chosenVariant.id} choice={category === 'city' ? cityCatalogChoice(chosenVariant.id, cityChoices) : undefined} direction={category === 'signal' ? signalDirection : undefined} unavailable={text.catalogPreviewUnavailable}/>{/if}
          <span class="catalog-strip-name"><strong>{chosenItem.variants.length === 1 ? chosenVariant.title : chosenItem.title}</strong><small>{text.chooseFromCatalog}</small></span>
        {:else}<span class="catalog-strip-name"><strong>{text.buildings}</strong></span>{/if}
        <span class="catalog-strip-cue" aria-hidden="true">▴</span>
      </button>
      {#if task}<button aria-pressed={!compactPlacement.active} onclick={() => compactPlacement.active ? compactPlacement.options() : compactPlacement.start()}>{text.options}</button>{/if}
    </div>
    {#if task && compactPlacement.active && chosenItem && chosenVariant}<div class="catalog-strip-options">{@render options(category, chosenItem, chosenVariant)}</div>{/if}
  </div>
{/if}
