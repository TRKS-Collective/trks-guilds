Press `Ctrl+P` or type `/guild` to open the window. You can change the key in the controls settings of the game. It needs the mod in your own game too.

| Tab | What you can do there |
|---|---|
| Members | See everyone with rank, health and whether they are online. Give ranks, remove members, hand over the leadership. |
| Invitations | Invite players who are online. Accept or decline invitations you received. |
| Homes | Set up to two guild homes and teleport to them. If you like, allies may use them too. |
| Alliances | Ask other guilds, agree, or end an alliance. |
| Ranks | Create, name, sort and delete ranks, and choose what each one may do. |
| Claims | Mark claims, set who may do what there, extend them, show their borders or give them up. |
| Manage | Found a guild, turn a group into one, rename it, choose or mix a colour, leave or disband it. |

## On the screen

The names of your guild and of your allies appear in the guild colours. A small display at the edge of the screen shows the health of your members, with more than eight members the nearest ones. You can show or hide it in the list of members.

### Move and adjust the health display

1. Open your inventory, the guild window or another window, so the mouse pointer is free.
2. Drag the display with the left mouse button to where you want it. It stays there, also after a restart. In 0.2.0 this only works while "Adjust ..." is open.
3. Under Manage, "Adjust ..." opens a small window for its size, how transparent the background is, and whether each member takes one line or two. "Reset" puts it back in its first place.

## Pings on the map

From 0.2.0 on. Click a place on the map with the middle mouse button. All members of your guild who are online see a mark there with your name for 8 seconds, on the map and on the small map, no matter how far away they are. If the place is outside their map, the mark stays at the edge in the right direction. After three pings in a row you have to wait 10 seconds. Allies and players without the mod do not see it. For a ping in the world, for everyone nearby, there is [TRKS Essentials](https://github.com/TRKS-Collective/trks-essentials).

With TRKS Essentials 0.8.0 or newer you can switch off their sound for yourself: TRKS window (`Keypad 0` or `/trks`), Essentials, "Sound of pings".

## Claims

Open the tab "Claims" and click "New claim". The window closes and you get the claim marker in your hand. Look at a block, also far away: a left click sets the first corner, a right click the opposite one. The area glows blue in the world, or red if something is wrong, and a small panel says how big it is. Another click moves a corner. Shift + right click opens the window again. There you choose the height, move single sides, give it a name and say what your guild may do. "Create the claim" saves it, and the marker goes away. "32 × 32 here" marks a square around you without the marker. The marker needs a free slot in your hotbar.

- **A claim always belongs to one player**, never to the guild. It counts towards your own limit, and it is the same claim you see in `/land`.
- **Rights:** select a claim and click "Rights and name". Choose for whom they count: your guild, everybody from a rank up, an allied guild, a single player, or all players. Then switch on what they may do: doors, chests and storage, devices, harvest ripe crops, berries and fruit, or build and break. Building includes everything else, and it is not possible for all players. Rights of a guild count for everyone in its group chat, guests included. Rights of a rank count only for members.
- **Extend** works like a new claim. The new area has to touch the old one.
- **When somebody leaves** or an alliance ends, the claim is closed for that guild right away. Owner and leader get a message, also later if they are offline. With the link in it, the owner can share the claim again.
- **On the map** you see your own claims and those where you have rights. The ones shared with your guild have the guild colour, the others are white. The tab "Claims" at the edge of the map hides them.
- **Without the mod in your own game** (up to 0.3.0) you use `/land claim` as usual and share the claim you stand on with `/guild land build`.

## Short messages

The guild chat tells you when a member dies, gets another rank, or when an alliance starts or ends. Everybody can switch that off for themselves. The messages about joining and leaving come from the game and always stay. `/guild notices off` switches these messages off, `on` switches them on again.
