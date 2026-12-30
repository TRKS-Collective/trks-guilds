> **Ab 0.1.1:** `ConsoleReport`, `ConsoleLogo` und `UpdatePopup`. In 0.1.0 liest `/reload guilds` die Datei neu ein.

Die Datei ist `ModConfig/trksguilds.json` im Datenordner. `/op-trks reload guilds` liest sie bei laufendem Server neu ein, für Spieler mit dem Recht `controlserver` und in der Server-Konsole. Nur `JoinMessage`, `UpdateCheck`, `ConsoleReport`, `ConsoleLogo` und `UpdatePopup` brauchen einen Neustart, ebenso eine neue Version der Mod.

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

| Einstellung | Standard | Bedeutung |
|---|---|---|
| `ShowHealth` | `true` | Gildenmitglieder sehen das Leben der anderen. |
| `MaxHomes` | `2` | Wie viele Homes eine Gilde haben kann, höchstens 2. `0` schaltet sie aus. |
| `HomeCooldownSeconds` | `0` | Wartezeit zwischen zwei Teleports zu einem Gilden-Home. |
| `MaxGuildsPerPlayer` | `1` | In wie vielen Gilden ein Spieler gleichzeitig sein kann. |
| `HoursBeforeNextGuild` | `24` | Echte Stunden bis zur nächsten Gilde, nachdem man eine verlassen oder aufgelöst hat. `0` schaltet es aus. |
| `MaxNewGuildsPerWeek` | `2` | Wie viele neue Gilden ein Spieler innerhalb von sieben Tagen betreten oder gründen kann. `0` heißt ohne Grenze. |
| `JoinMessage` | `true` | Zeigt Admins im Chat eine Liste der installierten TRKS-Mods mit Version und Links. |
| `UpdateCheck` | `true` | Sucht beim Start und einmal pro Stunde auf GitHub und in der ModDB nach neueren Versionen und weiteren TRKS-Mods. Nur zusammen mit `JoinMessage` aktiv. |
| `ConsoleReport` | `true` | Zeigt die Startmeldung in der Konsole eines eigenständigen Servers. `false` in einer TRKS-Mod schaltet sie für alle ab. |
| `ConsoleLogo` | `auto` | Das Logo darin. `auto` nimmt einfache Zeichen, wenn die Konsole das echte nicht zeigen kann, `full` und `plain` erzwingen eins davon, `off` lässt das Logo weg. |
| `UpdatePopup` | `admins` | Wer das Popup im Spiel sieht, wenn es ein Update gibt: `admins`, `all` (alle) oder `off` (niemand). `off` in einer TRKS-Mod gilt für alle. Braucht `UpdateCheck`. |

Die Antworten der Befehle folgen der Sprache des jeweiligen Spielers. Deutsch und Englisch sind dabei, Texte ohne Übersetzung erscheinen auf Englisch.
