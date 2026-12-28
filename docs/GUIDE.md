# Utiliser NiftyOpti

[Accueil du projet](../README.md) · [Site de NDB](https://niftydev.biz/)

Double-clique sur **NiftyOpti.exe** pour ouvrir l’application. Elle tient dans ce seul fichier, utilise le .NET Framework de Windows et ne demande pas les droits administrateur. Elle ne s’inscrit pas au démarrage.

## Choisir les applications qui s’ouvrent avec ta session

1. L’**Accueil** montre les entrées activées. Clique sur le nom d’une application pour lire le conseil. **Voir tout** ouvre la liste complète en mode avancé et efface les filtres précédents.
2. **Optimiser mon PC** propose une liste restreinte de lanceurs de jeux connus. NiftyOpti vérifie le nom de l’entrée, la fin du chemin du fichier, sa présence, le signataire et les alertes disponibles. Si aucune entrée ne remplit les critères, il te le dit et ne modifie rien.
3. **Choisir une par une** permet de cocher uniquement les entrées à désactiver. Vérifie le résumé et confirme. Les applications restent installées et les processus déjà ouverts continuent de fonctionner.
4. **Mode avancé** donne accès aux filtres, aux interrupteurs et aux réactivations. Clique sur une ligne pour voir le fichier, son origine, sa version, sa signature et les sources disponibles.
5. Le réglage prendra effet à la prochaine ouverture de session. **Historique → Annuler** revient sur une modification. **Historique → Revenir à l’état initial** prépare une restauration de l’ensemble des réglages modifiés par NiftyOpti.

Un cadenas indique une entrée en lecture seule. Clique sur la ligne pour en connaître le motif. Le bouton **Windows ↗** ouvre **Paramètres → Applications → Démarrage**. Retrouve l’application par son nom et change son interrupteur si tu le souhaites. NiftyOpti relit les états à ton retour. Seules les actions effectuées dans NiftyOpti figurent dans son historique.

| Raccourci | Action |
| --- | --- |
| Ctrl + F | Rechercher par nom, éditeur, compte, chemin, source ou identifiant de tâche |
| F5 | Relire les entrées |
| F1 | Afficher l’aide |
| Échap | Fermer la boîte de dialogue ou effacer la recherche |

## Base de connaissances et entrées à examiner

Dans **Mode avancé**, ouvre **Base de connaissances** en bas de la fenêtre. La première édition contient 89 fiches, dont 79 pour les exécutables et 10 pour les familles d’applications Windows. Le catalogue est consultable hors ligne, même pour les programmes absents du PC. Recherche par exemple `Firefox`, `Update.exe` ou `synchronisation`. Le lien **Source** ouvre une page externe sur le produit.

Le filtre **À examiner** réunit les entrées suivantes, y compris celles déjà désactivées. Clique sur une ligne pour voir la raison.

| Mention | Ce que NiftyOpti a constaté |
| --- | --- |
| À identifier | Le fichier est hors catalogue, ou son nom correspond sans confirmation de l’éditeur. Les noms évoquant une mise à jour, un lanceur, une icône ou une synchronisation donnent lieu à une hypothèse explicite. |
| À vérifier | Le fichier se trouve dans un dossier temporaire, évoque un document avec une extension exécutable ou porte une signature dont le nom diffère de la fiche. Ces indices peuvent avoir une explication légitime. |
| Cible inconnue ou fichier absent | La commande est inexploitable ou le fichier est introuvable. |
| Defender · PUA | Une alerte active de Defender associée à ce chemin commence par `PUA:`. Microsoft distingue les [applications potentiellement indésirables](https://learn.microsoft.com/en-us/defender-endpoint/detect-block-potentially-unwanted-apps-microsoft-defender-antivirus) des virus. |
| Alerte Defender | Une autre détection active correspond au chemin. Consulte l’[historique de protection de Windows](https://support.microsoft.com/fr-fr/windows/security/windows-security/protection-history-in-the-windows-security-app). |

Un nom inconnu ou une signature non vérifiée à eux seuls ne déclenchent aucune alerte. L’optimisation exclut toutes les entrées du filtre. La recherche d’une menace et le conseil de lancement répondent à deux questions différentes.

Les fiches reflètent un avis de NDB sur l’utilité du lancement automatique. Les liens décrivent les produits. Les noms de fichiers et variantes de signataires sont des critères de rapprochement à valider sur plusieurs versions. Une nouvelle édition d’un logiciel peut avoir un autre nom ou un autre signataire.

## Périmètre

Pour comparer les listes, ouvre **Voir tout** et l’onglet **Applications de démarrage** du Gestionnaire des tâches. [Microsoft indique que les paramètres Windows et le Gestionnaire des tâches présentent la même liste](https://support.microsoft.com/fr-fr/windows/experience/startup-boot/configure-startup-applications-in-windows). Les noms peuvent varier. Essaie aussi le nom du fichier, par exemple `Update.exe` pour Discord.

- NiftyOpti lit les clés `Run` du compte et de la machine, y compris les applications 32 bits, ainsi que les deux dossiers Démarrage. Les entrées communes, les compteurs et les identifiants sans programme identifiable restent en lecture seule. Les fichiers introuvables ne sont pas réactivables depuis NiftyOpti.
- La recherche `MSIX` affiche les tâches des applications Windows, y compris celles du Microsoft Store. NiftyOpti compare les [paquets installés pour la session](https://learn.microsoft.com/en-us/uwp/api/windows.management.deployment.packagemanager.findpackagesforuser) aux [tâches déclarées](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.startuptask) et aux inscriptions du compte. Plusieurs tâches d’un même paquet peuvent apparaître séparément.
- NiftyOpti lit les valeurs `State` sous `AppModel\SystemAppData` et les interprète selon les [états de démarrage Windows](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.startuptaskstate). Cet emplacement interne peut évoluer. Un état illisible s’affiche comme inconnu. Une inscription absente ou un manifeste inaccessible peut laisser une entrée hors de la liste. Consulte le bilan de l’analyse en cliquant sur le compteur.
- L’[API de démarrage](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.startuptask.getforcurrentpackageasync) vise les tâches du paquet de l’application appelante. Pour les autres applications, NiftyOpti ouvre la [page Démarrage de Windows](https://learn.microsoft.com/windows/apps/develop/launch/launch-settings-app). Ces tâches restent exclues de l’optimisation et des changements groupés.
- Les services, les pilotes, les tâches planifiées et les lancements ponctuels ne sont pas gérés. Une application peut disposer de plusieurs mécanismes de lancement.

## Sécurité et confidentialité

Le [contrôle de signature Windows](https://learn.microsoft.com/en-us/windows/win32/api/Wintrust/nf-wintrust-winverifytrust) utilise le cache local pour les fichiers de démarrage. Il peut manquer une signature de catalogue ou des informations de révocation récentes. Le nom et le champ Éditeur proviennent du fichier ou du paquet. Ils ne constituent pas une preuve d’identité.

Si disponibles, les [alertes actives de Microsoft Defender](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/defender/msft-mpthreat) sont rapprochées des chemins exacts que NiftyOpti a pu lire. Une entrée associée à une alerte est verrouillée. Les raccourcis, les arguments et les autres chemins indirects ne sont pas analysés. Aucune analyse antivirus complète n’est lancée.

L’option **Consulter VirusTotal** demande confirmation. Elle calcule l’empreinte SHA-256 du fichier et ouvre le rapport dans ton navigateur. Le fichier et son chemin restent locaux. [VirusTotal explique que les recherches peuvent rejoindre son jeu de données public](https://docs.virustotal.com/docs/searching). Les autres liens externes s’ouvrent aussi sur demande.

**Mises à jour** est disponible depuis l’accueil. Les copies sans signature vérifiée ne récupèrent aucune mise à jour. Pour la version signée, la vérification à l’ouverture est facultative et désactivée par défaut. Elle contacte niftydev.biz via HTTPS. Après accord, le téléchargement est contrôlé puis placé à côté de la version actuelle. Il faut ouvrir la nouvelle copie. Aucun fichier ne remplace automatiquement le programme en cours.

## Historique et restauration

Avant la première modification confirmée, NiftyOpti enregistre les autorisations de démarrage classiques reconnues de ton compte dans `initial.xml`. Il vérifie la sauvegarde avant de toucher au premier réglage, même lors d’une optimisation groupée. Le point de départ reste le même après les modifications suivantes et les redémarrages. Ouvrir l’application ou annuler un aperçu ne crée aucune sauvegarde.

1. Clique sur **Historique → Revenir à l’état initial**. La date de départ et les changements proposés apparaissent. La recherche en cours ne limite pas la restauration.
2. Vérifie la liste puis clique sur **Rétablir**. Les entrées absentes, remplacées, verrouillées ou dont l’état diffère du dernier réglage de NiftyOpti sont laissées de côté.
3. Lis le bilan. Chaque réglage est sauvegardé avant restauration et peut être annulé séparément. Si une entrée échoue, les autres peuvent être rétablies.

La restauration porte sur les entrées de démarrage modifiées depuis NiftyOpti. Elle ne modifie ni les programmes installés, ni les tâches du Store, ni les services, ni les préférences générales de Windows. Pour un programme ajouté plus tard, la référence est son état juste avant la première modification par NiftyOpti. Pour un ancien historique, l’état de départ provient du plus ancien enregistrement disponible par entrée.

NiftyOpti change uniquement l’autorisation associée à une entrée existante. Il ne modifie ni sa commande ni le contenu de son raccourci. Le format interne de [StartupApproved](https://4n6.be-binary.de/en/artifacts/windows/autostart-registry/) peut évoluer avec Windows. Si le format est inconnu, l’entrée reste en lecture seule.

Avant chaque modification, NiftyOpti conserve dans `%LOCALAPPDATA%\NiftyOpti\Historique` le nom, l’heure, le mode, le conseil affiché, une empreinte de l’entrée et ses états avant et après. Si seul l’ancien dossier `%LOCALAPPDATA%\GrandHelp\Historique` existe, NiftyOpti le réutilise pour préserver les annulations. Les arguments de lancement ne sont pas conservés en clair. Les sauvegardes restent sur ce PC. Aucune télémétrie n’est envoyée.

L’annulation rétablit l’état précédent exact, y compris l’absence d’un réglage explicite. Elle est disponible pour le dernier changement par entrée si l’application est toujours présente et que le réglage correspond encore. Les anciennes lignes restent visibles comme archives.

Conserve le dossier complet de l’historique. Le fichier initial contient les empreintes des entrées et les états de démarrage, sans les commandes. Le journal permet de retrouver les réglages réellement modifiés. Si NiftyOpti constate que la sauvegarde manque ou est endommagée, il bloque les écritures concernées. En cas de suppression du dossier entier, il ne peut plus reconstituer les états passés.
