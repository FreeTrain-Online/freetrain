<script lang="ts">
  // P9-11: CategoryTreeWnd (建物類別一覧) as the catalog's category tree
  // (OWNER-CATEGORY-TREE-2026-12-08). A WinForms TreeView selects on arrow keys
  // (AfterSelect), so selection follows focus on every selectable node; menu-group
  // nodes only expand and collapse.
  import { tick, untrack } from 'svelte';
  import { messages, type Locale } from './lib/localization.ts';
  import { catalogNodePath, type CatalogTreeNode } from './lib/building-catalog.ts';
  import { catalogIconSheetUrls, catalogIconSize, catalogNodeIcon, type CatalogIcon, type CatalogIconSheet } from './lib/catalog-tree-icons.ts';
  let { locale, tree, selected, current, showAll, open = $bindable(false), pending, onselect, onshowall }:
    { locale: Locale; tree: CatalogTreeNode[]; selected: string; current: string; showAll: boolean; open?: boolean; pending: boolean;
      onselect: (node: CatalogTreeNode) => void; onshowall: (showAll: boolean) => void } = $props();
  const text = $derived(messages[locale]);
  // CategoryTreeWnd's node icons (categoryTree.ImageList = StructCategory.icons). They are
  // decoration: until the strips load, or if they cannot, the rows keep an empty icon slot.
  let sheets = $state<Record<CatalogIconSheet, string>>();
  $effect(() => { if (open && !sheets) catalogIconSheetUrls().then(s => { sheets = s; }, () => {}); });
  let root = $state<HTMLUListElement>();
  let expanded = $state(new Set<string>());
  let focused = $state<string>();
  const path = $derived(catalogNodePath(tree, selected));
  // The selected node is revealed: its ancestors expand when it changes (or first
  // appears, once the content has loaded), not when the user collapses one.
  // The node holding the current choice is marked and revealed the same way.
  const currentPath = $derived(catalogNodePath(tree, current));
  const ancestry = $derived([...path.slice(0, -1), ...currentPath.slice(0, -1)].map(n => n.id).join('\n'));
  $effect(() => {
    const ids = ancestry ? ancestry.split('\n') : [];
    untrack(() => { if (ids.some(id => !expanded.has(id))) expanded = new Set([...expanded, ...ids]); });
  });
  const visible = $derived.by(() => {
    const out: { node: CatalogTreeNode; parent?: string }[] = [];
    const walk = (nodes: CatalogTreeNode[], parent?: string) => { for (const node of nodes) { out.push({ node, parent }); if (expanded.has(node.id)) walk(node.children, node.id); } };
    walk(tree);
    return out;
  });
  // Roving tab stop: the focused node, else the selected one, else the first.
  const tabStop = $derived(visible.some(v => v.node.id === focused) ? focused : visible.some(v => v.node.id === selected) ? selected : visible[0]?.node.id);
  function toggle(node: CatalogTreeNode, value = !expanded.has(node.id)) {
    if (!node.children.length) return;
    const next = new Set(expanded);
    if (value) next.add(node.id); else next.delete(node.id);
    expanded = next;
  }
  async function focusNode(id: string, select = true) {
    focused = id;
    const node = visible.find(v => v.node.id === id)?.node;
    if (select && node && node.kind !== 'menu' && !pending) onselect(node);
    await tick();
    root?.querySelector<HTMLElement>(`[data-catalog-node="${CSS.escape(id)}"]`)?.focus();
  }
  // The tree reveals and focuses the selected node (View → 建物類別一覧).
  export async function focusSelected() {
    open = true;
    await tick();
    await focusNode(path.length ? selected : visible[0]?.node.id, false);
  }
  let toggleButton = $state<HTMLButtonElement>();
  // On a phone the tree shares the catalog sheet with the cards: choosing a leaf
  // by touch or mouse closes the tree so the node's cards show.
  function activate(node: CatalogTreeNode, pointer = false) {
    focused = node.id;
    if (node.kind === 'menu') { toggle(node); return; }
    if (!pending) onselect(node);
    if (!expanded.has(node.id)) toggle(node, true);
    if (pointer && !node.children.length && !pending && matchMedia('(max-width: 639px)').matches) { open = false; toggleButton?.focus({ preventScroll: true }); }
  }
  // Opening the tree scrolls the selected node into view.
  $effect(() => {
    if (!open || !root) return;
    untrack(() => root?.querySelector<HTMLElement>(`[data-catalog-node="${CSS.escape(selected)}"]`)?.scrollIntoView({ block: 'nearest' }));
  });
  function keydown(event: KeyboardEvent) {
    if (event.altKey || event.ctrlKey || event.metaKey || event.isComposing) return;
    const index = visible.findIndex(v => v.node.id === tabStop);
    const entry = visible[index];
    if (!entry) return;
    const { node } = entry;
    let target: string | undefined;
    switch (event.key) {
      case 'ArrowDown': target = visible[index + 1]?.node.id; break;
      case 'ArrowUp': target = visible[index - 1]?.node.id; break;
      case 'Home': target = visible[0]?.node.id; break;
      case 'End': target = visible.at(-1)?.node.id; break;
      case 'ArrowRight':
        if (node.children.length && !expanded.has(node.id)) toggle(node, true);
        else target = node.children[0]?.id;
        break;
      case 'ArrowLeft':
        if (node.children.length && expanded.has(node.id)) toggle(node, false);
        else target = entry.parent;
        break;
      case 'Enter': case ' ': activate(node); break;
      default: return;
    }
    event.preventDefault();
    if (target) void focusNode(target);
  }
