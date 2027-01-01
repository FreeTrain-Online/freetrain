import { saveFormatVersion } from '../../src/lib/app-identity.ts';
import { existsSync, readFileSync } from 'node:fs';
import type { Page } from '@playwright/test';
import { expect, test } from './fixtures.ts';
import { canonicalState, closePanel, dismissSaveError, openPanel, ready, saveInNewSlot, stepClock } from './browser-helpers.ts';
import { assertExact } from './assertions.ts';
import { zip, type Entry } from '../zip.ts';

const acceptanceSamples = [
  { label: 'stable binary', path: '../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd', size: [127, 127], missing: 0 },
  { label: 'stable SOAP', path: '../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt', size: [127, 127], missing: 0 },
  { label: 'FreeTrain Ex', path: '../tests/fixtures/legacy-samples/freetrainex-20050903.ftgt', size: [127, 127], missing: 7 },
  { label: 'ExAV 0.6.2', path: '../tmp/チョココロネB400x600x16.ftgd', size: [400, 600], missing: 0 },
  { label: 'ExAV 0.4', path: '../tmp/000-001-sample-save/データ０１.ftgd', size: [1500, 1090], missing: 35 },
];

/** Converting stops the shared game, so choosing a file asks first. */
const startImport = (page: Page, button = 'Start import') => page.getByRole('button', { name: button, exact: true }).click();

for (const { label, path, size: [width, height], missing } of acceptanceSamples) {
  test(`P10-13 accepts and renders the ${label} sample`, async ({ page, sessions }, testInfo) => {
    test.skip(!existsSync(path), `Requires the ExAV sample at ${path}`);
    test.setTimeout(120_000);
    const owner = await sessions.observe(page, 'owner');
    await page.goto('/');
    await ready(page);
    const original = await owner.ready();
    await openPanel(page, 'saves');
    await page.getByLabel('Import save data', { exact: true }).setInputFiles(path);
    await startImport(page);
    const preview = page.getByRole('dialog', { name: 'Import this game?' });
    await preview.getByRole('button', { name: 'Import', exact: true }).click({ timeout: 30_000 });

    const report = page.getByRole('dialog', { name: 'Import report' });
    const text = report.getByRole('textbox', { name: 'Import report' });
    await expect(text).toHaveValue(missing ? new RegExp(`Plugins not imported \\(${missing}\\)`) : /Every object of the save is imported\./, { timeout: 60_000 });
    await report.getByRole('button', { name: 'Close', exact: true }).click();
    const imported = await owner.publication({ worldEpoch: String(BigInt(original.worldEpoch) + 1n), revision: '0', tick: '0' });
    expect(imported.paused).toBe(true);
    await ready(page);

    const download = await page.request.get('/api/saves/download');
    expect(download.ok()).toBe(true);
    expect(await download.json()).toMatchObject({ saveVersion: saveFormatVersion, map: { width, height } });
    await testInfo.attach('imported world', { body: await page.screenshot(), contentType: 'image/png' });
  });
}

test('missing objects are substituted only when the Owner asks', async ({ page }) => {
  test.setTimeout(120_000);
  await page.goto('/');
  await ready(page);
  await openPanel(page, 'saves');
  const input = page.getByLabel('Import save data', { exact: true });
  const question = page.getByRole('dialog', { name: 'Stop the game for this import?' });
  const trains = question.getByRole('checkbox', { name: 'Substitute trains' }), objects = question.getByRole('checkbox', { name: 'Substitute immobile objects' });
  const preview = page.getByRole('dialog', { name: 'Import this game?' });
  const sample = '../tests/fixtures/legacy-samples/freetrainex-20050903.ftgt';

  await input.setInputFiles(sample);
  await expect(trains).not.toBeChecked();
  await objects.check();
  await startImport(page);
  await expect(preview.getByRole('heading', { name: 'Substituted' })).toBeVisible({ timeout: 30_000 });
  await preview.getByRole('button', { name: 'Cancel' }).click();
  await ready(page);

  // The choice is made for each file.
  await input.setInputFiles(sample);
  await expect(objects).not.toBeChecked();
  await startImport(page);
  await expect(preview).toContainText('Kept', { timeout: 30_000 });
  await expect(preview.getByRole('heading', { name: 'Substituted' })).toHaveCount(0);
  await preview.getByRole('button', { name: 'Cancel' }).click();
  await ready(page);

  await input.setInputFiles(sample);
  await trains.check(); await objects.check();
  await startImport(page);
  await preview.getByRole('button', { name: 'Import', exact: true }).click({ timeout: 30_000 });
  const report = page.getByRole('dialog', { name: 'Import report' }).getByRole('textbox', { name: 'Import report' });
  await expect(report).toHaveValue(/Substituted objects and trains[\s\S]*stations:\n.+ → /, { timeout: 60_000 });
});

