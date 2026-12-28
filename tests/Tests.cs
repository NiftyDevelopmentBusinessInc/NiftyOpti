// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NiftyOpti
{
    internal static class Tests
    {
        private static int checks;
        private static readonly string root = @"Software\NiftyOptiTest-" + Guid.NewGuid().ToString("N");
        private static readonly string temp = Path.Combine(Path.GetFullPath(".build"), "Test-" + Guid.NewGuid().ToString("N"));
        private static readonly string folder = Path.Combine(temp, "Startup");
        private static readonly string logs = Path.Combine(temp, "Logs");
        private static readonly Source run = new Source(true, root, null);
        private static readonly Source files = new Source(true, root, folder);
        private static readonly Source[] isolated = new[] { run, files };
        private static readonly History history = new History(logs, isolated);
        private static readonly string exe = Path.GetFullPath(@".build\Tests.exe");
        private static readonly string command = "\"" + exe + "\" /private-argument";
        private static void Check(bool success, string label)
        {
            if (!success) throw new Exception("Test failed: " + label);
            Console.WriteLine("OK  " + label);
            checks++;
        }
        private static void Rejected(Action operation, string label)
        {
            bool refused = false;
            try { operation(); }
            catch (InvalidOperationException) { refused = true; }
            Check(refused, label);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                Directory.CreateDirectory(folder);
                KnowledgeChecks();
                Engine();
                PackageChecks();
                UpdateChecks();
                RecoveryChecks();
                Interface(args.Contains("--isolated"));
                Console.WriteLine(checks + " checks passed.");
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex.ToString()); return 1; }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(root, false);
                if (Directory.Exists(temp) && Path.GetDirectoryName(temp) == Path.GetFullPath(".build"))
                    Directory.Delete(temp, true);
            }
        }

        private static Entry Sample(string file)
        {
            var item = new Entry { Source = run, FilePath = file, Key = "Exemple", Name = "Exemple", Publisher = "Inconnu" };
            item.Finding = Finding.Inspect(item, new Defender());
            return item;
        }

        private static void KnowledgeChecks()
        {
            var catalog = Knowledge.Local;
            Console.WriteLine("Catalog v{0}: {1} executables, {2} package families", catalog.Version, catalog.FileCount, catalog.FamilyCount);
            Check(catalog.FileCount >= 79 && catalog.FamilyCount >= 10, "load local knowledge without external files");
            Check(catalog.All.All(p => p.Description.Length > 20 && p.Url.StartsWith("https://") &&
                p.Category.Length > 0 && p.Name.Length > 0), "catalog record explanations and sources");
            var auto = catalog.All.Where(p => p.Recommendation == Advice.Suggest).ToList();
            Check(auto.Count == 5 && auto.All(p => p.PathEnd != null && p.StartupKey != null && p.File != null),
                  "only the five vetted launchers can be proposed");
            Check(catalog.All.Where(p => p.File != null).All(p => catalog.Find(new Entry {
                FilePath = @"C:\Example" + (p.Suffix ?? @"\" + p.File.ToUpperInvariant()) }) == p),
                "all executable keys resolve with case insensitive names");
            Check(Sample(Path.Combine(temp, "Update.exe")).Finding.Product == null &&
                Sample(Path.Combine(temp, "Discord", "Update.exe")).Finding.Product.Name == "Discord" &&
                Sample(Path.Combine(temp, "Launcher.exe")).Finding.Product == null, "avoid generic name collisions");
            var file = Sample(Path.Combine(temp, "ExampleUpdater.exe"));
            Check(file.Finding.Level == Advice.Unknown && file.Finding.Identification.Contains("hypothèse") &&
                file.Finding.Explanation.Contains("mises à jour") && !file.Finding.Automatic, "infer possible role without recommending changes");
            Check(Sample(Path.Combine(temp, "ExampleAsync.exe")).Finding.Identification == "Hors catalogue",
                "avoid async/sync false match");
            var plain = Sample(exe);
            Check(plain.Finding.Level == Advice.Unknown && !plain.Finding.PotentiallyUnwanted && plain.Alert == null &&
                plain.Finding.NeedsReview && !plain.Finding.Automatic, "unknown unsigned file alone is not a detection");
            var copy = Path.Combine(temp, "firefox.exe");
            File.Copy(exe, copy);
            var lookalike = Sample(copy);
            Check(lookalike.Finding.Level == Advice.Unknown && lookalike.Finding.Product.Name == "Firefox" &&
                lookalike.Finding.Identification.Contains("nom seulement") && !lookalike.Finding.Automatic,
                "matching a catalog filename alone is insufficient");
            Check(new AppRow(lookalike).HasText("Web"), "search by category");
            var doubleExtension = Sample(Path.Combine(temp, "Facture.pdf.exe"));
            Check(doubleExtension.Finding.Level == Advice.Review && doubleExtension.Finding.Identification.Contains("document") &&
                doubleExtension.Alert == null && !doubleExtension.Finding.Automatic, "document-like name is a clue, not a Defender result");
            var tempFile = Sample(Path.Combine(Path.GetTempPath(), "ExampleLauncher.exe"));
            Check(tempFile.Finding.Level == Advice.Review && tempFile.Finding.Identification.Contains("temporaire") &&
                !tempFile.Finding.PotentiallyUnwanted && !tempFile.Finding.Automatic, "temporary location is a local review hint");
            var fake = new Defender();
            fake.Add("PUA:Win32/Example", new[] { "file:_" + copy });
            lookalike.Finding = Finding.Inspect(lookalike, fake);
            Check(lookalike.Finding.Level == Advice.Alert && lookalike.Finding.PotentiallyUnwanted &&
                !lookalike.Editable && !lookalike.Finding.Automatic, "Defender PUA overrides name matches and blocks changes");
            string item = "<product file='Test.exe' signer='Example' name='Example' category='Test' advice='Choose' source='https://example.org/'>Texte</product>";
            foreach (var invalid in new[] { item + item, item.Replace("Choose", "Suggest"), item.Replace("https://", "file:///"),
                item.Replace("Test.exe", @"bad\test.exe"), item.Replace("signer=", "invalid=") })
            {
                bool refused = false;
                var xml = "<knowledge version='1'>" + invalid + "</knowledge>";
                using (var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)))
                    try { new Knowledge(stream); } catch (InvalidDataException) { refused = true; }
                Check(refused, "reject malformed, duplicate or unsafe records");
            }
            var local = Path.Combine(temp, "Local");
            string previous = Path.Combine(local, "GrandHelp", "Historique");
            string current = Path.Combine(local, "NiftyOpti", "Historique");
            Check(Program.HistoryFolder(local) == current, "new NiftyOpti history directory");
            Directory.CreateDirectory(previous);
            Check(Program.HistoryFolder(local) == previous, "preserve access to previous history");
            Directory.CreateDirectory(current);
            Check(Program.HistoryFolder(local) == current, "prefer current history when both exist");
        }

        private static void Engine()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(run.RunKey))
            {
                key.SetValue("Entrée A", command);
                key.SetValue("Entrée B", exe + " --normal");
                key.SetValue("Compteur", "1234");
                key.SetValue("Identifiant", Guid.NewGuid().ToString());
                key.SetValue("Inconnue", command);
                key.SetValue("Absente", Path.Combine(temp, "Missing.exe"));
                key.SetValue("Système", command);
            }
            using (var flags = Registry.CurrentUser.CreateSubKey(run.ApprovalPath))
            {
                flags.SetValue("Inconnue", new byte[] { 2, 0 });
                flags.SetValue("Absente", Approval.For(false));
                var special = new byte[12]; special[0] = 6;
                flags.SetValue("Système", special);
                flags.SetValue("Entrée B", Approval.For(false));
                flags.SetValue("Orpheline", Approval.For(true));
            }
            File.WriteAllText(Path.Combine(folder, "desktop.ini"), "");
            File.WriteAllText(Path.Combine(folder, "Exemple.lnk"), "sample");
            var snapshot = new Inventory(isolated, history);
            Check(snapshot.Apps.Count == 8 && !snapshot.Errors.Any(), "ignore orphaned flags and desktop.ini");
            Check(snapshot.Apps.Count(x => x.Unresolved && x.FilePath == "" && !x.Editable &&
                x.Finding.Level == Advice.Unresolved && !x.Finding.Automatic) == 2, "show counters and IDs without exposing their values");
            Check(!Directory.Exists(logs), "read-only inventory");
            Check(Entry.Executable(command) == exe && Entry.Executable(exe + " --flag") == exe, "paths with spaces and arguments");
            Check(!Entry.LocalFile(@"\\server\share\app.exe"), "skip metadata for UNC targets");
            var app = snapshot.Apps.Single(x => x.Key == "Entrée A");
            Check(app.Enabled == true && app.Editable && app.Data == null, "default approval");
            Check(snapshot.Apps.Single(x => x.Key == "Inconnue").Enabled == null, "malformed state is unknown");
            foreach (var item in snapshot.Apps.Where(x => x.Unresolved || x.Key == "Inconnue" || x.Key == "Absente" || x.Key == "Système"))
                Rejected(() => history.Apply(item, null), "block editing " + item.Key);

            history.Apply(app, null);
            var disabled = run.Read(app.Key);
            Check(disabled.Enabled == false && disabled.Data.Length == 12 && BitConverter.ToInt64(disabled.Data, 4) > 0, "disable and verify timestamp");
            Rejected(() => history.Apply(app, null), "reject stale snapshot");
            var changes = new Inventory(isolated, history).Changes;
            Check(changes.Count == 1 && changes[0].CanUndo, "persistent undo");
            Check(Directory.GetFiles(logs, "*.xml").All(f => !File.ReadAllText(f).Contains("private-argument")), "do not log arguments");
            history.Apply(changes[0].Current, changes[0]);
            Check(run.Read(app.Key).Data == null, "restore originally absent flag");
            using (var key = Registry.CurrentUser.OpenSubKey(run.RunKey))
                Check((string)key.GetValue(app.Key) == command, "preserve Run value");
            var b = snapshot.Apps.Single(x => x.Key == "Entrée B");
            history.Apply(b, null);
            Check(run.Read(b.Key).Enabled == true, "enable previous disabled state");
            Change undo = new Inventory(isolated, history).Changes.First(x => x.Signature == b.Signature);
            history.Apply(undo.Current, undo);
            Check(Approval.Same(run.Read(b.Key).Data, b.Data), "restore original bytes including timestamp");
            var file = snapshot.Apps.Single(x => x.Source == files);
            history.Apply(file, null);
            Check(files.Read(file.Key).Enabled == false && File.ReadAllText(file.FilePath) == "sample", "preserve Startup folder shortcut");
            File.AppendAllText(file.FilePath, "changed");
            Check(!new Inventory(isolated, history).Changes.Single(x => x.Signature == file.Signature).CanUndo, "do not undo a replaced shortcut");
            using (var key = Registry.CurrentUser.OpenSubKey(run.RunKey, true))
                key.SetValue(b.Key, command + " /different");
            Rejected(() => history.Apply(b, null), "reject replaced Run command");
            var changed = new Inventory(isolated, history).Apps.Single(x => x.Key == b.Key);
            history.Apply(changed, null);
            var latest = new Inventory(isolated, history).Changes.First(x => x.Signature == changed.Signature);
            var record = Path.Combine(logs, latest.RecordId);
            File.Move(record + ".xml", record + ".pending");
            var pending = new Inventory(isolated, history).Changes.First(x => x.Signature == changed.Signature);
            Check(pending.Pending && pending.CanUndo, "recover unfinished log when approval was saved");
            using (var flags = Registry.CurrentUser.OpenSubKey(run.ApprovalPath, true))
                flags.SetValue(b.Key, b.Data);
            Rejected(() => history.Apply(pending.Current, pending), "do not undo a change already reversed externally");
            Check(!new Inventory(isolated, history).Changes.Any(x => x.Signature == changed.Signature),
                  "ignore unfinished record when Windows has a different state");
            File.Move(record + ".pending", record + ".xml");
            Check(!new Inventory(isolated, history).Changes.Single(x => x.Signature == changed.Signature).CanUndo,
                  "archive externally modified state");
            var unavailable = Path.Combine(temp, "Unavailable");
            File.WriteAllText(unavailable, "not a directory");
            bool failed = false;
            try { new History(unavailable, isolated).Apply(app, null); }
            catch (IOException) { failed = true; }
            Check(failed && app.Matches(run.Read(app.Key)), "do not modify startup if backup is unavailable");
            var shortcut = new Inventory(isolated, history).Apps.Single(x => x.Source == files);
            history.Apply(shortcut, null);
            Check(files.Read(shortcut.Key).Enabled == true, "re-enable Startup folder entry");
            using (var flags = Registry.CurrentUser.OpenSubKey(run.ApprovalPath, true))
                flags.SetValue("Inconnue", "invalid value", RegistryValueKind.String);
            Check(!run.Read("Inconnue").Editable, "do not overwrite non-binary data");
        }

        private static void PackageChecks()
        {
            string path = Path.Combine(temp, "AppxManifest.xml");
            var package = new PackageTask.Manifest { Folder = temp, ExternalFolder = folder, Title = "Exemple",
                Family = "Example_fake", FullName = "Example_1.0.0.0_x64__fake", Publisher = "Exemple SAS", Version = "1.0.0.0" };
            File.WriteAllText(path, @"<Package xmlns='urn:appx' xmlns:uap5='urn:uap5' xmlns:d='urn:desktop'>
                <Applications><Application Id='First' Executable='app/main.exe'>
                <uap5:VisualElements DisplayName='Mon application'/>
                <Extensions>
                  <d:Extension Category='windows.startupTask' Executable='bin/steam.exe'>
                    <d:StartupTask TaskId='task0' DisplayName='Lancement' Enabled='true'/>
                  </d:Extension>
                  <uap5:Extension Category='windows.startupTask'>
                    <uap5:StartupTask TaskId='task1' Enabled='true'/>
                    <uap5:StartupTask TaskId='task2' Enabled='false'/>
                    <uap5:StartupTask TaskId='task2'/>
                    <uap5:StartupTask TaskId='notRegistered'/>
                  </uap5:Extension>
                  <Extension Category='unrelated'><StartupTask TaskId='unrelated'/></Extension>
                </Extensions></Application>
                <Application Id='Second' Executable='../outside.exe'><Extensions>
                  <Extension Category='windows.startupTask'>
                    <StartupTask TaskId='task3'/><StartupTask TaskId='task4'/>
                    <StartupTask TaskId='task5'/><StartupTask TaskId='missing'/><StartupTask TaskId='bad'/>
                  </Extension>
                </Extensions></Application></Applications></Package>");
            using (var keys = Registry.CurrentUser.CreateSubKey(root + @"\Tasks"))
            {
                for (int i = 0; i <= 5; i++)
                    using (var k = keys.CreateSubKey("Task" + i)) k.SetValue("State", i);
                using (var k = keys.CreateSubKey("bad")) k.SetValue("State", "2");
                using (var k = keys.CreateSubKey("missing")) { }
                using (var k = keys.CreateSubKey("removed")) k.SetValue("State", 2);
                using (var k = keys.CreateSubKey("unrelated")) k.SetValue("State", 2);
                var tasks = package.Read(keys).ToList();
                Check(tasks.Count == 8 && tasks.Select(x => x.Signature).Distinct().Count() == 8,
                    "multiple tasks per package, ignore stale, duplicate, unrelated and unregistered tasks");
                Check(tasks.Select(x => x.Enabled).SequenceEqual(new bool?[] { false, false, true, false, true, null, null, null }),
                    "use registered StartupTaskState, never manifest defaults or Run flags");
                Check(tasks[0].Name == "Lancement" && tasks[1].Name == "Mon application" && tasks[3].Name == "Exemple",
                    "task, application and package display names");
                Check(tasks[0].FilePath == Path.Combine(folder, @"bin\steam.exe") &&
                    tasks[1].FilePath == Path.Combine(folder, @"app\main.exe") && tasks[3].FilePath == "",
                    "respect external folders, task executable overrides and path boundaries");
                foreach (var item in tasks) item.Finding = Finding.Inspect(item, new Defender());
                Check(tasks.All(x => !x.Editable && !x.Finding.Automatic && x.Finding.Product == null),
                    "package tasks cannot inherit classic rules or be edited directly");
                var row = new AppRow(tasks[2]);
                row.Chosen = true;
                Check(row.HasText("example_fake") && row.HasText("main.exe") && row.HasText("TASK2") && !row.Chosen &&
                    row.WindowsControl && !new AppRow(tasks[4]).WindowsControl, "search tasks and respect policy locks");
                Rejected(() => history.Apply(tasks[2], null), "refuse package history writes");
                Rejected(() => Source.Packages.Set(tasks[2], Approval.For(false)), "refuse classic flags on packaged applications");
                Check(Batch.Execute(new[] { tasks[2] }, false, history).Skipped.Count == 1, "skip package in manual batch");
                using (var k = keys.OpenSubKey("Task2", true)) k.SetValue("State", 1);
                Check(package.Read(keys).Single(x => x.Key == "task2").Enabled == false, "refresh after an external state change");
                File.WriteAllText(path, "<!DOCTYPE Package [<!ENTITY x 'test'>]><Package>&x;</Package>");
                bool refused = false;
                try { package.Read(keys).ToList(); } catch (System.Xml.XmlException) { refused = true; }
                Check(refused, "block DTDs in application manifests");
            }
        }

        private static void UpdateChecks()
        {
            string hash;
            using (var stream = File.OpenRead(exe)) hash = Signature.Digest(stream);
            Check(hash.Length == 64, "local SHA-256");
            var next = Release.Parse("10.2.3\r\n" + hash.ToUpperInvariant());
            Check(next.Digest == hash && next.Filename == "NiftyOpti-10.2.3.exe", "fixed update filename");
            foreach (var bad in new[] { "../2.0.0\n" + hash, "2.0.0\nabc", "2.0.0\n" + hash + "\nhttps://example.org", "65535.0.0\n" + hash })
            {
                bool refused = false;
                try { Release.Parse(bad); } catch (InvalidDataException) { refused = true; }
                Check(refused, "reject malformed update manifest");
            }
            foreach (var test in new[] { "0.1.0\n" + hash, "10.0.0\n" + new string('a',64), "10.2.3\n" + hash })
            {
                bool refused = false;
                using (var stream = File.OpenRead(exe))
                    try { Release.Parse(test).Validate(exe, stream); }
                    catch (InvalidDataException) { refused = true; }
                Check(refused, "refuse downgrade, mismatched digest or unsigned update");
            }
        }

        private static void Pump()
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
        }
        private static void WaitFor(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done() && clock.ElapsedMilliseconds < 15000) { Pump(); Thread.Sleep(20); }
            Pump();
            if (!done()) throw new TimeoutException("Wait for UI.");
        }
        private static Desktop Open(Source[] locations, History log)
        {
            var desktop = new Desktop(locations, log);
            var window = desktop.Window;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Left = -20000;
            window.Top = -20000;
            window.Show();
            WaitFor(() => desktop.Data != null);
            return desktop;
        }
        private static void Screenshot(Desktop desktop, string name)
        {
            Pump();
            var view = desktop.Find<Grid>("Root");
            view.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = File.Create(Path.Combine(".build", name + ".png"))) png.Save(stream);
        }
        private static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T) yield return (T)child;
                foreach (var item in Children<T>(child)) yield return item;
            }
        }
        private static void Press(Desktop desktop, string tag)
        {
            var control = Children<Button>(desktop.Window).First(x => x.IsVisible && (string)x.Tag == tag);
            control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, control));
            Pump();
        }
        private static void RecoveryChecks()
        {
            string key = root + @"\Recovery";
            string dir = Path.Combine(temp, "Recovery");
            string saved = Path.Combine(dir, InitialPoint.Filename);
            string shortcuts = Directory.CreateDirectory(Path.Combine(temp, "RestoreLinks")).FullName;
            var user = new Source(true, key, null);
            var folderSource = new Source(true, key, shortcuts);
            var sources = new[] { user, folderSource };
            var log = new History(dir, sources);
            using (var runKey = Registry.CurrentUser.CreateSubKey(user.RunKey))
            using (var flags = Registry.CurrentUser.CreateSubKey(user.ApprovalPath))
            {
                string example = Path.Combine(temp, "exemple.txt");
                File.WriteAllText(example, "Données de test");
                foreach (var name in new[] { "Courrier", "Musique", "Autre", "Ancienne", "Externe" })
                    runKey.SetValue(name, "\"" + example + "\" /private-argument");
                var disabled = Approval.For(false);
                flags.SetValue("Courrier", disabled);
                File.WriteAllText(Path.Combine(shortcuts, "Jeux.lnk"), "unchanged");
                Func<Inventory> scan = () => new Inventory(sources, log);
                var start = scan();
                Check(!Directory.Exists(dir) && start.Recovery.Items.Count == 0, "opening alone creates no snapshot");
                var picked = start.Apps.Where(a => a.Key == "Jeux.lnk" || a.Key == "Musique").ToArray();
                Check(Batch.Execute(picked, false, log).Applied.Count == 2, "first bulk edit in isolated profile");
                var initial = File.ReadAllText(saved);
                var snapshot = InitialPoint.Open(dir, scan().Changes);
                Check(snapshot.Count == 6 && !initial.Contains("private-argument") && !initial.Contains(example) &&
                    !initial.Contains("Courrier"), "initial backup includes all supported flags and no commands or names");
                Check(snapshot.Original(user.Read("Musique").Signature, null, disabled) == null &&
                    snapshot.Original(folderSource.Read("Jeux.lnk").Signature, null, disabled) == null &&
                    Approval.Same(snapshot.Original(user.Read("Courrier").Signature, null, null), disabled),
                    "one baseline predates the entire batch, including inactive entries");
                log.Apply(start.Apps.First(a => a.Key == "Courrier"), null);
                flags.SetValue("Autre", Approval.For(false));
                log = new History(dir, sources);
                var desktop = Open(sources, log);
                desktop.Find<RadioButton>("HistoryTab").IsChecked = true;
                Pump();
                Check(desktop.Data.Recovery.Items.Count == 3 && desktop.Data.Recovery.Skipped.Count == 0 &&
                    desktop.Find<TextBlock>("HistoryStatus").Text.Contains("Sauvegarde initiale"), "persist restore point across restart");
                Screenshot(desktop, "Sauvegarde");
                desktop.Find<TextBox>("Query").Text = "Jeux";
                Press(desktop, "RestoreInitial");
                WaitFor(() => desktop.Find<Border>("Overlay").IsVisible);
                Check(desktop.Find<Button>("Confirm").Content.ToString().Contains("3") &&
                    desktop.Find<TextBlock>("DialogText").Text.Contains("Réactiver") &&
                    desktop.Find<TextBlock>("DialogText").Text.Contains("Désactiver"), "preview every target regardless of search");
                Screenshot(desktop, "RetourInitial");
                Press(desktop, "Dismiss");
                Check(user.Read("Musique").Enabled == false && user.Read("Courrier").Enabled == true &&
                    scan().Changes.Count == 3, "cancel leaves every startup option and log untouched");
                Press(desktop, "RestoreInitial");
                WaitFor(() => desktop.Find<Border>("Overlay").IsVisible);
                Press(desktop, "Confirm");
                WaitFor(() => desktop.Find<Border>("Overlay").IsVisible);
                Check(desktop.Find<TextBlock>("DialogTitle").Text.Contains("Bilan") &&
                    desktop.Data.Changes.Count(x => x.Mode == RestorePlan.Mode && x.CanUndo) == 3,
                    "restore is recorded and undoable per entry");
                Check(user.Read("Musique").Data == null && folderSource.Read("Jeux.lnk").Data == null &&
                    Approval.Same(disabled, user.Read("Courrier").Data) && user.Read("Autre").Enabled == false,
                    "restore raw bytes and missing flags, leave unedited entries alone");
                Press(desktop, "Dismiss");
                Press(desktop, "RestoreInitial");
                WaitFor(() => desktop.Find<Border>("Overlay").IsVisible);
                Check(!desktop.Find<Button>("Confirm").IsVisible && desktop.Data.Recovery.Unchanged == 3,
                    "a repeat restore is a no-op");
                Press(desktop, "Dismiss");
                desktop.Window.Close();
                var undo = scan().Changes.First(c => c.CanUndo && c.Current.Key == "Musique");
                log.Apply(undo.Current, undo);
                Check(user.Read("Musique").Enabled == false, "undo one restoration");
                log.Apply(scan().Apps.First(a => a.Key == "Musique"), null);
                Check(user.Read("Musique").Data != null && user.Read("Musique").Enabled == true, "explicit approval differs from default");
                var same = scan().Recovery;
                Check(same.Items.Count == 1 && log.Restore(same).Applied.Count == 1 && user.Read("Musique").Data == null,
                    "recover the original implicit value after several toggles");
                runKey.SetValue("Nouvelle", command);
                foreach (var name in new[] { "Nouvelle", "Ancienne", "Externe" })
                    log.Apply(scan().Apps.First(a => a.Key == name), null);
                var stale = scan().Recovery;
                runKey.SetValue("Ancienne", command + " /different");
                var outside = Approval.For(false);
                flags.SetValue("Externe", outside);
                var partial = log.Restore(stale);
                Check(partial.Applied.Count == 1 && partial.Skipped.Count == 2 && user.Read("Nouvelle").Data == null &&
                    user.Read("Ancienne").Enabled == false && Approval.Same(outside, user.Read("Externe").Data),
                    "recover later additions, skip replaced commands and external edits after preview");
                Check(scan().Recovery.Skipped.Count == 2 && File.ReadAllText(saved) == initial, "report conflicts, never replace original backup");
                var current = scan().Apps.First(a => a.Key == "Musique");
                File.WriteAllText(saved, initial.Replace("version=\"1\"", "version=\"2\""));
                bool refused = false;
                try { log.Apply(current, null); } catch (InvalidDataException) { refused = true; }
                Check(refused && scan().Recovery.Problem != null && user.Read("Musique").Data == null,
                    "damaged snapshot blocks edits and recovery");
                File.Move(saved, saved + ".bak");
                refused = false;
                try { log.Apply(current, null); } catch (InvalidDataException) { refused = true; }
                Check(refused && !File.Exists(saved) && user.Read("Musique").Data == null,
                    "missing baseline is never silently recreated over prior history");

                var olderDir = Directory.CreateDirectory(Path.Combine(temp, "Legacy")).FullName;
                var older = new History(olderDir, sources);
                var legacyEntry = user.Read("Autre");
                new Change { Signature = user.Read("Externe").Signature, Before = null, After = outside,
                    TimeUtc = DateTime.UtcNow.AddDays(-1), Title = "Externe" }.Save(Path.Combine(olderDir, "change-2.pending"));
                new Change { Signature = legacyEntry.Signature, Before = null, After = legacyEntry.Data,
                    TimeUtc = DateTime.UtcNow.AddDays(-1), Title = "Autre" }.Save(Path.Combine(olderDir, "change-1.xml"));
                older.Apply(current, null);
                var legacyPlan = new Inventory(sources, older).Recovery;
                Check(legacyPlan.Items.Count == 3 && older.Restore(legacyPlan).Applied.Count == 3 &&
                    user.Read("Autre").Data == null && user.Read("Externe").Data == null,
                    "recover committed and interrupted changes from pre-snapshot history");
            }
        }

        // Never render the user's actual inventory into public documentation.
        private static void DocumentationPreview()
        {
            var none = new Source[0];
            var demo = Open(none, new History(Path.Combine(temp, "Demo"), none));
            demo.Window.Width = 954;
            demo.Window.Height = 556;
            var data = demo.Data;
            Check(data.Apps.Count == 0 && data.Rows.Count == 0, "documentation preview starts from an empty inventory");
            data.Protection.Available = data.Protection.RealTime = true;
            data.Protection.Alerts.Clear();
            var examples = new[] { "Discord", "OneDrive", "Spotify", "Steam", "Stream Deck", "Firefox", "Signal", "OBS Studio" };
            for (int i = 0; i < examples.Length; i++)
            {
                string name = examples[i];
                var record = Knowledge.Local.All.Single(p => p.Name == name);
                var app = new Entry { Name = name, Publisher = record.Category, Key = record.File, Source = run,
                    FilePath = "", Data = Approval.For(i < 5), Finding = new Finding {
                        Level = record.Recommendation, Explanation = record.Description, Identification = record.Category,
                        Automatic = name == "Steam", Signature = new Signature() } };
                data.Apps.Add(app);
                data.Rows.Add(new AppRow(app));
            }
            demo.Display(data);
            Check(demo.Find<ItemsControl>("HomeRows").Items.Count == 5 && data.Changes.Count == 0,
                "render only the sample applications for the README");
            Screenshot(demo, "Demo");
            demo.Window.Close();
        }

        private static void Interface(bool fixturesOnly)
        {
            // With actual sources only navigate, filter and render. No action or history is applied.
            var actual = fixturesOnly ? new Source[0] : Source.Windows();
            if (fixturesOnly) DocumentationPreview();
            var live = Open(actual, new History(Path.Combine(temp, "Empty"), actual));
            Screenshot(live, "Accueil");
            Check(live.Find<RadioButton>("HomeTab").IsChecked == true, "open on home screen");
            string wordmark = String.Concat(live.Find<TextBlock>("Brand").Inlines
                .OfType<System.Windows.Documents.Run>().Select(runText => runText.Text));
            Check(live.Window.Title == "NiftyOpti" && wordmark == live.Window.Title && live.Find<TextBlock>("Suite").Text == "Nifty Suite",
                "match NiftyOpti wordmark, suite and window title");
            Press(live, "Report");
            Check(live.Find<TextBlock>("DialogText").Text.Contains(Knowledge.Local.All.Count() + " fiches"), "show local catalog coverage");
            Screenshot(live, "Bilan");
            Press(live, "Dismiss");
            var logo = live.Find<ContentControl>("Logo").Content;
            Check((typeof(Tests).Assembly.GetManifestResourceNames().Contains("Logo.png") ? logo is Image : logo is Viewbox) &&
                  live.Find<TextBlock>("Heading").Text == "Que lancer au démarrage ?", "show logo and startup heading");
            Check(live.Find<Image>("Artwork").IsVisible == (live.Find<Image>("Artwork").Source != null),
                  "optional artwork takes no space when absent");
            Check(live.Data.Rows.All(x => !x.App.Finding.Automatic || (x.Active && x.Editable && x.App.Finding.Signature.Valid &&
                  x.App.Finding.Level == Advice.Suggest && x.App.Alert == null)), "automatic eligibility");
            live.Window.Width = 820;
            live.Window.Height = 565;
            Screenshot(live, "AccueilPetit");
            Check(live.Find<TextBlock>("Heading").ActualWidth > 0 && live.Find<TextBlock>("Heading").ActualHeight < 38,
                  "keep title on one line at minimum width");
            live.Window.Width = 1080;
            live.Window.Height = 798;
            var known = live.Data.Apps.FirstOrDefault(x => x.Finding.Product != null && x.Finding.Product.Recommendation == Advice.Suggest &&
                         x.Finding.Signature.Valid && x.Finding.Product.PublisherMatches(x.Finding.Signature.Name) &&
                         x.FilePath.EndsWith(x.Finding.Product.PathEnd, StringComparison.OrdinalIgnoreCase));
            Press(live, "SeeAll");
            var rows = live.Find<ItemsControl>("Rows");
            Check(live.Find<RadioButton>("StartupTab").IsChecked == true && rows.Items.Count == live.Data.Apps.Count,
                "open full list from home");
            Console.WriteLine("Found {0} entries, {1} editable, {2} active, {3} scan errors", live.Data.Apps.Count, live.Data.Apps.Count(x => x.Editable), live.Data.Apps.Count(x => x.Enabled == true), live.Data.Errors.Count);
            Check(live.Data.Apps.Where(x => !x.Personal).All(x => !x.Editable), "all machine entries are read only");
            Screenshot(live, "Desktop");
            Press(live, "Library");
            var library = live.Find<ItemsControl>("Products");
            Check(library.IsVisible && library.Items.Count == Knowledge.Local.All.Count(), "browse installed and uninstalled products");
            Screenshot(live, "Catalogue");
            var libraryQuery = live.Find<TextBox>("LibraryQuery");
            libraryQuery.Text = "FIREFOX.exe";
            Pump();
            Check(library.Items.Count == 1 && ((Product)library.Items[0]).Name == "Firefox", "search library by executable");
            libraryQuery.Text = "securite";
            Pump();
            Check(library.Items.Count >= 3, "search library categories without accents");
            libraryQuery.Text = "NiftyOpti-Unknown-Entry";
            Pump();
            Check(library.Items.Count == 0 && live.Find<TextBlock>("NoProducts").IsVisible, "empty library result");
            Press(live, "Dismiss");
            Check(rows.Items.Count == live.Data.Apps.Count && live.Find<TextBox>("Query").Text == "", "library preserves startup filters");
            live.Find<RadioButton>("Review").IsChecked = true;
            Pump();
            int reviewCount = live.Data.Apps.Count(x => x.Finding.NeedsReview);
            Check(rows.Items.Count == reviewCount && live.Find<TextBlock>("ReviewCount").Text == reviewCount.ToString() &&
                rows.Items.Cast<AppRow>().All(row => row.App.Finding.NeedsReview && !row.App.Finding.Automatic), "filter uncertain entries separately");
            Console.WriteLine("Identified: {0}, review: {1}, alerts: {2}, Defender available: {3}", live.Data.Apps.Count - reviewCount,
                reviewCount, live.Data.Apps.Count(x => x.Alert != null), live.Data.Protection.Available);
            Screenshot(live, "AExaminer");
            live.Find<RadioButton>("All").IsChecked = true;
            var packages = live.Data.Rows.Where(x => x.App.Task != null).ToList();
            Console.WriteLine("Packaged tasks: {0}, unresolved values: {1}", packages.Count, live.Data.Apps.Count(x => x.Unresolved));
            Check(packages.All(x => !x.Editable && !x.App.Finding.Automatic), "all live packages are read only");
            var available = packages.FirstOrDefault(x => x.WindowsControl);
            if (available != null)
            {
                var search = live.Find<TextBox>("Query");
                search.Text = "MSIX";
                Pump();
                Check(packages.All(x => rows.Items.Contains(x)), "find all packaged applications by source");
                Screenshot(live, "ApplicationsWindows");
                search.Text = available.App.Task.Family;
                Pump();
                Check(rows.Items.Cast<AppRow>().Contains(available) && Children<Button>(rows).Any(b => b.IsVisible &&
                    (string)b.Tag == "Settings" && b.DataContext == available), "offer Windows startup settings for a package");
                var details = Children<Button>(rows).First(b => b.IsVisible && (string)b.Tag == "Details" && b.DataContext == available);
                details.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, details));
                Pump();
                Check(live.Find<TextBlock>("DialogSub").Text.Contains(available.App.Task.Family) &&
                      live.Find<Button>("Confirm").Content.ToString() == "Gérer dans Windows", "show package identity and Windows action");
                Screenshot(live, "Package");
                Press(live, "Dismiss");
                live.Find<RadioButton>("Off").IsChecked = true;
                live.Find<RadioButton>("HomeTab").IsChecked = true;
                Press(live, "SeeAll");
                Check(rows.Items.Count == live.Data.Apps.Count && search.Text == "" && live.Find<RadioButton>("All").IsChecked == true,
                    "See all resets previous searches and filters");
            }
            live.Find<RadioButton>("On").IsChecked = true;
            Check(rows.Items.Count == live.Data.Apps.Count(x => x.Enabled == true), "enabled filter");
            live.Find<RadioButton>("Off").IsChecked = true;
            Check(rows.Items.Count == live.Data.Apps.Count(x => x.Enabled == false), "disabled filter");
            live.Window.Width = 820;
            live.Window.Height = 565;
            Screenshot(live, "Small");
            Press(live, "Library");
            live.Find<TextBox>("LibraryQuery").Text = "firefox.exe";
            Screenshot(live, "Fiche");
            Press(live, "Dismiss");
            Check(live.Find<Border>("FilterBox").ActualWidth + live.Find<Border>("SearchBox").ActualWidth + 50 <=
                live.Find<Grid>("SearchBar").ActualWidth, "fit four filters at minimum width");
            live.Find<RadioButton>("HistoryTab").IsChecked = true;
            Check(rows.Items.Count == 0, "empty history");
            Pump();
            Press(live, "RestoreInitial");
            WaitFor(() => live.Find<Border>("Overlay").IsVisible);
            Check(!live.Find<Button>("Confirm").IsVisible && !Directory.Exists(Path.Combine(temp, "Empty")),
                "initial state button before first edit is informative and read only");
            Press(live, "Dismiss");
            live.Window.Close();

            var desktop = Open(isolated, history);
            Press(desktop, "Updates");
            Check(desktop.Find<TextBlock>("DialogText").Text.Contains("IA") && desktop.Find<TextBlock>("DialogText").Text.Contains(Release.Company),
                  "credit company and AI in app");
            Screenshot(desktop, "Updates");
            Press(desktop, "Dismiss");
            Press(desktop, "Optimize");
            Check(desktop.Find<TextBlock>("DialogTitle").Text.Contains("Aucune"), "nothing suggested for unknown apps");
            Press(desktop, "Dismiss");
            Press(desktop, "Manual");
            var picks = Children<CheckBox>(desktop.Find<ItemsControl>("HomeRows")).Where(c => c.IsEnabled).ToList();
            Check(picks.Count == 2 && picks.All(c => c.IsChecked == false), "manual starts with no selection");
            foreach (var box in picks) box.IsChecked = true;
            Pump();
            Check(desktop.Find<Button>("ApplyPicked").IsEnabled, "enable selection preview");
            Press(desktop, "ApplyPicked");
            Check(desktop.Find<Button>("Confirm").Content.ToString().Contains("2") && run.Read("Entrée A").Data == null,
                "two-item preview is read only");
            Press(desktop, "Dismiss");
            Press(desktop, "ApplyPicked");
            Press(desktop, "Confirm");
            WaitFor(() => desktop.Find<Border>("Overlay").IsVisible);
            Check(run.Read("Entrée A").Enabled == false && files.Read("Exemple.lnk").Enabled == false, "confirmed bulk changes on test hive");
            Check(desktop.Data.Changes.Count(x => x.Mode == "Choix individuel") == 2, "record reason for every bulk change");
            Press(desktop, "Dismiss");
            foreach (var item in desktop.Data.Changes.Where(x => x.Mode == "Choix individuel")) history.Apply(item.Current, item);
            Press(desktop, "Refresh");
            WaitFor(() => desktop.Find<Button>("Refresh").IsEnabled);
            desktop.Find<RadioButton>("StartupTab").IsChecked = true;
            Pump();
            rows = desktop.Find<ItemsControl>("Rows");
            var query = desktop.Find<TextBox>("Query");
            query.Text = "entree A";
            Pump();
            Check(rows.Items.Count == 1, "search independent of case and accents");
            var dialog = desktop.Find<Border>("Overlay");
            Press(desktop, "Details");
            Check(dialog.IsVisible && desktop.Find<TextBox>("DialogPath").Text == exe, "details show file without arguments");
            var lookup = Children<Button>(desktop.Find<WrapPanel>("Links")).First(x => x.Content.ToString().Contains("VirusTotal"));
            lookup.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, lookup));
            Pump();
            Check(dialog.IsVisible && desktop.Find<TextBlock>("DialogTitle").Text.Contains("empreinte") &&
                  desktop.Find<TextBlock>("DialogText").Text.Contains("publique"), "explicit privacy prompt before VirusTotal lookup");
            Press(desktop, "Dismiss");
            Press(desktop, "Switch");
            Check(dialog.IsVisible && run.Read("Entrée A").Enabled == true, "require confirmation before writing");
            Screenshot(desktop, "Confirmation");
            Press(desktop, "Dismiss");
            Check(!dialog.IsVisible && run.Read("Entrée A").Enabled == true, "cancellation leaves entry unchanged");
            Press(desktop, "Switch");
            Press(desktop, "Confirm");
            WaitFor(() => desktop.Find<Button>("Refresh").IsEnabled);
            Check(run.Read("Entrée A").Enabled == false, "confirmed switch in isolated registry");
            Press(desktop, "GoHistory");
            Screenshot(desktop, "History");
            Press(desktop, "Undo");
            Press(desktop, "Confirm");
            WaitFor(() => desktop.Find<Button>("Refresh").IsEnabled);
            Check(run.Read("Entrée A").Data == null, "UI undo");
            desktop.Find<RadioButton>("StartupTab").IsChecked = true;
            Check(query.Text == "entree A", "remember search when switching tabs");
            Press(desktop, "Clear");
            Press(desktop, "ByName");
            var ordered = rows.Items.Cast<AppRow>().Select(x => x.App.Name).ToArray();
            Check(ordered.SequenceEqual(ordered.OrderBy(x => x)), "sort by app name");
            Press(desktop, "Help");
            Check(dialog.IsVisible, "help dialog opens");
            Check(Children<Button>(desktop.Find<WrapPanel>("Links")).Any(x =>
                  x.Content.ToString() == "GitHub ↗" && (string)x.ToolTip == "https://github.com/NiftyDevelopmentBusinessInc/NiftyOpti"),
                  "help links to the NDB source repository");
            var license = Children<Button>(desktop.Find<WrapPanel>("Links")).Single(x => x.Content.ToString() == "Licence GPLv3");
            license.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, license));
            Pump();
            string terms = desktop.Find<TextBlock>("DialogText").Text;
            Check(terms.Contains("GPL-3.0-only") && terms.Contains("Version 3, 29 June 2007") &&
                terms.Contains("END OF TERMS AND CONDITIONS") && terms.Contains(Release.Company), "full offline GPLv3 license");
            Press(desktop, "Dismiss");
            Press(desktop, "Refresh");
            WaitFor(() => desktop.Find<Button>("Refresh").IsEnabled);
            Check(rows.Items.Count == 8, "refresh after changes");
            desktop.Window.Close();
            var fake = new Defender();
            fake.Add("Test", new [] { "file:_" + exe });
            Entry alert = run.Read("Entrée A");
            Check(Finding.Inspect(alert, fake).Level == Advice.Alert && !alert.Editable, "mark exact Defender match as read only");
            if (known == null) return;
            // Only reuse an installed product as a read-only signature fixture, never touch its actual startup key.
            string title = known.Finding.Product.StartupKey;
            using (var key = Registry.CurrentUser.OpenSubKey(run.RunKey, true))
                key.SetValue(title, "\"" + known.FilePath + "\"");
            var auto = Open(isolated, history);
            Check(auto.Data.Apps.Single(x => x.Key == title).Finding.Automatic, "recognize signed launcher in isolated hive");
            Press(auto, "Optimize");
            Check(auto.Find<Button>("Confirm").Content.ToString().Contains("1") && run.Read(title).Enabled == true, "suggest only recognized launcher");
            Press(auto, "Confirm");
            WaitFor(() => auto.Find<Border>("Overlay").IsVisible);
            Check(run.Read(title).Enabled == false && run.Read("Entrée A").Enabled == true, "apply only selected launcher");
            Check(auto.Data.Changes.First().Mode == "Optimisation" && auto.Data.Changes.First().CanUndo, "automatic action reversible");
            auto.Window.Close();
        }
    }
}
