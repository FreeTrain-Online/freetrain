// The manual's languages and chapter pages. The game links to a language listed here and to
// English otherwise. vite.config.ts builds one page per language and chapter, from <tag>/<chapter>.html.
export const manualLanguages = {
  en: { label: 'English', direction: 'ltr' },
  ja: { label: '日本語', direction: 'ltr' },
} as const satisfies Record<string, { label: string; direction: 'ltr' | 'rtl' }>;
export type Locale = keyof typeof manualLanguages;
export const manualChapters = ['interface', 'worlds', 'railway', 'stations', 'trains', 'city', 'saves', 'troubleshooting'] as const;
