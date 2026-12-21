# Installation

## PC Windows

**Configuration** : Windows 10 version 2004 (19041) ou plus récent, 64 bits. Une carte graphique NVIDIA (GTX 900 ou plus récente), AMD (RX 400 ou plus récente) ou Intel (6e génération ou plus récente) est fortement conseillée ; sans elle, ZeLynk encode par Media Foundation, plus lent.

### Installeur (conseillé)
1. Télécharge `ZeLynk-Windows-x64-Setup.exe` dans les [releases](https://github.com/PrimeSyntaxTiktok/ZeLynk/releases).
2. Lance-le. Par défaut il s'installe **pour ton compte uniquement**, sans droits administrateur, dans `%LOCALAPPDATA%\Programs\ZeLynk`.
3. Options proposées :
   - **Icône sur le bureau**.
   - **Démarrer avec Windows** (désactivée par défaut, modifiable ensuite dans Paramètres).
   - **Autoriser ZeLynk dans le pare-feu** (réseaux privés uniquement) : visible seulement si tu choisis « installer pour tous les utilisateurs », qui demande les droits administrateur. Sinon Windows te pose la question au premier lancement.
   - **Pilote de manette virtuelle ViGEmBus** (décochée par défaut) : pilote signé indispensable pour que les manettes du téléphone apparaissent sur le PC. Son installeur demande les droits administrateur.

Le runtime .NET et FFmpeg sont inclus : rien d'autre à installer.

### Version portable
Décompresse `ZeLynk-Windows-x64-Portable.zip` où tu veux et lance `ZeLynk.exe`. Les réglages restent dans le dossier `data` à côté de l'exécutable. Les mises à jour se téléchargent depuis la page des releases (pas d'installation automatique).

### Désinstallation
Paramètres Windows → Applications → ZeLynk → Désinstaller. Le désinstalleur te demande si tu veux **garder tes réglages et tes appareils associés** (dossier `%LOCALAPPDATA%\ZeLynk`) pour une réinstallation. La règle de pare-feu et le démarrage automatique sont retirés. ViGEmBus reste installé (il peut servir à d'autres logiciels) ; il se retire séparément dans la liste des applications.

## Téléphone Android

**Configuration** : Android 8.0 ou plus récent. Décodage matériel HEVC conseillé.

1. Télécharge `ZeLynk-Android.apk` depuis la release, sur le téléphone.
2. Ouvre-le et autorise l'installation depuis ton navigateur ou ton gestionnaire de fichiers si Android le demande.
3. Les mises à jour suivantes se font depuis l'application (Paramètres → Mises à jour), après vérification de la signature.

`ZeLynk-Android.aab` est le paquet destiné aux boutiques d'applications ; il ne s'installe pas directement.

## Première association

1. Sur le PC : **Associer un appareil**. Une fenêtre affiche un QR code et un code à 6 chiffres, valables 5 minutes.
2. Sur le téléphone : **Scanner le QR code** (ou choisis le PC dans la liste « Sur ce réseau » et saisis le code, ou **Ajouter par adresse**).
3. Un **code de vérification** s'affiche sur les deux écrans : s'ils sont identiques, clique **Autoriser** sur le PC.

Le téléphone se reconnecte ensuite tout seul, sans code.
