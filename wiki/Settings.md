> **From 0.2.0 on:** the settings of TRKS Core. In 0.1.0 `JoinMessage` and `UpdateCheck` are still in this file, and the command to read the file again is `/reload guilds`.

The file is `ModConfig/trksguilds.json` in the data folder. `/op-trks reload guilds` reads it again while the server runs, for players with the privilege `controlserver` and in the server console. Only a new version of the mod needs a restart.

Admins can also change them in the game, without touching the file: `/op-trks guilds MaxHomes 1`. It is saved and counts right away. If a setting needs a restart, the answer says so. `/op-trks guilds` lists all settings with their values, and with only the name you see what a setting allows.

```json
{
  "ShowHealth": true,
  "ShowNameInChat": true,
  "MapPing": true,
  "MapPingSeconds": 8,
  "MapPingMaxInARow": 3,
  "MapPingPauseSeconds": 10,
  "Claims": true,
  "ClaimsOnMap": true,
  "MaxHomes": 2,
  "HomeCooldownSeconds": 0,
  "MaxGuildsPerPlayer": 1,
  "HoursBeforeNextGuild": 24.0,
  "MaxNewGuildsPerWeek": 2,
  "Companions": {
    "Enabled": true,
    "MaxPerPlayer": 2,
    "TamingSpeed": 1.0,
    "NeedsSpeed": 1.0,
    "CanDie": false,
    "RecoveryHours": 24.0,
    "DieOfOldAge": false,
    "PlayersCanHurt": false,
    "HuntAlone": true,
    "Work": true,
    "FindAlone": true,
    "FindOres": true,
    "Dung": true,
    "PingSends": true,
    "TravelAlong": true,
    "TravelDistance": 15
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `ShowHealth` | `true` | Lets guild members see the health of each other. |
| `ShowNameInChat` | `true` | Shows the name of the guild behind the names of its members in the chat. |
| `MapPing` | `true` | Lets members ping places on the map for the whole guild. |
| `MapPingSeconds` | `8` | Seconds until a ping disappears from the map. |
| `MapPingMaxInARow` | `3` | How many pings in a row are allowed before a player has to wait. |
| `MapPingPauseSeconds` | `10` | Seconds of that wait. `0` switches it off. |
| `Claims` | `true` | Lets members make claims in the guild window and share them with the guild. Claims that exist stay as they are if you switch it off. |
| `ClaimsOnMap` | `true` | Shows own and shared claims on the map. |
| `MaxHomes` | `2` | How many homes a guild can have, at most 2. `0` switches them off. |
| `HomeCooldownSeconds` | `0` | Wait between two uses of a guild home. |
| `MaxGuildsPerPlayer` | `1` | How many guilds a player can be in at the same time. |
| `HoursBeforeNextGuild` | `24` | Real hours until the next guild after leaving or disbanding one. `0` switches it off. |
| `MaxNewGuildsPerWeek` | `2` | How many new guilds a player can join or found within seven days. `0` means no limit. |
| `Companions.Enabled` | `true` | Players can tame wolves and raccoons. Off: tame animals stay peaceful and wait. |
| `Companions.MaxPerPlayer` | `2` | How many companions a player can have. |
| `Companions.TamingSpeed` | `1` | How fast animals become tame, 2 is twice as fast. |
| `Companions.NeedsSpeed` | `1` | How fast companions get hungry, thirsty and tired, 0 switches it off. |
| `Companions.CanDie` | `false` | Companions can die in a fight. Off: they are only badly hurt. |
| `Companions.RecoveryHours` | `24` | Hours (game time) a badly hurt companion needs to recover. |
| `Companions.DieOfOldAge` | `false` | Companions die when they reach the highest age of their kind. |
| `Companions.PlayersCanHurt` | `false` | Players can hurt companions. |
| `Companions.HuntAlone` | `true` | Hungry companions sometimes hunt small wild animals on their own. |
| `Companions.Work` | `true` | Companions can search, gather, dig and hunt on order. |
| `Companions.FindAlone` | `true` | Companions sometimes notice something on their own and say so in the chat. |
| `Companions.FindOres` | `true` | Companions also smell ore that lies a few blocks deep. |
| `Companions.Dung` | `true` | Companions leave dung, a fertilizer. |
| `Companions.PingSends` | `true` | Two pings at the same place send a companion there, needs TRKS Essentials. |
| `Companions.TravelAlong` | `true` | Companions that follow come along when you teleport, for example with /home. |
| `Companions.TravelDistance` | `15` | How near they have to be for that, in blocks. |

The chat message, the update check, the popup and the start message are set in `ModConfig/trkscore.json`, once for all TRKS mods. [TRKS Core](https://github.com/TRKS-Collective/trks-core#settings) takes over your old values at the first start.

The answers of the commands follow the language of each player. English and German are included, texts without a translation appear in English.
