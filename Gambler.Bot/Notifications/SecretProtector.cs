using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Gambler.Bot.Notifications
{
    /// <summary>Encrypts secrets for the settings file, without asking the user for a password.</summary>
    public interface ISecretProtector
    {
        string Protect(string secret);

        /// <summary>The secret, or null if it cannot be read here, such as with settings copied from another computer.</summary>
        string? Unprotect(string? stored);
    }

    public static class SecretProtector
    {
        /// <summary>
        /// On Windows the user's own data protection (DPAPI), so only this Windows user can read the
        /// secrets. Elsewhere a random key in <paramref name="folder"/> that only this user may read.
        /// </summary>
        public static ISecretProtector Create(string folder)
            => OperatingSystem.IsWindows() ? new WindowsSecretProtector() : new KeyFileSecretProtector(Path.Combine(folder, "secrets.key"));
    }

    public sealed class WindowsSecretProtector : ISecretProtector
    {
        const string Prefix = "dpapi:";
        const int NoPrompts = 1;

        public string Protect(string secret)
            => Prefix + Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(secret), protect: true)
                ?? throw new CryptographicException("Windows could not encrypt the setting."));

        public string? Unprotect(string? stored)
        {
            if (stored == null || !stored.StartsWith(Prefix, StringComparison.Ordinal))
                return null;
            try
            {
                byte[]? secret = Transform(Convert.FromBase64String(stored.Substring(Prefix.Length)), protect: false);
                return secret == null ? null : Encoding.UTF8.GetString(secret);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        static byte[]? Transform(byte[] input, bool protect)
        {
            GCHandle pinned = GCHandle.Alloc(input, GCHandleType.Pinned);
            Blob result = default;
            try
            {
                var blob = new Blob { Size = input.Length, Data = pinned.AddrOfPinnedObject() };
                bool done = protect
                    ? CryptProtectData(ref blob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoPrompts, ref result)
                    : CryptUnprotectData(ref blob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoPrompts, ref result);
                if (!done)
                    return null;
                byte[] output = new byte[result.Size];
                Marshal.Copy(result.Data, output, 0, output.Length);
                return output;
            }
            finally
            {
                pinned.Free();
                if (result.Data != IntPtr.Zero)
                    LocalFree(result.Data);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Blob
        {
            public int Size;
            public IntPtr Data;
        }

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptProtectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);
    }

    public sealed class KeyFileSecretProtector : ISecretProtector
    {
        const string Prefix = "aes:";
        const int KeySize = 32, NonceSize = 12, TagSize = 16;

        readonly string keyFile;

        public KeyFileSecretProtector(string keyFile) => this.keyFile = keyFile;

        public string Protect(string secret)
        {
            byte[] text = Encoding.UTF8.GetBytes(secret);
            byte[] result = new byte[NonceSize + TagSize + text.Length];
            Span<byte> nonce = result.AsSpan(0, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(ReadKey() ?? CreateKey(), TagSize);
            aes.Encrypt(nonce, text, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize));
            return Prefix + Convert.ToBase64String(result);
        }

        public string? Unprotect(string? stored)
        {
            if (stored == null || !stored.StartsWith(Prefix, StringComparison.Ordinal))
                return null;
            try
            {
                byte[] data = Convert.FromBase64String(stored.Substring(Prefix.Length));
                if (data.Length < NonceSize + TagSize || ReadKey() is not byte[] key)
                    return null;
                byte[] text = new byte[data.Length - NonceSize - TagSize];
                using var aes = new AesGcm(key, TagSize);
                aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), text);
                return Encoding.UTF8.GetString(text);
            }
            catch (Exception e) when (e is FormatException or CryptographicException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        byte[]? ReadKey()
        {
            if (!File.Exists(keyFile))
                return null;
            byte[] key = File.ReadAllBytes(keyFile);
            return key.Length == KeySize ? key : null;
        }

        byte[] CreateKey()
        {
            string? folder = Path.GetDirectoryName(keyFile);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            byte[] key = RandomNumberGenerator.GetBytes(KeySize);
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var file = new FileStream(keyFile, options);
            file.Write(key);
            return key;
        }
    }
}
