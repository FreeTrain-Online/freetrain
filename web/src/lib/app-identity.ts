// Shared with build tooling and browser tests without loading locale catalogs.
export const appName = 'FreeTrain Online';
// P9-08: the build named in error reports. Vite defines __FREETRAIN_BUILD__ (FREETRAIN_ONLINE_BUILD,
// else the Git commit); tooling that imports this file without Vite sees "development".
declare const __FREETRAIN_BUILD__: string | undefined;
export const buildIdentity: string = typeof __FREETRAIN_BUILD__ === 'string' ? __FREETRAIN_BUILD__ : 'development';
// P9-13 (P9-D006): the save format this build reads and writes, shown in About and used to explain a
// rejected save. scripts/reconcile-workflow-delivery.py checks it against SaveCodec.Version.
export const saveFormatVersion = 14;
