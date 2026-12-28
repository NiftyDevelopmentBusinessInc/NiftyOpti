// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NiftyOpti
{
    internal sealed class Batch
    {
        internal readonly List<string> Applied = new List<string>();
        internal readonly List<string> Skipped = new List<string>();
        internal static Batch Execute(IEnumerable<Entry> selected, bool automatic, History history)
        {
            var report = new Batch();
            Defender protection = Defender.Read();
            foreach (var original in selected)
            {
                try
                {
                    if (original.Enabled != true || !original.Editable || (automatic && !original.Finding.Automatic))
                        throw new InvalidOperationException("Entrée non admissible.");
                    Entry live = original.Source.Read(original.Key);
                    if (!original.Matches(live)) throw Source.Changed();
                    live.Describe();
                    live.Finding = Finding.Inspect(live, protection);
                    if (!live.Editable || live.Missing != original.Missing || live.Finding.Stamp != original.Finding.Stamp ||
                        live.Finding.Signature.Subject != original.Finding.Signature.Subject ||
                        (automatic && !live.Finding.Automatic)) throw Source.Changed();
                    history.Apply(live, null, automatic ? "Optimisation" : "Choix individuel");
                    report.Applied.Add(live.Name + "  ·  " + live.Finding.Explanation);
                }
                catch (Exception ex) { report.Skipped.Add(original.Name + "  ·  " + ex.GetBaseException().Message); }
            }
            return report;
        }

        internal string Summary()
        {
            return (Applied.Count == 0 ? "Aucune désactivation confirmée." :
                "Démarrage désactivé à la prochaine connexion\n\n" + String.Join("\n\n", Applied)) +
                (Skipped.Count == 0 ? "" : "\n\nÀ vérifier\n\n" + String.Join("\n\n", Skipped)) +
                "\n\nAucune application désinstallée. L’historique permet d’annuler une modification ou de revenir à l’état initial.";
        }
    }

    internal partial class Desktop
    {
        private bool picking, busy;
        private List<AppRow> active = new List<AppRow>();
        private bool HomeTab { get { return Checked("HomeTab"); } }
        private void HomeView()
        {
            Show("SearchBar", !HomeTab);
            Show("AdvancedList", !HomeTab);
            Show("Home", HomeTab);
            Show("StartActions", HomeTab && !picking);
            Show("Artwork", HomeTab && !picking && Find<System.Windows.Controls.Image>("Artwork").Source != null);
            Show("HomeSummary", HomeTab);
            Show("SeeAll", HomeTab && !picking && Data != null);
            Show("Report", !HomeTab);
            Show("Protection", HomeTab);
            Show("SettingsLink", !HomeTab);
            Show("LibraryLink", !HomeTab && !historyTab);
            Show("UpdateButton", HomeTab);
            Show("CreditsLink", HomeTab);
            if (!HomeTab) return;

            Text("Heading", picking ? "Démarrage personnalisé" : "Que lancer au démarrage ?");
            Text("Subtitle", "Lecture des applications…");
            Show("ReviewActions", picking);
            if (Data == null) return;
            active = Data.Rows.Where(x => x.Active).OrderByDescending(x => x.App.Alert != null)
                .ThenByDescending(x => x.App.Finding.Automatic).ThenBy(x => !x.Editable).ThenBy(x => x.App.Name).ToList();
            var items = Find<ItemsControl>("HomeRows");
            items.ItemsSource = null;
            foreach (var row in active)
            {
                row.SelectionChanged = null;
                row.PickVisibility = picking ? Visibility.Visible : Visibility.Collapsed;
                row.Chosen = false;
                row.SelectionChanged = SelectionCount;
            }
            items.ItemsSource = active;
            SelectionCount();
            Find<ScrollViewer>("HomeScroll").ScrollToTop();
            int suggestions = active.Count(x => x.App.Finding.Automatic);
            string summary = active.Count + (active.Count > 1 ? " activées sur " : " activée sur ") + Data.Apps.Count;
            if (Data.Errors.Count > 0) summary += "  ·  Analyse partielle";
            else if (suggestions > 0) summary += "  ·  " + suggestions + (suggestions > 1 ? " suggestions" : " suggestion");
            Text("Subtitle", picking ? "Coche les applications à désactiver au démarrage." : summary);
            Find<Button>("SummaryLink").ToolTip = "Détails de l’analyse  ·  " + Data.Checked.ToString("HH:mm:ss");
            Find<Button>("Protection").ToolTip = Data.Protection.Summary(Data.Apps);
            Text("DefenderText", Data.Apps.Any(x => x.Alert != null) ? "Alerte Defender" :
                !Data.Protection.Available ? "Defender indisponible" : !Data.Protection.RealTime ?
                "Defender inactif" : "Microsoft Defender");
            Find<TextBlock>("DefenderGlyph").Foreground = Data.Apps.Any(x => x.Alert != null) ? Brushes.Salmon :
                !Data.Protection.Available || !Data.Protection.RealTime ? Brushes.Orange :
                new SolidColorBrush(Color.FromRgb(129, 210, 188));
            Show("HomeEmpty", active.Count == 0);
            Text("HomeEmpty", Data.Errors.Count > 0 ? "Lecture partielle. Consulte le bilan de l’analyse." : "Aucun démarrage actif détecté dans ces emplacements.");
            Find<Button>("Manual").IsEnabled = active.Any(x => x.Editable);
        }

        private void SelectionCount()
        {
            int n = active.Count(x => x.Chosen);
            Text("ChosenCount", n + (n > 1 ? " démarrages sélectionnés" : " démarrage sélectionné"));
            Find<Button>("ApplyPicked").IsEnabled = n > 0;
        }

        private void Choose(bool manual)
        {
            picking = manual;
            HomeView();
        }

        private void Preview(bool automatic)
        {
            if (Data == null || refreshing || busy) return;
            var selected = active.Where(row => automatic ? row.App.Finding.Automatic : row.Chosen)
                .Select(x => x.App).ToArray();
            if (selected.Length == 0)
            {
                Dialog("Aucune désactivation recommandée",
                    "Aucun lanceur de jeux actif ne répond aux critères. Aucun réglage n’a changé." +
                    (Data.Errors.Count > 0 ? "\n\nL’analyse est partielle. Consulte le bilan pour en savoir plus." : "") +
                    "\n\nLe mode avancé permet de choisir toi-même.",
                    null, "Mode avancé", delegate { Find<RadioButton>("StartupTab").IsChecked = true; });
                return;
            }
            string header = automatic ? "NiftyOpti propose de différer le lancement de ces applications reconnues." : "Tu as choisi les applications suivantes.";
            Dialog("Confirmer la désactivation", header + "\n\n" +
                String.Join("\n\n", selected.Select(x => x.Name + "  ·  " + x.Finding.Explanation)) +
                "\n\nNiftyOpti sauvegardera les réglages avant modification. Le changement prendra effet à la prochaine connexion. Tu pourras revenir à l’état initial dans l’historique.",
                null, "Désactiver (" + selected.Length + ")", delegate { RunBatch(selected, automatic); });
        }

        private async void RunBatch(Entry[] selected, bool automatic)
        {
            if (busy) return;
            Busy(true);
            try
            {
                var report = await Task.Run(() => Batch.Execute(selected, automatic, log));
                picking = false;
                Display(await Task.Run(() => new Inventory(sources, log)));
                Dialog("Bilan de l’optimisation", report.Summary(), null, "Voir l’historique",
                    delegate { historyQuery = ""; Find<RadioButton>("HistoryTab").IsChecked = true; });
            }
            catch (Exception ex)
            {
                Dialog("Vérifie l’historique", "Certaines modifications peuvent avoir été enregistrées. " +
                    ex.GetBaseException().Message, null, null, null);
            }
            finally { Busy(false); }
        }

        private void Busy(bool value)
        {
            busy = value;
            foreach (var name in new[] { "Tabs", "Page", "Help" }) Find<UIElement>(name).IsEnabled = !value && !Modal;
            Window.Cursor = value ? System.Windows.Input.Cursors.Wait : null;
        }
    }
}
