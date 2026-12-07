using System.IO.Compression;
using CodeWalker.GameFiles;
using CodeWalker.Core.Utils;

namespace EnhancedExplorer.Core;

/// <summary>Outcome of one converted input (file, folder, package).</summary>
public sealed class ConvertReport
{
    public int Converted { get; set; }
    public int AlreadyEnhanced { get; set; }
    public int Copied { get; set; }
    public List<string> Errors { get; } = new();
    public List<string> OutputFiles { get; } = new();
    /// <summary>For .oiv packages: where the package says each file goes (from assembly.xml).</summary>
    public List<string> InstallHints { get; } = new();
    /// <summary>For .oiv packages: the install steps, pointing at the converted files.</summary>
    public List<OivTarget> Targets { get; } = new();
    /// <summary>Package steps that are not file copies (xml edits, new archives...), listed for the user.</summary>
    public List<string> UnsupportedSteps { get; } = new();
    /// <summary>Folder the package was converted into.</summary>
    public string? PackageFolder { get; set; }
}

/// <summary>One file an OpenIV package installs: into an archive (ArchivePath set) or as a loose file.</summary>
public sealed record OivTarget(string SourceFile, string? ArchivePath, string InnerPath)
{
    public string Describe() => ArchivePath != null ? $"{ArchivePath}\\{InnerPath}" : InnerPath;
}

