# Operating multiplayer games

Everyone connected to a server plays in the same world. What each player can do depends on
their role: Owner, Operator or Observer. The role belongs to the access key they sign in
with, and you set the keys in the server's configuration.

This guide shows how to try all three roles on one computer, and what each role can do. To
invite players from elsewhere, also read [Invited players](deployment.md#invited-players).

## Default local mode

Without an owner key, the server accepts connections from its own computer only, and every
browser that connects is an Owner. Firefox and Chrome are then two Owners of the same world.
Tabs that share cookies count as one player.

To use the other roles, set an owner key as well as a key for each extra player. An owner key
turns off automatic access, and the browser asks for a key.

## Start a server with three test identities

You need the programs listed in [Getting started](../getting-started.md#install). Run the
commands from the top directory of the repository.

1. Stop the server if it is running, then start it with these test keys:

   ```sh
   FreeTrainOnline__OperatorSecret=owner-test \
   FreeTrainOnline__Participants__0__Id=builder \
   FreeTrainOnline__Participants__0__Role=operator \
   FreeTrainOnline__Participants__0__Secret=operator-test \
   FreeTrainOnline__Participants__1__Id=viewer \
   FreeTrainOnline__Participants__1__Role=observer \
   FreeTrainOnline__Participants__1__Secret=observer-test \
   dotnet run -c Release --project src/FreeTrain.Online.Server
   ```

2. In another terminal, build and serve the web client, unless it is already running:

   ```sh
   deno task --cwd web build
   deno task --cwd web preview
   ```

3. Open the address that the last command prints.

The server continues the world it had before. Setting keys does not create a separate one.

These keys are for local testing only. For a real server, use long random keys and keep them
in the server's configuration, as the [deployment guide](deployment.md#invited-players)
describes.

The `FreeTrainOnline__Participants__<index>__` settings follow these rules:

- `Id` is the player's name in the game: up to 64 letters, digits and hyphens. Each player
  needs a different one. `operator-1` is reserved for the owner key.
- `Role` is `owner`, `operator` or `observer`.
- `Secret` is the access key. Each player needs a different one.
- You can add up to 32 players. By default, 32 can be connected at once. To change that, set
  `FreeTrainOnline__Network__MaximumPeers` to a number from 2 to 256.

The server does not start if a setting breaks these rules.

## Sign in from separate browsers

Open the game in three browsers. In each one, type a key under **Enter access key to join
game** and choose **Connect**.

| Browser | Access key | Player | Role |
| --- | --- | --- | --- |
| Firefox | `owner-test` | `operator-1` | Owner |
| Chrome | `operator-test` | `builder` | Operator |
| Private window | `observer-test` | `viewer` | Observer |

The players button at the right end of the top bar shows how many players are connected. It
opens the **Session** panel, which lists everyone with their role and marks you with
**(you)**.

Each key is one player with one connection. If you use a key that is already connected, the
page shows **Already connected elsewhere** and joins by itself when the other connection
ends. To use another key instead, choose **Log out**.

Private windows of one browser may share cookies with each other. Use separate browsers or
browser profiles if you need more players.

## Expected permissions and shared behavior

| Action | Owner | Operator | Observer |
| --- | --- | --- | --- |
| Look around, inspect objects, see every change as it happens | Yes | Yes | Yes |
| Change their own display, sound and language settings | Yes | Yes | Yes |
| **Run** and **Pause**, or step one minute while paused | Yes | Yes | No |
| Build, remove, change terrain, trade land and rename stations | Yes | Yes | No |
| Buy, place and group trains, and edit their diagrams | Yes | Yes | No |
| Use the bank and stock market, and trade subsidiaries | Yes | Yes | No |
| Choose the game speed | Yes | No | No |
| Change **World information**, **City growth parameters**, **Bankruptcy** and **Default departure bell** | Yes | No | No |
| Turn **Map authoring mode** on or off | Yes | No | No |
| Save, load, export, import and delete games, and create a **New world** | Yes | No | No |

The server checks the role for every change, whatever the browser shows. Operators and
Observers can open **Open and save** and **New world**, but the controls there are disabled.

Everyone shares one clock, one set of funds and one company:

- **Trains** follow their diagrams. Any Owner or Operator can change any train or diagram.
- **Changes** are applied one at a time. If someone else changed the same thing first, the
  game asks you to review it and try again.
- **Time** keeps running while players use tools, open panels or switch to another tab. Only
  **Pause** stops it for everyone.
- **Loading or importing a game, or creating a new world,** replaces the world for everyone.
  The new one starts paused. The current game is stopped while another one loads, and
  continues if that fails or is cancelled.
- **When the last Owner or Operator disconnects**, the server waits one second, then pauses
  and saves. An Observer alone does not keep the game running. The game stays paused until an
  Owner or Operator chooses **Run**.

For a quick manual check:

1. Open the **Session** panel in each browser. All three should list the same three players
   with the right roles.
2. As Operator, lay some track with **Railway → Lay track**. It should appear in the other
   two browsers, and the funds should fall in all three. The construction tools should be
   disabled for the Observer.
3. As Owner, build a station with **Railway → Build station**, select it on the map and
   change its **Station name**. The Operator and Observer should see the new name when they
   select the station. The Operator can change the name too; the Observer cannot.
4. As Operator, choose **Run**. The clock should run in all three browsers, and keep running
   when you choose a tool or hide a tab. In the speed menu beside **Pause**, the Operator
   should be able to choose only **Pause** and the current speed, and the Owner every speed.
5. Open **Game → Open and save** in each browser. Only the Owner should be able to use it.
6. Reload one browser. It should return to the same world as the same player, without asking
   for a key.
7. With the game running, close the Owner's and Operator's browsers. The Observer should see
   the game pause after about a second.

## Change roles or return to automatic local access

**To change a player's role,** change their `Role` setting and restart the server. The world
is saved first and comes back paused. A restart signs everyone out, so each player enters
their key again.

**To sign in with another key,** choose **Game → Leave game**, enter the other key and choose
**Connect**. Leaving signs out every tab that shares the same cookies. Other players stay
connected, and everything you built remains. If the page shows **Leave not confirmed**,
choose **Retry leave**.

After you leave, the page stays at the sign-in form, also when you reload it. In default
local mode you can leave the key blank and choose **Connect** to join as a new Owner.

A sign-in lasts for eight hours, or until the server restarts. The same key then works again.

**To return to automatic local access,** stop the server and start it without the owner key
and the `Participants` settings. In the example above they apply to that one command only. If
you exported them or put them in a configuration file, remove them there.

### If something does not work

- **Everyone is still an Owner:** the server was started without
  `FreeTrainOnline__OperatorSecret`, or the web client is connected to another server.
- **Already connected elsewhere:** another tab, browser or device uses the same key.
- **Access failed with the right key:** the server allows ten sign-in attempts per minute
  from one address, and successful ones count too. All browsers on one computer share that
  limit when they use the web client above. Wait a minute and try again.
