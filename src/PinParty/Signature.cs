using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PinParty
{
    /// <summary>Asks Windows whether a file carries a valid Authenticode signature, and who signed it.</summary>
    static class Signature
    {
        /// <summary>The publisher name, or null when the file is unsigned or Windows does not trust the signature.</summary>
        public static string Publisher(string path)
        {
            if (!Trusted(path)) return null;
            try { return X509Certificate.CreateFromSignedFile(path).Subject; }
            catch (CryptographicException) { return null; }
        }

        /// <summary>Once PinParty itself is signed, it accepts updates only from the same publisher.</summary>
        public static void RequireSamePublisher(string running, string installer)
        {
            string mine = Publisher(running);
            if (mine != null && Publisher(installer) != mine)
                throw new InvalidDataException("The update is not signed by PinParty's publisher, so it was not installed.");
        }

        static bool Trusted(string path)
        {
            var file = new FileInfoData { Size = Marshal.SizeOf(typeof(FileInfoData)), Path = path };
            IntPtr filePtr = Marshal.AllocHGlobal(file.Size);
            try
            {
                Marshal.StructureToPtr(file, filePtr, false);
                var data = new TrustData { Size = Marshal.SizeOf(typeof(TrustData)), UiChoice = 2, UnionChoice = 1, File = filePtr, StateAction = 1 };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                int result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                data.StateAction = 2;
                WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                return result == 0;
            }
            finally
            {
                Marshal.DestroyStructure(filePtr, typeof(FileInfoData));
                Marshal.FreeHGlobal(filePtr);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfoData { public int Size; public string Path; public IntPtr Handle, KnownSubject; }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public int Size; public IntPtr PolicyCallback, SipClient;
            public int UiChoice, RevocationChecks, UnionChoice; public IntPtr File;
            public int StateAction; public IntPtr StateData, UrlReference;
            public int ProviderFlags, UiContext; public IntPtr SignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
    }
}
