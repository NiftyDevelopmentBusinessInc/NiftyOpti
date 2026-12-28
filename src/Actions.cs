// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NiftyOpti
{
    internal partial class Desktop
    {
        private void OnKey(object sender, KeyEventArgs e)
        {
            if (busy) { e.Handled = true; return; }
            if (e.Key == Key.Escape)
            {
                if (Modal) CloseDialog();
                else if (Find<Border>("Notice").IsVisible) HideNotice();
                else if (HomeTab && picking) Choose(false);
                else Search.Clear();
            }
            else if (Modal) return;
            else if (e.Key == Key.F5) RefreshAsync();
            else if (e.Key == Key.F1) Help();
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (HomeTab) Find<RadioButton>("StartupTab").IsChecked = true;
                Search.Focus();
                Search.SelectAll();
            }
            else return;
            e.Handled = true;
        }

        private void Click(object sender, RoutedEventArgs e)
        {
            Button button = e.OriginalSource as Button;
            if (button == null) return;
            AppRow row = button.DataContext as AppRow;
            string tag = button.Tag as string;
            switch (tag)
            {
                case "Optimize": Preview(true); break;
                case "Manual": Choose(true); break;
                case "Back": Choose(false); break;
                case "ApplyPicked": Preview(false); break;
                case "Updates": Updates(); break;
                case "Protection": Protection(); break;
                case "Close": Window.Close(); break;
                case "Min": Window.WindowState = WindowState.Minimized; break;
                case "Max":
                    Window.WindowState = Window.WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
                    break;
                case "Help": Help(); break;
                case "Report": Report(); break;
                case "Library": Library(); break;
                case "ProductSource":
                    var product = button.DataContext as Product;
                    if (product != null) OpenUrl(product.Url);
                    break;
                case "SeeAll":
                    Find<RadioButton>("StartupTab").IsChecked = true;
                    Find<RadioButton>("All").IsChecked = true;
                    Search.Clear();
                    Scroll.ScrollToTop();
                    break;
                case "Settings": Settings(); break;
                case "Clear": Search.Clear(); Search.Focus(); break;
                case "Refresh": RefreshAsync(); break;
                case "ByName": case "ByStatus":
                    bool sortByName = tag == "ByName";
                    reverse = byName == sortByName && !reverse;
                    byName = sortByName;
                    Filter(true);
                    break;
                case "Details": if (row != null) Details(row.App); break;
                case "Switch": if (row != null) Ask(row.App, null); break;
                case "Undo":
                    var change = button.DataContext as Change;
                    if (change != null && change.CanUndo) Ask(change.Current, change);
                    break;
                case "RestoreInitial": PreviewInitial(); break;
                case "GoHistory":
                    HideNotice();
                    historyQuery = "";
                    Find<RadioButton>("HistoryTab").IsChecked = true;
                    Search.Clear();
                    Scroll.ScrollToTop();
                    break;
                case "Hide": HideNotice(); break;
                case "Dismiss": CloseDialog(); break;
                case "Confirm":
                    var action = confirm;
                    CloseDialog();
                    if (action != null) action();
                    break;
            }
        }

        private void Dialog(string title, string message, Entry app, string action, Action handler)
        {
            HideNotice();
            if (!Modal) oldFocus = Keyboard.FocusedElement;
            confirm = handler;
            Find<Border>("DialogCard").VerticalAlignment = VerticalAlignment.Center;
            Find<Border>("DialogCard").MaxHeight = Double.PositiveInfinity;
            Show("LibraryView", false);
            Show("DialogScroll", true);
            Show("Links", false);
            Find<WrapPanel>("Links").Children.Clear();
            Text("DialogTitle", title);
            Text("DialogText", message);
            Show("Identity", app != null);
            if (app != null)
            {
                Text("DialogApp", app.Name);
                string identity = app.Publisher + "  ·  " + app.Scope + "\n" + app.Origin + "  ·  " + app.Key;
                if (app.Task != null) identity += "\n" + app.Task.Family;
                else if (!String.IsNullOrWhiteSpace(app.FileDescription) && app.FileDescription != app.Name)
                    identity += "\n" + app.FileDescription;
                Text("DialogSub", identity);
                Show("DialogPath", !String.IsNullOrWhiteSpace(app.FilePath));
                Find<TextBox>("DialogPath").Text = app.FilePath;
            }
            Find<Button>("Confirm").Content = action;
            Find<Button>("Dismiss").Content = handler != null ? "Annuler" : "Fermer";
            Show("Confirm", handler != null);
            Show("Overlay", true);
            foreach (var name in new[] { "Tabs", "Page", "Help" }) Find<UIElement>(name).IsEnabled = false;
            Find<ScrollViewer>("DialogScroll").ScrollToTop();
            Find<Button>("Dismiss").Focus();
        }

        private void CloseDialog()
        {
            confirm = null;
            Show("Overlay", false);
            foreach (var name in new[] { "Tabs", "Page", "Help" }) Find<UIElement>(name).IsEnabled = true;
            if (oldFocus != null) Keyboard.Focus(oldFocus);
            oldFocus = null;
        }

        private void HideNotice()
        {
            timer.Stop();
            Show("Notice", false);
        }

        private void Ask(Entry app, Change undo)
        {
            if (!app.Editable) { Details(app); return; }
            bool enable = undo == null ? app.Enabled == false : Approval.IsOn(undo.Before) == true;
            string text = enable
                ? "Cette application pourra se lancer dès la prochaine ouverture de ta session Windows."
                : "Cette application ne se lancera plus via cette entrée à la prochaine ouverture de session. Elle restera installée et tu pourras toujours l’ouvrir toi-même.";
            if (app.Enabled == enable) text = "L’état restera identique. NiftyOpti rétablira la valeur exacte enregistrée par Windows.";
            if (undo == null) text += "\n\n" + app.Finding.Explanation + "\n\nNiftyOpti sauvegardera ce réglage avant de le modifier. Tu pourras l’annuler dans l’historique.";
            else text += "\n\nNiftyOpti rétablira le réglage précédant la modification du " + undo.When + ".";
            Dialog(undo == null ? app.Action + " le démarrage automatique ?" : "Rétablir le réglage précédent ?",
                text, app, undo == null ? app.Action : "Rétablir", delegate { Apply(app, undo); });
        }

        private void Apply(Entry app, Change undo)
        {
            try
            {
                log.Apply(app, undo);
                bool enabled = undo == null ? app.Enabled == false : Approval.IsOn(undo.Before) == true;
                Text("NoticeText", app.Name + (enabled ? "  ·  Démarrage activé" : "  ·  Démarrage désactivé"));
                Show("Notice", true);
                timer.Start();
                RefreshAsync();
            }
            catch (Exception ex)
            {
                RefreshAsync();
                Dialog("Modification interrompue", ex.GetBaseException().Message, app, null, null);
            }
        }

        private async void PreviewInitial()
        {
            if (busy || refreshing || Modal) return;
            Busy(true);
            try
            {
                Display(await Task.Run(() => new Inventory(sources, log)));
                RestorePlan plan = Data.Recovery;
                int count = plan.Items.Count;
                if (count == 0) Dialog("État initial du démarrage", plan.Description(), null, null, null);
                else Dialog("Revenir à l’état initial ?", plan.Description(), null, "Rétablir (" + count + ")",
                    delegate { RestoreInitial(plan); });
            }
            catch (Exception ex) { Dialog("Lecture impossible", ex.GetBaseException().Message, null, null, null); }
            finally { Busy(false); }
        }

        private async void RestoreInitial(RestorePlan plan)
        {
            if (busy) return;
            Busy(true);
            try
            {
                var report = await Task.Run(() => log.Restore(plan));
                Search.Clear();
                Display(await Task.Run(() => new Inventory(sources, log)));
                Scroll.ScrollToTop();
                string text = report.Applied.Count == 0 ? "Aucun réglage rétabli." :
                    "Réglages rétablis  ·  " + report.Applied.Count + "\n\n" + String.Join("\n", report.Applied) +
                    "\n\nTu peux annuler chaque restauration depuis l’historique.";
                if (report.Skipped.Count > 0) text += "\n\nEntrées laissées de côté ou à vérifier\n" + String.Join("\n", report.Skipped);
                Dialog("Bilan de la restauration", text, null, null, null);
            }
            catch (Exception ex)
            {
                Dialog("Vérifie l’historique", "Certains réglages ont pu être rétablis. " + ex.GetBaseException().Message, null, null, null);
            }
            finally { Busy(false); }
        }

        private void Details(Entry app)
        {
            var profile = app.Finding;
            string body = "Démarrage " + app.Status.ToLowerInvariant() + "  ·  " + profile.Label + "\n" +
                          profile.Explanation + "\n\n" + profile.Identification;
            if (profile.Level == Advice.Unknown && profile.Product != null)
                body += "\n\nSi c’est bien " + profile.Product.Name + "\n" + profile.Product.Description;
            if (!String.IsNullOrWhiteSpace(app.FileVersion))
                body += (app.Task == null ? "\n\nVersion  " : "\n\nVersion du paquet  ") + app.FileVersion;
            if (Entry.LocalFile(app.FilePath))
                body += "\n" + profile.Signature.Label + "\n" + Data.Protection.Summary(new[] { app });
            if (app.Reason.Length > 0) body += "\n\n" + app.Reason;
            if (app.Alert != null) Dialog("Alerte associée au chemin", body, app, "Sécurité Windows", SecurityCenter);
            else if (picking && HomeTab && app.Editable)
                Dialog("Détails de l’application", body, app, null, null);
            else if (app.Editable)
                Dialog("Détails de l’application", body, app, app.Action + "…", delegate { Ask(app, null); });
            else
                Dialog("Détails de l’application", body, app, app.Task != null && !app.Task.Managed ? "Gérer dans Windows" : "Paramètres Windows", Settings);
            if (profile.Product != null) Link("Source du catalogue ↗", delegate { OpenUrl(profile.Product.Url); }, profile.Product.Url);
            if (app.Alert == null && profile.Stamp.Length != 0 && app.FilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                Link("Consulter VirusTotal…", delegate { Lookup(app); }, "Vérifier l’empreinte SHA-256 avec ton accord");
        }

        private void Link(string title, Action run, string tip)
        {
            var link = new Button { Content = title, FontSize = 13, ToolTip = tip,
                Foreground = (System.Windows.Media.Brush)Window.FindResource("Accent") };
            link.Click += delegate(object sender, RoutedEventArgs e) { e.Handled = true; CloseDialog(); run(); };
            Find<WrapPanel>("Links").Children.Add(link);
            Show("Links", true);
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Dialog("Ouverture impossible", ex.Message, null, null, null); }
        }

        private void SecurityCenter() { OpenUrl("windowsdefender:"); }

        private void Protection()
        {
            if (Data == null) return;
            Dialog("Informations de sécurité", Data.Protection.Summary(Data.Apps) +
                ".\n\nNiftyOpti compare les chemins aux alertes actives accessibles dans Microsoft Defender. Il ne lance pas d’analyse antivirus et ne vérifie pas les cibles des raccourcis." +
                "\n\n« À vérifier » signale un indice local, par exemple un nom de document suivi de .exe. Seule une détection de Defender peut déclencher une alerte Defender dans NiftyOpti." +
                "\n\nUne signature valide identifie le signataire. Ni cette signature ni l’absence d’alerte ne garantissent qu’un fichier est sain." +
                "\n\nLa fiche d’un exécutable local propose une recherche facultative sur VirusTotal par empreinte SHA-256.", null, "Sécurité Windows", SecurityCenter);
        }

        private void Lookup(Entry app)
        {
            Dialog("Partager l’empreinte avec VirusTotal ?", "Avec ton accord, NiftyOpti calculera l’empreinte SHA-256 du fichier et ouvrira son rapport dans ton navigateur." +
                   "\n\nVirusTotal recevra l’empreinte et les informations de connexion du navigateur. La recherche peut devenir publique et révéler l’usage de ce logiciel. Le fichier et son chemin ne seront pas envoyés." +
                   "\n\nUn rapport absent ou sans alerte ne garantit pas la fiabilité du fichier.", app, "Consulter VirusTotal", delegate { HashAndOpen(app); });
        }

        private async void HashAndOpen(Entry app)
        {
            Busy(true);
            try
            {
                string hash = await Task.Run(delegate {
                    if (Finding.FileStamp(app.FilePath) != app.Finding.Stamp) throw Source.Changed();
                    using (var stream = File.OpenRead(app.FilePath)) return Signature.Digest(stream);
                });
                OpenUrl("https://www.virustotal.com/gui/file/" + hash);
            }
            catch (Exception ex) { Dialog("Lecture impossible", ex.Message, null, null, null); }
            finally { Busy(false); }
        }

        private void Settings()
        {
            try
            {
                openedSettings = true;
                Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true });
            }
            catch (Exception)
            {
                openedSettings = false;
                Dialog("Paramètres Windows", "Ouvre les paramètres de Windows, puis sélectionne Applications > Démarrage.", null, null, null);
            }
        }

        private void Library()
        {
            Dialog("Base de connaissances", "", null, null, null);
            Find<Border>("DialogCard").VerticalAlignment = VerticalAlignment.Stretch;
            Find<Border>("DialogCard").MaxHeight = 688;
            Show("DialogScroll", false);
            Show("LibraryView", true);
            var search = Find<TextBox>("LibraryQuery");
            if (search.Text.Length == 0) FilterLibrary();
            else search.Clear();
            search.Focus();
        }

        private void FilterLibrary()
        {
            string query = Find<TextBox>("LibraryQuery").Text.Trim();
            var catalog = Knowledge.Local;
            var results = catalog.All.Where(item => AppRow.Contains(item.Name, query) ||
                AppRow.Contains(item.Target, query) || AppRow.Contains(item.Signer ?? "", query) ||
                AppRow.Contains(item.Guidance, query) || AppRow.Contains(item.Description, query))
                .OrderBy(item => item.Name).ToList();
            Text("LibraryCount", results.Count + " / " + (catalog.FileCount + catalog.FamilyCount));
            Show("LibraryHint", query.Length == 0);
            Show("NoProducts", results.Count == 0);
            Find<ItemsControl>("Products").ItemsSource = results;
            Find<ScrollViewer>("LibraryScroll").ScrollToTop();
        }

        private void Report()
        {
            if (Data == null) return;
            int tasks = Data.Apps.Count(x => x.Task != null);
            int files = Data.Apps.Count(x => x.Source.IsFolder);
            var catalog = Knowledge.Local;
            string report = Data.Apps.Count + " entrées détectées, dont " + Data.Apps.Count(x => x.Editable) +
                " modifiables dans NiftyOpti.\n\nRegistre (Run)    " + (Data.Apps.Count - tasks - files) +
                "\nDossiers Démarrage    " + files + "\nApplications Windows (MSIX/AppX)    " + tasks +
                "\n\nCatalogue local v" + catalog.Version + "  ·  " + (catalog.FileCount + catalog.FamilyCount) + " fiches" +
                "\nEntrées reconnues    " + Data.Apps.Count(x => !x.Finding.NeedsReview) +
                "\nÀ examiner    " + Data.Apps.Count(x => x.Finding.NeedsReview) +
                "\nAlertes Defender    " + (Data.Protection.Available ? Data.Apps.Count(x => x.Alert != null).ToString() : "Indisponibles") +
                "\nÉtats inconnus    " + Data.Apps.Count(x => !x.Enabled.HasValue) +
                "\nCibles non identifiées    " + Data.Apps.Count(x => x.Unresolved) +
                "\nFichiers introuvables    " + Data.Apps.Count(x => x.Missing) +
                "\nSignatures intégrées vérifiées    " + Data.Apps.Count(x => x.Finding.Signature.Valid) +
                "\n\nLe filtre « À examiner » regroupe les entrées non identifiées, les fichiers absents, les indices à vérifier et les alertes. Clique sur une ligne pour en connaître la raison.";
            if (Data.Errors.Count > 0) report += "\n\nÉléments non lus\n" + String.Join("\n", Data.Errors.Take(10));
            Dialog("Analyse du démarrage", report, null, "Paramètres Windows", Settings);
            Link("Consulter le catalogue", Library, "Fiches des applications connues");
        }

        private void License()
        {
            using (var stream = typeof(Desktop).Assembly.GetManifestResourceStream("LICENSE"))
            using (var reader = new StreamReader(stream))
            {
                Dialog("Licence de NiftyOpti", "© 2026 " + Release.Company +
                    "\nGNU GPL version 3 uniquement (GPL-3.0-only).\nCe logiciel est distribué sans garantie.\n\n" +
                    reader.ReadToEnd().Replace("\f", "\n"), null, null, null);
            }
        }

        private void Help()
        {
            Dialog("NiftyOpti  ·  Aide",
                "Optimiser mon PC propose les lanceurs de jeux connus dont la signature, le chemin et l’entrée correspondent au catalogue. Vérifie la liste puis confirme. Pour choisir toi-même, coche uniquement les démarrages à désactiver." +
                "\n\nL’accueil montre les entrées activées. Clique sur « Voir tout » pour trouver aussi les entrées désactivées en mode avancé. Les applications déjà ouvertes continuent de fonctionner." +
                "\n\n« À examiner » regroupe les cas à clarifier. Une hypothèse sur le rôle d’un fichier n’établit pas son identité. Une entrée inconnue n’est jamais sélectionnée par l’optimisation." +
                "\n\nClique sur une ligne pour voir son fichier et son origine. Un cadenas signale une entrée en lecture seule. Le bouton « Windows » ouvre les paramètres de démarrage, notamment pour les applications du Microsoft Store." +
                "\n\nDans Historique, annule un changement ou choisis « Revenir à l’état initial ». NiftyOpti sauvegarde le démarrage avant ta première modification. Il te montre les réglages qui peuvent être rétablis avant de demander confirmation." +
                "\n\nCtrl + F    Rechercher\nF5             Actualiser la liste\nÉchap      Fermer ou effacer la recherche\n\n" + Credits,
                null, null, null);
            Link("Licence GPLv3", License, "Consulter la licence complète hors ligne");
            Link("Mises à jour", Updates, "Version et mises à jour");
            Link("Catalogue", Library, "Base de connaissances locale");
            const string repository = "https://github.com/NiftyDevelopmentBusinessInc/NiftyOpti";
            Link("GitHub ↗", delegate { OpenUrl(repository); }, repository);
            Link("niftydev.biz ↗", delegate { OpenUrl("https://niftydev.biz/"); }, "Site de NDB");
        }
    }
}
