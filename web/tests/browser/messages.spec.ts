import {readFileSync} from 'node:fs';
import {test,expect,type Page} from './fixtures.ts';
import {clickTile,openPanel,closePanel,ready} from './browser-helpers.ts';
// P9-08 (P9-D005, P9-D017; MAN-A15/M06/O11/W12) and the news ticker (OWNER-NEWS-TICKER-2026-12-08) on the
// prototype-regression world, whose blocked track tile gives a reliable rule rejection. Errors follow the local message style: the news
// ticker (ExAV's status bar; OWNER-MESSAGE-TICKER-2026-12-08 retired the timed status line and its display
// time) or persistent messages that need dismissal. Unexpected client errors are always persistent, with
// copyable details (ErrorMessageBox). Every message is silent; the error icon and a hidden live region carry
// the cue. The ticker floats left of the map controls, shows the latest message and expands to a scrollable,
// read-only log.
// The harness starts other specs with the ticker off (fixtures.ts); this spec sees the real default.
test.use({newsTicker:true});
const [en,ja]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8'))) as Record<string,string>[];
const ticker=(p:Page)=>p.getByTestId('news-ticker');
const latest=(p:Page)=>p.getByTestId('news-ticker-latest');
const log=(p:Page)=>p.getByTestId('news-ticker-log');
const stored=(p:Page)=>p.evaluate(()=>localStorage.getItem('freetrain-online.messages.v1'));
const status=(p:Page)=>p.locator('.command-feedback');
async function reject(page:Page){
 const build=page.getByRole('button',{name:'Build track',exact:true});
 if(await build.getAttribute('aria-pressed')!=='true')await build.click();
 await clickTile(page,{x:23,y:16,z:1});
 await page.getByRole('button',{name:'Confirm track change',exact:true}).click();
}
// Driver.threadExceptionHandler: an uncaught error reaches the window's error event.
const clientError=(p:Page,message:string)=>p.evaluate(m=>{const e=new Error(m);window.dispatchEvent(new ErrorEvent('error',{error:e,message:m}));},message);

