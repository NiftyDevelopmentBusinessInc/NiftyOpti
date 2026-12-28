// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NiftyOpti
{
    internal static class Approval
    {
        // Windows stores a DWORD followed by an 8-byte UTC FILETIME.
        // Null means that no override existed for this particular entry.
        internal static int Code(byte[] data)
        {
            if (data == null) return 2;
            return data.Length == 12 ? BitConverter.ToInt32(data, 0) : -1;
        }

        internal static bool? IsOn(byte[] data)
        {
            switch (Code(data))
            {
                case 2: case 6: case 8: return true;
                case 3: case 9: return false;
                default: return null;
            }
        }

        internal static bool Standard(byte[] data)
        {
            return Code(data) == 2 || Code(data) == 3;
        }

        internal static byte[] For(bool enable)
        {
            var bytes = new byte[12];
            bytes[0] = enable ? (byte)2 : (byte)3;
            if (!enable) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(bytes, 4);
            return bytes;
        }

        internal static bool Same(byte[] a, byte[] b)
        {
            return a == b || (a != null && b != null && a.SequenceEqual(b));
        }

        internal static byte[] Read(RegistryKey key, string name)
        {
            if (key == null) return null;
            object raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null && !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
            if (!(raw is byte[]) || key.GetValueKind(name) != RegistryValueKind.Binary) return new byte[0];
            return (byte[])raw;
        }
    }

    internal sealed class Entry
    {
        internal Source Source;
        internal string Key, Signature, FilePath, Alert, FileVersion;
        internal Finding Finding;
        internal byte[] Data;
        internal bool Missing, Unresolved;
        internal PackageTask Task;
        internal bool Personal { get { return Source.Personal; } }
        internal bool? Enabled { get { return Task != null ? Task.Enabled : Approval.IsOn(Data); } }
        internal bool Editable { get { return Task == null && !Unresolved && Alert == null && Personal &&
            Approval.Standard(Data) && (!Missing || Enabled == true); } }
        public string Name { get; internal set; }
        public string Publisher { get; internal set; }
        internal string FileDescription;
        public string Status { get { return Enabled == true ? "Activé" : Enabled == false ? "Désactivé" : "Inconnu"; } }
        public string Scope { get { return Personal ? "Ma session" : "Tous les utilisateurs"; } }
        public string Origin { get { return Task != null ? "Application Windows (MSIX/AppX)" :
            Source.IsFolder ? "Dossier Démarrage" : "Registre" + (Source.Is32 ? " (32 bits)" : ""); } }
        public string Action { get { return Enabled == true ? "Désactiver" : "Activer"; } }
        public string Reason
        {
            get
            {
                if (Alert != null) return "Vérifie cette alerte dans Sécurité Windows avant toute modification.";
                if (Task != null) return Task.Reason;
                if (Unresolved) return "NiftyOpti conserve cette entrée en lecture seule. La valeur du Registre ne désigne aucun programme identifiable.";
                if (!Personal) return "Ce réglage est commun à tous les utilisateurs. Consulte les paramètres Windows pour le gérer.";
                if (!Approval.Standard(Data)) return "Windows utilise un état spécial pour cette entrée. NiftyOpti la laisse en lecture seule.";
                if (Missing) return "Fichier introuvable. Vérifie l’installation de l’application avant de réactiver son démarrage.";
                return "";
            }
        }

        internal static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.Unicode.GetBytes(value)));
        }

        internal bool Matches(Entry other)
        {
            return other != null && Signature == other.Signature && Approval.Same(Data, other.Data);
        }

        internal static string Executable(string input)
        {
            string cmd = Environment.ExpandEnvironmentVariables(input).Trim();
            if (cmd.StartsWith("\""))
            {
                int end = cmd.IndexOf('"', 1);
                return end < 0 ? "" : cmd.Substring(1, end - 1);
            }
            var match = Regex.Match(cmd, @"^(.+?\.(?:exe|com|bat|cmd|ps1|vbs|lnk))(?=\s|$)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : cmd.Split(' ', '\t')[0];
        }

        internal static bool LocalFile(string file)
        {
            if (String.IsNullOrEmpty(file) || !Regex.IsMatch(file, @"^[A-Za-z]:[\\/]")) return false;
            try { return new DriveInfo(file.Substring(0, 1)).DriveType == DriveType.Fixed; }
            catch (Exception) { return false; }
        }

        // Never start the command or resolve shortcuts just to display a name.
        internal void Describe()
        {
            Name = Source.IsFolder ? Path.GetFileNameWithoutExtension(Key) : Key;
            Publisher = Source.IsFolder ? Origin : "Éditeur inconnu";
            if (String.IsNullOrWhiteSpace(Name)) Name = "Sans nom";
            if (Unresolved) { Publisher = "Programme non identifié"; return; }
            if (Missing) { Publisher = "Fichier introuvable"; return; }
            if (!LocalFile(FilePath) || !FilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(FilePath);
                FileVersion = info.FileVersion;
                string company = (info.CompanyName ?? "").Trim();
                string product = (info.ProductName ?? "").Trim();
                string description = (info.FileDescription ?? "").Trim();
                FileDescription = description;
                if (company.Length > 0) Publisher = company;
                if (product.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    product = Regex.Replace(product.Substring(0, product.Length - 4), @"(?<=[a-z])(?=[A-Z])", " ");
                if (product.Length > 0 && product.Length <= 55 &&
                    !Regex.IsMatch(product, @"^(update(r)?|launcher|microsoft.*windows.*)$", RegexOptions.IgnoreCase)) Name = product;
                if (description.Length > 0 && description.Replace(" ", "") == Key && description.Contains(" ")) Name = description;
                if (Key == "SecurityHealth" && !Personal) Name = "Sécurité Windows";
            }
            catch (Exception) { /* File metadata is optional. */ }
        }
    }

    internal sealed class Source
    {
        internal static readonly Source Packages = new Source();
        internal readonly bool Personal, Is32;
        internal readonly string RunKey, DirectoryPath, ApprovalPath, Id;
        internal bool IsFolder { get { return DirectoryPath != null; } }
        private RegistryKey Hive { get { return Personal ? Registry.CurrentUser : Registry.LocalMachine; } }

        private Source()
        {
            Personal = true;
            Id = "user.StartupTask";
        }

        internal Source(bool personal, string versionKey, string folder, bool is32 = false)
        {
            Is32 = is32;
            Personal = personal;
            DirectoryPath = folder;
            RunKey = is32 ? @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" : versionKey + @"\Run";
            string group = IsFolder ? "StartupFolder" : Is32 ? "Run32" : "Run";
            ApprovalPath = versionKey + @"\Explorer\StartupApproved\" + group;
            Id = (Personal ? "user." : "all.") + group;
        }

        internal static Source[] Windows()
        {
            const string version = @"Software\Microsoft\Windows\CurrentVersion";
            return new[] {
                new Source(true, version, null),
                new Source(false, version, null),
                new Source(false, version, null, true),
                new Source(true, version, Environment.GetFolderPath(Environment.SpecialFolder.Startup)),
                new Source(false, version, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)),
                Packages
            };
        }

        private string[] Names()
        {
            if (IsFolder)
            {
                if (DirectoryPath.Length == 0) return new string[0];
                try
                {
                    return Directory.GetFiles(DirectoryPath).Select(Path.GetFileName)
                        .Where(x => !x.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) &&
                                    !x.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase)).ToArray();
                }
                catch (DirectoryNotFoundException) { return new string[0]; }
            }
            using (var run = Hive.OpenSubKey(RunKey))
                return run == null ? new string[0] : run.GetValueNames();
        }

        internal Entry Read(string name)
        {
            if (this == Packages || String.IsNullOrWhiteSpace(name)) return null;
            string file, identity;
            if (IsFolder)
            {
                if (Path.GetFileName(name) != name) return null;
                var info = new FileInfo(Path.Combine(DirectoryPath, name));
                if (!info.Exists) return null;
                file = info.FullName;
                identity = file + "\0" + info.Length + "\0" + info.LastWriteTimeUtc.Ticks;
            }
            else
            {
                using (var run = Hive.OpenSubKey(RunKey))
                {
                    if (run == null) return null;
                    string cmd = run.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    Guid unused;
                    if (String.IsNullOrWhiteSpace(cmd)) return null;
                    RegistryValueKind kind = run.GetValueKind(name);
                    if (kind != RegistryValueKind.String && kind != RegistryValueKind.ExpandString) return null;
                    file = Guid.TryParse(cmd.Trim(), out unused) || cmd.Trim().All(Char.IsDigit) ? "" : Entry.Executable(cmd);
                    identity = kind + "\0" + cmd + "\0" + file;
                }
            }
            var entry = new Entry { Source = this, Key = name, FilePath = file,
                Signature = Entry.Hash(Id + "\0" + name + "\0" + identity),
                Unresolved = String.IsNullOrWhiteSpace(file),
                Missing = Entry.LocalFile(file) && !File.Exists(file) };
            using (var flags = Hive.OpenSubKey(ApprovalPath)) entry.Data = Approval.Read(flags, name);
            return entry;
        }

        internal void Scan(List<Entry> results, List<string> errors)
        {
            try
            {
                if (this == Packages) { PackageTask.Scan(results, errors); return; }
                foreach (string name in Names())
                {
                    try
                    {
                        var entry = Read(name);
                        if (entry == null) continue;
                        entry.Describe();
                        results.Add(entry);
                    }
                    catch (Exception e) { errors.Add(name + " — " + e.Message); }
                }
            }
            catch (Exception e) { errors.Add((DirectoryPath ?? RunKey ?? "Applications Windows") + " — " + e.Message); }
        }

        internal void Set(Entry expected, byte[] next, bool restoring = false)
        {
            if (this == Packages || !Personal || expected.Source != this || !expected.Editable || !Approval.Standard(next)
                || Approval.Same(expected.Data, next) || (!restoring && expected.Enabled == Approval.IsOn(next)))
                throw new InvalidOperationException("Modification indisponible.");
            Entry current = Read(expected.Key);
            if (!expected.Matches(current) || !current.Editable) throw Changed();
            // The only write target is the current user's approval flag, never the Run command or file.
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(ApprovalPath))
            {
                if (!Approval.Same(Approval.Read(key, expected.Key), expected.Data)) throw Changed();
                if (next == null) key.DeleteValue(expected.Key);
                else key.SetValue(expected.Key, next, RegistryValueKind.Binary);
                if (!Approval.Same(Approval.Read(key, expected.Key), next))
                    throw new IOException("Windows n’a pas confirmé le nouvel état. Vérifie la liste actualisée.");
            }
        }

        internal static Exception Changed()
        {
            return new InvalidOperationException("Cette entrée a changé depuis sa lecture. Vérifie son état dans la liste actualisée.");
        }
    }
}
