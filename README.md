# FreeTrain Online

<img width="1726" height="972" alt="Screenshot 2026-12-09 at 8 11 24" src="https://github.com/user-attachments/assets/a1ca0bd6-5181-408c-9ad8-c5d82499b032" />

A web-based multiplayer version of FreeTrain, a train simulation game originally developed by [Kohsuke Kawaguchi](https://www.kohsuke.org/freetrain/). This project aims to bring the classic FreeTrain experience to modern web browsers, allowing players to enjoy the game together online, or by yourself.

FreeTrain is a simulation game about building and managing a Japanese railway company. You lay tracks, build stations, purchase trains, construct towns, and manage the balance sheet of your company. Invest in the stock market, take bank loans, and buy real estate. Build a soccer stadium and have fans ride the trains to cheer for their hometown team. The game is played in real-time, with a day/night cycle, weather effects, and seasonal changes.

We are forked from [FreeTrain SE](https://github.com/rdmark/FreeTrainSE) while borrowing most features and game balance adjustments from [FreeTrain EX A-version](https://github.com/oscarcs/freetrain-exav-archive).

The FreeTrain Online server is built with .NET 10 and the client is a web app that uses Svelte and Vite.
The server is cross-platform and runs on Linux, macOS, and Windows.
The client uses WebGL 2.0 and runs on most platforms with an HTML5-compliant browser.

FreeTrain Online is under heavy development with UI and gameplay evolving rapidly.

## Features

In addition to feature parity with FreeTrain EX A-version, we have the following novel features.

- Explore a live map together with other players
- Owner, Operator, and Observer roles with separate privileges
- Create new maps with terrain and tree coverage procedurally
- Automatic checkpoint saves
- Optional hard bankruptcy mode, where running out of funds ends the game
- Rebalanced organic city growth around stations, with added road growth simulation
- Dynamic weather effects that influence traffic
- Passengers waiting on the platforms, based on actual rider demand
- BGM recorded with free and open-source sound banks from midi originals
- External content pack schema to package plugins
- [AdditionalPluginSet](https://github.com/FreeTrain-Online/AdditionalPluginSet) and [MelodySet](https://github.com/FreeTrain-Online/MelodySet) converted from FreeTrain EX A-version
- Import worlds in FreeTrain SE, FreeTrain EX, and FreeTrain EX A-version format (.ftgd, .ftgt)
- English and Japanese localizations
- Smooth train movement
- Seamless zooming of the game map
- Road construction tool is able to lay diagonal roads
- Minimap overview of the world
- Optional train tracker strip attached to the minimap
- Land value overlay
- News ticker with a scrollable message history
- UI color schemes as plugins
- Numerous bug fixes and quality-of-life improvements over FreeTrain EX A-version

## Run locally

Install the .NET 10.0 SDK and Deno 2.9.8 later. See the official
[.NET download](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and
[Deno installation guide](https://docs.deno.com/runtime/getting_started/installation/).

The solution to build is `FreeTrain.Online.slnx`. On Windows, use PowerShell. On Linux and macOS, use a terminal emulator of your choice to run the following commands.

### Release mode (recommended for playing)

Run the FreeTrain Online server in Release mode:

    dotnet run -c Release --project src/FreeTrain.Online.Server

In another terminal, build the web client once (and rebuild after client changes):

    deno task --cwd web build

Finally, serve the production web client:

    deno task --cwd web preview

Open the Vite loopback URL printed in the second terminal. The server binds to
`http://127.0.0.1:5080`; Vite proxies `/api` HTTP and WebSocket traffic to it.
Local browsers join automatically and share the same world.

### Debug / development mode

For active development with hot module reload and developer coordinate aids,
run the Debug server and Vite dev server in separate terminals:

    FreeTrainOnline__DevScenarios__Enabled=true dotnet run --project src/FreeTrain.Online.Server

    deno task --cwd web dev

The `FreeTrainOnline__DevScenarios__Enabled` flag enables the *Developer test city*
option in the world creation dialog, which generates a small, medium or large city with a rail network, a few trains, and random city buildings. It is useful for testing and debugging, but not intended for normal gameplay.

Open the Vite loopback URL printed in the second terminal. Debug builds run
noticeably slower on large maps with many trains.

## Getting started

Once the client is open you join a shared world: in developent mode, simply click *Connect* without entering an access key to join the local server.

Pan and zoom the map, then pick a tool from the left panel to lay track,
build stations and city buildings, buy trains and shape the terrain.

To learn how to play, read the
[player manual](https://freetrain-online.github.io/freetrain/), available in
English and Japanese.

More guides:

- [Getting started](doc/getting-started.md): world settings, saves, plugins, limits and playing with others
- [Deployment](doc/developer/deployment.md): run a server on the internet
- [Development guide](doc/developer/development.md): build, check and change the game
- [Writing plugins](doc/plugin-authoring.md) and [localization](doc/localization.md)

## License

FreeTrain itself is licensed under the LGPL. All use and redistribution are
subject to this license. Individual plugins may have different licensing
agreements, but unless specifically noted, please assume LGPL.
See [COPYING.txt](COPYING.txt) for the license text.

    FreeTrain
    Copyright (C) 2002, Kohsuke Kawaguchi et al.
    FreeTrainEx
    Copyright (C) 2005, C477 et al.
    FreeTrainEx-Aver
    Copyright (C) 2008, FreeTrainEx-Aver Project et al.
    FreeTrain Online
    Copyright (C) 2026, Daniel Markstedt et al.

    This library is free software; you can redistribute it and/or
    modify it under the terms of the GNU Lesser General Public
    License as published by the Free Software Foundation; either
    version 2.1 of the License, or any later version.

    This library is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
    Lesser General Public License for more details.

    You should have received a copy of the GNU Lesser General Public
    License along with this library; if not, write to the Free Software
    Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA  02111-1307  USA
