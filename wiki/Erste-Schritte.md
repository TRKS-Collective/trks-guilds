| Wo | Installieren? | Was es bewirkt |
| --- | --- | --- |
| **Server** | **Pflicht** | Ohne die Mod auf dem Server funktioniert nichts. |
| **Client** (dein eigenes Spiel) | **Freiwillig**, empfohlen | Bringt das Fenster, die Lebensanzeige und farbige Namen dazu. Wer sie nicht hat, kann trotzdem beitreten. |
| **Einzelspieler** | **Einmal installieren** | Dein Spiel ist zugleich der Server, daher funktioniert alles. |

Was wo funktioniert:

| Funktion | Mod nur auf dem Server | Auch auf dem Client |
| --- | --- | --- |
| **Deine Gilde** | `/guild` und `/group` | + Gildenfenster (`Strg+P`) |
| **Ränge** | Ränge geben mit `/guild rank` | + Ränge anlegen und ihre Rechte festlegen |
| **Gilden-Homes** | `/guild home`, `/guild sethome`, `/guild delhome` | + im Fenster, auch für Verbündete |
| **Allianzen und Farben** | Sie gelten für alle | + im Fenster anfragen, zustimmen und wählen |
| **Auf dem Bildschirm** | Nichts | + Lebensanzeige, farbige Namen |
| **Admins** | `/op-trks guilds`, `/op-trks reload guilds` | Nichts weiter nötig |
| **Chat** | `/help guilds` | + `.guild` geht wie `/guild` |

Ist die Mod nur auf dem Client, kannst du Servern ohne sie ganz normal beitreten. Das Spiel schaltet sie dort ab.

## Installieren

1. Die Zip unter [Releases](https://github.com/TRKS-Collective/trks-guilds/releases) herunterladen. **Server:** in den `Mods`-Ordner des Servers legen. **Client, freiwillig:** dieselbe Zip in `VintagestoryData/Mods` deines eigenen Spiels legen. Im Einzelspieler reicht das allein.
2. Nutzt du TRKS Essentials 0.5.0 oder 0.6.0, aktualisiere es gleichzeitig auf 0.6.1 oder neuer.
3. Spiel oder Server einmal starten. Dabei entsteht die Datei mit den Einstellungen.

> **Wichtig:** **Du kommst von TRKS Essentials?** Bis 0.6.0 waren die Gilden ein Teil davon. Gilden, Ränge, Homes, Allianzen und Einstellungen werden übernommen, du musst nichts tun. Solange noch eine alte Version von TRKS Essentials installiert ist, bleibt TRKS Guilds aus und sagt den Admins Bescheid. Nichts läuft doppelt.

Du brauchst keine andere Mod. Mit [TRKS Essentials](https://github.com/TRKS-Collective/trks-essentials) ergänzt der Chat auch die Gildenbefehle mit `Tab`.

## Deine erste Gilde

1. Gib `/guild create MeineGilde` ein. Namen dürfen nur A bis Z, Zahlen und `_` enthalten.
2. Drück `Strg+P` und lade unter Einladungen Spieler ein, die online sind.
3. Unter Ränge bestimmst du, was jeder Rang darf.
4. Stell dich an eure Basis und setz mit `/guild sethome base` das erste Gilden-Home.
