# Réseau et accès à distance

ZeLynk n'utilise **aucun serveur externe** : le téléphone se connecte directement au PC.

## Ports
| Port | Protocole | Rôle |
|---|---|---|
| 48100 | TCP | Session chiffrée (TLS) : vidéo, son, commandes |
| 48101 | UDP | Découverte sur le réseau local (réponse seulement aux demandes « ZELYNK?1 ») |

Le port TCP se change dans Paramètres.

## Réseau local
Rien à faire : les PC apparaissent dans « Sur ce réseau ». Si ce n'est pas le cas (Wi-Fi invité, isolation des clients), utilise **Ajouter par adresse** avec l'IP affichée sur le PC.

## Depuis l'extérieur
La page **Réseau** du PC fait un diagnostic réel : adresse locale, passerelle, routeur, IPv6, et, si tu le demandes, ton adresse publique (seul appel à un service externe, ipify.org, déclenché à la main).

Elle détecte :
- **NAT simple** : il suffit d'ouvrir le port 48100 (TCP).
- **Double NAT** (box + routeur) : le port doit être ouvert sur les deux appareils, ou mets la box en mode bridge.
- **CGNAT** (adresse WAN en 100.64.0.0/10, fréquent en 4G/5G et chez certains opérateurs fibre) : **aucune redirection de port ne peut fonctionner**. ZeLynk ne prétend pas contourner un CGNAT. Solutions : demander une IPv4 publique à l'opérateur, utiliser l'IPv6, ou un VPN que tu contrôles (WireGuard, Tailscale…).

### Ouvrir le port automatiquement
**UPnP / NAT-PMP** (désactivé par défaut) : ZeLynk demande lui-même au routeur d'ouvrir le port 48100 tant que le serveur tourne, puis le referme. À activer seulement si ton routeur le prend en charge et si tu le souhaites.

### Ouvrir le port à la main
Dans l'interface de ta box : redirection TCP 48100 → IP locale du PC, port 48100. Donne une IP fixe (bail DHCP réservé) au PC.

### IPv6
Si ta box et ton opérateur mobile la fournissent, le PC est joignable directement en IPv6 ; il faut en général autoriser le port 48100 dans le pare-feu IPv6 de la box.

### Adresse personnalisée (DDNS, VPN)
Dans **Réseau**, renseigne un nom DDNS (ex. `monpc.duckdns.org`) ou l'adresse VPN du PC : elle est transmise aux téléphones associés, qui l'essaient automatiquement hors de chez toi.

### Wake-on-LAN
Le téléphone mémorise les adresses MAC du PC et peut le réveiller sur le réseau local (menu ⋮ du PC dans l'accueil → Réveiller). Le Wake-on-LAN doit être activé dans le BIOS et dans les propriétés de la carte réseau.

## Pare-feu Windows
L'installeur peut ajouter une règle limitée aux **réseaux privés**. Sinon Windows demande l'autorisation au premier lancement : coche « Réseaux privés ». N'autorise pas les réseaux publics sauf besoin précis.

## Débit conseillé
| Profil | Débit |
|---|---|
| Économie de données (480p30) | 1,5 Mb/s |
| 4G (720p30) | 4 Mb/s |
| Wi-Fi faible (720p60) | 6 Mb/s |
| 5G (1080p60) | 15 Mb/s |
| Équilibré (1080p60) | 20 Mb/s |
| Compétitif (1080p120) | 30 Mb/s |
| Haute qualité (1440p60) | 40 Mb/s |
| Qualité maximale (définition native, 120 i/s) | 80 Mb/s |

Le débit adaptatif baisse la qualité quand le réseau sature, puis la remonte.
