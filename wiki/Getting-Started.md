| Where | Install it? | What it does |
| --- | --- | --- |
| **Server** | **Required** | Without the mod on the server, nothing works. |
| **Client** (your own game) | **Required** | The claim marker is a new item and needs the mod in every game. Without it you cannot join. |
| **Single player** | **Install it once** | Your game is the server too, so everything works. |

It needs [TRKS Core](https://github.com/TRKS-Collective/trks-core), the shared base of all TRKS mods, everywhere you install it. Version 0.1.0 does not need it yet.

> **Up to 0.2.0** the mod in your own game was optional.

Everybody on the server needs TRKS Guilds and TRKS Core, in the same versions as on the server. The game can offer to download them when you join, if the server uses versions from the mod database.

## Install

1. Download two zips: TRKS Guilds from the [releases](https://github.com/TRKS-Collective/trks-guilds/releases), and [TRKS Core](https://github.com/TRKS-Collective/trks-core/releases), the shared base of all TRKS mods. Without it TRKS Guilds does not start. **Server:** put both into the `Mods` folder of the server. **Client:** every player puts the same two zips into `VintagestoryData/Mods` of their own game, in the same versions as on the server. For single player, only there.
2. If you use TRKS Essentials 0.5.0 or 0.6.0, update it to 0.6.1 or newer at the same time.
3. Start the game or server once. The settings file is created.
4. When you update later, delete the old zips. After an update of TRKS Core, restart the whole game.

> **Important:** **Coming from TRKS Essentials?** Until 0.6.0 the guilds were a part of it. Your guilds, ranks, homes, alliances and settings are taken over, you do not have to do anything. As long as an old version of TRKS Essentials is installed, TRKS Guilds stays off and tells admins so. Nothing runs twice.

With [TRKS Essentials](https://github.com/TRKS-Collective/trks-essentials) the chat also completes the guild commands with `Tab`.

## Your first guild

1. Type `/guild create MyGuild`. Names may only use A to Z, numbers and `_`.
2. Press `Ctrl+P` and invite players who are online under Invitations.
3. Under Ranks you choose what each rank may do.
4. Stand at your base and set the first guild home with `/guild sethome base`.
