# <img src="docs/images/logo.png" width="38" height="38" alt="" align="middle"> NiftyOpti

[English](README.en.md) · [Guide en français](docs/GUIDE.md) · [Contribuer](CONTRIBUTING.md) · [Site de NDB](https://niftydev.biz/)

**Choisis les applications qui s’ouvrent avec Windows.** NiftyOpti explique le rôle de chaque programme reconnu, te laisse valider les changements et sauvegarde les réglages pour que tu puisses revenir en arrière.

**Version 1.0.0 en développement** · Windows x64 · Interface en français · Exécutable portable

![Accueil de NiftyOpti avec cinq applications activées et une suggestion de désactivation](docs/images/niftyopti.png)

*Aperçu sur des données de démonstration. La liste et les conseils dépendent de ton PC.*

## Essayer NiftyOpti

Le [code source officiel](https://github.com/NiftyDevelopmentBusinessInc/NiftyOpti) est disponible sur GitHub. La première version publique signée est en préparation. Le site de l’éditeur est [niftydev.biz](https://niftydev.biz/).

Pour compiler la version de développement, utilise Windows 11 x64 ou Windows 10 x64 à partir de la version 2004, .NET Framework 4.8 et PowerShell 7. Depuis la racine du projet, lance les commandes suivantes.

```powershell
pwsh -NoProfile -File .\build.ps1 -Isolated
.\NiftyOpti.exe
```

La première commande compile et teste la version locale avec des entrées de démonstration. Cette copie est non signée. Aucun installateur, compte en ligne ou droit administrateur n’est requis pour utiliser l’application.

## Que puis-je modifier ?

| Ton objectif | Où aller |
| --- | --- |
| Comprendre une entrée | Clique sur son nom pour lire le conseil, l’origine du fichier et les informations de signature disponibles. |
| Alléger le démarrage | **Optimiser mon PC** propose une sélection limitée de lanceurs de jeux connus. Tu confirmes avant tout changement. |
| Choisir toi-même | **Choisir une par une** permet de désactiver plusieurs entrées. **Voir tout** inclut les entrées désactivées. |
| Examiner un cas inhabituel | **Mode avancé → À examiner** regroupe les identités incertaines, les fichiers absents et les alertes disponibles. |
| Revenir en arrière | **Historique → Annuler** rétablit un réglage. **Revenir à l’état initial** montre les changements compatibles avant confirmation. |

NiftyOpti modifie les autorisations de démarrage prises en charge pour ton compte. Les applications restent installées. Les réglages du Microsoft Store s’ouvrent dans Windows. Les services, pilotes et tâches planifiées sont hors périmètre.

## Ce qui reste sur ton PC

- Le [catalogue](src/Knowledge.xml) contient 89 fiches. Les [règles d’analyse](src/Finding.cs) fonctionnent localement. Un programme inconnu est exclu de la sélection automatique.
- La sauvegarde initiale et l’historique restent sur le PC. La restauration écarte les entrées qui ne correspondent plus au dernier changement de NiftyOpti.
- Les alertes accessibles de Microsoft Defender peuvent être affichées. NiftyOpti ne lance aucune analyse antivirus.
- La consultation de VirusTotal envoie l’empreinte SHA-256 du fichier après accord. La recherche de mises à jour sur niftydev.biz est facultative et réservée aux copies dont la signature est vérifiée.

Consulte le [guide complet](docs/GUIDE.md) pour les limites de détection, les raccourcis et la restauration.

## Projet et transparence

Idée et développement par **[Nifty Development Business Incorporation (NDB)](https://niftydev.biz/)**. Une IA a contribué à la conception, au code, aux fiches du catalogue, aux tests et à la documentation. Aucun service d’IA ne reçoit l’inventaire des programmes.

[Historique des versions](CHANGELOG.md) · [Signaler un problème de sécurité](SECURITY.md) · [Compilation et contributions](CONTRIBUTING.md)

## Licence

© 2026 Nifty Development Business Incorporation. NiftyOpti est distribué sous la [GNU General Public License, version 3 uniquement](LICENSE) (`GPL-3.0-only`), sans garantie. Les [instructions de diffusion](docs/RELEASE.md) précisent comment associer le code source à chaque version.
