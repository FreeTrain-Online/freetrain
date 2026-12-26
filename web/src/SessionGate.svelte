<script lang="ts">
  import SchemeSelect from './SchemeSelect.svelte';
  import LanguageSelect from './LanguageSelect.svelte';
  import AboutDialog from './AboutDialog.svelte';
  import { buildIdentity, saveFormatVersion } from './lib/app-identity.ts';
  import { onMount, tick } from 'svelte';
  import type { ShellModel, ShellState } from './lib/shell-model.ts';
  import { appName, messages } from './lib/localization.ts';
  import { authorize, protocolVersion } from './lib/remote-session-client.ts';
  import { primaryAction } from './lib/primary-action.ts';
  let { model, view, renderFailed, onleave, soundOn, soundAvailable, onsound, musicOn, musicAvailable, onmusic, scheme, onscheme }: { model: ShellModel; view: ShellState; renderFailed: boolean; onleave: () => void; soundOn: boolean; soundAvailable: boolean; onsound: (on: boolean) => void; musicOn: boolean; musicAvailable: boolean; onmusic: (on: boolean) => void; scheme: string; onscheme: (value: string) => void } = $props();
  const text = $derived(messages[view.locale]);
  const signingIn = $derived(view.connection === 'accessRequired');
  let secret = $state(''), accessFailed = $state(false), authorizing = $state(false);
  let aboutOpen = $state(false);
  let dialog: HTMLElement;
  let active = true;
  const refusal = $derived(!signingIn && !view.leaving && view.feedback !== 'leaveFailed' && !renderFailed
    && (view.connection === 'disconnected' || view.connection === 'loading') ? view.refusal : undefined);
  // These failures offer a way back to the sign-in form, also before the first join.
  // An incompatible client would only meet the same refusal again; it has to reload.
  const failed = $derived(!!refusal || renderFailed || view.connection === 'disconnected');
  const title = $derived(view.leaving ? text.leavingGame : view.feedback === 'leaveFailed' ? text.leaveFailedTitle
    : signingIn ? (view.authRequiredAgain ? text.signInAgain : '')
    : view.connection === 'incompatible' ? text.incompatibleTitle
    : renderFailed ? text.renderFailedTitle
    : refusal === 'participantConnected' ? text.alreadyConnectedTitle
    : refusal === 'sessionFull' ? text.gameFullTitle
    : view.connection === 'disconnected' ? (view.read ? text.connectionLost : '')
    : view.connectionStage === 'bootstrap' && view.connection !== 'ready' ? text.connectingGame : text.loadingGame);
  onMount(() => {
    dialog.focus({ preventScroll: true });
    const keepFocus = (event: FocusEvent) => { if (!dialog.contains(event.target as Node)) dialog.focus({ preventScroll: true }); };
    document.addEventListener('focusin', keepFocus);
    return () => { active = false; secret = ''; document.removeEventListener('focusin', keepFocus); };
  });
  $effect(() => {
    void view.connection; void view.leaving; void renderFailed;
    void tick().then(() => { if (active && dialog && !dialog.contains(document.activeElement)) dialog.focus({ preventScroll: true }); });
  });
  function scrimPointer(event: PointerEvent) { if (event.target === event.currentTarget) { event.preventDefault(); dialog.focus({ preventScroll: true }); } }
  function key(event: KeyboardEvent) {
    if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); }
    if (event.key !== 'Tab') return;
    const controls = [...dialog.querySelectorAll<HTMLElement>('button:not(:disabled), input:not(:disabled), select:not(:disabled)')];
    const index = controls.indexOf(document.activeElement as HTMLElement);
    if (event.shiftKey && index <= 0) { event.preventDefault(); controls.at(-1)?.focus(); }
    else if (!event.shiftKey && (index === controls.length - 1 || index < 0)) { event.preventDefault(); controls[0]?.focus(); }
  }
  async function connect(event: SubmitEvent) {
    event.preventDefault(); if (authorizing) return;
    authorizing = true; accessFailed = false;
    const signedOut = view.signedOut;
    const accepted = await authorize(secret).catch(() => false);
    secret = '';
    if (!active || view.connection !== 'accessRequired' || view.leaving || view.signedOut !== signedOut) return;
    authorizing = false; accessFailed = !accepted;
    if (accepted) model.connectAuthorized();
  }
</script>

