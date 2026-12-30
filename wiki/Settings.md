> **From 0.1.1 on:** `ConsoleReport`, `ConsoleLogo` and `UpdatePopup`. In 0.1.0 the command to read the file again is `/reload guilds`.

The file is `ModConfig/trksguilds.json` in the data folder. `/op-trks reload guilds` reads it again while the server runs, for players with the privilege `controlserver` and in the server console. Only `JoinMessage`, `UpdateCheck`, `ConsoleReport`, `ConsoleLogo` and `UpdatePopup` need a restart, and so does a new version of the mod.

```json
{
  "JoinMessage": true,
  "UpdateCheck": true,
  "ConsoleReport": true,
  "ConsoleLogo": "auto",
  "UpdatePopup": "admins",
  "ShowHealth": true,
  "MaxHomes": 2,
  "HomeCooldownSeconds": 0,
  "MaxGuildsPerPlayer": 1,
  "HoursBeforeNextGuild": 24.0,
  "MaxNewGuildsPerWeek": 2
}
```

| Setting | Default | Meaning |
|---|---|---|
| `ShowHealth` | `true` | Lets guild members see the health of each other. |
| `MaxHomes` | `2` | How many homes a guild can have, at most 2. `0` switches them off. |
| `HomeCooldownSeconds` | `0` | Wait between two uses of a guild home. |
| `MaxGuildsPerPlayer` | `1` | How many guilds a player can be in at the same time. |
| `HoursBeforeNextGuild` | `24` | Real hours until the next guild after leaving or disbanding one. `0` switches it off. |
| `MaxNewGuildsPerWeek` | `2` | How many new guilds a player can join or found within seven days. `0` means no limit. |
| `JoinMessage` | `true` | Shows admins a chat list of the installed TRKS mods with version and links. |
| `UpdateCheck` | `true` | Looks for newer versions and other TRKS mods on GitHub and in the ModDB, at start and once per hour. Only active together with `JoinMessage`. |
| `ConsoleReport` | `true` | Shows the start message in the console of a dedicated server. `false` in one TRKS mod switches it off for all of them. |
| `ConsoleLogo` | `auto` | The logo in it. `auto` uses simple characters if the console cannot show the real one, `full` and `plain` force one of them, `off` leaves the logo out. |
| `UpdatePopup` | `admins` | Who sees the popup in the game when there is an update: `admins`, `all` or `off`. `off` in one TRKS mod counts for all of them. Needs `UpdateCheck`. |

The answers of the commands follow the language of each player. English and German are included, texts without a translation appear in English.
