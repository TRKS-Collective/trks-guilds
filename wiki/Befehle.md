> **Ab 0.2.0:** `/op-trks` und die langen Namen mit `/trks-guilds`. In 0.1.0 nehmen Admins `/op-guild` und `/reload guilds`.

## Für alle

| Befehl | Was er macht |
|---|---|
| `/guild` | Öffnet das Fenster. Bis 0.3.0: Ohne diese Mod und TRKS Core bei dir zeigt er die Mitglieder im Chat. |
| `/guild home {Name}` | Teleportiert dich zu einem Gilden-Home. |
| `/guild sethome {Name}`, `/guild delhome {Name}` | Setzt oder löscht ein Gilden-Home. |
| `/guild create {Name}` | Gründet eine Gilde. |
| `/guild convert` | Macht aus deiner Gruppe eine Gilde. |
| `/guild join` | Macht dich zum Mitglied, wenn du nur Gast bist. |
| `/guild rank {Spieler} {Rang}` | Gibt einem Mitglied einen Rang. |
| `/guild leader {Spieler}` | Übergibt die Leitung, nachdem du es bestätigt hast. |
| `/guild land {none\|use\|build}` | Teilt das Grundstück, auf dem du stehst, mit deiner Gilde: gar nicht, zum Benutzen von Türen und Truhen oder auch zum Bauen. |
| `/guild notices {on\|off}` | Schaltet die kurzen Hinweise ein oder aus. |

Auch `/party` öffnet das Fenster. `/help guilds` zeigt alle Befehle. Mit der Mod im eigenen Spiel geht `.guild` wie `/guild`.

Jeder Befehl hat auch einen langen Namen, der mit `/trks-guilds` beginnt: `/trks-guilds home` macht dasselbe wie `/guild home`. Die langen Namen gehen immer. Belegt eine andere Mod schon einen kurzen, fehlt nur dieser, und die Startmeldung in der Server-Konsole sagt es dir. `/trks-guilds open` öffnet das Fenster, und `/trks-guilds` allein listet die Befehle auf.

Die Befehle für Gefährten stehen unter [Gefährten](Gef%C3%A4hrten).

## Für Admins

`/op-trks guilds` ändert jede Gilde, auch aus der Server-Konsole und ohne Mitglied zu sein. Dafür brauchst du das Recht `controlserver`. Der alte Name `/op-guild` geht vorerst weiter, und `/op-trks` listet die Admin-Befehle aller TRKS-Mods auf.

| Befehl | Was er macht |
|---|---|
| `/op-trks guilds list` | Zeigt alle Gilden mit ihren Leitern und alle gewöhnlichen Gruppen. |
| `/op-trks guilds convert {Gruppe}` | Macht aus jeder Gruppe eine Gilde, auch wenn der Besitzer offline ist oder warten müsste. |
| `/op-trks guilds leader {Gilde} {Spieler}` | Macht ein Mitglied zum Leiter. |
| `/op-trks guilds rank {Gilde} {Spieler} {Rang}` | Gibt einem Mitglied einen Rang. |
| `/op-trks guilds rename {Gilde} {Name}` | Benennt eine Gilde um. |
| `/op-trks guilds delhome {Gilde} {Home}` | Löscht ein Gilden-Home. |
| `/op-trks guilds disband {Gilde}` | Löst eine Gilde auf, nachdem du es bestätigt hast. |
| `/op-trks guilds clearwait {Spieler}` | Lässt einen Spieler sofort einer Gilde beitreten oder eine gründen. |
| `/op-trks guilds tame` | Macht den Wolf oder Waschbären, den du ansiehst, sofort zu deinem Gefährten, zum Ausprobieren. |
| `/op-trks guilds {Einstellung} {Wert}` | Ändert eine Einstellung, zum Beispiel `MaxHomes 1`. |

`/op-trks reload guilds` liest die Einstellungen ohne Neustart neu ein. Die Befehle für den Testmodus stehen unter [Updates und Testmodus](Updates-und-Testmodus).
