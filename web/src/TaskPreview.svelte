<script lang="ts">
  // ExAV's construction windows each show a picture of their work; a task card shows the same
  // subject on the map's ground, in the season and light the map shows (updatePreview).
  // A small screen has no room for it: nothing is shown or drawn there.
  import { taskPreview, type TaskPicture, type TaskSubject } from './lib/task-preview.ts';
  import { shownAppearance } from './lib/shown-appearance.svelte.ts';
  import { smallScreen } from './lib/small-screen.ts';
  let { subject, unavailable, alt = '', compact = false }: { subject: TaskSubject; unavailable: string; alt?: string; /** One of several small pictures. */ compact?: boolean } = $props();
  let picture = $state.raw<TaskPicture>(), failed = $state(false), variant = $state(''), shown = '';
  // The picture is wider than its frame, which crops it, so a wide card needs no second drawing.
  const size = $derived(compact ? { width: 480, height: 104, fixed: true } : { width: 800, height: 128 });
  const key = $derived(JSON.stringify(subject));
  $effect(() => {
    if (smallScreen.current) return;
    const light = { season: shownAppearance.season, night: shownAppearance.night }, current = JSON.parse(key) as TaskSubject;
    let active = true; failed = false;
    // Another form of the same design keeps the old picture until its own is drawn, so the card does not jump.
    const shows = current.kind === 'design' ? current.id : key;
    if (shown !== shows) { shown = shows; picture = undefined; }
    void taskPreview(current, size, light).then(value => { if (active) { picture = value; variant = `${light.season}/${light.night ? 'night' : 'day'}`; } }).catch(() => { if (active) { picture = undefined; failed = true; } });
    return () => { active = false; };
  });
</script>
{#if !smallScreen.current}<span class="task-preview" class:compact data-task-preview={subject.kind} data-subject={key} data-variant={picture ? variant : undefined} style:height={`${picture?.height ?? size.height}px`} aria-hidden={alt ? undefined : 'true'}>
  {#if picture}<img src={picture.url} {alt} width={size.width} height={picture.height}/>{:else}<span title={failed ? unavailable : undefined}>{failed ? '—' : '…'}</span>{/if}
</span>{/if}

<style>
  .task-preview { display: grid; place-items: center; overflow: hidden; margin-block: 4px 6px; border: 1px solid var(--border); box-sizing: content-box; background: #dbc383; }
  img { display: block; width: 100%; height: 100%; object-fit: none; image-rendering: pixelated; }
  .compact { margin: 0; border: 0; }
</style>
