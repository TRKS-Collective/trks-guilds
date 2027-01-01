## Welche Version beschreibt dieses Wiki?

Version **0.5.0**, die [neueste zum Herunterladen](https://github.com/TRKS-Collective/trks-guilds/releases/tag/v0.5.0). Neu in 0.5.0: Gefährten arbeiten, besseres Futter und Dung. Neu in 0.4.0: gezähmte Wölfe und Waschbären als [Gefährten](Gef%C3%A4hrten), Ecken von Grundstücken mit dem Markierstab setzen, feinere Rechte dafür, eigene Gildenfarben, und jeder Spieler braucht die Mod. Neu in 0.3.0: Grundstücke im Gildenfenster anlegen und teilen, auch auf der Karte. Und du kannst die Lebensanzeige direkt mit der Maus verschieben. Neu in 0.2.0:

- Die Mod braucht [TRKS Core](https://github.com/TRKS-Collective/trks-core/blob/main/README.de.md), die gemeinsame Basis aller TRKS-Mods
- Lange Namen für alle Befehle, zum Beispiel `/trks-guilds home`
- Admin-Befehle unter `/op-trks`, aus `/op-guild` wurde `/op-trks guilds`
- Neue Startmeldung in der Konsole eines eigenständigen Servers
- Update-Popup im Spiel
- Testmodus `/op-trks debug`
- Der Name der Gilde hinter den Namen im Chat
- Pings auf der Karte für deine Gilde mit der mittleren Maustaste
- Eine Lebensanzeige, die du verschieben und anpassen kannst
- Eine Chatmeldung, wenn ein Admin eine Einstellung ändert
- Die Einstellungen für Meldungen und Updates stehen jetzt in `trkscore.json`, einmal für alle TRKS-Mods

Alle Änderungen stehen im [Changelog](https://github.com/TRKS-Collective/trks-guilds/blob/main/CHANGELOG.md) (englisch).

## Wie du von Updates erfährst

Betritt ein Admin den Server, zeigt eine farbige Liste im Chat die installierten TRKS-Mods mit Version, verfügbarem Update und Links. Der Server fragt beim Start und danach einmal pro Stunde bei GitHub und der ModDB nach.

Ab 0.2.0 kommen zwei Stellen dazu:

- **Popup im Spiel:** Es erscheint einmal pro neuer Version und schließt sich nach einer Minute von selbst. Standardmäßig sehen es nur Admins, im Einzelspieler bist das du. Es braucht TRKS Core in deinem eigenen Spiel.
- **Startmeldung:** Die Konsole eines eigenständigen Servers zeigt alle TRKS-Mods mit Version, fehlende Abhängigkeiten und das Ergebnis der Update-Prüfung.

Alles davon änderst du in den [Einstellungen von TRKS Core](https://github.com/TRKS-Collective/trks-core/blob/main/README.de.md#einstellungen).

## Testmodus

Ab 0.2.0.

Mit `/op-trks debug on` probieren Admins aus, was sonst eine neue Version oder andere Spieler braucht. Der Befehl geht auch in der Server-Konsole, und alle TRKS-Mods teilen ihn sich. Beispiele sind mit `[Test]` markiert. Nichts davon wird gespeichert, und echte neue Versionen meldet das Popup danach trotzdem. `/op-trks debug off` oder ein Neustart des Servers schaltet den Testmodus wieder aus. Solange er an ist, verliert der Admin, der ihn eingeschaltet hat, kein Leben, keinen Hunger und keinen Durst.

| Befehl | Was er macht |
|---|---|
| `/op-trks debug guild-health` | Zeigt 30 Sekunden lang vier erfundene Mitglieder in der Lebensanzeige. |
| `/op-trks debug map-ping` | Zeigt den Ping eines erfundenen Mitglieds auf deiner Karte. Nur du siehst ihn. |
| `/op-trks debug guild-notices` | Zeigt die Hinweise aus dem Gilden-Chat mit erfundenen Namen, im allgemeinen Chat. |
| `/op-trks debug guild-claims` | Zeigt die Hinweise zu gesperrten Grundstücken mit erfundenen Namen im allgemeinen Chat. |
| `/op-trks debug guild-chat` | Zeigt den Gildennamen im Chat in allen Farben. |
| `/op-trks debug popup` | Das Update-Popup mit erfundenen Versionen. |
| `/op-trks debug chat` | Die Chatmeldung mit erfundenen Versionen. |
| `/op-trks debug console` | Die Startmeldung noch einmal in der Server-Konsole, dazu erfundene Updates. |
| `/op-trks debug check` | Startet sofort eine echte Update-Prüfung, höchstens einmal pro Minute. |
