| Wo | Installieren? | Was es bewirkt |
| --- | --- | --- |
| **Server** | **Pflicht** | Ohne die Mod auf dem Server funktioniert nichts. |
| **Client** (dein eigenes Spiel) | **Freiwillig**, empfohlen | Bringt das Fenster, die Lebensanzeige und farbige Namen dazu. Wer sie nicht hat, kann trotzdem beitreten. |
| **Einzelspieler** | **Einmal installieren** | Dein Spiel ist zugleich der Server, daher funktioniert alles. |

Sie braucht [TRKS Core](https://github.com/TRKS-Collective/trks-core/blob/main/README.de.md), die gemeinsame Basis aller TRKS-Mods, überall, wo du sie installierst. Version 0.1.0 braucht Core noch nicht.

Was wo funktioniert:

| Funktion | Mod nur auf dem Server | Auch auf dem Client |
| --- | --- | --- |
| **Deine Gilde** | `/guild` und `/group` | + Gildenfenster (`Strg+P`) |
| **Ränge** | Ränge geben mit `/guild rank` | + Ränge anlegen und ihre Rechte festlegen |
| **Gilden-Homes** | `/guild home`, `/guild sethome`, `/guild delhome` | + im Fenster, auch für Verbündete |
| **Allianzen und Farben** | Sie gelten für alle | + im Fenster anfragen, zustimmen und wählen |
| **Auf dem Bildschirm** | Nichts | + Lebensanzeige, farbige Namen, Pings auf der Karte |
| **Admins** | `/op-trks guilds`, `/op-trks reload guilds` | Nichts weiter nötig |
| **Chat** | `/help guilds` | + `.guild` geht wie `/guild` |

Ist die Mod nur auf dem Client, kannst du Servern ohne sie ganz normal beitreten. Das Spiel schaltet sie dort ab.

## Installieren

1. Zwei Zips herunterladen: TRKS Guilds unter [Releases](https://github.com/TRKS-Collective/trks-guilds/releases), dazu [TRKS Core](https://github.com/TRKS-Collective/trks-core/releases), die gemeinsame Basis aller TRKS-Mods. Ohne sie startet TRKS Guilds nicht. **Server:** beide in den `Mods`-Ordner des Servers legen. **Client, freiwillig:** dieselben zwei Zips in `VintagestoryData/Mods` deines eigenen Spiels legen, in denselben Versionen wie auf dem Server. Im Einzelspieler reicht das allein.
2. Nutzt du TRKS Essentials 0.5.0 oder 0.6.0, aktualisiere es gleichzeitig auf 0.6.1 oder neuer.
3. Spiel oder Server einmal starten. Dabei entsteht die Datei mit den Einstellungen.
4. Bei späteren Updates die alten Zips löschen. Nach einem Update von TRKS Core das ganze Spiel neu starten.

> **Wichtig:** **Du kommst von TRKS Essentials?** Bis 0.6.0 waren die Gilden ein Teil davon. Gilden, Ränge, Homes, Allianzen und Einstellungen werden übernommen, du musst nichts tun. Solange noch eine alte Version von TRKS Essentials installiert ist, bleibt TRKS Guilds aus und sagt den Admins Bescheid. Nichts läuft doppelt.

Mit [TRKS Essentials](https://github.com/TRKS-Collective/trks-essentials) ergänzt der Chat auch die Gildenbefehle mit `Tab`.

## Deine erste Gilde

1. Gib `/guild create MeineGilde` ein. Namen dürfen nur A bis Z, Zahlen und `_` enthalten.
2. Drück `Strg+P` und lade unter Einladungen Spieler ein, die online sind.
3. Unter Ränge bestimmst du, was jeder Rang darf.
4. Stell dich an eure Basis und setz mit `/guild sethome base` das erste Gilden-Home.
