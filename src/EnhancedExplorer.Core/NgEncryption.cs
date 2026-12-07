using System.Security.Cryptography;
using CodeWalker.GameFiles;

namespace EnhancedExplorer.Core;

/// <summary>
/// GTA V Enhanced archives are all NG-encrypted. Reading only needs the decrypt tables (from the
/// user's exe). Writing an archive back with its original NG encryption also needs the encrypt
/// tables, which CodeWalker can derive from the decrypt tables. That takes a while, so the result
/// is cached under %LOCALAPPDATA%\EnhancedExplorer\keys (derived from the user's own game files).
/// </summary>
public static class NgEncryption
{
    public static bool IsReady => GTA5Keys.PC_NG_ENCRYPT_TABLES != null && GTA5Keys.PC_NG_ENCRYPT_LUTs != null;

    private static readonly object Lock = new();

    private static string CacheDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnhancedExplorer", "keys");

    /// <summary>Loads the encrypt tables from cache, or computes and caches them (first time only).</summary>
    public static void EnsureReady(Action<string>? status = null)
    {
        lock (Lock)
        {
            if (IsReady) return;
            if (GTA5Keys.PC_NG_DECRYPT_TABLES == null)
                throw new InvalidOperationException("Önce oyun açılmalı (şifre çözme anahtarları yüklenmedi).");

            var fingerprint = Fingerprint(GTA5Keys.PC_NG_DECRYPT_TABLES);
            var tablesFile = Path.Combine(CacheDir, "ng_encrypt_tables.dat");
            var lutsFile = Path.Combine(CacheDir, "ng_encrypt_luts.dat");
            var stampFile = Path.Combine(CacheDir, "fingerprint.txt");

            if (File.Exists(stampFile) && File.ReadAllText(stampFile).Trim() == fingerprint &&
                File.Exists(tablesFile) && File.Exists(lutsFile))
            {
                status?.Invoke("NG şifreleme anahtarları önbellekten yükleniyor…");
                try
                {
                    GTA5Keys.PC_NG_ENCRYPT_TABLES = CryptoIO.ReadNgTables(tablesFile);
                    GTA5Keys.PC_NG_ENCRYPT_LUTs = CryptoIO.ReadNgLuts(lutsFile);
                    if (SelfTest()) return;
                }
                catch (Exception) { /* corrupt cache: recompute below */ }
                GTA5Keys.PC_NG_ENCRYPT_TABLES = null;
                GTA5Keys.PC_NG_ENCRYPT_LUTs = null;
            }

            Compute(status);
            if (!SelfTest())
            {
                GTA5Keys.PC_NG_ENCRYPT_TABLES = null;
                GTA5Keys.PC_NG_ENCRYPT_LUTs = null;
                throw new InvalidOperationException("NG şifreleme tabloları hesaplandı ama doğrulama testini geçmedi. Düzenleme güvenli değil.");
            }

            Directory.CreateDirectory(CacheDir);
            CryptoIO.WriteNgTables(tablesFile, GTA5Keys.PC_NG_ENCRYPT_TABLES!);
            CryptoIO.WriteLuts(lutsFile, GTA5Keys.PC_NG_ENCRYPT_LUTs!);
            File.WriteAllText(stampFile, fingerprint);
        }
    }

    // Same derivation as CodeWalker's GTA5Keys.Generate, minus the exe search (tables are already loaded).
    private static void Compute(Action<string>? status)
    {
        var dec = GTA5Keys.PC_NG_DECRYPT_TABLES!;
        var tables = new uint[17][][];
        var luts = new GTA5NGLUT[17][];
        for (int i = 0; i < 17; i++)
        {
            tables[i] = new uint[16][];
            for (int j = 0; j < 16; j++) tables[i][j] = new uint[256];
            luts[i] = new GTA5NGLUT[16];
            for (int j = 0; j < 16; j++) luts[i][j] = new GTA5NGLUT();
        }

        int done = 0;
        void Step() => status?.Invoke($"NG şifreleme anahtarları hesaplanıyor (yalnızca ilk sefer)… {Interlocked.Increment(ref done)}/17");

        // the 17 rounds are independent, so compute them in parallel
        Parallel.For(0, 17, i =>
        {
            if (i is 0 or 1 or 16) tables[i] = RandomGauss.Solve(dec[i]);
            else luts[i] = LookUpTableGenerator.BuildLUTs2(dec[i]);
            Step();
        });

        GTA5Keys.PC_NG_ENCRYPT_TABLES = tables;
        GTA5Keys.PC_NG_ENCRYPT_LUTs = luts;
    }

    /// <summary>Encrypts random data with a few keys and checks it decrypts back unchanged.</summary>
    public static bool SelfTest()
    {
        var rnd = new Random(1234);
        foreach (var (name, len) in new[] { ("update.rpf", 3123456789u), ("dlc.rpf", 9511424u), ("x64a.rpf", 101433344u) })
        {
            var data = new byte[256];
            rnd.NextBytes(data);
            var enc = GTACrypto.EncryptNG((byte[])data.Clone(), name, len);
            var dec = GTACrypto.DecryptNG(enc, name, len);
            if (!data.AsSpan().SequenceEqual(dec)) return false;
            if (data.AsSpan().SequenceEqual(enc)) return false; // "encryption" that does nothing
        }
        return true;
    }

    private static string Fingerprint(uint[][][] tables)
    {
        using var sha = SHA256.Create();
        var buf = new byte[1024];
        foreach (var round in tables)
            foreach (var t in round)
            {
                Buffer.BlockCopy(t, 0, buf, 0, 1024);
                sha.TransformBlock(buf, 0, 1024, null, 0);
            }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!);
    }
}
