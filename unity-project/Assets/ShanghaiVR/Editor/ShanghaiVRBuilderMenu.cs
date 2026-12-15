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
    /// <summary>
    /// One-click Unity Editor setup & APK build menu for PICO 4 Ultra (OpenXR + Vulkan + ARM64).
    /// </summary>
    public static partial class ShanghaiVRBuilderMenu
    {
        private const string ModelsFolder = "Assets/ShanghaiVR/Models";
        private const string SettingsFolder = "Assets/ShanghaiVR/Settings";
        private const string ScenePath = "Assets/ShanghaiVR/Scenes/ShanghaiMain.unity";
        private const string SkyPath = "Assets/ShanghaiVR/Lighting/overcast-street.hdr";
        private const string NightSkyPath = "Assets/ShanghaiVR/Lighting/war-night-raid.hdr";
        private const string BattleDaySkyPath = "Assets/ShanghaiVR/Lighting/bf1-daylight-clouds.hdr";
        private const string OvercastSkyPath = "Assets/ShanghaiVR/Lighting/bf1-overcast-rain.hdr";
        private const string SunsetSkyPath = "Assets/ShanghaiVR/Lighting/bf1-industrial-sunset.hdr";
        private const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";
        private static readonly Dictionary<Material, Material> SharedMaterials = new Dictionary<Material, Material>();
        private static readonly Dictionary<string, Material> WorldMaterials = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> WorldMeshes = new Dictionary<string, Mesh>();
        private static List<MeshFilter> StageDetails;
        private static readonly Dictionary<string, string> MaterialTextures = new Dictionary<string, string>
        {
            { "GreyBrick", "environment/shanghai-grey-brick" },
            { "RedBrick", "environment/shanghai-red-brick" },
            { "AgedPlaster", "environment/aged-plaster" },
            { "StoneTrim", "environment/stone-trim" },
            { "RoofTile", "environment/roof-tile" },
            { "WoodShutter", "environment/wood-shutter" },
            { "WroughtIron", "props/cast-iron" },
            { "WetCobbleRoad", "environment/wet-cobble" },
            { "SidewalkSlab", "environment/sidewalk-slab" },
            { "GraniteCurb", "environment/stone-trim" },
            { "TramSteelRail", "items/gun-steel" },
            { "AwningIron", "props/cast-iron" },
            { "CarPaint", "props/car-paint" },
            { "LanternWood", "environment/wood-shutter" },
            { "LanternGold", "items/aged-brass" },
            { "ShopSignAtlas", "props/shop-signs" },
            { "SignFrameWood", "environment/wood-shutter" },
            { "SignBracketIron", "props/cast-iron" },
            { "ClutterWood", "props/crate-wood" },
            { "ClutterIron", "props/cast-iron" },
            { "BurlapSack", "environment/burlap" },
            { "LampCastIron", "props/cast-iron" },
            { "UtilityIron", "props/cast-iron" },
            { "ChimneyBrick", "environment/shanghai-red-brick" },
            { "PoleWood", "environment/wood-shutter" },
            { "CrateWood", "props/crate-wood" },
            { "CrateIron", "props/cast-iron" },
            { "CameraLeather", "items/camera-leather" },
            { "AgedBrass", "items/aged-brass" },
            { "GunSteel", "items/gun-steel" },
            { "WalnutWood", "items/walnut-wood" },
            { "LeatherGear", "characters/leather-boots" },
            { "HelmetMetal", "characters/helmet-metal" },
            { "UniformBrass", "items/aged-brass" },
            { "EnemyGunSteel", "items/gun-steel" },
            { "EnemyGunWood", "items/walnut-wood" },
            { "CoatCuff", "characters/officer-uniform" },
            { "FaceSkin", "characters/battle-skin" },
            { "PlayerSkin", "characters/battle-skin" },
            { "CombatGlove", "characters/combat-glove" },
            { "WristBandage", "characters/wrist-bandage" },
        };

        [MenuItem("Shanghai VR/1. 配置 PICO 4 Ultra (Android + Vulkan + Linear)")]
        public static void ConfigurePicoBuildSettings()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Could not switch to Android.");
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            PlayerSettings.companyName = "ShanghaiVR";
            PlayerSettings.productName = "血战上海滩VR";
            PlayerSettings.bundleVersion = "1.4.3";
            PlayerSettings.Android.bundleVersionCode = 9;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.shanghaivr.pico");
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.useAPKExpansionFiles = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            var playerSettings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            playerSettings.FindProperty("activeInputHandler").intValue = 1;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();

            if (!Application.isBatchMode) EditorUtility.DisplayDialog(
                "PICO 4 Ultra 基础配置完成",
                "已切换为 Android ARM64 + IL2CPP + Vulkan + Linear。\n\n请在 Project Settings -> XR Plug-in Management (Android) 中勾选 OpenXR，并在 OpenXR Features 中启用 PICO / Android Touch Controller 配置。",
                "好的"
            );
        }

        [MenuItem("Shanghai VR/1b. 配置 Android OpenXR 和移动 URP")]
        public static void ConfigureOpenXR()
        {
            const string folder = "Assets/XR/Settings";
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                    out XRGeneralSettingsPerBuildTarget settings))
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, folder + "/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            }
            if (!settings.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                settings.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            var general = settings.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart = true;
            general.Manager.automaticLoading = true;
            general.Manager.automaticRunning = true;
            if (!XRPackageMetadataStore.AssignLoader(general.Manager,
                    typeof(OpenXRLoader).FullName, BuildTargetGroup.Android))
                throw new InvalidOperationException("Could not enable Android OpenXR Loader.");
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (openxr == null) throw new InvalidOperationException("Android OpenXR settings are missing.");
            var pico = openxr.GetFeature<Pico4UltraInteractionProfile>();
            if (pico == null) throw new InvalidOperationException("PICO controller profile is missing.");
            pico.enabled = true;
            var touch = openxr.GetFeature<OculusTouchControllerProfile>();
            if (touch == null) throw new InvalidOperationException("Oculus Touch compatibility profile is missing.");
            touch.enabled = true;
            openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            EditorUtility.SetDirty(openxr);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(general.Manager);
            EditorUtility.SetDirty(settings);
            ConfigureRenderPipeline();
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureRenderPipeline()
        {
            const string folder = SettingsFolder;
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(folder + "/PicoRenderer.asset");
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, folder + "/PicoRenderer.asset");
            }
            renderer.renderingMode = RenderingMode.Forward;
            var postData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
            if (postData == null)
                throw new InvalidOperationException("URP PostProcessData asset not found at: " + PostProcessDataPath);
            renderer.postProcessData = postData;
            EditorUtility.SetDirty(renderer);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(folder + "/PicoURP.asset");
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, folder + "/PicoURP.asset");
            }
            // Reload missing resources in the Editor and serialize them for Android.
            var textures = pipeline.textures;
            if (textures.blueNoise64LTex == null || textures.bayerMatrixTex == null)
                throw new InvalidOperationException("Could not initialize URP runtime textures.");
            var serialized = new SerializedObject(pipeline);
            var list = serialized.FindProperty("m_RendererDataList");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            serialized.FindProperty("m_MainLightShadowsSupported").boolValue = true;
            serialized.FindProperty("m_MainLightShadowmapResolution").intValue = 2048;
            serialized.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
            serialized.FindProperty("m_SoftShadowsSupported").boolValue = true;
            serialized.FindProperty("m_SoftShadowQuality").intValue = (int)SoftShadowQuality.Low;
            serialized.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.PerPixel;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 40;
            pipeline.shadowCascadeCount = 3;
            pipeline.shadowDepthBias = 0.5f;
            pipeline.shadowNormalBias = 0.3f;
            pipeline.maxAdditionalLightsCount = 2;
            pipeline.supportsHDR = false;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            pipeline.useSRPBatcher = true;
            pipeline.supportsDynamicBatching = false;
            GraphicsSettings.renderPipelineAsset = pipeline;
            QualitySettings.renderPipeline = pipeline;
            EditorUtility.SetDirty(pipeline);
        }

        // GameCI forwards these environment variables from its documented Android signing inputs.
        // Never persist a CI key in the source tree or replace the developer's signing settings.
        public static void BuildAllBatchCI()
        {
            string key = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_BASE64");
            string password = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PASS");
            string alias = Environment.GetEnvironmentVariable("ANDROID_KEYALIAS_NAME");
            string aliasPassword = Environment.GetEnvironmentVariable("ANDROID_KEYALIAS_PASS");
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(alias) || string.IsNullOrEmpty(aliasPassword))
                throw new InvalidOperationException("CI requires all four Android signing secrets; refusing an incompatible random debug key.");
            string keyPath = Path.Combine(Path.GetTempPath(), "shanghai-vr-" + Guid.NewGuid().ToString("N") + ".keystore");
            bool originalCustom = PlayerSettings.Android.useCustomKeystore;
            string originalName = PlayerSettings.Android.keystoreName, originalPassword = PlayerSettings.Android.keystorePass;
            string originalAlias = PlayerSettings.Android.keyaliasName, originalAliasPassword = PlayerSettings.Android.keyaliasPass;
            try
            {
                File.WriteAllBytes(keyPath, Convert.FromBase64String(key));
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keyPath;
                PlayerSettings.Android.keystorePass = password;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keyaliasPass = aliasPassword;
                BuildAllBatch();
                var arguments = Environment.GetCommandLineArgs();
                int outputIndex = Array.IndexOf(arguments, "-customBuildPath");
                if (outputIndex < 0 || outputIndex + 1 >= arguments.Length || string.IsNullOrEmpty(arguments[outputIndex + 1]))
                    throw new InvalidOperationException("GameCI must provide -customBuildPath for its output contract.");
                CopyCiArtifact(Path.GetFullPath(Path.Combine(Application.dataPath, "../../build-apk/shanghai-vr-pico4u.apk")),
                    arguments[outputIndex + 1]);
            }
            finally
            {
                PlayerSettings.Android.useCustomKeystore = originalCustom;
                PlayerSettings.Android.keystoreName = originalName;
                PlayerSettings.Android.keystorePass = originalPassword;
                PlayerSettings.Android.keyaliasName = originalAlias;
                PlayerSettings.Android.keyaliasPass = originalAliasPassword;
                if (File.Exists(keyPath)) File.Delete(keyPath);
            }
        }

        internal static void CopyCiArtifact(string source, string destination)
        {
            source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
            if (!File.Exists(source) || new FileInfo(source).Length == 0)
                throw new InvalidOperationException("Cannot publish a missing/empty CI APK.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if (!string.Equals(source, destination, StringComparison.Ordinal)) File.Copy(source, destination, true);
        }

        // Fast player rebuild after source-only fixes, for a scene already generated by BuildAllBatch.
        // CI still uses BuildAllBatchCI so its scene is always reconstructed from source.
        public static void RebuildPlayerBatch()
        {
            ConfigurePicoBuildSettings();
            ConfigureOpenXR();
            if (!File.Exists(ScenePath)) throw new InvalidOperationException("Generate the main scene before rebuilding the player.");
            BuildPicoApk();
        }

        public static void BuildAllBatch()
        {
            ConfigurePicoBuildSettings();
            ConfigureOpenXR();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var models = Directory.GetFiles(ModelsFolder, "*.glb", SearchOption.AllDirectories);
            if (models.Length != 23)
                throw new InvalidOperationException($"Expected all 23 GLB assets, found {models.Length}.");
            Array.Sort(models, StringComparer.Ordinal);
            foreach (var file in models)
            {
                var asset = file.Replace('\\', '/');
                var modelImporter = AssetImporter.GetAtPath(asset);
                if (modelImporter == null) throw new InvalidOperationException("Missing GLB importer: " + asset);
                var importer = new SerializedObject(modelImporter);
                var animationMethod = importer.FindProperty("importSettings.animationMethod");
                if (animationMethod != null)
                {
                    animationMethod.intValue = (int)GLTFast.AnimationMethod.Legacy;
                    importer.ApplyModifiedPropertiesWithoutUndo();
                    AssetDatabase.WriteImportSettingsIfDirty(asset);
                }
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                LoadModel(asset);
            }
            BuildMainScene();
            var drivers = UnityEngine.Object.FindObjectsOfType<TrackedPoseDriver>();
            if (drivers.Length != 3)
                throw new InvalidOperationException($"Expected camera and two controller pose drivers, found {drivers.Length}.");
            Debug.Log("PICO_BUILD_INPUTS: Android OpenXR configured; 15 GLB assets imported; camera and both hands tracked.");
            BuildPicoApk();
        }

        [MenuItem("Shanghai VR/2. 一键搭建 360° 老上海主场景")]
        public static void BuildMainScene()
        {
            ConfigureRenderPipeline();
            ConfigureTextureImports();
            SharedMaterials.Clear();
            WorldMaterials.Clear();
            WorldMeshes.Clear();
            AtmosphereMaterials.Clear();
            Directory.CreateDirectory(SettingsFolder + "/Materials");
            Directory.CreateDirectory(SettingsFolder + "/Prefabs");
            Directory.CreateDirectory(SettingsFolder + "/Meshes");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            SetCampaignMeshesReadable(true);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var worldRoot = new GameObject("ShanghaiWorld");

            // Keep sky/IBL available in a headless build without a GPU-dependent probe bake.
            ConfigureSky();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.43f, 0.48f, 0.51f);
            RenderSettings.fogDensity = 0.0115f;

            var sunGo = new GameObject("OvercastSunLight");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.93f, 0.96f, 0.98f);
            sun.intensity = 1.65f;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.05f;
            sun.shadowNormalBias = 0.3f;
            sunGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            RenderSettings.sun = sun;

            var campaign = BuildCampaignWorld(worldRoot, sun);

            // XR Origin & VR Player Controller
            var rigGo = new GameObject("XR Origin (PICO 4 Ultra)");
            rigGo.transform.position = new Vector3(0f, 0f, 6f);
            rigGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rigGo.transform, false);
            var camera = camGo.AddComponent<Camera>();
            camera.stereoTargetEye = StereoTargetEyeMask.Both;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 140f;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = false;
            var cameraData = camGo.AddComponent<UniversalAdditionalCameraData>();
            cameraData.allowXRRendering = true;
            cameraData.renderPostProcessing = true;
            cameraData.requiresDepthTexture = false;
            cameraData.requiresColorTexture = false;
            cameraData.antialiasing = AntialiasingMode.None;
            BuildFilmicPostVolume(worldRoot.transform);
            camGo.AddComponent<AudioListener>();
            AddTracking(camGo, TrackedPoseDriver.DeviceType.GenericXRDevice, TrackedPoseDriver.TrackedPose.Center);

            var rightHand = new GameObject("RightHand Controller");
            rightHand.transform.SetParent(rigGo.transform, false);
            var leftHand = new GameObject("LeftHand Controller");
            leftHand.transform.SetParent(rigGo.transform, false);
            AddTracking(rightHand, TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.RightPose);
            AddTracking(leftHand, TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.LeftPose);

            var smgPrefab = LoadModel("Assets/ShanghaiVR/Models/items/smg.glb");
            var camPrefab = LoadModel("Assets/ShanghaiVR/Models/items/folding-camera.glb");
            var smgInst = Place(smgPrefab, rightHand.transform, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), false);
            var camInst = Place(camPrefab, rightHand.transform, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), false);
            var handPrefab = LoadModel("Assets/ShanghaiVR/Models/characters/player-hands.glb");
            PlaceNode(handPrefab, "RightHand_GunPose", smgInst.transform, Vector3.zero, 0f, false);
            PlaceNode(handPrefab, "RightHand_CameraPose", camInst.transform, Vector3.zero, 0f, false);
            var muzzle = RequireNode(smgInst, "MuzzlePoint");
            // GLB points are authored along -Z; the existing held-model 180 yaw makes
            // the offset point forward in the Unity controller's +Z aiming space.
            muzzle.localRotation = Quaternion.Euler(0f, 180f, 0f);
            RequireNode(camInst, "LensPoint").localRotation = Quaternion.Euler(0f, 180f, 0f);
            camInst.SetActive(false);

            var player = rigGo.AddComponent<VRPlayerController>();
            player.XROrigin = rigGo.transform;
            player.HeadCamera = camGo.transform;
            player.RightController = rightHand.transform;
            player.LeftController = leftHand.transform;
            player.SmgModel = smgInst;
            player.FoldingCameraModel = camInst;
            player.WeaponsKit = PrepareKitPrefab("items/weapons-kit.glb", "weapons-kit");
            player.VehiclesKit = PrepareKitPrefab("props/vehicles-kit.glb", "vehicles-kit");
            player.PlayerMuzzlePoint = muzzle;
            player.SoldierPrefab = PrepareEnemyPrefab("soldier");
            player.OfficerPrefab = PrepareEnemyPrefab("officer");
            player.MachineGunnerPrefab = PrepareEnemyPrefab("ija-mg");
            player.RoninPrefab = PrepareEnemyPrefab("ronin");
            player.BossSamuraiPrefab = PrepareEnemyPrefab("boss-samurai");
            player.NinjaPrefab = PrepareEnemyPrefab("ninja");
            player.BioSoldierPrefab = PrepareEnemyPrefab("bio-soldier");
            player.CivilianPrefab = PrepareEnemyPrefab("civilian");
            campaign.Player = player;
            campaign.ActivateStage(0);
            rigGo.AddComponent<ShanghaiVRHud>();
            Physics.SyncTransforms();

            Directory.CreateDirectory("Assets/ShanghaiVR/Scenes");
            SetCampaignMeshesReadable(false);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save generated scene: " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("场景生成完成", $"已保存主场景到 {ScenePath}，可直接点击「3. 导出 PICO 4 Ultra APK」。", "好的");
        }

        [MenuItem("Shanghai VR/3. 导出 PICO 4 Ultra APK")]
        public static void BuildPicoApk()
        {
            ShanghaiVRRegressionChecks.Validate();
            ShanghaiVRSimulationChecks.Validate();
            ShanghaiVRReleaseChecks.ValidateScene();
            AssetDatabase.SaveAssets();
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../build-apk"));
            Directory.CreateDirectory(outDir);
            string apkPath = Path.Combine(outDir, "shanghai-vr-pico4u.apk");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.CleanBuildCache,
            };
            var res = BuildPipeline.BuildPlayer(opts);
            if (res.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                if (!File.Exists(apkPath) || new FileInfo(apkPath).Length == 0)
                    throw new InvalidOperationException("Build reported success without a non-empty APK.");
                Debug.Log($"PICO_APK_SUCCESS: {apkPath} ({new FileInfo(apkPath).Length} bytes)");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("APK 编译成功", $"安装包已生成：\n{apkPath}\n\n可直接无线传到 PICO 4 Ultra 文件管理器点击安装！", "好的");
            }
            else throw new InvalidOperationException($"APK build failed: {res.summary.result}, {res.summary.totalErrors} errors.");
        }

        private static void AddTracking(GameObject go, TrackedPoseDriver.DeviceType device, TrackedPoseDriver.TrackedPose pose)
        {
            var driver = go.AddComponent<TrackedPoseDriver>();
            if (!driver.SetPoseSource(device, pose))
                throw new InvalidOperationException("Invalid tracked pose: " + pose);
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            driver.UseRelativeTransform = false;
        }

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
            if (source.name == "LampWarmGlass" || source.name == "LanternPaper")
                shared.SetColor("emissiveFactor", new Color(0.42f, 0.21f, 0.06f));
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

        private static void BuildRouteGround(Transform stage, int index, int beat)
        {
            bool interior = index == 2 || (index == 7 && beat == 2) || (index == 11 && beat == 2);
            bool timber = (index == 3 && (beat == 0 || beat == 3)) || (index == 10 && beat == 3);
            bool roof = index == 5 && beat == 0;
            bool boat = CampaignRoute.Has(index, beat, RouteFeature.Boat);
            bool rainGround = index == 1 || index == 6 || index == 7 || index == 8 || index == 11 || index == 14;
            string groundMaterial = index == 2 ? "BankMarble" : index == 11 && beat == 2 ? "LaboratoryTile" :
                timber ? "InteriorWood" : rainGround && !interior ? (index >= 14 ? "OvercastStone" : "OvercastWetCobble") :
                interior || roof || index >= 14 ? "SidewalkSlab" : "WetCobbleRoad";
            Box(stage, "CampaignGround", new Vector3(boat ? -3.5f : 0f, -0.12f, -18f),
                new Vector3(boat ? 17f : 24f, 0.24f, 84f),
                WorldMaterial(groundMaterial), true);
            if (index == 2 && beat < 3) BankCheckerFloor(stage);
            if (boat)
            {
                Water(stage, "TransportBoatChannel", new Vector3(30f, -0.12f, -10f), 50f, 120f,
                    WorldTint("RiverWater", "WindowGlass", new Color(0.12f, 0.25f, 0.28f), 0.28f));
                // The common right-hand sniper platform becomes the quay's piled lookout.
                return;
            }
            if (index == 15 && beat == 3 || interior || timber || roof || index == 8 || index == 5 && beat == 2) return;
            foreach (int side in new[] { -1, 1 })
            {
                Box(stage, "Sidewalk", new Vector3(side * 8.75f, 0.06f, -18f),
                    new Vector3(6.3f, 0.12f, 84f), WorldMaterial("SidewalkSlab"));
                Box(stage, "Curb", new Vector3(side * 5.68f, 0.10f, -18f),
                    new Vector3(0.18f, 0.20f, 84f), WorldMaterial("GraniteCurb"));
            }
            ModernRoadVisual(stage, index, beat);
        }

        private static Transform BuildDuelChamber(Transform route)
        {
            var room = Group(route, "FinalDuelChamber", Vector3.zero);
            StageDetails = new List<MeshFilter>();
            var timber = WorldMaterial("WoodShutter");
            var plaster = WorldMaterial("AgedPlaster");
            Box(room,"TatamiFloor",new Vector3(0,-.015f,-4),new Vector3(14,.04f,16),
                WorldMaterial("TatamiWoven"), true);
            for (int x=-3;x<=3;x++) for(int z=0;z<4;z++)
                Box(room,"TatamiBinding",new Vector3(x*1.8f,.012f,2-z*3.6f),new Vector3(.055f,.018f,3.56f),timber);
            foreach(int side in new[]{-1,1})
            {
                Box(room,"RoomSideWall",new Vector3(side*7f,1.75f,-4),new Vector3(.3f,3.5f,16),plaster,true);
                for(int z=2;z>=-10;z-=3)
                {
                    Box(room,"ShojiPaper",new Vector3(side*6.82f,1.65f,z),new Vector3(.035f,2.7f,2.7f),
                        WorldTint("ShojiPaper","BurlapSack",new Color(1.0f,.96f,.82f),.92f));
                    for(int bar=0;bar<5;bar++)
                        Box(room,"ShojiLattice",new Vector3(side*6.79f,.43f+bar*.58f,z),new Vector3(.05f,.04f,2.74f),timber);
                    Box(room,"TimberPost",new Vector3(side*6.77f,1.7f,z-1.4f),new Vector3(.12f,3.4f,.13f),timber);
                }
                Box(room,"LowLacquerTable",new Vector3(side*4.4f,.48f,-6),new Vector3(2.3f,.15f,1.4f),timber);
                foreach(int end in new[]{-1,1})
                    Box(room,"TableLeg",new Vector3(side*4.4f+end*.9f,.2f,-6),new Vector3(.13f,.4f,1.1f),timber);
            }
            Box(room,"RoomRearWall",new Vector3(0,1.75f,4),new Vector3(14,3.5f,.3f),plaster,true);
            Box(room,"DuelBackWall",new Vector3(0,1.75f,-12),new Vector3(14,3.5f,.3f),plaster,true);
            Box(room,"ChamberCeiling",new Vector3(0,3.6f,-4),new Vector3(14,.25f,16),timber);
            Box(room,"TokonomaAlcove",new Vector3(0,1.7f,-11.74f),new Vector3(3.1f,2.8f,.08f),
                WorldTint("ScrollPaper","AgedPlaster",new Color(.84f,.77f,.58f),.88f));
            Box(room,"HangingScroll",new Vector3(0,1.85f,-11.68f),new Vector3(1.1f,1.6f,.03f),plaster);
            BuildDuelRefinement(room);
            BatchStageDetails(room); room.gameObject.SetActive(false); return room;
        }

        private static void BuildStageCover(Transform stage, int index, int beat)
        {
            BuildCoverVisual(stage, index, beat, "PlayerCoverVisual", new Vector3(0f, 0f, -1.2f),
                new Vector3(2.1f, 1.14f, 0.66f));
            AddCoverCollider(stage, "PlayerCover", new Vector3(0f, 0.57f, -1.2f), new Vector3(2.1f, 1.14f, 0.66f), 0f);
            var positions = GameSimulation.GetCoverPositions(index, beat);
            if (positions.Length != 3) throw new InvalidOperationException("Expected three AI cover positions.");
            for (int i = 0; i < positions.Length; i++)
            {
                var local = positions[i] - stage.position + new Vector3(0f, 0f, 0.8f);
                BuildCoverVisual(stage, index, beat, "EnemyBarricadeVisual_" + i, local, new Vector3(1.8f, 0.9f, 0.5f));
                AddCoverCollider(stage, "EnemyCover_" + i, local + Vector3.up * 0.45f, new Vector3(1.8f, 0.9f, 0.5f), 0f);
            }
            if (!GameSimulation.HasElevatedFire(index, beat)) return;
            foreach (int side in new[] { -1, 1 })
            {
                bool gallery = index == 2 || index == 7 || index >= 14;
                var platform = Group(stage, (gallery ? "BuildingGallery_" : "OutbuildingRoof_") + side,
                    new Vector3(side * 4.8f, 0f, -18f));
                var surface = WorldMaterial(gallery ? "StoneTrim" : "RoofTile");
                var wall = WorldMaterial(index >= 14 ? "AgedPlaster" : index == 3 || index == 6 ? "RedBrick" : "GreyBrick");
                Box(platform, "Deck", new Vector3(side * 0.35f, 3.65f, 0f), new Vector3(2.2f, 0.3f, 2.8f),
                    surface, true);
                // The existing shooter coordinates and open player-facing edge remain unchanged.
                Box(platform, "RearBuildingWall", new Vector3(side * 0.35f, 1.7f, -1.32f),
                    new Vector3(2.2f, 3.4f, 0.15f), wall);
                for (int end = -1; end <= 1; end += 2)
                {
                    Box(platform, "OutboardPier", new Vector3(side * 1.25f, 1.85f, end * 1.1f),
                        new Vector3(0.16f, 3.7f, 0.16f), wall, true);
                }
                if (gallery)
                {
                    Box(platform, "GalleryRearRail", new Vector3(side * 0.35f, 4.3f, -1.3f),
                        new Vector3(2.2f, 0.12f, 0.12f), WorldMaterial("WroughtIron"));
                    Box(platform, "GalleryOuterRail", new Vector3(side * 1.35f, 4.3f, 0f),
                        new Vector3(0.12f, 0.12f, 2.6f), WorldMaterial("WroughtIron"));
                }
                else
                {
                    Box(platform, "RoofEave", new Vector3(side * 0.35f, 3.45f, 1.38f),
                        new Vector3(2.4f, 0.16f, 0.24f), surface);
                    var darkGlass = WorldTint("OutbuildingDarkGlass", "WindowGlass", new Color(.19f, .24f, .28f), .24f);
                    var frameIron = WorldMaterial("WroughtIron");
                    Box(platform, "OutbuildingWindow", new Vector3(side * 0.35f, 2.1f, -1.22f),
                        new Vector3(0.85f, 1.1f, 0.04f), darkGlass);
                    Box(platform, "OutbuildingWindowMullionV", new Vector3(side * 0.35f, 2.1f, -1.20f),
                        new Vector3(0.05f, 1.12f, 0.06f), frameIron);
                    Box(platform, "OutbuildingWindowMullionH", new Vector3(side * 0.35f, 2.1f, -1.20f),
                        new Vector3(0.88f, 0.05f, 0.06f), frameIron);
                    Box(platform, "OutbuildingWindowSill", new Vector3(side * 0.35f, 1.53f, -1.18f),
                        new Vector3(0.98f, 0.09f, 0.14f), WorldMaterial("StoneTrim"));
                }
            }
        }

        private static void BuildCoverVisual(Transform stage, int index, int beat, string name, Vector3 position, Vector3 size)
        {
            var root = Group(stage, name, position);
            float w = size.x, h = size.y, d = size.z;
            if (index == 1 && beat == 0 || index == 4 || index == 5 || index == 6 || index == 8 ||
                index == 13 || index == 14)
            {
                ModernSandbagCover(stage, name, position, size);
            }
            else if (index == 2)
            {
                Box(root, "MarbleCounter", new Vector3(0, (h - .12f) * .5f, 0), new Vector3(w, h - .12f, d),
                    WorldMaterial("BankGreenMarble"));
                Box(root, "CounterTop", new Vector3(0, h - .06f, 0), new Vector3(w, .12f, d),
                    WorldMaterial("BankPaleMarble"));
                for (int side = -1; side <= 1; side += 2)
                    Box(root, "CounterBrassTrim", new Vector3(side * (w * .5f - .08f), h * .48f, d * .5f + .01f),
                        new Vector3(.04f, h * .75f, .025f), WorldMaterial("AgedBrass"));
            }
            else if (index == 7 && (beat == 1 || beat == 2))
            {
                var wood = WorldMaterial("WalnutWood");
                Box(root, "PewSeat", new Vector3(0, .38f, 0), new Vector3(w, .12f, d), wood);
                Box(root, "PewBack", new Vector3(0, (h + .38f) * .5f, d * .5f - .06f),
                    new Vector3(w, h - .38f, .12f), wood);
                for (int side = -1; side <= 1; side += 2)
                    Box(root, "PewEnd", new Vector3(side * (w * .5f - .07f), h * .5f, 0),
                        new Vector3(.14f, h, d), wood);
            }
            else if (index == 15)
            {
                var stone = WorldMaterial("StoneTrim");
                Box(root, "BalustradePlinth", new Vector3(0, .12f, 0), new Vector3(w, .24f, d), stone);
                Box(root, "BalustradePanel", new Vector3(0, h * .5f, 0), new Vector3(w, h - .24f, d * .55f), stone);
                Box(root, "BalustradeCap", new Vector3(0, h - .06f, 0), new Vector3(w, .12f, d), stone);
                for (int side = -1; side <= 1; side += 2)
                    Box(root, "BalustradePost", new Vector3(side * (w * .5f - .09f), h * .5f, 0),
                        new Vector3(.18f, h, d), stone);
            }
            else if (index == 3 || index == 10 || index == 11)
            {
                var crate = Place(LoadModel(ModelsFolder + "/props/wood-crate.glb"), root, Vector3.zero, Quaternion.identity);
                crate.transform.localScale = new Vector3(w / 2.1f, h / 1.14f, d / .66f);
                if (index == 3)
                {
                    var nightWood = PbrVariant("NightDockCrateWood", "CrateWood", "props/crate-wood",
                        new Color(.38f, .44f, .52f), .96f);
                    foreach (var renderer in crate.GetComponentsInChildren<Renderer>(true))
                    {
                        var materials = renderer.sharedMaterials;
                        for (int i = 0; i < materials.Length; i++)
                            if (materials[i] && materials[i].name.Contains("CrateWood")) materials[i] = nightWood;
                        renderer.sharedMaterials = materials;
                    }
                }
            }
            else
            {
                var wood = WorldMaterial("WoodShutter");
                var iron = WorldMaterial("WroughtIron");
                for (int row = 0; row < 4; row++)
                    Box(root, "RoadBarrierPlank", new Vector3(0, h * (row + .5f) / 4, 0),
                        new Vector3(w, h / 4 - .015f, d * .55f), wood);
                for (int side = -1; side <= 1; side += 2)
                    Box(root, "RoadBarrierPost", new Vector3(side * (w * .5f - .12f), h * .5f, 0),
                        new Vector3(.12f, h, d), iron);
            }
        }

        private static void StreetBay(Transform parent, string bayType, float x, float z, float yaw, bool shops = true)
        {
            var kit = LoadModel(ModelsFolder + "/environment/street-kit.glb");
            var bay = PlaceNode(kit, bayType, parent, new Vector3(x, 0f, z), yaw);
            float height = bayType == "ShikumenBay_Red" ? 10.2f : bayType == "ShikumenBay_Grey" ? 9.4f : 8.2f;
            AddCoverCollider(bay.transform, "WallBlocker", new Vector3(0f, height * 0.5f, -0.15f),
                new Vector3(12.4f, height, 5.9f), 0f);
            if (!shops) return;
            var front = Group(parent, "ShopFront", new Vector3(x, 0f, z), yaw);
            PlaceNode(LoadModel(ModelsFolder + "/props/shop-signs.glb"),
                "Sign_" + (Mathf.RoundToInt(Mathf.Abs(z)) % 8), front, new Vector3(2.8f, 3.25f, 3.18f), 0f);
            Place(LoadModel(ModelsFolder + "/props/awning.glb"), front, new Vector3(-2.8f, 2.9f, 3.2f), Quaternion.identity);
            Place(LoadModel(ModelsFolder + "/props/lantern.glb"), front, new Vector3(0f, 3.1f, 3.3f), Quaternion.identity);
            Beam(front, "Lantern forged wall arm", new Vector3(0f, 3.56f, 3.0f),
                new Vector3(0f, 3.56f, 3.34f), .04f, WorldMaterial("WroughtIron"));
            Beam(front, "Lantern short suspension", new Vector3(0f, 3.56f, 3.34f),
                new Vector3(0f, 3.28f, 3.34f), .028f, WorldMaterial("WroughtIron"));
            PlaceNode(LoadModel(ModelsFolder + "/props/utility-kit.glb"), "DrainPipe", front,
                new Vector3(5.7f, 0.15f, 3.12f), 0f);
        }

        private static void Building(Transform parent, string name, Vector3 pos, Vector3 size, string wall, bool columns = false)
        {
            var building = Group(parent, name, pos);
            var stone = WorldMaterial("StoneTrim");
            Box(building, "Masonry", Vector3.up * (size.y * 0.5f), size, WorldMaterial(wall), true);
            Box(building, "Foundation", Vector3.up * 0.18f, new Vector3(size.x + 0.2f, 0.36f, size.z + 0.2f), stone);
            Box(building, "Rising damp course", Vector3.up * .48f, new Vector3(size.x + .035f, .30f, size.z + .035f),
                WorldTint("MasonryRisingDamp_" + wall, wall, new Color(.47f, .51f, .47f), .95f));
            Box(building, "Cornice shadow course", Vector3.up * (size.y - .26f), new Vector3(size.x + .22f, .13f, size.z + .22f), stone);
            Box(building, "RoofCornice", Vector3.up * size.y, new Vector3(size.x + 0.5f, 0.35f, size.z + 0.5f), stone);
            Box(building, "Roof", Vector3.up * (size.y + 0.3f), new Vector3(size.x + 0.2f, 0.28f, size.z + 0.2f),
                WorldMaterial("CeramicRoof"));
            for (int face = 0; face < 4; face++)
            {
                float width = face % 2 == 0 ? size.x : size.z;
                float depth = face % 2 == 0 ? size.z : size.x;
                var facade = Group(building, "Facade_" + face, Vector3.zero, face * 90f);
                int bays = Mathf.Max(2, Mathf.FloorToInt(width / 2.4f));
                float pitch = width / bays;
                for (int bay = 0; bay < bays; bay++)
                {
                    float x = -width * 0.5f + pitch * (bay + 0.5f);
                    for (float y = 2f; y < size.y - 0.7f; y += 2.7f)
                    {
                        Box(facade, "WindowRecess", new Vector3(x, y, depth * 0.5f + 0.012f),
                            new Vector3(1.05f, 1.65f, 0.025f), WorldMaterial("WoodShutter"));
                        Box(facade, "WindowGlass", new Vector3(x, y + 0.04f, depth * 0.5f + 0.042f),
                            new Vector3(0.83f, 1.38f, 0.025f), WorldMaterial("WindowGlass"));
                        Box(facade, "WindowMullion", new Vector3(x, y, depth * 0.5f + 0.105f),
                            new Vector3(0.048f, 1.5f, 0.065f), WorldMaterial("WoodShutter"));
                        Box(facade, "WindowTransom", new Vector3(x, y + .28f, depth * 0.5f + .105f),
                            new Vector3(.94f, .045f, .065f), WorldMaterial("WoodShutter"));
                        foreach (int side in new[] { -1, 1 })
                            Box(facade, "DeepWindowReveal", new Vector3(x + side * .52f, y, depth * .5f + .10f),
                                new Vector3(.09f, 1.76f, .24f), stone);
                        Box(facade, "WindowHead", new Vector3(x, y + .86f, depth * .5f + .11f),
                            new Vector3(1.18f, .12f, .26f), stone);
                        Box(facade, "WindowSill", new Vector3(x, y - 0.8f, depth * 0.5f + 0.19f),
                            new Vector3(1.28f, 0.14f, 0.40f), stone);
                        Box(facade, "SillApron", new Vector3(x, y - .94f, depth * .5f + .08f),
                            new Vector3(.83f, .18f, .12f), stone);
                        if ((bay + face + Mathf.RoundToInt(y * 2f)) % 4 == 0)
                        {
                            Box(facade, "Open timber shutter", new Vector3(x - .73f, y, depth * .5f + .16f),
                                new Vector3(.32f, 1.54f, .07f), WorldMaterial("WoodShutter")).transform.localRotation = Quaternion.Euler(0f, -18f, 0f);
                            Box(facade, "Open timber shutter", new Vector3(x + .73f, y, depth * .5f + .16f),
                                new Vector3(.32f, 1.54f, .07f), WorldMaterial("WoodShutter")).transform.localRotation = Quaternion.Euler(0f, 18f, 0f);
                        }
                        if ((bay + face) % 3 == 0)
                            Box(facade, "Window runoff stain", new Vector3(x + .31f, y - 1.28f, depth * .5f + .014f),
                                new Vector3(.075f, .55f + (bay % 2) * .22f, .018f),
                                WorldTint("WindowRunoff", "AgedPlaster", new Color(.40f, .44f, .40f), .96f));
                    }
                    if (columns)
                    {
                        Box(facade, "Pilaster", new Vector3(x - pitch * 0.43f, size.y * 0.5f, depth * 0.5f + 0.2f),
                            new Vector3(0.3f, size.y - 0.3f, 0.38f), stone);
                        Box(facade, "Capital", new Vector3(x - pitch * 0.43f, size.y - 0.4f, depth * 0.5f + 0.22f),
                            new Vector3(0.55f, 0.28f, 0.5f), stone);
                    }
                }
            }
        }

        private static void Rails(Transform parent, float x, float z, float length, bool sleepers)
        {
            var steel = WorldMaterial("TramSteelRail");
            foreach (int side in new[] { -1, 1 })
                Box(parent, "SteelRail", new Vector3(x + side * 0.72f, 0.025f, z), new Vector3(0.065f, 0.035f, length), steel);
            if (!sleepers) return;
            for (float offset = -length * 0.5f; offset < length * 0.5f; offset += 1.2f)
                Box(parent, "RailSleeper", new Vector3(x, 0.008f, z + offset), new Vector3(2f, 0.03f, 0.18f),
                    WorldMaterial("CrateWood"));
        }

        private static void Car(Transform stage, float x, float z, float yaw)
        {
            var car = Place(LoadModel(ModelsFolder + "/props/car-1930.glb"), stage,
                new Vector3(x, 0.12f, z), Quaternion.Euler(0f, yaw, 0f));
            AddCoverCollider(car.transform, "CarLowerBlocker", new Vector3(0f, 0.55f, 0f), new Vector3(1.72f, 1.05f, 4f), 0f);
            AddCoverCollider(car.transform, "CarCabinBlocker", new Vector3(0f, 1.3f, -0.25f), new Vector3(1.38f, 0.55f, 1.95f), 0f);
        }

        private static void BatchStageDetails(Transform stage)
        {
            var groups = new Dictionary<(Material material, int x, int z), List<CombineInstance>>();
            foreach (var filter in StageDetails)
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                var local = stage.InverseTransformPoint(filter.transform.position);
                var key = (renderer.sharedMaterial, Mathf.FloorToInt(local.x / 16f), Mathf.FloorToInt(local.z / 16f));
                if (!groups.TryGetValue(key, out var instances))
                {
                    instances = new List<CombineInstance>();
                    groups.Add(key, instances);
                }
                instances.Add(new CombineInstance
                {
                    mesh = filter.sharedMesh,
                    transform = stage.worldToLocalMatrix * filter.transform.localToWorldMatrix,
                });
            }
            foreach (var group in groups)
            {
                string name = $"{stage.parent.name}_{stage.name}_{group.Key.material.name}_{group.Key.x}_{group.Key.z}";
                string path = SettingsFolder + "/Meshes/" + name + ".asset";
                var combined = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                combined.CombineMeshes(group.Value.ToArray(), true, true);
                combined.RecalculateBounds();
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null)
                {
                    AssetDatabase.CreateAsset(combined, path);
                    mesh = combined;
                }
                else
                {
                    EditorUtility.CopySerialized(combined, mesh);
                    UnityEngine.Object.DestroyImmediate(combined);
                }
                EditorUtility.SetDirty(mesh);
                var go = Group(stage, "DetailBatch_" + name, Vector3.zero).gameObject;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = group.Key.material;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic);
            }
            foreach (var filter in StageDetails)
            {
                var go = filter.gameObject;
                if (go.GetComponent<Collider>() == null && go.transform.childCount == 0)
                    UnityEngine.Object.DestroyImmediate(go);
                else
                {
                    UnityEngine.Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                    UnityEngine.Object.DestroyImmediate(filter);
                }
            }
            StageDetails = null;
        }

        private static void Waterfront(Transform stage, int side, bool dock, bool boatChannel = false)
        {
            var water = WorldTint("RiverWater", "WindowGlass", new Color(0.12f, 0.25f, 0.28f), 0.28f);
            float edge = boatChannel ? 5f : 12f;
            if (!boatChannel) Water(stage, "HuangpuRiver", new Vector3(side * 35f, -0.66f, -16f), 46f, 88f, water);
            Box(stage, "QuayWall", new Vector3(side * edge, -0.65f, -18f),
                new Vector3(0.5f, 1.5f, 84f), WorldMaterial("StoneTrim"), true);
            for (float z = 20f; z > -58f; z -= 6f)
            {
                if (boatChannel && z < -6f && z > -39f) continue;
                Box(stage, "MooringBollard", new Vector3(side * (edge - 0.6f), 0.38f, z),
                    new Vector3(0.34f, 0.76f, 0.34f), WorldMaterial("WroughtIron"), true);
                Box(stage, "BollardCap", new Vector3(side * (edge - 0.6f), 0.73f, z),
                    new Vector3(0.65f, 0.15f, 0.32f), WorldMaterial("WroughtIron"));
            }
            for (int i = 0; i < 4; i++)
                Building(stage, "OppositeBankWarehouse_" + i, new Vector3(side * 54f, -0.8f, 14f - i * 20f),
                    new Vector3(9f, 8f + i % 2 * 3f, 16f), i % 2 == 0 ? "GreyBrick" : "RedBrick");
            if (!dock) return;
            var pier = Group(stage, "CargoPier", new Vector3(side * 19f, 0f, boatChannel ? 18f : -6f));
            Box(pier, "PierDeck", new Vector3(0f, -0.06f, 0f), new Vector3(14f, 0.2f, 6f), WorldMaterial("CrateWood"), true);
            for (int x = -6; x <= 6; x += 3)
                foreach (int pierSide in new[] { -1, 1 })
                    Box(pier, "PierPile", new Vector3(x, -0.4f, pierSide * 2.75f),
                        new Vector3(0.35f, 1.8f, 0.35f), WorldMaterial("CrateWood"));
            var boat = Group(stage, "MooredRiverLighter", new Vector3(side * 24f, -0.6f, -17f));
            Box(boat, "Hull", Vector3.up * 0.42f, new Vector3(4.6f, 0.85f, 13f), WorldMaterial("ClutterWood"));
            Box(boat, "Gunwale", Vector3.up * 0.86f, new Vector3(4.8f, 0.18f, 13.4f), WorldMaterial("WroughtIron"));
            Box(boat, "Deck", Vector3.up * 0.97f, new Vector3(4.3f, 0.1f, 12.6f), WorldMaterial("CrateWood"));
            Building(boat, "Wheelhouse", new Vector3(0f, 1f, -3.8f), new Vector3(2.7f, 2.7f, 3f), "AgedPlaster");
            CargoStack(boat, 0f, 1f, 1.8f, 3);
            Crane(stage, side * 15f, -31f, side);
        }

        private static void Crane(Transform stage, float x, float z, int direction)
        {
            var root = Group(stage, "HarbourGantryCrane", new Vector3(x, 0f, z));
            var steel = WorldMaterial("WroughtIron");
            Box(root, "CraneFoot", Vector3.up * 0.3f, new Vector3(3.2f, 0.6f, 3.2f), WorldMaterial("StoneTrim"), true);
            foreach (int side in new[] { -1, 1 })
            {
                Beam(root, "TowerLeg", new Vector3(side, 0.6f, -1f), new Vector3(side * 0.5f, 10f, -0.5f), 0.25f, steel);
                Beam(root, "TowerLeg", new Vector3(side, 0.6f, 1f), new Vector3(side * 0.5f, 10f, 0.5f), 0.25f, steel);
                for (int y = 1; y < 9; y += 2)
                    Beam(root, "LatticeBrace", new Vector3(-0.8f, y, side * 0.8f),
                        new Vector3(0.8f, y + 2f, side * 0.8f), 0.1f, steel);
            }
            Beam(root, "CraneJib", new Vector3(-direction * 3f, 9f, 0f), new Vector3(direction * 9f, 11f, 0f), 0.4f, steel);
            Beam(root, "JibCable", new Vector3(0f, 12f, 0f), new Vector3(direction * 9f, 11f, 0f), 0.045f, steel);
            Beam(root, "HoistCable", new Vector3(direction * 7f, 10.6f, 0f), new Vector3(direction * 7f, 3f, 0f), 0.05f, steel);
            Box(root, "SuspendedCargo", new Vector3(direction * 7f, 2.5f, 0f), new Vector3(1.8f, 1f, 1.8f),
                WorldMaterial("CrateWood"));
        }

        private static void CargoStack(Transform stage, float x, float y, float z, int count)
        {
            var crate = LoadModel(ModelsFolder + "/props/wood-crate.glb");
            for (int i = 0; i < count; i++)
            {
                var pos = new Vector3(x + (i % 2) * 2.25f, y + (i / 2) * 1.14f, z);
                Place(crate, stage, pos, Quaternion.identity);
                AddCoverCollider(stage, "CargoBlocker", pos + Vector3.up * 0.57f, new Vector3(2.1f, 1.14f, 0.66f), 0f);
            }
        }

        private static void Shed(Transform stage, string name, float x, float z, float width, float length, bool damaged = false)
        {
            var root = Group(stage, name, new Vector3(x, 0f, z));
            var brick = WorldMaterial("RedBrick");
            var iron = WorldMaterial("WroughtIron");
            var stone = WorldMaterial("StoneTrim");
            var factoryGlass = WorldTint("FactoryClerestoryGlass", "WindowGlass", new Color(0.18f, 0.23f, 0.27f), 0.24f);
            foreach (int side in new[] { -1, 1 })
            {
                Box(root, "WarehouseWall", new Vector3(side * width * 0.5f, 3.2f, 0f),
                    new Vector3(0.4f, 6.4f, length), brick, true);
                for (float bay = -length * 0.5f + 2f; bay < length * 0.5f; bay += 4f)
                {
                    // Framed 8-pane industrial steel-sash clerestory window with concrete lintel & sill
                    float wx = side * (width * 0.5f + 0.21f);
                    Box(root, "FactoryWindow", new Vector3(wx, 4.6f, bay),
                        new Vector3(0.05f, 1.54f, 2.24f), factoryGlass);
                    float fx = side * (width * 0.5f + 0.24f);
                    // Outer steel frame + horizontal transom + 3 vertical mullions
                    Box(root, "FactoryFrameTop", new Vector3(fx, 5.40f, bay), new Vector3(0.09f, 0.08f, 2.38f), iron);
                    Box(root, "FactoryFrameBot", new Vector3(fx, 3.80f, bay), new Vector3(0.09f, 0.08f, 2.38f), iron);
                    Box(root, "FactoryTransom", new Vector3(fx, 4.60f, bay), new Vector3(0.07f, 0.06f, 2.30f), iron);
                    for (int m = -2; m <= 2; m++)
                        Box(root, "FactoryMullion", new Vector3(fx, 4.60f, bay + m * 0.57f),
                            new Vector3(m == -2 || m == 2 ? 0.09f : 0.06f, 1.62f, m == -2 || m == 2 ? 0.08f : 0.05f), iron);
                    Box(root, "FactoryStoneSill", new Vector3(side * (width * 0.5f + 0.27f), 3.72f, bay),
                        new Vector3(0.18f, 0.12f, 2.52f), stone);
                    Box(root, "FactoryStoneLintel", new Vector3(side * (width * 0.5f + 0.25f), 5.49f, bay),
                        new Vector3(0.14f, 0.14f, 2.54f), stone);
                    Box(root, "SteelUpright", new Vector3(side * (width * 0.5f - 0.3f), 3.6f, bay),
                        new Vector3(0.22f, 7.2f, 0.22f), iron);
                    if (!damaged || bay < 0f)
                    {
                        var roof = Box(root, "PitchedRoof", new Vector3(side * width * 0.25f, 7f, bay),
                            new Vector3(width * 0.53f, 0.16f, 3.95f), WorldMaterial("CeramicRoof"));
                        roof.transform.localRotation = Quaternion.Euler(0f, 0f, -side * 12f);
                    }
                    Beam(root, "RoofTruss", new Vector3(-width * 0.5f, 6.4f, bay),
                        new Vector3(0f, 7.6f, bay), 0.16f, iron);
                    Beam(root, "RoofTruss", new Vector3(width * 0.5f, 6.4f, bay),
                        new Vector3(0f, 7.6f, bay), 0.16f, iron);
                }
            }
            Box(root, "BackWall", new Vector3(0f, 3.2f, -length * 0.5f), new Vector3(width, 6.4f, 0.4f), brick, true);
            foreach (int side in new[] { -1, 1 })
                Box(root, "OpenSlidingDoor", new Vector3(side * width * 0.34f, 2.6f, length * 0.5f),
                    new Vector3(width * 0.30f, 5.2f, 0.22f), iron, true);
            Box(root, "LoadingLip", new Vector3(0f, 0.15f, length * 0.5f + 0.65f),
                new Vector3(width + 0.4f, 0.3f, 1.4f), WorldMaterial("StoneTrim"));
        }

        private static void Chimney(Transform stage, float x, float z, float height)
        {
            var root = Group(stage, "TextileMillChimney", new Vector3(x, 0f, z));
            Box(root, "ChimneyPlinth", Vector3.up, new Vector3(3f, 2f, 3f), WorldMaterial("GreyBrick"), true);
            Box(root, "BrickStack", Vector3.up * (height * 0.5f), new Vector3(1.6f, height, 1.6f), WorldMaterial("RedBrick"), true);
            Box(root, "ChimneyCrown", Vector3.up * height, new Vector3(2f, 0.55f, 2f), WorldMaterial("StoneTrim"));
            for (float y = 3f; y < height; y += 3f)
                Box(root, "IronStackBand", Vector3.up * y, new Vector3(1.66f, 0.12f, 1.66f), WorldMaterial("WroughtIron"));
        }

        private static void Bridge(Transform stage)
        {
            var water = WorldTint("RiverWater", "WindowGlass", new Color(0.12f, 0.25f, 0.28f), 0.28f);
            var iron = WorldMaterial("WroughtIron");
            foreach (int side in new[] { -1, 1 })
            {
                Water(stage, "SuzhouCreek", new Vector3(side * 28f, -1.44f, -22f), 32f, 24f, water);
                Box(stage, "BridgeAbutment", new Vector3(side * 9f, -0.6f, -22f),
                    new Vector3(5.5f, 1.2f, 27f), WorldMaterial("StoneTrim"));
                Box(stage, "BridgeSideGirder", new Vector3(side * 6.15f, 0.8f, -22f),
                    new Vector3(0.28f, 0.35f, 25f), iron, true);
                for (float z = -10f; z >= -34f; z -= 4f)
                {
                    Box(stage, "RivetedBridgePost", new Vector3(side * 6.15f, 1.8f, z),
                        new Vector3(0.26f, 3.6f, 0.28f), iron, true);
                    if (z > -34f)
                    {
                        Beam(stage, "BridgeDiagonal", new Vector3(side * 6.15f, 0.5f, z),
                            new Vector3(side * 6.15f, 3.4f, z - 4f), 0.16f, iron);
                        Beam(stage, "BridgeDiagonal", new Vector3(side * 6.15f, 3.4f, z),
                            new Vector3(side * 6.15f, 0.5f, z - 4f), 0.16f, iron);
                    }
                }
                Box(stage, "BridgeTopChord", new Vector3(side * 6.15f, 3.55f, -22f),
                    new Vector3(0.3f, 0.24f, 25f), iron);
                Building(stage, "CanalBank", new Vector3(side * 26f, 0f, 4f),
                    new Vector3(14f, 9f, 14f), "AgedPlaster");
                Building(stage, "FarCanalBank", new Vector3(side * 26f, 0f, -46f),
                    new Vector3(14f, 12f, 14f), "RedBrick");
            }
            Rails(stage, 0f, -18f, 80f, false);
        }

        private static void Tram(Transform stage, float x, float z, float yaw, bool damaged = false)
        {
            var tram = Group(stage, damaged ? "AbandonedTram" : "ShanghaiTram", new Vector3(x, 0.14f, z), yaw);
            var paint = WorldTint("TramGreen", "CarPaint", new Color(0.25f, 0.40f, 0.29f), 0.68f);
            var wood = WorldMaterial("WoodShutter");
            Box(tram, "TramChassis", Vector3.up * 0.45f, new Vector3(2.4f, 0.3f, 8.7f), WorldMaterial("WroughtIron"), true);
            Box(tram, "TramLowerBody", Vector3.up * 1.05f, new Vector3(2.35f, 0.95f, 8.3f), paint, true);
            Box(tram, "PassengerCabin", Vector3.up * 2f, new Vector3(2.22f, 1.1f, 7.5f), wood, true);
            Box(tram, "TramRoof", Vector3.up * 2.75f, new Vector3(2.6f, 0.3f, 9f), WorldMaterial("CeramicRoof"));
            for (int side = -1; side <= 1; side += 2)
            {
                for (int window = 0; window < 6; window++)
                    Box(tram, "PassengerWindow", new Vector3(side * 1.13f, 2.08f, -3f + window * 1.2f),
                        new Vector3(0.04f, 0.86f, 0.95f), WorldMaterial("WindowGlass"));
                foreach (float axle in new[] { -2.5f, 2.5f })
                    Round(tram, "TramWheel", new Vector3(side * 1.04f, 0.4f, axle),
                        new Vector3(0.22f, 0.76f, 0.76f), WorldMaterial("WroughtIron"));
                Box(tram, "DriverWindow", new Vector3(0f, 2.03f, side * 3.78f),
                    new Vector3(1.8f, 0.88f, 0.04f), WorldMaterial("WindowGlass"));
                Box(tram, "PlatformStep", new Vector3(0f, 0.4f, side * 4.4f),
                    new Vector3(1.8f, 0.18f, 0.45f), WorldMaterial("WroughtIron"));
            }
            Beam(tram, "TrolleyPole", new Vector3(0f, 2.9f, 0f),
                new Vector3(damaged ? 1.6f : 0f, damaged ? 3.4f : 5.5f, -3f), 0.06f, WorldMaterial("WroughtIron"));
        }

        private static void Sandbags(Transform stage, float x, float z, int sections, float yaw = 0f)
        {
            // Embed slightly into the 0.12m sidewalk with a dark timber footing beam & contact shadow
            // so sandbag walls sit heavily planted and never appear to hover over bright stone.
            var root = Group(stage, "SandbagEmplacement", new Vector3(x, 0.095f, z), yaw);
            float totalWidth = Mathf.Max(1.1f, (sections - 1) * 1.03f + 1.12f);
            float midX = (sections - 1) * 0.515f;
            var timber = WorldTint("SandbagFootingTimber", "InteriorWood", new Color(0.24f, 0.20f, 0.16f), 0.94f);
            Box(root, "SandbagTimberFooting", new Vector3(midX, 0.025f, 0f),
                new Vector3(totalWidth, 0.07f, 0.62f), timber);
            var contact = AtmosphereMaterial("ContactAO", "decals/contact-ao.png",
                new Color(.02f, .025f, .03f, .78f), false, .5f, 2950);
            AtmoQuad(root, "SandbagContactAO", new Vector3(midX, 0.036f, 0f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(totalWidth + 0.65f, 1.38f, 1f), contact);
            for (int i = 0; i < sections; i++)
            {
                ModernSandbagCover(root, "StitchedSandbagSection", new Vector3(i * 1.03f, 0.01f, 0f),
                    new Vector3(1.05f, .92f, .5f));
                AddCoverCollider(root, "SandbagBlocker", new Vector3(i * 1.03f, 0.46f, 0f),
                    new Vector3(1.05f, 0.92f, 0.5f), 0f);
            }
        }

        private static void HeadquartersGate(Transform stage, float z, bool fortified)
        {
            var root = Group(stage, "HeadquartersGate", new Vector3(0f, 0f, z));
            var stone = WorldMaterial("StoneTrim");
            foreach (int side in new[] { -1, 1 })
            {
                Building(root, "Guardhouse", new Vector3(side * 9.7f, 0f, 0f),
                    new Vector3(5f, fortified ? 6f : 4f, 5f), "GreyBrick");
                Box(root, "GatePier", new Vector3(side * 6.4f, 3.2f, 0f), new Vector3(1.1f, 6.4f, 1.1f), stone, true);
                Box(root, "OpenGateLeaf", new Vector3(side * 6.4f, 1.8f, -2.2f),
                    new Vector3(0.16f, 3.6f, 4.3f), WorldMaterial("WroughtIron"), true);
                for (int bar = 0; bar < 12; bar++)
                    Box(root, "FenceBars", new Vector3(side * (12.5f + bar * 0.42f), 1.7f, 0f),
                        new Vector3(0.06f, 3.4f, 0.06f), WorldMaterial("WroughtIron"));
            }
            Box(root, "GateLintel", Vector3.up * 6.4f, new Vector3(14f, 0.65f, 1.2f), stone, true);
            Box(root, "LintelInset", new Vector3(0f, 6.45f, 0.63f), new Vector3(4.5f, 0.32f, 0.08f),
                WorldMaterial("WroughtIron"));
        }

        private static void Bunker(Transform stage, string name, float x, float z, float width)
        {
            var root = Group(stage, name, new Vector3(x, 0f, z));
            var concrete = WorldMaterial("StoneTrim");
            Box(root, "BunkerBody", Vector3.up * 1.45f, new Vector3(width, 2.9f, 7f), concrete, true);
            Box(root, "ArmouredRoof", Vector3.up * 3f, new Vector3(width + 0.8f, 0.7f, 7.8f), concrete, true);
            for (float slot = -width * 0.5f + 1.7f; slot < width * 0.5f; slot += 3f)
            {
                Box(root, "EmbrasureShadow", new Vector3(slot, 1.9f, 3.52f), new Vector3(1.6f, 0.38f, 0.06f),
                    WorldMaterial("WindowGlass"));
                Box(root, "EmbrasureBrow", new Vector3(slot, 2.23f, 3.72f), new Vector3(2f, 0.22f, 0.5f), concrete);
            }
            Sandbags(root, -width * 0.45f, 4.3f, Mathf.RoundToInt(width * 0.85f));
        }

        private static void BuildRouteArchitecture(Transform route, int index, int beat)
        {
            var stage = Group(route, CampaignRoute.Get(index, beat).Place, Vector3.zero);
            var kit = LoadModel(ModelsFolder + "/environment/street-kit.glb");
            if (index == 2)
            {
                PbrVariant("BankGreenMarble", "StoneTrim", "environment/bank-marble", new Color(0.58f, 0.68f, 0.62f), 0.52f);
                PbrVariant("BankPaleMarble", "StoneTrim", "environment/bank-marble", new Color(0.94f, 0.91f, 0.82f), 0.50f);
            }
            // Authored landmarks follow the shared route table. Exact geometry is a VR adaptation.
            // The combat corridor (x +/-4.6, z -8..-36) and player floor y=0 stay unobstructed.
            switch (index * CampaignRoute.Count + beat)
            {
                case 0:
                    StreetSide(stage, -1, 10.5f, 4f, 3, "ShikumenBay_Grey");
                    StreetSide(stage, 1, 13f, -5f, 2, "ShikumenBay_Plaster");
                    TimberGallery(stage, -8.4f, -13f, 44f);
                    Car(stage, -7.6f, 7f, 170f);
                    PlaceArchway(kit, stage, 19f);
                    Building(stage, "AlleyDogleg", new Vector3(-5f, 0f, -48f),
                        new Vector3(20f, 9f, 10f), "GreyBrick");
                    Laundry(stage, 2f);
                    break;
                case 1:
                    StreetBay(stage, "ShikumenBay_Red", -11f, 1f, 90f);
                    StreetBay(stage, "ShikumenBay_Grey", -11f, -29f, 90f);
                    StreetBay(stage, "ShikumenBay_Plaster", 13f, -33f, -90f);
                    Building(stage, "CornerGrocer", new Vector3(15f, 0f, 9f),
                        new Vector3(13f, 9f, 10f), "AgedPlaster");
                    MarketStalls(stage, 8.8f, -12f, 3);
                    Box(stage, "CrossStreetPaving", new Vector3(0f, -0.1f, -13f),
                        new Vector3(48f, 0.18f, 9f), WorldMaterial("WetCobbleRoad"));
                    Rails(Group(stage, "CrossStreetTramRails", new Vector3(0f, 0f, -13f), 90f), 0f, 0f, 48f, false);
                    Building(stage, "TurnTowardTelegraph", new Vector3(2f, 0f, -50f),
                        new Vector3(20f, 10f, 10f), "RedBrick");
                    StreetBay(stage, "ShikumenBay_Grey", 0f, 27f, 180f, false);
                    break;
                case 2:
                    StreetSide(stage, -1, 10.5f, 3f, 3, "ShikumenBay_Red");
                    Building(stage, "TelegraphAnnex", new Vector3(14f, 0f, -19f),
                        new Vector3(10f, 15f, 44f), "AgedPlaster", true);
                    Balcony(stage, 7.8f, -18f, 4.4f, 12f);
                    CargoStack(stage, -8f, 0f, -30f, 4);
                    TelegraphMast(stage, 14f, -26f);
                    Building(stage, "TelegraphAnnexEnd", new Vector3(0f, 0f, -51f),
                        new Vector3(22f, 12f, 8f), "AgedPlaster");
                    Laundry(stage, -6f);
                    Building(stage, "RearTenement", new Vector3(0f, 0f, 29f),
                        new Vector3(25f, 12f, 8f), "GreyBrick");
                    break;
                case 3:
                    Building(stage, "GreatNorthernTelegraphOffice", new Vector3(0f, 0f, -48f),
                        new Vector3(20f, 11f, 10f), "AgedPlaster", true);
                    TelegraphMast(stage, -7.5f, -45f);
                    TelegraphMast(stage, 7.5f, -45f);
                    BankPortico(stage, -40f);
                    StreetBay(stage, "ShikumenBay_Plaster", -13f, -13f, 90f);
                    StreetBay(stage, "ShikumenBay_Red", 13f, 7f, -90f);
                    CargoStack(stage, -9f, 0f, -30f, 6);
                    Building(stage, "TelegraphRearStreet", new Vector3(0f, 0f, 28f),
                        new Vector3(24f, 9f, 8f), "GreyBrick");
                    break;
                case 4:
                    StreetSide(stage, -1, 10.5f, 4f, 3, "ShikumenBay_Plaster");
                    Building(stage, "BankRearWall", new Vector3(15f, 0f, -15f),
                        new Vector3(12f, 14f, 52f), "StoneTrim", true);
                    BankDome(stage, new Vector3(15f, 14f, -35f));
                    MarketStalls(stage, -8f, -24f, 2);
                    Car(stage, 8f, 10f, 0f);
                    PlaceArchway(kit, stage, -42f);
                    StreetBay(stage, "ShikumenBay_Red", 0f, 28f, 180f, false);
                    BuildModernBankSample(stage);
                    break;
                case 5:
                    Building(stage, "BankCornerOffice", new Vector3(-17f, 0f, -12f),
                        new Vector3(15f, 16f, 16f), "StoneTrim", true);
                    BankDome(stage, new Vector3(-17f, 16f, -12f));
                    Rails(stage, 0f, -18f, 80f, false);
                    StreetSide(stage, 1, 11f, 2f, 3, "ShikumenBay_Red");
                    Box(stage, "JunctionPaving", new Vector3(0f, -0.1f, -24f),
                        new Vector3(48f, 0.18f, 13f), WorldMaterial("WetCobbleRoad"));
                    Car(stage, -8.5f, -31f, 35f);
                    Sandbags(stage, 7.2f, -38f, 3);
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, -50f, 0f, false);
                    StreetBay(stage, "ShikumenBay_Grey", -2f, 27f, 180f, false);
                    break;
                case 6:
                    Building(stage, "BankServiceWall", new Vector3(-14f, 0f, -15f),
                        new Vector3(12f, 15f, 56f), "StoneTrim", true);
                    BankDome(stage, new Vector3(-14f, 15f, -30f));
                    StreetSide(stage, 1, 10.8f, 2f, 3, "ShikumenBay_Grey");
                    Balcony(stage, 7.5f, -22f, 4.4f, 10f);
                    Box(stage, "LowBoundary", new Vector3(7.8f, 0.48f, -4f),
                        new Vector3(0.45f, 0.96f, 10f), WorldMaterial("GreyBrick"), true);
                    Stairs(stage, -9f, -27f, 3f, 12);
                    CargoStack(stage, 7f, 0f, -33f, 3);
                    PlaceArchway(kit, stage, 19f);
                    break;
                case 7:
                    Building(stage, "HSBCBankPortico", new Vector3(0f, 0f, -48f),
                        new Vector3(24f, 14f, 12f), "StoneTrim", true);
                    BankPortico(stage, -40f);
                    BankDome(stage, new Vector3(0f, 14f, -48f));
                    for (int bay = -2; bay <= 2; bay++)
                        ArchWindow(stage, new Vector3(bay * 4.5f, 0f, -41.8f), 1.5f, 3.2f,
                            WorldMaterial("StoneTrim"));
                    Rails(stage, 0f, 0f, 68f, false);
                    Building(stage, "BankOfficeWest", new Vector3(-17f, 0f, -28f),
                        new Vector3(12f, 13f, 18f), "AgedPlaster", true);
                    Building(stage, "BankOfficeEast", new Vector3(17f, 0f, -28f),
                        new Vector3(12f, 10f, 18f), "GreyBrick", true);
                    GardenBed(stage, -8f, -9f, 3f, 9f);
                    GardenBed(stage, 8f, -9f, 3f, 9f);
                    Car(stage, 9f, 9f, 90f);
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 28f, 180f, false);
                    break;
                case 8:
                    InteriorShell(stage, "PublicBankHall", 12f, 9f, "BankGreenMarble", true);
                    InteriorColumns(stage, 8f, 8.5f, "BankPaleMarble");
                    BankRedDoors(stage, 11.7f);
                    TellerRow(stage, -9.6f, -18f, 28f);
                    TellerRow(stage, 9.6f, -18f, 28f);
                    DoorFrame(stage, "InnerBankPassage", -42f, 7f, 6f, "StoneTrim");
                    ArchRib(stage, new Vector3(0f, 6f, -42f), 3.8f, WorldMaterial("BankPaleMarble"));
                    Round(stage, "BankWallClock", new Vector3(0f, 6.8f, -46.5f),
                        new Vector3(2.4f, 2.4f, 0.12f), WorldMaterial("AgedBrass"));
                    break;
                case 9:
                    InteriorShell(stage, "BehindTellerScreens", 10f, 6.5f, "BankGreenMarble");
                    BankRedDoors(stage, 9.7f);
                    TellerRow(stage, -7.8f, -16f, 40f);
                    for (int i = 0; i < 6; i++)
                        Desk(stage, 8f, 4f - i * 7f, true);
                    FilingCabinets(stage, 9.4f, -12f, 6);
                    DoorFrame(stage, "StaffPassage", -41f, 6.6f, 4.6f, "WoodShutter");
                    Box(stage, "RearCounter", new Vector3(0f, 0.6f, 16f),
                        new Vector3(15f, 1.2f, 1.2f), WorldMaterial("WoodShutter"), true);
                    break;
                case 10:
                    InteriorShell(stage, "BankStairwell", 12f, 11f, "BankGreenMarble");
                    BankRedDoors(stage, 11.7f);
                    Stairs(stage, -9f, -20f, 4f, 18);
                    Stairs(stage, 9f, -28f, 4f, 14);
                    Balcony(stage, -9f, -29f, 4.5f, 24f);
                    Balcony(stage, 9f, -32f, 4.5f, 18f);
                    Box(stage, "UpperLanding", new Vector3(0f, 4.5f, -42f),
                        new Vector3(23f, 0.3f, 6f), WorldMaterial("StoneTrim"), true);
                    DoorFrame(stage, "BasementArch", -42f, 7f, 4f, "StoneTrim");
                    for (int side = -1; side <= 1; side += 2)
                        GardenBed(stage, side * 8.5f, 5f, 2.2f, 3f);
                    break;
                case 11:
                    InteriorShell(stage, "VaultAntechamber", 10f, 6f, "GreyBrick");
                    VaultDoor(stage, -42f);
                    FilingCabinets(stage, -9.2f, -8f, 8);
                    FilingCabinets(stage, 9.2f, -12f, 7);
                    CargoStack(stage, -8f, 0f, -30f, 6);
                    Desk(stage, 8f, 7f, false);
                    DoorFrame(stage, "StrongroomRearGate", 17f, 7f, 4.6f, "WroughtIron");
                    break;
                case 12:
                    Waterfront(stage, 1, false);
                    Shed(stage, "DockEntryShed", -17f, -27f, 14f, 28f);
                    Box(stage, "PierEdgeRail", new Vector3(11f, 0.8f, -18f),
                        new Vector3(0.16f, 0.15f, 72f), WorldMaterial("WoodShutter"));
                    CargoStack(stage, -9f, 0f, -12f, 4);
                    Crane(stage, 17f, -43f, 1);
                    Building(stage, "QuayGatehouse", new Vector3(-9f, 0f, 29f),
                        new Vector3(12f, 8f, 9f), "GreyBrick");
                    break;
                case 13:
                    WaterTower(stage, 10f, -26f);
                    Shed(stage, "WatertowerGoodsShed", -17f, -18f, 15f, 42f);
                    CargoStack(stage, 7f, 0f, -8f, 6);
                    CargoStack(stage, -9f, 0f, -34f, 6);
                    Rails(stage, 8f, -18f, 76f, true);
                    Chimney(stage, -18f, -45f, 19f);
                    Building(stage, "WaterPumpHouse", new Vector3(12f, 0f, 15f),
                        new Vector3(9f, 5f, 10f), "RedBrick");
                    Building(stage, "CargoRearOffice", new Vector3(-5f, 0f, 29f),
                        new Vector3(18f, 7f, 8f), "GreyBrick");
                    break;
                case 14:
                    Shed(stage, "InsideLoadingWarehouse", 0f, -14f, 24f, 64f, true);
                    for (int i = 0; i < 5; i++)
                    {
                        CargoStack(stage, -10f, 0f, 9f - i * 10f, i % 2 == 0 ? 6 : 4);
                        CargoStack(stage, 7.5f, 0f, 6f - i * 10f, i % 2 == 0 ? 4 : 6);
                    }
                    Crane(stage, 17f, 10f, -1);
                    Building(stage, "WarehouseRearYard", new Vector3(0f, 0f, 32f),
                        new Vector3(26f, 8f, 8f), "RedBrick");
                    break;
                case 15:
                    Waterfront(stage, 1, true, true);
                    Crane(stage, -16f, -35f, 1);
                    Shed(stage, "GoldShipmentWarehouse", -18f, -22f, 14f, 42f);
                    CargoStack(stage, -9.5f, 0f, -9f, 6);
                    CargoStack(stage, -9.5f, 0f, -33f, 4);
                    WaterTower(stage, -20f, 16f);
                    Sandbags(stage, -10f, -35f, 3);
                    Building(stage, "BerthRearOffice", new Vector3(-8f, 0f, 29f),
                        new Vector3(14f, 7f, 8f), "GreyBrick");
                    break;
                case 16:
                    Building(stage, "BankOfChinaUnloadingWing", new Vector3(-17f, 0f, -18f),
                        new Vector3(15f, 16f, 42f), "StoneTrim", true);
                    Building(stage, "BankOfChinaTower", new Vector3(-17f, 16f, -24f),
                        new Vector3(8f, 8f, 10f), "AgedPlaster");
                    CargoStack(stage, -9f, 0f, -12f, 6);
                    StreetSide(stage, 1, 12f, 3f, 3, "ShikumenBay_Plaster");
                    Car(stage, 8.5f, 12f, 180f);
                    Building(stage, "UnloadingRearGate", new Vector3(0f, 0f, 29f),
                        new Vector3(23f, 7f, 8f), "GreyBrick");
                    break;
                case 17:
                    StreetSide(stage, -1, 11f, 4f, 3, "ShikumenBay_Red");
                    StreetSide(stage, 1, 12.5f, -2f, 3, "ShikumenBay_Grey");
                    TimberGallery(stage, 9f, -18f, 44f);
                    Balcony(stage, -8f, -17f, 4.5f, 14f);
                    Laundry(stage, -8f);
                    MarketStalls(stage, 8.7f, -13f, 2);
                    Building(stage, "BankSideStreetBend", new Vector3(3f, 0f, -50f),
                        new Vector3(22f, 10f, 9f), "AgedPlaster");
                    StreetBay(stage, "ShikumenBay_Grey", 0f, 28f, 180f, false);
                    break;
                case 18:
                    Box(stage, "OutpostBoundaryWall", new Vector3(-10f, 2.2f, -17f),
                        new Vector3(0.6f, 4.4f, 66f), WorldMaterial("GreyBrick"), true);
                    StreetSide(stage, 1, 11f, 1f, 3, "ShikumenBay_Red");
                    Bunker(stage, "OutpostApproach", -14f, -35f, 8f);
                    Sandbags(stage, -9f, -8f, 3);
                    CargoStack(stage, 7.8f, 0f, -32f, 4);
                    HeadquartersGate(stage, -42f, false);
                    PlaceArchway(kit, stage, 20f);
                    break;
                case 19:
                    Bunker(stage, "OccupiedStreetOutpost", 0f, -48f, 20f);
                    Shed(stage, "OutpostStorehouse", -18f, -18f, 14f, 36f);
                    Building(stage, "OutpostBillets", new Vector3(17f, 0f, -18f),
                        new Vector3(13f, 7f, 42f), "GreyBrick");
                    for (int i = 0; i < 4; i++)
                    {
                        CargoStack(stage, -9.5f, 0f, -4f - i * 10f, 4 + i % 2 * 2);
                        CargoStack(stage, 7.5f, 0f, 2f - i * 11f, 4);
                    }
                    HeadquartersGate(stage, 19f, false);
                    break;
                case 20:
                    Rooftop(stage);
                    Building(stage, "DistantRacecourseClub", new Vector3(0f, -8f, -55f),
                        new Vector3(28f, 20f, 12f), "RedBrick", true);
                    WaterTower(stage, 18f, -25f);
                    Chimney(stage, -23f, -33f, 13f);
                    break;
                case 21:
                    StreetBay(stage, "ShikumenBay_Red", -13f, 2f, 90f);
                    StreetBay(stage, "ShikumenBay_Plaster", 13f, -29f, -90f);
                    Grandstand(stage, -18f, -23f, 34f);
                    Sandbags(stage, 7f, -9f, 3);
                    Rails(stage, 0f, -18f, 78f, false);
                    Box(stage, "RacecourseBoundary", new Vector3(12f, 1.2f, -8f),
                        new Vector3(0.35f, 2.4f, 18f), WorldMaterial("GreyBrick"), true);
                    Building(stage, "RacecourseIntersectionRear", new Vector3(0f, 0f, 29f),
                        new Vector3(24f, 11f, 8f), "AgedPlaster");
                    break;
                case 22:
                    Grandstand(stage, -13f, -15f, 62f);
                    Box(stage, "RaceTrack", new Vector3(25f, -0.08f, -18f),
                        new Vector3(34f, 0.12f, 84f), WorldMaterial("SidewalkSlab"));
                    TrackFence(stage, 11f, -16f, 72f);
                    Grandstand(stage, 43f, -15f, 65f);
                    Building(stage, "RacecourseScoreboard", new Vector3(14f, 0f, -49f),
                        new Vector3(10f, 7f, 4f), "WoodShutter");
                    Building(stage, "StandRearEntrance", new Vector3(-4f, 0f, 30f),
                        new Vector3(18f, 8f, 8f), "RedBrick");
                    break;
                case 23:
                    Building(stage, "RacecourseClubhouse", new Vector3(0f, 0f, -50f),
                        new Vector3(28f, 14f, 12f), "RedBrick", true);
                    BankPortico(stage, -41f);
                    GardenBed(stage, -9f, -15f, 4f, 24f);
                    GardenBed(stage, 9f, -15f, 4f, 24f);
                    TrackFence(stage, -14f, -18f, 56f);
                    Grandstand(stage, 24f, -14f, 44f);
                    HeadquartersGate(stage, 19f, false);
                    break;
                case 24:
                    Shed(stage, "StreetTextileMill", -17f, -20f, 14f, 48f);
                    StreetSide(stage, 1, 12f, 4f, 3, "ShikumenBay_Red");
                    Chimney(stage, -18f, -42f, 24f);
                    Rails(stage, 0f, -18f, 80f, true);
                    Tram(stage, 8.6f, -11f, 0f, true);
                    Building(stage, "FactoryStreetRear", new Vector3(0f, 0f, 29f),
                        new Vector3(23f, 7f, 8f), "GreyBrick");
                    break;
                case 25:
                    Building(stage, "BasePerimeterBarracks", new Vector3(-15f, 0f, -20f),
                        new Vector3(12f, 10f, 52f), "RedBrick");
                    Box(stage, "BaseHighBoundary", new Vector3(12f, 2.6f, -18f),
                        new Vector3(0.6f, 5.2f, 70f), WorldMaterial("GreyBrick"), true);
                    Balcony(stage, -7.8f, -20f, 4.5f, 16f);
                    HeadquartersGate(stage, -42f, true);
                    CargoStack(stage, 7.6f, 0f, -10f, 6);
                    WaterTower(stage, 18f, -28f);
                    Building(stage, "BaseWallRearStore", new Vector3(0f, 0f, 30f),
                        new Vector3(24f, 6f, 8f), "RedBrick");
                    break;
                case 26:
                    Shed(stage, "DetentionWorkshop", -17f, -17f, 15f, 40f);
                    Building(stage, "DetentionBarracks", new Vector3(17f, 0f, -15f),
                        new Vector3(14f, 6f, 44f), "AgedPlaster");
                    FencePanel(stage, 9f, -20f, 30f, 2.8f);
                    Sandbags(stage, -9f, -30f, 3);
                    CargoStack(stage, 7f, 0f, 8f, 4);
                    HeadquartersGate(stage, -43f, false);
                    Building(stage, "DetentionRearOffice", new Vector3(0f, 0f, 28f),
                        new Vector3(24f, 8f, 8f), "GreyBrick");
                    break;
                case 27:
                    Shed(stage, "LoadingBayDepot", 0f, -58f, 24f, 24f);
                    Shed(stage, "RepairDepotEast", 19f, -20f, 14f, 48f, true);
                    Rails(stage, 8f, -18f, 80f, true);
                    Crane(stage, -17f, -20f, 1);
                    CargoStack(stage, -9f, 0f, -8f, 6);
                    CargoStack(stage, -9f, 0f, -33f, 6);
                    Tram(stage, 9f, 4f, 0f, true);
                    HeadquartersGate(stage, 19f, false);
                    break;
                case 28:
                    StreetSide(stage, -1, 11f, 4f, 3, "ShikumenBay_Grey");
                    StreetBay(stage, "ShikumenBay_Red", 11f, -3f, -90f);
                    Church(Group(stage, "ChurchBeyondAlley", new Vector3(7f, 0f, -18f)));
                    MarketStalls(stage, 8.5f, -24f, 2);
                    Laundry(stage, -4f);
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 28f, 180f, false);
                    break;
                case 29:
                    Building(stage, "ChurchLongSideWall", new Vector3(-17f, 0f, -16f),
                        new Vector3(14f, 13f, 48f), "RedBrick", true);
                    Building(stage, "SideEntryBellTower", new Vector3(-13f, 0f, -36f),
                        new Vector3(7f, 24f, 7f), "RedBrick");
                    DoorFrame(stage, "ChurchSidePorch", -41f, 8f, 7f, "StoneTrim");
                    GardenBed(stage, 10f, -15f, 4f, 35f);
                    FencePanel(stage, 13f, -18f, 62f, 2f);
                    Stairs(stage, -8f, -26f, 3f, 8);
                    StreetBay(stage, "ShikumenBay_Grey", 0f, 29f, 180f, false);
                    break;
                case 30:
                    ChurchInterior(stage);
                    break;
                case 31:
                    Church(stage);
                    Box(stage, "ChurchSquarePaving", new Vector3(0f, -0.1f, -18f),
                        new Vector3(40f, 0.19f, 62f), WorldMaterial("SidewalkSlab"));
                    Sandbags(stage, -10f, -30f, 3);
                    Sandbags(stage, 7.5f, -30f, 3);
                    Car(stage, 10f, 8f, -30f);
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 29f, 180f, false);
                    break;
                case 32:
                    Waterfront(stage, 1, true, true);
                    Building(stage, "SuzhouQuayStores", new Vector3(-19f, 0f, -16f),
                        new Vector3(16f, 10f, 50f), "GreyBrick");
                    TimberGallery(stage, -9f, -17f, 50f);
                    Bridge(Group(stage, "BridgeSeenDownstream", new Vector3(0f, 0f, -48f)));
                    CargoStack(stage, -10f, 0f, -20f, 6);
                    StreetBay(stage, "ShikumenBay_Plaster", -4f, 30f, 180f, false);
                    break;
                case 33:
                    Bridge(Group(stage, "BridgeApproach", new Vector3(0f, 0f, -32f)));
                    Sandbags(stage, -10f, -24f, 4);
                    Sandbags(stage, 7f, -24f, 4);
                    Building(stage, "BridgeTollHouse", new Vector3(-15f, 0f, -8f),
                        new Vector3(10f, 6f, 16f), "StoneTrim");
                    PlaceNode(kit, "Landmark_ClockTower", stage, new Vector3(22f, 0f, -30f), 0f);
                    Rails(stage, 0f, -10f, 64f, false);
                    StreetBay(stage, "ShikumenBay_Red", 0f, 30f, 180f, false);
                    break;
                case 34:
                    Bridge(stage);
                    for (int z = 8; z >= -40; z -= 8)
                    {
                        Box(stage, "OverheadBridgePortal", new Vector3(0f, 6.4f, z),
                            new Vector3(13f, 0.28f, 0.3f), WorldMaterial("WroughtIron"));
                        foreach (int side in new[] { -1, 1 })
                            Box(stage, "HighTrussUpright", new Vector3(side * 6.2f, 3.2f, z),
                                new Vector3(0.3f, 6.4f, 0.3f), WorldMaterial("WroughtIron"), true);
                    }
                    Building(stage, "BridgeFarEnd", new Vector3(0f, 0f, -55f),
                        new Vector3(24f, 12f, 9f), "AgedPlaster", true);
                    Building(stage, "BridgeRearSkyline", new Vector3(0f, 0f, 38f),
                        new Vector3(24f, 11f, 9f), "RedBrick");
                    break;
                case 35:
                    Bunker(stage, "BridgeheadFortification", 0f, -49f, 23f);
                    Bunker(stage, "BridgeheadFlankingBunker", -16f, -22f, 9f);
                    Sandbags(stage, 7.5f, -13f, 3);
                    Building(stage, "BridgeheadOffice", new Vector3(18f, 0f, -20f),
                        new Vector3(12f, 14f, 32f), "AgedPlaster", true);
                    Bridge(Group(stage, "BridgeBehindPlayer", new Vector3(0f, 0f, 54f)));
                    Rails(stage, 0f, -18f, 80f, false);
                    break;
                case 36:
                    HeadquartersGate(stage, -42f, false);
                    Building(stage, "ConsularEntryOffice", new Vector3(-18f, 0f, -17f),
                        new Vector3(15f, 11f, 44f), "AgedPlaster", true);
                    FencePanel(stage, 11f, -16f, 62f, 2.5f);
                    GardenBed(stage, 15f, -18f, 5f, 35f);
                    Car(stage, -8f, 9f, 5f);
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 29f, 180f, false);
                    break;
                case 37:
                    Pavilion(stage, -10f, -12f, 6f);
                    Pavilion(stage, 11f, -33f, 5f);
                    Pool(stage, 9f, -9f, 4f, 14f);
                    GardenBed(stage, -10f, -30f, 4f, 18f);
                    Colonnade(stage, 16f, -14f, 56f);
                    Building(stage, "EmbassyGardenWall", new Vector3(0f, 0f, -50f),
                        new Vector3(28f, 8f, 8f), "AgedPlaster", true);
                    HeadquartersGate(stage, 19f, false);
                    break;
                case 38:
                    Building(stage, "GreyEmbassyBlock", new Vector3(-16f, 0f, -17f),
                        new Vector3(13f, 17f, 46f), "GreyBrick", true);
                    Balcony(stage, -8f, -21f, 4.5f, 16f);
                    StreetSide(stage, 1, 12f, 4f, 3, "ShikumenBay_Plaster");
                    Car(stage, 8f, -31f, 25f);
                    Box(stage, "GreyBuildingCrossStreet", new Vector3(0f, -0.1f, -13f),
                        new Vector3(45f, 0.18f, 12f), WorldMaterial("WetCobbleRoad"));
                    StreetBay(stage, "ShikumenBay_Red", 0f, 29f, 180f, false);
                    break;
                case 39:
                    HeadquartersGate(stage, -41f, true);
                    Building(stage, "EmbassyMainBuilding", new Vector3(0f, 0f, -56f),
                        new Vector3(28f, 16f, 14f), "AgedPlaster", true);
                    Colonnade(stage, -12f, -14f, 54f);
                    Colonnade(stage, 12f, -14f, 54f);
                    Sandbags(stage, -10f, -32f, 3);
                    Sandbags(stage, 7f, -32f, 3);
                    Car(stage, 10f, 13f, 90f);
                    StreetBay(stage, "ShikumenBay_Plaster", -2f, 30f, 180f, false);
                    break;
                case 40:
                    StreetSide(stage, -1, 11f, 2f, 3, "ShikumenBay_Grey");
                    StreetSide(stage, 1, 12.5f, -3f, 3, "ShikumenBay_Red");
                    MarketStalls(stage, 9f, -19f, 3);
                    Laundry(stage, 0f);
                    StreetBay(stage, "ShikumenBay_Grey", 0f, -50f, 0f, false);
                    PlaceArchway(kit, stage, 20f);
                    break;
                case 41:
                    StreetBay(stage, "ShikumenBay_Grey", -12f, 0f, 90f);
                    StreetBay(stage, "ShikumenBay_Grey", 12f, -10f, -90f);
                    DoorFrame(stage, "ResidentialSmallGate", -42f, 5f, 4.6f, "GreyBrick");
                    Box(stage, "CourtyardFrontWall", new Vector3(-10f, 2.3f, -42f),
                        new Vector3(13f, 4.6f, 0.5f), WorldMaterial("GreyBrick"), true);
                    Box(stage, "CourtyardFrontWall", new Vector3(10f, 2.3f, -42f),
                        new Vector3(13f, 4.6f, 0.5f), WorldMaterial("GreyBrick"), true);
                    GardenBed(stage, 9f, 7f, 3f, 8f);
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 27f, 180f, false);
                    break;
                case 42:
                    CourtyardBoundary(stage, "TrainingCourt", "GreyBrick", 13f);
                    Pavilion(stage, -10f, -12f, 5f);
                    Colonnade(stage, 10f, -18f, 58f);
                    GardenBed(stage, -9f, -31f, 3f, 12f);
                    PracticeRacks(stage, 8f, -29f, 3);
                    PlaceArchway(kit, stage, 19f);
                    break;
                case 43:
                    CourtyardBoundary(stage, "ShintoLeaguePracticeCourt", "AgedPlaster", 15f);
                    Box(stage, "PracticeTimberFloor", new Vector3(0f, -0.028f, -18f),
                        new Vector3(19f, 0.07f, 56f), WorldMaterial("InteriorWood"));
                    Building(stage, "TrainingHall", new Vector3(0f, 0f, -50f),
                        new Vector3(24f, 7f, 10f), "GreyBrick");
                    PracticeRacks(stage, -9f, -10f, 4);
                    PracticeRacks(stage, 9f, -30f, 4);
                    Pavilion(stage, 11f, 9f, 5f);
                    break;
                case 44:
                    Building(stage, "OfficersClubFacade", new Vector3(0f, 0f, -50f),
                        new Vector3(28f, 13f, 14f), "AgedPlaster", true);
                    BankPortico(stage, -41f);
                    Car(stage, 9f, -9f, -15f);
                    GardenBed(stage, -9f, -18f, 4f, 28f);
                    Building(stage, "ClubWestWing", new Vector3(-17f,0f,-12f),new Vector3(12f,9f,52f),"AgedPlaster");
                    FencePanel(stage, 13f, -18f, 55f, 2f);
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 29f, 180f, false);
                    break;
                case 45:
                    Pool(stage, -9f, -17f, 5f, 26f);
                    Pavilion(stage, 11f, -27f, 6f);
                    GardenBed(stage, 9f, -6f, 4f, 14f);
                    Colonnade(stage, -15f, -18f, 62f);
                    Building(stage, "ClubGardenBathWing", new Vector3(18f, 0f, -15f),
                        new Vector3(10f, 7f, 48f), "AgedPlaster", true);
                    Building(stage, "ClubGardenTerrace", new Vector3(0f, 0f, -51f),
                        new Vector3(26f, 10f, 10f), "AgedPlaster", true);
                    HeadquartersGate(stage, 20f, false);
                    break;
                case 46:
                    LaboratoryBath(stage);
                    break;
                case 47:
                    Building(stage, "ClubRearLaboratory", new Vector3(0f, 0f, -50f),
                        new Vector3(28f, 11f, 12f), "GreyBrick", true);
                    Colonnade(stage, -12f, -18f, 60f);
                    Shed(stage, "ClubServiceYard", 20f, -18f, 14f, 44f);
                    CargoStack(stage, 8f, 0f, -8f, 4);
                    CargoStack(stage, 8f, 0f, -33f, 6);
                    Pool(stage, -9f, 8f, 4f, 7f);
                    HeadquartersGate(stage, 20f, true);
                    break;
                case 48:
                    StreetSide(stage, -1, 12f, 4f, 3, "ShikumenBay_Red");
                    StreetSide(stage, 1, 13f, -2f, 3, "ShikumenBay_Plaster");
                    Tram(stage, -8.5f, -25f, 0f, true);
                    Rails(stage, 0f, -18f, 80f, false);
                    Car(stage, 8f, 9f, 175f);
                    PlaceArchway(kit, stage, -43f);
                    Building(stage, "PursuitStartRear", new Vector3(0f, 0f, 30f),
                        new Vector3(24f, 9f, 8f), "RedBrick");
                    break;
                case 49:
                    StreetBay(stage, "ShikumenBay_Red", -12f, -30f, 90f);
                    Building(stage, "LoadingStreetOffice", new Vector3(16f, 0f, -18f),
                        new Vector3(12f, 12f, 44f), "GreyBrick");
                    Shed(stage, "VehicleBoardingShed", -19f, 1f, 14f, 20f);
                    CargoStack(stage, -9f, 0f, -15f, 4);
                    Box(stage, "BoardingJunction", new Vector3(0f, -0.1f, -24f),
                        new Vector3(48f, 0.18f, 12f), WorldMaterial("WetCobbleRoad"));
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 29f, 180f, false);
                    break;
                case 50:
                    StreetSide(stage, -1, 12f, 6f, 4, "ShikumenBay_Plaster");
                    StreetSide(stage, 1, 14f, -1f, 4, "ShikumenBay_Red");
                    Rails(stage, -2f, -18f, 84f, false);
                    Tram(stage, 9f, -18f, 0f);
                    Balcony(stage, -9f, -22f, 4.5f, 12f);
                    Building(stage, "ChaseRoadRear", new Vector3(0f, 0f, 35f),
                        new Vector3(24f, 12f, 8f), "GreyBrick");
                    break;
                case 51:
                    Building(stage, "JunctionCornerBank", new Vector3(-18f, 0f, -30f),
                        new Vector3(16f, 17f, 16f), "StoneTrim", true);
                    Building(stage, "JunctionCornerHotel", new Vector3(18f, 0f, -30f),
                        new Vector3(16f, 15f, 16f), "RedBrick", true);
                    StreetBay(stage, "ShikumenBay_Plaster", -12f, 6f, 90f);
                    StreetBay(stage, "ShikumenBay_Grey", 12f, 6f, -90f);
                    Box(stage, "WideTrafficIntersection", new Vector3(0f, -0.1f, -14f),
                        new Vector3(60f, 0.18f, 16f), WorldMaterial("WetCobbleRoad"));
                    Rails(Group(stage, "JunctionCrossRails", new Vector3(0f, 0f, -14f), 90f), 0f, 0f, 60f, false);
                    Building(stage, "JunctionFarBlock", new Vector3(0f, 0f, -55f),
                        new Vector3(24f, 11f, 8f), "GreyBrick");
                    StreetBay(stage, "ShikumenBay_Red", 0f, 31f, 180f, false);
                    break;
                case 52:
                    StreetSide(stage, -1, 11f, 3f, 3, "ShikumenBay_Grey");
                    StreetSide(stage, 1, 12f, -3f, 3, "ShikumenBay_Plaster");
                    MarketStalls(stage, -8f, -20f, 3);
                    PlaceArchway(kit, stage, -43f);
                    Car(stage, 8.5f, 10f, 15f);
                    StreetBay(stage, "ShikumenBay_Red", 0f, 28f, 180f, false);
                    break;
                case 53:
                    Bunker(stage, "TownStreetMachineGunPost", -16f, -24f, 9f);
                    Sandbags(stage, 7f, -11f, 4);
                    StreetBay(stage, "ShikumenBay_Red", 13f, -29f, -90f);
                    StreetBay(stage, "ShikumenBay_Grey", -12f, 7f, 90f);
                    Tram(stage, 9f, 3f, 0f, true);
                    Box(stage, "TownJunctionRoad", new Vector3(0f, -0.1f, -14f),
                        new Vector3(48f, 0.18f, 12f), WorldMaterial("WetCobbleRoad"));
                    Building(stage, "TownBarracks", new Vector3(0f, 0f, -50f),
                        new Vector3(24f, 8f, 10f), "GreyBrick");
                    PlaceArchway(kit, stage, 20f);
                    break;
                case 54:
                    StreetSide(stage, -1, 10.5f, 1f, 3, "ShikumenBay_Grey");
                    StreetSide(stage, 1, 10.8f, -6f, 3, "ShikumenBay_Red");
                    Balcony(stage, -7.8f, -15f, 4.5f, 10f);
                    Laundry(stage, -3f);
                    CargoStack(stage, 7.5f, 0f, -33f, 4);
                    DoorFrame(stage, "RearAlleyGate", -42f, 6f, 4.8f, "GreyBrick");
                    StreetBay(stage, "ShikumenBay_Plaster", 0f, 27f, 180f, false);
                    break;
                case 55:
                    CourtyardBoundary(stage, "NinjaGarrisonCourt", "GreyBrick", 15f);
                    Building(stage, "TownGarrisonHall", new Vector3(0f, 0f, -50f),
                        new Vector3(24f, 10f, 10f), "GreyBrick");
                    Pavilion(stage, -11f, -22f, 6f);
                    Sandbags(stage, 7f, -9f, 3);
                    Balcony(stage, 11f, -25f, 4.5f, 20f);
                    PlaceArchway(kit, stage, 20f);
                    break;
                case 56:
                    Pool(stage, -10f, -17f, 6f, 35f);
                    Colonnade(stage, 12f, -16f, 64f);
                    Building(stage, "HeadquartersPoolWing", new Vector3(-21f, 0f, -20f),
                        new Vector3(12f, 13f, 46f), "StoneTrim", true);
                    HeadquartersGate(stage, 20f, true);
                    Building(stage, "HeadquartersInnerFacade", new Vector3(0f, 0f, -52f),
                        new Vector3(28f, 16f, 12f), "StoneTrim", true);
                    break;
                case 57:
                    Building(stage, "HighTerraceWestWing", new Vector3(-18f, 0f, -18f),
                        new Vector3(14f, 17f, 48f), "StoneTrim", true);
                    Building(stage, "HighTerraceEastWing", new Vector3(18f, 0f, -22f),
                        new Vector3(14f, 14f, 40f), "AgedPlaster", true);
                    Stairs(stage, -9f, -21f, 4f, 18);
                    Stairs(stage, 9f, -30f, 4f, 12);
                    Balcony(stage, -9f, -29f, 4.5f, 26f);
                    Balcony(stage, 9f, -25f, 4.5f, 28f);
                    Box(stage, "HeadquartersUpperTerrace", new Vector3(0f, 4.5f, -43f),
                        new Vector3(28f, 0.4f, 7f), WorldMaterial("StoneTrim"), true);
                    HeadquartersGate(stage, 20f, false);
                    break;
                case 58:
                    Colonnade(stage, -9f, -16f, 68f);
                    Colonnade(stage, 9f, -16f, 68f);
                    Bunker(stage, "GalleryDefense", 0f, -49f, 22f);
                    Sandbags(stage, -9f, -29f, 3);
                    Sandbags(stage, 7f, -9f, 3);
                    DoorFrame(stage, "GalleryRearArch", 20f, 12f, 5f, "StoneTrim");
                    Box(stage, "GalleryOverheadLink", new Vector3(0f, 6f, -39f),
                        new Vector3(22f, 0.5f, 5f), WorldMaterial("StoneTrim"));
                    break;
                case 59:
                    Building(stage, "JapaneseHeadquarters", new Vector3(0f, 0f, -54f),
                        new Vector3(30f, 18f, 14f), "StoneTrim", true);
                    Bunker(stage, "HeadquartersWestBunker", -17f, -27f, 11f);
                    Bunker(stage, "HeadquartersEastBunker", 17f, -27f, 11f);
                    Box(stage, "TankSquarePaving", new Vector3(0f, -0.1f, -20f),
                        new Vector3(46f, 0.18f, 68f), WorldMaterial("SidewalkSlab"));
                    Sandbags(stage, -10f, -8f, 3);
                    Sandbags(stage, 7.5f, -8f, 3);
                    Building(stage, "HeadquartersWestServiceWing", new Vector3(-20f, 0f, -3f),
                        new Vector3(10f, 7f, 16f), "GreyBrick");
                    HeadquartersGate(stage, 20f, true);
                    break;
                case 60:
                    HeadquartersGate(stage, -42f, true);
                    ResidenceHall(stage, "ResidenceBeyondGate", -60f);
                    CourtyardBoundary(stage, "ResidenceApproach", "GreyBrick", 17f);
                    GardenBed(stage, -10f, -17f, 4f, 30f);
                    GardenBed(stage, 10f, -17f, 4f, 30f);
                    Car(stage, 9f, 11f, 90f);
                    break;
                case 61:
                    CourtyardBoundary(stage, "ResidenceForecourt", "AgedPlaster", 15f);
                    Pavilion(stage, -10f, -22f, 6f);
                    Pavilion(stage, 10f, 4f, 5f);
                    Pool(stage, 10f, -26f, 4f, 14f);
                    ResidenceHall(stage, "ForecourtReceptionHall", -51f);
                    GardenBed(stage, -9f, 5f, 4f, 10f);
                    HeadquartersGate(stage, 20f, false);
                    break;
                case 62:
                    Colonnade(stage, -8.5f, -16f, 68f);
                    Building(stage, "ResidenceCorridorWing", new Vector3(-16f, 0f, -18f),
                        new Vector3(10f, 8f, 60f), "AgedPlaster");
                    Pool(stage, 11f, -16f, 6f, 35f);
                    Pavilion(stage, 13f, -40f, 6f);
                    GardenBed(stage, 11f, 10f, 5f, 8f);
                    DoorFrame(stage, "InnerCourtEntrance", -42f, 10f, 6f, "WoodShutter");
                    DoorFrame(stage, "RearCorridorEntrance", 20f, 10f, 6f, "WoodShutter");
                    break;
                case 63:
                    ResidenceHall(stage, "HasegawaPrivateResidence", -51f);
                    CourtyardBoundary(stage, "FinalInnerCourt", "GreyBrick", 16f);
                    Colonnade(stage, -12f, -14f, 55f);
                    Colonnade(stage, 12f, -14f, 55f);
                    GardenBed(stage, -9f, -12f, 3f, 24f);
                    GardenBed(stage, 9f, -12f, 3f, 24f);
                    Box(stage, "InnerCourtSteps", new Vector3(0f, 0.24f, -40f),
                        new Vector3(13f, 0.48f, 4f), WorldMaterial("StoneTrim"));
                    DoorFrame(stage, "FinalCourtRearGate", 20f, 10f, 5f, "WoodShutter");
                    break;
                default:
                    throw new InvalidOperationException("Missing authored station: " + index + "/" + beat);
            }
        }

        private static void BankPortico(Transform stage, float z)
        {
            var stone = WorldMaterial("StoneTrim");
            foreach (float x in new[] { -9f, -6f, 6f, 9f })
            {
                Box(stage, "BankColumnBase", new Vector3(x, 0.35f, z), new Vector3(1.5f, 0.7f, 1.5f), stone, true);
                Box(stage, "BankColumn", new Vector3(x, 4.4f, z), new Vector3(0.85f, 8.2f, 0.85f), stone, true);
                Box(stage, "BankColumnCapital", new Vector3(x, 8.5f, z), new Vector3(1.55f, 0.45f, 1.55f), stone);
            }
            Box(stage, "BankEntablature", new Vector3(0f, 9f, z), new Vector3(22f, 0.8f, 2f), stone, true);
            for (int step = 0; step < 4; step++)
                Box(stage, "BankEntryStep", new Vector3(0f, 0.08f + step * 0.12f, z - step * 0.6f),
                    new Vector3(21f, 0.16f + step * 0.24f, 0.6f), stone);
        }

        private static void BankCheckerFloor(Transform stage)
        {
            var pale = WorldMaterial("BankFloorPale");
            var dark = WorldMaterial("BankFloorDark");
            for (int x = 0; x < 12; x++)
                for (int z = 0; z < 33; z++)
                    Box(stage, "CheckerStoneTile", new Vector3(-11f + x * 2f, 0.003f, 18f - z * 2f),
                        new Vector3(1.99f, 0.006f, 1.99f), (x + z) % 2 == 0 ? pale : dark);
        }

        private static void ArchRib(Transform parent, Vector3 center, float radius, Material material)
        {
            for (int segment = 0; segment < 12; segment++)
            {
                float a = segment * Mathf.PI / 12f;
                float b = (segment + 1) * Mathf.PI / 12f;
                Beam(parent, "ArchVoussoir",
                    center + new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f),
                    center + new Vector3(Mathf.Cos(b) * radius, Mathf.Sin(b) * radius, 0f), 0.2f, material);
            }
        }

        private static void ArchWindow(Transform parent, Vector3 position, float radius, float spring, Material frame)
        {
            var root = Group(parent, "ArchedStoneOpening", position);
            Box(root, "ArchWindowLower", Vector3.up * (spring * 0.5f),
                new Vector3(radius * 2f, spring, 0.1f), WorldMaterial("WindowGlass"));
            Round(root, "ArchWindowCrown", Vector3.up * spring,
                new Vector3(radius * 2f, radius * 2f, 0.08f), WorldMaterial("WindowGlass"));
            ArchRib(root, Vector3.up * spring, radius, frame);
            foreach (int side in new[] { -1, 1 })
                Box(root, "ArchJamb", new Vector3(side * radius, spring * 0.5f, 0.08f),
                    new Vector3(0.2f, spring, 0.25f), frame);
            Box(root, "ArchedWindowMullion", new Vector3(0f, (spring + radius) * 0.5f, 0.1f),
                new Vector3(0.075f, spring + radius, 0.1f), frame);
        }

        private static void BankDome(Transform parent, Vector3 position)
        {
            var root = Group(parent, "HSBCCornerDome", position);
            var roof = WorldMaterial("CeramicRoof");
            var stone = WorldMaterial("StoneTrim");
            Round(root, "DomeCap", Vector3.up * 1.5f, new Vector3(9f, 6f, 9f), roof);
            Box(root, "DomeDrum", Vector3.up * 0.25f, new Vector3(9.1f, 2.5f, 9.1f), stone);
            Box(root, "DomeDrumCornice", Vector3.up * 1.5f, new Vector3(9.7f, 0.22f, 9.7f), stone);
            for (int rib = 0; rib < 12; rib++)
            {
                float yaw = rib * Mathf.PI / 6f;
                for (int segment = 0; segment < 5; segment++)
                {
                    float a = segment * Mathf.PI / 10f;
                    float b = (segment + 1) * Mathf.PI / 10f;
                    Beam(root, "DomeRib",
                        new Vector3(Mathf.Cos(yaw) * Mathf.Cos(a) * 4.55f, 1.5f + Mathf.Sin(a) * 3.05f,
                            Mathf.Sin(yaw) * Mathf.Cos(a) * 4.55f),
                        new Vector3(Mathf.Cos(yaw) * Mathf.Cos(b) * 4.55f, 1.5f + Mathf.Sin(b) * 3.05f,
                            Mathf.Sin(yaw) * Mathf.Cos(b) * 4.55f), 0.08f, stone);
                }
            }
        }

        private static void TimberGallery(Transform parent, float x, float z, float length)
        {
            var wood = WorldMaterial("WoodShutter");
            float outer = x - Mathf.Sign(x) * 1.4f;
            for (int floor = 1; floor <= 2; floor++)
            {
                float y = floor * 3.2f;
                Box(parent, "TimberVerandaFloor", new Vector3(x, y, z), new Vector3(3f, 0.22f, length), wood);
                Box(parent, "TimberVerandaRail", new Vector3(outer, y + 0.9f, z),
                    new Vector3(0.12f, 0.12f, length), wood);
                for (float p = -length * 0.5f; p <= length * 0.5f; p += 2.2f)
                {
                    Box(parent, "VerandaTimberPost", new Vector3(outer, y - 1.6f, z + p),
                        new Vector3(0.2f, 3.2f, 0.2f), wood);
                    Box(parent, "VerandaBaluster", new Vector3(outer, y + 0.45f, z + p),
                        new Vector3(0.08f, 0.9f, 0.08f), wood);
                }
            }
            Box(parent, "TimberVerandaEaves", new Vector3(x, 9.5f, z),
                new Vector3(3.8f, 0.18f, length + 0.8f), WorldMaterial("CeramicRoof"));
        }

        private static void StreetSide(Transform stage, int side, float distance, float firstZ, int bays, string type)
        {
            for (int i = 0; i < bays; i++)
                StreetBay(stage, type, side * distance, firstZ - i * 15f, -side * 90f);
        }

        private static void Laundry(Transform stage, float z)
        {
            Beam(stage, "LaundryLine", new Vector3(-9f, 6.8f, z), new Vector3(9f, 6.8f, z),
                0.025f, WorldMaterial("WroughtIron"));
            var cloth = WorldTint("LaundryLinen", "BurlapSack", new Color(0.78f, 0.76f, 0.65f));
            foreach (float x in new[] { -6f, -4.5f, 4.8f, 6.3f })
                Box(stage, "HangingLinen", new Vector3(x, 6.25f, z),
                    new Vector3(0.9f, 1.05f, 0.025f), cloth);
        }

        private static void MarketStalls(Transform stage, float x, float z, int count)
        {
            var wood = WorldMaterial("ClutterWood");
            for (int i = 0; i < count; i++)
            {
                var stall = Group(stage, "StreetVendorStall", new Vector3(x, 0f, z - i * 4.5f));
                Box(stall, "VendorCounter", new Vector3(0f, 0.6f, 0f), new Vector3(1.6f, 1.2f, 3f), wood, true);
                Box(stall, "CanvasCanopy", new Vector3(0f, 2.5f, 0f),
                    new Vector3(2.1f, 0.1f, 3.5f), WorldMaterial("BurlapSack"));
                foreach (int side in new[] { -1, 1 })
                    Box(stall, "CanopyPost", new Vector3(0.7f, 1.25f, side * 1.4f),
                        new Vector3(0.08f, 2.5f, 0.08f), wood);
                PlaceNode(LoadModel(ModelsFolder + "/props/street-clutter.glb"), "SmallCrate", stall,
                    new Vector3(0f, 1.2f, 0.4f), 0f);
            }
        }

        private static void Balcony(Transform stage, float x, float z, float height, float length)
        {
            var stone = WorldMaterial("StoneTrim");
            var iron = WorldMaterial("WroughtIron");
            Box(stage, "SideBalconyDeck", new Vector3(x, height, z), new Vector3(3.5f, 0.25f, length), stone, true);
            float edge = x - Mathf.Sign(x) * 1.65f;
            Box(stage, "BalconyTopRail", new Vector3(edge, height + 1f, z), new Vector3(0.08f, 0.08f, length), iron);
            for (float p = -length * 0.5f; p <= length * 0.5f; p += 1.5f)
                Box(stage, "BalconyBaluster", new Vector3(edge, height + 0.5f, z + p),
                    new Vector3(0.06f, 1f, 0.06f), iron);
            for (float p = -length * 0.5f + 1f; p < length * 0.5f; p += 4f)
                Beam(stage, "BalconyCorbel", new Vector3(x + Mathf.Sign(x), height - 1.2f, z + p),
                    new Vector3(edge, height - 0.15f, z + p), 0.18f, stone);
        }

        private static void Stairs(Transform stage, float x, float z, float width, int steps)
        {
            for (int i = 0; i < steps; i++)
                Box(stage, "SideStair", new Vector3(x, (i + 1) * 0.125f, z - i * 0.5f),
                    new Vector3(width, (i + 1) * 0.25f, 0.51f), WorldMaterial("StoneTrim"), true);
            Beam(stage, "StairHandrail", new Vector3(x + width * 0.5f, 1.1f, z),
                new Vector3(x + width * 0.5f, steps * 0.25f + 1.1f, z - (steps - 1) * 0.5f),
                0.09f, WorldMaterial("WroughtIron"));
        }

        private static void DoorFrame(Transform stage, string name, float z, float width, float height, string material)
        {
            var root = Group(stage, name, new Vector3(0f, 0f, z));
            var frame = WorldMaterial(material);
            foreach (int side in new[] { -1, 1 })
            {
                Box(root, "DoorPier", new Vector3(side * (width * 0.5f + 0.45f), height * 0.5f, 0f),
                    new Vector3(0.9f, height, 0.8f), frame, true);
                Box(root, "OpenDoorLeaf", new Vector3(side * width * 0.5f, height * 0.45f, -1.2f),
                    new Vector3(0.16f, height * 0.9f, 2.4f), WorldMaterial("WoodShutter"), true);
            }
            Box(root, "DoorLintel", new Vector3(0f, height, 0f), new Vector3(width + 1.8f, 0.7f, 1f), frame, true);
        }

        private static void InteriorShell(Transform stage, string name, float halfWidth, float height, string wall,
            bool barrelVault = false)
        {
            var room = Group(stage, name, Vector3.zero);
            var stone = WorldMaterial("StoneTrim");
            foreach (int side in new[] { -1, 1 })
            {
                Box(room, "RoomSideWall", new Vector3(side * halfWidth, height * 0.5f, -14f),
                    new Vector3(0.4f, height, 66f), WorldMaterial(wall), true);
                Box(room, "RoomWainscot", new Vector3(side * (halfWidth - 0.24f), 0.75f, -14f),
                    new Vector3(0.1f, 1.5f, 66f), stone);
                for (float z = 10f; z >= -40f; z -= 10f)
                {
                    Box(room, "ClerestoryWindow", new Vector3(side * (halfWidth - 0.24f), height * 0.70f, z),
                        new Vector3(0.04f, height * 0.32f, 3.5f), WorldMaterial("WindowGlass"));
                    Box(room, "WindowMullion", new Vector3(side * (halfWidth - 0.28f), height * 0.70f, z),
                        new Vector3(0.06f, height * 0.34f, 0.08f), stone);
                }
                Box(room, "CeilingSideCoffer", new Vector3(side * (halfWidth * 0.5f + 1.5f), height, -14f),
                    new Vector3(halfWidth - 3f, 0.25f, 66f), WorldMaterial("AgedPlaster"));
            }
            if (barrelVault)
            {
                for (int segment = 0; segment < 12; segment++)
                {
                    float a = segment * Mathf.PI / 12f;
                    float b = (segment + 1) * Mathf.PI / 12f;
                    Vector3 left = new Vector3(Mathf.Cos(a) * 3f, height + Mathf.Sin(a) * 3f, -14f);
                    Vector3 right = new Vector3(Mathf.Cos(b) * 3f, height + Mathf.Sin(b) * 3f, -14f);
                    var panel = Box(room, "BarrelVaultGlazing", (left + right) * 0.5f,
                        new Vector3(Vector3.Distance(left, right) + 0.03f, 0.08f, 66f), WorldMaterial("WindowGlass"));
                    panel.transform.localRotation = Quaternion.Euler(0f, 0f,
                        Mathf.Atan2(right.y - left.y, right.x - left.x) * Mathf.Rad2Deg);
                    for (float z = 18f; z >= -46f; z -= 8f)
                        Beam(room, "BarrelVaultRib", new Vector3(left.x, left.y, z),
                            new Vector3(right.x, right.y, z), 0.1f, WorldMaterial("WroughtIron"));
                }
            }
            else
                Box(room, "DaylightRoofGlazing", new Vector3(0f, height + 0.2f, -14f),
                    new Vector3(6f, 0.08f, 66f), WorldMaterial("WindowGlass"));
            for (float z = 16f; z >= -44f; z -= 8f)
                Box(room, "CeilingCofferBeam", new Vector3(0f, height - 0.2f, z),
                    new Vector3(halfWidth * 2f, 0.45f, 0.32f), stone);
            Box(room, "RoomFarWall", new Vector3(0f, height * 0.5f, -47f),
                new Vector3(halfWidth * 2f, height, 0.5f), WorldMaterial(wall), true);
            Box(room, "RoomRearWall", new Vector3(0f, height * 0.5f, 19f),
                new Vector3(halfWidth * 2f, height, 0.5f), WorldMaterial(wall), true);
        }

        private static void InteriorColumns(Transform stage, float x, float height, string material)
        {
            var stone = WorldMaterial(material);
            foreach (int side in new[] { -1, 1 })
                for (float z = 10f; z >= -38f; z -= 12f)
                {
                    Box(stage, "HallPillar", new Vector3(side * x, height * 0.5f, z),
                        new Vector3(0.75f, height, 0.75f), stone, true);
                    Box(stage, "PillarFoot", new Vector3(side * x, 0.25f, z),
                        new Vector3(1.25f, 0.5f, 1.25f), stone);
                    Box(stage, "PillarCapital", new Vector3(side * x, height - 0.25f, z),
                        new Vector3(1.5f, 0.5f, 1.5f), stone);
                }
        }

        private static void BankRedDoors(Transform stage, float x)
        {
            var red = WorldTint("BankRedLacquer", "WoodShutter", new Color(0.58f, 0.19f, 0.10f));
            var trim = WorldMaterial("StoneTrim");
            foreach (int side in new[] { -1, 1 })
                for (float z = 7f; z >= -40f; z -= 12f)
                {
                    Box(stage, "BankRedDoor", new Vector3(side * x, 2f, z),
                        new Vector3(0.1f, 4f, 2.8f), red);
                    foreach (int edge in new[] { -1, 1 })
                        Box(stage, "DoorVerticalTrim", new Vector3(side * (x - 0.07f), 2f, z + edge * 1.1f),
                            new Vector3(0.04f, 3.6f, 0.08f), trim);
                    foreach (float y in new[] { 0.35f, 3.3f, 3.8f })
                        Box(stage, "DoorHorizontalTrim", new Vector3(side * (x - 0.07f), y, z),
                            new Vector3(0.04f, 0.08f, 2.4f), trim);
                }
        }

        private static void TellerRow(Transform stage, float x, float z, float length)
        {
            var row = Group(stage, "BankTellerRow", new Vector3(x, 0f, z));
            var brass = WorldMaterial("AgedBrass");
            Box(row, "TellerCounter", new Vector3(0f, 0.6f, 0f), new Vector3(1.6f, 1.2f, length),
                WorldMaterial("WoodShutter"), true);
            Box(row, "CounterTop", new Vector3(0f, 1.24f, 0f), new Vector3(1.8f, 0.12f, length),
                WorldMaterial("StoneTrim"));
            for (float p = -length * 0.5f + 1.5f; p < length * 0.5f; p += 3f)
            {
                for (int bar = 0; bar < 7; bar++)
                    Box(row, "TellerGrilleBar", new Vector3(-Mathf.Sign(x) * 0.8f, 1.95f, p - 1.2f + bar * 0.4f),
                        new Vector3(0.04f, 1.35f, 0.04f), brass);
                Box(row, "TellerGrilleTop", new Vector3(-Mathf.Sign(x) * 0.8f, 2.65f, p),
                    new Vector3(0.06f, 0.08f, 2.7f), brass);
                Box(row, "CounterLedger", new Vector3(0.25f, 1.35f, p), new Vector3(0.5f, 0.08f, 0.7f),
                    WorldMaterial("LeatherGear"));
            }
        }

        private static void Desk(Transform stage, float x, float z, bool paperwork)
        {
            var desk = Group(stage, "OfficeDesk", new Vector3(x, 0f, z));
            var wood = WorldMaterial("WalnutWood");
            Box(desk, "DeskTop", new Vector3(0f, 0.95f, 0f), new Vector3(1.7f, 0.12f, 1.2f), wood, true);
            foreach (int side in new[] { -1, 1 })
                Box(desk, "DeskDrawerCabinet", new Vector3(side * 0.6f, 0.45f, 0f),
                    new Vector3(0.45f, 0.9f, 1f), wood, true);
            Box(desk, "LedgerBook", new Vector3(0.25f, 1.05f, 0f), new Vector3(0.45f, 0.08f, 0.6f),
                WorldMaterial("LeatherGear"));
            if (paperwork)
                Box(desk, "DocumentStack", new Vector3(-0.45f, 1.04f, 0.05f),
                    new Vector3(0.35f, 0.05f, 0.5f), WorldMaterial("StoneTrim"));
        }

        private static void FilingCabinets(Transform stage, float x, float z, int count)
        {
            var steel = WorldMaterial("GunSteel");
            for (int i = 0; i < count; i++)
            {
                var cabinet = Group(stage, "RecordCabinet", new Vector3(x, 0f, z + i * 3.2f - count * 1.6f));
                Box(cabinet, "SteelCabinet", Vector3.up * 1.4f, new Vector3(1f, 2.8f, 2.8f), steel, true);
                for (int row = 0; row < 5; row++)
                    for (int column = 0; column < 3; column++)
                    {
                        Box(cabinet, "DepositDrawer", new Vector3(-Mathf.Sign(x) * 0.52f, 0.3f + row * 0.53f, -0.9f + column * 0.9f),
                            new Vector3(0.06f, 0.45f, 0.8f), WorldMaterial("WroughtIron"));
                        Box(cabinet, "DrawerHandle", new Vector3(-Mathf.Sign(x) * 0.57f, 0.3f + row * 0.53f, -0.9f + column * 0.9f),
                            new Vector3(0.05f, 0.04f, 0.25f), WorldMaterial("AgedBrass"));
                    }
            }
        }

        private static void VaultDoor(Transform parent, float z)
        {
            var stage = Group(parent, "VaultSteelDoor", new Vector3(0f, 0f, z));
            var steel = WorldMaterial("GunSteel");
            DoorFrame(stage, "VaultFrame", 0f, 6.5f, 5.8f, "StoneTrim");
            var leaf = Group(stage, "OpenVaultLeaf", new Vector3(-5.2f, 0f, 0.4f), -22f);
            Round(leaf, "VaultDoor", new Vector3(0f, 2.8f, 0.35f), new Vector3(5.4f, 5.4f, 0.55f), steel);
            Round(leaf, "VaultLockHub", new Vector3(0f, 2.8f, 0.72f), new Vector3(0.85f, 0.85f, 0.3f),
                WorldMaterial("AgedBrass"));
            for (int spoke = 0; spoke < 8; spoke++)
            {
                float angle = spoke * Mathf.PI / 4f;
                Beam(leaf, "VaultLockSpoke", new Vector3(0f, 2.8f, 0.88f),
                    new Vector3(Mathf.Cos(angle) * 1.9f, 2.8f + Mathf.Sin(angle) * 1.9f, 0.88f),
                    0.12f, WorldMaterial("WroughtIron"));
            }
            Box(leaf, "VaultDoorBlocker", new Vector3(0f, 2.8f, 0.2f),
                new Vector3(5.4f, 5.4f, 0.4f), steel, true);
            for (int edge = 0; edge < 8; edge++)
            {
                float a = (edge + 0.5f) * Mathf.PI / 4f;
                float b = (edge + 1.5f) * Mathf.PI / 4f;
                Beam(stage, "OctagonalVaultFrame", new Vector3(Mathf.Cos(a) * 3.3f, 3.1f + Mathf.Sin(a) * 3.3f, 0.4f),
                    new Vector3(Mathf.Cos(b) * 3.3f, 3.1f + Mathf.Sin(b) * 3.3f, 0.4f), 0.3f, steel);
            }
        }

        private static void ChurchInterior(Transform stage)
        {
            InteriorShell(stage, "UnionChurchInterior", 13f, 12f, "RedBrick");
            InteriorColumns(stage, 8f, 10f, "StoneTrim");
            foreach (int side in new[] { -1, 1 })
            {
                for (int row = 0; row < 8; row++)
                {
                    var pew = Group(stage, "ChurchPew", new Vector3(side * 9.7f, 0f, 7f - row * 5.4f));
                    Box(pew, "PewSeat", Vector3.up * 0.48f, new Vector3(4.2f, 0.16f, 0.7f),
                        WorldMaterial("WalnutWood"), true);
                    Box(pew, "PewBack", new Vector3(0f, 0.8f, 0.28f), new Vector3(4.2f, 0.7f, 0.12f),
                        WorldMaterial("WalnutWood"), true);
                    foreach (int leg in new[] { -1, 1 })
                        Box(pew, "PewLeg", new Vector3(leg * 1.7f, 0.22f, 0f),
                            new Vector3(0.16f, 0.44f, 0.65f), WorldMaterial("WalnutWood"));
                }
                for (float z = 5f; z > -40f; z -= 10f)
                {
                    Beam(stage, "NaveRoofBrace", new Vector3(side * 12f, 10.5f, z),
                        new Vector3(0f, 12.5f, z), 0.25f, WorldMaterial("WoodShutter"));
                    Box(stage, "NaveWindowMullion", new Vector3(side * 12.73f, 8.3f, z),
                        new Vector3(0.1f, 3.8f, 0.12f), WorldMaterial("StoneTrim"));
                }
            }
            Box(stage, "AltarDais", new Vector3(0f, 0.3f, -43f),
                new Vector3(14f, 0.6f, 6f), WorldMaterial("StoneTrim"), true);
            ArchWindow(stage, new Vector3(0f, 1.8f, -46.65f), 3f, 4.5f, WorldMaterial("AgedBrass"));
            Box(stage, "AltarTable", new Vector3(0f, 1.2f, -43f),
                new Vector3(4.6f, 1.2f, 1.5f), WorldMaterial("WalnutWood"), true);
            Beam(stage, "AltarCrossUpright", new Vector3(0f, 3f, -46.6f),
                new Vector3(0f, 8f, -46.6f), 0.2f, WorldMaterial("AgedBrass"));
            Beam(stage, "AltarCrossArms", new Vector3(-1.5f, 6.4f, -46.6f),
                new Vector3(1.5f, 6.4f, -46.6f), 0.2f, WorldMaterial("AgedBrass"));
            DoorFrame(stage, "NaveRearDoor", 18f, 6f, 7f, "StoneTrim");
        }

        private static void LaboratoryBath(Transform stage)
        {
            InteriorShell(stage, "ClubBathAndExperimentRooms", 12f, 6.5f, "LaboratoryTile");
            Pool(stage, -9f, -6f, 4f, 16f);
            for (int i = 0; i < 5; i++)
            {
                float z = 6f - i * 9f;
                Desk(stage, 9f, z, false);
                Box(stage, "LaboratoryTableTop", new Vector3(9f, 1.07f, z),
                    new Vector3(1.8f, 0.12f, 2.6f), WorldMaterial("StoneTrim"));
                Round(stage, "GlassSpecimenJar", new Vector3(9f, 1.55f, z),
                    new Vector3(0.5f, 0.8f, 0.5f), WorldMaterial("WindowGlass"));
                Box(stage, "BathPartition", new Vector3(-9.2f, 1.3f, z),
                    new Vector3(4.6f, 2.6f, 0.15f), WorldMaterial("LaboratoryTile"), true);
                Beam(stage, "ShowerPipe", new Vector3(-11.5f, 0.2f, z - 2f),
                    new Vector3(-11.5f, 3.2f, z - 2f), 0.06f, WorldMaterial("GunSteel"));
                Round(stage, "ShowerHead", new Vector3(-11.25f, 3f, z - 2f),
                    new Vector3(0.35f, 0.1f, 0.35f), WorldMaterial("GunSteel"));
            }
            FilingCabinets(stage, 10.7f, -21f, 5);
            DoorFrame(stage, "BathLaboratoryThreshold", -40f, 8f, 5f, "StoneTrim");
            Box(stage, "RearWashbasin", new Vector3(-7f, 0.9f, 14f),
                new Vector3(6f, 0.35f, 1.3f), WorldMaterial("StoneTrim"), true);
        }

        private static void CourtyardBoundary(Transform stage, string name, string material, float halfWidth)
        {
            var root = Group(stage, name, Vector3.zero);
            foreach (int side in new[] { -1, 1 })
            {
                Box(root, "CourtyardWall", new Vector3(side * halfWidth, 2f, -15f),
                    new Vector3(0.6f, 4f, 74f), WorldMaterial(material), true);
                Box(root, "BoundaryTiledCap", new Vector3(side * halfWidth, 4.1f, -15f),
                    new Vector3(0.9f, 0.25f, 74f), WorldMaterial("CeramicRoof"));
                for (float z = 15f; z >= -45f; z -= 12f)
                    Box(root, "CourtyardWallPier", new Vector3(side * halfWidth, 2.1f, z),
                        new Vector3(0.9f, 4.2f, 0.9f), WorldMaterial("StoneTrim"));
            }
            Box(root, "RearCourtWall", new Vector3(0f, 2f, 23f),
                new Vector3(halfWidth * 2f, 4f, 0.5f), WorldMaterial(material), true);
        }

        private static void FencePanel(Transform stage, float x, float z, float length, float height)
        {
            var iron = WorldMaterial("WroughtIron");
            for (float p = -length * 0.5f; p <= length * 0.5f; p += 1.5f)
                Box(stage, "IronFencePost", new Vector3(x, height * 0.5f, z + p),
                    new Vector3(0.09f, height, 0.09f), iron);
            foreach (float y in new[] { height * 0.2f, height * 0.8f })
                Box(stage, "FenceHorizontalRail", new Vector3(x, y, z), new Vector3(0.08f, 0.1f, length), iron);
        }

        private static void PracticeRacks(Transform stage, float x, float z, int count)
        {
            var wood = WorldMaterial("WalnutWood");
            for (int i = 0; i < count; i++)
            {
                float at = z + i * 2.7f;
                Box(stage, "PracticeRackFoot", new Vector3(x, 0.08f, at),
                    new Vector3(1.2f, 0.16f, 1.1f), wood);
                Box(stage, "PracticeRackUpright", new Vector3(x, 1.2f, at),
                    new Vector3(0.18f, 2.4f, 0.18f), wood);
                Beam(stage, "WoodenTrainingWeapon", new Vector3(x - 0.4f, 0.15f, at),
                    new Vector3(x + 0.4f, 2.6f, at), 0.065f, wood);
                Box(stage, "PracticeCrossbar", new Vector3(x, 1.65f, at),
                    new Vector3(1.2f, 0.12f, 0.15f), wood);
            }
        }

        private static void ResidenceHall(Transform stage, string name, float z)
        {
            var root = Group(stage, name, new Vector3(0f, 0f, z));
            var timber = WorldMaterial("WoodShutter");
            for (int floor = 0; floor < 2; floor++)
            {
                float width = floor == 0 ? 24f : 17f;
                float depth = floor == 0 ? 14f : 10f;
                float y = floor * 4.8f;
                Box(root, "ResidencePlasterWalls", new Vector3(0f, y + 2.1f, 0f),
                    new Vector3(width, 4.2f, depth), WorldMaterial("AgedPlaster"), true);
                foreach (int side in new[] { -1, 1 })
                {
                    for (float x = -width * 0.5f + 0.4f; x < width * 0.5f; x += 2.4f)
                    {
                        Box(root, "ResidenceTimberFrame", new Vector3(x, y + 2.1f, side * (depth * 0.5f + 0.04f)),
                            new Vector3(0.18f, 4.2f, 0.18f), timber);
                        Box(root, "ResidenceWindow", new Vector3(x + 1f, y + 2.4f, side * (depth * 0.5f + 0.06f)),
                            new Vector3(1.7f, 2.2f, 0.08f), WorldMaterial("WindowGlass"));
                        Box(root, "ResidenceWindowLattice", new Vector3(x + 1f, y + 2.4f, side * (depth * 0.5f + 0.11f)),
                            new Vector3(0.08f, 2.25f, 0.05f), timber);
                    }
                    var roof = Box(root, "ResidenceSlopedRoof", new Vector3(0f, y + 4.9f, side * depth * 0.26f),
                        new Vector3(width + 3f, 0.2f, depth * 0.6f), WorldMaterial("CeramicRoof"));
                    roof.transform.localRotation = Quaternion.Euler(side * 16f, 0f, 0f);
                    Box(root, "DeepTiledEaves", new Vector3(0f, y + 4.3f, side * (depth * 0.5f + 1f)),
                        new Vector3(width + 3.4f, 0.22f, 0.65f), WorldMaterial("CeramicRoof"));
                }
                Box(root, "ResidenceRoofRidge", new Vector3(0f, y + 5.45f, 0f),
                    new Vector3(width + 1.6f, 0.28f, 0.45f), WorldMaterial("CeramicRoof"));
            }
            Box(root, "ResidenceEntrance", new Vector3(0f, 2f, 7.1f),
                new Vector3(5f, 4f, 0.14f), timber);
            for (int step = 0; step < 6; step++)
                Box(root, "ResidenceSteps", new Vector3(0f, (step + 1) * 0.09f, 10f - step * 0.45f),
                    new Vector3(13f, (step + 1) * 0.18f, 0.5f), WorldMaterial("StoneTrim"));
        }

        private static void TelegraphMast(Transform stage, float x, float z)
        {
            var iron = WorldMaterial("WroughtIron");
            Box(stage, "TelegraphAerial", new Vector3(x, 14f, z), new Vector3(0.15f, 8f, 0.15f), iron);
            for (int bar = 0; bar < 3; bar++)
            {
                Box(stage, "AerialCrossbar", new Vector3(x, 16f + bar * 0.6f, z), new Vector3(3f, 0.1f, 0.1f), iron);
                foreach (int side in new[] { -1, 1 })
                    Round(stage, "PorcelainInsulator", new Vector3(x + side * 1.2f, 16.12f + bar * 0.6f, z),
                        new Vector3(0.18f, 0.24f, 0.18f), WorldMaterial("StoneTrim"));
            }
        }

        private static void WaterTower(Transform stage, float x, float z)
        {
            var root = Group(stage, "DockWaterTower", new Vector3(x, 0f, z));
            var iron = WorldMaterial("WroughtIron");
            foreach (int side in new[] { -1, 1 })
                foreach (int end in new[] { -1, 1 })
                    Box(root, "MasonryTowerPier", new Vector3(side * 2f, 4.8f, end * 2f),
                        new Vector3(0.6f, 9.6f, 0.6f), WorldMaterial("GreyBrick"), true);
            foreach (float y in new[] { 4.5f, 8.5f })
                Box(root, "WaterTowerLanding", Vector3.up * y, new Vector3(5.4f, 0.35f, 5.4f),
                    WorldMaterial("StoneTrim"), true);
            Box(root, "WaterTank", Vector3.up * 10.5f, new Vector3(5f, 3.7f, 5f), iron);
            for (int band = 0; band < 4; band++)
                Box(root, "TankBand", Vector3.up * (9f + band), new Vector3(5.07f, 0.12f, 5.07f), WorldMaterial("GunSteel"));
            foreach (int side in new[] { -1, 1 })
                Box(root, "TankLadderRail", new Vector3(2.65f, 6.3f, side * 0.4f),
                    new Vector3(0.06f, 12.6f, 0.06f), iron);
            for (int rung = 0; rung < 36; rung++)
                Box(root, "TankLadderRung", new Vector3(2.65f, 0.2f + rung * 0.35f, 0f),
                    new Vector3(0.055f, 0.055f, 0.85f), iron);
        }

        private static void Rooftop(Transform stage)
        {
            var stone = WorldMaterial("StoneTrim");
            foreach (int side in new[] { -1, 1 })
            {
                Box(stage, "RoofParapet", new Vector3(side * 11.8f, 0.45f, -18f),
                    new Vector3(0.4f, 0.9f, 80f), stone, true);
                Box(stage, "VisibleRoofFascia", new Vector3(side * 12f, -4f, -18f),
                    new Vector3(0.6f, 8f, 84f), WorldMaterial("RedBrick"));
                for (int i = 0; i < 4; i++)
                    Building(stage, "StreetBelowRoof", new Vector3(side * 24f, -8f, 8f - i * 17f),
                        new Vector3(10f, 6f + i % 3 * 2f, 13f), i % 2 == 0 ? "GreyBrick" : "AgedPlaster");
                Box(stage, "StreetBelow", new Vector3(side * 18f, -8.1f, -18f),
                    new Vector3(12f, 0.2f, 84f), WorldMaterial("WetCobbleRoad"));
                for (float z = -5f; z > -40f; z -= 14f)
                {
                    Box(stage, "RoofVentPlinth", new Vector3(side * 8.5f, 0.3f, z),
                        new Vector3(2f, 0.6f, 3f), stone, true);
                    Box(stage, "RoofVentHood", new Vector3(side * 8.5f, 1f, z),
                        new Vector3(1.5f, 0.8f, 2.2f), WorldMaterial("WroughtIron"), true);
                }
            }
            Building(stage, "RoofAccessStairhouse", new Vector3(6f, 0f, 18f),
                new Vector3(7f, 4f, 6f), "GreyBrick");
            Box(stage, "RoofFrontParapet", new Vector3(0f, 0.45f, -59f),
                new Vector3(24f, 0.9f, 0.4f), stone, true);
        }

        private static void Grandstand(Transform stage, float x, float z, float length)
        {
            var stand = Group(stage, "RacecourseGrandstand", new Vector3(x, 0f, z));
            float side = Mathf.Sign(x);
            for (int row = 0; row < 8; row++)
            {
                Box(stand, "SteppedSeating", new Vector3(side * row * 0.85f, (row + 1) * 0.26f, 0f),
                    new Vector3(0.86f, (row + 1) * 0.52f, length), WorldMaterial("StoneTrim"), true);
                Box(stand, "SeatingBench", new Vector3(side * row * 0.85f, (row + 1) * 0.52f + 0.2f, 0f),
                    new Vector3(0.4f, 0.15f, length - 1f), WorldMaterial("WoodShutter"));
            }
            Box(stand, "GrandstandCanopy", new Vector3(side * 2.5f, 7f, 0f),
                new Vector3(12f, 0.3f, length + 3f), WorldMaterial("CeramicRoof"));
            for (float p = -length * 0.5f; p <= length * 0.5f; p += 8f)
            {
                Box(stand, "GrandstandColumn", new Vector3(-side * 2f, 3.5f, p),
                    new Vector3(0.3f, 7f, 0.3f), WorldMaterial("WroughtIron"), true);
                Beam(stand, "CanopyDiagonal", new Vector3(-side * 2f, 5.3f, p),
                    new Vector3(side, 6.8f, p), 0.16f, WorldMaterial("WroughtIron"));
            }
        }

        private static void TrackFence(Transform stage, float x, float z, float length)
        {
            var wood = WorldMaterial("WoodShutter");
            for (float p = -length * 0.5f; p <= length * 0.5f; p += 3f)
                Box(stage, "RacecourseFencePost", new Vector3(x, 0.8f, z + p), new Vector3(0.16f, 1.6f, 0.16f), wood);
            Box(stage, "RacecourseFenceTop", new Vector3(x, 1.25f, z), new Vector3(0.15f, 0.18f, length), wood);
            Box(stage, "RacecourseFenceLower", new Vector3(x, 0.65f, z), new Vector3(0.12f, 0.14f, length), wood);
        }

        private static void Church(Transform stage)
        {
            Building(stage, "UnionChurchNave", new Vector3(0f, 0f, -50f), new Vector3(20f, 13f, 14f), "RedBrick", true);
            Building(stage, "ChurchBellTower", new Vector3(-8f, 0f, -42f), new Vector3(5f, 22f, 6f), "RedBrick");
            Box(stage, "ChurchDoor", new Vector3(0f, 3f, -42.94f), new Vector3(4.4f, 6f, 0.15f),
                WorldMaterial("WoodShutter"));
            Round(stage, "RoseWindowStone", new Vector3(0f, 10f, -42.7f), new Vector3(4.6f, 4.6f, 0.22f),
                WorldMaterial("StoneTrim"));
            Round(stage, "RoseWindowGlass", new Vector3(0f, 10f, -42.54f), new Vector3(3.8f, 3.8f, 0.12f),
                WorldMaterial("WindowGlass"));
            Beam(stage, "ChurchCrossUpright", new Vector3(-8f, 22f, -42f), new Vector3(-8f, 25f, -42f),
                0.25f, WorldMaterial("StoneTrim"));
            Beam(stage, "ChurchCrossArms", new Vector3(-9f, 24f, -42f), new Vector3(-7f, 24f, -42f),
                0.25f, WorldMaterial("StoneTrim"));
            foreach (int side in new[] { -1, 1 })
            {
                Building(stage, "ChurchSideAisle", new Vector3(side * 16f, 0f, -24f),
                    new Vector3(8f, 8f, 20f), "RedBrick");
                for (int buttress = 0; buttress < 4; buttress++)
                    Box(stage, "ChurchButtress", new Vector3(side * 11.5f, 3f, -15f - buttress * 5f),
                        new Vector3(1f, 6f, 0.7f), WorldMaterial("StoneTrim"), true);
            }
        }

        private static void Pavilion(Transform stage, float x, float z, float width)
        {
            var root = Group(stage, "GardenPavilion", new Vector3(x, 0f, z));
            Box(root, "PavilionBase", Vector3.up * 0.2f, new Vector3(width, 0.4f, width), WorldMaterial("StoneTrim"), true);
            foreach (int side in new[] { -1, 1 })
                foreach (int end in new[] { -1, 1 })
                    Box(root, "TimberPost", new Vector3(side * width * 0.4f, 1.8f, end * width * 0.4f),
                        new Vector3(0.22f, 3.6f, 0.22f), WorldMaterial("WoodShutter"), true);
            Box(root, "PavilionEaves", Vector3.up * 3.6f, new Vector3(width + 0.8f, 0.25f, width + 0.8f),
                WorldMaterial("CeramicRoof"));
            foreach (int side in new[] { -1, 1 })
            {
                var roof = Box(root, "PavilionRoofSlope", new Vector3(side * width * 0.25f, 4f, 0f),
                    new Vector3(width * 0.56f, 0.15f, width + 0.8f), WorldMaterial("CeramicRoof"));
                roof.transform.localRotation = Quaternion.Euler(0f, 0f, -side * 18f);
            }
        }

        private static void GardenBed(Transform stage, float x, float z, float width, float length)
        {
            var stone = WorldMaterial("StoneTrim");
            var iron = WorldMaterial("WroughtIron");
            Box(stage, "RaisedGardenBed", new Vector3(x, 0.22f, z), new Vector3(width, 0.44f, length),
                stone, true);
            Box(stage, "GardenBedCoping", new Vector3(x, 0.455f, z), new Vector3(width + 0.12f, 0.07f, length + 0.12f),
                stone);
            Box(stage, "Scanned grass and exposed soil", new Vector3(x, .475f, z),
                new Vector3(width - .18f, .024f, length - .18f), WorldMaterial("CourtyardGrass"));
            // Multi-tone irregular organic boxwood hedge + low concession wrought-iron border rail
            var deepFoliage = PbrVariant("GardenFoliageDeep", "AgedPlaster", "environment/courtyard-grass",
                new Color(0.24f, 0.34f, 0.19f), .96f);
            var midFoliage = PbrVariant("GardenFoliage", "AgedPlaster", "environment/courtyard-grass",
                new Color(0.34f, 0.44f, 0.25f), .94f);
            var dryFoliage = PbrVariant("GardenFoliageDry", "AgedPlaster", "environment/courtyard-grass",
                new Color(0.42f, 0.43f, 0.26f), .95f);
            float innerW = Mathf.Max(0.8f, width - 0.65f);
            Box(stage, "HedgeCoreShadow", new Vector3(x, 0.82f, z),
                new Vector3(innerW * 0.72f, 0.64f, Mathf.Max(1.0f, length - 0.8f)), deepFoliage);
            int idx = 0;
            for (float row = -length * 0.5f + 0.75f; row < length * 0.5f - 0.35f; row += 0.92f)
            {
                idx++;
                float n1 = Noise(idx, Mathf.RoundToInt(x * 10f), 11);
                float n2 = Noise(idx, Mathf.RoundToInt(z * 10f), 23);
                float n3 = Noise(idx, 7, 37);
                var mat = idx % 5 == 0 ? dryFoliage : idx % 2 == 0 ? midFoliage : deepFoliage;
                float mainH = 0.78f + n1 * 0.44f;
                float mainW = innerW * (0.68f + n2 * 0.34f);
                float mainL = 0.95f + n3 * 0.55f;
                float offX = (n2 - 0.5f) * innerW * 0.28f;
                var tuft = Round(stage, "OrganicShrubLobe", new Vector3(x + offX, 0.46f + mainH * 0.42f, z + row),
                    new Vector3(mainW, mainH, mainL), mat);
                tuft.transform.localRotation = Quaternion.Euler((n1 - 0.5f) * 14f, n3 * 160f, (n2 - 0.5f) * 12f);
                // Secondary offset crown cluster breaks any repetitive ball silhouette
                float subH = 0.52f + n3 * 0.38f;
                var crown = Round(stage, "OrganicShrubCrown",
                    new Vector3(x - offX * 0.85f, 0.50f + subH * 0.45f, z + row + (n1 - 0.5f) * 0.38f),
                    new Vector3(mainW * 0.62f, subH, mainL * 0.64f), idx % 3 == 0 ? deepFoliage : midFoliage);
                crown.transform.localRotation = Quaternion.Euler((n3 - 0.5f) * 18f, n1 * 180f, (n2 - 0.5f) * 15f);
            }
            // Low wrought-iron garden edging along road-facing side
            float railX = x - Mathf.Sign(x == 0f ? 1f : x) * (width * 0.5f - 0.04f);
            Box(stage, "GardenRailTop", new Vector3(railX, 0.78f, z), new Vector3(0.04f, 0.04f, length - 0.1f), iron);
            for (float p = -length * 0.5f + 0.3f; p <= length * 0.5f - 0.2f; p += 2.2f)
                Box(stage, "GardenRailPost", new Vector3(railX, 0.64f, z + p), new Vector3(0.05f, 0.34f, 0.05f), iron);
        }

        private static void Pool(Transform stage, float x, float z, float width, float length)
        {
            var stone = WorldMaterial("StoneTrim");
            Box(stage, "PoolBasin", new Vector3(x, 0.08f, z), new Vector3(width, 0.16f, length), stone);
            Water(stage, "ReflectingPool", new Vector3(x, 0.2f, z), width - 0.5f, length - 0.5f,
                WorldTint("RiverWater", "WindowGlass", new Color(0.12f, 0.25f, 0.28f), 0.28f));
            foreach (int side in new[] { -1, 1 })
            {
                Box(stage, "PoolCoping", new Vector3(x + side * width * 0.5f, 0.28f, z),
                    new Vector3(0.25f, 0.56f, length + 0.25f), stone, true);
                Box(stage, "PoolCoping", new Vector3(x, 0.28f, z + side * length * 0.5f),
                    new Vector3(width, 0.56f, 0.25f), stone, true);
            }
        }

        private static void Colonnade(Transform stage, float x, float z, float length)
        {
            Box(stage, "GalleryRoof", new Vector3(x, 4.3f, z), new Vector3(3.4f, 0.3f, length),
                WorldMaterial("CeramicRoof"));
            Box(stage, "GalleryBackWall", new Vector3(x + Mathf.Sign(x) * 1.6f, 2f, z),
                new Vector3(0.35f, 4f, length), WorldMaterial("AgedPlaster"), true);
            for (float p = -length * 0.5f; p <= length * 0.5f; p += 4f)
                Box(stage, "GalleryColumn", new Vector3(x - Mathf.Sign(x) * 1.35f, 2.15f, z + p),
                    new Vector3(0.3f, 4.3f, 0.3f), WorldMaterial("StoneTrim"), true);
        }

        private static void Water(Transform parent, string name, Vector3 position, float width, float length, Material material)
        {
            SetSourceTexture(material, "normalTexture", "environment/wet-cobble_normal.png");
            material.SetTextureScale("normalTexture", new Vector2(.28f, 2.8f));
            if (material.HasProperty("normalScale")) material.SetFloat("normalScale", .32f);
            string key = FormattableString.Invariant($"Water_{width:0.###}_{length:0.###}");
            if (!WorldMeshes.TryGetValue(key, out var mesh))
            {
                string path = SettingsFolder + "/Meshes/" + key + ".asset";
                mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null)
                {
                    int columns = Mathf.CeilToInt(width);
                    int rows = Mathf.CeilToInt(length);
                    var vertices = new Vector3[(columns + 1) * (rows + 1)];
                    var uv = new Vector2[vertices.Length];
                    var indices = new int[columns * rows * 6];
                    for (int row = 0; row <= rows; row++)
                        for (int col = 0; col <= columns; col++)
                        {
                            float x = width * col / columns - width * 0.5f;
                            float z = length * row / rows - length * 0.5f;
                            int vertex = row * (columns + 1) + col;
                            float y = Mathf.Sin(x * 1.7f + z * 0.8f) * 0.018f + Mathf.Sin(z * 2.1f - x) * 0.012f;
                            vertices[vertex] = new Vector3(x, y, z);
                            uv[vertex] = new Vector2(x, z);
                            if (col == columns || row == rows) continue;
                            int t = (row * columns + col) * 6;
                            indices[t] = vertex;
                            indices[t + 1] = vertex + columns + 1;
                            indices[t + 2] = vertex + 1;
                            indices[t + 3] = vertex + 1;
                            indices[t + 4] = vertex + columns + 1;
                            indices[t + 5] = vertex + columns + 2;
                        }
                    mesh = new Mesh { name = key, vertices = vertices, uv = uv, triangles = indices };
                    mesh.RecalculateNormals();
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    AssetDatabase.CreateAsset(mesh, path);
                }
                WorldMeshes.Add(key, mesh);
            }
            var go = Group(parent, name, position).gameObject;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            SetStatic(go, true);
        }

        private static void TruckDeck(Transform stage)
        {
            var wood = WorldMaterial("CrateWood");
            // A stationary low deck preserves the contract's floor/rig height and avoids forced VR camera motion.
            Box(stage, "PursuitTruckBed", new Vector3(0f, -0.035f, 1.3f), new Vector3(2.8f, 0.07f, 5.2f), wood);
            for (int plank = 0; plank < 13; plank++)
            {
                float z = -1.08f + plank * .39f;
                Box(stage, "Individual worn deck plank", new Vector3(0f, .008f, z),
                    new Vector3(2.68f, .016f, .37f), WorldMaterial("InteriorWood"));
                foreach (int side in new[] { -1, 1 })
                    Box(stage, "Deck carriage bolt", new Vector3(side * 1.18f, .020f, z),
                        new Vector3(.045f, .012f, .045f), WorldMaterial("WroughtIron"));
            }
            foreach (int side in new[] { -1, 1 })
            {
                Box(stage, "TruckBedSide", new Vector3(side * 1.5f, 0.45f, 2.5f),
                    new Vector3(0.14f, 0.9f, 2.8f), wood, true);
                for (float y = .18f; y < .9f; y += .22f)
                    Box(stage, "Truck side plank seam", new Vector3(side * 1.575f, y, 2.5f),
                        new Vector3(.018f, .025f, 2.74f), WorldMaterial("InteriorWood"));
                Beam(stage, "Truck polished upper rail", new Vector3(side * 1.51f, .94f, 1.08f),
                    new Vector3(side * 1.51f, .94f, 3.92f), .075f, WorldMaterial("WroughtIron"));
                for (int post = 0; post < 4; post++)
                    Box(stage, "TruckSideStake", new Vector3(side * 1.54f, 0.5f, 1.2f + post * 0.8f),
                        new Vector3(0.12f, 1f, 0.12f), WorldMaterial("WroughtIron"));
            }
            Box(stage, "PursuitTruckCab", new Vector3(0f, 0.85f, 4.4f),
                new Vector3(2.8f, 1.7f, 1.6f), WorldMaterial("CarPaint"), true);
            Box(stage, "CabRearWindow", new Vector3(0f, 1.35f, 3.57f), new Vector3(1.6f, 0.48f, 0.04f),
                WorldMaterial("WindowGlass"));
        }

        private static void BuildRouteDressing(Transform stage, int index, int beat)
        {
            bool indoor = index == 2 || index == 7 && beat == 2 || index == 11 && beat == 2;
            bool roof = index == 5 && beat == 0;
            bool garden = index == 9 && beat == 1 || index == 10 && beat >= 2 ||
                index == 11 && beat == 1 || index >= 14;
            var clutter = LoadModel(ModelsFolder + "/props/street-clutter.glb");
            var utility = LoadModel(ModelsFolder + "/props/utility-kit.glb");
            var iron = WorldMaterial("WroughtIron");
            foreach (int side in new[] { -1, 1 })
            {
                if (side == 1 && CampaignRoute.Has(index, beat, RouteFeature.Boat)) continue;
                if (indoor)
                {
                    for (int lamp = 0; lamp < 4; lamp++)
                        Place(LoadModel(ModelsFolder + "/props/lantern.glb"), stage,
                            new Vector3(side * 7.3f, 4.5f, 6f - lamp * 13f), Quaternion.identity);
                    continue;
                }
                int count = roof ? 2 : 3;
                for (int i = 0; i < count; i++)
                {
                    float z = 9f - i * 22f + ((index + beat) % 3 - 1) * 1.6f;
                    float x = side * (7.2f + (i % 2) * 0.6f);
                    if (!garden && !roof)
                    {
                        var prop = PlaceNode(clutter, i % 2 == 0 ? "SmallCrate" : "SackPile", stage,
                            new Vector3(x, 0.12f, z), (index + beat + i) * 17f);
                        AddCoverCollider(prop.transform, "PropBlocker", Vector3.up * 0.3f,
                            new Vector3(0.65f, 0.6f, 0.65f), 0f);
                        for (int grate = 0; grate < 5; grate++)
                            Box(stage, "StormDrain", new Vector3(side * 5.6f, 0.01f, z + grate * 0.075f),
                                new Vector3(0.36f, 0.018f, 0.035f), iron);
                    }
                    if (!roof && i != 1)
                    {
                        Place(LoadModel(ModelsFolder + "/props/street-lamp.glb"), stage,
                            new Vector3(side * 7.2f, 0.12f, z - 3f), Quaternion.Euler(0f, side < 0 ? 180f : 0f, 0f));
                        AddCoverCollider(stage, "LampPost", new Vector3(side * 7.2f, 2.3f, z - 3f),
                            new Vector3(0.2f, 4.6f, 0.2f), 0f);
                    }
                    if (!garden && !roof && !(index == 3 && beat == 2))
                    {
                        PlaceNode(utility, "UtilityPole", stage, new Vector3(side * 8f, 0.12f, z), 0f);
                        if (i < count - 1)
                        {
                            var wire = Group(stage, "TelephoneWire", new Vector3(side * 8f, 7.88f, z)).gameObject;
                            wire.AddComponent<MeshFilter>().sharedMesh = CreateWireMesh(22f);
                            wire.AddComponent<MeshRenderer>().sharedMaterial = iron;
                            SetStatic(wire, true);
                        }
                    }
                }
                if (!roof)
                    PlaceNode(clutter, "WoodBench", stage, new Vector3(side * 8.1f, 0.12f, 14f), -side * 90f);
            }
            if (!indoor && !roof && (index == 6 || index == 8 || index == 13 || index == 14))
            {
                for (int i = 0; i < 16; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1;
                    float z = 7f - i * 2.9f;
                    var rubble = Box(stage, "BrokenMasonry", new Vector3(side * (5.8f + (i % 3) * 0.35f), 0.16f, z),
                        new Vector3(0.3f + i % 3 * 0.13f, 0.25f, 0.4f), WorldMaterial(i % 3 == 0 ? "RedBrick" : "StoneTrim"));
                    rubble.transform.localRotation = Quaternion.Euler(8f, i * 37f, 12f);
                }
            }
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
