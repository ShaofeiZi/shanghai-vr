#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ShanghaiVR.EditorTools
{
    // Fenghuo-14 inspired wartime Shanghai battle-damage, contact AO, firelight, and low-overhead
    // stereo-safe atmosphere slice for Stage 0 (Huangpu Alley). Zero combat colliders added;
    // the combat corridor (x in [-4.6, +4.6], z in [-36, -8]) and floor y=0 stay unobstructed.
    public static partial class ShanghaiVRBuilderMenu
    {
        private static readonly Dictionary<string, Material> AtmosphereMaterials = new Dictionary<string, Material>();

        private static Cubemap ImportSkyCubemap(string hdrPath, int maxSize)
        {
            var importer = AssetImporter.GetAtPath(hdrPath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing HDR skybox: " + hdrPath);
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
            importer.maxTextureSize = maxSize;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = maxSize,
                format = TextureImporterFormat.RGBAHalf,
                textureCompression = TextureImporterCompression.Uncompressed,
            });
            if (AssetDatabase.WriteImportSettingsIfDirty(hdrPath))
                AssetDatabase.ImportAsset(hdrPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(hdrPath);
            if (cube == null) throw new InvalidOperationException("HDR cubemap import failed: " + hdrPath);
            return cube;
        }

        private static void BuildFilmicPostVolume(Transform parent)
        {
            string profilePath = SettingsFolder + "/WarFilmicProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }
            else
            {
                foreach (var existing in AssetDatabase.LoadAllAssetsAtPath(profilePath))
                    if (existing != null && existing != profile)
                        UnityEngine.Object.DestroyImmediate(existing, true);
                profile.components.Clear();
            }

            var tone = ScriptableObject.CreateInstance<Tonemapping>();
            tone.name = "Tonemapping";
            tone.active = true;
            tone.mode.Override(TonemappingMode.ACES);
            profile.components.Add(tone);
            AssetDatabase.AddObjectToAsset(tone, profile);

            var color = ScriptableObject.CreateInstance<ColorAdjustments>();
            color.name = "ColorAdjustments";
            color.active = true;
            color.postExposure.Override(0.08f);
            color.contrast.Override(10f);
            color.saturation.Override(-4f);
            color.colorFilter.Override(new Color(1.0f, 0.985f, 0.955f));
            profile.components.Add(color);
            AssetDatabase.AddObjectToAsset(color, profile);

            var smh = ScriptableObject.CreateInstance<ShadowsMidtonesHighlights>();
            smh.name = "ShadowsMidtonesHighlights";
            smh.active = true;
            smh.shadows.Override(new Vector4(0.98f, 1.00f, 1.03f, 0.03f));
            smh.midtones.Override(new Vector4(1.00f, 1.00f, 1.00f, 0.01f));
            smh.highlights.Override(new Vector4(1.02f, 1.00f, 0.96f, 0.03f));
            profile.components.Add(smh);
            AssetDatabase.AddObjectToAsset(smh, profile);

            var vignette = ScriptableObject.CreateInstance<Vignette>();
            vignette.name = "Vignette";
            vignette.active = true;
            vignette.color.Override(new Color(0.03f, 0.035f, 0.04f));
            vignette.intensity.Override(0.09f);
            vignette.smoothness.Override(0.55f);
            profile.components.Add(vignette);
            AssetDatabase.AddObjectToAsset(vignette, profile);

            EditorUtility.SetDirty(profile);

            var go = new GameObject("WarFilmicPostVolume");
            go.transform.SetParent(parent, false);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.weight = 1f;
            volume.sharedProfile = profile;
        }

        private static Material AtmosphereMaterial(string key, string textureRelPath, Color tint,
            bool additive, float fogStrength, int renderQueue)
        {
            if (AtmosphereMaterials.TryGetValue(key, out var cached) && cached != null) return cached;
            var shader = Resources.Load<Shader>("ShanghaiVR/WarAtmosphereUnlit");
            if (shader == null) throw new InvalidOperationException("Missing WarAtmosphereUnlit shader.");
            string path = SettingsFolder + "/Materials/Atmo_" + key + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }
            string texPath = "Assets/ShanghaiVR/Textures/" + textureRelPath;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null) throw new InvalidOperationException("Missing atmosphere texture: " + texPath);
            material.SetTexture("_BaseMap", tex);
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            material.SetFloat("_FogStrength", fogStrength);
            material.renderQueue = renderQueue;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            AtmosphereMaterials[key] = material;
            return material;
        }

        private static Mesh UnitQuadMesh()
        {
            return CachedDetailMesh("Atmo_UnitQuad_v1", () =>
            {
                var mesh = new Mesh();
                mesh.SetVertices(new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f),
                    new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(0.5f, 0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f),
                });
                mesh.SetUVs(0, new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f),
                });
                mesh.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
                mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        private static Mesh CrossPlumeMesh()
        {
            return CachedDetailMesh("Atmo_CrossPlume_v1", () =>
            {
                var verts = new List<Vector3>(8);
                var uvs = new List<Vector2>(8);
                var cols = new List<Color>(8);
                var tris = new List<int>(12);
                foreach (float yaw in new[] { 0f, 65f })
                {
                    Quaternion r = Quaternion.Euler(0f, yaw, 0f);
                    int k = verts.Count;
                    verts.Add(r * new Vector3(-0.5f, 0f, 0f));
                    verts.Add(r * new Vector3(0.5f, 0f, 0f));
                    verts.Add(r * new Vector3(0.5f, 1f, 0f));
                    verts.Add(r * new Vector3(-0.5f, 1f, 0f));
                    uvs.Add(new Vector2(0f, 0f));
                    uvs.Add(new Vector2(1f, 0f));
                    uvs.Add(new Vector2(1f, 1f));
                    uvs.Add(new Vector2(0f, 1f));
                    cols.Add(new Color(1f, 1f, 1f, 0.85f));
                    cols.Add(new Color(1f, 1f, 1f, 0.85f));
                    cols.Add(new Color(1f, 1f, 1f, 0.45f));
                    cols.Add(new Color(1f, 1f, 1f, 0.45f));
                    tris.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
                }
                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(cols);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        private static GameObject AtmoQuad(Transform parent, string name, Vector3 pos, Quaternion rot,
            Vector3 scale, Material mat, bool isStatic = true, Mesh customMesh = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = customMesh != null ? customMesh : UnitQuadMesh();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            SetStatic(go, isStatic);
            return go;
        }

        private static void BuildHuangpuWarSlice(Transform route, int beat)
        {
            var slice = Group(route, "FenghuoWarSlice", Vector3.zero);
            var greyBrick = WorldMaterial("GreyBrick");
            var redBrick = WorldMaterial("RedBrick");
            var plaster = WorldMaterial("AgedPlaster");
            var stone = WorldMaterial("StoneTrim");
            var charredWood = WorldTint("CharredTimber", "WoodShutter", new Color(0.28f, 0.24f, 0.21f), 0.94f);
            var sootBrick = WorldTint("SootGreyBrick", "GreyBrick", new Color(0.44f, 0.43f, 0.42f), 0.95f);
            var iron = WorldMaterial("WroughtIron");
            var brass = WorldMaterial("AgedBrass");

            var contactAoMat = AtmosphereMaterial("ContactAO", "decals/contact-ao.png",
                new Color(0.02f, 0.025f, 0.03f, 0.78f), false, 0.5f, 2950);
            var scorchMat = AtmosphereMaterial("ScorchMark", "decals/scorch-mark.png",
                new Color(0.06f, 0.055f, 0.05f, 0.82f), false, 0.45f, 2960);
            var pockMat = AtmosphereMaterial("BulletPocks", "decals/bullet-pock.png",
                new Color(0.24f, 0.23f, 0.21f, 0.78f), false, 0.45f, 2965);
            var darkSmokeMat = AtmosphereMaterial("DarkSmoke", "vfx/smoke-plume.png",
                new Color(0.16f, 0.16f, 0.17f, 0.56f), false, 0.45f, 3020);
            var fireSmokeMat = AtmosphereMaterial("WarmSmoke", "vfx/smoke-plume.png",
                new Color(0.56f, 0.30f, 0.15f, 0.42f), false, 0.30f, 3030);
            var alleyMistMat = AtmosphereMaterial("AlleyHaze", "vfx/smoke-plume.png",
                new Color(0.76f, 0.70f, 0.58f, 0.14f), false, 0.60f, 3010);
            var godrayColdMat = AtmosphereMaterial("GodrayCold", "vfx/godray-beam.png",
                new Color(1.0f, 0.89f, 0.68f, 0.10f), true, 0.20f, 3040);
            var godrayWarmMat = AtmosphereMaterial("GodrayWarm", "vfx/godray-beam.png",
                new Color(1.0f, 0.72f, 0.38f, 0.11f), true, 0.18f, 3045);
            var fireCoreMat = AtmosphereMaterial("FireCore", "vfx/ember-glow.png",
                new Color(1.0f, 0.42f, 0.10f, 0.92f), true, 0.05f, 3055);
            var emberMat = AtmosphereMaterial("DriftingEmber", "vfx/ember-glow.png",
                new Color(1.0f, 0.56f, 0.16f, 0.95f), true, 0.0f, 3060);

            // 1. Beat 0 primary hero alley: seal the left-far void & build war-torn Shanghai skyline
            if (beat == 0)
            {
                // Left-far battle-damaged Shikumen corner block sealing x=+10..+24, z=-24..-44
                var leftCorner = Group(slice, "RuinedLeftCornerTenement", new Vector3(14.5f, 0f, -33.5f));
                Box(leftCorner, "CornerBody", new Vector3(0f, 4.4f, 0f), new Vector3(11f, 8.8f, 16f), sootBrick);
                Box(leftCorner, "CornerUpperStub", new Vector3(0.4f, 9.5f, 2.2f), new Vector3(10.2f, 1.8f, 9.6f), plaster);
                // Jagged blasted parapet edge
                Box(leftCorner, "BlastedParapetA", new Vector3(-4.6f, 9.3f, -5.0f), new Vector3(1.1f, 1.4f, 4.4f), sootBrick);
                Box(leftCorner, "BlastedParapetB", new Vector3(-4.6f, 10.6f, 3.8f), new Vector3(1.1f, 1.2f, 5.2f), sootBrick);
                Box(leftCorner, "CornerCornice", new Vector3(-5.55f, 8.7f, 0f), new Vector3(0.45f, 0.38f, 16.4f), stone);
                // Recessed boarded & shattered windows facing the street (-X)
                for (int col = 0; col < 4; col++)
                {
                    float wz = -5.6f + col * 3.7f;
                    foreach (float wy in new[] { 2.5f, 6.1f })
                    {
                        Box(leftCorner, "RuinedWindowVoid", new Vector3(-5.52f, wy, wz),
                            new Vector3(0.18f, 1.65f, 1.15f), charredWood);
                        Box(leftCorner, "RuinedWindowSill", new Vector3(-5.62f, wy - 0.88f, wz),
                            new Vector3(0.32f, 0.16f, 1.38f), stone);
                        if ((col + Mathf.RoundToInt(wy)) % 2 == 0)
                        {
                            var b1 = Box(leftCorner, "WindowBoardA", new Vector3(-5.63f, wy + 0.12f, wz),
                                new Vector3(0.05f, 0.16f, 1.32f), charredWood);
                            b1.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                            var b2 = Box(leftCorner, "WindowBoardB", new Vector3(-5.65f, wy - 0.16f, wz),
                                new Vector3(0.05f, 0.16f, 1.26f), charredWood);
                            b2.transform.localRotation = Quaternion.Euler(-11f, 0f, 0f);
                        }
                    }
                }
                // Half-collapsed brick wall continuing left-far into AlleyDogleg
                var ruinedWall = Group(slice, "CollapsedAlleyWall", new Vector3(9.6f, 0f, -45.5f));
                Box(ruinedWall, "LowerRuinWall", new Vector3(0f, 2.4f, 0f), new Vector3(7.6f, 4.8f, 5.4f), sootBrick);
                Box(ruinedWall, "JaggedBrickToothA", new Vector3(-2.1f, 5.4f, -0.4f), new Vector3(2.8f, 1.9f, 3.6f), redBrick);
                Box(ruinedWall, "JaggedBrickToothB", new Vector3(1.8f, 5.0f, 0.5f), new Vector3(2.4f, 1.2f, 3.4f), greyBrick);

                // Layered war-torn Shanghai skyline behind AlleyDogleg (z = -56..-68)
                var skylineSpecs = new[]
                {
                    (new Vector3(-16f, 0f, -59f), new Vector3(11f, 14.5f, 9f), "GreyBrick"),
                    (new Vector3(-4f, 0f, -63f), new Vector3(12f, 16.5f, 9f), "AgedPlaster"),
                    (new Vector3(8.5f, 0f, -58f), new Vector3(11.5f, 13.0f, 9f), "RedBrick"),
                    (new Vector3(20f, 0f, -55f), new Vector3(12f, 11.5f, 9f), "GreyBrick"),
                    (new Vector3(-24f, 0f, -50f), new Vector3(10f, 12.0f, 10f), "AgedPlaster"),
                };
                foreach (var (pos, sz, matName) in skylineSpecs)
                {
                    var block = Group(slice, "WarSkylineBlock", pos);
                    var m = WorldMaterial(matName);
                    Box(block, "SkylineMass", Vector3.up * sz.y * 0.5f, sz, m);
                    Box(block, "SkylineParapet", new Vector3(-sz.x * 0.15f, sz.y + 0.65f, 0f),
                        new Vector3(sz.x * 0.62f, 1.3f, sz.z * 0.82f), sootBrick);
                    Box(block, "SkylineChimney", new Vector3(sz.x * 0.25f, sz.y + 1.4f, -0.8f),
                        new Vector3(0.95f, 2.8f, 0.95f), sootBrick);
                }

                // Foreground player cover enhancement: flank sandbags + brass shells + splintered wood
                // Zero colliders; stays outside the central sightline and strictly below crate top.
                ModernSandbagCover(slice, "PlayerCoverFlankLeft", new Vector3(1.52f, 0f, -1.16f), new Vector3(1.05f, 0.72f, 0.58f));
                ModernSandbagCover(slice, "PlayerCoverFlankRight", new Vector3(-1.52f, 0f, -1.16f), new Vector3(1.05f, 0.68f, 0.58f));
                for (int s = 0; s < 10; s++)
                {
                    float sx = -1.6f + s * 0.35f + (Noise(s, 3, 1) - 0.5f) * 0.18f;
                    float sz = -0.58f - Noise(s, 7, 2) * 0.35f;
                    var shell = Box(slice, "SpentShellCasing", new Vector3(sx, 0.008f, sz),
                        new Vector3(0.014f, 0.012f, 0.042f), brass);
                    shell.transform.localRotation = Quaternion.Euler(0f, s * 43f, 0f);
                }
                // Cracked wood board leaning against player cover corner
                var leanBoard = Box(slice, "CoverReinforceBoard", new Vector3(0.92f, 0.36f, -0.84f),
                    new Vector3(0.18f, 0.78f, 0.045f), charredWood);
                leanBoard.transform.localRotation = Quaternion.Euler(-16f, 8f, -12f);

                // Cheval-de-frise wartime wooden/iron barricades tucked along sidewalks (outside +/-4.6 corridor)
                BuildBarricade(slice, new Vector3(6.2f, 0.12f, -9.2f), 22f, charredWood, iron);
                BuildBarricade(slice, new Vector3(-6.1f, 0.12f, -22.8f), -18f, charredWood, iron);

                // Seal the 270-degree left-rear gap so 360 turn-around has no horizon void.
                var leftRear = Group(slice, "LeftRearTenementSeal", new Vector3(14.5f, 0f, 9.8f));
                Box(leftRear, "RearSealBody", new Vector3(0f, 4.6f, 0f), new Vector3(11f, 9.2f, 19.5f), greyBrick);
                Box(leftRear, "RearSealCornice", new Vector3(-5.55f, 9.0f, 0f), new Vector3(0.45f, 0.36f, 19.8f), stone);
                for (int col = 0; col < 3; col++)
                {
                    float wz = -4.8f + col * 4.6f;
                    foreach (float wy in new[] { 2.6f, 6.2f })
                    {
                        Box(leftRear, "RearSealWindow", new Vector3(-5.52f, wy, wz),
                            new Vector3(0.18f, 1.6f, 1.1f), charredWood);
                        Box(leftRear, "RearSealSill", new Vector3(-5.62f, wy - 0.85f, wz),
                            new Vector3(0.32f, 0.15f, 1.35f), stone);
                    }
                }

                // Subtle dark oil/rainwater sheen near curbs catching orange firelight without looking chalky.
                var puddleMat = WorldTint("NightFirePuddle", "WetCobbleRoad", new Color(0.16f, 0.18f, 0.21f), 0.16f);
                var puddleMesh = CachedDetailMesh("Modern_ShallowPuddle", () => PatchMesh(27));
                foreach (var pPos in new[]
                {
                    new Vector3(4.35f, 0.012f, -13.2f),
                    new Vector3(-4.25f, 0.012f, -24.5f),
                })
                {
                    DetailMesh(slice, "NightReflectivePuddle", puddleMesh, puddleMat, pPos);
                }
            }

            // 2. Sidewalk masonry rubble piles & splintered beams (all Stage 0 beats)
            var rubblePositions = beat == 0
                ? new[]
                {
                    new Vector3(6.2f, 0.12f, -5.2f), new Vector3(6.5f, 0.12f, -18.8f),
                    new Vector3(6.8f, 0.12f, -32.0f), new Vector3(-6.3f, 0.12f, -8.8f),
                    new Vector3(-6.5f, 0.12f, -17.5f), new Vector3(-6.2f, 0.12f, -34.0f),
                }
                : new[]
                {
                    new Vector3(6.3f, 0.12f, -10f), new Vector3(-6.3f, 0.12f, -22f),
                    new Vector3(6.4f, 0.12f, -31f),
                };
            for (int i = 0; i < rubblePositions.Length; i++)
                BuildRubblePile(slice, rubblePositions[i], i * 47 + beat * 19, sootBrick, redBrick, stone, charredWood);

            // 3. Ground contact AO skirts (grounds crates, curbs, veranda pillars, building bases)
            AtmoQuad(slice, "PlayerCoverAO", new Vector3(0f, 0.013f, -1.2f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(4.6f, 2.1f, 1f), contactAoMat);
            foreach (int side in new[] { -1, 1 })
            {
                AtmoQuad(slice, "CurbContactAO_" + side, new Vector3(side * 5.2f, 0.012f, -18f),
                    Quaternion.Euler(90f, side > 0 ? 90f : -90f, 0f), new Vector3(56f, 1.45f, 1f), contactAoMat);
                AtmoQuad(slice, "WallBaseAO_" + side, new Vector3(side * 9.3f, 0.135f, -16f),
                    Quaternion.Euler(90f, side > 0 ? 90f : -90f, 0f), new Vector3(50f, 1.8f, 1f), contactAoMat);
            }

            // 4. Wall scorch marks & bullet pock clusters on both sides of the alley
            var wallScars = new[]
            {
                (new Vector3(8.2f, 1.85f, -13.5f), Quaternion.Euler(0f, -90f, 0f), new Vector3(3.4f, 2.8f, 1f), scorchMat),
                (new Vector3(8.2f, 3.2f, -21.5f), Quaternion.Euler(0f, -90f, 0f), new Vector3(2.8f, 2.2f, 1f), pockMat),
                (new Vector3(-7.45f, 2.1f, -11.5f), Quaternion.Euler(0f, 90f, 0f), new Vector3(2.6f, 2.1f, 1f), pockMat),
                (new Vector3(-7.45f, 2.5f, -27.5f), Quaternion.Euler(0f, 90f, 0f), new Vector3(3.8f, 3.0f, 1f), scorchMat),
                (new Vector3(-3.5f, 2.4f, -42.9f), Quaternion.Euler(0f, 0f, 0f), new Vector3(4.5f, 3.4f, 1f), scorchMat),
            };
            for (int i = 0; i < wallScars.Length; i++)
            {
                var (pos, rot, sc, mat) = wallScars[i];
                AtmoQuad(slice, "WallBattleScar_" + i, pos, rot, sc, mat);
            }

            // 5. Two Burning Debris Fire Anchors (unshadowed flickering warm point lights + smoke + embers)
            var fireLocations = beat == 0
                ? new[] { new Vector3(5.65f, 0.14f, -14.2f), new Vector3(-5.55f, 0.14f, -29.2f) }
                : new[] { new Vector3(5.8f, 0.14f, -16.5f), new Vector3(-5.7f, 0.14f, -28.0f) };

            var fireLights = new List<Light>();
            var fireBaseIntensities = new List<float>();
            var fireBaseColors = new List<Color>();
            var plumes = new List<Transform>();
            var plumePositions = new List<Vector3>();
            var plumeScales = new List<float>();

            for (int f = 0; f < fireLocations.Length; f++)
            {
                Vector3 fp = fireLocations[f];
                var wreck = Group(slice, "BurningDebris_" + f, fp);
                // Charred overturned crate & splintered beams
                var c1 = Box(wreck, "CharredCrate", new Vector3(0f, 0.32f, 0f), new Vector3(0.88f, 0.64f, 0.72f), charredWood);
                c1.transform.localRotation = Quaternion.Euler(14f, 28f + f * 41f, -22f);
                var c2 = Box(wreck, "CharredBeamA", new Vector3(0.32f, 0.24f, 0.28f), new Vector3(1.45f, 0.14f, 0.16f), charredWood);
                c2.transform.localRotation = Quaternion.Euler(8f, -35f + f * 25f, 18f);
                var c3 = Box(wreck, "CharredBeamB", new Vector3(-0.28f, 0.18f, -0.25f), new Vector3(1.15f, 0.12f, 0.15f), charredWood);
                c3.transform.localRotation = Quaternion.Euler(-12f, 52f, -14f);
                // Ground scorch ring underneath fire
                AtmoQuad(wreck, "FireGroundScorch", new Vector3(0f, 0.02f, 0f),
                    Quaternion.Euler(90f, 0f, 0f), new Vector3(3.1f, 3.1f, 1f), scorchMat);
                // Glowing ember flame core (crossed additive quads)
                AtmoQuad(wreck, "FireFlameCore", new Vector3(0f, 0.22f, 0f),
                    Quaternion.identity, new Vector3(1.35f, 1.35f, 1.35f), fireCoreMat, false, CrossPlumeMesh());

                // Unshadowed flickering warm fire Point Light (respects URP maxAdditionalLightsCount = 2)
                var lightGo = new GameObject("FirePointLight_" + f);
                lightGo.transform.SetParent(wreck, false);
                lightGo.transform.localPosition = new Vector3(f == 0 ? -0.35f : 0.35f, 1.15f, 0f);
                var pt = lightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = f == 0 ? new Color(1.0f, 0.44f, 0.13f) : new Color(1.0f, 0.34f, 0.10f);
                pt.intensity = f == 0 ? 4.4f : 3.9f;
                pt.range = f == 0 ? 13.5f : 14.5f;
                pt.shadows = LightShadows.None;
                pt.bounceIntensity = 0f;
                fireLights.Add(pt);
                fireBaseIntensities.Add(pt.intensity);
                fireBaseColors.Add(pt.color);

                // Animated rising smoke plumes directly above each fire
                for (int layer = 0; layer < 2; layer++)
                {
                    Vector3 basePos = fp + new Vector3(0f, 0.7f + layer * 1.4f, 0f);
                    var plume = AtmoQuad(slice, $"FireSmokePlume_{f}_{layer}", basePos, Quaternion.identity,
                        Vector3.one * (2.2f + layer * 0.9f), layer == 0 ? fireSmokeMat : darkSmokeMat, false, CrossPlumeMesh());
                    plumes.Add(plume.transform);
                    plumePositions.Add(basePos);
                    plumeScales.Add(2.2f + layer * 0.9f);
                }
            }

            // 6. Distant skyline smoke plumes + low alley smoke haze + diagonal fake volumetric shafts
            var distantSmoke = new[]
            {
                (new Vector3(9.5f, 4.5f, -43f), 7.8f, darkSmokeMat),
                (new Vector3(-7.5f, 5.2f, -49f), 9.2f, darkSmokeMat),
                (new Vector3(1.5f, 3.8f, -52f), 8.4f, fireSmokeMat),
                (new Vector3(3.6f, 0.45f, -19f), 4.2f, alleyMistMat),
                (new Vector3(-3.4f, 0.55f, -26f), 4.6f, alleyMistMat),
            };
            for (int d = 0; d < distantSmoke.Length; d++)
            {
                var (pos, sc, mat) = distantSmoke[d];
                var p = AtmoQuad(slice, "BattleSmokeLayer_" + d, pos, Quaternion.identity,
                    Vector3.one * sc, mat, false, CrossPlumeMesh());
                plumes.Add(p.transform);
                plumePositions.Add(pos);
                plumeScales.Add(sc);
            }

            // Subtle fake volumetric shafts cutting diagonally across the smoky alley
            AtmoQuad(slice, "MoonVolumetricShaft", new Vector3(-1.5f, 5.4f, -18f),
                Quaternion.Euler(14f, 18f, -34f), new Vector3(6.2f, 12.5f, 1f), godrayColdMat);
            AtmoQuad(slice, "FireVolumetricGlowShaft", new Vector3(4.2f, 3.8f, -14.2f),
                Quaternion.Euler(-8f, -14f, 16f), new Vector3(4.8f, 7.6f, 1f), godrayWarmMat);

            // 7. Bounded drifting glowing embers (24 tiny MeshRenderer quads — zero ParticleSystemRenderer!)
            const int emberCount = 24;
            var embers = new Transform[emberCount];
            var emberOrigins = new Vector3[emberCount];
            var emberBounds = new Vector3[emberCount];
            for (int e = 0; e < emberCount; e++)
            {
                Vector3 anchor = fireLocations[e % fireLocations.Length];
                Vector3 origin = anchor + new Vector3(
                    (Noise(e, 11, 1) - 0.5f) * 3.8f,
                    0.35f + Noise(e, 13, 2) * 0.9f,
                    (Noise(e, 17, 3) - 0.5f) * 5.0f);
                var go = AtmoQuad(slice, "WarEmber_" + e, origin, Quaternion.identity,
                    Vector3.one * 0.03f, emberMat, false);
                embers[e] = go.transform;
                emberOrigins[e] = origin;
                emberBounds[e] = new Vector3(1.1f + (e % 3) * 0.45f, 3.6f + (e % 4) * 0.7f, 1.4f);
            }

            var atmo = slice.gameObject.AddComponent<ShanghaiBattleAtmosphere>();
            atmo.FireLights = fireLights.ToArray();
            atmo.BaseLightIntensities = fireBaseIntensities.ToArray();
            atmo.BaseLightColors = fireBaseColors.ToArray();
            atmo.SmokePlumes = plumes.ToArray();
            atmo.SmokeBasePositions = plumePositions.ToArray();
            atmo.SmokeBaseScales = plumeScales.ToArray();
            atmo.Embers = embers;
            atmo.EmberOrigins = emberOrigins;
            atmo.EmberBounds = emberBounds;
        }

        private static void BuildBarricade(Transform parent, Vector3 pos, float yaw, Material wood, Material iron)
        {
            var root = Group(parent, "WartimeBarricade", pos, yaw);
            for (int i = -1; i <= 1; i++)
            {
                float x = i * 0.62f;
                var a = Box(root, "ChevalLegA", new Vector3(x, 0.52f, 0f), new Vector3(0.09f, 1.28f, 0.09f), wood);
                a.transform.localRotation = Quaternion.Euler(34f, 0f, 0f);
                var b = Box(root, "ChevalLegB", new Vector3(x, 0.52f, 0f), new Vector3(0.09f, 1.28f, 0.09f), wood);
                b.transform.localRotation = Quaternion.Euler(-34f, 0f, 0f);
            }
            Box(root, "ChevalSpine", new Vector3(0f, 0.52f, 0f), new Vector3(1.65f, 0.11f, 0.11f), wood);
            // Barbed wire strands
            for (int strand = 0; strand < 3; strand++)
            {
                float y = 0.25f + strand * 0.28f;
                float z = (strand - 1) * 0.22f;
                Beam(root, "BarbedWireStrand", new Vector3(-0.85f, y, z), new Vector3(0.85f, y + 0.05f, -z), 0.012f, iron);
            }
        }

        private static void BuildRubblePile(Transform parent, Vector3 pos, int seed,
            Material greyBrick, Material redBrick, Material stone, Material wood)
        {
            var pile = Group(parent, "MasonryRubblePile", pos);
            for (int i = 0; i < 9; i++)
            {
                float rx = (Noise(i, seed, 1) - 0.5f) * 1.45f;
                float rz = (Noise(i, seed, 2) - 0.5f) * 1.65f;
                float sx = 0.16f + Noise(i, seed, 3) * 0.28f;
                float sy = 0.08f + Noise(i, seed, 4) * 0.18f;
                float sz = 0.14f + Noise(i, seed, 5) * 0.26f;
                var mat = i % 4 == 0 ? redBrick : i % 3 == 0 ? stone : greyBrick;
                var chunk = Box(pile, "RubbleChunk", new Vector3(rx, sy * 0.45f, rz), new Vector3(sx, sy, sz), mat);
                chunk.transform.localRotation = Quaternion.Euler(
                    (Noise(i, seed, 6) - 0.5f) * 32f,
                    Noise(i, seed, 7) * 180f,
                    (Noise(i, seed, 8) - 0.5f) * 28f);
            }
            var beam = Box(pile, "BrokenRoofTimber", new Vector3(0.12f, 0.18f, -0.08f),
                new Vector3(1.15f, 0.09f, 0.11f), wood);
            beam.transform.localRotation = Quaternion.Euler(9f, seed * 29f, -15f);
        }
    }
}
#endif
