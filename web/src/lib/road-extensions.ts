import { cityProfile } from './city-state.ts';

// RoadAccessory/DummyCar menus open pickers over these catalogs. Stable bundled
// content declares no instances and generation fails closed if one appears.
const labels = { roadAccessory: 'roadAccessories', DummyCar: 'roadCars' } as const;
export const roadExtensions = cityProfile.roadExtensions.map(extension => ({
  sourceType: extension.sourceType, count: extension.definitions.length,
  label: labels[extension.sourceType as keyof typeof labels],
}));
