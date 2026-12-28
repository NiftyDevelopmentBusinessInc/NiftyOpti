// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace NiftyOpti
{
    internal sealed class Release
    {
        internal const string Site = "https://niftydev.biz/niftyopti/windows/";
        internal const string Company = "Nifty Development Business Incorporation";
        internal static readonly string CurrentPath = Assembly.GetExecutingAssembly().Location;
        internal static readonly Version Current = new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
        internal static readonly string Preference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                                 "NiftyOpti", "check-updates");
        internal Version Version;
        internal string Digest;
        internal string Filename { get { return "NiftyOpti-" + Version + ".exe"; } }

        internal static Release Parse(string text)
        {
            var match = Regex.Match(text.Trim(), @"\A(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})\r?\n([A-Fa-f0-9]{64})\z",
                RegexOptions.CultureInvariant | RegexOptions.ECMAScript);
            if (!match.Success) throw new InvalidDataException("Le manifeste de version est invalide.");
            var v = new Version(match.Groups[1].Value + "." + match.Groups[2].Value + "." + match.Groups[3].Value);
            if (v.Major > 65534 || v.Minor > 65534 || v.Build > 65534) throw new InvalidDataException("Numéro de version invalide.");
            return new Release { Version = v, Digest = match.Groups[4].Value.ToLowerInvariant() };
        }

        private static void Fetch(string name, Stream output, int limit)
        {
            // Fixed HTTPS origin. A manifest can never specify an arbitrary destination or URL.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.SystemDefault;
            var request = (HttpWebRequest)WebRequest.Create(Site + name);
            request.AllowAutoRedirect = false;
            request.Timeout = 12000;
            request.ReadWriteTimeout = 15000;
            request.UserAgent = "NiftyOpti-Windows";
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            var timer = Stopwatch.StartNew();
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > limit)
                    throw new InvalidDataException("Réponse inattendue du site de mise à jour.");
                using (var stream = response.GetResponseStream())
                {
                    byte[] buffer = new byte[16384];
                    int count;
                    while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (output.Length + count > limit || timer.Elapsed.TotalSeconds > 60)
                            throw new IOException("Téléchargement interrompu. Taille ou délai dépassé.");
                        output.Write(buffer, 0, count);
                    }
                }
            }
        }

        internal static Release Check()
        {
            using (var buffer = new MemoryStream())
            {
                Fetch("stable.txt", buffer, 1024);
                return Parse(Encoding.ASCII.GetString(buffer.ToArray()));
            }
        }

        internal void Validate(string path, Stream data)
        {
            if (Version <= Current) throw new InvalidDataException("Cette version n’est pas plus récente.");
            if (!String.Equals(Signature.Digest(data), Digest, StringComparison.Ordinal))
                throw new InvalidDataException("L’empreinte du téléchargement ne correspond pas au manifeste.");
            var source = Signature.Inspect(CurrentPath, true);
            var target = Signature.Inspect(path, true);
            if (!source.Valid || !target.Valid || source.Subject != target.Subject)
                throw new InvalidDataException("Impossible de confirmer la signature et l’identité du même éditeur.");
            var file = FileVersionInfo.GetVersionInfo(path);
            if (file.CompanyName != Company || file.ProductName != "NiftyOpti" || file.FileVersion != Version + ".0")
                throw new InvalidDataException("Le produit ou la version annoncée ne correspond pas au fichier.");
        }

        internal string Download()
        {
            var folder = Path.GetDirectoryName(CurrentPath);
            var temp = Path.Combine(folder, ".NiftyOpti-" + Guid.NewGuid().ToString("N") + ".exe");
            bool created = false;
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    Fetch(Filename, output, 32 * 1024 * 1024);
                    output.Flush(true);
                }
                using (var data = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    Validate(temp, data);
                    string target = Path.Combine(folder, Filename);
                    File.Move(temp, target);
                    created = false;
                    return target;
                }
            }
            finally
            {
                if (created) { try { File.Delete(temp); } catch (IOException) { } }
            }
        }
    }

    internal partial class Desktop
    {
        private static readonly string Credits = "NiftyOpti " + Release.Current + "  ·  Nifty Suite  ·  Windows x64\nIdée et développement par " +
            Release.Company + " (NDB).\nUne IA a contribué à la conception, au code, aux fiches, aux tests et à la documentation. Les recommandations reposent sur des règles locales explicites.\nLicence GNU GPLv3 uniquement · Sans garantie\nSite de NDB  ·  niftydev.biz";
        private bool checking;
        private Release newer;
        private Signature publisher;

        private void CheckOnLaunch()
        {
            Find<Button>("UpdateButton").Content = "Mises à jour";
            if (File.Exists(Release.Preference)) CheckRelease(true);
        }

        private void Updates()
        {
            if (publisher == null) publisher = Signature.Inspect(Release.CurrentPath);
            string body = Credits + "\n\n";
            if (!publisher.Valid)
            {
                Dialog("Mises à jour", body + "Copie locale sans signature vérifiée. Le canal de mise à jour est désactivé pour cette copie. " +
                    "La première version publique signée devra être récupérée sur le site de NDB.", null, null, null);
                Link("Site de NDB ↗", delegate { OpenUrl("https://niftydev.biz/"); }, "niftydev.biz");
                return;
            }
            bool automatic = File.Exists(Release.Preference);
            body += "Signataire  ·  " + publisher.Name + "\nVérification à l’ouverture  ·  " + (automatic ? "Activée" : "Désactivée") +
                "\n\nNiftyOpti demande le numéro de version à niftydev.biz. Le site voit les données de connexion habituelles. La liste de tes programmes reste sur ton PC.";
            if (newer != null)
                Dialog("Version " + newer.Version + " disponible", body + "\n\nLa nouvelle copie sera vérifiée puis enregistrée à côté de celle-ci. Tu garderas ta version actuelle.", null, "Télécharger", DownloadRelease);
            else if (checking) Dialog("Vérification en cours", body, null, null, null);
            else Dialog("Mises à jour", body, null, "Vérifier maintenant", delegate { CheckRelease(false); });
            Link(automatic ? "Désactiver la vérification à l’ouverture" : "Vérifier à chaque ouverture", delegate {
                try
                {
                    if (automatic) File.Delete(Release.Preference);
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Release.Preference));
                        using (File.Open(Release.Preference, FileMode.CreateNew)) { }
                    }
                    Updates();
                }
                catch (Exception ex) { Dialog("Préférence non enregistrée", ex.Message, null, null, null); }
            }, "Aucun téléchargement automatique de programme");
        }

        private async void CheckRelease(bool background)
        {
            if (checking) return;
            checking = true;
            if (!background) Busy(true);
            try
            {
                var remote = await Task.Run(delegate {
                    if (!Signature.Inspect(Release.CurrentPath).Valid) return null;
                    return Release.Check();
                });
                if (remote == null) return;
                newer = remote.Version > Release.Current ? remote : null;
                if (newer != null)
                {
                    Find<Button>("UpdateButton").Content = "Nouvelle version  ·  " + newer.Version;
                    if (!background) Updates();
                }
                else if (!background) Dialog("NiftyOpti est à jour", "Version installée  ·  " + Release.Current, null, null, null);
            }
            catch (Exception ex)
            {
                if (!background) Dialog("Vérification indisponible", "Impossible de vérifier la version sur niftydev.biz. " + ex.GetBaseException().Message, null, null, null);
                else Find<Button>("UpdateButton").Content = "Mises à jour  ·  Vérification indisponible";
            }
            finally { checking = false; if (!background) Busy(false); }
        }

        private async void DownloadRelease()
        {
            Busy(true);
            try
            {
                string path = await Task.Run(() => newer.Download());
                Dialog("Nouvelle version vérifiée", "La signature, l’éditeur et l’empreinte correspondent. Ferme cette fenêtre et lance la nouvelle copie depuis le dossier.\n\n" + path,
                       null, "Ouvrir le dossier", delegate { OpenUrl(Path.GetDirectoryName(path)); });
            }
            catch (Exception ex)
            {
                Dialog("Téléchargement interrompu", ex.GetBaseException().Message + "\n\nLa version actuelle reste disponible.", null, null, null);
            }
            finally { Busy(false); }
        }
    }
}
