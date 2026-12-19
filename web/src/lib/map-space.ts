import type { Map, Position } from '../generated/contracts.ts';
import { WorldSpace, type SpatialMap } from './map-geometry.ts';
export function mapSpace(map:Map):SpatialMap {
  switch(map.coordinateSystem) {
    case 'hv':return new WorldSpace(map.width,map.height,map.levels);
    default:throw new Error('Unsupported coordinate system');
  }
}
export function homeLocation(map:Map):Position {
  return new WorldSpace(map.width,map.height,map.levels).location({h:Math.floor(map.width/2),v:Math.floor(map.height/2),z:0});
}
