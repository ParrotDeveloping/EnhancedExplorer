using CodeWalker.GameFiles;
using SharpDX;

namespace EnhancedExplorer.Core;

/// <summary>One renderable piece of a model: triangles with one material (diffuse texture).</summary>
public sealed class ModelMesh
{
    public required float[] Positions { get; init; }   // x,y,z per vertex (model space, Z up)
    public required float[] Normals { get; init; }     // x,y,z per vertex
    public required float[] TexCoords { get; init; }   // u,v per vertex
    public required int[] Indices { get; init; }
    public string? DiffuseTexture { get; init; }       // texture name the shader samples, if any
    public string Shader { get; init; } = "";
    public int VertexCount => Positions.Length / 3;
    public int TriangleCount => Indices.Length / 3;
}

/// <summary>A drawable (ydr = 1, ydd = several, yft = body + cloth) with its meshes per level of detail.</summary>
public sealed class ModelPart
{
    public required string Name { get; init; }
    public Dictionary<ModelLod, List<ModelMesh>> Lods { get; } = new();
    public List<ModelMesh> Meshes(ModelLod lod) =>
        Lods.TryGetValue(lod, out var m) && m.Count > 0 ? m
        : Lods.OrderBy(kv => kv.Key).Select(kv => kv.Value).FirstOrDefault(v => v.Count > 0) ?? new();
}

public enum ModelLod { High, Medium, Low, VeryLow }

public sealed class ModelData
{
    public required string FileName { get; init; }
    public List<ModelPart> Parts { get; } = new();
    /// <summary>Textures embedded in the model file, by lowercase name.</summary>
    public Dictionary<string, TextureInfo> EmbeddedTextures { get; } = new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> TextureNames => Parts.SelectMany(p => p.Lods.Values).SelectMany(m => m)
        .Select(m => m.DiffuseTexture).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Reads ydr / ydd / yft models into plain triangle meshes for the 3D viewer. Never writes.</summary>
public static class ModelLoader
{
    public static bool CanLoad(BrowserItem item) =>
        item.Kind is ItemKind.ArchiveFile or ItemKind.FileSystemFile && item.Extension is "ydr" or "ydd" or "yft";

    public static ModelData Load(BrowserItem item)
    {
        var model = new ModelData { FileName = item.Name };

        switch (item.Extension)
        {
            case "ydr":
                var ydr = Viewers.LoadResource<YdrFile>(item);
                AddDrawable(model, ydr.Drawable, Path.GetFileNameWithoutExtension(item.Name));
                break;
            case "ydd":
                var ydd = Viewers.LoadResource<YddFile>(item);
                foreach (var d in ydd.Drawables ?? Array.Empty<Drawable>())
                    AddDrawable(model, d, ReadableName(d?.Name));
                break;
            case "yft":
                var yft = Viewers.LoadResource<YftFile>(item);
                AddFragment(model, yft.Fragment, Path.GetFileNameWithoutExtension(item.Name));
                if (yft.Fragment?.DrawableCloth != null) AddDrawable(model, yft.Fragment.DrawableCloth, "kumaş (cloth)");
                break;
            default:
                throw new NotSupportedException("Bu dosya bir model değil.");
        }
        if (model.Parts.Count == 0) throw new InvalidDataException("Dosyada görüntülenecek model yok.");
        return model;
    }

    private static void AddDrawable(ModelData model, DrawableBase? drawable, string name)
    {
        if (drawable == null) return;
        var part = new ModelPart { Name = name };
        var bones = drawable.Skeleton?.Bones?.Items;
        // rigid parts (doors, lights, ...) are stored relative to their bone
        AddModels(part, drawable, m =>
            m.HasSkin == 0 && bones != null && m.BoneIndex > 0 && m.BoneIndex < bones.Length && bones[m.BoneIndex] != null
                ? bones[m.BoneIndex].AbsTransform : null);
        if (part.Lods.Values.Any(l => l.Count > 0)) model.Parts.Add(part);
        AddEmbeddedTextures(model, drawable);
    }

    // bone tags of vehicle wheels (the model stores one front and one rear wheel; the others reuse them)
    private static readonly HashSet<ushort> FrontWheels = new() { 27922, 26418 };
    private static readonly HashSet<ushort> RearWheels = new() { 29921, 29922, 29923, 27902, 5857, 5858, 5859, 26398 };
    private static readonly HashSet<ushort> RightWheels = new() { 26418, 5857, 5858, 5859, 26398 };