test('P9-08 EN desktop Owner: ticker messages, ticker log, message boxes, error report and local preferences',async({page,context},testInfo)=>{
 test.setTimeout(90000);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 await context.grantPermissions(['clipboard-read','clipboard-write']);
 await page.clock.install();
 await page.goto('/');await ready(page);
 // Shown by default, left of the map controls, with nothing to report yet.
 await expect(ticker(page)).toBeVisible();await expect(latest(page)).toContainText(en.newsTickerEmpty);
 const nav=page.locator('.map-navigation'),zoomOut=nav.getByRole('button',{name:en.zoomOut,exact:true});
 const t=(await ticker(page).boundingBox())!,z=(await zoomOut.boundingBox())!;
 // 600 px at most, and the full 600 px at 1280 px.
 expect(t.width).toBeGreaterThan(590);expect(t.width).toBeLessThanOrEqual(600);
 expect(t.x+t.width).toBeLessThanOrEqual(z.x+.5);expect(Math.abs((t.y+t.height)-(z.y+z.height))).toBeLessThanOrEqual(1);
 // A rejection: the ticker's latest line with the error icon, announced politely by a hidden live region.
 // There is no visible status line and nothing times out.
 await reject(page);
 await expect(page.getByRole('status')).toHaveText(en.invalidPlacement);
 await expect(status(page)).toHaveClass(/\bsr-only\b/);await expect(status(page)).toHaveClass(/\berror\b/);await expect(status(page)).toHaveAttribute('aria-live','polite');
 await expect(status(page)).toHaveAttribute('data-error-cue',en.messageErrorPrefix);
 await expect(latest(page)).toContainText(en.invalidPlacement);await expect(latest(page).locator('.message-icon')).toBeVisible();
 await expect(ticker(page).getByText(en.newsTicker,{exact:true})).toHaveCount(0);
 await page.clock.fastForward(12000);await expect(latest(page)).toContainText(en.invalidPlacement);
 // A second rejection: both are in the log.
 await reject(page);await expect(status(page)).toContainText(en.invalidPlacement);
 await expect(latest(page)).toHaveAttribute('aria-expanded','false');
 await latest(page).click();await expect(latest(page)).toHaveAttribute('aria-expanded','true');
 await expect(log(page)).toBeVisible();await expect(log(page)).toHaveAttribute('readonly','');
 const lines=(await log(page).inputValue()).split('\n');
 expect(lines).toHaveLength(2);for(const line of lines)expect(line).toMatch(new RegExp(`^(\\[.+\\] )?${en.invalidPlacement.replace('.','\\.')}$`));
 // The log grows upward over the map and stays on screen.
 const l=(await log(page).boundingBox())!;expect(l.y+l.height).toBeLessThanOrEqual(t.y);expect(l.y).toBeGreaterThanOrEqual(0);
 await log(page).focus();await page.keyboard.press('Escape');
 await expect(log(page)).toHaveCount(0);await expect(latest(page)).toBeFocused();
 // The expanded ticker is only the log: no report button (the Error dialog is for real errors).
 await latest(page).click();await expect(log(page)).toBeVisible();await expect(ticker(page).getByRole('button')).toHaveCount(1);
 await latest(page).click();await expect(log(page)).toHaveCount(0);
 await page.screenshot({path:testInfo.outputPath('messages-en-desktop-status.png')});
 // Settings → Game message display: Show news ticker first, then the style; no display time.
 await openPanel(page,'settings');const settings=page.getByTestId('message-settings');
 await expect(settings.locator('legend')).toHaveText(en.messageSettings);
 await expect(settings.locator('label').first()).toHaveText(en.showNewsTicker);await expect(settings.getByRole('slider')).toHaveCount(0);
 const style=settings.getByLabel(en.messageStyle,{exact:true});
 await expect(style).toHaveValue('ticker');await expect(style.locator('option')).toHaveText([en.messageStyleBox,en.messageStyleTicker]);
 await settings.scrollIntoViewIfNeeded();await page.screenshot({path:testInfo.outputPath('messages-en-settings.png')});
 await style.selectOption('box');
 expect(JSON.parse((await stored(page))!)).toEqual({style:'box',ticker:true});
 await closePanel(page);
 await reject(page);
 const box=page.getByTestId('message-box');await expect(box).toHaveCount(1);await expect(box).toHaveAttribute('role','alert');
 await expect(box).toContainText(en.invalidPlacement);await expect(box.locator('.message-icon')).toBeVisible();await expect(status(page)).toHaveText('');
 await page.clock.fastForward(12000);await expect(box).toHaveCount(1);
 await page.screenshot({path:testInfo.outputPath('messages-en-desktop-box.png')});
 await box.getByRole('button',{name:en.messageDismiss,exact:true}).click();await expect(box).toHaveCount(0);
 await expect(latest(page)).toContainText(en.invalidPlacement);
 // Back to the news ticker: no box, the ticker and the live region carry it.
 await openPanel(page,'settings');await style.selectOption('ticker');
 expect(JSON.parse((await stored(page))!)).toEqual({style:'ticker',ticker:true});
 await closePanel(page);await reject(page);await expect(status(page)).toContainText(en.invalidPlacement);
 await expect(page.getByTestId('message-box')).toHaveCount(0);await expect(latest(page)).toContainText(en.invalidPlacement);
 // An unexpected error is persistent in either style, with its details; a loop of the same error is one message.
 await clientError(page,'probe failure');await clientError(page,'probe failure');
 const crash=page.getByTestId('message-box').filter({hasText:'probe failure'});await expect(crash).toHaveCount(1);
 await expect(crash).toHaveAttribute('data-source','client');await expect(crash).toContainText(en.unexpectedError.replace('{message}','probe failure'));
 await page.evaluate(()=>{const r=Promise.reject(new DOMException('cancelled','AbortError'));window.dispatchEvent(new PromiseRejectionEvent('unhandledrejection',{promise:r,reason:new DOMException('cancelled','AbortError')}));r.catch(()=>{});});
 await expect(page.getByTestId('message-box')).toHaveCount(1);
 // Details: the copyable report with build, protocol, content set, the error and the recent messages.
 const detailsButton=crash.getByRole('button',{name:en.messageDetails,exact:true});await detailsButton.click();
 const dialog=page.getByRole('dialog',{name:en.errorTitle});await expect(dialog).toBeVisible();await expect(dialog).toContainText(en.errorOccurred);
 const details=await page.getByTestId('error-details').inputValue();
 expect(details).toContain('probe failure');expect(details).toMatch(/at .+/);
 for(const part of [`${en.reportBuild}: `,`${en.reportProtocol}: 18`,`${en.reportContentSet}: `,`${en.reportWorld}: `,`${en.reportRole}: owner`,`${en.reportRecent}:`,en.invalidPlacement,`${en.reportSteps}:`])expect(details).toContain(part);
 await dialog.getByRole('button',{name:en.errorReportCopy,exact:true}).click();
 await expect(page.getByTestId('error-details-copy')).toHaveText(en.errorReportCopied);
 expect(await page.evaluate(()=>navigator.clipboard.readText())).toBe(details);
 await dialog.getByRole('button',{name:en.messageOk,exact:true}).click();await expect(dialog).toHaveCount(0);await expect(detailsButton).toBeFocused();
 await detailsButton.click();await expect(dialog).toBeVisible();
 await page.keyboard.press('Escape');await expect(page.getByRole('dialog',{name:en.errorTitle})).toHaveCount(0);
 await crash.getByRole('button',{name:en.messageDismiss,exact:true}).click();
 // Show news ticker off hides it across a reload; corrupt storage falls back to the defaults.
 await openPanel(page,'settings');await settings.getByLabel(en.showNewsTicker,{exact:true}).uncheck();await expect(ticker(page)).toHaveCount(0);
 await page.reload();await ready(page);await expect(ticker(page)).toHaveCount(0);
 await page.evaluate(()=>localStorage.setItem('freetrain-online.messages.v1','{"style":"box","displayTime":11,"ticker":"no"}'));
 await page.reload();await ready(page);await expect(ticker(page)).toBeVisible();
 await openPanel(page,'settings');await expect(settings.getByLabel(en.messageStyle,{exact:true})).toHaveValue('box');
 // A preference stored with the retired status-bar style and display time reads as the news ticker.
 await page.evaluate(()=>localStorage.setItem('freetrain-online.messages.v1','{"style":"status","displayTime":1,"ticker":true}'));
 await page.reload();await ready(page);await openPanel(page,'settings');await expect(settings.getByLabel(en.messageStyle,{exact:true})).toHaveValue('ticker');
 expect(errors).toEqual([]);
});

