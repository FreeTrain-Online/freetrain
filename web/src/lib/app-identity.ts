// Shared with build tooling and browser tests without loading locale catalogs.
export const appName = 'FreeTrain Online';
// P9-08: the build named in error reports. Vite defines __FREETRAIN_BUILD__ (FREETRAIN_ONLINE_BUILD,
// else the Git commit); tooling that imports this file without Vite sees "development".
declare const __FREETRAIN_BUILD__: string | undefined;
export const buildIdentity: string = typeof __FREETRAIN_BUILD__ === 'string' ? __FREETRAIN_BUILD__ : 'development';
