> **From 0.2.0 on:** `/op-trks` and the long names with `/trks-guilds`. In 0.1.0 admins use `/op-guild` and `/reload guilds`.

## For everyone

| Command | What it does |
|---|---|
| `/guild` | Opens the window. Up to 0.3.0: without this mod and TRKS Core on your side, it lists the members in the chat. |
| `/guild home {name}` | Teleports you to a guild home. |
| `/guild sethome {name}`, `/guild delhome {name}` | Sets or deletes a guild home. |
| `/guild create {name}` | Founds a guild. |
| `/guild convert` | Turns your group into a guild. |
| `/guild join` | Makes you a member if you are only a guest. |
| `/guild rank {player} {rank}` | Gives a member a rank. |
| `/guild leader {player}` | Hands over the leadership, after you confirm it. |
| `/guild land {none\|use\|build}` | Shares the claim you stand on with your guild: not at all, to use everything and harvest, or also to build. |
| `/guild notices {on\|off}` | Switches the short messages on or off. |

`/party` opens the window too. `/help guilds` lists all commands. With the mod in your own game, `.guild` works like `/guild`.

Every command also has a long name that starts with `/trks-guilds`: `/trks-guilds home` does the same as `/guild home`. The long names always work. If another mod already uses a short name, only that one is missing, and the start message in the server console tells you. `/trks-guilds open` opens the window, and `/trks-guilds` alone lists the commands.

The commands for companions are listed under [Companions](Companions).

## For admins

`/op-trks guilds` changes every guild, also from the server console and without being a member. It needs the privilege `controlserver`. The old name `/op-guild` still works for now, and `/op-trks` lists the admin commands of all TRKS mods.

| Command | What it does |
|---|---|
| `/op-trks guilds list` | Lists all guilds with their leaders, and all ordinary groups. |
| `/op-trks guilds convert {group}` | Turns any group into a guild, even if its owner is offline or would have to wait. |
| `/op-trks guilds leader {guild} {player}` | Makes a member the leader. |
| `/op-trks guilds rank {guild} {player} {rank}` | Gives a member a rank. |
| `/op-trks guilds rename {guild} {name}` | Renames a guild. |
| `/op-trks guilds delhome {guild} {home}` | Deletes a guild home. |
| `/op-trks guilds disband {guild}` | Disbands a guild, after you confirm it. |
| `/op-trks guilds clearwait {player}` | Lets a player join or found a guild right away. |
| `/op-trks guilds tame` | Makes the wolf or raccoon you look at your companion at once, for trying it out. |
| `/op-trks guilds {setting} {value}` | Changes a setting, for example `MaxHomes 1`. |

`/op-trks reload guilds` reads the settings again without a restart. The commands for the test mode are listed under [Updates and Test Mode](Updates-and-Test-Mode).