/// <summary>
/// Converts GTA V Legacy (gen8) mod files to the Enhanced (gen9) format: models (ydr/ydd/yft),
/// texture dictionaries (ytd) and particles (ypt), also inside .rpf archives and .oiv/.zip packages.
/// Other files (meta, ymap, ytyp, ybn, ...) use the same format in both versions and are copied.
/// Built on CodeWalker's gen9 conversion (shader and texture format mapping included).
/// </summary>
public static class ModConverter
{
    // RSC7 resource versions
    private static readonly Dictionary<string, (int Legacy, int Enhanced)> Versions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".ytd"] = (13, 5),
        [".ydr"] = (165, 159),
        [".ydd"] = (165, 159),
        [".yft"] = (162, 171),
        [".ypt"] = (68, 71),
    };

    public static bool IsConvertibleType(string path) => Versions.ContainsKey(Path.GetExtension(path));

    /// <summary>The resource version from an RSC7 file header, or null if the file is not a resource.</summary>
    public static int? ResourceVersion(byte[] data) =>
        data.Length >= 16 && BitConverter.ToUInt32(data, 0) == 0x37435352 ? (int)BitConverter.ToUInt32(data, 4) : null;

    /// <summary>True when the file is a Legacy resource that Enhanced cannot load (needs conversion).</summary>
    public static bool IsLegacyFile(string path)
    {
        if (!IsConvertibleType(path) || !File.Exists(path)) return false;
        var head = new byte[16];
        using (var fs = File.OpenRead(path)) if (fs.Read(head, 0, 16) < 16) return false;
        var v = ResourceVersion(head);
        return v != null && v != Versions[Path.GetExtension(path)].Enhanced;
    }

    /// <summary>All Legacy resources among the given files/folders (recursive).</summary>
    public static List<string> FindLegacyFiles(IEnumerable<string> paths)
    {
        var result = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p)) result.AddRange(Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Where(IsLegacyFile));
            else if (IsLegacyFile(p)) result.Add(p);
        }
        return result;
    }

    /// <summary>
    /// Converts one resource file in memory. Returns the Enhanced bytes, or the input when it already is Enhanced.
    /// </summary>
    public static byte[] ConvertResource(byte[] data, string fileName, out bool converted)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!Versions.ContainsKey(ext)) throw new NotSupportedException($"{fileName}: bu dosya türü dönüştürülmez.");
        if (ResourceVersion(data) == null) throw new InvalidDataException($"{fileName}: kaynak dosyası değil (RSC7 başlığı yok).");
        var was = RpfManager.IsGen9;
        RpfManager.IsGen9 = true; // CodeWalker writes gen9 when this is set
        try
        {
            var output = Gen9Converter.TryConvert(data, ext, _ => { }, fileName, true, out converted);
            if (output == null) throw new InvalidDataException($"{fileName}: dönüştürülemedi.");
            if (converted) Verify(output, ext, fileName);
            return output;
        }
        finally { RpfManager.IsGen9 = was; }
    }

    /// <summary>Re-reads a converted file as gen9, so a broken result is caught before it reaches the game.</summary>
    private static void Verify(byte[] data, string ext, string fileName)
    {
        var expected = Versions[ext].Enhanced;
        if (ResourceVersion(data) != expected)
            throw new InvalidDataException($"{fileName}: dönüşüm sonrası sürüm {ResourceVersion(data)}, beklenen {expected}.");
        PackedFile file = ext switch
        {
            ".ytd" => new YtdFile(), ".ydr" => new YdrFile(), ".ydd" => new YddFile(), ".yft" => new YftFile(), _ => new YptFile(),
        };
        RpfFile.LoadResourceFile(file, data, (uint)expected);
    }

    /// <summary>
    /// Converts a file, folder, .rpf, .oiv or .zip into <paramref name="outputFolder"/>.
    /// Folders keep their structure; packages are unpacked into a folder named after them.
    /// </summary>
    public static ConvertReport Convert(string input, string outputFolder, bool copyOthers, Action<string>? log = null, Action<double>? progress = null)
    {
        var report = new ConvertReport();
        Directory.CreateDirectory(outputFolder);
        log ??= _ => { };

        if (Directory.Exists(input))
        {
            var root = Path.Combine(outputFolder, Path.GetFileName(input.TrimEnd('\\')));
            ConvertFolder(input, root, copyOthers, report, log, progress);
        }
        else if (File.Exists(input))
        {
            var ext = Path.GetExtension(input).ToLowerInvariant();
            if (ext is ".oiv" or ".zip")
            {
                var temp = Path.Combine(Path.GetTempPath(), "EnhancedExplorer", "paket", Guid.NewGuid().ToString("N"));
                try
                {
                    log($"Paket açılıyor: {Path.GetFileName(input)}");
                    ZipFile.ExtractToDirectory(input, temp);
                    var root = Path.Combine(outputFolder, Path.GetFileNameWithoutExtension(input) + "_enhanced");
                    ConvertFolder(temp, root, true, report, log, progress);
                    report.PackageFolder = root;
                    ReadOivSteps(root, report);
                }
                finally { TryDelete(temp); }
            }
            else ConvertOne(input, Path.Combine(outputFolder, Path.GetFileName(input)), copyOthers, report, log, Path.GetFileName(input));
        }
        else report.Errors.Add("Bulunamadı: " + input);
        progress?.Invoke(1);
        return report;
    }

    private static void ConvertFolder(string folder, string outRoot, bool copyOthers, ConvertReport report, Action<string> log, Action<double>? progress)
    {
        var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
        for (int i = 0; i < files.Length; i++)
        {
            progress?.Invoke((double)i / Math.Max(1, files.Length));
            var rel = Path.GetRelativePath(folder, files[i]);
            ConvertOne(files[i], Path.Combine(outRoot, rel), copyOthers, report, log, rel);
        }
    }

    private static void ConvertOne(string path, string outPath, bool copyOthers, ConvertReport report, Action<string> log, string label)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".rpf")
            {
                ConvertArchive(path, outPath, report, log, label);
                report.OutputFiles.Add(outPath);
                return;
            }
            if (IsConvertibleType(path))
            {
                var data = File.ReadAllBytes(path);
                var output = ConvertResource(data, Path.GetFileName(path), out bool converted);
                File.WriteAllBytes(outPath, output);
                report.OutputFiles.Add(outPath);
                if (converted) { report.Converted++; log($"✔ {label} — Enhanced biçimine dönüştürüldü"); }
                else { report.AlreadyEnhanced++; log($"• {label} — zaten Enhanced biçiminde"); }
                return;
            }
            if (copyOthers)
            {
                File.Copy(path, outPath, true);
                report.OutputFiles.Add(outPath);
                report.Copied++;
            }
        }
        catch (Exception ex)
        {
            report.Errors.Add($"{label}: {ex.Message}");
            log($"✖ {label} — HATA: {ex.Message}");
            if (Environment.GetEnvironmentVariable("EE_DEBUG") == "1") log(ex.ToString());
        }
    }

    /// <summary>
    /// Copies an .rpf and converts the Legacy resources inside it (nested archives first), then
    /// rebuilds each changed archive. Encryption of the archive itself is kept.
    /// </summary>
    private static void ConvertArchive(string path, string outPath, ConvertReport report, Action<string> log, string label)
    {
        File.Copy(path, outPath, true);
        var errors = new List<string>();
        var rpf = new RpfFile(outPath, Path.GetFileName(outPath));
        rpf.ScanStructure(null, e => errors.Add(e));
        if (rpf.LastException != null || rpf.AllEntries == null)
            throw new InvalidDataException("arşiv açılamadı" + (rpf.LastException != null ? ": " + rpf.LastException.Message : "") +
                                           " (Legacy anahtarıyla şifrelenmiş bir arşiv olabilir; içindekileri OpenIV ile çıkarıp klasörü dönüştürün)");

        var all = new List<RpfFile>();
        var stack = new Stack<RpfFile>();
        stack.Push(rpf);
        while (stack.Count > 0)
        {
            var r = stack.Pop();
            all.Add(r);
            if (r.Children != null) foreach (var c in r.Children) stack.Push(c);
        }
        all.Reverse(); // children before parents

        var was = RpfManager.IsGen9;
        RpfManager.IsGen9 = true;
        try
        {
            var changedParents = new HashSet<RpfFile>();
            foreach (var r in all)
            {
                bool changed = changedParents.Contains(r);
                var entries = r.AllEntries?.OfType<RpfResourceFileEntry>().OrderBy(e => e.FileOffset).ToList() ?? new();
                foreach (var e in entries)
                {
                    if (!Gen9Converter.RequiresConversion(e)) continue;
                    try
                    {
                        var raw = r.ExtractFile(e) ?? throw new IOException("çıkarılamadı");
                        var packed = ResourceBuilder.AddResourceHeader(e, ResourceBuilder.Compress(raw));
                        var output = ConvertResource(packed, e.Name, out bool converted);
                        if (!converted) continue;
                        RpfFile.CreateFile(e.Parent, e.Name, output, true);
                        changed = true;
                        report.Converted++;
                        log($"✔ {label}\\{e.Path.Substring(e.Path.IndexOf('\\') + 1)} — dönüştürüldü");
                    }
                    catch (Exception ex)
                    {
                        report.Errors.Add($"{label}\\{e.Path}: {ex.Message}");
                        log($"✖ {label}\\{e.Path} — HATA: {ex.Message}");
                    }
                }
                if (changed)
                {
                    RpfFile.Defragment(r, null, false);
                    if (r.Parent != null) changedParents.Add(r.Parent);
                }
            }
        }
        finally { RpfManager.IsGen9 = was; }
        log($"• {label} — arşiv tamamlandı");
    }

    /// <summary>
    /// Reads an OpenIV package's assembly.xml (in the converted folder): which converted file goes where.
    /// Archives can be nested in the path attribute ("update\update.rpf\x64\...\dlc.rpf").
    /// </summary>
    private static void ReadOivSteps(string folder, ConvertReport report)
    {
        var asm = Path.Combine(folder, "assembly.xml");
        if (!File.Exists(asm)) return;
        try
        {
            var doc = System.Xml.Linq.XDocument.Load(asm);
            var contentDir = Path.Combine(folder, "content");
            string source(System.Xml.Linq.XElement add) =>
                Path.Combine(contentDir, ((string?)add.Attribute("source") ?? "").Replace('/', '\\'));
            string norm(string p) => p.Trim().Replace('/', '\\').Trim('\\');

            void walk(System.Xml.Linq.XElement parent, string? archive)
            {
                foreach (var e in parent.Elements())
                {
                    switch (e.Name.LocalName)
                    {
                        case "archive":
                            var path = norm((string?)e.Attribute("path") ?? "");
                            var full = archive == null ? path : archive + "\\" + path;
                            if ((string?)e.Attribute("createIfNotExist") is "True" or "true")
                                report.UnsupportedSteps.Add($"{full}: arşiv yoksa oluşturulması isteniyor (yalnızca var olan arşivlere kurulur)");
                            walk(e, full);
                            break;
                        case "add":
                            var t = new OivTarget(source(e), archive, norm(e.Value));
                            report.Targets.Add(t);
                            report.InstallHints.Add($"{Path.GetFileName(t.SourceFile)}  →  {t.Describe()}");
                            break;
                        case "delete":
                            report.UnsupportedSteps.Add($"silme: {(archive != null ? archive + "\\" : "")}{norm(e.Value)}");
                            break;
                        case "xml":
                        case "text":
                            report.UnsupportedSteps.Add($"{e.Name.LocalName} düzenlemesi: {(archive != null ? archive + "\\" : "")}{norm((string?)e.Attribute("path") ?? "")}");
                            break;
                        case "defragmentation":
                            break;
                        default:
                            walk(e, archive);
                            break;
                    }
                }
            }
            var content = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "content");
            if (content != null) walk(content, null);
        }
        catch (Exception ex) { report.UnsupportedSteps.Add("assembly.xml okunamadı: " + ex.Message); }
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }
}
