# Getting started

This guide shows how to run FreeTrain Online on your own computer, choose the first
world, keep your saves and play with others. To learn the game itself, read the
[player manual](https://freetrain-online.github.io/freetrain/) (English and Japanese).
**Game → Help** opens the same manual inside the game.

## Install

You need:

- the [.NET 10.0 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- [Deno](https://docs.deno.com/runtime/getting_started/installation/) 2.9.8 or a later 2.9 release
- a current browser. The map is smoothest with WebGL2 and a graphics card, but works without them.

Then get this repository. Run all commands below from its top directory.

## Start the game

1. Start the server and leave it running:

   ```sh
   dotnet run -c Release --project src/FreeTrain.Online.Server
   ```

2. In another terminal, build the web client. Do this once, and again after each update:

   ```sh
   deno task --cwd web build
   ```

3. Serve the web client:

   ```sh
   deno task --cwd web preview
   ```

4. Open the address that the last command prints, and choose **Connect**. You don't need
   an access key on your own computer.

Restart the server and rebuild the client together when you update. A client that does
not match the server is refused.

To stop, press Ctrl+C in both terminals. The server saves the world as it shuts down, and
the next start continues from there, paused.

## Choose the first world

Without a saved world, the server creates a random one: 400 × 600 voxels, with hills, some
forest and perhaps a lake, a river or a coast. You can replace it at any time with
**Game → New world**.

To change what the server creates, set these environment variables before you start it:

| Variable | Default | Meaning |
| --- | --- | --- |
| `FreeTrainOnline__StartupWorld__Width` | 400 | Map width |
| `FreeTrainOnline__StartupWorld__Height` | 600 | Map length |
| `FreeTrainOnline__StartupWorld__Hills` | 35 | How hilly, from 0 to 100 |
| `FreeTrainOnline__StartupWorld__TreesPercent` | 15 | Forest cover, from 0 to 90 |
| `FreeTrainOnline__StartupWorld__Water` | `Random` | `Random`, `Dry`, `Lake`, `River` or `Coast` |
| `FreeTrainOnline__StartupWorld__Seed` | random | A whole number. The same number gives the same map |

For example, on Linux and macOS:

```sh
FreeTrainOnline__StartupWorld__Water=Coast dotnet run -c Release --project src/FreeTrain.Online.Server
```

In PowerShell:

```powershell
$env:FreeTrainOnline__StartupWorld__Water = "Coast"
dotnet run -c Release --project src/FreeTrain.Online.Server
```

These settings do nothing when there is a saved world to continue. A few seeds have no
valid map. The server then picks another random seed, but stops with an error if you chose
the seed yourself.

## Saves

The server saves the world by itself every 30 seconds and when it shuts down. **Game → Open
and save** also keeps up to 20 saves of your own, and can download the world as a file or open one.

With the commands above, saves are kept in `src/FreeTrain.Online.Server/data/saves`. To keep
them elsewhere, set `FreeTrainOnline__Saves__Directory`. Copy that directory to back up
your worlds.

- **Saves from other versions of FreeTrain Online:** the game opens only the current save
  format. It refuses older files and leaves your world as it is.
- **Saves from the Windows versions:** you can open `.ftgd` and `.ftgt` files from
  FreeTrain, FreeTrain EX and supported FreeTrain EX A-version releases. You see what can
  be kept before you confirm, and get a report afterwards. The manual's
  [saves chapter](https://freetrain-online.github.io/freetrain/en/saves.html) explains how.
- **Size:** a file can be up to 256 MiB. It can be a zip archive with one save in it.
- **The server won't start, or started a new world:** see
  [Checkpoint kept at startup](developer/deployment.md#checkpoint-kept-at-startup).

## Play with others

On your own computer, every browser that connects is an Owner of the same world. Tabs in
one browser count as one player.

To let people connect from elsewhere, give each of them an access key and a role:

| Role | Can |
| --- | --- |
| Owner | Do everything, including replacing the world, saving and changing its rules |
| Operator | Build, trade and run trains |
| Observer | Look around, with their own view settings |

- [Operating multiplayer games](developer/multiplayer-operation.md) shows how to set up
  the keys and try all three roles on one computer.
- [Deployment and recovery](developer/deployment.md) covers a server on the internet, with
  HTTPS, backups and updates. The server refuses connections from other computers until it
  has an owner key.

## Add plugins

Start the server with `--plugin-dir` to load a plugin set, such as
[AdditionalPluginSet](https://github.com/FreeTrain-Online/AdditionalPluginSet):

```sh
dotnet run -c Release --project src/FreeTrain.Online.Server -- --plugin-dir /path/to/plugin-set
```

Repeat the option for more sets. A world that uses a set's content needs that set each time
you open it. To make your own, see [Writing plugins](plugin-authoring.md).

## Limits of a world

| What | Limit |
| --- | --- |
| Map width and length | 2,048 voxels each, and at most 1,700,000 for width × length. 1,500 × 1,090 fits, 2,048 × 2,048 does not |
| Map height | 64 levels |
| Objects | 65,536. Every building counts as one, and so does every voxel of covered ground, road and track. Forests, slopes and rivers do not count. City growth stops at 56,000 |
| Railway | 65,536 voxels of track, piers, slopes and railway objects |

The game explains when a change would pass a limit, and charges nothing. Removing objects
makes room again. A large, busy world also needs a machine with enough memory: see
[server sizes](developer/deployment.md#server-sizes).

## If something is wrong

The manual has a
[troubleshooting chapter](https://freetrain-online.github.io/freetrain/en/troubleshooting.html).
Report bugs at [github.com/FreeTrain-Online/freetrain/issues](https://github.com/FreeTrain-Online/freetrain/issues).
