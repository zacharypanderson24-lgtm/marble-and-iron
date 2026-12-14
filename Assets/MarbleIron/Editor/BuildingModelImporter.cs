using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Imports a <c>.mimesh</c> model (buildings, fields, trees; see tools/buildings) as a prefab with one mesh
    /// and the shared <c>Buildings</c> material (D21). The file is gzip; inside: header, atlas slot table,
    /// then per-vertex position (float3, Unity frame, origin at the footprint centre on the ground), normal
    /// (sbyte4), tiling UV (float2), slot index (ushort), colour (rgba8), then 16- or 32-bit indices.
    /// UV channel 1 gets each vertex's atlas slot as a Vector4 for the BuildingAtlas shader.
    /// </summary>
    [ScriptedImporter(1, "mimesh")]
    public sealed class BuildingModelImporter : ScriptedImporter
    {
        public const string MaterialPath = "Assets/MarbleIron/Art/Materials/Buildings.mat";
        public const string ModelsFolder = "Assets/MarbleIron/Art/Buildings/Models";

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            var mesh = Read(File.ReadAllBytes(ctx.assetPath), name);

            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            ctx.DependsOnSourceAsset(MaterialPath);
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

            ctx.AddObjectToAsset("mesh", mesh);
            ctx.AddObjectToAsset("prefab", go);
            ctx.SetMainObject(go);
        }

        /// <summary>Parses a .mimesh file into a mesh. Throws on a malformed file.</summary>
        public static Mesh Read(byte[] fileBytes, string name)
        {
            byte[] b;
            using (var input = new GZipStream(new MemoryStream(fileBytes), CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                input.CopyTo(output);
                b = output.ToArray();
            }
            var r = new BinaryReader(new MemoryStream(b));
            if (r.ReadByte() != 'M' || r.ReadByte() != 'I' || r.ReadByte() != 'M' || r.ReadByte() != '2')
                throw new InvalidDataException(name + ": not a MIM2 model");
            uint version = r.ReadUInt32();
            if (version != 2) throw new InvalidDataException(name + ": unsupported version " + version);
            int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32(), indexBits = (int)r.ReadUInt32(), ns = (int)r.ReadUInt32();
            var bmin = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var bmax = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var slots = new Vector4[ns];
            for (int i = 0; i < ns; i++) slots[i] = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

            var pos = new List<Vector3>(nv);
            for (int i = 0; i < nv; i++) pos.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            var nrm = new List<Vector3>(nv);
            for (int i = 0; i < nv; i++)
            {
                var n = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()) / 127f;
                r.ReadSByte();
                nrm.Add(n.normalized);
            }
            var uv = new List<Vector2>(nv);
            for (int i = 0; i < nv; i++) uv.Add(new Vector2(r.ReadSingle(), r.ReadSingle()));
            var slot = new List<Vector4>(nv);
            for (int i = 0; i < nv; i++) slot.Add(slots[r.ReadUInt16()]);
            var col = new List<Color32>(nv);
            for (int i = 0; i < nv; i++) col.Add(new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte()));
            var idx = new int[ni];
            for (int i = 0; i < ni; i++) idx[i] = indexBits == 16 ? r.ReadUInt16() : (int)r.ReadUInt32();
            if (r.BaseStream.Position != b.Length) throw new InvalidDataException(name + ": unexpected trailing data");

            var mesh = new Mesh { name = name, indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, slot);
            mesh.SetColors(col);
            mesh.SetIndices(idx, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds((bmin + bmax) * 0.5f, bmax - bmin);
            mesh.UploadMeshData(false);
            return mesh;
        }
    }

    /// <summary>
    /// Import rules for the building atlas: exact pixels (no compression), point filtering, mipmaps for
    /// zoomed-out views (each slot has a wrapped margin, so low mips stay clean), clamp at the atlas edge.
    /// </summary>
    public sealed class BuildingAtlasImportRules : AssetPostprocessor
    {
        public const string AtlasPath = "Assets/MarbleIron/Art/Buildings/BuildingAtlas.png";
        private static readonly string[] Platforms = { "Standalone", "Android", "iPhone" };

        private void OnPreprocessTexture()
        {
            if (assetPath != AtlasPath) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 2048;
            foreach (var platform in Platforms)
            {
                var s = ti.GetPlatformTextureSettings(platform);
                s.overridden = true;
                s.format = TextureImporterFormat.RGBA32;
                s.textureCompression = TextureImporterCompression.Uncompressed;
                s.maxTextureSize = 2048;
                ti.SetPlatformTextureSettings(s);
            }
        }
    }
}
