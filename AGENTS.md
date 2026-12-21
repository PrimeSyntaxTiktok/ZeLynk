# Instructions pour les agents (IA ou humains)

## Projet
ZeLynk (ZELYVARO) : diffusion de jeux et contrôle à distance, hôte Windows (`apps/windows`, `core`) + client Android (`apps/android`). Auto-hébergé : aucun serveur, relais ou compte.

## Commandes
```powershell
dotnet build ZeLynk.sln
dotnet test tests/ZeLynk.Tests
```
```powershell
cd apps/android; ./gradlew :app:assembleDebug :app:lintDebug :app:testDebugUnitTest
```
Android : JDK 17 (`JAVA_HOME`), SDK plateforme 37.1. Tester l'hôte avec `ZELYNK_DATA` pointé sur un dossier temporaire.

## Règles
- Nom exact « ZeLynk », éditeur « ZELYVARO », paquet `com.zelyvaro.zelynk`.
- Interface sans phrases d'aide superflues ; chaque texte en français **et** anglais (`lang/*.json`, `scripts/android-strings.py`).
- Aucun faux bouton, fausse statistique ou faux résultat de test ; une limite se documente dans `docs/*/limitations.md`.
- Protocole : `docs/fr/protocole.md` et `docs/en/protocol.md` + les deux implémentations ; incompatibilité = `Proto.Version` + 1.
- Aucune télémétrie ; aucune requête réseau sortante non déclenchée ou non documentée.
- Ne jamais committer ni régénérer `signing/` (keystore Android, clé de signature des releases).
- Mettre à jour `CHANGELOG.md` ; publier avec `scripts/release.py` (notes en français dans `release-notes/`).
