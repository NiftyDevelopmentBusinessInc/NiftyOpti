// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace NiftyOpti
{
    // Match a registered task of this user to the current installed manifest.
    // State keys can survive an app update that removes a task. Conversely, an
    // app can declare a task that has not been registered for this user yet.
    internal sealed class PackageTask
    {
        private const string StatePath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
        internal readonly string Family, Logo;
        private readonly int state;

        private PackageTask(string family, int value, string logo)
        {
            Family = family;
            state = value;
            Logo = logo;
        }

        // StartupTaskState is a DWORD, independent of the classic StartupApproved flags.
        internal bool? Enabled
        {
            get
            {
                switch (state)
                {
                    case 0: case 1: case 3: return false;
                    case 2: case 4: return true;
                    default: return null;
                }
            }
        }

        internal bool Managed { get { return state == 3 || state == 4; } }
        internal string Reason
        {
            get
            {
                if (Managed) return "Ce réglage dépend d’une stratégie Windows. NiftyOpti le laisse en lecture seule.";
                if (!Enabled.HasValue) return "Windows n’a pas fourni d’état reconnu. Vérifie le démarrage de cette application dans les paramètres Windows.";
                return "Pour changer ce réglage, ouvre les paramètres Windows et retrouve cette application dans la liste Démarrage. NiftyOpti actualisera la liste à ton retour.";
            }
        }

        internal static void Scan(List<Entry> results, List<string> errors)
        {
            using (var states = Registry.CurrentUser.OpenSubKey(StatePath))
            {
                if (states == null)
                {
                    errors.Add("États des applications Windows indisponibles.");
                    return;
                }
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var package in new PackageManager().FindPackagesForUser(String.Empty))
                {
                    string family = "Applications Windows";
                    try
                    {
                        if (package.IsFramework || package.IsResourcePackage || package.IsBundle) continue;
                        family = package.Id.FamilyName;
                        using (var registrations = states.OpenSubKey(family))
                        {
                            if (registrations == null || registrations.SubKeyCount == 0) continue;
                            var info = new Manifest(package);
                            foreach (var entry in info.Read(registrations))
                                if (seen.Add(family + "\0" + entry.Key)) results.Add(entry);
                        }
                    }
                    catch (Exception ex) { errors.Add(family + " — " + ex.GetBaseException().Message); }
                }
            }
        }

        internal sealed class Manifest
        {
            internal string Family, FullName, Folder, ExternalFolder, Title, Publisher, Version;
            private readonly string packageLogo;

            internal Manifest() { }

            internal Manifest(Package package)
            {
                var id = package.Id;
                Family = id.FamilyName;
                FullName = id.FullName;
                Folder = package.InstalledPath;
                var v = id.Version;
                Version = String.Format("{0}.{1}.{2}.{3}", v.Major, v.Minor, v.Build, v.Revision);
                // A package can store the executable outside its manifest folder.
                try { ExternalFolder = package.EffectiveExternalPath; } catch (Exception) { }
                try { Title = package.DisplayName; } catch (Exception) { }
                try { Publisher = package.PublisherDisplayName; } catch (Exception) { }
                try
                {
                    var logo = package.Logo;
                    if (logo != null && logo.IsFile && !logo.IsUnc) packageLogo = logo.LocalPath;
                }
                catch (Exception) { }
            }

            internal IEnumerable<Entry> Read(RegistryKey registrations)
            {
                if (!Entry.LocalFile(Folder)) throw new IOException("Dossier d’installation inaccessible.");
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024 };
                XElement manifest;
                using (var stream = File.OpenRead(Path.Combine(Folder, "AppxManifest.xml")))
                using (var reader = XmlReader.Create(stream, settings)) manifest = XElement.Load(reader);

                var names = new HashSet<string>(registrations.GetSubKeyNames(), StringComparer.OrdinalIgnoreCase);
                foreach (var task in manifest.Descendants().Where(x => x.Name.LocalName == "StartupTask"))
                {
                    var extension = task.Parent;
                    if (extension.Name.LocalName != "Extension" ||
                        !String.Equals((string)extension.Attribute("Category"), "windows.startupTask", StringComparison.OrdinalIgnoreCase)) continue;
                    var app = extension.Ancestors().FirstOrDefault(x => x.Name.LocalName == "Application");
                    var taskId = (string)task.Attribute("TaskId");
                    if (app == null || String.IsNullOrWhiteSpace(taskId) || !names.Remove(taskId)) continue;

                    int state = -1;
                    using (var key = registrations.OpenSubKey(taskId))
                    {
                        if (key == null) continue;
                        var raw = key.GetValue("State", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (raw is int) state = (int)raw;
                    }
                    var visual = app.Elements().FirstOrDefault(x => x.Name.LocalName == "VisualElements");
                    var title = Localize((string)task.Attribute("DisplayName"))
                        ?? (visual == null ? null : Localize((string)visual.Attribute("DisplayName")))
                        ?? (String.IsNullOrWhiteSpace(Title) ? taskId : Title);
                    string exe = (string)extension.Attribute("Executable") ?? (string)app.Attribute("Executable");
                    yield return new Entry {
                        Source = Source.Packages, Task = new PackageTask(Family, state, FindLogo(visual)), Key = taskId,
                        Signature = Entry.Hash(Source.Packages.Id + "\0" + Family + "\0" + taskId),
                        Name = title, Publisher = String.IsNullOrWhiteSpace(Publisher) ? "Éditeur inconnu" : Publisher,
                        FileVersion = Version, FilePath = ResolveFile(exe)
                    };
                }
            }

            private string FindLogo(XElement visual)
            {
                // Individual apps in one package may have distinct icons.
                string path = visual == null ? "" : ResolveFile((string)visual.Attribute("Square44x44Logo"));
                if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    string stem = path.Substring(0, path.Length - 4);
                    foreach (string suffix in new[] { ".targetsize-32_altform-unplated", ".targetsize-32", ".scale-100", "" })
                    {
                        string candidate = stem + suffix + ".png";
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                return packageLogo;
            }

            private string ResolveFile(string relative)
            {
                if (String.IsNullOrWhiteSpace(relative) || relative.IndexOf(':') >= 0 ||
                    relative.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || Path.IsPathRooted(relative)) return "";
                var folder = String.IsNullOrEmpty(ExternalFolder) ? Folder : ExternalFolder;
                if (!Entry.LocalFile(folder)) return "";
                try
                {
                    string root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
                    string path = Path.GetFullPath(Path.Combine(root, relative));
                    return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path : "";
                }
                catch (PathTooLongException) { return ""; }
            }

            [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern int SHLoadIndirectString(string source, StringBuilder output, int size, IntPtr reserved);

            private string Localize(string value)
            {
                if (String.IsNullOrWhiteSpace(value)) return null;
                if (!value.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return value.Trim();
                string key = value.Substring("ms-resource:".Length);
                if (key.Length == 0 || key.IndexOfAny(new[] { '?', '{', '}' }) >= 0) return null;
                string prefix = "ms-resource://" + FullName.Split('_')[0] + "/";
                string uri = key.StartsWith("//") ? value : prefix + (key.Contains("/") ? key.TrimStart('/') : "Resources/" + key);
                var output = new StringBuilder(512);
                int hr = SHLoadIndirectString("@{" + FullName + "?" + uri + "}", output, output.Capacity, IntPtr.Zero);
                return hr == 0 && output.Length > 0 ? output.ToString() : null;
            }
        }
    }
}