    /// <summary>
    /// A fragment (yft): the main drawable posed with the fragment's default bone pose, plus the physics
    /// children (wheels, breakable parts) placed with their own transforms — the same way CodeWalker draws them.
    /// </summary>
    private static void AddFragment(ModelData model, FragType? frag, string name)
    {
        var main = frag?.Drawable;
        if (main == null) return;
        var part = new ModelPart { Name = name };

        var pose = frag!.BoneTransforms?.Items;
        var bones = main.Skeleton?.Bones?.Items;
        AddModels(part, main, m =>
        {
            if (m.HasSkin != 0) return null;
            if (pose != null && m.BoneIndex < pose.Length)
            {
                var p = pose[m.BoneIndex];
                return new Matrix(p.Row1.X, p.Row2.X, p.Row3.X, 0, p.Row1.Y, p.Row2.Y, p.Row3.Y, 0, p.Row1.Z, p.Row2.Z, p.Row3.Z, 0, p.Row1.W, p.Row2.W, p.Row3.W, 1);
            }
            return bones != null && m.BoneIndex > 0 && m.BoneIndex < bones.Length && bones[m.BoneIndex] != null ? bones[m.BoneIndex].AbsTransform : null;
        });

        var lod1 = frag.PhysicsLODGroup?.PhysicsLOD1;
        var children = lod1?.Children?.data_items;
        var matrices = lod1?.FragTransforms?.Matrices;
        if (children != null && matrices != null)
        {
            FragDrawable? wheelF = null, wheelR = null;
            foreach (var c in children)
            {
                if (c?.Drawable1 == null || !HasModels(c.Drawable1)) continue;
                if (FrontWheels.Contains(c.BoneTag)) wheelF ??= c.Drawable1;
                else if (RearWheels.Contains(c.BoneTag)) wheelR ??= c.Drawable1;
            }
            for (int i = 0; i < children.Length && i < matrices.Length; i++)
            {
                var c = children[i];
                if (c == null) continue;
                DrawableBase? d = c.Drawable1 != null && HasModels(c.Drawable1) ? c.Drawable1
                    : FrontWheels.Contains(c.BoneTag) ? wheelF ?? wheelR
                    : RearWheels.Contains(c.BoneTag) ? wheelR ?? wheelF : null;
                if (d == null) continue;
                var t = matrices[i];
                // stored as 3x4: the last column is not part of the transform (often garbage)
                t.M14 = 0; t.M24 = 0; t.M34 = 0; t.M44 = 1;
                t.M41 += lod1!.PositionOffset.X; t.M42 += lod1.PositionOffset.Y; t.M43 += lod1.PositionOffset.Z;
                if (!IsFinite(t)) continue;
                if (RightWheels.Contains(c.BoneTag))
                {
                    // right-hand wheels are the left wheel turned around
                    t.M11 = -1; t.M12 = 0; t.M13 = 0; t.M21 = 0; t.M22 = 1; t.M23 = 0; t.M31 = 0; t.M32 = 0; t.M33 = -1;
                }
                var transform = t;
                AddModels(part, d, m => m.HasSkin != 0 ? null : transform);
                AddEmbeddedTextures(model, d);
            }
        }

        if (part.Lods.Values.Any(l => l.Count > 0)) model.Parts.Add(part);
        AddEmbeddedTextures(model, main);
    }

    // Drawable dictionaries store names as hashes. Ped components follow a fixed naming scheme
    // (head_000_r, uppr_012_u, ...), so the common names are hashed once and looked up.
    private static readonly Lazy<Dictionary<uint, string>> KnownNames = new(() =>
    {
        var map = new Dictionary<uint, string>();
        string[] prefixes = { "head", "berd", "hair", "uppr", "lowr", "hand", "feet", "teef", "accs", "task", "decl", "jbib",
                              "p_head", "p_eyes", "p_ears", "p_mouth", "p_lhand", "p_rhand", "p_lwrist", "p_rwrist", "p_hip", "p_lfoot", "p_rfoot" };
        string[] suffixes = { "u", "r", "m", "f" };
        foreach (var p in prefixes)
            for (int i = 0; i < 100; i++)
                foreach (var s in suffixes)
                {
                    var n = $"{p}_{i:000}_{s}";
                    map.TryAdd(JenkHash.GenHash(n), n);
                }
        return map;
    });

    private static string ReadableName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return "?";
        if (name.StartsWith("hash_", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(name.AsSpan(5), System.Globalization.NumberStyles.HexNumber, null, out var h) &&
            KnownNames.Value.TryGetValue(h, out var known))
            return known;
        return name;
    }

    private static bool IsFinite(Matrix m) => m.ToArray().All(float.IsFinite);

    private static bool HasModels(DrawableBase d) =>
        (d.DrawableModels?.High?.Length ?? 0) + (d.DrawableModels?.Med?.Length ?? 0) + (d.DrawableModels?.Low?.Length ?? 0) > 0;

