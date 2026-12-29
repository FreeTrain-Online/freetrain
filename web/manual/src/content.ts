import type { Locale } from './languages.ts';
import type { ManualText } from './types.ts';
import * as en from './locales/en.ts';
import * as ja from './locales/ja.ts';

export const manual: Record<Locale, ManualText> = { en, ja };
