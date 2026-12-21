# Composants tiers / Third-party notices

ZeLynk est sous licence MIT. Il utilise les composants suivants, chacun sous sa propre licence.
ZeLynk is MIT-licensed. It uses the following components, each under its own license.

## Distribués avec ZeLynk / Shipped with ZeLynk

| Composant | Licence | Usage |
|---|---|---|
| [FFmpeg](https://ffmpeg.org) — build LGPL de [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) | LGPL 2.1 ou ultérieure | Capture d'écran (ddagrab) et encodage vidéo. Programme séparé (`ffmpeg/ffmpeg.exe`), lancé comme processus ; sa licence est copiée dans `ffmpeg/`. Code source : https://ffmpeg.org/download.html et https://github.com/BtbN/FFmpeg-Builds. La version exacte figure dans le journal de la CI de chaque release. Tu peux remplacer `ffmpeg.exe` par ta propre compilation. |
| [ViGEmBus](https://github.com/nefarius/ViGEmBus) (installation facultative) | BSD 3-Clause | Pilote signé de manettes virtuelles, installé seulement si tu coches l'option dans l'installeur. |
| [.NET 8 runtime](https://github.com/dotnet/runtime) | MIT | Inclus dans l'application Windows (publication autonome). |
| [NAudio](https://github.com/naudio/NAudio) | MIT | Capture du son (WASAPI). |
| [Concentus](https://github.com/lostromb/concentus) | BSD 3-Clause (Opus) | Encodage Opus en C#. |
| [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) | MIT | Communication avec le pilote ViGEmBus. |
| [QRCoder](https://github.com/codebude/QRCoder) | MIT | QR code d'association. |
| [AndroidX, Jetpack Compose, CameraX](https://developer.android.com/jetpack) | Apache 2.0 | Interface et caméra de l'application Android. |
| [Kotlin, kotlinx.coroutines](https://kotlinlang.org) | Apache 2.0 | Langage et tâches asynchrones. |
| [ZXing core](https://github.com/zxing/zxing) | Apache 2.0 | Lecture du QR code. |
| Material Symbols / Material Icons | Apache 2.0 | Icônes. |

## Outils de construction / Build tools (non distribués)

Inno Setup (licence Inno Setup), Gradle et Android Gradle Plugin (Apache 2.0), xUnit (Apache 2.0), gitleaks (MIT).

Le texte complet de chaque licence est disponible à l'adresse du projet correspondant.
The full text of each license is available from the corresponding project.