    /// <summary>Adds a drawable's meshes to the part (all LODs), moving each model with the given transform.</summary>
    private static void AddModels(ModelPart part, DrawableBase drawable, Func<DrawableModel, Matrix?> transformFor)
    {
        void addLod(ModelLod lod, DrawableModel[]? models)
        {
            if (models == null) return;
            if (!part.Lods.TryGetValue(lod, out var list)) part.Lods[lod] = list = new List<ModelMesh>();
            foreach (var m in models)
            {
                if (m?.Geometries == null) continue;
                var transform = transformFor(m);
                foreach (var g in m.Geometries)
                {
                    var mesh = ToMesh(g, transform);
                    if (mesh != null) list.Add(mesh);
                }
            }
        }
        var dm = drawable.DrawableModels;
        addLod(ModelLod.High, dm?.High);
        addLod(ModelLod.Medium, dm?.Med);
        addLod(ModelLod.Low, dm?.Low);
        addLod(ModelLod.VeryLow, dm?.VLow);
    }

    private static void AddEmbeddedTextures(ModelData model, DrawableBase drawable)
    {
        var textures = drawable.ShaderGroup?.TextureDictionary?.Textures?.data_items;
        if (textures != null)
            foreach (var tex in textures)
                if (tex?.Name != null)
                    model.EmbeddedTextures[tex.Name] = new TextureInfo(tex.Name, tex.Width, tex.Height,
                        Math.Max((int)tex.Levels, 1), tex.Format.ToString().Replace("D3DFMT_", ""), tex);
    }

    private static ModelMesh? ToMesh(DrawableGeometry g, Matrix? transform)
    {
        var vd = g.VertexData ?? g.VertexBuffer?.Data1;
        var indices = g.IndexBuffer?.Indices;
        var info = vd?.Info;
        if (vd == null || info == null || indices == null || vd.VertexCount == 0) return null;

        bool Has(int c) => ((info.Flags >> c) & 1) == 1;
        const int Position = 0, Normal = 3, TexCoord0 = 6;
        if (!Has(Position)) return null;

        int n = vd.VertexCount;
        var pos = new float[n * 3];
        var nrm = new float[n * 3];
        var uv = new float[n * 2];
        var normalType = Has(Normal) ? info.GetComponentType(Normal) : (VertexComponentType)0;
        var uvType = Has(TexCoord0) ? info.GetComponentType(TexCoord0) : (VertexComponentType)0;

        for (int v = 0; v < n; v++)
        {
            var p = vd.GetVector3(v, Position);
            Vector3 nn = Vector3.UnitZ;
            if (Has(Normal))
            {
                nn = normalType == VertexComponentType.RGBA8SNorm ? ToV3(vd.GetRGBA8SNorm(v, Normal)) : vd.GetVector3(v, Normal);
            }
            if (transform is Matrix t)
            {
                p = Vector3.TransformCoordinate(p, t);
                nn = Vector3.TransformNormal(nn, t);
            }
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)) return null; // broken transform: skip the mesh
            pos[v * 3] = p.X; pos[v * 3 + 1] = p.Y; pos[v * 3 + 2] = p.Z;
            nrm[v * 3] = nn.X; nrm[v * 3 + 1] = nn.Y; nrm[v * 3 + 2] = nn.Z;
            if (Has(TexCoord0))
            {
                Vector2 t2 = uvType switch
                {
                    VertexComponentType.Half2 => ToV2(vd.GetHalf2(v, TexCoord0)),
                    VertexComponentType.Float2 => vd.GetVector2(v, TexCoord0),
                    _ => Vector2.Zero,
                };
                uv[v * 2] = t2.X; uv[v * 2 + 1] = t2.Y;
            }
        }

        int count = Math.Min(indices.Length, (int)g.IndicesCount > 0 ? (int)g.IndicesCount : indices.Length);
        count -= count % 3;
        var idx = new int[count];
        for (int i = 0; i < count; i++)
        {
            int k = indices[i];
            idx[i] = k < n ? k : 0;
        }

        return new ModelMesh
        {
            Positions = pos, Normals = nrm, TexCoords = uv, Indices = idx,
            DiffuseTexture = DiffuseName(g.Shader),
            Shader = g.Shader?.Name.ToString() ?? "",
        };
    }

    private static Vector3 ToV3(Vector4 v) => new(v.X, v.Y, v.Z);

    private static Vector2 ToV2(Half2 h) => new((float)h.X, (float)h.Y);

    /// <summary>Name of the texture in the shader's DiffuseSampler slot (falls back to the first texture).</summary>
    private static string? DiffuseName(ShaderFX? shader)
    {
        var block = shader?.ParametersList;
        var ps = block?.Parameters;
        if (ps == null) return null;
        string? first = null;
        for (int i = 0; i < ps.Length; i++)
        {
            if (ps[i]?.DataType != 0 || ps[i].Data is not TextureBase tex || string.IsNullOrEmpty(tex.Name)) continue;
            first ??= tex.Name;
            if (block!.Hashes != null && i < block.Hashes.Length && (uint)block.Hashes[i] == (uint)ShaderParamNames.DiffuseSampler)
                return tex.Name;
        }
        return first;
    }
}
