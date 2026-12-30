## Which version does this wiki describe?

Version **0.1.1**. The newest public download is **0.1.0**. New in 0.1.1, so not in 0.1.0 yet:

- Long names for all commands, for example `/trks-guilds home`
- Admin commands under `/op-trks`, `/op-guild` became `/op-trks guilds`
- New start message in the console of a dedicated server
- Update popup in the game
- Test mode `/op-trks debug`
- The settings `ConsoleReport`, `ConsoleLogo` and `UpdatePopup`

The full list of changes is in the [changelog](https://github.com/TRKS-Collective/trks-guilds/blob/main/CHANGELOG.md).

## How you hear about updates

When an admin joins, a coloured list in the chat shows the installed TRKS mods with version, available update and links. The server asks GitHub and the ModDB at start and then once per hour.

From 0.1.1 on there are two more places:

- **Popup in the game:** It appears once per new version and closes by itself after a minute. By default only admins see it, in single player that is you. It needs one of the TRKS mods in your own game.
- **Start message:** The console of a dedicated server shows all TRKS mods with their versions, missing dependencies and the result of the update check.

You can change all of this under [Settings](Settings).

## Test mode

From 0.1.1 on.

With `/op-trks debug on` admins can try what otherwise needs a new version or other players. The command also works in the server console, and all TRKS mods share it. Samples are marked with `[Test]`. Nothing of them is saved, and the popup still tells you about real new versions later. `/op-trks debug off` or a restart of the server ends the test mode.

| Command | What it does |
|---|---|
| `/op-trks debug guild-health` | Shows four invented members in the health display for 30 seconds. |
| `/op-trks debug guild-notices` | Shows the messages of the guild chat with invented names, in the general chat. |
| `/op-trks debug popup` | The update popup with invented versions. |
| `/op-trks debug chat` | The chat message with invented versions. |
| `/op-trks debug console` | The start message again in the server console, with invented updates. |
| `/op-trks debug check` | Starts a real update check right away, at most once per minute. |
