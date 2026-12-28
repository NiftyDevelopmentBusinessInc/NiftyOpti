// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace NiftyOpti
{
    internal sealed class Change
    {
        internal string Signature, Title, RecordId, Reason, Mode, PointId;
        public string Context { get { return (Mode ?? "Manuel") + "  ·  " + (Reason ?? "État enregistré avant la modification."); } }
        internal DateTime TimeUtc;
        internal byte[] Before, After, Original;
        internal bool IsUndo, Pending;
        internal Entry Current;

        public string Name { get { return Current == null ? Title : Current.Name; } }
        public string When { get { return TimeUtc.ToLocalTime().ToString("dd/MM/yyyy   HH:mm:ss"); } }
        public string Operation
        {
            get
            {
                string action = Approval.IsOn(After) == true ? "Démarrage activé" : "Démarrage désactivé";
                return (IsUndo ? "Annulation  ·  " : "") + action;
            }
        }
        public bool CanUndo { get { return Current != null && Current.Editable && Approval.Same(Current.Data, After); } }

        internal static string Encode(byte[] data) { return data == null ? "-" : Convert.ToBase64String(data); }
        internal static byte[] Decode(XAttribute attr)
        {
            string value = (string)attr;
            return value == "-" ? null : Convert.FromBase64String(value);
        }

        internal void Save(string filename)
        {
            var item = new XElement("change",
                new XAttribute("utc", TimeUtc), new XAttribute("signature", Signature),
                new XAttribute("name", Title), new XAttribute("undo", IsUndo),
                new XAttribute("reason", Reason ?? ""), new XAttribute("mode", Mode ?? "Manuel"),
                new XAttribute("before", Encode(Before)), new XAttribute("after", Encode(After)));
            if (PointId != null) item.Add(new XAttribute("point", PointId), new XAttribute("original", Encode(Original)));
            using (var stream = new FileStream(filename, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                item.Save(stream);
                stream.Flush(true);
            }
        }

        internal static Change Load(string filename)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 65536 };
            XElement item;
            using (var reader = XmlReader.Create(filename, settings)) item = XElement.Load(reader);
            var change = new Change {
                RecordId = Path.GetFileNameWithoutExtension(filename),
                TimeUtc = (DateTime)item.Attribute("utc"), Signature = (string)item.Attribute("signature"),
                Title = (string)item.Attribute("name"), IsUndo = (bool)item.Attribute("undo"),
                Reason = (string)item.Attribute("reason"), Mode = (string)item.Attribute("mode"),
                Before = Decode(item.Attribute("before")), After = Decode(item.Attribute("after")),
                Pending = Path.GetExtension(filename) == ".pending"
            };
            change.PointId = (string)item.Attribute("point");
            change.Original = change.PointId == null ? change.Before : Decode(item.Attribute("original"));
            if (item.Name != "change" || String.IsNullOrEmpty(change.Signature) || String.IsNullOrEmpty(change.Title)
                || !Approval.Standard(change.Before) || !Approval.Standard(change.After)
                || !Approval.Standard(change.Original) || Approval.Same(change.Before, change.After)
                || (Approval.IsOn(change.Before) == Approval.IsOn(change.After) && !change.IsUndo && change.Mode != RestorePlan.Mode))
                throw new InvalidDataException("Historique invalide.");
            return change;
        }
    }

    internal sealed partial class History
    {
        private readonly string directory;
        private readonly Source[] locations;
        internal History(string path, Source[] sources) { directory = path; locations = sources; }

        internal List<Change> Read(List<Entry> apps, List<string> errors)
        {
            var result = new List<Change>();
            try
            {
                if (!Directory.Exists(directory)) return result;
                var latest = new HashSet<string>();
                foreach (string path in Directory.GetFiles(directory, "change-*").OrderByDescending(x => x, StringComparer.Ordinal))
                {
                    if (!path.EndsWith(".xml") && !path.EndsWith(".pending")) continue;
                    try
                    {
                        Change item = Change.Load(path);
                        Entry app = apps.FirstOrDefault(x => x.Signature == item.Signature && x.Personal);
                        if (item.Pending && (app == null || !Approval.Same(app.Data, item.After))) continue;
                        if (latest.Add(item.Signature)) item.Current = app;
                        result.Add(item);
                    }
                    catch (Exception) { errors.Add("Une ligne de l’historique est illisible."); }
                }
            }
            catch (Exception e) { errors.Add("Historique — " + e.Message); }
            return result;
        }

        internal void Apply(Entry app, Change undo, string mode = "Mode avancé")
        {
            Write(app, undo, mode, null);
        }

        private void Write(Entry app, Change undo, string mode, RestoreItem restore)
        {
            if (!locations.Contains(app.Source) || !app.Editable ||
                (undo != null && (!undo.CanUndo || undo.Current != app || undo.Signature != app.Signature)))
                throw Source.Changed();
            Directory.CreateDirectory(directory);
            // Serialize edits across NiftyOpti windows. Recheck the entry after writing the backup.
            using (var guard = new FileStream(Path.Combine(directory, "edit.lock"), FileMode.OpenOrCreate,
                                               FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                if (!app.Matches(app.Source.Read(app.Key))) throw Source.Changed();
                var issues = new List<string>();
                var inspected = new List<Entry>();
                if (!File.Exists(Path.Combine(directory, InitialPoint.Filename)))
                {
                    // Pending records from an older build are only recoverable if their
                    // final state is still present. Reconcile all of them before capture.
                    foreach (var source in locations.Where(s => s.Personal && s != Source.Packages))
                        source.Scan(inspected, issues);
                    if (issues.Count != 0) throw new IOException("Lecture incomplète des réglages à sauvegarder. " + issues.First());
                }
                else inspected.Add(app);
                var changes = Read(inspected, issues);
                if (issues.Count > 0) throw new InvalidDataException("Historique illisible. Aucune modification effectuée.");
                var previous = changes.Where(c => c.Signature == app.Signature).ToList();
                var last = previous.FirstOrDefault();
                if (undo != null || restore != null)
                {
                    var expected = undo ?? restore.Last;
                    if (last == null || last.RecordId != expected.RecordId || !last.CanUndo ||
                        !Approval.Same(last.Before, expected.Before) || !Approval.Same(last.After, expected.After))
                        throw Source.Changed();
                }
                var point = InitialPoint.Open(directory, changes);
                if (!point.Saved) point.Capture(directory, inspected, app);
                byte[] original = point.Original(app.Signature, previous.LastOrDefault(), app.Data);
                if (restore != null && !Approval.Same(restore.Target, original)) throw Source.Changed();
                byte[] target = restore != null ? original : undo == null ? Approval.For(app.Enabled == false) : undo.Before;
                var item = new Change { TimeUtc = DateTime.UtcNow, Before = app.Data, After = target,
                    PointId = point.Id, Original = original,
                    Title = app.Name, Signature = app.Signature, IsUndo = undo != null,
                    Mode = undo == null ? mode : "Restauration",
                    Reason = restore != null ? "Réglage d’origine rétabli." : undo != null ? "Retour au réglage précédent." :
                        app.Finding == null ? "Choix individuel." : app.Finding.Explanation };
                string path = Path.Combine(directory, "change-" + item.TimeUtc.Ticks.ToString("D19") + "-" + Guid.NewGuid().ToString("N"));
                item.Save(path + ".pending");
                try { app.Source.Set(app, target, undo != null || restore != null); }
                catch
                {
                    // A late I/O error can occur after a successful registry write.
                    // Keep the backup if a change may have taken effect.
                    try
                    {
                        if (app.Matches(app.Source.Read(app.Key))) File.Delete(path + ".pending");
                    }
                    catch (Exception) { }
                    throw;
                }
                try { File.Move(path + ".pending", path + ".xml"); }
                catch (IOException) { /* Read() also recovers a matching pending backup. */ }
            }
        }
    }
}
