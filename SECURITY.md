# Sécurité / Security

## Signaler une faille / Reporting a vulnerability
Utilise **[Report a vulnerability](https://github.com/PrimeSyntaxTiktok/ZeLynk/security/advisories/new)** (signalement privé GitHub). N'ouvre pas d'issue publique.
Please use GitHub's private vulnerability reporting link above; do not open a public issue.

Réponse visée sous 7 jours. Les correctifs de sécurité sont publiés en priorité sur le canal Stable.

## Versions prises en charge / Supported versions
La dernière version publiée de chaque canal (Stable, Bêta). / The latest release of each channel.

## Modèle de sécurité / Security model
Résumé ; le détail est dans [docs/fr/securite.md](docs/fr/securite.md) / [docs/en/security.md](docs/en/security.md).
- Le PC est le seul serveur : aucun relais, aucun compte, aucune télémétrie.
- Connexion TLS 1.2/1.3 ; le téléphone épingle l'empreinte SHA-256 du certificat ECDSA P-256 du PC reçue à l'association.
- Chaque téléphone possède sa propre clé ECDSA P-256 (Android Keystore, non exportable) et signe un défi à chaque connexion.
- L'association exige le code PIN (ou le QR code qui le contient), puis une approbation sur le PC après comparaison d'un code de vérification à 6 chiffres affiché des deux côtés.
- Permissions par appareil (image, clavier, souris, manette, son, lancement, presse-papiers, fichiers, alimentation) ; révocation immédiate.
- 8 échecs en 5 minutes bloquent l'adresse IP pendant 5 minutes.
- Les mises à jour ne s'installent que si `SHA256SUMS.txt` est signé par la clé de publication ZeLynk et si l'empreinte du fichier correspond.
