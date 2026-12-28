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
    // One immutable point for this profile. Store identities and raw approval flags
    // only. Restore always uses a matching entry found in the current inventory.
    internal sealed class InitialPoint
    {
        internal const string Filename = "initial.xml";
        private readonly Dictionary<string, byte[]> flags = new Dictionary<string, byte[]>();
        internal string Id { get; private set; }
        internal DateTime TimeUtc { get; private set; }
        internal bool Saved { get { return Id != null; } }
        internal bool Legacy { get; private set; }
        internal int Count { get { return flags.Count; } }

        internal static InitialPoint Open(string directory, List<Change> changes)
        {
            string path = Path.Combine(directory, Filename);
            var point = new InitialPoint();
            if (File.Exists(path))
            {
                point.Read(path);
                if (changes.Any(c => c.PointId != null && c.PointId != point.Id))
                    throw new InvalidDataException("La sauvegarde initiale et l’historique ne correspondent pas.");
            }
            else if (changes.Count != 0)
            {
                if (changes.Any(c => c.PointId != null))
                    throw new InvalidDataException("La sauvegarde initiale est introuvable. Aucun nouveau point ne la remplacera.");
                // Older versions recorded the before-state of each edit, newest first.
                point.Legacy = true;
                point.TimeUtc = changes.Last().TimeUtc;
                foreach (var c in changes) point.flags[c.Signature] = c.Before;
            }
            return point;
        }

        internal byte[] Original(string signature, Change earliest, byte[] fallback)
        {
            byte[] data;
            if (flags.TryGetValue(signature, out data)) return data;
            // Applications added later keep the state from before their own first edit.
            return earliest == null ? fallback : earliest.Original;
        }

        internal void Capture(string directory, List<Entry> apps, Entry expected)
        {
            if (Saved) throw new InvalidOperationException("La sauvegarde initiale existe déjà.");
            if (!apps.Any(a => a.Source == expected.Source && expected.Matches(a))) throw Source.Changed();
            foreach (var app in apps.Where(a => !a.Unresolved && Approval.Standard(a.Data)))
                if (!flags.ContainsKey(app.Signature)) flags.Add(app.Signature, app.Data);
            if (!Legacy) TimeUtc = DateTime.UtcNow;
            var root = new XElement("initial", new XAttribute("version", 1), new XAttribute("utc", TimeUtc),
                new XAttribute("legacy", Legacy), flags.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p =>
                    new XElement("entry", new XAttribute("signature", p.Key), new XAttribute("value", Change.Encode(p.Value)))));
            string id = Entry.Hash(root.ToString(SaveOptions.DisableFormatting));
            root.Add(new XAttribute("id", id));
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            string target = Path.Combine(directory, Filename);
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    root.Save(stream, SaveOptions.DisableFormatting);
                    stream.Flush(true);
                }
                var verified = new InitialPoint();
                verified.Read(temp);
                if (verified.Id != id || verified.Count != Count) throw new IOException("Échec du contrôle de la sauvegarde.");
                File.Move(temp, target);
                Id = id;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private void Read(string path)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreWhitespace = true,
                XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 };
            XElement root;
            using (var reader = XmlReader.Create(path, settings)) root = XElement.Load(reader);
            Id = (string)root.Attribute("id");
            root.SetAttributeValue("id", null);
            if (root.Name != "initial" || (string)root.Attribute("version") != "1" || !root.HasElements ||
                Id != Entry.Hash(root.ToString(SaveOptions.DisableFormatting)))
                throw new InvalidDataException("La sauvegarde initiale est incomplète ou endommagée.");
            TimeUtc = (DateTime)root.Attribute("utc");
            Legacy = (bool)root.Attribute("legacy");
            foreach (var item in root.Elements())
            {
                string key = (string)item.Attribute("signature");
                byte[] data = Change.Decode(item.Attribute("value"));
                if (item.Name != "entry" || String.IsNullOrEmpty(key) || flags.ContainsKey(key) || !Approval.Standard(data))
                    throw new InvalidDataException("Réglage initial illisible.");
                flags.Add(key, data);
            }
        }
    }

    internal sealed class RestoreItem
    {
        internal Change Last;
        internal byte[] Target;
        internal string Description
        {
            get
            {
                bool enabled = Approval.IsOn(Target) == true;
                string title = Last.Name;
                if (!Last.Current.Source.IsFolder && !String.Equals(title, Last.Current.Key, StringComparison.OrdinalIgnoreCase))
                    title += " (" + Last.Current.Key + ")";
                return title + "  ·  " + (Last.Current.Enabled == enabled ? "Rétablir la valeur exacte" :
                    enabled ? "Réactiver" : "Désactiver");
            }
        }
    }

    internal sealed class RestorePlan
    {
        internal const string Mode = "Retour à l’état initial";
        internal readonly List<RestoreItem> Items = new List<RestoreItem>();
        internal readonly List<string> Skipped = new List<string>();
        internal string Problem, Status;
        internal int Unchanged;

        internal string Description()
        {
            if (Problem != null) return Problem;
            string body = Status;
            if (Items.Count > 0)
                body += "\n\nÀ la prochaine connexion\n" +
                    String.Join("\n", Items.Select(x => x.Description)) +
                    "\n\nChaque réglage sera sauvegardé avant restauration. Tu pourras annuler ce retour dans l’historique.";
            else if (Unchanged > 0 || Skipped.Count > 0) body += "\n\nAucun réglage à rétablir.";
            else body += "\n\nNiftyOpti sauvegardera tes réglages de démarrage avant la première modification confirmée.";
            if (Unchanged > 0) body += "\n\nDéjà à l’état initial  ·  " + Unchanged;
            if (Skipped.Count > 0) body += "\n\nRéglages préservés\n" + String.Join("\n", Skipped);
            return body + "\n\nSeules les entrées encore conformes au dernier changement de NiftyOpti seront rétablies.";
        }
    }

    internal sealed partial class History
    {
        internal RestorePlan Preview(List<Change> changes, List<string> errors)
        {
            var plan = new RestorePlan();
            try
            {
                if (errors.Count != 0) throw new InvalidDataException("L’historique est incomplet ou illisible.");
                var point = InitialPoint.Open(directory, changes);
                plan.Status = !point.Saved && !point.Legacy ? "Aucune modification enregistrée" :
                    (point.Legacy ? "Historique depuis le " : "Sauvegarde initiale du ") +
                    point.TimeUtc.ToLocalTime().ToString("dd/MM/yyyy à HH:mm:ss");
                foreach (var group in changes.GroupBy(c => c.Signature))
                {
                    var last = group.First();
                    var app = last.Current;
                    byte[] target = point.Original(last.Signature, group.Last(), null);
                    if (app == null) plan.Skipped.Add(last.Name + "  ·  Entrée absente ou remplacée");
                    else if (Approval.Same(app.Data, target)) plan.Unchanged++;
                    else if (!Approval.Same(app.Data, last.After)) plan.Skipped.Add(last.Name + "  ·  Réglage modifié depuis");
                    else if (!app.Editable) plan.Skipped.Add(last.Name + "  ·  " + app.Reason);
                    else plan.Items.Add(new RestoreItem { Last = last, Target = target });
                }
            }
            catch (Exception ex)
            {
                plan.Items.Clear();
                plan.Status = "Sauvegarde à vérifier";
                plan.Problem = "Restauration indisponible. " + ex.GetBaseException().Message;
                errors.Add(plan.Problem);
            }
            return plan;
        }

        internal Batch Restore(RestorePlan plan)
        {
            if (plan.Problem != null) throw new InvalidOperationException(plan.Problem);
            var report = new Batch();
            report.Skipped.AddRange(plan.Skipped);
            var protection = Defender.Read();
            foreach (var item in plan.Items)
            {
                var app = item.Last.Current;
                try
                {
                    var live = app.Source.Read(app.Key);
                    if (!app.Matches(live)) throw Source.Changed();
                    live.Describe();
                    live.Finding = Finding.Inspect(live, protection);
                    if (!live.Editable || live.Missing != app.Missing || live.Finding.Stamp != app.Finding.Stamp ||
                        live.Finding.Signature.Subject != app.Finding.Signature.Subject) throw Source.Changed();
                    Write(live, null, RestorePlan.Mode, item);
                    report.Applied.Add(item.Description);
                }
                catch (Exception ex) { report.Skipped.Add(app.Name + "  ·  " + ex.GetBaseException().Message); }
            }
            return report;
        }
    }
}