</script>
{#snippet item(node: CatalogTreeNode, level: number, inherited?: CatalogIcon)}
  {@const parent = node.children.length > 0}
  {@const icon = catalogNodeIcon(node, inherited)}
  <li role="treeitem" class="catalog-tree-item" class:catalog-tree-selected={node.id === selected} data-catalog-node={node.id} data-count={node.count}
    aria-level={level} aria-expanded={parent ? expanded.has(node.id) : undefined} aria-selected={node.kind === 'menu' ? undefined : node.id === selected}
    tabindex={node.id === tabStop ? 0 : -1} onfocus={() => { focused = node.id; }}>
    <!-- The tree handles the keyboard (WAI-ARIA tree pattern); the row is the pointer target. -->
    <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
    <span class="catalog-tree-row" onclick={() => activate(node, true)}>
      <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
      <span class="catalog-tree-twisty" aria-hidden="true" onclick={event => { event.stopPropagation(); focused = node.id; toggle(node); }}>{parent ? expanded.has(node.id) ? '▾' : '▸' : ''}</span>
      <span class="catalog-tree-icon" aria-hidden="true" data-icon={icon ? `${icon.src}:${icon.index}` : undefined}
        style:background-image={icon && sheets ? `url(${sheets[icon.src]})` : undefined}
        style:background-position={icon ? `${-icon.index * catalogIconSize.width}px 0` : undefined}></span>
      <span class="catalog-tree-label">{node.label} <span class="catalog-tree-count">({node.count.toLocaleString(locale)})</span>{#if node.id === current}<span class="catalog-tree-current" title={text.catalogTreeCurrent}> ● <span class="sr-only">{text.catalogTreeCurrent}</span></span>{/if}</span>
    </span>
    {#if parent && expanded.has(node.id)}
      <ul role="group">{#each node.children as child (child.id)}{@render item(child, level + 1, icon)}{/each}</ul>
    {/if}
  </li>
{/snippet}
<!-- P9-19: the tree region exists only while open, so the toggle names it only then (aria-controls must resolve). -->
<div class="catalog-tree-field">
  <button type="button" bind:this={toggleButton} class="catalog-tree-toggle" data-catalog-selected={selected} aria-expanded={open} aria-controls={open ? 'catalog-tree' : undefined} onclick={() => { open = !open; }}>
    <span>{text.catalogCategory}</span>
    <strong data-testid="catalog-tree-path">{path.map(n => n.label).join(' › ')}</strong>
  </button>
  {#if open}
    <div id="catalog-tree" class="catalog-tree-region">
      <!-- CategoryTreeWnd checkBox1 全表示, on by default. -->
      <label class="catalog-show-all"><input type="checkbox" checked={showAll} onchange={event => onshowall(event.currentTarget.checked)}/>{text.catalogShowAll}</label>
      <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
      <ul class="catalog-tree" role="tree" aria-label={text.catalogCategory} bind:this={root} onkeydown={keydown}>
        {#each tree as node (node.id)}{@render item(node, 1)}{/each}
      </ul>
    </div>
  {/if}
</div>
