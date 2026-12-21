# ZeLynk

Voir [AGENTS.md](AGENTS.md) pour les commandes et les règles du projet.

## Spécifique à ce poste
- Dépôt GitHub : `PrimeSyntaxTiktok/ZeLynk` (public). Releases via `python scripts/release.py X.Y.Z[-beta.N]` (jeton lu par `git credential fill`, jamais affiché).
- JDK 17 : `%USERPROFILE%\dev-tools\jdk17` ; SDK Android : `%USERPROFILE%\dev-tools\android-sdk` ; ADB : `%USERPROFILE%\platform-tools\adb.exe`. Émulateur AVD `cardchaos` (le PC = 10.0.2.2).
- `signing/` (hors dépôt) : `android-release.jks` + `android.properties` (APK/AAB), `release-signing.pem` (signature de `SHA256SUMS.txt`, clé publique dans `core/update/Updater.cs` et `update/Updater.kt`). Ne jamais régénérer.
- FFmpeg et ViGEmBus ne sont téléchargés que par la CI (`release.yml`) ; en local, FFmpeg est pris dans le `PATH`.
- Test de l'hôte : instance isolée `ZELYNK_DATA=<dossier temporaire>` sur un autre port ; n'arrêter que son propre PID.
