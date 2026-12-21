# Journal des modifications

Format : [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/). Versions : [SemVer](https://semver.org/lang/fr/).
Canaux : `X.Y.Z` = stable, `X.Y.Z-beta.N` = bêta, `X.Y.Z-nightly.N` = nightly.

## [0.1.0-beta.3] — 2026-12-22

### Corrigé
- **Android** : saisie du code d'association — cases visibles et au-dessus du clavier (paysage compris), plus de validation automatique (bouton « Associer » ou touche ✓ après 6 chiffres), toucher pour rouvrir le clavier, erreur précédente effacée à la saisie, clavier numérique standard.
- **Android** : « Ajouter par adresse » se valide avec la touche ✓ du clavier.

## [0.1.0-beta.2] — 2026-12-21

Maintenance : dépendances à jour, aucun changement de fonctionnement.

### Modifié
- **Windows** : NAudio.Wasapi 2.4.0, Concentus 2.2.3, QRCoder 1.10.0, System.Drawing.Common 8.0.34, Microsoft.NET.Test.Sdk 18.13.0.
- **Android** : Kotlin 2.5.0, Android Gradle Plugin 9.5.3, Gradle 9.9.4, androidx.core 1.20.0.
- **CI** : actions/checkout 7, setup-dotnet 6, setup-java 6, gradle/actions 6, gitleaks-action 3.

## [0.1.0-beta.1] — 2026-12-21

Première version publique (bêta).

### Ajouté
- **Hôte Windows** : serveur intégré (TLS sur TCP 48100, découverte UDP 48101), tableau de bord avec statistiques réelles (processeur, carte graphique, mémoire, réseau, sessions), gestion des appareils et de leurs permissions, bibliothèque de jeux, page manettes, assistant réseau, paramètres, icône de notification, démarrage avec Windows, thèmes sombre et clair, français et anglais.
- **Vidéo** : capture Desktop Duplication (écran entier ou fenêtre), encodage H.264 / HEVC / AV1 par NVENC, AMF, Quick Sync ou Media Foundation, débit adaptatif, redémarrage sur image clé à la demande.
- **Son** : capture WASAPI du son du PC, Opus 48 kHz stéréo.
- **Entrées** : souris (relative et absolue), clavier (codes de balayage, indépendant de la disposition), texte Unicode, manettes Xbox virtuelles via ViGEmBus (vibrations comprises), relâchement de toutes les touches à la déconnexion.
- **Application Android** : association par QR code ou code PIN avec code de vérification, découverte des PC du réseau, Wake-on-LAN, modes Jeu / Bureau / Manette seule / Second écran / Économie de données, 9 profils de qualité, décodage MediaCodec, manette tactile et éditeur de disposition, test et réassignation des manettes, clavier et souris physiques, statistiques en surimpression, bibliothèque avec jaquettes, télécommande (média, volume, presse-papiers, fichiers, alimentation), mises à jour vérifiées.
- **Sécurité** : certificat ECDSA P-256 du PC épinglé, clé par appareil dans Android Keystore, signature des authentifications, limitation des tentatives, révocation immédiate, permissions par appareil.
- **Mises à jour** : canaux Stable et Bêta sur les deux applications, SHA256SUMS.txt signé (ECDSA P-256) et vérifié avant toute installation.
- **Distribution** : installeur (par utilisateur, sans droits administrateur par défaut, pare-feu et pilote ViGEmBus en option, désinstallation avec choix de garder les réglages), version portable, APK et AAB signés, CI GitHub (compilation, tests, lint, recherche de secrets et de paquets vulnérables, test d'installation silencieuse).

### Limites connues
Voir [docs/fr/limitations.md](docs/fr/limitations.md) : pas de service Windows (la capture a besoin de la session ouverte), pas d'écran virtuel, micro du téléphone vers le PC non disponible, pas de tunnel intégré.
