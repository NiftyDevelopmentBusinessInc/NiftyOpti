// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace NiftyOpti
{
    internal enum Advice { Keep, Choose, Suggest, Unknown, Review, Unresolved, Missing, Alert }

    internal sealed class Product
    {
        internal readonly string Name, Category, File, Family, Signer, Description, Url, StartupKey, PathEnd, Suffix;
        private readonly string AllowedSigner;
        internal readonly Advice Recommendation;
        public string Title { get { return Name; } }
        public string Target { get { return Suffix ?? File ?? Family; } }
        public string Summary { get { return Description; } }
        public string SourceUrl { get { return Url; } }
        public string Guidance
        {
            get
            {
                return Category + "  ·  " + (Recommendation == Advice.Keep ? "À conserver" :
                    Recommendation == Advice.Suggest ? "Facultatif" : "Selon ton usage");
            }
        }

        internal Product(XElement node)
        {
            Name = Required(node, "name");
            Category = Required(node, "category");
            Url = Required(node, "source");
            Uri uri;
            if (!Uri.TryCreate(Url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.UserInfo.Length != 0 || uri.IsLoopback || uri.HostNameType != UriHostNameType.Dns)
                throw new InvalidDataException("Source invalide pour " + Name);
            Description = node.Value.Trim();
            File = (string)node.Attribute("file");
            Family = (string)node.Attribute("family");
            Suffix = (string)node.Attribute("suffix");
            if (node.HasElements || Description.Length == 0 || (File == null) == (Family == null))
                throw new InvalidDataException("Fiche incomplète ou ambiguë pour " + Name);
            if (Family != null)
            {
                if (!Regex.IsMatch(Family, @"^[A-Za-z0-9.-]+_[a-z0-9]+$") || Suffix != null)
                    throw new InvalidDataException("Famille invalide pour " + Name);
            }
            else
            {
                Signer = Required(node, "signer");
                if (!File.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || File.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    (Suffix != null && (!Suffix.StartsWith(@"\") || !Suffix.EndsWith(@"\" + File, StringComparison.OrdinalIgnoreCase))))
                    throw new InvalidDataException("Cible invalide pour " + Name);
            }
            switch (Required(node, "advice"))
            {
                case "Keep": Recommendation = Advice.Keep; break;
                case "Choose": Recommendation = Advice.Choose; break;
                default: throw new InvalidDataException("Conseil inconnu pour " + Name);
            }
            // Catalog changes alone must never expand the automatic selection.
            if (Recommendation != Advice.Choose) return;
            switch (File)
            {
                case "steam.exe":
                    StartupKey = "Steam"; PathEnd = @"\Steam\steam.exe"; AllowedSigner = "Valve Corp.|Valve Corporation"; break;
                case "EpicGamesLauncher.exe":
                    StartupKey = "EpicGamesLauncher"; PathEnd = @"\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe"; AllowedSigner = "Epic Games, Inc.|Epic Games Inc."; break;
                case "RiotClientServices.exe":
                    StartupKey = "RiotClient"; PathEnd = @"\Riot Client\RiotClientServices.exe"; AllowedSigner = "Riot Games, Inc."; break;
                case "GalaxyClient.exe":
                    StartupKey = "GogGalaxy"; PathEnd = @"\GOG Galaxy\GalaxyClient.exe"; AllowedSigner = "GOG sp. z o.o|GOG sp. z o.o."; break;
                case "EALauncher.exe":
                    StartupKey = "EADM"; PathEnd = @"\EA Desktop\EA Desktop\EALauncher.exe"; AllowedSigner = "Electronic Arts, Inc."; break;
            }
            if (StartupKey != null) Recommendation = Advice.Suggest;
        }

        private static string Required(XElement node, string key)
        {
            var value = (string)node.Attribute(key);
            if (String.IsNullOrWhiteSpace(value)) throw new InvalidDataException("Champ manquant dans le catalogue — " + key);
            return value.Trim();
        }

        private static bool Matches(string aliases, string publisher)
        {
            if (String.IsNullOrWhiteSpace(aliases) || String.IsNullOrWhiteSpace(publisher)) return false;
            string name = Regex.Replace(publisher.Trim(), @"\s+", " ");
            return aliases.Split('|').Contains(name, StringComparer.OrdinalIgnoreCase);
        }

        internal bool PublisherMatches(string publisher) { return Matches(Signer, publisher); }

        internal bool CanSuggest(Entry app, Signature signature)
        {
            return Recommendation == Advice.Suggest && signature.Valid && PublisherMatches(signature.Name) &&
                Matches(AllowedSigner, signature.Name) && app.Task == null && !app.Source.IsFolder &&
                app.Enabled == true && app.Editable && String.Equals(app.Key, StartupKey, StringComparison.OrdinalIgnoreCase) &&
                app.FilePath.EndsWith(PathEnd, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class Knowledge
    {
        internal static readonly Knowledge Local = Load();
        internal readonly int Version;
        private readonly Dictionary<string, Product> files = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Product> families = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        internal int FileCount { get { return files.Count; } }
        internal int FamilyCount { get { return families.Count; } }
        internal IEnumerable<Product> All { get { return files.Values.Concat(families.Values); } }

        private static Knowledge Load()
        {
            using (var stream = typeof(Knowledge).Assembly.GetManifestResourceStream("Knowledge.xml"))
                return new Knowledge(stream);
        }

        internal Knowledge(Stream stream)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = 2 * 1024 * 1024 };
            XElement root;
            using (var reader = XmlReader.Create(stream, settings)) root = XElement.Load(reader);
            if (root.Name != "knowledge" || !Int32.TryParse((string)root.Attribute("version"), out Version) || Version < 1 ||
                !root.HasElements || root.Elements().Any(n => n.Name != "product"))
                throw new InvalidDataException("Catalogue invalide.");
            foreach (var node in root.Elements())
            {
                var item = new Product(node);
                var index = item.Family == null ? files : families;
                string key = item.Family ?? item.File;
                if (index.ContainsKey(key)) throw new InvalidDataException("Doublon dans le catalogue — " + key);
                index.Add(key, item);
            }
        }

        internal Product Find(Entry app)
        {
            Product result;
            if (app.Task != null)
                return families.TryGetValue(app.Task.Family, out result) ? result : null;
            string path = app.FilePath ?? "";
            int slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
            if (!files.TryGetValue(path.Substring(slash + 1), out result)) return null;
            return result.Suffix == null || path.EndsWith(result.Suffix, StringComparison.OrdinalIgnoreCase) ? result : null;
        }
    }
}
