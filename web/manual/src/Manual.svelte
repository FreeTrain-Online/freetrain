<script lang="ts">
  import logoUrl from '../../public/ui/freetrain-online-logo.svg?url';
  import { manual } from './content.ts';
  import { manualLanguages, type Locale } from './languages.ts';
  import type { Block } from './types.ts';
  const parts = location.pathname.split('/').filter(Boolean);
  const languages = Object.entries(manualLanguages) as [Locale, (typeof manualLanguages)[Locale]][];
  const locale: Locale = languages.find(([id]) => id === parts.at(-2))?.[0] ?? 'en';
  const { labels, attribution, chapters: list } = manual[locale];
  const requested = parts.at(-1)?.replace(/\.html$/, '');
  const chapter = list.find(item => item.id === requested) ?? list[0];
  const index = list.indexOf(chapter);
  let anchor = $state(location.hash);
  const updateAnchor = () => { anchor = location.hash; };
  const href = (language: Locale, id: string, anchor = '') => `${import.meta.env.BASE_URL}${language}/${id}.html${anchor}`;
</script>

{#snippet content({ body, screenshot }: Block)}
  {#each body as paragraph, paragraphIndex}
    {#if Array.isArray(paragraph)}<ul class="body-list">{#each paragraph as item}<li>{item}</li>{/each}</ul>{:else}<p>{paragraph}</p>{/if}
    {#if paragraphIndex === 0 && screenshot}
      <figure class="action-shot">
        <img src={`${import.meta.env.BASE_URL}screenshots/${screenshot.file}`} width={screenshot.width} height={screenshot.height} alt={screenshot.alt} loading="lazy" decoding="async"/>
        <figcaption>{screenshot.caption}</figcaption>
      </figure>
    {/if}
  {/each}
{/snippet}

<svelte:head>
  <title>{chapter.title} · FreeTrain Online</title>
  <meta name="description" content={chapter.intro}/>
  <meta name="viewport" content="width=device-width, initial-scale=1"/>
</svelte:head>
<svelte:window onhashchange={updateAnchor}/>
<a class="skip" href="#content">{labels.skip}</a>
<header class="site-header">
  <a class="brand" href={href(locale, 'interface')} aria-label={labels.home}><img class="brand-logo" src={logoUrl} width="72" height="54" alt=""/><span>FreeTrain <strong>Online</strong><small>{labels.playerManual}</small></span></a>
  <nav class="language" aria-label={labels.language}>
    {#each languages as [id, { label, direction }] (id)}<a href={href(id, chapter.id, anchor)} lang={id} dir={direction} aria-current={id === locale ? 'page' : undefined}>{label}</a>{/each}
  </nav>
</header>
<div class="layout">
  <nav class="chapters" aria-label={labels.contents}>
    <h2>{labels.contents}</h2>
    <ol>{#each list as item, i}<li><a href={href(locale, item.id)} aria-current={item.id === chapter.id ? 'page' : undefined}><span class="number">{String(i + 1).padStart(2, '0')}</span>{item.title}</a></li>{/each}</ol>
  </nav>
  <main id="content" tabindex="-1">
    <p class="eyebrow">{labels.chapterNumber.replace('{number}', String(index + 1))}</p>
    <h1>{chapter.title}</h1>
    <p class="intro">{chapter.intro}</p>
    {#if chapter.id === 'stations'}
      <figure class="service-flow" aria-label={labels.passengerFlow}>
        <div><span>{labels.flowTrack}</span><b aria-hidden="true">→</b><span>{labels.flowPlatform}</span><b aria-hidden="true">→</b><span>{labels.flowStation}</span><b aria-hidden="true">→</b><span>{labels.flowTrain}</span></div>
        <figcaption>{labels.flowHelp}</figcaption>
      </figure>
    {/if}
    <nav class="sections" aria-label={labels.inChapter}>
      <h2>{labels.inChapter}</h2>
      <ul>{#each chapter.sections as section}<li><a href={`#${section.id}`}>{section.title}</a></li>{/each}</ul>
    </nav>
    {#each chapter.sections as section}
      <section id={section.id}>
        <h2>{section.title}</h2>
        {@render content(section)}
        {#each section.parts ?? [] as part}
          <h3>{part.title}</h3>
          {@render content(part)}
        {/each}
        {#if section.external}<p class="external"><a href={section.external.href} target="_blank" rel="noopener noreferrer">{section.external.label}</a></p>{/if}
        {#if section.links?.length}<p class="related"><strong>{labels.related}:</strong> {#each section.links as id, i}{#if i}{', '}{/if}<a href={href(locale, id)}>{list.find(item => item.id === id)?.title}</a>{/each}</p>{/if}
      </section>
    {/each}
    <nav class="page-nav" aria-label={labels.contents}>
      {#if index > 0}<a href={href(locale, list[index - 1].id)}><span>{labels.previous}</span>{list[index - 1].title}</a>{/if}
      {#if index < list.length - 1}<a class="next" href={href(locale, list[index + 1].id)}><span>{labels.next}</span>{list[index + 1].title}</a>{/if}
    </nav>
    <footer>{attribution}</footer>
  </main>
</div>
