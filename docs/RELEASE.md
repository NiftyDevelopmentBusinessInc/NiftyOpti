# Préparer une version de NiftyOpti

[Présentation](../README.md) · [Contributions](../CONTRIBUTING.md) · [Licence](../LICENSE) · [NDB](https://niftydev.biz/)

Ce dépôt produit un exécutable portable Windows x64. La compilation des sources, la signature et la mise en ligne sont des étapes indépendantes. Les scripts ne créent aucun dépôt distant et ne publient aucun fichier.

## Vérifier les sources

1. Vérifie la version dans [App.cs](../src/App.cs), [NiftyOpti.manifest](../src/NiftyOpti.manifest), les deux README et le [journal des versions](../CHANGELOG.md). Les quatre composantes du numéro de fichier doivent suivre la forme `X.Y.Z.0`.
2. Depuis le dépôt Git, lance les tests isolés et examine les changements. Si l’interface ou le logo a changé, régénère les images avec `pwsh -NoProfile -File .\build.ps1 -Readme -Stage`. Vérifie puis ajoute [le logo](images/logo.png) et [la capture de démonstration](images/niftyopti.png) à l’index.
3. Vérifie que l’index Git correspond aux fichiers prévus pour la publication. Le script d’export refuse les changements suivis non indexés et les fichiers inattendus. Il contrôle les liens locaux dans la documentation.

```powershell
pwsh -NoProfile -File .\build.ps1 -Isolated -Stage
git status --short
git diff --cached --check
pwsh -NoProfile -File .\tools\Export-Source.ps1
```

L’archive `dist/NiftyOpti-X.Y.Z-sources.zip` contient le code, la licence, la documentation, les ressources et les scripts de compilation. Pour valider une version, extrais l’archive dans un dossier vide et rejoue les tests depuis le dossier extrait. Le script d’export utilise Git. La compilation de l’archive extraite fonctionne sans Git.

## Préparer le binaire

Sur le poste de publication, lance `pwsh -NoProfile -File .\tools\Prepare-Release.ps1 -CheckOnly` avec le SDK Windows x64 et SignTool installés. Cette commande teste aussi la lecture de l’inventaire réel et conserve les captures sous `.build`. L’aperçu HTML est local et son bouton de téléchargement est désactivé.

Le [script de préparation](../tools/Prepare-Release.ps1) accepte un certificat local avec `-Thumbprint` et `-TimestampUrl`, ou un profil de signature avec `-Dlib` et `-Metadata`. Les fichiers privés restent en dehors de Git. L’option `-Previous` permet de vérifier la continuité avec une version signée antérieure. Le modèle de page renvoie par défaut au [dépôt GitHub de NiftyOpti](https://github.com/NiftyDevelopmentBusinessInc/NiftyOpti). Utilise `-SourceUrl` pour indiquer le dépôt d’une version dérivée.

Après signature et contrôle de l’horodatage, le script réunit les fichiers suivants dans `dist/X.Y.Z/niftyopti/windows/`.

- `NiftyOpti-X.Y.Z.exe`, exécutable signé
- `NiftyOpti-X.Y.Z-sources.zip`, code correspondant et licence GPLv3
- `stable.txt`, version et empreinte SHA-256 de l’exécutable

## Distribuer une version vérifiée

- Publie le code du commit testé et associe-lui un tag de version. Sur GitHub Releases, joins l’exécutable signé et le ZIP des sources correspondant à ce même commit.
- Sur la page de téléchargement, donne accès aux sources avec la même facilité qu’au binaire. Conserve les sources de chaque version distribuée. Voir la [section 6 de la licence](../LICENSE).
- Le modèle HTML est facultatif. Pour utiliser le canal de mise à jour existant, conserve le chemin `/niftyopti/windows/` sur le domaine de NDB. Dépose l’exécutable et les sources avant le manifeste. Vérifie la version, les liens, l’empreinte et la signature avant de publier `stable.txt`.
- Teste une mise à jour entre deux versions signées et vérifie que l’historique reste accessible. La nouvelle copie est téléchargée à côté de la précédente. L’utilisateur choisit quand la lancer.
