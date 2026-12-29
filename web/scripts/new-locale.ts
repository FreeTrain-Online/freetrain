/** Starts a language: copies the English text that a translator works from. See doc/localization.md.
 *   deno task locale:new sv [--manual] */
import { canonicalLocale } from '../src/lib/locale-matching.ts';
import { manualChapters } from '../manual/src/languages.ts';

async function start(tag: string, withManual: boolean, web = new URL('../', import.meta.url)) {
  if (canonicalLocale(tag) !== tag) throw new Error(`Use the canonical language tag${canonicalLocale(tag) ? `: ${canonicalLocale(tag)}` : ', such as sv, pt-BR or zh-Hant'}`);
  const english = new URL('src/locales/en/', web), target = new URL(`src/locales/${tag}/`, web);
  // Fails when the language has been started, so no translation is overwritten.
  if (withManual) await Deno.mkdir(new URL(`manual/${tag}/`, web)); else await Deno.mkdir(target);
  if (withManual) {
    await Deno.copyFile(new URL('manual/src/locales/en.ts', web), new URL(`manual/src/locales/${tag}.ts`, web));
    for (const chapter of manualChapters) {
      const page = await Deno.readTextFile(new URL(`manual/en/${chapter}.html`, web));
      await Deno.writeTextFile(new URL(`manual/${tag}/${chapter}.html`, web), page.replace('<html lang="en">', `<html lang="${tag}">`));
    }
    console.log(`Manual started. Translate web/manual/src/locales/${tag}.ts, then register ${tag} in web/manual/src/languages.ts and content.ts.`);
    return;
  }
  for (const file of ['app', 'formats', 'gallery', 'names', 'reports']) await Deno.copyFile(new URL(`${file}.json`, english), new URL(`${file}.json`, target));
  console.log(`Started web/src/locales/${tag}/. Translate its files, then register ${tag} in web/src/lib/localization.ts.`);
}
if (import.meta.main) {
  const tag = Deno.args.find(a => !a.startsWith('--'));
  if (!tag) { console.error('Usage: deno task locale:new <language tag> [--manual]'); Deno.exit(1); }
  await start(tag, Deno.args.includes('--manual'));
}
