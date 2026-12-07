namespace EnhancedExplorer.Core;

/// <summary>Human-readable names for the common GTA V file types.</summary>
public static class FileTypes
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ytd"] = "Doku sözlüğü (YTD)",
        ["ydr"] = "Model (YDR)",
        ["ydd"] = "Model sözlüğü (YDD)",
        ["yft"] = "Parçalı model / araç (YFT)",
        ["ybn"] = "Çarpışma (YBN)",
        ["ymap"] = "Harita yerleşimi (YMAP)",
        ["ytyp"] = "Arketip tanımı (YTYP)",
        ["ycd"] = "Animasyon klibi (YCD)",
        ["ynd"] = "Yol ağı (YND)",
        ["ynv"] = "Navmesh (YNV)",
        ["ypt"] = "Parçacık efekti (YPT)",
        ["yvr"] = "Araç kaydı (YVR)",
        ["ywr"] = "Bekleme kaydı (YWR)",
        ["yed"] = "İfade sözlüğü (YED)",
        ["yld"] = "Kumaş (YLD)",
        ["ysc"] = "Derlenmiş script (YSC)",
        ["awc"] = "Ses kapsayıcısı (AWC)",
        ["rel"] = "Ses verisi (REL)",
        ["gxt2"] = "Oyun metni (GXT2)",
        ["meta"] = "Ayar dosyası (META)",
        ["ymt"] = "Meta veri (YMT)",
        ["xml"] = "XML",
        ["dat"] = "Veri dosyası",
        ["rpf"] = "RPF arşivi",
        ["txt"] = "Metin",
        ["ide"] = "Öğe tanımı (IDE)",
        ["ipl"] = "Yerleşim (IPL)",
        ["fxc"] = "Shader (FXC)",
        ["cut"] = "Ara sahne (CUT)",
        ["nametable"] = "İsim tablosu",
    };

    public static string Describe(string extension, bool isResource)
    {
        if (Names.TryGetValue(extension, out var name)) return name;
        if (extension.Length == 0) return isResource ? "Kaynak dosyası" : "Dosya";
        return extension.ToUpperInvariant() + (isResource ? " kaynağı" : " dosyası");
    }

    public static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes} B" : $"{v:0.##} {units[u]}";
    }
}
