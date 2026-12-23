# FreeTrain Online

<img width="1726" height="972" alt="Screenshot 2026-12-09 at 8 11 24" src="https://github.com/user-attachments/assets/a1ca0bd6-5181-408c-9ad8-c5d82499b032" />

A web-based multiplayer version of FreeTrain, a train simulation game originally developed by [Kohsuke Kawaguchi](https://www.kohsuke.org/freetrain/). This project aims to bring the classic FreeTrain experience to modern web browsers, allowing players to enjoy the game together online or in single-player mode.

FreeTrain is a simulation game about building and managing a Japanese railway company. You lay tracks, build stations, purchase trains, construct towns, and manage the balance sheet of your company. Invest in the stock market, take bank loans, and buy real estate. Build a soccer stadium and have fans ride the trains to cheer for their hometown team. The game is played in real-time, with a day/night cycle and seasonal changes.

We are forked from [FreeTrain SE](https://sourceforge.net/projects/freetrain/) while aiming for feature parity with [FreeTrain EX A-version](https://github.com/oscarcs/freetrain-exav-archive).

The codebase is largely rewritten in modern C# and TypeScript. The server is built with .NET 10, while the client uses Svelte and Vite.
FreeTrain Online is cross-platform and runs on Linux, macOS, and Windows. It is optimized for Chrome, runs passably on Firefox and Safari.

FreeTrain Online is under heavy development with UI and gameplay evolving rapidly.

## Features

We have reached near feature parity with FreeTrain EX A-version, and have added several new features:

- Explore a live map together with other players, with elevation, water and forests.
- Create flat or generated worlds, or import a heightmap image.
- Save and restore worlds, including automatic checkpoints.
- Modify terrain, place trees, farmland, creeks, etc.
- Railway tracks and roads, bridges, tunnels, and other transportation structures.
- Purchase, manage, and place trains.
- Create and manage time tables for trains.
- Stations, platforms, and passengers.
- Residential, commercial, and industrial buildings.
- Soccer stadiums and a dynamic soccer league.
- Bank loans, stock market, land and building ownership.
- Day/night cycle and seasonal changes.
- Sound effects for construction, trains and train purchases.
- BGM recorded with free and open-source sound banks from midi originals.
- Load external content packs with new trains, stations, buildings, and music. [AdditionalPluginSet](https://github.com/FreeTrain-Online/AdditionalPluginSet) and [MelodySet](https://github.com/FreeTrain-Online/MelodySet) converted from FreeTrain EX A-version.
- Import worlds in FreeTrain EX A-version format.
- English and Japanese localizations.
- Smoothly animated trains (new in FreeTrain Online).
- Multiple zoom levels with smooth transitions (new in FreeTrain Online).
- Minimap overview of the world (new in FreeTrain Online).
- Land value overlay (new in FreeTrain Online).
- News ticker with a scrollable message history (new in FreeTrain Online).
- Numerous bug fixes and quality-of-life improvements over FreeTrain EX A-version.

## Run locally

Install the .NET 10.0 SDK and Deno in `.deno-version`. See the official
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

For more setup, multiplayer, deployment and development details, see
[README.web.md](README.web.md).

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