test('P10-12 imported ExAV 0.4 city survives a server crash and restores from a downloaded backup', async ({ page, worldServer, sessions }) => {
  const sample = '../tmp/000-001-sample-save/データ０１.ftgd';
  test.skip(!existsSync(sample), 'Requires the local ExAV 0.4 owner sample');
  test.setTimeout(180_000);
  const owner = await sessions.observe(page, 'owner');
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const input = page.getByLabel('Import save data', { exact: true });
  const capture = async () => {
    const response = await page.request.get('/api/saves/download');
    expect(response.ok()).toBe(true);
    return response.body();
  };
  await page.goto('/');
  await ready(page);
  const original = await owner.ready();
  const imported = await test.step('Import the 1500 × 1090 × 45 city with bundled content', async () => {
    await openPanel(page, 'saves');
    await input.setInputFiles(sample);
    await startImport(page);
    const dialog = page.getByRole('dialog', { name: 'Import this game?' });
    await expect(dialog).toContainText('Kept', { timeout: 30_000 });
    await dialog.getByRole('button', { name: 'Import', exact: true }).click();
    const report = page.getByRole('dialog', { name: 'Import report' });
    await report.getByRole('button', { name: 'Close', exact: true }).click({ timeout: 60_000 });
    const target = await owner.publication({ worldEpoch: String(BigInt(original.worldEpoch) + 1n), revision: '0', tick: '0' });
    await ready(page);
    return target;
  });
  const backupPath = await test.step('Download an independent backup', async () => {
    await openPanel(page, 'saves');
    await expect(button('Export')).toBeDisabled();
    await saveInNewSlot(page, { saveNewSlot: 'Save in new slot' });
    const download = page.waitForEvent('download');
    await button('Export').click();
    return (await download).path();
  });
  const backup = readFileSync(backupPath);
  const saved = JSON.parse(backup.toString('utf8'));
  expect(saved.saveVersion).toBe(saveFormatVersion);
  expect(saved.map).toMatchObject({ width: 1500, height: 1090, levels: 45 });
  expect(saved.mixed.voxels.length).toBeGreaterThan(2000);
  expect(imported.paused).toBe(true);

  await test.step('Reject corrupt and incompatible inputs with the imported city still live', async () => {
    const retired = readFileSync('../protocol/historical/save-v14/reference-v14.json');
    const rejected = [
      { name: 'corrupt.json', buffer: backup.subarray(0, 100), message: 'Invalid save data' },
      { name: 'corrupt.ftgd', buffer: Buffer.from('UC'), message: 'Invalid save data' },
      { name: 'reference-v14.json', buffer: retired, message: 'This save format is not supported' },
    ];
    for (const { name, buffer, message } of rejected) {
      await expect(input).toBeEnabled();
      await input.setInputFiles({ name, mimeType: 'application/octet-stream', buffer });
      if (name.endsWith('.ftgd')) await startImport(page);
      await dismissSaveError(page, message);
      await expect(page.locator('.decision-dialog')).toHaveCount(0);
      // The stopped city is read back after a refused conversion.
      await expect(page.getByTestId('world-loading')).toHaveCount(0, { timeout: 30_000 });
      expect((await owner.ready()).worldEpoch).toBe(imported.worldEpoch);
      await assertExact(await capture(), backup, `live city after rejecting ${name}`);
    }
    await closePanel(page);
  });

  const checkpointed = await test.step('Advance the city and persist its new minute to the checkpoint', async () => {
    const target = await sessions.minute(owner, () => stepClock(page), 'checkpoint minute');
    const response = await page.request.post(`/api/saves/checkpoint/save?expectedWorldEpoch=${target.worldEpoch}`);
    expect(response.ok()).toBe(true);
    return capture();
  });
  await test.step('Kill the server and recover the checkpoint byte for byte', async () => {
    const recovered = await sessions.restartCheckpoint(worldServer, [{ session: owner }], '0.4 crash recovery', true);
    await ready(page);
    expect(recovered.paused).toBe(true);
    expect(BigInt(recovered.tick)).toBe(BigInt(imported.tick) + 1n);
    await assertExact(await capture(), checkpointed, '0.4 city after crash recovery');
  });

  await test.step('Restore the earlier download through the upload dialog', async () => {
    const before = await owner.ready();
    await openPanel(page, 'saves');
    await expect(input).toBeEnabled();
    await input.setInputFiles({ name: 'city-backup.json', mimeType: 'application/json', buffer: backup });
    const dialog = page.getByRole('dialog', { name: 'Replace the current game with this save?' });
    await dialog.getByRole('button', { name: 'Confirm load', exact: true }).click({ timeout: 30_000 });
    await owner.publication({ worldEpoch: String(BigInt(before.worldEpoch) + 1n), revision: '0', tick: '0' });
    await ready(page);
    await assertExact(await capture(), backup, '0.4 city restored from download');
  });
});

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
  const input = page.getByLabel('Import save data', { exact: true });
  const dialog = page.getByRole('dialog', { name: 'Import this game?' });
  await startImport(page);
  await expect(dialog).toContainText('Kept');
  await expect(dialog).toContainText('Omitted');
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  expect((await canonicalState(page)).worldEpoch).toBe(before.worldEpoch);
  await input.setInputFiles({ name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer });
  await startImport(page);
  const confirmation = page.waitForResponse(response => /\/api\/saves\/legacy\/jobs\/[0-9a-f]+\/confirm/.test(response.url()));
  await dialog.getByRole('button', { name: 'Import', exact: true }).click();
  expect((await confirmation).ok()).toBe(true);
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
    await page.getByLabel('セーブデータを取り込む', { exact: true }).setInputFiles({ name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer });
    const question = page.getByRole('dialog', { name: '取り込みのためゲームを止める？' });
    expect(await question.evaluate(element => element.scrollWidth <= element.clientWidth)).toBe(true);
    await startImport(page, '取り込みを開始');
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
    await expect(page.getByLabel('セーブデータを取り込む', { exact: true })).toBeDisabled();
  } finally { await context.close(); }
});

