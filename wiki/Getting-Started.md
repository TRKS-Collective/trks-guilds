| Where | Install it? | What it does |
| --- | --- | --- |
| **Server** | **Required** | Without the mod on the server, nothing works. |
| **Client** (your own game) | **Optional**, recommended | Adds the window, the health display and coloured names. Players without it can still join. |
| **Single player** | **Install it once** | Your game is the server too, so everything works. |

What works where:

| Feature | Mod only on the server | Also on the client |
| --- | --- | --- |
| **Your guild** | `/guild` and `/group` | + guild window (`Ctrl+P`) |
| **Ranks** | Give ranks with `/guild rank` | + create ranks and choose their rights |
| **Guild homes** | `/guild home`, `/guild sethome`, `/guild delhome` | + in the window, also open to allies |
| **Alliances and colours** | They count for everyone | + ask, agree and choose in the window |
| **On the screen** | Nothing | + health display, coloured names |
| **Admins** | `/op-trks guilds`, `/op-trks reload guilds` | Nothing more needed |
| **Chat** | `/help guilds` | + `.guild` works like `/guild` |

If the mod is only on the client, you can join servers without it as usual. The game switches it off there.

## Install

1. Download the zip from the [releases](https://github.com/TRKS-Collective/trks-guilds/releases). **Server:** put it into the `Mods` folder of the server. **Client, optional:** put the same zip into `VintagestoryData/Mods` of your own game. For single player, only that one.
2. If you use TRKS Essentials 0.5.0 or 0.6.0, update it to 0.6.1 or newer at the same time.
3. Start the game or server once. The settings file is created.

> **Important:** **Coming from TRKS Essentials?** Until 0.6.0 the guilds were a part of it. Your guilds, ranks, homes, alliances and settings are taken over, you do not have to do anything. As long as an old version of TRKS Essentials is installed, TRKS Guilds stays off and tells admins so. Nothing runs twice.

You do not need any other mod. With [TRKS Essentials](https://github.com/TRKS-Collective/trks-essentials) the chat also completes the guild commands with `Tab`.

## Your first guild

1. Type `/guild create MyGuild`. Names may only use A to Z, numbers and `_`.
2. Press `Ctrl+P` and invite players who are online under Invitations.
3. Under Ranks you choose what each rank may do.
4. Stand at your base and set the first guild home with `/guild sethome base`.
