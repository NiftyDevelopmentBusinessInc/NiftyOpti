// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace NiftyOpti
{
    internal sealed class Signature
    {
        public string Name { get; private set; }
        internal string Subject;
        internal bool Valid { get { return !String.IsNullOrEmpty(Subject); } }
        public string Label { get; private set; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileData
        {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Path;
            public IntPtr Handle, KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData
        {
            public uint Size;
            public IntPtr Callback, Client;
            public uint UI, Revocation, Choice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr State, URL;
            public uint Flags, Context;
            public IntPtr Settings;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProviderCert { public uint Size; public IntPtr Context; }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr data, uint index, bool counter, uint counterIndex);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint index);

        // Only use the signer Windows actually validated. Inventory stays cache-only.
        // Distribution checks additionally require online chain revocation checks.
        internal static Signature Inspect(string path, bool distribution = false)
        {
            var result = new Signature { Label = "Signature non vérifiée" };
            if (!Entry.LocalFile(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return result;
            var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var file = new FileData { Size = (uint)Marshal.SizeOf(typeof(FileData)), Path = path };
            var data = new TrustData {
                Size = (uint)Marshal.SizeOf(typeof(TrustData)), UI = 2, Choice = 1, StateAction = 1,
                Revocation = distribution ? 1u : 0u, Flags = distribution ? 0x80u : 0x1010u
            };
            IntPtr memory = Marshal.AllocHGlobal((int)file.Size);
            try
            {
                Marshal.StructureToPtr(file, memory, false);
                data.File = memory;
                int status = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                if (status != 0)
                {
                    if ((uint)status == 0x800B0100u) result.Label = "Aucune signature intégrée vérifiée";
                    return result;
                }
                var provider = WTHelperProvDataFromStateData(data.State);
                if (provider == IntPtr.Zero) return result;
                var signer = WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                if (signer == IntPtr.Zero) return result;
                var item = WTHelperGetProvCertFromChain(signer, 0);
                if (item == IntPtr.Zero) return result;
                var cert = (ProviderCert)Marshal.PtrToStructure(item, typeof(ProviderCert));
                if (cert.Context == IntPtr.Zero) return result;
                using (var identity = new X509Certificate2(cert.Context))
                {
                    result.Name = identity.GetNameInfo(X509NameType.SimpleName, false);
                    result.Subject = Convert.ToBase64String(identity.SubjectName.RawData);
                    result.Label = "Signature vérifiée " + (distribution ? "" : "hors ligne ") + "·  " + result.Name;
                }
            }
            catch (Exception) { result.Subject = null; }
            finally
            {
                if (data.State != IntPtr.Zero)
                {
                    data.StateAction = 2;
                    WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                }
                if (data.File != IntPtr.Zero) Marshal.DestroyStructure(memory, typeof(FileData));
                Marshal.FreeHGlobal(memory);
            }
            return result;
        }

        internal static string Digest(Stream input)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }
    }

    internal sealed class Defender
    {
        internal readonly Dictionary<string,string> Alerts = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal bool Available;
        internal bool RealTime;

        internal void Add(string name, string[] resources)
        {
            foreach (string value in resources ?? new string[0])
            {
                if (String.IsNullOrEmpty(value)) continue;
                string path = value.StartsWith("file:_", StringComparison.OrdinalIgnoreCase) ? value.Substring(6) : value;
                if (Entry.LocalFile(path)) Alerts[path] = String.IsNullOrEmpty(name) ? "Détection active" : name;
            }
        }

        internal static Defender Read()
        {
            var result = new Defender();
            try
            {
                var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Defender");
                var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(4), ReturnImmediately = true };
                using (var search = new ManagementObjectSearcher(scope, new ObjectQuery(
                    "SELECT AntivirusEnabled,RealTimeProtectionEnabled FROM MSFT_MpComputerStatus"), options))
                using (var status = search.Get())
                {
                    foreach (ManagementObject item in status)
                        using (item) result.RealTime = (bool)item["AntivirusEnabled"] && (bool)item["RealTimeProtectionEnabled"];
                }
                using (var search = new ManagementObjectSearcher(scope, new ObjectQuery(
                    "SELECT ThreatName, Resources FROM MSFT_MpThreat WHERE IsActive = TRUE"), options))
                using (var alerts = search.Get())
                {
                    foreach (ManagementObject item in alerts)
                        using (item) result.Add((string)item["ThreatName"], (string[])item["Resources"]);
                }
                result.Available = true;
            }
            catch (Exception) { result.Available = false; }
            return result;
        }

        internal string Summary(IEnumerable<Entry> entries)
        {
            int count = entries.Count(e => !String.IsNullOrEmpty(e.Alert));
            if (count > 0) return count == 1 ? "1 alerte Defender associée à un chemin" : count + " alertes Defender associées à des chemins";
            if (!Available) return "Alertes Defender indisponibles";
            if (!RealTime) return "Protection en temps réel de Defender inactive";
            return "Aucune alerte Defender associée aux chemins lus";
        }
    }
}