test('import progress shows its phase and Cancel leaves the world unchanged', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const before = await canonicalState(page);
  await openPanel(page, 'saves');
  const buffer = readFileSync('../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd');
  // Hold the confirmation so the progress dialog stays up; Cancel aborts the request.
  await page.route('**/api/saves/legacy/jobs/*/confirm?*', () => {});
  const input = page.getByLabel('Import save data', { exact: true });
  await input.setInputFiles({ name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer });
  await startImport(page);
  const dialog = page.getByRole('dialog', { name: 'Import this game?' });
  await dialog.getByRole('button', { name: 'Import', exact: true }).click();
  const progress = page.getByRole('dialog', { name: 'Replacing the game' });
  await expect(progress.getByRole('progressbar', { name: 'Replacing the game' })).toBeVisible();
  await expect(progress.getByTestId('import-phase')).not.toBeEmpty();
  await page.keyboard.press('Tab');
  await expect(progress.getByRole('button', { name: 'Cancel' })).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(progress).toHaveCount(0);
  await expect(input).toBeEnabled(); await expect(page.locator('.decision-dialog')).toHaveCount(0);
  expect((await canonicalState(page)).worldEpoch).toBe(before.worldEpoch);
});

test('an import continues after a reload, and Cancel during the conversion deletes it', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const before = await canonicalState(page);
  await openPanel(page, 'saves');
  const sample = { name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer: readFileSync('../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd') };
  const input = page.getByLabel('Import save data', { exact: true });
  const dialog = page.getByRole('dialog', { name: 'Import this game?' });
  const progress = page.getByRole('dialog', { name: 'Checking the file' });
  // Hold the progress stream so that the page is still waiting when it reloads.
  const events = '**/api/saves/legacy/jobs/*/events';
  await page.route(events, () => {});
  let watching = page.waitForRequest(events);
  await input.setInputFiles(sample);
  await startImport(page);
  await watching;
  await expect(progress).toBeVisible();
  await page.unroute(events);
  await page.reload(); await ready(page);
  await expect(dialog).toContainText('sample.ftgd');
  await page.reload(); await ready(page);
  await expect(dialog).toContainText('Kept');
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  // The game continues behind the panel that offered the import.
  await expect(page.getByTestId('world-loading')).toHaveCount(0);

  await page.route(events, () => {});
  watching = page.waitForRequest(events);
  await expect(input).toBeEnabled();
  await input.setInputFiles(sample);
  await startImport(page);
  const job = (await watching).url().replace(/\/events$/, '');
  expect((await page.request.get(job)).status()).toBe(200);
  await progress.getByRole('button', { name: 'Cancel' }).click();
  await expect(input).toBeEnabled(); await expect(page.locator('.decision-dialog')).toHaveCount(0);
  await expect.poll(async () => (await page.request.get(job)).status()).toBe(404);
  await page.reload(); await ready(page);
  await expect(page.locator('.decision-dialog')).toHaveCount(0);
  expect((await canonicalState(page)).worldEpoch).toBe(before.worldEpoch);
});

