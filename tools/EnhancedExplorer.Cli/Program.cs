using System.Diagnostics;
using EnhancedExplorer.Core;

// Small command-line front end over EnhancedExplorer.Core, used to test against a real install.
//   ee info                         -> game folder + key load check
//   ee ls [path]                    -> list a folder / archive / archive folder
//   ee extract <path> <outDir>      -> export a file, archive folder, or archive
//   ee scan                         -> open every .rpf on disk and report failures
//   (set EE_GAME=<folder> to override auto-detection)

Console.OutputEncoding = System.Text.Encoding.UTF8;
bool allowLayout = args.Contains("--layout"), exact = args.Contains("--exact");
args = args.Where(a => a != "--layout" && a != "--exact").ToArray();
if (args.Length == 0) { PrintUsage(); return 1; }

// commands that do not need the game
switch (args[0].ToLowerInvariant())
{
    case "updatecheck": // ee updatecheck <version>  -> asks GitHub whether a newer release than <version> exists
    {
        var current = GitHubReleases.ParseVersion(args.Length > 1 ? args[1] : null) ?? new Version(0, 0, 0);
        try
        {
            var r = await AppUpdater.CheckAsync(current);
            Console.WriteLine($"Kurulu: {r.Current}  GitHub son sürüm: {r.Release.Tag} ({r.ZipAsset?.Name ?? "zip yok"})");
            Console.WriteLine(r.IsNewer ? "Yeni sürüm var." : "Güncel.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("Denetlenemedi: " + ex.Message); return 5; }
    }
    case "loaderdownload": // ee loaderdownload [outDir]  -> downloads xinput1_4.dll + RageOpenV.asi from their official releases
    {
        foreach (var s in new[] { LoaderDownloader.UltimateAsiLoader, LoaderDownloader.RageOpenV })
        {
            var path = await LoaderDownloader.DownloadAsync(s, new Progress<string>(Console.WriteLine));
            if (args.Length > 1) { Directory.CreateDirectory(args[1]); File.Move(path, Path.Combine(args[1], s.FileName), true); path = Path.Combine(args[1], s.FileName); }
            Console.WriteLine($"{s.FileName}: {path} ({new FileInfo(path).Length} bayt)");
        }
        return 0;
    }
}

var folder = Environment.GetEnvironmentVariable("EE_GAME") ?? GameLocator.FindGameFolder();
if (folder == null) { Console.Error.WriteLine("GTA V Enhanced bulunamadı. EE_GAME ortam değişkeni ile klasörü verin."); return 2; }

var sw = Stopwatch.StartNew();
GameSession session;
try { session = GameSession.Open(folder); }
catch (GameSessionException ex) { Console.Error.WriteLine(ex.Message); return 3; }
var keyTime = sw.Elapsed;

switch (args[0].ToLowerInvariant())
{
    case "info":
        Console.WriteLine($"Oyun klasörü : {session.GameFolder}");
        Console.WriteLine($"Anahtarlar   : yüklendi ({keyTime.TotalSeconds:0.0} sn)");
        return 0;

    case "ls":
    {
        var item = args.Length > 1 ? session.Resolve(args[1]) : session.Root;
        if (item == null) { Console.Error.WriteLine("Bulunamadı: " + args[1]); return 4; }
        if (!item.CanExpand) { PrintItem(item); return 0; }
        var children = session.GetChildren(item);
        foreach (var c in children) PrintItem(c);
        Console.WriteLine($"-- {children.Count} öğe, {sw.Elapsed.TotalSeconds:0.0} sn");
        return 0;
    }

    case "extract":
    {
        if (args.Length < 3) { PrintUsage(); return 1; }
        var item = session.Resolve(args[1]);
        if (item == null) { Console.Error.WriteLine("Bulunamadı: " + args[1]); return 4; }
        var result = new Exporter(session).Export(new[] { item }, args[2]);
        Console.WriteLine($"{result.FilesWritten} dosya, {FileTypes.FormatSize(result.BytesWritten)} yazıldı -> {Path.GetFullPath(args[2])}");
        foreach (var f in result.Failures) Console.WriteLine("  HATA: " + f);
        return result.Failures.Count == 0 ? 0 : 5;
    }

    case "scan":
    {
        int ok = 0, nested = 0, files = 0;
        var failures = new List<string>();
        foreach (var path in Directory.GetFiles(session.GameFolder, "*.rpf", SearchOption.AllDirectories))
        {
            try
            {
                var rpf = session.OpenArchive(path);
                ok++;
                nested += (int)rpf.GrandTotalRpfCount - 1;
                files += (int)rpf.GrandTotalFileCount;
            }
            catch (Exception ex) { failures.Add(Path.GetRelativePath(session.GameFolder, path) + ": " + ex.Message.Split('\n')[0]); }
        }
        Console.WriteLine($"Açılan arşiv: {ok}, iç içe arşiv: {nested}, toplam dosya: {files}, süre: {sw.Elapsed.TotalSeconds:0.0} sn");
        Console.WriteLine($"Başarısız: {failures.Count}");
        foreach (var f in failures) Console.WriteLine("  " + f);
        return failures.Count == 0 ? 0 : 6;
    }

    // ---- editing (use EE_GAME pointing at a test copy!) ----
    case "put":       // ee put <archive folder path> <local file or folder>
    case "rm":        // ee rm <path>
    case "mkdir":     // ee mkdir <archive folder path> <name>
    case "ren":       // ee ren <path> <new name>
    case "settext":   // ee settext <file path> <find> <replace>   (edits via the text pipeline)
    case "texreplace":// ee texreplace <ytd path> <texture name> <dds file>
    case "backups":
    case "restore":   // ee restore <relative archive path>
    {
        var editor = new ArchiveEditor(session);
        Action<string> status = s => { if (!s.StartsWith("Yedek alınıyor") || s.EndsWith("%100")) Console.WriteLine("  · " + s); };
        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "put":
                    Console.WriteLine($"{editor.Import(Need(args[1]), new[] { args[2] }, status, allowLayout)} dosya eklendi");
                    break;
                case "rm":
                    editor.Delete(new[] { Need(args[1]) }, status, allowLayout);
                    break;
                case "mkdir":
                    editor.CreateFolder(Need(args[1]), args[2], status, allowLayout);
                    break;
                case "ren":
                    editor.Rename(Need(args[1]), args[2], status, allowLayout);
                    break;
                case "settext":
                {
                    var item = Need(args[1]);
                    var content = Viewers.TryGetText(item, Viewers.ReadRaw(item)) ?? throw new Exception("metin değil");
                    if (!content.Text.Contains(args[2])) throw new Exception("aranan metin yok: " + args[2]);
                    var edited = content.Text.Replace(args[2], args[3]);
                    var fileData = ArchiveEditor.TextToFileData(content, edited);
                    if (content.Format == null && item.UncompressedSize is long len && fileData.Length != len && !exact)
                        fileData = ArchiveEditor.FitTextToLength(edited, (int)len) ?? fileData;
                    var safety = editor.ReplaceFile(item, fileData, status, allowLayout, exact);
                    Console.WriteLine($"[{content.Description}] güncellendi — {safety.Describe()}");
                    break;
                }
                case "texreplace":
                {
                    var item = Need(args[1]);
                    var newYtd = ArchiveEditor.ReplaceTexture(item, args[2], File.ReadAllBytes(args[3]));
                    Console.WriteLine("  " + editor.ReplaceFile(item, newYtd, status, allowLayout, exact).Describe());
                    break;
                }
                case "backups":
                    foreach (var b in editor.Backups.List()) Console.WriteLine($"{b.RelativePath,-50} {FileTypes.FormatSize(b.Size),10}  {b.CreatedUtc.ToLocalTime():g}");
                    Console.WriteLine("Yedek klasörü: " + editor.Backups.BackupFolder);
                    break;
                case "restore":
                {
                    var rec = editor.Backups.List().FirstOrDefault(b => string.Equals(b.RelativePath, args[1], StringComparison.OrdinalIgnoreCase))
                              ?? throw new Exception("yedek yok: " + args[1]);
                    editor.Restore(rec, status);
                    break;
                }
            }
            Console.WriteLine($"OK ({sw.Elapsed.TotalSeconds:0.0} sn)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("HATA: " + ex.Message);
            return 8;
        }

        BrowserItem Need(string p) => session.Resolve(p) ?? throw new Exception("Bulunamadı: " + p);
    }

    case "texexport": // ee texexport <ytd path> <texture name> <out.dds>
    {
        var item = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı");
        var tex = Viewers.LoadTextures(item).First(t => t.Name.Equals(args[2], StringComparison.OrdinalIgnoreCase));
        File.WriteAllBytes(args[3], Viewers.GetDds(tex));
        Console.WriteLine($"{tex.Name} {tex.Width}x{tex.Height} {tex.Format} -> {args[3]}");
        return 0;
    }

    case "texpattern": // ee texpattern <ytd path> <texture name> <w> <h>  -> replace with a generated BGRA image, verify pixels
    {
        var item = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı");
        int w = int.Parse(args[3]), h = int.Parse(args[4]);
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                px[i] = (byte)(x * 255 / Math.Max(1, w - 1)); px[i + 1] = (byte)(y * 255 / Math.Max(1, h - 1));
                px[i + 2] = (byte)((x ^ y) & 0xFF); px[i + 3] = (byte)(x < w / 2 ? 255 : 128);
            }
        var dds = DdsWriter.FromBgra(px, w, h);
        var editor = new ArchiveEditor(session);
        Console.WriteLine("  " + editor.ReplaceFile(item, ArchiveEditor.ReplaceTexture(item, args[2], dds), s => { }, allowLayout, exact).Describe());
        var fresh = GameSession.Open(session.GameFolder); // re-read from disk
        var tex = Viewers.LoadTextures(fresh.Resolve(args[1])!).First(t => t.Name.Equals(args[2], StringComparison.OrdinalIgnoreCase));
        var back = Viewers.DecodePixels(tex, 0, out var bw, out var bh);
        Console.WriteLine($"replaced: {tex.Width}x{tex.Height} {tex.Format} mip:{tex.Levels}  pixels identical: {back.AsSpan().SequenceEqual(px)}");
        return 0;
    }

    case "texhash": // ee texhash <ytd path>  -> per-texture pixel checksum, to compare before/after
    {
        var item = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı");
        foreach (var t in Viewers.LoadTextures(item))
        {
            var px = Viewers.DecodePixels(t, 0, out var w, out var h);
            Console.WriteLine($"{t.Name,-30} {w}x{h} {t.Format,-10} mip:{t.Levels} {Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(px))[..12]}");
        }
        return 0;
    }

    case "model": // ee model <ydr/ydd/yft path>  -> parts, meshes, bounds, textures (what the 3D viewer gets)
    {
        var item = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı: " + args[1]);
        var m = ModelLoader.Load(item);
        foreach (var p in m.Parts)
        {
            var meshes = p.Meshes(ModelLod.High);
            var all = meshes.SelectMany(x => Enumerable.Range(0, x.VertexCount).Select(i => (x.Positions[i * 3], x.Positions[i * 3 + 1], x.Positions[i * 3 + 2]))).ToList();
            Console.WriteLine($"{p.Name}: LOD {string.Join(",", p.Lods.Where(l => l.Value.Count > 0).Select(l => l.Key))}, high: {meshes.Count} mesh, {meshes.Sum(x => x.VertexCount)} köşe, {meshes.Sum(x => x.TriangleCount)} üçgen");
            if (all.Count > 0)
                Console.WriteLine($"   sınırlar: x {all.Min(a => a.Item1):0.00}..{all.Max(a => a.Item1):0.00}  y {all.Min(a => a.Item2):0.00}..{all.Max(a => a.Item2):0.00}  z {all.Min(a => a.Item3):0.00}..{all.Max(a => a.Item3):0.00}");
            foreach (var x in meshes.Take(6))
                Console.WriteLine($"   - {x.Shader}: {x.TriangleCount} üçgen, doku {x.DiffuseTexture ?? "-"}, uv0 ({x.TexCoords.ElementAtOrDefault(0):0.00},{x.TexCoords.ElementAtOrDefault(1):0.00})");
        }
        Console.WriteLine($"Gömülü dokular: {string.Join(", ", m.EmbeddedTextures.Keys.Take(10))}");
        Console.WriteLine($"Kullanılan dokular: {string.Join(", ", m.TextureNames.Take(12))}");
        return 0;
    }

    case "convert": // ee convert <file|folder|.rpf|.oiv|.zip> <output folder>  -> Legacy -> Enhanced
    {
        var report = ModConverter.Convert(args[1], args[2], copyOthers: true, log: Console.WriteLine);
        Console.WriteLine($"Dönüştürülen: {report.Converted}, zaten Enhanced: {report.AlreadyEnhanced}, kopyalanan: {report.Copied}, hata: {report.Errors.Count}");
        foreach (var h in report.InstallHints.Take(20)) Console.WriteLine("  kurulum: " + h);
        return report.Errors.Count == 0 ? 0 : 9;
    }

    case "oivinstall": // ee oivinstall <package.oiv> <work folder>  -> convert Legacy files, then install into mods\
    {
        var report = ModConverter.Convert(args[1], args[2], copyOthers: true, log: Console.WriteLine);
        foreach (var u in report.UnsupportedSteps) Console.WriteLine("  desteklenmeyen adım: " + u);
        var result = ModInstaller.Install(session, new ArchiveEditor(session), report.Targets, s => { if (!s.Contains('%') || s.EndsWith("%100")) Console.WriteLine("  · " + s); });
        Console.WriteLine($"Kurulan: {result.Installed}, hata: {result.Errors.Count}");
        foreach (var e in result.Errors) Console.WriteLine("  HATA: " + e);
        return result.Errors.Count == 0 ? 0 : 9;
    }

    case "mklegacy": // ee mklegacy <archive file path> <out file>  -> saves a game resource in the Legacy format (test data)
    {
        // the way modders' files are made: model -> XML (+ dds textures) -> built as a Legacy resource
        var item = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı: " + args[1]);
        var raw = Viewers.ReadRaw(item);
        var packed = CodeWalker.GameFiles.ResourceBuilder.AddResourceHeader((CodeWalker.GameFiles.RpfResourceFileEntry)item.Entry!, CodeWalker.GameFiles.ResourceBuilder.Compress(raw));
        var xmlDir = Path.Combine(Path.GetTempPath(), "ee_xml_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(xmlDir);
        var xml = CodeWalker.GameFiles.MetaXml.GetXml(item.Entry!, raw, out _, xmlDir);
        var doc = new System.Xml.XmlDocument();
        doc.LoadXml(xml);
        var format = item.Extension switch
        {
            "ytd" => CodeWalker.GameFiles.MetaFormat.Ytd, "ydr" => CodeWalker.GameFiles.MetaFormat.Ydr,
            "ydd" => CodeWalker.GameFiles.MetaFormat.Ydd, "yft" => CodeWalker.GameFiles.MetaFormat.Yft, _ => throw new Exception("tür desteklenmiyor"),
        };
        CodeWalker.GameFiles.RpfManager.IsGen9 = false;
        byte[] legacy;
        // textures were written to a subfolder named after the file
        try { legacy = CodeWalker.GameFiles.XmlMeta.GetData(doc, format, Path.Combine(xmlDir, Path.GetFileNameWithoutExtension(item.Name))) ?? throw new Exception("XML'den derlenemedi"); }
        catch { Console.WriteLine("xml klasörü: " + xmlDir + " → " + string.Join(", ", Directory.GetFileSystemEntries(xmlDir, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Take(10))); throw; }
        finally { CodeWalker.GameFiles.RpfManager.IsGen9 = true; }
        File.WriteAllBytes(args[2], legacy);
        Console.WriteLine($"{args[2]}: sürüm {ModConverter.ResourceVersion(packed)} → {ModConverter.ResourceVersion(legacy)}, {legacy.Length} bayt, Legacy mi: {ModConverter.IsLegacyFile(args[2])}");
        return 0;
    }

    case "mkrpf": // ee mkrpf <folder with files> <out.rpf>  -> new OPEN archive with those files (test data)
    {
        var outDir = Path.GetDirectoryName(Path.GetFullPath(args[2]))!;
        var rpf = CodeWalker.GameFiles.RpfFile.CreateNew(outDir, Path.GetFileName(args[2]));
        foreach (var f in Directory.GetFiles(args[1]))
            CodeWalker.GameFiles.RpfFile.CreateFile(rpf.Root, Path.GetFileName(f), File.ReadAllBytes(f));
        Console.WriteLine($"{args[2]}: {Directory.GetFiles(args[1]).Length} dosya");
        return 0;
    }

    case "rpfinfo": // ee rpfinfo <loose .rpf>  -> resource versions inside an archive on disk
    {
        var rpf = new CodeWalker.GameFiles.RpfFile(Path.GetFullPath(args[1]), Path.GetFileName(args[1]));
        rpf.ScanStructure(null, null);
        foreach (var e in rpf.AllEntries.OfType<CodeWalker.GameFiles.RpfResourceFileEntry>())
            Console.WriteLine($"  {e.Path}  sürüm {e.Version}");
        Console.WriteLine($"şifreleme: {rpf.Encryption}");
        return 0;
    }

    case "modelfile": // ee modelfile <loose ydr/ydd/yft/ytd file>  -> loads a loose (converted) file like the game would read it
    {
        var data = File.ReadAllBytes(args[1]);
        var ext = Path.GetExtension(args[1]).ToLowerInvariant();
        CodeWalker.GameFiles.PackedFile file = ext switch
        {
            ".ytd" => new CodeWalker.GameFiles.YtdFile(), ".ydr" => new CodeWalker.GameFiles.YdrFile(),
            ".ydd" => new CodeWalker.GameFiles.YddFile(), ".yft" => new CodeWalker.GameFiles.YftFile(), _ => throw new Exception("tür desteklenmiyor"),
        };
        CodeWalker.GameFiles.RpfFile.LoadResourceFile(file, data, BitConverter.ToUInt32(data, 4));
        string summary = file switch
        {
            CodeWalker.GameFiles.YddFile y => $"{y.Drawables?.Length} drawable, {y.Drawables?.Sum(d => d.DrawableModels?.High?.Sum(m => m.Geometries?.Sum(g => (long)g.TrianglesCount) ?? 0) ?? 0)} üçgen (high)",
            CodeWalker.GameFiles.YdrFile y => $"{y.Drawable?.DrawableModels?.High?.Sum(m => m.Geometries?.Sum(g => (long)g.TrianglesCount) ?? 0)} üçgen (high), shader {y.Drawable?.ShaderGroup?.Shaders?.data_items?.Length}",
            CodeWalker.GameFiles.YftFile y => $"{y.Fragment?.Drawable?.DrawableModels?.High?.Sum(m => m.Geometries?.Sum(g => (long)g.TrianglesCount) ?? 0)} üçgen (high)",
            CodeWalker.GameFiles.YtdFile y => $"{y.TextureDict?.Textures?.data_items?.Length} doku: {string.Join(", ", y.TextureDict?.Textures?.data_items?.Take(4).Select(t => $"{t.Name} {t.Format} {t.Width}x{t.Height}") ?? Array.Empty<string>())}",
            _ => "",
        };
        Console.WriteLine($"{Path.GetFileName(args[1])}: sürüm {ModConverter.ResourceVersion(data)}, {summary}");
        return 0;
    }

    case "find": // ee find <archive path> <extension>  -> first files with that extension (recursive)
    {
        var start = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı: " + args[1]);
        int shown = 0;
        void walk(BrowserItem it)
        {
            if (shown >= 15) return;
            foreach (var c in session.GetChildren(it))
            {
                if (shown >= 15) return;
                if (c.CanExpand && c.Kind != ItemKind.Archive) walk(c);
                else if (c.Kind == ItemKind.Archive) { try { walk(c); } catch { } }
                else if (c.Extension == args[2]) { Console.WriteLine($"{c.DisplayPath}  {FileTypes.FormatSize(c.UncompressedSize ?? c.Size)}"); shown++; }
            }
        }
        walk(start);
        return 0;
    }

    case "findname": // ee findname <archive or folder path> <text>  -> every file whose name contains the text (recursive)
    {
        var start = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı: " + args[1]);
        int shown = 0;
        void walk(BrowserItem it)
        {
            if (shown >= 200) return;
            foreach (var c in session.GetChildren(it))
            {
                if (c.Kind == ItemKind.Archive || c.CanExpand) { try { walk(c); } catch { } }
                if (c.Name.Contains(args[2], StringComparison.OrdinalIgnoreCase))
                { Console.WriteLine($"{c.DisplayPath}  {FileTypes.FormatSize(c.UncompressedSize ?? c.Size)}"); shown++; }
            }
        }
        walk(start);
        return 0;
    }

    case "loader": // ee loader status|install [sourceDir]|remove
    {
        var op = args.Length > 1 ? args[1].ToLowerInvariant() : "status";
        if (op == "install") { ModsFolder.InstallLoader(session.GameFolder, args.Length > 2 ? args[2] : null); Console.WriteLine("Yükleyici kuruldu."); }
        else if (op == "remove") { ModsFolder.RemoveLoader(session.GameFolder); Console.WriteLine("Yükleyici kaldırıldı."); }
        Console.WriteLine($"Yükleyici: {(ModsFolder.IsLoaderInstalled(session.GameFolder) ? "kurulu" : "kurulu değil")}, mods klasörü: {(Directory.Exists(ModsFolder.Root(session.GameFolder)) ? "var" : "yok")}");
        foreach (var f in ModsFolder.LoaderFiles.Append("RageOpenV.ini"))
            Console.WriteLine($"  {f}: {(File.Exists(Path.Combine(session.GameFolder, f)) ? "var" : "yok")}");
        return 0;
    }

    case "modcopy": // ee modcopy <relative archive path>  -> copies an original archive into mods\
    {
        var src = Path.Combine(session.GameFolder, args[1]);
        if (!File.Exists(src)) throw new Exception("Bulunamadı: " + src);
        int last = -1;
        var dst = ModsFolder.EnsureCopy(session.GameFolder, src, s => { int p = s.LastIndexOf('%'); if (p >= 0 && int.TryParse(s[(p + 1)..], out var v) && v / 10 != last) { last = v / 10; Console.WriteLine("  · " + s); } });
        Console.WriteLine("Kopya: " + dst);
        return 0;
    }

    case "inplaceattr": // ee inplaceattr <file> <anchor text> <element> <new value> [<element> <new value>...]
    {                   // e.g. ee inplaceattr update\update.rpf\common\data\handling.meta BUFFALO2 fInitialDriveForce 2.000000
        var item = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı: " + args[1]);
        var text = System.Text.Encoding.UTF8.GetString(Viewers.ReadRaw(item));
        int anchor = text.IndexOf(">" + args[2] + "<", StringComparison.Ordinal);
        if (anchor < 0) throw new Exception("Çapa bulunamadı: " + args[2]);
        int blockEnd = text.IndexOf("</Item>", anchor, StringComparison.Ordinal);
        for (int i = 3; i + 1 < args.Length; i += 2)
        {
            var tag = "<" + args[i] + " value=\"";
            int t = text.IndexOf(tag, anchor, StringComparison.Ordinal);
            if (t < 0 || (blockEnd > 0 && t > blockEnd)) throw new Exception($"{args[i]} bu blokta yok");
            int vs = t + tag.Length, ve = text.IndexOf('"', vs);
            var old = text[vs..ve];
            Console.WriteLine($"  {args[2]}.{args[i]}: {old} → {args[i + 1]}");
            text = text[..vs] + args[i + 1] + text[ve..];
        }
        try
        {
            var s1 = new ArchiveEditor(session).ReplaceFile(item, System.Text.Encoding.UTF8.GetBytes(text), s => { if (!s.StartsWith("Yedek alınıyor") || s.EndsWith("%100")) Console.WriteLine("  · " + s); }, allowLayout, exact);
            Console.WriteLine("OK: " + s1.Describe());
            return 0;
        }
        catch (EditException ex) { Console.WriteLine("HATA: " + ex.Message); return 8; }
    }

    case "inplace": // ee inplace <file path> <find> <replace> [<find> <replace>...]   (same-length text edits, same slot)
    {
        var item = session.Resolve(args[1]) ?? throw new Exception("Bulunamadı: " + args[1]);
        var raw = Viewers.ReadRaw(item);
        var text = System.Text.Encoding.UTF8.GetString(raw);
        for (int i = 2; i + 1 < args.Length; i += 2)
        {
            if (args[i].Length != args[i + 1].Length) throw new Exception($"Aynı uzunlukta olmalı: '{args[i]}' / '{args[i + 1]}'");
            int idx = text.IndexOf(args[i], StringComparison.Ordinal);
            if (idx < 0) throw new Exception("Bulunamadı: " + args[i]);
            if (text.IndexOf(args[i], idx + 1, StringComparison.Ordinal) >= 0) throw new Exception("Birden fazla kez geçiyor (benzersiz bir parça verin): " + args[i]);
            text = text[..idx] + args[i + 1] + text[(idx + args[i].Length)..];
        }
        var data = System.Text.Encoding.UTF8.GetBytes(text);
        try
        {
            var s2 = new ArchiveEditor(session).ReplaceFile(item, data, s => { if (!s.StartsWith("Yedek alınıyor") || s.EndsWith("%100")) Console.WriteLine("  · " + s); }, allowLayout, exact);
            Console.WriteLine("OK: " + s2.Describe());
            return 0;
        }
        catch (EditException ex) { Console.WriteLine("HATA: " + ex.Message); return 8; }
    }

    case "hdr": // ee hdr <absolute rpf path>...  -> header fields, to compare an original with an edited copy
    {
        foreach (var path in args.Skip(1))
        {
            var rpf = new CodeWalker.GameFiles.RpfFile(path, Path.GetFileName(path));
            rpf.ScanStructure(null, e => Console.WriteLine("  err: " + e));
            int dirs = rpf.AllEntries.Count(e => e is CodeWalker.GameFiles.RpfDirectoryEntry);
            int unenc = rpf.AllEntries.OfType<CodeWalker.GameFiles.RpfFileEntry>().Count(e => !e.IsEncrypted);
            Console.WriteLine($"{path}\n  version=0x{rpf.Version:X8} enc={rpf.Encryption} entries={rpf.EntryCount} namesLength={rpf.NamesLength} headerBytes={16 + rpf.EntryCount * 16 + rpf.NamesLength} dirs={dirs} unencryptedFiles={unenc} size={rpf.FileSize}");
        }
        return 0;
    }

    case "tail": // ee tail [archive...] -> where the last entry ends vs file length (trailing data = signature?)
    {
        var targets = args.Length > 1 ? args.Skip(1).Select(a => Path.Combine(session.GameFolder, a)) : Directory.GetFiles(session.GameFolder, "*.rpf", SearchOption.AllDirectories);
        foreach (var path in targets)
        {
            var rpf = new CodeWalker.GameFiles.RpfFile(path, Path.GetRelativePath(session.GameFolder, path));
            rpf.ScanStructure(null, _ => { });
            long end = 0;
            foreach (var e in rpf.AllEntries.OfType<CodeWalker.GameFiles.RpfFileEntry>())
                end = Math.Max(end, (long)e.FileOffset * 512 + e.GetFileSize());
            long len = new FileInfo(path).Length;
            var tail = new byte[Math.Min(32, len - end)];
            if (tail.Length > 0) { using var fs = File.OpenRead(path); fs.Position = end; fs.ReadExactly(tail); }
            Console.WriteLine($"{Path.GetRelativePath(session.GameFolder, path),-45} len={len,12} lastEntryEnd={end,12} trailing={len - end,6}  {Convert.ToHexString(tail)}");
        }
        return 0;
    }

    case "enc":
    {
        // encryption type of every root archive (+ how many nested ones per type)
        Console.WriteLine($"NG encrypt tables loaded: {CodeWalker.GameFiles.GTA5Keys.PC_NG_ENCRYPT_TABLES != null}, NG decrypt tables: {CodeWalker.GameFiles.GTA5Keys.PC_NG_DECRYPT_TABLES != null}");
        var counts = new Dictionary<string, int>();
        foreach (var path in Directory.GetFiles(session.GameFolder, "*.rpf", SearchOption.AllDirectories))
        {
            var rpf = session.OpenArchive(path);
            var stack = new Stack<CodeWalker.GameFiles.RpfFile>(); stack.Push(rpf);
            while (stack.Count > 0)
            {
                var f = stack.Pop();
                var k = (f.Parent == null ? "root:" : "nested:") + f.Encryption;
                counts[k] = counts.GetValueOrDefault(k) + 1;
                if (f.Children != null) foreach (var c in f.Children) stack.Push(c);
            }
            if (args.Length > 1) Console.WriteLine($"  {Path.GetRelativePath(session.GameFolder, path),-40} {rpf.Encryption}  {FileTypes.FormatSize(rpf.FileSize)}");
        }
        foreach (var kv in counts.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Key,-16} {kv.Value}");
        return 0;
    }

    case "view":
    {
        // ee view <path>  -> what the GUI viewer would show
        if (args.Length < 2) { PrintUsage(); return 1; }
        var item = session.Resolve(args[1]);
        if (item == null || item.CanExpand) { Console.Error.WriteLine("Dosya bulunamadı: " + args[1]); return 4; }
        if (Viewers.HasTextures(item))
        {
            var texs = Viewers.LoadTextures(item);
            Console.WriteLine($"{texs.Count} doku");
            foreach (var t in texs.Take(20))
            {
                var px = Viewers.DecodePixels(t, 0, out var w, out var h);
                var dds = Viewers.GetDds(t);
                Console.WriteLine($"  {t.Name,-40} {t.Width}x{t.Height} {t.Format,-14} mip:{t.Levels}  bgra:{px.Length == w * h * 4} dds:{FileTypes.FormatSize(dds.Length)}");
            }
        }
        var raw = Viewers.ReadRaw(item);
        var text = Viewers.TryGetText(item, raw);
        if (text != null)
        {
            Console.WriteLine($"[{text.Description}] {text.Text.Length} karakter");
            foreach (var line in text.Text.Split('\n').Take(12)) Console.WriteLine("  " + line.TrimEnd());
        }
        else if (!Viewers.HasTextures(item))
        {
            Console.WriteLine("[ikili dosya → hex]");
            Console.Write(Viewers.HexDump(raw, 64));
        }
        return 0;
    }

    case "texscan":
    case "xmlscan":
    {
        // decode every texture (texscan) or convert every meta/xml-able file (xmlscan) under a path
        if (args.Length < 2) { PrintUsage(); return 1; }
        var root = session.Resolve(args[1]);
        if (root == null) { Console.Error.WriteLine("Bulunamadı: " + args[1]); return 4; }
        bool tex = args[0].Equals("texscan", StringComparison.OrdinalIgnoreCase);
        int filesOk = 0, units = 0, max = args.Length > 2 ? int.Parse(args[2]) : int.MaxValue;
        var fails = new List<string>();
        var stack = new Stack<BrowserItem>(); stack.Push(root);
        while (stack.Count > 0 && filesOk + fails.Count < max)
        {
            var it = stack.Pop();
            if (it.CanExpand) { foreach (var c in session.GetChildren(it)) stack.Push(c); continue; }
            try
            {
                if (tex)
                {
                    if (!Viewers.HasTextures(it)) continue;
                    foreach (var t in Viewers.LoadTextures(it)) { Viewers.DecodePixels(t, 0, out _, out _); units++; }
                    filesOk++;
                }
                else
                {
                    if (it.Kind != ItemKind.ArchiveFile || it.Extension is "ytd" or "awc" or "fxc" or "rpf") continue;
                    if (it.Extension is not ("meta" or "xml" or "ymt" or "ymap" or "ytyp" or "dat" or "rel" or "ynd" or "pso" or "txt")) continue;
                    var t = Viewers.TryGetText(it, Viewers.ReadRaw(it));
                    if (t != null) units++;
                    filesOk++;
                }
            }
            catch (Exception ex) { fails.Add($"{it.DisplayPath}: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}"); }
        }
        Console.WriteLine(tex
            ? $"Dosya: {filesOk} ok, doku çözüldü: {units}, hata: {fails.Count}, süre: {sw.Elapsed.TotalSeconds:0.0} sn"
            : $"Dosya: {filesOk} ok, metne çevrilen: {units}, hata: {fails.Count}, süre: {sw.Elapsed.TotalSeconds:0.0} sn");
        foreach (var f in fails.Take(15)) Console.WriteLine("  " + f);
        return fails.Count == 0 ? 0 : 7;
    }

    default:
        PrintUsage();
        return 1;
}

static void PrintItem(BrowserItem i)
{
    var size = i.Kind is ItemKind.FileSystemFolder or ItemKind.ArchiveDirectory ? "" : FileTypes.FormatSize(i.Size);
    var flags = (i.IsEncrypted ? "E" : "-") + (i.IsResource ? "R" : "-");
    Console.WriteLine($"{flags} {size,10}  {i.Name,-40} {i.TypeName}");
}

static void PrintUsage() => Console.WriteLine(
    "kullanım: ee info | ee ls [yol] | ee extract <yol> <çıkış klasörü> | ee scan | ee view <dosya> | ee texscan <yol> [en çok] | ee xmlscan <yol> [en çok]");
