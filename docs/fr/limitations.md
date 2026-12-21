# Limites connues (0.1.0-beta.1)

Ce qui ne fonctionne pas encore, ou différemment de ce qu'on pourrait attendre. Rien n'est masqué : si une fonction n'apparaît pas dans l'interface, c'est qu'elle est listée ici.

## Capture et vidéo
- **Pas de service Windows.** La capture d'écran Desktop Duplication a besoin de la session ouverte de l'utilisateur ; ZeLynk tourne donc comme une application (démarrage automatique possible), pas comme un service « ZeLynk Host ». L'écran de connexion Windows, l'écran verrouillé et les fenêtres d'élévation UAC (bureau sécurisé) ne sont pas capturés : l'image se fige pendant qu'ils sont affichés.
- **Capture d'une fenêtre** = la zone de l'écran occupée par la fenêtre. La fenêtre est mise au premier plan au démarrage ; si une autre passe devant, c'est elle qui est visible.
- **Zéro copie partiel** : avec NVENC ou AMF à la définition native de l'écran, l'image reste dans la carte graphique de la capture à l'encodeur. Avec une autre définition, Quick Sync ou Media Foundation, l'image passe par le processeur (quelques millisecondes et un peu de charge processeur en plus).
- **Pas d'écran virtuel** : le mode Second écran diffuse un écran existant. Créer un écran sans écran physique nécessite un pilote d'affichage signé, non fourni.
- **HDR** non pris en charge : l'image est capturée et encodée en SDR 8 bits ; sur un écran en mode HDR, les couleurs peuvent paraître délavées.
- **AV1** : seulement si la carte graphique l'encode (NVIDIA RTX 40 et plus récentes, AMD RX 7000, Intel Arc) **et** si le téléphone le décode en matériel.
- **Encodage logiciel** : la version de FFmpeg fournie est la version LGPL, sans x264 ni x265. Sans carte graphique compatible, l'encodage passe par Media Foundation (H.264) ou par SVT-AV1 (AV1, si le téléphone le décode), tous deux plus lourds pour le processeur. Tu peux remplacer `ffmpeg\ffmpeg.exe` par une version GPL qui inclut x264 : ZeLynk l'utilisera.
- Un jeu en **plein écran exclusif** peut bloquer Desktop Duplication sur certaines configurations ; le mode fenêtré sans bordure fonctionne toujours.

## Son et micro
- Le son est celui d'une **sortie** du PC (par défaut ou choisie) ; le son d'une seule application n'est pas isolé.
- **Micro du téléphone vers le PC : non disponible.** Il faudrait un pilote de micro virtuel signé ; aucune permission micro n'est demandée sur Android dans cette version.

## Manettes
- Les manettes virtuelles nécessitent le pilote **ViGEmBus** (proposé par l'installeur). Le projet ViGEmBus n'est plus développé activement par son auteur ; il reste signé et fonctionnel sur Windows 10 et 11. ZeLynk passe par une interface interne (`IGamepadBackend`) pour pouvoir changer de pilote plus tard.
- Émulation **Xbox 360** uniquement (pas de DualShock / DualSense virtuelle : gyroscope et pavé tactile PlayStation non transmis).
- Certains jeux avec anti-triche refusent les manettes virtuelles.

## Réseau
- **CGNAT** : aucune redirection de port ne peut le traverser. ZeLynk ne propose ni relais ni tunnel intégré : utilise l'IPv6, une IPv4 publique ou ton propre VPN.
- **PCP** (Port Control Protocol) non implémenté ; UPnP IGD et NAT-PMP le sont.
- Le Wake-on-LAN ne fonctionne que sur le réseau local (pas à travers Internet).

## Application Android
- Téléphones et tablettes Android 8+ ; pas d'interface Android TV dédiée.
- Pas d'iPhone.
- Les mises à jour depuis l'application nécessitent l'autorisation « Installer des applications inconnues » pour ZeLynk.

## Tests
Cette bêta a été testée de bout en bout sur un PC Windows 11 avec carte NVIDIA (NVENC) et l'émulateur Android 15 : association par code, découverte, session chiffrée, diffusion H.264 1080p60 avec son, souris. Les manettes physiques, le scan du QR code, les cartes AMD / Intel et les vrais téléphones doivent encore être validés : tes retours sont bienvenus dans les [issues](https://github.com/PrimeSyntaxTiktok/ZeLynk/issues).
