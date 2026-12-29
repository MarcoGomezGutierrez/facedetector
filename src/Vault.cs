using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
namespace FaceDetector;

/// <summary>
/// Guarda datos cifrados que solo puede abrir la misma cuenta de Windows.
/// Cada archivo tiene su propia clave (AES-256-GCM), protegida por Windows, y se nota si alguien lo ha cambiado.
/// </summary>
public static unsafe class Vault
{
    static ReadOnlySpan<byte> Mark => "FACEDETECTOR1"u8;

    /// <summary>Escribe primero aparte y cambia el archivo al final: un corte de luz no lo estropea. Conserva el anterior con la extensión .old.</summary>
    public static void Save(string path, byte[] data)
    {
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            var safe = Protect(key, true);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var hidden = new byte[data.Length];
            using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, data, hidden, tag, Mark);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var s = new FileStream(path + ".new", FileMode.Create, FileAccess.Write))
            {
                s.Write(Mark); s.Write(BitConverter.GetBytes(safe.Length)); s.Write(safe); s.Write(nonce); s.Write(tag); s.Write(hidden);
                s.Flush(true);
            }
            if (File.Exists(path)) File.Replace(path + ".new", path, path + ".old", true); else File.Move(path + ".new", path);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    /// <exception cref="InvalidDataException">Está dañado o es de otra cuenta de Windows.</exception>
    public static byte[] Load(string path)
    {
        var all = File.ReadAllBytes(path);
        try
        {
            if (!all.AsSpan(0, Mark.Length).SequenceEqual(Mark)) throw new InvalidDataException("No es un archivo de FaceDetector.");
            int at = Mark.Length, n = BitConverter.ToInt32(all, at);
            at += 4;
            var key = Protect(all.AsSpan(at, n).ToArray(), false);
            at += n;
            var data = new byte[all.Length - at - 28];
            using (var aes = new AesGcm(key, 16)) aes.Decrypt(all.AsSpan(at, 12), all.AsSpan(at + 28), all.AsSpan(at + 12, 16), data, Mark);
            CryptographicOperations.ZeroMemory(key);
            return data;
        }
        catch (Exception e) when (e is CryptographicException or Win32Exception or ArgumentException or OverflowException) { throw new InvalidDataException("Está dañado o es de otra cuenta de Windows.", e); }
    }

    struct Blob { public int Size; public byte* Data; }

    static byte[] Protect(byte[] data, bool on)
    {
        fixed (byte* d = data)
        {
            var (from, to) = (new Blob { Size = data.Length, Data = d }, new Blob());
            const int silent = 1;
            if (!(on ? CryptProtectData(&from, null, null, 0, 0, silent, &to) : CryptUnprotectData(&from, null, null, 0, 0, silent, &to))) throw new Win32Exception();
            try { return new ReadOnlySpan<byte>(to.Data, to.Size).ToArray(); }
            finally { new Span<byte>(to.Data, to.Size).Clear(); LocalFree(to.Data); }
        }
    }

    [DllImport("crypt32", SetLastError = true)] static extern bool CryptProtectData(Blob* from, char* about, Blob* extra, nint reserved, nint prompt, int flags, Blob* to);
    [DllImport("crypt32", SetLastError = true)] static extern bool CryptUnprotectData(Blob* from, char** about, Blob* extra, nint reserved, nint prompt, int flags, Blob* to);
    [DllImport("kernel32")] static extern nint LocalFree(void* p);
}
