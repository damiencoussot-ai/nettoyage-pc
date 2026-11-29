# Velox dans winget (catalogue officiel de Microsoft)

Ces trois fichiers décrivent Velox pour `winget install Velox`. Ils sont à la dernière version publiée à la main
(5.24) et servent de modèle à la publication.

## À chaque publication (automatique)

Le workflow « Publication version 5 » reprend ces trois fichiers et y met la version, l'adresse et le SHA256 de
l'installateur qu'il vient de fabriquer. La fiche est rangée dans les fichiers de la version (dossier
`winget-sortie/manifests/d/DamienCoussot/Velox/X/`).

Si le secret `WINGET_TOKEN` existe dans le dépôt (Settings > Secrets and variables > Actions), la fiche est aussi
proposée au catalogue (dépôt https://github.com/microsoft/winget-pkgs) avec l'outil officiel `wingetcreate`, sauf
pour une pré-version. Le jeton est un jeton GitHub classique avec le droit `public_repo` : la proposition est
faite depuis le compte qui l'a créé (une copie de winget-pkgs y est créée). Sans ce secret, rien n'est envoyé.

Un échec de l'envoi à winget ne bloque jamais la publication de la version.

## À la main (Windows)

Une fois : `winget install wingetcreate`, puis :

    wingetcreate update DamienCoussot.Velox --version X --urls https://github.com/damiencoussot-ai/nettoyage-pc/releases/download/vX/Velox-Setup-X.exe --submit

(la toute première fois : `wingetcreate submit winget` dans ce dossier)
