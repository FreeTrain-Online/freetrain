// A body entry is a paragraph, or an array of strings shown as a bulleted list.
// external is one outside link shown after the body (opens in a new tab).
// A screenshot follows the first body entry. parts are titled blocks inside one section, after its body.
export type Block = { title: string; body: (string | string[])[]; screenshot?: { file: string; width: number; height: number; caption: string; alt: string } };
export type Section = Block & { id: string; parts?: Block[]; links?: string[]; external?: { href: string; label: string } };
export type Chapter = { id: string; title: string; intro: string; sections: Section[] };
/** One language's manual: locales/<tag>.ts exports these names. */
export interface ManualText {
  labels: Record<'playerManual' | 'home' | 'contents' | 'chapterNumber' | 'inChapter' | 'related' | 'previous' | 'next' | 'skip' | 'language'
    | 'passengerFlow' | 'flowTrack' | 'flowPlatform' | 'flowStation' | 'flowTrain' | 'flowHelp', string>;
  attribution: string;
  chapters: Chapter[];
}

export const issueTracker = 'https://github.com/FreeTrain-Online/freetrain/issues';
