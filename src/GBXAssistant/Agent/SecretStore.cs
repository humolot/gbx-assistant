using System;
using System.Runtime.InteropServices;
using System.Text;
using GBXAssistant.Native;

namespace GBXAssistant.Agent
{
    /// <summary>Encrypts secrets for the current Windows user (DPAPI).</summary>
    public static class SecretStore
    {
        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] data = Encoding.UTF8.GetBytes(plain);
            return Convert.ToBase64String(Transform(data, protect: true));
        }

        public static string Unprotect(string protectedBase64)
        {
            if (string.IsNullOrEmpty(protectedBase64)) return "";
            try
            {
                byte[] data = Convert.FromBase64String(protectedBase64);
                return Encoding.UTF8.GetString(Transform(data, protect: false));
            }
            catch
            {
                return "";
            }
        }

        private static byte[] Transform(byte[] input, bool protect)
        {
            var inBlob = new Win32.DATA_BLOB { cbData = input.Length, pbData = Marshal.AllocHGlobal(input.Length) };
            var outBlob = new Win32.DATA_BLOB();
            try
            {
                Marshal.Copy(input, 0, inBlob.pbData, input.Length);
                bool ok = protect
                    ? Win32.CryptProtectData(ref inBlob, "GBX Assistant", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob)
                    : Win32.CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob);
                if (!ok) throw new InvalidOperationException("DPAPI failed: " + Marshal.GetLastWin32Error());

                var result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) Win32.LocalFree(outBlob.pbData);
            }
        }
    }
}
