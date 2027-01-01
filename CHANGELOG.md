# Changelog

## 0.3.0

- New: claims in the guild window. In the tab "Claims" you mark an area, name it and share it with your guild or an allied guild, either to use doors and chests or also to build. You can extend claims, show their borders in the world or give them up. The rules and limits of `/land` stay the same, and claims you already have show up there too.
- New: claims are marked with an item. "New claim" closes the window and gives you the claim marker: left click for one corner, right click for the other, also from afar. A small panel shows the size and what is wrong. Shift + right click opens the window to finish.
- New: you decide in detail who may do what on your claim: doors, chests, devices, harvest, build. For your guild, from a rank up, for allied guilds, single players or all players.
- New: your own claims and those shared with your guild are on the map, in the guild colour. A tab of the map hides them.
- New: whoever leaves the guild keeps their claims, but they are closed for the guild right away. The same happens when an alliance ends. The owner and the leader get a message, also if they were offline, and the owner can share the claim again with one click.
- New: `/guild land {none|use|build}` shares the claim you stand on with your guild.
- New: admins can switch off claims for guilds with `Claims`, and only their display on the map with `ClaimsOnMap`.
- New: mix your own guild colour with sliders or a colour code, next to the ready colours.
- New: with the new mod TRKS Companions, your guild can give orders to your animal companions too, if you allow it.
- New: pings on the map make no sound if you have switched off the sound of pings in TRKS Essentials 0.8.0.
- Changed: because of the claim marker, a new item, **every player needs TRKS Guilds in their own game**, together with TRKS Core.
- Fixed: the health display can be moved directly. Whenever the mouse pointer is free, for example with your inventory open, drag it with the left mouse button. Before, that only worked while the window "Adjust ..." was open.
- Changed: all windows and the health display have the new look of the TRKS mods, soft leather, and every tab says what it is for. The guild window also opens from the shared TRKS window. This needs TRKS Core 0.2.0.
- Changed: when the mouse is on the health display, it gets a frame and a short hint how to move and adjust it.

## 0.2.0

- Changed: TRKS Guilds now needs [TRKS Core](https://github.com/TRKS-Collective/trks-core), the shared base of all TRKS mods. Put its zip into the same `Mods` folder, on the server and, if you have TRKS Guilds there, in your own game too. Without it the game leaves TRKS Guilds out.
- New: the guild stands behind the name in the chat, in its colour: `Alva [Wolves]: Hello`. In the chat of the guild itself it is left out. `ShowNameInChat` switches it off.
- New: ping a place on the map for your guild with the middle mouse button. All members who are online see it on the map and the small map for 8 seconds, at any distance, and hear it. After three pings in a row there is a pause of 10 seconds. It needs the mod in your own game. Admins can change it or switch it off with `MapPing`.
- New: the health display can be moved with the mouse, and you choose its size and how transparent it is. Click "Adjust ..." under Manage in the guild window. A button in the list of members shows or hides it.
- Changed: the health display is smaller, with one line for each member. The old look is still there, switch off "Compact" under "Adjust ...".
- New: when an admin changes a setting, a message in the chat says who changed what. `ChangeMessage` in `trkscore.json` switches it off or shows it only to admins.
- New: the admin who switches on the test mode loses no health, hunger or thirst until it is off again.
- Changed: the settings for messages and updates moved to `trkscore.json` and count for all TRKS mods. Your old values are taken over. `/op-trks updates` switches the search for updates on or off.
- Fixed: updates are also found if the chat message for admins is switched off.
- New: admins can change every setting in the game, for example with `/op-trks guilds MaxHomes 1`. It is saved and counts right away, or the answer says that it needs a restart. `/op-trks guilds` lists all settings.
- New: every command also has a long name, for example `/trks-guilds home`. The short ones stay. If another mod already uses `/guild`, TRKS Guilds no longer stays off, the long names work.
- Changed: admin commands of all TRKS mods are now together under `/op-trks`. `/op-guild` became `/op-trks guilds`, `/reload guilds` became `/op-trks reload guilds`. The old names still work for now and tell you the new ones.
- New: start message in the console of a dedicated server. It shows the TRKS logo, the server, every installed TRKS mod with its version and state, mods of others that ours work with, missing dependencies, and links to our Discord, GitHub and website. The result of the update check follows as a table with download links. All TRKS mods share one message. Consoles that cannot show the logo get a plain one.
- New: a popup in the game when there is an update, with links to GitHub and the ModDB. It appears once per new version and closes by itself after a minute. By default only admins see it, in single player that is you. It needs TRKS Core in your own game.
- New: test mode for admins. `/op-trks debug on` switches it on until the next restart, then `/op-trks debug popup`, `chat`, `console` and `check` show the popup and the messages on demand. Samples are marked and nothing is saved. TRKS Guilds adds `guild-health` and `guild-notices`.
- New: settings for the popup and the start message, `UpdatePopup`, `ConsoleReport` and `ConsoleLogo` in `trkscore.json`.
- Changed: later updates of TRKS Guilds work without a restart of the whole game: leave the world, replace the zip, join again. Only an update of TRKS Core needs one.
- Fixed: `/help guilds` in the server console showed formatting characters. A mistake with braces in the settings file no longer causes an error in the log when it is read again.

## 0.1.0

First version as its own mod. Until 0.6.0 the guilds were a part of [TRKS Essentials](https://github.com/TRKS-Collective/trks-essentials).

- Guilds, ranks, homes, alliances, colours and settings from TRKS Essentials are taken over by themselves.
- `/op-guild` for admins: turn any group into a guild, choose the leader, give ranks, rename, delete homes, disband, and end the wait of a player. It also works from the server console.
- `/reload guilds` for admins: reads the settings file again without a restart.
- `/help guilds` lists all commands.
- The settings are in their own file, `ModConfig/trksguilds.json`.
