import { readFileSync } from 'node:fs';
import { expect, test } from './fixtures.ts';
import { canonicalState, openPanel, ready } from './browser-helpers.ts';
import { assertExact } from './assertions.ts';

test('legacy file analyses, cancels, then imports and shows a selectable report', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const before = await canonicalState(page);
  const buffer = readFileSync('../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd');
  await page.evaluate(encoded => {
    const bytes = Uint8Array.from(atob(encoded), character => character.charCodeAt(0));
    const transfer = new DataTransfer();
    transfer.items.add(new File([bytes], 'sample.ftgd', { type: 'application/octet-stream' }));
    window.dispatchEvent(new DragEvent('drop', { bubbles: true, cancelable: true, dataTransfer: transfer }));
  }, buffer.toString('base64'));
  const input = page.getByLabel('Upload save', { exact: true });
  const dialog = page.getByRole('dialog', { name: 'Import this game?' });
  await expect(dialog).toContainText('Kept');
  await expect(dialog).toContainText('Omitted');
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  expect((await canonicalState(page)).worldEpoch).toBe(before.worldEpoch);
  await input.setInputFiles({ name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer });
  const confirmation = page.waitForResponse(response => response.url().includes('/api/saves/legacy/confirm'));
  await dialog.getByRole('button', { name: 'Import', exact: true }).click();
  const response = await confirmation;
  expect(response.ok(), await response.text()).toBe(true);
  const report = page.getByRole('dialog', { name: 'Import report' });
  await expect(report.getByRole('textbox', { name: 'Import report' })).not.toBeEmpty();
  await expect.poll(async () => (await canonicalState(page)).worldEpoch).not.toBe(before.worldEpoch);
  await report.getByRole('button', { name: 'Close' }).click();
  await ready(page);

  const imported = await canonicalState(page);
  const download = await page.request.get('/api/saves/download');
  expect(download.ok()).toBe(true);
  const saved = await download.body();
  await openPanel(page, 'saves');
  await expect(input).toBeEnabled();
  await input.setInputFiles({ name: 'imported.json', mimeType: 'application/json', buffer: saved });
  const replacement = page.getByRole('dialog', { name: 'Replace the current game with this save?' });
  const upload = page.waitForResponse(response => response.url().includes('/api/saves/upload?'));
  await replacement.getByRole('button', { name: 'Confirm load', exact: true }).click();
  expect((await upload).ok()).toBe(true);
  await expect.poll(async () => (await canonicalState(page)).worldEpoch).not.toBe(imported.worldEpoch);
  await ready(page);
  const reopened = await page.request.get('/api/saves/download');
  expect(reopened.ok()).toBe(true);
  await assertExact(await reopened.body(), saved, 'imported world retains its exact save bytes after reopening');
});

test('Japanese narrow import preview and Observer authority', async ({ browser }) => {
  const context = await browser.newContext({ locale: 'ja-JP', viewport: { width: 390, height: 800 } });
  const page = await context.newPage();
  try {
    await page.goto('/'); await ready(page, 'ja');
    await openPanel(page, 'saves', 'ja');
    const buffer = readFileSync('../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd');
    await page.getByLabel('保存ファイルをアップロード', { exact: true }).setInputFiles({ name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer });
    const dialog = page.getByRole('dialog', { name: 'このゲームを取り込む？' });
    await expect(dialog).toContainText('保持');
    await expect(dialog).toContainText('省略');
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await page.keyboard.press('Escape'); await expect(dialog).toHaveCount(0);
    await openPanel(page, 'session', 'ja');
    await page.getByRole('button', { name: 'ゲームから退出', exact: true }).click();
    await page.getByLabel('アクセスキーを入力してゲームに参加', { exact: true }).fill('observer-test');
    await page.getByRole('button', { name: '接続', exact: true }).click(); await ready(page, 'ja');
    await openPanel(page, 'saves', 'ja');
    await expect(page.getByLabel('保存ファイルをアップロード', { exact: true })).toBeDisabled();
  } finally { await context.close(); }
});

test('import progress shows its phase and Cancel leaves the world unchanged', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const before = await canonicalState(page);
  await openPanel(page, 'saves');
  const buffer = readFileSync('../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd');
  // Hold the confirmation so the progress dialog stays up; Cancel aborts the request.
  await page.route('**/api/saves/legacy/confirm?*', () => {});
  await page.getByLabel('Upload save', { exact: true }).setInputFiles({ name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer });
  const dialog = page.getByRole('dialog', { name: 'Import this game?' });
  await dialog.getByRole('button', { name: 'Import', exact: true }).click();
  const progress = page.getByRole('dialog', { name: 'Replacing the game' });
  await expect(progress.getByRole('progressbar', { name: 'Replacing the game' })).toBeVisible();
  await expect(progress.getByTestId('import-phase')).not.toBeEmpty();
  await page.keyboard.press('Tab');
  await expect(progress.getByRole('button', { name: 'Cancel' })).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(progress).toHaveCount(0);
  await expect(page.getByTestId('save-feedback')).toHaveText('Cancelled. The current game is unchanged.');
  expect((await canonicalState(page)).worldEpoch).toBe(before.worldEpoch);
});

test('a current save written with another catalog revision is analysed and loaded (D4)', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const before = await canonicalState(page);
  const text = (await (await page.request.get('/api/saves/download')).body()).toString('utf8');
  const hash = JSON.parse(text).requiredPacks[0].catalogHash as string;
  const old = Buffer.from(text.replaceAll(hash, '0'.repeat(63) + '1'));
  await openPanel(page, 'saves');
  await page.getByLabel('Upload save', { exact: true }).setInputFiles({ name: 'old.json', mimeType: 'application/json', buffer: old });
  const dialog = page.getByRole('dialog', { name: 'Load this save with changed content?' });
  await expect(dialog).toContainText('old.json');
  await expect(dialog.getByRole('listitem').filter({ hasText: 'None' })).toBeVisible();
  const confirmation = page.waitForResponse(response => response.url().includes('/api/saves/partial/confirm'));
  await dialog.getByRole('button', { name: 'Confirm load', exact: true }).click();
  expect((await confirmation).ok()).toBe(true);
  const report = page.getByRole('dialog', { name: 'Import report' });
  await expect(report.getByRole('textbox', { name: 'Import report' })).toHaveValue(/revised on this server/);
  await expect.poll(async () => (await canonicalState(page)).worldEpoch).not.toBe(before.worldEpoch);
  await report.getByRole('button', { name: 'Close' }).click();
  await ready(page);
});
