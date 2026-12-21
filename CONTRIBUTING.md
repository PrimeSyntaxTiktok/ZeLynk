# Contribuer à ZeLynk

Merci ! Les rapports de bugs, idées et pull requests sont bienvenus.

## Avant de commencer
- Ouvre d'abord une issue pour une fonction importante, afin d'en discuter.
- Les failles de sécurité ne se signalent **pas** dans une issue publique : voir [SECURITY.md](SECURITY.md).

## Compiler
Voir [docs/fr/developpement.md](docs/fr/developpement.md) (Windows : .NET 8 SDK ; Android : JDK 17, SDK Android 37.1).

```powershell
dotnet build ZeLynk.sln
dotnet test tests/ZeLynk.Tests
```
```powershell
cd apps/android; ./gradlew :app:assembleDebug :app:lintDebug :app:testDebugUnitTest
```

## Règles
- Aucune donnée ne quitte le PC ou le téléphone sans action de l'utilisateur ; pas de télémétrie.
- Pas de faux bouton ni de fausse statistique : une fonction non disponible est masquée ou expliquée.
- Les textes d'interface passent par les fichiers de traduction (`apps/windows/ZeLynk/lang/*.json`, `scripts/android-strings.py`) en **français et en anglais** ; les tests vérifient que les deux langues ont les mêmes clés.
- Toute modification du protocole met à jour `docs/*/protocole.md` / `protocol.md` et les deux implémentations.
- Ajoute ta modification dans `CHANGELOG.md` (section « Non publié »).
- La CI doit passer (compilation, tests, lint, recherche de secrets).

---

# Contributing (English)

Bug reports, ideas and pull requests are welcome. Open an issue before large changes; report vulnerabilities privately (see [SECURITY.md](SECURITY.md)). Build instructions: [docs/en/development.md](docs/en/development.md). Rules: no telemetry, no fake UI, every UI string in both French and English, protocol changes documented and implemented on both sides, CHANGELOG updated, CI green.