<div class="session-scrim" role="presentation" onpointerdown={scrimPointer} onpointerup={scrimPointer}>
  <div class="session-dialog" bind:this={dialog} use:primaryAction role="dialog" aria-modal="true" aria-labelledby={title ? 'session-title' : 'session-brand'} tabindex="-1" onkeydown={key}>
    <div class="panel-title"><strong class="brand" id="session-brand">{appName}</strong></div>
    <div class="panel-body">
      <img class="session-logo" src="/ui/freetrain-online-logo.svg" width="200" height="101" alt={appName}/>
      {#if title}<h1 id="session-title">{title}</h1>{/if}
      {#if !signingIn && view.connection !== 'disconnected'}<p data-testid="connection">{text[view.connection]}</p>{/if}
      {#if refusal}<p role="alert">{refusal === 'participantConnected' ? text.alreadyConnected : text.gameFull}</p>{/if}
      {#if signingIn}
        {#if view.authRequiredAgain}<p>{text.authenticationRequired}</p>{/if}
        <form onsubmit={connect}>
          <label class="field">{text.operatorSecret}<input type="password" autocomplete="current-password" bind:value={secret} required={!view.anonymousAccess} disabled={authorizing}/></label>
          {#if view.anonymousAccess}<p class="hint">{text.localAccessHint}</p>{/if}
          {#if accessFailed}<p role="alert">{text.accessFailed}</p>{/if}
          <button type="submit" class="primary session-connect" disabled={authorizing}>{authorizing ? text.connectingGame : text.connect}</button>
        </form>
      {:else if view.feedback === 'leaveFailed'}
        <p>{text.leaveFailed}</p><button class:primary={!renderFailed} onclick={onleave}>{text.retryLeave}</button>
      {:else if view.connection === 'incompatible'}
        <button class:primary={!renderFailed} onclick={() => location.reload()}>{text.reload}</button>
      {:else if view.connection === 'disconnected'}
        {#if !refusal}<p>{text.recoveryHint}</p>{/if}
        {#if view.retryAt}<p>{text.retryScheduled} {new Date(view.retryAt).toLocaleTimeString(view.locale)}</p>{/if}
        <button class="session-connect" disabled>{text.connect}</button>
        <button class:primary={!renderFailed} onclick={model.reconnect}>{text.retryNow}</button>
      {:else if !view.leaving && !renderFailed}
        {#if !refusal}<p>{text.waitForSync}</p>{/if}
        <button class="primary session-connect" disabled>{text.connect}</button>
      {/if}
      {#if renderFailed}<p role="alert">{text.assetsFailed}</p><button class:primary={!signingIn} onclick={() => location.reload()}>{text.reload}</button>{/if}
      <p role="status" aria-live="polite" aria-atomic="true" hidden={view.feedback === 'unavailable' || (view.feedback === 'idle' && view.connection !== 'loading')}>{text[view.feedback === 'idle' && view.connection === 'loading' ? 'loading' : view.feedback]}</p>
      {#if !view.leaving && view.feedback !== 'leaveFailed' && (failed || view.role || view.authRequiredAgain)}<button disabled={authorizing} onclick={onleave}>{signingIn ? text.leaveGame : text.logOut}</button>{/if}
      <fieldset class="session-options">
        <legend>{text.options}</legend>
        <label class="session-switch">{text.soundEffects}<input type="checkbox" role="switch" checked={soundOn} disabled={!soundAvailable} onchange={event => onsound(event.currentTarget.checked)}/></label>
        <label class="session-switch" data-music-switch>{text.music}<input type="checkbox" role="switch" checked={musicOn} disabled={!musicAvailable} onchange={event => onmusic(event.currentTarget.checked)}/></label>
        <LanguageSelect locale={view.locale} onchange={model.setLocale}/>
        <SchemeSelect locale={view.locale} {scheme} onchange={onscheme}/>
      </fieldset>
      <div class="form-actions">
        <button aria-haspopup="dialog" onclick={() => { aboutOpen = true; }}>{text.menuAbout}</button>
      </div>
    </div>
    {#if aboutOpen}<AboutDialog locale={view.locale} onclose={() => { aboutOpen = false; }} identity={{ app: appName, build: buildIdentity, protocol: protocolVersion, saveFormat: saveFormatVersion }}/>{/if}
  </div>
</div>
