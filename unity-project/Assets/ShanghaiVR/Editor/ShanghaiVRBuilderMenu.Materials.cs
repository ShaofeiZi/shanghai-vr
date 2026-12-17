#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SpatialTracking;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace ShanghaiVR.EditorTools
{
    public static partial class ShanghaiVRBuilderMenu
    {
        private static GameObject LoadModel(string assetPath)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (model == null) throw new InvalidOperationException("GLB import failed: " + assetPath);
            return model;
        }

        private static void ConfigureTextureImports()
        {
            foreach (var file in Directory.GetFiles("Assets/ShanghaiVR/Textures", "*.png", SearchOption.AllDirectories))
            {
                var path = file.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) throw new InvalidOperationException("Missing texture importer: " + path);
                bool normal = path.EndsWith("_normal.png", StringComparison.Ordinal);
                bool data = normal || path.EndsWith("_orm.png", StringComparison.Ordinal);
                bool overlay = path.Contains("/decals/") || path.Contains("/vfx/");
                importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = !data;
                importer.alphaIsTransparency = overlay;
                importer.convertToNormalmap = false;
                importer.flipGreenChannel = false;
                importer.mipmapEnabled = true;
                importer.isReadable = false;
                importer.anisoLevel = overlay ? 2 : 4;
                importer.filterMode = FilterMode.Trilinear;
                importer.wrapMode = overlay ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                importer.npotScale = TextureImporterNPOTScale.None;
                // Do not reduce the 2048x1024 sign atlas or the existing 512px PBR sources.
                importer.maxTextureSize = 2048;
                importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = "Android",
                    overridden = true,
                    maxTextureSize = 2048,
                    format = data || path.Contains("/items/") || path.Contains("shop-signs")
                        ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6,
                    textureCompression = TextureImporterCompression.CompressedHQ,
                    compressionQuality = 100,
                });
                if (AssetDatabase.WriteImportSettingsIfDirty(path))
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
        }

        private static void ConfigureSky()
        {
            var importer = AssetImporter.GetAtPath(SkyPath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing overcast HDR: " + SkyPath);
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            var textureSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(textureSettings);
            textureSettings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            importer.SetTextureSettings(textureSettings);
            importer.sRGBTexture = false;
            importer.mipmapEnabled = true;
            importer.isReadable = false;
            importer.maxTextureSize = 128;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = 128,
                format = TextureImporterFormat.RGBAHalf,
                textureCompression = TextureImporterCompression.Uncompressed,
            });
            if (AssetDatabase.WriteImportSettingsIfDirty(SkyPath))
                AssetDatabase.ImportAsset(SkyPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var sky = AssetDatabase.LoadAssetAtPath<Cubemap>(SkyPath);
            if (sky == null) throw new InvalidOperationException("Overcast HDR cubemap import failed.");
            var shader = Shader.Find("Skybox/Cubemap");
            if (shader == null) throw new InvalidOperationException("Skybox/Cubemap shader is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(SettingsFolder + "/OvercastSky.mat");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, SettingsFolder + "/OvercastSky.mat");
            }
            material.shader = shader;
            material.SetTexture("_Tex", sky);
            material.SetFloat("_Exposure", 0.85f);
            material.SetFloat("_Rotation", 180f);
            EditorUtility.SetDirty(material);
            RenderSettings.skybox = material;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.defaultReflectionResolution = 128;
            RenderSettings.customReflectionTexture = sky;
            RenderSettings.reflectionIntensity = 0.9f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.77f, 0.83f, 0.87f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.54f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.23f, 0.25f, 0.26f);
            RenderSettings.ambientIntensity = 0.78f;
        }

        private static void PrepareMaterials(GameObject go)
        {
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = GetSharedMaterial(materials[i]);
                renderer.sharedMaterials = materials;
                renderer.receiveShadows = true;
            }
        }

        private static Material GetSharedMaterial(Material source)
        {
            if (source == null) throw new InvalidOperationException("Missing GLB material.");
            if (SharedMaterials.TryGetValue(source, out var shared)) return shared;
            string sourcePath = AssetDatabase.GetAssetPath(source);
            var path = SettingsFolder + "/Materials/" + Path.GetFileNameWithoutExtension(sourcePath) + "_" + source.name + ".mat";
            shared = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (shared == null)
            {
                shared = new Material(source);
                AssetDatabase.CreateAsset(shared, path);
            }
            else
            {
                shared.shader = source.shader;
                shared.CopyPropertiesFromMaterial(source);
            }
            shared.name = Path.GetFileNameWithoutExtension(path);
            shared.enableInstancing = true;
            string prefix;
            if (source.name == "ExtPlayerArms")
                prefix = "characters/ext/ExtPlayerArms";
            else if (source.name == "UniformCloth")
                prefix = sourcePath.EndsWith("/officer.glb", StringComparison.Ordinal)
                    ? "characters/officer-uniform" : "characters/soldier-uniform";
            else MaterialTextures.TryGetValue(source.name, out prefix);
            if (prefix != null)
            {
                // Keep the glTF shader: ORM is R=AO, G=roughness, B=metallic, not URP's mask layout.
                SetSourceTexture(shared, "baseColorTexture", prefix + "_basecolor.png");
                SetSourceTexture(shared, "normalTexture", prefix + "_normal.png");
                SetSourceTexture(shared, "metallicRoughnessTexture", prefix + "_orm.png");
                SetSourceTexture(shared, "occlusionTexture", prefix + "_orm.png");
            }
            else if (source.name.StartsWith("Ext", StringComparison.Ordinal))
            {
                // External Sketchfab character/weapon/vehicle textures exported as ASTC-compressed PNG assets
                // so Unity -nographics batchmode binds crisp, GPU-valid PBR maps.
                string extDir = source.name.StartsWith("ExtWep_", StringComparison.Ordinal) ? "items/ext/"
                    : source.name.StartsWith("ExtVeh_", StringComparison.Ordinal) ? "props/ext/"
                    : "characters/ext/";
                string extBase = extDir + source.name;
                if (File.Exists("Assets/ShanghaiVR/Textures/" + extBase + "_basecolor.png"))
                    SetSourceTexture(shared, "baseColorTexture", extBase + "_basecolor.png");
                if (File.Exists("Assets/ShanghaiVR/Textures/" + extBase + "_normal.png"))
                    SetSourceTexture(shared, "normalTexture", extBase + "_normal.png");
                if (File.Exists("Assets/ShanghaiVR/Textures/" + extBase + "_orm.png"))
                {
                    SetSourceTexture(shared, "metallicRoughnessTexture", extBase + "_orm.png");
                    SetSourceTexture(shared, "occlusionTexture", extBase + "_orm.png");
                }
            }
            if (source.name == "GreyBrick" || source.name == "RedBrick" || source.name == "AgedPlaster" ||
                source.name == "StoneTrim" || source.name == "SidewalkSlab")
            {
                // Apply world-space macro weathering & rising-damp shader to break repeating brick/plaster tiling.
                var buildingShader = Resources.Load<Shader>("ShanghaiVR/ShanghaiBuildingLit") ??
                    Shader.Find("ShanghaiVR/BuildingLit");
                if (buildingShader != null) shared.shader = buildingShader;
            }
            if (source.name == "CrateWood" || source.name == "WoodShutter" || source.name == "WalnutWood" ||
                source.name == "EnemyGunWood" || source.name == "ClutterWood" || source.name == "PoleWood" ||
                source.name == "LanternWood" || source.name == "SignFrameWood")
            {
                // Wood is dielectric: prevent the imported glTF defaults from producing metallic silver highlights.
                if (shared.HasProperty("metallicFactor")) shared.SetFloat("metallicFactor", 0f);
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", .92f);
                if (shared.HasProperty("normalScale")) shared.SetFloat("normalScale", .48f);
            }
            if (source.name == "WindowGlass")
            {
                if (shared.HasProperty("metallicFactor")) shared.SetFloat("metallicFactor", 0f);
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", .58f);
                if (shared.HasProperty("baseColorFactor")) shared.SetColor("baseColorFactor", new Color(.48f, .58f, .64f, 1f));
            }
            if (source.name == "LampWarmGlass")
                shared.SetColor("emissiveFactor", new Color(0.42f, 0.21f, 0.06f));
            if (source.name == "LanternPaper")
            {
                if (shared.HasProperty("emissiveFactor")) shared.SetColor("emissiveFactor", new Color(0.24f, 0.12f, 0.035f));
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", 0.94f);
                if (shared.HasProperty("metallicFactor")) shared.SetFloat("metallicFactor", 0f);
            }
            if (source.name == "WarmWindowGlass")
                shared.SetColor("emissiveFactor", new Color(0.32f, 0.18f, 0.07f));
            if (source.name == "GunSteel" && shared.HasProperty("baseColorFactor"))
            {
                shared.SetColor("baseColorFactor", new Color(0.86f, 0.90f, 0.96f, 1f));
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", 0.72f);
                if (shared.HasProperty("metallicFactor")) shared.SetFloat("metallicFactor", 0.90f);
            }
            if (source.name == "PlayerSkin" && shared.HasProperty("baseColorFactor"))
            {
                shared.SetColor("baseColorFactor", new Color(0.95f, 0.90f, 0.86f, 1f));
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", 0.72f);
            }
            if (source.name == "FaceSkin" && shared.HasProperty("baseColorFactor"))
            {
                shared.SetColor("baseColorFactor", new Color(0.96f, 0.92f, 0.88f, 1f));
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", 0.70f);
            }
            if (source.name == "CombatGlove" && shared.HasProperty("baseColorFactor"))
            {
                shared.SetColor("baseColorFactor", new Color(0.88f, 0.85f, 0.82f, 1f));
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", 0.68f);
            }
            if (source.name == "CarPaint" && shared.HasProperty("baseColorFactor"))
            {
                // Avoid pitch-black 1930s sedan bodies under linear URP lighting.
                shared.SetColor("baseColorFactor", new Color(0.95f, 1.0f, 0.98f, 1f));
                if (shared.HasProperty("metallicFactor")) shared.SetFloat("metallicFactor", 0.35f);
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", 0.42f);
            }
            if (source.name == "CoatCuff" && shared.HasProperty("baseColorFactor"))
            {
                shared.SetColor("baseColorFactor", new Color(0.82f, 0.84f, 0.86f, 1f));
                if (shared.HasProperty("roughnessFactor")) shared.SetFloat("roughnessFactor", 0.90f);
            }
            EditorUtility.SetDirty(shared);
            SharedMaterials.Add(source, shared);
            return shared;
        }

        private static void SetSourceTexture(Material material, string property, string relativePath)
        {
            if (!material.HasProperty(property))
                throw new InvalidOperationException($"PBR mapping failed: {material.name} / {property}.");
            string path = "Assets/ShanghaiVR/Textures/" + relativePath;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) throw new InvalidOperationException("Missing source PBR texture: " + path);
            material.SetTexture(property, texture);
        }

        private static Material WorldMaterial(string name)
        {
            if (WorldMaterials.TryGetValue(name, out var material)) return material;
            string lookup = name == "LeatherGear" ? "CameraLeather" : name;
            string[] models = { "environment/street-kit", "environment/street-surface", "props/street-clutter",
                "props/wood-crate", "props/car-1930", "props/awning", "items/smg", "items/folding-camera",
                "characters/player-hands", "characters/soldier" };
            foreach (string model in models)
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(ModelsFolder + "/" + model + ".glb"))
                    if (asset is Material source && (source.name == name || source.name == lookup))
                    {
                        material = GetSharedMaterial(source);
                        WorldMaterials.Add(name, material);
                        return material;
                    }
            throw new InvalidOperationException("Missing world palette material: " + name);
        }

        private static Material WorldTint(string name, string sourceName, Color tint, float roughness = 0.85f)
        {
            if (WorldMaterials.TryGetValue(name, out var material)) return material;
            var source = WorldMaterial(sourceName);
            string path = SettingsFolder + "/Materials/Campaign_" + name + ".mat";
            material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(source);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = source.shader;
                material.CopyPropertiesFromMaterial(source);
            }
            // Variants are separate assets. Never tint the original shared building or weapon material.
            material.SetColor("baseColorFactor", tint);
            material.SetFloat("roughnessFactor", roughness);
            material.name = "Campaign_" + name;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            WorldMaterials.Add(name, material);
            return material;
        }

        private static Material PbrVariant(string name, string sourceName, string prefix, Color tint, float roughness)
        {
            var material = WorldTint(name, sourceName, tint, roughness);
            SetSourceTexture(material, "baseColorTexture", prefix + "_basecolor.png");
            SetSourceTexture(material, "normalTexture", prefix + "_normal.png");
            SetSourceTexture(material, "metallicRoughnessTexture", prefix + "_orm.png");
            SetSourceTexture(material, "occlusionTexture", prefix + "_orm.png");
            return material;
        }

        private static Transform Group(Transform parent, string name, Vector3 position, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go.transform;
        }

        private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, bool collision = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.AddComponent<MeshFilter>().sharedMesh = WorldBoxMesh(size);
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            StageDetails?.Add(go.GetComponent<MeshFilter>());
            if (collision) go.AddComponent<BoxCollider>().size = size;
            SetStatic(go, true);
            return go;
        }

        private static Mesh WorldBoxMesh(Vector3 size)
        {
            string key = FormattableString.Invariant($"Box_{size.x:0.###}_{size.y:0.###}_{size.z:0.###}");
            if (WorldMeshes.TryGetValue(key, out var cached)) return cached;
            string path = SettingsFolder + "/Meshes/" + key + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                var v = new List<Vector3>(24);
                var uv = new List<Vector2>(24);
                var triangles = new List<int>(36);
                // Meter-scaled UVs on all six faces avoid stretching brick/wood across large facades.
                AddBoxFace(v, uv, triangles, Vector3.right * size.x * 0.5f, Vector3.back * size.z, Vector3.up * size.y);
                AddBoxFace(v, uv, triangles, Vector3.left * size.x * 0.5f, Vector3.forward * size.z, Vector3.up * size.y);
                AddBoxFace(v, uv, triangles, Vector3.up * size.y * 0.5f, Vector3.right * size.x, Vector3.back * size.z);
                AddBoxFace(v, uv, triangles, Vector3.down * size.y * 0.5f, Vector3.right * size.x, Vector3.forward * size.z);
                AddBoxFace(v, uv, triangles, Vector3.forward * size.z * 0.5f, Vector3.right * size.x, Vector3.up * size.y);
                AddBoxFace(v, uv, triangles, Vector3.back * size.z * 0.5f, Vector3.left * size.x, Vector3.up * size.y);
                mesh = new Mesh { name = key };
                mesh.SetVertices(v);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, path);
            }
            WorldMeshes.Add(key, mesh);
            return mesh;
        }

        private static void AddBoxFace(List<Vector3> v, List<Vector2> uv, List<int> triangles,
            Vector3 center, Vector3 horizontal, Vector3 vertical)
        {
            int first = v.Count;
            v.Add(center - horizontal * 0.5f - vertical * 0.5f);
            v.Add(center + horizontal * 0.5f - vertical * 0.5f);
            v.Add(center + horizontal * 0.5f + vertical * 0.5f);
            v.Add(center - horizontal * 0.5f + vertical * 0.5f);
            uv.Add(Vector2.zero);
            uv.Add(new Vector2(horizontal.magnitude, 0f));
            uv.Add(new Vector2(horizontal.magnitude, vertical.magnitude));
            uv.Add(new Vector2(0f, vertical.magnitude));
            triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
            triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
        }

        private static GameObject Round(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = material;
            StageDetails?.Add(go.GetComponent<MeshFilter>());
            SetStatic(go, true);
            return go;
        }

        private static void Beam(Transform parent, string name, Vector3 from, Vector3 to, float width, Material material)
        {
            var beam = Box(parent, name, (from + to) * 0.5f,
                new Vector3(width, width, Vector3.Distance(from, to)), material);
            beam.transform.localRotation = Quaternion.LookRotation(to - from);
        }

        private static Material CreateCampaignSky(Material template, string hdrPath, string name,
            int maxSize, float exposure, float rotation, out Cubemap reflection)
        {
            reflection = ImportSkyCubemap(hdrPath, maxSize);
            string path = SettingsFolder + "/" + name + ".mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (sky == null)
            {
                sky = new Material(template);
                AssetDatabase.CreateAsset(sky, path);
            }
            sky.CopyPropertiesFromMaterial(template);
            sky.SetTexture("_Tex", reflection);
            sky.SetFloat("_Exposure", exposure);
            sky.SetFloat("_Rotation", rotation);
            EditorUtility.SetDirty(sky);
            return sky;
        }

        private static ShanghaiCampaignWorld BuildCampaignWorld(GameObject root, Light sun)
        {
            if (GameSimulation.Stages.Length != 16 || CampaignRoute.Count != 4)
                throw new InvalidOperationException("The 1.3 campaign requires exactly 16 stages with four stations each.");
            var world = root.AddComponent<ShanghaiCampaignWorld>();
            world.Sun = sun;
            world.DaySky = RenderSettings.skybox;
            world.DayReflection = RenderSettings.customReflectionTexture as Cubemap;
            world.NightSky = CreateCampaignSky(world.DaySky, NightSkyPath, "NightDockSky", 256, .84f, 180f,
                out var nightCube);
            world.NightReflection = nightCube;
            world.BattleDaySky = CreateCampaignSky(world.DaySky, BattleDaySkyPath, "BattleDaySky", 512, 1.12f, 135f,
                out var battleDayCube);
            world.BattleDayReflection = battleDayCube;
            world.OvercastSky = CreateCampaignSky(world.DaySky, OvercastSkyPath, "OvercastRainSky", 512, .54f, 70f,
                out var overcastCube);
            world.OvercastReflection = overcastCube;
            world.SunsetSky = CreateCampaignSky(world.DaySky, SunsetSkyPath, "IndustrialSunsetSky", 512, .58f, 205f,
                out var sunsetCube);
            world.SunsetReflection = sunsetCube;
            PrepareCampaignMaterials();
            world.CarPrefab = PreparePropPrefab("props/car-1930");
            world.StageRoots = new GameObject[16];
            world.RouteRoots = new GameObject[16 * CampaignRoute.Count];
            world.Targets = new CampaignTarget[16];
            for (int i = 0; i < 16; i++)
            {
                var spec = GameSimulation.Stages[i];
                if (!Mathf.Approximately(spec.RigZ, 6f - i * 140f))
                    throw new InvalidOperationException("Campaign RigZ contract mismatch at stage " + i);
                var stage = Group(root.transform, "CampaignStage_" + i.ToString("D2"), new Vector3(0f, 0f, spec.RigZ));
                world.StageRoots[i] = stage.gameObject;
                for (int beat = 0; beat < CampaignRoute.Count; beat++)
                {
                    var route = Group(stage, "Route_" + beat, new Vector3(0f, 0f, -96f * beat));
                    world.RouteRoots[i * CampaignRoute.Count + beat] = route.gameObject;
                    StageDetails = new List<MeshFilter>();
                    BuildRouteGround(route, i, beat);
                    BuildRouteArchitecture(route, i, beat);
                    // The final room replaces these few covers at runtime. Keep their renderers outside
                    // the static route batch so disabling the authored roots removes both mesh and physics.
                    var routeDetails = StageDetails;
                    if (i == 15 && beat == 3) StageDetails = null;
                    BuildStageCover(route, i, beat);
                    StageDetails = routeDetails;
                    BuildRouteDressing(route, i, beat);
                    ShanghaiPeriodSigns.Dress(route, i, beat, WorldMaterial("WoodShutter"), StageDetails);
                    if (i == 0) BuildHuangpuWarSlice(route, beat);
                    BuildStageWarSlice(route, i, beat);
                    if (CampaignRoute.Has(i, beat, RouteFeature.CarRide)) TruckDeck(route);
                    BatchStageDetails(route);
                    if (i == 15 && beat == 3)
                    {
                        world.DuelChamber = BuildDuelChamber(route).gameObject;
                        var covers = new List<GameObject>();
                        foreach (var node in route.GetComponentsInChildren<Transform>(true))
                            if (node.name == "PlayerCoverVisual" || node.name == "PlayerCover" ||
                                node.name.StartsWith("EnemyBarricadeVisual_", StringComparison.Ordinal) ||
                                node.name.StartsWith("EnemyCover_", StringComparison.Ordinal))
                                covers.Add(node.gameObject);
                        world.DuelCoverObjects = covers.ToArray();
                    }
                    route.gameObject.SetActive(i == 0 && beat == 0);
                }
                stage.gameObject.SetActive(i == 0);
            }
            return world;
        }
        private static GameObject PreparePropPrefab(string id)
        {
            var source = LoadModel(ModelsFolder + "/" + id + ".glb");
            var go = UnityEngine.Object.Instantiate(source);
            go.name = Path.GetFileName(id);
            try
            {
                PrepareMaterials(go);
                SetStatic(go, false);
                var folder = SettingsFolder + "/Prefabs";
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, folder + "/" + go.name + ".prefab");
                if (prefab == null) throw new InvalidOperationException("Could not prepare runtime prop prefab: " + id);
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static GameObject PrepareKitPrefab(string relModelPath, string prefabName)
        {
            var source = LoadModel(ModelsFolder + "/" + relModelPath);
            var go = UnityEngine.Object.Instantiate(source);
            go.name = source.name;
            try
            {
                PrepareMaterials(go);
                var folder = SettingsFolder + "/Prefabs";
                Directory.CreateDirectory(folder);
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, folder + "/" + prefabName + ".prefab");
                if (prefab == null) throw new InvalidOperationException("Could not prepare kit prefab: " + prefabName);
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static GameObject PrepareEnemyPrefab(string id)
        {
            var source = LoadModel(ModelsFolder + "/characters/" + id + ".glb");
            RequireNode(source, "HeadHitAnchor");
            RequireNode(source, "TorsoHitAnchor");
            RequireNode(source, "MuzzlePoint");
            RequireNode(source, "WeaponMount");
            var go = UnityEngine.Object.Instantiate(source);
            go.name = source.name;
            try
            {
                PrepareMaterials(go);
                var folder = SettingsFolder + "/Prefabs";
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, folder + "/" + id + ".prefab");
                if (prefab == null) throw new InvalidOperationException("Could not prepare runtime enemy prefab: " + id);
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static Transform RequireNode(GameObject root, string name)
        {
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
                if (node.name == name) return node;
            throw new InvalidOperationException($"Missing model node {name} in {root.name}.");
        }

        private static GameObject PlaceNode(GameObject prefab, string name, Transform parent, Vector3 pos, float yaw, bool isStatic = true)
        {
            var go = UnityEngine.Object.Instantiate(RequireNode(prefab, name).gameObject, parent);
            go.name = name;
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one;
            PrepareMaterials(go);
            SetStatic(go, isStatic);
            return go;
        }

        private static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, Quaternion rot, bool isStatic = true)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one;
            PrepareMaterials(go);
            SetStatic(go, isStatic);
            return go;
        }

        private static void SetStatic(GameObject root, bool isStatic)
        {
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(node.gameObject,
                    isStatic ? StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic : 0);
        }

        private static void PlaceArchway(GameObject kitPrefab, Transform parent, float z)
        {
            var arch = PlaceNode(kitPrefab, "Archway_Gate", parent, new Vector3(0f, 0f, z), 0f);
            foreach (float x in new[] { -5.25f, 5.25f })
                AddCoverCollider(arch.transform, "ArchPillarBlocker", new Vector3(x, 2.6f, 0f), new Vector3(0.9f, 5.2f, 0.92f), 0f);
            AddCoverCollider(arch.transform, "ArchLintelBlocker", new Vector3(0f, 5.38f, 0f), new Vector3(11.4f, 0.68f, 0.82f), 0f);
        }

        private static void PlaceStreetProps(Transform parent, GameObject utilityPrefab)
        {
            var lampPrefab = LoadModel(ModelsFolder + "/props/street-lamp.glb");
            float[] lampZs = { 20f, 4f, -12f, -28f, -44f, -62f };
            for (int i = 0; i < lampZs.Length; i++)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    // glTFast flips X when converting handedness; the lamp arm is now -X.
                    var lamp = Place(lampPrefab, parent, new Vector3(side * 5.28f, 0.16f, lampZs[i]),
                        Quaternion.Euler(0f, side == -1 ? 180f : 0f, 0f));
                    if (side == (i % 2 == 0 ? -1 : 1))
                    {
                        var point = RequireNode(lamp, "LampLightPoint").gameObject.AddComponent<Light>();
                        point.type = LightType.Point;
                        point.color = new Color(1f, 0.74f, 0.45f);
                        point.intensity = 0.9f;
                        point.range = 6f;
                        point.shadows = LightShadows.None;
                        point.bounceIntensity = 0f;
                    }
                }
                PlaceNode(utilityPrefab, "UtilityPole", parent, new Vector3(-5.35f, 0.16f, lampZs[i] - 6f), 0f);
            }
            var wirePath = SettingsFolder + "/Materials/OverheadWire.mat";
            var wireMaterial = AssetDatabase.LoadAssetAtPath<Material>(wirePath);
            if (wireMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) throw new InvalidOperationException("URP Unlit shader is missing.");
                wireMaterial = new Material(shader);
                wireMaterial.SetColor("_BaseColor", new Color(0.08f, 0.10f, 0.11f));
                AssetDatabase.CreateAsset(wireMaterial, wirePath);
            }
            wireMaterial.enableInstancing = true;
            EditorUtility.SetDirty(wireMaterial);
            for (int i = 0; i < lampZs.Length - 1; i++)
            {
                var wireGo = new GameObject("OverheadWire_" + i);
                wireGo.transform.SetParent(parent, false);
                wireGo.transform.localPosition = new Vector3(-5.35f, 7.92f, lampZs[i] - 6f);
                wireGo.AddComponent<MeshFilter>().sharedMesh = CreateWireMesh(lampZs[i] - lampZs[i + 1]);
                var renderer = wireGo.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = wireMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                SetStatic(wireGo, true);
            }

            var clutterPrefab = LoadModel(ModelsFolder + "/props/street-clutter.glb");
            string[] nodes = { "SmallCrate", "WoodBarrel", "SackPile", "WoodBench" };
            float[] sizesY = { 0.72f, 0.9f, 0.54f, 0.47f };
            Vector3[] sizes = { new Vector3(0.78f, 0.72f, 0.74f), new Vector3(0.63f, 0.9f, 0.62f),
                new Vector3(1.12f, 0.54f, 0.55f), new Vector3(1.45f, 0.47f, 0.34f) };
            foreach (float z in new[] { 10f, -6f, -18f, -42f })
            {
                for (int i = 0; i < nodes.Length; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1;
                    var prop = PlaceNode(clutterPrefab, nodes[i], parent, new Vector3(side * 5.05f, 0.02f, z + i * 1.5f), 0f);
                    AddCoverCollider(prop.transform, "ClutterBlocker", new Vector3(0f, sizesY[i] * 0.5f, 0f), sizes[i], 0f);
                }
            }
        }

        private static Mesh CreateWireMesh(float length)
        {
            string path = SettingsFolder + "/Meshes/OverheadWire_" + Mathf.RoundToInt(length) + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;
            const int rings = 9;
            const int sides = 6;
            var vertices = new Vector3[rings * sides];
            var triangles = new int[(rings - 1) * sides * 6];
            for (int ring = 0; ring < rings; ring++)
            {
                float t = ring / (rings - 1f);
                for (int side = 0; side < sides; side++)
                {
                    float angle = side * 2f * Mathf.PI / sides;
                    int vertex = ring * sides + side;
                    vertices[vertex] = new Vector3(Mathf.Cos(angle) * 0.0075f,
                        -Mathf.Sin(t * Mathf.PI) * 0.38f + Mathf.Sin(angle) * 0.0075f, -length * t);
                    if (ring == rings - 1) continue;
                    int next = ring * sides + (side + 1) % sides;
                    int index = vertex * 6;
                    triangles[index] = vertex;
                    triangles[index + 1] = vertex + sides;
                    triangles[index + 2] = next;
                    triangles[index + 3] = next;
                    triangles[index + 4] = vertex + sides;
                    triangles[index + 5] = next + sides;
                }
            }
            mesh = new Mesh { name = "OverheadWire_" + Mathf.RoundToInt(length), vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void AddCoverCollider(Transform parent, string name, Vector3 pos, Vector3 size, float yawDeg)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            var col = go.AddComponent<BoxCollider>();
            col.size = size;
            SetStatic(go, true);
        }
    }
}
#endif
