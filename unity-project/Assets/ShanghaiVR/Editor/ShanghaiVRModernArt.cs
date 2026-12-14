#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ShanghaiVR.EditorTools
{
    // Reusable, visual-only detail for the 1.4 rainy street sample. Gameplay proxies remain in the main builder.
    public static partial class ShanghaiVRBuilderMenu
    {
        private static void SetCampaignMeshesReadable(bool readable)
        {
            // CombineMeshes needs readable sources during generation. The shipped static campaign does not
            // rewrite these meshes at runtime, so close their CPU-readable copies only after the scene is built.
            foreach (string file in Directory.GetFiles(SettingsFolder + "/Meshes", "*.asset", SearchOption.TopDirectoryOnly))
            {
                var mesh = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(file.Replace('\\', '/'));
                if (mesh == null) continue;
                var serialized = new UnityEditor.SerializedObject(mesh);
                var property = serialized.FindProperty("m_IsReadable");
                if (property == null || property.boolValue == readable) continue;
                property.boolValue = readable;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                UnityEditor.EditorUtility.SetDirty(mesh);
            }
        }

        private static GameObject DetailMesh(Transform parent, string name, Mesh mesh, Material material,
            Vector3 position, bool batch = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (batch) StageDetails?.Add(go.GetComponent<MeshFilter>());
            SetStatic(go, true);
            return go;
        }

        private static Mesh CachedDetailMesh(string key, Func<Mesh> build)
        {
            if (WorldMeshes.TryGetValue(key, out var cached)) return cached;
            string path = SettingsFolder + "/Meshes/" + key + ".asset";
            var mesh = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = build();
                mesh.name = key;
                UnityEditor.AssetDatabase.CreateAsset(mesh, path);
            }
            WorldMeshes.Add(key, mesh);
            return mesh;
        }

        private static float Noise(int x, int y, int seed = 0)
        {
            float value = Mathf.Sin(x * 127.1f + y * 311.7f + seed * 74.7f) * 43758.5453f;
            return value - Mathf.Floor(value);
        }

        private static float SignedPow(float value, float power) => Mathf.Sign(value) * Mathf.Pow(Mathf.Abs(value), power);

        private static void ModernRoadVisual(Transform route, int index, int beat)
        {
            bool interior = index == 2 || (index == 7 && beat == 2) || (index == 11 && beat == 2);
            bool timber = (index == 3 && (beat == 0 || beat == 3)) || (index == 10 && beat == 3);
            bool roof = index == 5 && beat == 0;
            // The final route activates its tatami chamber in place; do not cover it with outdoor setts.
            if (index == 15 && beat == 3) return;
            if (interior || timber || roof || CampaignRoute.Has(index, beat, RouteFeature.Boat) || index == 8 ||
                index == 5 && beat == 2) return;
            var mesh = CachedDetailMesh("Modern_CobbledStreet_16m_v2", BuildCobbleMesh);
            bool rain = index == 1 || index == 6 || index == 7 || index == 8 || index == 11 || index == 14;
            var cobble = rain ? WorldMaterial("OvercastWetCobble") :
                WorldTint("ModernGraniteSetts", "StoneTrim", new Color(.58f, .64f, .62f), .70f);
            var mortar = rain ? WorldTint("OvercastCobbleMortar", "WetCobbleRoad", new Color(.30f, .34f, .36f), .96f) :
                WorldTint("CobbleMortar", "WetCobbleRoad", new Color(.34f, .38f, .37f), .94f);
            for (int segment = 0; segment < 5; segment++)
            {
                float z = 16f - segment * 16f;
                Box(route, "RecessedCobbleMortar", new Vector3(0f, .001f, z), new Vector3(11.1f, .004f, 16f), mortar);
                DetailMesh(route, "Irregular granite setts", mesh, cobble, new Vector3(0f, .002f, z), false);
            }
        }

        private static Mesh BuildCobbleMesh()
        {
            var vertices = new List<Vector3>(22000);
            var uv = new List<Vector2>(22000);
            var triangles = new List<int>(33000);
            const float pitchX = .40f, pitchZ = .30f;
            for (int row = 0; row < 53; row++)
            {
                float z = -7.80f + row * pitchZ;
                for (int column = 0; column < 28; column++)
                {
                    float x = -5.42f + column * pitchX + (row % 2 == 0 ? 0f : pitchX * .5f);
                    if (x > 5.44f) continue;
                    float n = Noise(column, row, 4), m = Noise(column, row, 9);
                    Vector3 centre = new Vector3(x + (n - .5f) * .014f, .004f + m * .003f, z + (m - .5f) * .010f);
                    Vector2 size = new Vector2(pitchX - .018f - n * .008f, pitchZ - .016f - m * .007f);
                    AddSett(vertices, uv, triangles, centre, size, .004f + n * .003f, (m - .5f) * .045f);
                }
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddSett(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            Vector3 centre, Vector2 size, float height, float yaw)
        {
            Quaternion rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            Vector3[] bottom = new Vector3[4], top = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float x = (i == 0 || i == 3 ? -.5f : .5f) * size.x;
                float z = (i < 2 ? .5f : -.5f) * size.y;
                bottom[i] = centre + rotation * new Vector3(x, 0f, z);
                top[i] = centre + rotation * new Vector3(x * .94f, height, z * .92f);
            }
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                AddQuad(vertices, uv, triangles, bottom[i], bottom[next], top[next], top[i]);
            }
            AddQuad(vertices, uv, triangles, top[0], top[1], top[2], top[3]);
        }

        private static void AddQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int k = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uv.Add(new Vector2(a.x, a.z)); uv.Add(new Vector2(b.x, b.z));
            uv.Add(new Vector2(c.x, c.z)); uv.Add(new Vector2(d.x, d.z));
            triangles.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
        }

        private static void ModernSandbagCover(Transform parent, string name, Vector3 position, Vector3 size)
        {
            var root = Group(parent, name, position);
            var burlap = WorldTint("ModernBurlap", "BurlapSack", new Color(.68f, .72f, .65f), .92f);
            var seam = WorldTint("SackSeam", "BurlapSack", new Color(.45f, .42f, .32f), .96f);
            var thread = WorldTint("SackThread", "BurlapSack", new Color(.82f, .77f, .57f), .94f);
            var mesh = CachedDetailMesh("Modern_PressedSandbag_v2", BuildSandbagMesh);
            int rows = Mathf.Max(2, Mathf.RoundToInt(size.y / .255f));
            int columns = Mathf.Max(2, Mathf.RoundToInt(size.x / .66f));
            float bagHeight = size.y / rows * 1.06f;
            float bagWidth = size.x / columns * 1.09f;
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int id = row * 17 + column;
                    float x = (column - (columns - 1) * .5f) * (size.x / columns) + (row % 2 == 0 ? -.035f : .035f);
                    float y = (row + .5f) * size.y / rows;
                    var bag = Group(root, "Pressed stitched sack", new Vector3(x, y, (Noise(id, row, 3) - .5f) * .035f),
                        (Noise(id, row, 7) - .5f) * 8f + (row % 2 == 0 ? 0f : 180f));
                    var visual = DetailMesh(bag, "Flattened woven burlap", mesh, burlap, Vector3.zero);
                    visual.transform.localScale = new Vector3(bagWidth, bagHeight, size.z);
                    float w = bagWidth, h = bagHeight, d = size.z;
                    Beam(bag, "Sewn front welt", new Vector3(-w * .43f, 0f, d * .47f),
                        new Vector3(w * .43f, 0f, d * .47f), .007f, seam);
                    Beam(bag, "Sewn rear welt", new Vector3(-w * .43f, 0f, -d * .47f),
                        new Vector3(w * .43f, 0f, -d * .47f), .006f, seam);
                    for (int stitch = 0; stitch < 8; stitch++)
                    {
                        float sx = Mathf.Lerp(-w * .38f, w * .38f, stitch / 7f);
                        Beam(bag, "Individual lock stitch", new Vector3(sx, -.012f, d * .483f),
                            new Vector3(sx + .008f, .012f, d * .483f), .0028f, thread);
                    }
                    // Small folded ears break the remaining rounded-box silhouette.
                    Box(bag, "Folded sack corner", new Vector3(-w * .43f, h * .08f, 0f),
                        new Vector3(.07f, h * .38f, d * .72f), burlap).transform.localRotation = Quaternion.Euler(0f, 0f, -11f);
                }
        }

        private static Mesh BuildSandbagMesh()
        {
            const int segments = 20, rings = 12;
            var vertices = new List<Vector3>((segments + 1) * (rings + 1));
            var uv = new List<Vector2>(vertices.Capacity);
            var triangles = new List<int>(segments * rings * 6);
            for (int ring = 0; ring <= rings; ring++)
            {
                float latitude = -Mathf.PI * .5f + Mathf.PI * ring / rings;
                for (int segment = 0; segment <= segments; segment++)
                {
                    float longitude = Mathf.PI * 2f * segment / segments;
                    float x = SignedPow(Mathf.Cos(latitude) * Mathf.Cos(longitude), .56f) * .5f;
                    float y = SignedPow(Mathf.Sin(latitude), .66f) * .5f;
                    float z = SignedPow(Mathf.Cos(latitude) * Mathf.Sin(longitude), .56f) * .5f;
                    y = Mathf.Max(y, -.43f + .025f * Mathf.Sin(longitude * 3f));
                    float wrinkle = Mathf.Sin(longitude * 7f + ring * 1.7f) * .006f * Mathf.Cos(latitude);
                    vertices.Add(new Vector3(x + wrinkle * Mathf.Cos(longitude), y, z + wrinkle * Mathf.Sin(longitude)));
                    uv.Add(new Vector2(segment / (float)segments, ring / (float)rings));
                }
            }
            for (int ring = 0; ring < rings; ring++)
                for (int segment = 0; segment < segments; segment++)
                {
                    int a = ring * (segments + 1) + segment, b = a + 1;
                    int c = a + segments + 1, d = c + 1;
                    triangles.AddRange(new[] { a, c, b, b, c, d });
                }
            var mesh = new Mesh();
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private static void BuildModernBankSample(Transform stage)
        {
            var iron = WorldMaterial("WroughtIron");
            var stone = WorldMaterial("StoneTrim");
            var wood = WorldMaterial("WoodShutter");
            var brass = WorldMaterial("AgedBrass");
            var repair = PbrVariant("RainRoadRepair", "WetCobbleRoad", "environment/road-repair",
                new Color(.72f, .76f, .73f), .68f);
            var damp = WorldTint("BankRisingDamp", "StoneTrim", new Color(.43f, .48f, .45f), .94f);

            // The 15-25 m playable sample: layered masonry, rainwater hardware and deep period doorways.
            for (float z = 6f; z >= -38f; z -= 7.3f)
            {
                Beam(stage, "Bank cast-iron downpipe", new Vector3(8.82f, .35f, z),
                    new Vector3(8.82f, 11.8f, z), .075f, iron);
                for (float y = 1.1f; y < 11f; y += 2.7f)
                    Box(stage, "Downpipe wall bracket", new Vector3(8.91f, y, z), new Vector3(.19f, .045f, .12f), iron);
                Box(stage, "Stone course shadow", new Vector3(8.94f, .55f, z - 2.4f),
                    new Vector3(.045f, .12f, 4.4f), damp);
            }
            for (float y = 1.2f; y < 12.8f; y += 1.25f)
            {
                Box(stage, "Bank horizontal stone joint", new Vector3(8.965f, y, -15f),
                    new Vector3(.025f, .018f, 51.5f), damp);
                int row = Mathf.RoundToInt(y / 1.25f);
                for (float z = -39.5f + (row % 2) * 1.2f; z < 10f; z += 2.4f)
                    Box(stage, "Bank staggered ashlar joint", new Vector3(8.966f, y + .60f, z),
                        new Vector3(.026f, 1.16f, .018f), damp);
            }
            foreach (float z in new[] { -5f, -18f, -31f })
            {
                var doorway = Group(stage, "Recessed Shikumen doorway", new Vector3(-7.22f, 0f, z), 90f);
                Box(doorway, "Deep doorway shadow", new Vector3(0f, 1.25f, 0f), new Vector3(1.65f, 2.5f, .12f), wood);
                foreach (int side in new[] { -1, 1 })
                {
                    Box(doorway, "Stone door jamb", new Vector3(side * .89f, 1.3f, .14f),
                        new Vector3(.16f, 2.65f, .30f), stone);
                    Box(doorway, "Raised door panel", new Vector3(side * .40f, .82f, .085f),
                        new Vector3(.65f, 1.25f, .075f), wood);
                    Box(doorway, "Door stile", new Vector3(side * .76f, 1.23f, .16f),
                        new Vector3(.07f, 2.35f, .09f), wood);
                }
                Box(doorway, "Door lintel", new Vector3(0f, 2.68f, .15f), new Vector3(1.98f, .19f, .34f), stone);
                Box(doorway, "Transom frame", new Vector3(0f, 2.12f, .14f), new Vector3(1.58f, .07f, .12f), wood);
                Box(doorway, "Brass lock plate", new Vector3(.12f, 1.12f, .17f), new Vector3(.055f, .17f, .018f), brass);
                Round(doorway, "Door pull", new Vector3(.12f, 1.16f, .205f), new Vector3(.045f, .045f, .035f), brass);
                Box(doorway, "Worn stone threshold", new Vector3(0f, .055f, .36f), new Vector3(1.96f, .11f, .68f), stone);
            }

            // Irregular, non-colliding repairs and shallow puddles; the original floor proxy is untouched.
            var repairMesh = CachedDetailMesh("Modern_RoadRepairPatch", () => PatchMesh(19));
            DetailMesh(stage, "Feathered asphalt repair", repairMesh, repair, new Vector3(-2.7f, .032f, -15.5f));
            var puddle = WorldTint("ShallowRainPuddle", "WindowGlass", new Color(.20f, .27f, .29f), .055f);
            puddle.SetFloat("metallicFactor", .05f);
            var puddleMesh = CachedDetailMesh("Modern_ShallowPuddle", () => PatchMesh(27));
            foreach (var position in new[] { new Vector3(4.65f, .014f, -11f), new Vector3(-4.8f, .014f, -23f),
                         new Vector3(2.2f, .014f, -28f) })
                DetailMesh(stage, "Reflective gutter puddle", puddleMesh, puddle, position);

            // Visual-only skyline beyond the authored arch: varied heights and setbacks replace the grey void.
            for (int i = 0; i < 5; i++)
            {
                float x = -20f + i * 10f, z = -65f - (i % 2) * 6f, height = 10f + (i * 7 % 9);
                var backdrop = Group(stage, "Layered distant Shanghai block", new Vector3(x, 0f, z));
                var wall = WorldMaterial(i % 3 == 0 ? "RedBrick" : i % 3 == 1 ? "GreyBrick" : "AgedPlaster");
                Box(backdrop, "Distant masonry", Vector3.up * height * .5f, new Vector3(9.2f, height, 8f), wall);
                Box(backdrop, "Setback roof", new Vector3(0f, height + .25f, 0f), new Vector3(8.6f, .5f, 7.4f), stone);
                Box(backdrop, "Chimney silhouette", new Vector3(2.4f, height + 1.2f, -1.2f),
                    new Vector3(.85f, 2.1f, 1.1f), wall);
                for (int column = 0; column < 3; column++)
                    for (float y = 2.1f; y < height - 1f; y += 2.6f)
                    {
                        Box(backdrop, "Distant recessed window", new Vector3(-2.7f + column * 2.7f, y, 4.025f),
                            new Vector3(1.05f, 1.45f, .055f), wood);
                        Box(backdrop, "Distant window sill", new Vector3(-2.7f + column * 2.7f, y - .78f, 4.12f),
                            new Vector3(1.22f, .12f, .24f), stone);
                    }
            }
        }

        private static Mesh PatchMesh(int seed)
        {
            const int sections = 28;
            var vertices = new List<Vector3> { Vector3.zero };
            var uv = new List<Vector2> { new Vector2(.5f, .5f) };
            var triangles = new List<int>();
            for (int i = 0; i < sections; i++)
            {
                float angle = i * Mathf.PI * 2f / sections;
                float radius = .78f + Noise(i, seed, 2) * .34f;
                Vector3 point = new Vector3(Mathf.Cos(angle) * radius * 1.75f, 0f, Mathf.Sin(angle) * radius * .72f);
                vertices.Add(point); uv.Add(new Vector2(point.x, point.z));
            }
            for (int i = 0; i < sections; i++) triangles.AddRange(new[] { 0, 1 + (i + 1) % sections, 1 + i });
            var mesh = new Mesh();
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
#endif
