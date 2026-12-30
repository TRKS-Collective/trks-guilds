# Changelog

## 0.2.0

- New: every command also has a long name, for example `/trks-guilds home`. The short ones stay. If another mod already uses `/guild`, TRKS Guilds no longer stays off, the long names work.
- Changed: admin commands of all TRKS mods are now together under `/op-trks`. `/op-guild` became `/op-trks guilds`, `/reload guilds` became `/op-trks reload guilds`. The old names still work for now and tell you the new ones.
- New: start message in the console of a dedicated server. It shows the TRKS logo, the server, every installed TRKS mod with its version and state, mods of others that ours work with, missing dependencies, and links to our Discord, GitHub and website. The result of the update check follows as a table with download links. All TRKS mods share one message. Consoles that cannot show the logo get a plain one.
- New: a popup in the game when there is an update, with links to GitHub and the ModDB. It appears once per new version and closes by itself after a minute. By default only admins see it, in single player that is you. It needs one of the TRKS mods in your own game.
- New: test mode for admins. `/op-trks debug on` switches it on until the next restart, then `/op-trks debug popup`, `chat`, `console` and `check` show the popup and the messages on demand. Samples are marked and nothing is saved. TRKS Guilds adds `guild-health` and `guild-notices`.
- New settings: `ConsoleReport`, `ConsoleLogo` and `UpdatePopup`. All three need a restart.
- The update to this version and later ones works without a restart of the whole game: leave the world, replace the zip, join again.
- Fixed: `/help guilds` in the server console showed formatting characters. A mistake with braces in the settings file no longer causes an error in the log when it is read again.

## 0.1.0

First version as its own mod. Until 0.6.0 the guilds were a part of [TRKS Essentials](https://github.com/TRKS-Collective/trks-essentials).

- Guilds, ranks, homes, alliances, colours and settings from TRKS Essentials are taken over by themselves.
- `/op-guild` for admins: turn any group into a guild, choose the leader, give ranks, rename, delete homes, disband, and end the wait of a player. It also works from the server console.
- `/reload guilds` for admins: reads the settings file again without a restart.
- `/help guilds` lists all commands.
- The settings are in their own file, `ModConfig/trksguilds.json`.
