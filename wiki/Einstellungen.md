> **Ab 0.2.0:** die Einstellungen von TRKS Core. In 0.1.0 stehen `JoinMessage` und `UpdateCheck` noch in dieser Datei, und `/reload guilds` liest sie neu ein.

Die Datei ist `ModConfig/trksguilds.json` im Datenordner. `/op-trks reload guilds` liest sie bei laufendem Server neu ein, für Spieler mit dem Recht `controlserver` und in der Server-Konsole. Nur eine neue Version der Mod braucht einen Neustart.

Admins können sie auch im Spiel ändern, ohne die Datei anzufassen: `/op-trks guilds MaxHomes 1`. Das wird gespeichert und gilt sofort. Braucht eine Einstellung einen Neustart, sagt es die Antwort. `/op-trks guilds` zeigt alle Einstellungen mit ihren Werten, und nur mit dem Namen siehst du, was erlaubt ist.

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

| Einstellung | Standard | Bedeutung |
|---|---|---|
| `ShowHealth` | `true` | Gildenmitglieder sehen das Leben der anderen. |
| `ShowNameInChat` | `true` | Zeigt im Chat den Namen der Gilde hinter den Namen ihrer Mitglieder. |
| `MapPing` | `true` | Mitglieder können Orte auf der Karte für die ganze Gilde anpingen. |
| `MapPingSeconds` | `8` | Sekunden, bis ein Ping von der Karte verschwindet. |
| `MapPingMaxInARow` | `3` | Wie viele Pings hintereinander erlaubt sind, bevor ein Spieler warten muss. |
| `MapPingPauseSeconds` | `10` | Sekunden, die er dann wartet. `0` schaltet das ab. |
| `Claims` | `true` | Mitglieder können Grundstücke im Gildenfenster anlegen und mit der Gilde teilen. Schaltest du es aus, bleiben vorhandene, wie sie sind. |
| `ClaimsOnMap` | `true` | Zeigt eigene und geteilte Grundstücke auf der Karte. |
| `MaxHomes` | `2` | Wie viele Homes eine Gilde haben kann, höchstens 2. `0` schaltet sie aus. |
| `HomeCooldownSeconds` | `0` | Wartezeit zwischen zwei Teleports zu einem Gilden-Home. |
| `MaxGuildsPerPlayer` | `1` | In wie vielen Gilden ein Spieler gleichzeitig sein kann. |
| `HoursBeforeNextGuild` | `24` | Echte Stunden bis zur nächsten Gilde, nachdem man eine verlassen oder aufgelöst hat. `0` schaltet es aus. |
| `MaxNewGuildsPerWeek` | `2` | Wie viele neue Gilden ein Spieler innerhalb von sieben Tagen betreten oder gründen kann. `0` heißt ohne Grenze. |
| `Companions.Enabled` | `true` | Spieler können Wölfe und Waschbären zähmen. Aus: gezähmte Tiere bleiben friedlich und warten. |
| `Companions.MaxPerPlayer` | `2` | So viele Gefährten kann ein Spieler haben. |
| `Companions.TamingSpeed` | `1` | Wie schnell Tiere zahm werden, 2 ist doppelt so schnell. |
| `Companions.NeedsSpeed` | `1` | Wie schnell Gefährten hungrig, durstig und müde werden, 0 schaltet es aus. |
| `Companions.CanDie` | `false` | Gefährten können im Kampf sterben. Aus: sie sind nur schwer verletzt. |
| `Companions.RecoveryHours` | `24` | Stunden (Spielzeit), die sich ein schwer verletzter Gefährte erholt. |
| `Companions.DieOfOldAge` | `false` | Gefährten sterben, wenn sie das höchste Alter ihrer Art erreichen. |
| `Companions.PlayersCanHurt` | `false` | Spieler können Gefährten verletzen. |
| `Companions.HuntAlone` | `true` | Hungrige Gefährten jagen manchmal selbst kleine Wildtiere. |
| `Companions.Work` | `true` | Gefährten können auf Befehl suchen, sammeln, graben und jagen. |
| `Companions.FindAlone` | `true` | Gefährten bemerken ab und zu von selbst etwas und sagen es im Chat. |
| `Companions.FindOres` | `true` | Gefährten wittern auch Erz, das ein paar Blöcke tief liegt. |
| `Companions.Dung` | `true` | Gefährten hinterlassen Dung, einen Dünger. |
| `Companions.PingSends` | `true` | Zweimal dieselbe Stelle anpingen schickt einen Gefährten hin, braucht TRKS Essentials. |
| `Companions.TravelAlong` | `true` | Gefährten, die folgen, kommen beim Teleportieren mit, zum Beispiel mit /home. |
| `Companions.TravelDistance` | `15` | So nah müssen sie dafür sein, in Blöcken. |

Chatmeldung, Update-Prüfung, Popup und Startmeldung stellst du in `ModConfig/trkscore.json` ein, einmal für alle TRKS-Mods. [TRKS Core](https://github.com/TRKS-Collective/trks-core/blob/main/README.de.md#einstellungen) übernimmt deine alten Werte beim ersten Start.

Die Antworten der Befehle folgen der Sprache des jeweiligen Spielers. Deutsch und Englisch sind dabei, Texte ohne Übersetzung erscheinen auf Englisch.
