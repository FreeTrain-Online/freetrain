<script lang="ts">
  // P9-08 error details (ErrorMessageBox, MAN-O11/W12): "An error has occurred", a read-only detail box
  // and OK. ExAV's detail box held the exception's message and stack and wrote errorreport_*.log and
  // errordata_*.ftgt files; the browser offers the same details as copyable text with the build and
  // content-set identity and the recent messages as reproduction hints (P9-08-A03). The source's
  // hidden "バグを報告する" link to the retired wiki is not reproduced.
  import DecisionModal from './DecisionModal.svelte';
  let { report, text, onclose }: {
    report: string;
    text: { errorTitle: string; errorOccurred: string; errorDetailsHint: string; errorDetailsLabel: string; errorReportCopy: string; errorReportCopied: string; errorReportCopyFailed: string; messageOk: string };
    onclose: () => void;
  } = $props();
  let detail = $state<HTMLTextAreaElement>();
  let copied = $state<'idle' | 'copied' | 'failed'>('idle');
  async function copy() {
    try { await navigator.clipboard.writeText(report); copied = 'copied'; }
    catch {
      // Clipboard access can be refused; select the text so the player can copy it by hand.
      detail?.focus(); detail?.select(); copied = 'failed';
    }
  }
</script>

<DecisionModal title={text.errorTitle} wide oncancel={onclose}>
  <p class="error-details-heading"><span class="message-icon" aria-hidden="true"></span>{text.errorOccurred}</p>
  <p class="hint" id="error-details-hint">{text.errorDetailsHint}</p>
  <textarea bind:this={detail} class="error-details" readonly rows="12" aria-label={text.errorDetailsLabel} aria-describedby="error-details-hint" data-testid="error-details" value={report}></textarea>
  <p role="status" aria-live="polite" data-testid="error-details-copy">{copied === 'copied' ? text.errorReportCopied : copied === 'failed' ? text.errorReportCopyFailed : ''}</p>
  {#snippet actions()}
    <button type="button" onclick={copy}>{text.errorReportCopy}</button>
    <button type="button" class="primary" onclick={onclose}>{text.messageOk}</button>
  {/snippet}
</DecisionModal>