test('P9-08 JA 390 px touch: the ticker shares the control row, taps open the log and messages read in Japanese',async({browser,baseURL},testInfo)=>{
 test.setTimeout(60000);
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const page=await context.newPage();const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 try{
  await page.goto('/');await ready(page,'ja');
  await expect(latest(page)).toContainText(ja.newsTickerEmpty);
  const nav=(await page.locator('.map-navigation').boundingBox())!,t=(await latest(page).boundingBox())!;
  expect(nav.x).toBeGreaterThanOrEqual(0);expect(nav.x+nav.width).toBeLessThanOrEqual(390);expect(t.height).toBeGreaterThanOrEqual(44);
  await clientError(page,'probe');
  const crash=page.getByTestId('message-box');await expect(crash).toContainText(ja.unexpectedError.replace('{message}','probe'));
  await expect(crash.getByRole('button',{name:ja.messageDismiss,exact:true})).toBeVisible();
  await expect(latest(page)).toContainText(ja.unexpectedError.replace('{message}','probe'));
  await expect(latest(page).locator('.message-icon')).toBeVisible();
  await latest(page).tap();await expect(log(page)).toBeVisible();
  const l=(await log(page).boundingBox())!;expect(l.x).toBeGreaterThanOrEqual(0);expect(l.x+l.width).toBeLessThanOrEqual(390);expect(l.y).toBeGreaterThanOrEqual(0);
  expect(await log(page).inputValue()).toMatch(/^(\[\d+年\d+月\d+日.+\] )?予期しないエラーが発生しました：probe$/);
  await page.screenshot({path:testInfo.outputPath('messages-ja-narrow.png')});
  await latest(page).tap();await expect(log(page)).toHaveCount(0);
  await crash.getByRole('button',{name:ja.messageDismiss,exact:true}).tap();await expect(crash).toHaveCount(0);
  await openPanel(page,'settings','ja');const settings=page.getByTestId('message-settings');
  await expect(settings).toContainText(ja.messageSettings);await expect(settings.getByLabel(ja.messageStyle,{exact:true})).toHaveValue('ticker');
  await expect(settings.getByLabel(ja.messageStyle,{exact:true}).locator('option')).toHaveText([ja.messageStyleBox,ja.messageStyleTicker]);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
