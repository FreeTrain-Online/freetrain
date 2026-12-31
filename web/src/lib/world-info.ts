// The world's name, author and description (owner request, 31 December 2026). ExAV saves only the
// name. All three belong to the shared world, so only the Owner changes them (WorldInfoDialog.svelte).
import type {Terrain,WorldInfo} from '../generated/contracts.ts';

/** WorldInfo.cs. */
export const maximumName=128,maximumAuthor=128,maximumDescription=2000;
const controls=/[\u0000-\u001f\u007f-\u009f]/u;
export const validWorldLine=(value:string)=>value.length<=maximumName&&!controls.test(value);
export const validWorldInfo=(info:Pick<Terrain,'name'|'author'|'description'>)=>!controls.test(info.name)&&!controls.test(info.author??'')&&
 !controls.test((info.description??'').replaceAll('\n',''));
export const worldInfo=({name,author,description}:Pick<Terrain,'name'|'author'|'description'>):WorldInfo=>
 ({name,...(author===undefined?{}:{author}),...(description===undefined?{}:{description})});
/** The terrain under another description: a member the change leaves out is gone. */
export function withWorldInfo<T extends Pick<Terrain,'name'|'author'|'description'>>(terrain:T,info:WorldInfo):T {
 const {author:_author,description:_description,...rest}=terrain;
 return {...rest,...worldInfo(info)} as T;
}
