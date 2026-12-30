# FreeTrain Online player manual

This is a stand-alone English/Japanese website. It has eight chapter URLs per
language, stable section anchors and no dependency on a game session. The build
output is `web/manual/dist`, separate from `web/dist`.

## Components

- **Svelte 5 + Vite**, using the same pinned Deno dependencies as the game.
  Svelte keeps the language switch, chapter list, section links and cross-links
  in one small component. No router, SvelteKit, UI library or backend is needed
  for these fixed pages.
- **`src/locales/<tag>.ts`** holds one language's chapters, with the same stable IDs
  in each. `languages.ts` lists the languages and chapters, and `content.ts` binds
  them. See [Localization](../../doc/localization.md) to add or change a language.
  The header uses the game's SVG logo. Four map screenshots show terrain raising, a track
  route, platform placement and a block signal. The track image is supplied by the
  owner; the other three are literal crops of browser test captures.
- **Multi-page Vite build** emits real `<tag>/*.html` files, such as `en/city.html`, so
  direct chapter links work on GitHub Pages without SPA fallback rules.
- **Native `<dialog>` in the game** hosts the site in an iframe. Its URL is set
  at build time; the site remains independently usable.

## Build and preview

From `web/`:

```sh
deno task manual:build
deno run -A npm:vite@8.3.8 preview --config manual/vite.config.ts --host 127.0.0.1 --port 5174
```

The default base is `/freetrain/`, for `https://freetrain-online.github.io/freetrain/`.
Set `FREETRAIN_MANUAL_BASE=/` for a custom-domain root. The game defaults to
that Pages URL; set `FREETRAIN_ONLINE_MANUAL_URL` when building the game to use
another hosted manual or a local preview. Include the trailing slash.

The Pages workflow publishes `web/manual/dist` from `main` or on manual dispatch.
Set the repository Pages source to **GitHub Actions**. The workflow does not
publish the game app.

## Content boundary

The chapter outline follows the P9-HELP checklist and the delivered browser
workflows. Historical Word chapters 2–4 and the later online manual inform the
journeys, while the ExAV source review and completed browser behavior determine
current wording. The saves and troubleshooting chapters cover Save 15,
ExAV import reports, checkpoint recovery and missing pictures or sounds.
Credits and license notices remain in the game's About views. See the
[chapter review and browser evidence](../../doc/parity/parity-manual-site.md#p10-14-chapter-review).
