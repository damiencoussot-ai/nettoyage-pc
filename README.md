# Velox

Nettoyage, accélération et sécurité pour Windows 10 et 11 : chaque action est expliquée, réversible, et rien ne se fait sans votre accord.

## Velox, c'est quoi ?

Velox est un logiciel pour Windows qui fait deux choses :

- **Entretenir le PC** : nettoyage, accélération, protection. L'essentiel est gratuit ; quelques outils avancés
  sont réservés à Velox Premium.
- **Jouer mieux** : profil Gamer, mode jeu (BOOST), overlay en jeu et FPS en direct, et le **Studio son** avec
  « Pas boostés », qui fait ressortir les pas ennemis dans les jeux de tir. Le Studio son, le BOOST automatique
  et les FPS en direct font partie de Velox Premium ; le profil Gamer, le mode jeu et l'overlay sont gratuits.

## Pourquoi le dépôt s'appelle « nettoyage-pc » ?

Velox s'appelait **Nettoyage PC** avant la version 5.7 : c'était au départ un simple outil de nettoyage, et le
nettoyage reste au cœur de Velox. Le nom du dépôt n'a pas changé exprès : la mise à jour intégrée de Velox, la
fiche winget, le site et les anciens liens de téléchargement pointent tous vers `damiencoussot-ai/nettoyage-pc`.
Pour la même raison, chaque version publie aussi un `NettoyagePC-Setup.exe` pour les PC qui ont gardé l'ancienne
version. Depuis la 5.36, le programme s'appelle `Velox.exe` et s'installe dans `C:\Program Files\Velox`.

- **Site officiel** : https://damiencoussot-ai.github.io/nettoyage-pc/
- **Télécharger la dernière version** : https://github.com/damiencoussot-ai/nettoyage-pc/releases/latest
- Chaque version est publiée avec son empreinte SHA256 (fichier `.sha256`).

Version gratuite sans publicité ni pistage. Velox Premium : 9,99 € TTC par mois, sans engagement, 3 PC.

Informations légales : [conditions de vente](https://damiencoussot-ai.github.io/nettoyage-pc/conditions-de-vente.html) · [contrat de licence](https://damiencoussot-ai.github.io/nettoyage-pc/licence.html) · [confidentialité](https://damiencoussot-ai.github.io/nettoyage-pc/confidentialite.html) · [mentions légales](https://damiencoussot-ai.github.io/nettoyage-pc/mentions-legales.html)

Windows est une marque de Microsoft Corporation. Velox est un logiciel indépendant, ni affilié à Microsoft ni approuvé par Microsoft.

## Code

- `nouvelle-interface/` : l'application (Avalonia, .NET 10), compilée et testée sur Windows par GitHub Actions.
- `src/Noyau`, `src/Moteur` : le moteur (nettoyage, analyses, licence...), compilé dans l'application.
- La version 4 (Windows Forms) a été retirée du code en 5.7 : la version 5 la remplace entièrement,
  et les PC encore en version 4 reçoivent la version 5 par leur mise à jour habituelle.
