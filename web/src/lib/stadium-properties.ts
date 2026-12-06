// Stable ExAV soccerStadium StadiumPropertyDialog, Game.createListItem and
// OpponentTeam. Original authors, LGPL-2.1-or-later. P8-19.
import overlay from '../../../content/localization/exav-stable-bundled/stadium-en.json' with {type:'json'};
import {gameDate} from './game-time.ts';
import type {Locale} from './localization.ts';
import type {ReadState} from './session-client.ts';
import type {RenameStadium} from '../generated/contracts.ts';

/** A published stadium row (read state is deeply read-only). */
export type Stadium=NonNullable<NonNullable<ReadState['mixed']>['economy']>['stadiums'][number];
export type StadiumGame=Stadium['games'][number];

type Entry={original:string;text:string;status:string};
const entries=overlay.entries as Record<string,Entry>;
/** OpponentTeam.OPPONENTS has 18 teams; games store the index (P8-04). */
export const opponentCount=18;
/** Fictional proper nouns: the source name in Japanese; in English a parody with the real city (ECON-T010). */
export function opponentName(index:number,locale:Locale):string {
 const e=entries[`opponent/${index}`];
 if(!Number.isInteger(index)||!e)throw new RangeError('Unknown opponent');
 return locale==='en'&&e.status==='wording-reviewed'?e.text:e.original;
}
export const publishedStadium=(read:ReadState|undefined,id:string):Stadium|undefined=>read?.mixed?.economy?.stadiums.find(s=>s.ownerId===id);
/** Game.createListItem: `date.month+"/"+date.day`. */
export function gameDay(minute:string):string {const d=gameDate(minute);return `${d.month}/${d.day}`;}
/** pastGames: the record list, earliest first; each game leaves it 28 days after it was played. */
export function recentGames(s:Stadium):readonly StadiumGame[] {const games=new Map(s.games.map(g=>[g.id,g]));return s.past.map(id=>games.get(id)!);}
/** futureGames: the unplayed games in scheduling order (ECON-D034, StadiumState.Future). */
export const upcomingGames=(s:Stadium):readonly StadiumGame[]=>s.games.filter(g=>g.result===null);
/** The source score string from the stadium's side: s1-s2 for a win or draw, s2-s1 for a loss. */
export const gameScore=(g:StadiumGame):string=>g.result?`${g.result.score.home}-${g.result.score.away}`:'';
/** labelwinlose: Loses = maches - wins - draws; the record resets every new year. */
export const seasonRecord=(s:Stadium)=>({wins:s.wins,losses:s.matches-s.wins-s.draws,draws:s.draws});
/** reinforce/doPR: +10, at most 100, charged even at the cap. */
export const investedLevel=(level:number)=>Math.min(100,level+10);
export const maximumStadiumName=256;
// Mirrors StadiumSeason.StadiumName (server authoritative): trimmed; empty is
// unnamed (null); over 256 UTF-16 units or a control character is refused.
const control=/[\u0000-\u001f\u007f-\u009f]/;
export function stadiumNameValue(text:string):{valid:boolean;value:string|null} {
 const trimmed=text.trim();
 return {valid:trimmed.length<=maximumStadiumName&&!control.test(trimmed),value:trimmed.length?trimmed:null};
}
/** The names a draft was edited from: game phases never change them, only a rename does. */
export type NameBasis={stadiumName:string|null;teamName:string|null};
export const nameBasis=(s:Stadium):NameBasis=>({stadiumName:s.stadiumName,teamName:s.teamName});
export const sameBasis=(a:NameBasis,b:NameBasis)=>a.stadiumName===b.stadiumName&&a.teamName===b.teamName;
/** StadiumPropertyDialog.onOK: both names at once, fenced on the confirmed names. */
export function renameCommand(ownerId:string,basis:NameBasis,stadiumName:string,teamName:string):RenameStadium {
 return {kind:'renameStadium',ownerId,expectedStadiumName:basis.stadiumName,expectedTeamName:basis.teamName,stadiumName,teamName};
}
