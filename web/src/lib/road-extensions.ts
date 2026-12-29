import { cityProfile } from './city-state.ts';

// RoadAccessory/DummyCar menus open pickers over these catalogs. The bundled plugins
// declare the port-original cars and no road accessory; optional packs add both.
const labels = { roadAccessory: 'roadAccessories', DummyCar: 'roadCars' } as const;
export const roadExtensions = cityProfile.roadExtensions.map(extension => ({
  sourceType: extension.sourceType, count: extension.definitions.length,
  label: labels[extension.sourceType as keyof typeof labels],
}));
