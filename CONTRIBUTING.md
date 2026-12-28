# Contribuer à NiftyOpti

[Présentation](README.md) · [Guide utilisateur](docs/GUIDE.md) · [Sécurité](SECURITY.md) · [NDB](https://niftydev.biz/)

Les contributions et les rapports de bogue peuvent être rédigés en français ou en anglais. Le périmètre actuel est la gestion des programmes ouverts à la connexion Windows.

Le projet utilise la [licence GNU GPL version 3 uniquement](LICENSE). Propose du code, du texte et des visuels que tu es autorisé à distribuer sous cette licence.

## Signaler un problème

Indique la version de NiftyOpti, la version de Windows, les étapes à reproduire, le résultat attendu et le résultat observé. Utilise des noms fictifs pour les comptes et les chemins. Garde privés les fichiers de l’historique, les exports du Registre, les arguments de lancement, les empreintes de logiciels privés et les captures de ton inventaire.

Pour une faille potentielle, suis la [procédure de signalement confidentiel](SECURITY.md).

## Compiler et tester

Utilise PowerShell 7 sur Windows 11 x64 ou Windows 10 x64 version 2004 ou ultérieure, avec .NET Framework 4.8. Le script utilise le compilateur C# de Windows et les métadonnées WinRT de `System32\WinMetadata`. Le code est compatible C# 5. La compilation courante ne nécessite ni NuGet ni installation de Visual Studio.

| Commande depuis la racine | Résultat |
| --- | --- |
| `pwsh -NoProfile -File .\build.ps1 -Isolated -Stage` | Compile et teste dans `.build` sans lire les entrées de démarrage personnelles. C’est la commande utilisée en intégration continue. |
| `pwsh -NoProfile -File .\build.ps1 -Test -Stage` | Ajoute une vérification de l’inventaire réel en lecture seule. Des tests dépendent des logiciels installés. |
| `pwsh -NoProfile -File .\build.ps1 -Isolated` | Copie également l’exécutable testé à la racine. Ferme d’abord la copie déjà ouverte. |
| `pwsh -NoProfile -File .\build.ps1 -Readme -Stage` | Régénère l’aperçu public avec un jeu de démonstration isolé. |

Les tests d’écriture utilisent une clé temporaire `HKCU\Software\NiftyOptiTest-…` et un dossier unique sous `.build`. Les fenêtres WPF sont rendues hors écran. Les tests peuvent lire l’état de Defender si le service est disponible. Les captures de `.build` restent privées. Les deux images produites dans `docs/images` par `-Readme` sont destinées au dépôt.

## Où intervenir

| Sujet | Fichiers |
| --- | --- |
| Inventaire et autorisations | [Startup.cs](src/Startup.cs), [PackageTask.cs](src/PackageTask.cs) |
| Connaissances et recommandations | [Knowledge.xml](src/Knowledge.xml), [Catalog.cs](src/Catalog.cs), [Finding.cs](src/Finding.cs) |
| Optimisation et restauration | [Optimize.cs](src/Optimize.cs), [History.cs](src/History.cs), [Recovery.cs](src/Recovery.cs) |
| Interface | [Main.xaml](src/Main.xaml), [App.cs](src/App.cs), [Actions.cs](src/Actions.cs) |
| Vérifications et mises à jour | [Security.cs](src/Security.cs), [Updates.cs](src/Updates.cs) |
| Tests | [Tests.cs](tests/Tests.cs) |

## Proposer une fiche

1. Vérifie le produit auprès de son éditeur et indique une source HTTPS pertinente.
2. Ajoute un élément `product` dans [Knowledge.xml](src/Knowledge.xml) avec le nom, la catégorie, une explication en français et un conseil `Keep` ou `Choose`.
3. Pour un exécutable, précise `file` et les signataires observés, séparés par `|` dans `signer`. Précise `suffix` pour distinguer un nom générique. Pour une application empaquetée, indique uniquement `family` comme identifiant.
4. Explique ce qui peut changer si l’utilisateur ouvre le programme plus tard. Mentionne les incertitudes. Le catalogue ne peut pas ajouter seul un programme à la sélection automatique.
5. Teste les correspondances et les faux positifs. Pour une nouvelle édition du catalogue, ajuste sa version et les nombres annoncés dans les deux README et le guide.

## Remplacer le logo

Ajoute un PNG carré dans `src/Logo.png`, idéalement 512 × 512 pixels, avec transparence si nécessaire. Il a priorité sur le [logo vectoriel](src/Logo.xaml). Le script génère les tailles de l’icône Windows et embarque le visuel dans l’application. Lance ensuite la commande `-Readme -Stage` ci-dessus et vérifie l’aperçu. Le PNG d’origine fera partie des sources publiées. Exporte une copie destinée à la diffusion.

## Envoyer une proposition

Limite chaque modification à un sujet. Explique son effet pour l’utilisateur, les tests réalisés et les cas qui restent à vérifier. Documente tout nouveau traitement de données ou changement des autorisations. Une modification des réglages doit rester précédée d’une sauvegarde et d’une confirmation. N’ajoute aucun binaire compilé, certificat ou donnée de diagnostic personnelle.
