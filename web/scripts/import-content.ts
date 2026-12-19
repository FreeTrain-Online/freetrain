const checkOnly = Deno.args.includes('--check');
const cliDll = new URL('../../src/FreeTrain.Online.Plugins.Cli/bin/Debug/net10.0/freetrain-plugins.dll', import.meta.url).pathname;
const releaseCliDll = new URL('../../src/FreeTrain.Online.Plugins.Cli/bin/Release/net10.0/freetrain-plugins.dll', import.meta.url).pathname;
const pluginsDir = new URL('../../plugins', import.meta.url).pathname;
const cacheDir = new URL('../../.cache/prepared-content', import.meta.url).pathname;
const projectFile = new URL('../../src/FreeTrain.Online.Plugins.Cli/FreeTrain.Online.Plugins.Cli.csproj', import.meta.url).pathname;

function exists(path: string): boolean {
  try { Deno.statSync(path); return true; } catch { return false; }
}

const subArgs = checkOnly
  ? ['check', pluginsDir]
  : ['prepare', pluginsDir, '--output', cacheDir];

let cmdArgs: string[];
if (exists(cliDll)) {
  cmdArgs = [cliDll, ...subArgs];
} else if (exists(releaseCliDll)) {
  cmdArgs = [releaseCliDll, ...subArgs];
} else {
  cmdArgs = ['run', '--project', projectFile, '--', ...subArgs];
}

const result = await new Deno.Command('dotnet', {
  args: cmdArgs,
  stdout: 'inherit',
  stderr: 'inherit',
}).output();
if (!result.success) Deno.exit(result.code);
