using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace CDiezMusic.Core;

/// <summary>Windows DPAPI (CurrentUser) P/Invoke wrapper. <c>CryptProtectData</c>/<c>CryptUnprotectData</c>.</summary>
internal static class Dpapi
{
    private const int CryptProtectUiForbidden = 0x1;
    private const int CryptProtectLocalMachine = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn, string? szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved,
        IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved,
        IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static bool IsAvailable => OperatingSystem.IsWindows();

    public static bool TryProtect(byte[] plain, out byte[] cipher)
    {
        cipher = Array.Empty<byte>();
        if (!OperatingSystem.IsWindows() || plain.Length == 0) return false;
        var inPtr = IntPtr.Zero;
        DataBlob outBlob = default;
        try
        {
            inPtr = Marshal.AllocHGlobal(plain.Length);
            Marshal.Copy(plain, 0, inPtr, plain.Length);
            var inBlob = new DataBlob { cbData = plain.Length, pbData = inPtr };
            if (!CryptProtectData(ref inBlob, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
                return false;
            cipher = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, cipher, 0, outBlob.cbData);
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or COMException)
        {
            return false;
        }
        finally
        {
            if (inPtr != IntPtr.Zero) Marshal.FreeHGlobal(inPtr);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    public static bool TryUnprotect(byte[] cipher, out byte[] plain)
    {
        plain = Array.Empty<byte>();
        if (!OperatingSystem.IsWindows() || cipher.Length == 0) return false;
        var inPtr = IntPtr.Zero;
        DataBlob outBlob = default;
        try
        {
            inPtr = Marshal.AllocHGlobal(cipher.Length);
            Marshal.Copy(cipher, 0, inPtr, cipher.Length);
            var inBlob = new DataBlob { cbData = cipher.Length, pbData = inPtr };
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
                return false;
            plain = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, plain, 0, outBlob.cbData);
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or COMException)
        {
            return false;
        }
        finally
        {
            if (inPtr != IntPtr.Zero) Marshal.FreeHGlobal(inPtr);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }
}

/// <summary>
/// Stores one OAuth access token at <c>%LocalAppData%/CDiezMusic/session.dat</c>
/// (or an explicit path). On Windows the plaintext is protected with DPAPI
/// (CurrentUser, no UI). If DPAPI is unavailable, an AES-256-GCM fallback keyed from
/// user+machine identity is used; either way the token is never written in plaintext.
/// </summary>
public sealed class TokenStore
{
    private static readonly byte[] Magic = { (byte)'Y', (byte)'M', (byte)'T', (byte)'1' };
    private const byte KindDpapi = 1;
    private const byte KindAesGcm = 2;

    private readonly string _path;

    public TokenStore(string? path = null)
    {
        _path = string.IsNullOrWhiteSpace(path) ? AppPaths.TokenFile : Path.GetFullPath(path);
    }

    public string FilePath => _path;

    /// <summary>True when a token can be loaded and decrypted (does not expose it).</summary>
    public bool HasToken => LoadToken() != null;

    /// <summary>Encrypt and atomically store the token. Empty token clears the store.</summary>
    public void SaveToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) { Clear(); return; }
        var plain = Encoding.UTF8.GetBytes(token.Trim());
        byte[] payload;
        byte kind;
        if (Dpapi.TryProtect(plain, out var protectedBytes))
        {
            kind = KindDpapi;
            payload = protectedBytes;
        }
        else
        {
            kind = KindAesGcm;
            payload = AesGcmProtect(plain);
        }

        var file = new byte[Magic.Length + 1 + payload.Length];
        Buffer.BlockCopy(Magic, 0, file, 0, Magic.Length);
        file[Magic.Length] = kind;
        Buffer.BlockCopy(payload, 0, file, Magic.Length + 1, payload.Length);
        AtomicFile.WriteAllBytes(_path, file);
        Array.Clear(plain, 0, plain.Length);
    }

    /// <summary>Load and decrypt the stored token; returns null when absent, corrupt or foreign.</summary>
    public string? LoadToken()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            var file = File.ReadAllBytes(_path);
            if (file.Length < Magic.Length + 1) return null;
            for (var i = 0; i < Magic.Length; i++)
                if (file[i] != Magic[i]) return null;
            var kind = file[Magic.Length];
            var payload = new byte[file.Length - Magic.Length - 1];
            Buffer.BlockCopy(file, Magic.Length + 1, payload, 0, payload.Length);

            byte[]? plain = null;
            if (kind == KindDpapi)
            {
                if (Dpapi.TryUnprotect(payload, out var p)) plain = p;
            }
            else if (kind == KindAesGcm)
            {
                plain = AesGcmUnprotect(payload);
            }
            if (plain == null || plain.Length == 0) return null;
            var token = Encoding.UTF8.GetString(plain);
            Array.Clear(plain, 0, plain.Length);
            return string.IsNullOrWhiteSpace(token) ? null : token;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Delete the stored token (sign out).</summary>
    public void Clear()
    {
        try { if (File.Exists(_path)) File.Delete(_path); } catch (IOException) { /* best effort */ }
    }

    // ---- AES-GCM fallback (only when DPAPI is unavailable) ----

    private static byte[] AesGcmProtect(byte[] plain)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var key = DeriveFallbackKey(salt);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        CryptographicOperations.ZeroMemory(key);
        var result = new byte[salt.Length + nonce.Length + tag.Length + cipher.Length];
        var off = 0;
        Buffer.BlockCopy(salt, 0, result, off, salt.Length); off += salt.Length;
        Buffer.BlockCopy(nonce, 0, result, off, nonce.Length); off += nonce.Length;
        Buffer.BlockCopy(tag, 0, result, off, tag.Length); off += tag.Length;
        Buffer.BlockCopy(cipher, 0, result, off, cipher.Length);
        return result;
    }

    private static byte[]? AesGcmUnprotect(byte[] payload)
    {
        if (payload.Length < 16 + 12 + 16) return null;
        var salt = payload.AsSpan(0, 16).ToArray();
        var nonce = payload.AsSpan(16, 12).ToArray();
        var tag = payload.AsSpan(28, 16).ToArray();
        var cipher = payload.AsSpan(44).ToArray();
        var key = DeriveFallbackKey(salt);
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            return plain;
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] DeriveFallbackKey(byte[] salt)
    {
        // Fallback only: key material derives from the current user + machine. This is
        // obfuscation-at-rest, not a hardware secret; DPAPI is used whenever available.
        // Keep the legacy salt prefix so AES-fallback tokens created before the C-Diez Music rebrand
        // (in the copied YandexMusicWpf data directory) still decrypt after migration.
        var secret = Encoding.UTF8.GetBytes("YandexMusicWpf|fallback|" + Environment.UserName + "|" + Environment.MachineName);
        return Rfc2898DeriveBytes.Pbkdf2(secret, salt, 120_000, HashAlgorithmName.SHA256, 32);
    }
}
