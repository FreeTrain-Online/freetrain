<script lang="ts">
  import logoUrl from '../../public/assets/ui/freetrain-online-logo.svg?url';
  import { attribution, chapters, type Locale } from './content.ts';
  const parts = location.pathname.split('/').filter(Boolean);
  const locale: Locale = parts.at(-2) === 'ja' ? 'ja' : 'en';
  const requested = parts.at(-1)?.replace(/\.html$/, '');
  const list = chapters[locale];
  const chapter = list.find(item => item.id === requested) ?? list[0];
  const index = list.indexOf(chapter);
  const other: Locale = locale === 'en' ? 'ja' : 'en';
  let anchor = $state(location.hash);
  const updateAnchor = () => { anchor = location.hash; };
  const href = (language: Locale, id: string, anchor = '') => `${import.meta.env.BASE_URL}${language}/${id}.html${anchor}`;
  const labels = locale === 'en'
    ? { contents: 'Chapters', inChapter: 'On this page', related: 'Related chapters', previous: 'Previous', next: 'Next', home: 'Manual home', skip: 'Skip to content', language: 'Language' }
    : { contents: '章', inChapter: 'このページ', related: '関連する章', previous: '前へ', next: '次へ', home: 'マニュアルのトップ', skip: '本文へ移動', language: '言語' };
</script>

<svelte:head>
  <title>{chapter.title} · FreeTrain Online</title>
  <meta name="description" content={chapter.intro}/>
  <meta name="viewport" content="width=device-width, initial-scale=1"/>
</svelte:head>
<svelte:window onhashchange={updateAnchor}/>
<a class="skip" href="#content">{labels.skip}</a>
<header class="site-header">
  <a class="brand" href={href(locale, 'interface')} aria-label={labels.home}><img class="brand-logo" src={logoUrl} width="72" height="54" alt=""/><span>FreeTrain <strong>Online</strong><small>{locale === 'en' ? 'Player manual' : 'プレイヤーマニュアル'}</small></span></a>
  <nav class="language" aria-label={labels.language}>
    <a href={href('en', chapter.id, anchor)} lang="en" aria-current={locale === 'en' ? 'page' : undefined}>English</a>
    <a href={href('ja', chapter.id, anchor)} lang="ja" aria-current={locale === 'ja' ? 'page' : undefined}>日本語</a>
  </nav>
</header>
<div class="layout">
  <nav class="chapters" aria-label={labels.contents}>
    <h2>{labels.contents}</h2>
    <ol>{#each list as item, i}<li><a href={href(locale, item.id)} aria-current={item.id === chapter.id ? 'page' : undefined}><span class="number">{String(i + 1).padStart(2, '0')}</span>{item.title}</a></li>{/each}</ol>
  </nav>
  <main id="content" tabindex="-1">
    <p class="eyebrow">{locale === 'en' ? `Chapter ${index + 1}` : `第${index + 1}章`}</p>
    <h1>{chapter.title}</h1>
    <p class="intro">{chapter.intro}</p>
    {#if chapter.id === 'stations'}
      <figure class="service-flow" aria-label={locale === 'en' ? 'Passenger service connection' : '旅客運行のつながり'}>
        <div><span>{locale === 'en' ? 'Track' : '線路'}</span><b aria-hidden="true">→</b><span>{locale === 'en' ? 'Platform' : 'ホーム'}</span><b aria-hidden="true">→</b><span>{locale === 'en' ? 'Station' : '駅'}</span><b aria-hidden="true">→</b><span>{locale === 'en' ? 'Stopping train' : '停車する列車'}</span></div>
        <figcaption>{locale === 'en' ? 'Check each connection when passengers cannot board.' : '乗客が乗れない場合は各接続を確認します。'}</figcaption>
      </figure>
    {/if}
    <nav class="sections" aria-label={labels.inChapter}>
      <h2>{labels.inChapter}</h2>
      <ul>{#each chapter.sections as section}<li><a href={`#${section.id}`}>{section.title}</a></li>{/each}</ul>
    </nav>
    {#each chapter.sections as section}
      <section id={section.id}>
        <h2>{section.title}</h2>
        {#each section.body as paragraph, paragraphIndex}
          {#if Array.isArray(paragraph)}<ul class="body-list">{#each paragraph as item}<li>{item}</li>{/each}</ul>{:else}<p>{paragraph}</p>{/if}
          {#if paragraphIndex === 0 && section.screenshot}
            <figure class="action-shot">
              <img src={`${import.meta.env.BASE_URL}screenshots/${section.screenshot.file}`} width={section.screenshot.width} height={section.screenshot.height} alt={section.screenshot.alt} loading="lazy" decoding="async"/>
              <figcaption>{section.screenshot.caption}</figcaption>
            </figure>
          {/if}
        {/each}
        {#if section.external}<p class="external"><a href={section.external.href} target="_blank" rel="noopener noreferrer">{section.external.label}</a></p>{/if}
        {#if section.links?.length}<p class="related"><strong>{labels.related}:</strong> {#each section.links as id, i}{#if i}{', '}{/if}<a href={href(locale, id)}>{list.find(item => item.id === id)?.title}</a>{/each}</p>{/if}
      </section>
    {/each}
    <nav class="page-nav" aria-label={labels.contents}>
      {#if index > 0}<a href={href(locale, list[index - 1].id)}><span>{labels.previous}</span>{list[index - 1].title}</a>{/if}
      {#if index < list.length - 1}<a class="next" href={href(locale, list[index + 1].id)}><span>{labels.next}</span>{list[index + 1].title}</a>{/if}
    </nav>
    <footer>{attribution[locale]}</footer>
  </main>
</div>
