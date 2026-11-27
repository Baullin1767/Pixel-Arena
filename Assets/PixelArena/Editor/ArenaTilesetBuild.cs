using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace PixelArena
{
    /// <summary>The supplied JPG is an illustrated terrain sample, not a uniform sprite grid.
    /// Extract clean material patches, then assemble matching corner tiles from those patches.</summary>
    public static class ArenaTilesetBuild
    {
        const string Source = "Assets/PixelArena/Img/photo_2026-11-03_17-09-29.jpg";
        const string Art = "Assets/PixelArena/Art/Terrain";
        const int TileSize = 128;
        const int Gutter = 2;
        const int Cell = TileSize + Gutter * 2;

        [MenuItem("Pixel Arena/Apply Photo Tileset To Arena")]
        public static void ApplyToArena()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before applying terrain.");
            var scene = SceneManager.GetSceneByPath(MvpBuild.ArenaPath);
            bool wasLoaded = scene.IsValid() && scene.isLoaded;
            if (wasLoaded && scene.isDirty)
                throw new InvalidOperationException("Save the Arena scene before applying terrain.");
            if (!wasLoaded) scene = EditorSceneManager.OpenScene(MvpBuild.ArenaPath, OpenSceneMode.Additive);
            try
            {
                Apply(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                WritePreview(scene);
                Debug.Log("[PixelArena] Photo terrain installed: 3 patches, 32 corner tiles, textured arena. Preview: Captures/tileset-arena.png");
            }
            finally
            {
                if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }

        public static void Apply(Scene scene)
        {
            var root = scene.GetRootGameObjects().Single(r => r.name == "Pixel Arena Geometry");
            Directory.CreateDirectory(Art + "/Tiles");
            Directory.CreateDirectory(Art + "/Meshes");
            AssetDatabase.Refresh();
            var source = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!source.LoadImage(File.ReadAllBytes(Source))) throw new InvalidOperationException("Cannot decode terrain JPG.");
            // Coordinates are measured from the top-left of the original 1254 x 1254 image.
            if (source.width != 1254 || source.height != 1254)
                throw new InvalidOperationException("Terrain source dimensions changed; update patch coordinates first.");
            var grass = Patch(source, "Grass", 920, 960, 256);
            var stone = Patch(source, "Stone", 92, 4, 120);
            var blue = Patch(source, "BlueStone", 410, 324, 120);
            UnityEngine.Object.DestroyImmediate(source);
            var grassMat = Material("Grass", grass, Color.white);
            var stoneMat = Material("Stone", stone, Color.white);
            var blueMat = Material("BlueStone", blue, new Color(.8f, .88f, 1f));
            var roadAtlas = BuildCornerTiles(grass, stone, "Road");
            BuildCornerTiles(grass, blue, "Blue");
            var roadMat = Material("RoadAtlas", roadAtlas, Color.white);

            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name == "Terrain paths") continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                // Keep the orange interactive alarm readable among blue/stone surfaces.
                if (filter.name == "Alarm button") continue;
                if (filter.name == "Floor")
                {
                    // Retain the original solid floor and its exact collision volume.
                    filter.sharedMesh = StoreMesh("Floor", BoxMesh(filter.transform.localScale));
                    renderer.sharedMaterials = new[] { stoneMat, grassMat };
                    continue;
                }
                bool accent = filter.name.Contains("platform") || filter.name == "Cross bridge"
                    || filter.name.StartsWith("Central cover") || filter.name.StartsWith("Ladder rung")
                    || filter.name == "Blast door" || filter.name == "Roof";
                filter.sharedMesh = StoreMesh(filter.name, BoxMesh(filter.transform.localScale));
                renderer.sharedMaterials = new[] { stoneMat, accent ? blueMat : stoneMat };
                if (filter.name == "Blast door" || filter.name.StartsWith("Ladder rung"))
                    renderer.sharedMaterials = new[] { blueMat, blueMat };
            }
            var oldPaths = root.transform.Find("Terrain paths");
            if (oldPaths != null) UnityEngine.Object.DestroyImmediate(oldPaths.gameObject);
            var paths = new GameObject("Terrain paths", typeof(MeshFilter), typeof(MeshRenderer));
            paths.transform.SetParent(root.transform, false);
            paths.GetComponent<MeshFilter>().sharedMesh = StoreMesh("TerrainPaths", GroundMesh());
            paths.GetComponent<MeshRenderer>().sharedMaterial = roadMat;
            EditorSceneManager.MarkSceneDirty(scene);
        }

        static Texture2D Patch(Texture2D source, string name, int left, int top, int size)
        {
            // Mirror the clean crop into a repeatable patch: every opposite edge matches.
            var texture = new Texture2D(size * 2, size * 2, TextureFormat.RGB24, false);
            var pixels = new Color[size * size * 4];
            for (int y = 0; y < size * 2; y++)
                for (int x = 0; x < size * 2; x++)
                {
                    int sx = x < size ? x : size * 2 - 1 - x;
                    int sy = y < size ? y : size * 2 - 1 - y;
                    pixels[y * size * 2 + x] = source.GetPixel(left + sx, source.height - top - size + sy);
                }
            texture.SetPixels(pixels);
            texture.Apply();
            return SaveTexture(texture, Art + "/" + name + ".png", true, false);
        }

        static Texture2D BuildCornerTiles(Texture2D grass, Texture2D terrain, string family)
        {
            var atlas = new Texture2D(Cell * 4, Cell * 4, TextureFormat.RGB24, false);
            for (int mask = 0; mask < 16; mask++)
            {
                var tile = new Texture2D(TileSize, TileSize, TextureFormat.RGB24, false);
                var colors = new Color[TileSize * TileSize];
                for (int y = 0; y < TileSize; y++)
                    for (int x = 0; x < TileSize; x++)
                    {
                        float u = x / (float)(TileSize - 1), v = y / (float)(TileSize - 1);
                        // Bits: bottom-left, bottom-right, top-right, top-left. Shared corner
                        // values give identical edges for straight paths, bends and junctions.
                        float bottom = Mathf.Lerp((mask & 1) != 0 ? 1 : 0, (mask & 2) != 0 ? 1 : 0, u);
                        float top = Mathf.Lerp((mask & 8) != 0 ? 1 : 0, (mask & 4) != 0 ? 1 : 0, u);
                        float field = Mathf.Lerp(bottom, top, v);
                        float blend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.47f, .53f, field));
                        Color a = grass.GetPixelBilinear(u, v), b = terrain.GetPixelBilinear(u, v);
                        // A narrow dark seam outlines the stone against the grass.
                        b *= Mathf.Lerp(.72f, 1f, Mathf.InverseLerp(.5f, .58f, field));
                        b.a = 1;
                        colors[y * TileSize + x] = Color.Lerp(a, b, blend);
                    }
                tile.SetPixels(colors);
                tile.Apply();
                for (int y = 0; y < Cell; y++)
                    for (int x = 0; x < Cell; x++)
                        atlas.SetPixel(mask % 4 * Cell + x, mask / 4 * Cell + y,
                            colors[Mathf.Clamp(y - Gutter, 0, TileSize - 1) * TileSize + Mathf.Clamp(x - Gutter, 0, TileSize - 1)]);
                string path = Art + "/Tiles/" + family + "_" + mask.ToString("D2") + ".png";
                SaveTexture(tile, path, false, true);
                var tilePath = Path.ChangeExtension(path, ".asset");
                var asset = AssetDatabase.LoadAssetAtPath<Tile>(tilePath);
                if (asset == null) { asset = ScriptableObject.CreateInstance<Tile>(); AssetDatabase.CreateAsset(asset, tilePath); }
                asset.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                asset.colliderType = Tile.ColliderType.None;
                EditorUtility.SetDirty(asset);
            }
            atlas.Apply();
            return SaveTexture(atlas, Art + "/" + family + "Atlas.png", false, false);
        }

        static Texture2D SaveTexture(Texture2D texture, string path, bool repeat, bool sprite)
        {
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (sprite) { importer.spriteImportMode = SpriteImportMode.Single; importer.spritePixelsPerUnit = 64; }
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = repeat;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Material(string name, Texture2D texture, Color color)
        {
            string path = Art + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", .05f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static Mesh StoreMesh(string name, Mesh mesh)
        {
            string path = Art + "/Meshes/" + name.Replace(' ', '_') + ".asset";
            var previous = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            mesh.name = name;
            if (previous == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, previous);
            UnityEngine.Object.DestroyImmediate(mesh);
            return previous;
        }

        static Mesh BoxMesh(Vector3 size)
        {
            var vertices = new List<Vector3>(); var uv = new List<Vector2>();
            var sides = new List<int>(); var top = new List<int>();
            void Face(Vector3 normal, Vector3 right, Vector3 up, float width, float height, bool cap)
            {
                int i = vertices.Count;
                vertices.Add((normal - right - up) * .5f); vertices.Add((normal + right - up) * .5f);
                vertices.Add((normal + right + up) * .5f); vertices.Add((normal - right + up) * .5f);
                uv.Add(Vector2.zero); uv.Add(new Vector2(width / 2, 0));
                uv.Add(new Vector2(width / 2, height / 2)); uv.Add(new Vector2(0, height / 2));
                (cap ? top : sides).AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            Face(Vector3.forward, Vector3.right, Vector3.up, size.x, size.y, false);
            Face(Vector3.back, Vector3.left, Vector3.up, size.x, size.y, false);
            Face(Vector3.right, Vector3.back, Vector3.up, size.z, size.y, false);
            Face(Vector3.left, Vector3.forward, Vector3.up, size.z, size.y, false);
            Face(Vector3.up, Vector3.right, Vector3.back, size.x, size.z, true);
            Face(Vector3.down, Vector3.right, Vector3.forward, size.x, size.z, false);
            var mesh = new Mesh { subMeshCount = 2 };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv);
            mesh.SetTriangles(sides, 0); mesh.SetTriangles(top, 1); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        static bool RoadCorner(float x, float z)
        {
            // Routes connect the southern spawns, stair approach, ladder and bunker entrance.
            return (Mathf.Abs(x) <= 2 && z >= -22 && z <= 20)
                || (Mathf.Abs(z + 20) <= 2 && Mathf.Abs(x) <= 20)
                || (Mathf.Abs(z + 8) <= 2 && Mathf.Abs(x) <= 14)
                || (Mathf.Abs(x + 14) <= 2 && z >= -20 && z <= -8)
                || (Mathf.Abs(x - 10) <= 2 && z >= -8 && z <= 2)
                || (Mathf.Abs(z - 16) <= 2 && Mathf.Abs(x) <= 20);
        }

        static Mesh GroundMesh()
        {
            var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            for (int z = 0; z < 24; z++) for (int x = 0; x < 24; x++)
            {
                float wx = -24 + x * 2, wz = -24 + z * 2;
                int mask = (RoadCorner(wx, wz) ? 1 : 0) | (RoadCorner(wx + 2, wz) ? 2 : 0)
                    | (RoadCorner(wx + 2, wz + 2) ? 4 : 0) | (RoadCorner(wx, wz + 2) ? 8 : 0);
                int i = vertices.Count;
                vertices.Add(new Vector3(wx, .006f, wz)); vertices.Add(new Vector3(wx, .006f, wz + 2));
                vertices.Add(new Vector3(wx + 2, .006f, wz + 2)); vertices.Add(new Vector3(wx + 2, .006f, wz));
                float u = (mask % 4 * Cell + Gutter + .5f) / (Cell * 4f);
                float v = (mask / 4 * Cell + Gutter + .5f) / (Cell * 4f);
                float span = (TileSize - 1f) / (Cell * 4f);
                uv.Add(new Vector2(u, v)); uv.Add(new Vector2(u, v + span));
                uv.Add(new Vector2(u + span, v + span)); uv.Add(new Vector2(u + span, v));
                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            var mesh = new Mesh(); mesh.SetVertices(vertices); mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        static void WritePreview(Scene scene)
        {
            var go = new GameObject("Terrain preview camera");
            SceneManager.MoveGameObjectToScene(go, scene);
            var camera = go.AddComponent<Camera>();
            var target = new RenderTexture(1400, 1100, 24);
            try
            {
                go.transform.position = new Vector3(40, 54, -48);
                go.transform.LookAt(new Vector3(0, 0, 1));
                camera.orthographic = true; camera.orthographicSize = 37;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.055f, .08f, .11f);
                camera.targetTexture = target; camera.Render();
                var previous = RenderTexture.active; RenderTexture.active = target;
                var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
                Directory.CreateDirectory("Captures"); File.WriteAllBytes("Captures/tileset-arena.png", texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture); RenderTexture.active = previous;
            }
            finally { camera.targetTexture = null; target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
