# Sécurité et vie privée

## Principes
- **Aucun intermédiaire** : pas de compte, pas de relais, pas de serveur ZELYVARO. Le PC est le seul serveur.
- **Aucune télémétrie**, aucun rapport d'erreur envoyé. Les seules requêtes sortantes sont :
  - la recherche de mises à jour sur l'API GitHub (désactivable) ;
  - l'adresse publique (ipify.org), seulement quand tu cliques sur le test dans la page Réseau ;
  - UPnP / NAT-PMP vers ton routeur, seulement si tu l'actives.
- **Moindre privilège** : l'application Windows tourne sans droits administrateur. Seuls l'installation pour tous les utilisateurs, la règle de pare-feu et le pilote ViGEmBus demandent une élévation, au moment où tu les choisis.

## Identités et chiffrement
| Élément | Détail |
|---|---|
| PC | Certificat auto-signé ECDSA P-256 créé au premier lancement. Clé privée chiffrée par DPAPI (liée à ton compte Windows) dans `%LOCALAPPDATA%\ZeLynk\host.key`. |
| Téléphone | Paire de clés ECDSA P-256 générée dans **Android Keystore** (non exportable, matérielle si l'appareil le permet). Sauvegarde Android désactivée. |
| Canal | TLS 1.2 / 1.3 sur TCP. Le téléphone **épingle l'empreinte SHA-256** du certificat du PC : un autre certificat est refusé, même signé par une autorité reconnue. |
| Authentification | À chaque connexion, le téléphone signe un nonce aléatoire de 32 octets lié à l'empreinte du certificat (pas de rejeu possible, pas d'attaque par relais TLS). |

## Association
1. Sur le PC, **Associer un appareil** ouvre une fenêtre d'association de 5 minutes avec un code à 6 chiffres aléatoire.
2. **QR code** : il contient l'empreinte du certificat, donc le téléphone sait d'emblée à quel PC il parle.
   **Code PIN** : le téléphone accepte le premier certificat présenté ; c'est le code de vérification de l'étape 4 qui protège contre une interception.
3. Le téléphone prouve qu'il connaît le code sans l'envoyer (HMAC), et qu'il possède sa clé privée (signature).
4. Le PC affiche une demande avec le **code de vérification** à 6 chiffres calculé à partir des deux clés ; le téléphone affiche le même. S'ils diffèrent, refuse.
5. Rien n'est enregistré sans un clic sur **Autoriser** sur le PC.

5 essais de code faux renouvellent le code. 8 échecs d'authentification ou d'association en 5 minutes bloquent l'adresse IP pendant 5 minutes.

## Permissions par appareil
Image, clavier, souris, manette, son, lancement d'applications, presse-papiers, fichiers, alimentation. **Fichiers** et **alimentation** sont désactivées par défaut. Une modification s'applique immédiatement à la session en cours. **Révoquer** déconnecte l'appareil et supprime sa clé : il devra être associé de nouveau.

Le microphone du téléphone n'est jamais utilisé dans cette version (voir [limitations.md](limitations.md)).

## Pendant une session
- Un indicateur peut s'afficher sur le PC pendant la diffusion (Paramètres → Afficher un indicateur), et chaque session est visible dans le tableau de bord et l'icône de notification.
- **Pause** et **Déconnecter** depuis le PC à tout moment.
- À la déconnexion, toutes les touches, boutons et manettes virtuelles sont relâchés.
- Fichiers reçus : nom nettoyé (pas de chemin), taille annoncée respectée, SHA-256 vérifié, écrits dans un dossier dédié ; jamais exécutés.

## Mises à jour
Chaque release contient `SHA256SUMS.txt` et sa signature `SHA256SUMS.txt.sig` (ECDSA P-256 / SHA-256). La clé publique est intégrée aux deux applications. Une mise à jour n'est installée que si :
1. la signature de `SHA256SUMS.txt` est valide ;
2. l'empreinte SHA-256 du fichier téléchargé correspond à celle de la liste.

Sur Android, le système vérifie en plus que l'APK est signé par le même certificat que l'application installée.

La clé privée de publication n'est pas dans le dépôt ; elle reste sur le poste de publication.

## Signaler une faille
Voir [SECURITY.md](../../SECURITY.md).
