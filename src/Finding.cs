// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace NiftyOpti
{
    internal sealed class Finding
    {
        internal Product Product;
        internal Advice Level;
        internal Signature Signature;
        internal string Explanation, Identification, Stamp;
        internal bool Automatic, PotentiallyUnwanted;
        internal bool NeedsReview
        {
            get { return Level == Advice.Unknown || Level == Advice.Review || Level == Advice.Alert ||
                         Level == Advice.Unresolved || Level == Advice.Missing; }
        }

        internal string Label
        {
            get
            {
                switch (Level)
                {
                    case Advice.Alert: return PotentiallyUnwanted ? "Defender · PUA" : "Alerte Defender";
                    case Advice.Keep: return "À conserver";
                    case Advice.Choose: return "Selon ton usage";
                    case Advice.Suggest: return Automatic ? "À désactiver" : "Facultatif";
                    case Advice.Missing: return "Fichier absent";
                    case Advice.Unresolved: return "Cible inconnue";
                    case Advice.Review: return "À vérifier";
                    default: return "À identifier";
                }
            }
        }

        internal static string FileStamp(string file)
        {
            if (!Entry.LocalFile(file)) return "";
            try
            {
                var info = new FileInfo(file);
                if (info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0)
                    return info.Length + "/" + info.LastWriteTimeUtc.Ticks;
            }
            catch (Exception) { }
            return "";
        }

        internal static Finding Inspect(Entry app, Defender protection)
        {
            string path = app.FilePath ?? "";
            var info = new Finding { Level = Advice.Unknown, Stamp = FileStamp(path) };
            protection.Alerts.TryGetValue(path, out app.Alert);
            info.Signature = Signature.Inspect(app.Alert == null ? path : "");
            if (app.Alert != null)
            {
                info.Level = Advice.Alert;
                info.PotentiallyUnwanted = app.Alert.StartsWith("PUA:", StringComparison.OrdinalIgnoreCase);
                info.Identification = "Détection de Microsoft Defender · " + app.Alert;
                info.Explanation = info.PotentiallyUnwanted
                    ? "Defender signale une application potentiellement indésirable à cet emplacement. Ce classement ne prouve pas une infection."
                    : "Microsoft Defender associe une alerte active à ce chemin. Consulte Sécurité Windows pour vérifier le fichier.";
            }
            else if (app.Unresolved)
            {
                info.Level = Advice.Unresolved;
                info.Identification = "Valeur du Registre sans cible exploitable";
                info.Explanation = "Windows répertorie cette valeur. Elle peut correspondre à un identifiant ou à un compteur. Elle ne permet pas de reconnaître un programme.";
            }
            else if (app.Missing)
            {
                info.Level = Advice.Missing;
                info.Identification = "Fichier inaccessible à l’emplacement enregistré";
                info.Explanation = "Le fichier est introuvable. Vérifie l’installation ou le lecteur concerné.";
            }
            else
            {
                info.Product = Knowledge.Local.Find(app);
                if (app.Task != null) info.DescribePackage();
                else info.DescribeFile(app, path);
            }
            return info;
        }

        private string CatalogName { get { return Product.Name + " · " + Product.Category; } }

        private void DescribePackage()
        {
            if (Product == null)
            {
                Identification = "Tâche déclarée dans un paquet Windows hors catalogue";
                Explanation = "L’application déclare cette tâche pour se lancer avec ta session. Vérifie son rôle avant de changer son démarrage.";
                return;
            }
            Level = Product.Recommendation;
            Identification = CatalogName + "\nFamille du paquet reconnue dans le manifeste Windows.";
            Explanation = Product.Description;
        }

        private void DescribeFile(Entry app, string path)
        {
            bool local = Entry.LocalFile(path);
            bool executable = local && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            bool named = Product != null;
            bool matched = named && Signature.Valid && Product.PublisherMatches(Signature.Name);
            bool systemIcon = !app.Personal && String.Equals(path,
                Path.Combine(Environment.SystemDirectory, "SecurityHealthSystray.exe"), StringComparison.OrdinalIgnoreCase);
            var clues = new List<string>();
            if (executable)
            {
                if (Temporary(path)) clues.Add("L’exécutable se trouve dans un dossier temporaire.");
                if (Regex.IsMatch(path, @"\.(pdf|docx?|xlsx?|pptx?|jpe?g|png|txt|zip)\.exe$", RegexOptions.IgnoreCase))
                    clues.Add("Le nom évoque un document ou une archive, mais le fichier est exécutable.");
                if (named && Signature.Valid && !matched) clues.Add("Le signataire diffère des éditeurs recensés pour ce nom. La fiche peut être incomplète.");
            }

            // An unrecognized name or unverified signature alone carries no malware verdict.
            if (clues.Count > 0)
            {
                if (!Signature.Valid) clues.Add("La signature intégrée n’a pas pu être confirmée.");
                Level = Advice.Review;
                Identification = (named ? "Nom correspondant à " + CatalogName + "\n" : "") + String.Join("\n", clues);
                Explanation = "Vérifie l’origine de ce fichier avant de modifier son démarrage. Ces indices ne prouvent pas qu’il est indésirable.";
                return;
            }
            if (matched || (systemIcon && named))
            {
                Identification = CatalogName + (matched ? "\nNom du fichier et signataire reconnus." : "\nChemin système reconnu.");
                Level = Product.Recommendation;
                Explanation = Product.Description;
                Automatic = Product.CanSuggest(app, Signature) && Stamp.Length > 0 && Stamp == FileStamp(path);
                return;
            }
            if (named)
            {
                Identification = "Correspondance par nom seulement · " + CatalogName;
                Explanation = "La signature du fichier n’a pas pu être confirmée. Vérifie l’éditeur et l’emplacement avant de décider.";
                return;
            }

            Identification = "Hors catalogue";
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                Explanation = "Ce raccourci peut ouvrir une application. Vérifie sa cible dans ses propriétés avant de décider.";
            else if (executable)
            {
                string role = InferRole(path);
                if (role != null) Identification += " · hypothèse d’après le nom du fichier";
                Explanation = role ?? "Le rôle de ce programme est inconnu. Vérifie le chemin et l’éditeur. Son absence du catalogue ne suffit pas à le juger indésirable.";
            }
            else Explanation = "La cible ne permet pas de confirmer le rôle de cette entrée. Vérifie son origine avant de choisir.";
        }

        private static bool Temporary(string path)
        {
            try
            {
                string file = Path.GetFullPath(path);
                string temp = Path.GetTempPath().TrimEnd('\\') + "\\";
                string systemTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") + "\\";
                return file.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || file.StartsWith(systemTemp, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static string InferRole(string path)
        {
            string name = path.Substring(Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/')) + 1);
            if (Regex.IsMatch(name, @"(updater?|updatechecker)\.exe$", RegexOptions.IgnoreCase))
                return "Ce fichier pourrait chercher des mises à jour. Vérifie le logiciel associé, car elles pourraient être retardées.";
            if (name.EndsWith("Launcher.exe", StringComparison.OrdinalIgnoreCase))
                return "Il pourrait s’agir d’un lanceur. Vérifie quel logiciel il ouvre et si tu as besoin de ce dernier dès la connexion.";
            if (name.EndsWith("Tray.exe", StringComparison.OrdinalIgnoreCase))
                return "Ce nom évoque une icône de notification. Vérifie si elle sert à suivre des alertes ou à accéder à des réglages.";
            if (name.EndsWith("Sync.exe", StringComparison.OrdinalIgnoreCase) && !name.EndsWith("Async.exe", StringComparison.OrdinalIgnoreCase))
                return "Ce nom évoque une synchronisation. Vérifie si tes fichiers dépendent de ce programme avant de le désactiver.";
            return null;
        }
    }
}
