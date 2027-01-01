## Which version does this wiki describe?

Version **0.5.0**, the [newest download](https://github.com/TRKS-Collective/trks-guilds/releases/tag/v0.5.0). New in 0.5.0: companions work, better food and dung. New in 0.4.0: tamed wolves and raccoons as [companions](Companions), corners of claims with the claim marker, finer rights on claims, own guild colours, and every player needs the mod. New in 0.3.0: make and share claims in the guild window, also shown on the map. And you can move the health display directly with the mouse. New in 0.2.0:

- The mod needs [TRKS Core](https://github.com/TRKS-Collective/trks-core), the shared base of all TRKS mods
- Long names for all commands, for example `/trks-guilds home`
- Admin commands under `/op-trks`, `/op-guild` became `/op-trks guilds`
- New start message in the console of a dedicated server
- Update popup in the game
- Test mode `/op-trks debug`
- The name of the guild behind the names in the chat
- Pings on the map for your guild with the middle mouse button
- A health display you can move and adjust
- A chat message when an admin changes a setting
- The settings for messages and updates are now in `trkscore.json`, once for all TRKS mods

The full list of changes is in the [changelog](https://github.com/TRKS-Collective/trks-guilds/blob/main/CHANGELOG.md).

## How you hear about updates

When an admin joins, a coloured list in the chat shows the installed TRKS mods with version, available update and links. The server asks GitHub and the ModDB at start and then once per hour.

From 0.2.0 on there are two more places:

- **Popup in the game:** It appears once per new version and closes by itself after a minute. By default only admins see it, in single player that is you. It needs TRKS Core in your own game.
- **Start message:** The console of a dedicated server shows all TRKS mods with their versions, missing dependencies and the result of the update check.

You can change all of this in the [settings of TRKS Core](https://github.com/TRKS-Collective/trks-core#settings).

## Test mode

From 0.2.0 on.

With `/op-trks debug on` admins can try what otherwise needs a new version or other players. The command also works in the server console, and all TRKS mods share it. Samples are marked with `[Test]`. Nothing of them is saved, and the popup still tells you about real new versions later. `/op-trks debug off` or a restart of the server ends the test mode. As long as it is on, the admin who switched it on loses no health, hunger or thirst.

| Command | What it does |
|---|---|
| `/op-trks debug guild-health` | Shows four invented members in the health display for 30 seconds. |
| `/op-trks debug map-ping` | Shows a ping of an invented member on your map. Only you see it. |
| `/op-trks debug guild-notices` | Shows the messages of the guild chat with invented names, in the general chat. |
| `/op-trks debug guild-claims` | Shows the messages about closed claims with invented names, in the general chat. |
| `/op-trks debug guild-chat` | Shows the guild name in the chat in all colours. |
| `/op-trks debug popup` | The update popup with invented versions. |
| `/op-trks debug chat` | The chat message with invented versions. |
| `/op-trks debug console` | The start message again in the server console, with invented updates. |
| `/op-trks debug check` | Starts a real update check right away, at most once per minute. |