test('a current save written with another catalog revision is analysed and loaded (D4)', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const before = await canonicalState(page);
  const text = (await (await page.request.get('/api/saves/download')).body()).toString('utf8');
  const ver = JSON.parse(text).requiredPacks[0].version as string;
  const old = Buffer.from(text.replaceAll(`"version":"${ver}"`, '"version":"1"'));
  await openPanel(page, 'saves');
  const input = page.getByLabel('Import save data', { exact: true });
  await expect(input).toBeEnabled();
  await input.setInputFiles({ name: 'old.json', mimeType: 'application/json', buffer: old });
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

test('zip archives are accepted with a save of either kind, and refused without one', async ({ page }) => {
  await page.goto('/'); await ready(page);
  const before = await canonicalState(page);
  const current = await (await page.request.get('/api/saves/download')).body();
  await openPanel(page, 'saves');
  const input = page.getByLabel('Import save data', { exact: true });
  const choose = async (...entries: Entry[]) => {
    await expect(input).toBeEnabled();
    await input.setInputFiles({ name: 'city.zip', mimeType: 'application/zip', buffer: Buffer.from(zip(entries)) });
  };
  await choose({ name: 'readme.txt' });
  await dismissSaveError(page, 'The .zip archive must contain exactly one save (.json, .ftgd or .ftgt) and no password.');

  await choose({ name: 'city.json', data: Uint8Array.from(current) });
  const replace = page.getByRole('dialog').filter({ hasText: 'city.zip' });
  await replace.getByRole('button', { name: 'Confirm load', exact: true }).click();
  await expect.poll(async () => (await canonicalState(page)).worldEpoch).toBe(String(BigInt(before.worldEpoch) + 1n));
  await ready(page);

  await openPanel(page, 'saves');
  await choose({ name: 'readme.txt' }, { name: 'city.ftgd', data: Uint8Array.from(readFileSync('../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd')) });
  await startImport(page);
  const dialog = page.getByRole('dialog', { name: 'Import this game?' });
  await expect(dialog).toContainText('Kept');
  await dialog.getByRole('button', { name: 'Import', exact: true }).click();
  const report = page.getByRole('dialog', { name: 'Import report' });
  await expect(report.getByRole('textbox', { name: 'Import report' })).toHaveValue(/city\.ftgd/);
  await report.getByRole('button', { name: 'Close', exact: true }).click();
});

test('an import stops the game for everyone, and it continues when the import is cancelled', async ({ page, browser }, testInfo) => {
  const other = await (await browser.newContext()).newPage();
  try {
    await page.goto('/'); await ready(page);
    await other.goto('/'); await ready(other);
    const before = await canonicalState(page);
    await openPanel(page, 'saves');
    const input = page.getByLabel('Import save data', { exact: true });
    const sample = { name: 'sample.ftgd', mimeType: 'application/octet-stream', buffer: readFileSync('../tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd') };
    const screen = page.getByTestId('world-loading'), otherScreen = other.getByTestId('world-loading');

    // Declining the question sends nothing and stops nothing.
    await input.setInputFiles(sample);
    const question = page.getByRole('dialog', { name: 'Stop the game for this import?' });
    await expect(question).toContainText('sample.ftgd');
    await question.getByRole('button', { name: 'Cancel' }).click();
    await expect(question).toHaveCount(0);
    await expect(screen).toHaveCount(0);

    await input.setInputFiles(sample);
    await startImport(page);
    const dialog = page.getByRole('dialog', { name: 'Import this game?' });
    await expect(dialog).toContainText('Kept');
    await expect(otherScreen).toContainText('is importing a game. The current game is stopped.');
    await testInfo.attach('loading screen', { body: await other.screenshot(), contentType: 'image/png' });
    expect((await page.request.get('/api/saves/download')).status()).toBe(409);
    // A page that joins now shows the same screen, never the server's stand-in world.
    await other.reload();
    await expect(otherScreen).toBeVisible();
    await dialog.getByRole('button', { name: 'Cancel' }).click();
    for (const screens of [screen, otherScreen]) await expect(screens).toHaveCount(0);
    await ready(page); await ready(other);
    for (const view of [page, other]) {
      const after = await canonicalState(view);
      expect([after.worldEpoch, after.revision, after.map]).toEqual([before.worldEpoch, before.revision, before.map]);
    }

    // An Owner without the import's tab can end it too.
    await input.setInputFiles(sample);
    await startImport(page);
    await expect(dialog).toContainText('Kept');
    await page.close();
    const cancel = otherScreen.getByRole('button', { name: 'Cancel the import' });
    await cancel.click();
    await expect(otherScreen).toHaveCount(0);
    await ready(other);
  } finally { await other.context().close(); }
});
