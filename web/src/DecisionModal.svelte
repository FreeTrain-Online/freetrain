<script lang="ts">
  import { onMount, type Snippet } from 'svelte';
  import { primaryAction } from './lib/primary-action.ts';
  let { title, oncancel, children, actions, wide = false, widest = false, leftAligned = false, overPanel = false }: { /** Centred on the open panel, close to the button that asked. */ overPanel?: boolean; title: string; oncancel: () => void; children: Snippet; actions: Snippet; wide?: boolean; widest?: boolean; leftAligned?: boolean } = $props();
  let dialog: HTMLDialogElement;
  function place() {
    const panel = document.querySelector('#primary-panel')?.getBoundingClientRect(), view = window.visualViewport;
    if (!panel) return;
    const box = dialog.getBoundingClientRect(), left = view?.offsetLeft ?? 0, top = view?.offsetTop ?? 0;
    const within = (at: number, size: number, start: number, length: number) => Math.max(start + 8, Math.min(at, start + length - size - 8));
    dialog.style.inset = `${within(panel.y + (panel.height - box.height) / 2, box.height, top, view?.height ?? window.innerHeight)}px auto auto ${within(panel.x + (panel.width - box.width) / 2, box.width, left, view?.width ?? window.innerWidth)}px`;
  }
  onMount(() => {
    const origin = document.activeElement as HTMLElement | null;
    dialog.showModal();
    const panel = document.querySelector('#primary-panel'), resize = new ResizeObserver(place);
    if (overPanel) {
      dialog.style.margin = '0';
      place(); resize.observe(dialog); if (panel) resize.observe(panel);
      window.addEventListener('resize', place); window.visualViewport?.addEventListener('resize', place);
    }
    dialog.focus({ preventScroll: true });
    return () => {
      resize.disconnect(); window.removeEventListener('resize', place); window.visualViewport?.removeEventListener('resize', place);
      dialog.close();
      const target = origin?.isConnected && origin !== document.body && !origin.closest('[inert]') ? origin
        : document.querySelector<HTMLElement>('.primary-panel h2') ?? document.querySelector<HTMLElement>('.command-bar button') ?? document.querySelector('canvas');
      target?.focus({ preventScroll: true });
    };
  });
  function key(event: KeyboardEvent) {
    event.stopPropagation();
    if (event.key === 'Escape') { event.preventDefault(); oncancel(); }
    if (event.key === 'Tab') {
      const controls = [...dialog.querySelectorAll<HTMLElement>('button:not(:disabled),input:not(:disabled),select:not(:disabled),textarea:not(:disabled),a[href],iframe,[tabindex="0"]')];
      const index = controls.indexOf(document.activeElement as HTMLElement);
      if (event.shiftKey && index <= 0) { event.preventDefault(); controls.at(-1)?.focus(); }
      else if (!event.shiftKey && (index < 0 || index === controls.length - 1)) { event.preventDefault(); controls[0]?.focus(); }
    }
  }
</script>
<dialog class="decision-dialog" class:wide class:widest class:left-aligned={leftAligned} bind:this={dialog} use:primaryAction aria-label={title} tabindex="-1" onkeydown={key} oncancel={event => { event.preventDefault(); oncancel(); }} onpointerdown={event => { if (event.target === dialog) event.preventDefault(); }}>
  <div class="panel-title"><h2>{title}</h2></div>
  <div class="panel-body">{@render children()}</div>
  <div class="panel-footer form-actions">{@render actions()}</div>
</dialog>
