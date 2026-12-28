// The world's default departure bell (owner request, 25 December 2026). ExAV has only the
// platform's own choice, and every new platform starts with the standard bell. Here a
// platform with the standard bell has no choice of its own and rings the world's default,
// which only the Owner sets; `ownBell` marks a platform that keeps the standard bell itself.
import type {Definition,StationPlatform} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';

/** DepartureBellContribution.DEFAULT. */
export const standardBellId='{9B087AEA-6E9C-48cd-A1F3-1B774500752E}';
/** Worlds with stations. A terrain world gains the setting when it becomes a railway world. */
export const defaultBellAvailable=(read:ReadState|undefined)=>!!read&&['terrain-state-1','mixed-railway-1'].includes(read.ruleset??'');
export const defaultBellId=(read:ReadState|undefined)=>read?.mixed?.defaultBell?.contributionId??standardBellId;
/** The platform's own bell, or '' when it follows the world's default. */
export const ownBellId=(p:Pick<StationPlatform,'bell'|'ownBell'>)=>!p.ownBell&&p.bell.contributionId===standardBellId?'':p.bell.contributionId;
/** A platform's bell as a command names it. */
export type PlatformBell={bell:Definition;ownBell?:true};
/** The command members for a choice made with ownBellId's values; undefined when the bell is not installed. */
export function platformBell(bells:readonly Definition[],id:string):PlatformBell|undefined {
 const bell=bells.find(b=>b.contributionId===(id||standardBellId));
 return bell&&(id===standardBellId?{bell,ownBell:true}:{bell});
}
