import { fileURLToPath } from 'node:url';

const localPath = (relativePath: string) => fileURLToPath(new URL(relativePath, import.meta.url));
const checkOnly = Deno.args.includes('--check');
const cliDll = localPath('../../src/FreeTrain.Online.Plugins.Cli/bin/Debug/net10.0/freetrain-plugins.dll');
const releaseCliDll = localPath('../../src/FreeTrain.Online.Plugins.Cli/bin/Release/net10.0/freetrain-plugins.dll');
const pluginsDir = localPath('../../plugins');
const cacheDir = localPath('../../.cache/prepared-content');
const projectFile = localPath('../../src/FreeTrain.Online.Plugins.Cli/FreeTrain.Online.Plugins.Cli.csproj');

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
