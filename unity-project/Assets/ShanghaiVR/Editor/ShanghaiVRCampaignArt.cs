#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR.EditorTools
{
    // Shared, deterministic campaign art pass. Every opaque detail enters StageDetails for spatial/material
    // batching; every transparent effect is a stereo-safe MeshRenderer. No combat-corridor colliders are added.
    public static partial class ShanghaiVRBuilderMenu
    {
        private static void PrepareCampaignMaterials()
        {
            PbrVariant("BankMarble", "StoneTrim", "environment/bank-marble", new Color(.92f, .91f, .86f), .56f);
            PbrVariant("BankGreenMarble", "StoneTrim", "environment/bank-marble", new Color(.58f, .68f, .62f), .52f);
            PbrVariant("BankPaleMarble", "StoneTrim", "environment/bank-marble", new Color(.94f, .91f, .82f), .50f);
            PbrVariant("BankFloorPale", "StoneTrim", "environment/bank-marble", new Color(.88f, .86f, .78f), .48f);
            PbrVariant("BankFloorDark", "StoneTrim", "environment/bank-marble", new Color(.43f, .52f, .48f), .52f);
            PbrVariant("LaboratoryTile", "SidewalkSlab", "environment/laboratory-tiles", new Color(.88f, .94f, .90f), .62f);
            PbrVariant("InteriorWood", "WoodShutter", "environment/interior-wood", new Color(.88f, .82f, .72f), .72f);
            PbrVariant("CourtyardGrass", "AgedPlaster", "environment/courtyard-grass", new Color(.82f, .88f, .72f), .92f);
            PbrVariant("CeramicRoof", "RoofTile", "environment/ceramic-roof", new Color(.76f, .80f, .82f), .78f);
            PbrVariant("TatamiWoven", "BurlapSack", "environment/tatami-woven", new Color(.94f, .90f, .72f), .88f);
            PbrVariant("OvercastWetCobble", "WetCobbleRoad", "environment/wet-cobble", new Color(.68f, .73f, .77f), .84f);
            PbrVariant("OvercastStone", "SidewalkSlab", "environment/sidewalk-slab", new Color(.72f, .76f, .78f), .82f);
        }

        private static void BuildStageWarSlice(Transform route, int stage, int beat)
        {
            var slice = Group(route, "CampaignAAASlice", Vector3.zero);
            if (stage == 0)
            {
                // Preserve the authored Huangpu treatment, adding only distant rear/side closure for true 360 views.
                BuildCampaignPerimeter(slice, stage, beat);
                return;
            }
            bool interior = stage == 2 || stage == 7 && beat == 2 || stage == 11 && beat == 2 || stage == 3 && beat == 2;
            bool finalCourt = stage == 15 && beat == 3;
            if (!interior) BuildCampaignPerimeter(slice, stage, beat);
            if (!finalCourt)
            {
                BuildCampaignGrounding(slice, stage, beat, interior);
                if (interior) BuildInteriorAtmosphere(slice, stage, beat);
                else BuildOutdoorAtmosphere(slice, stage, beat);
            }

            switch (stage)
            {
                case 1: BuildBankExteriorDetails(slice, beat); break;
                case 2: BuildBankInteriorDetails(slice, beat); break;
                case 3: BuildDockDetails(slice, beat); break;
                case 4: BuildOutpostDetails(slice, beat); break;
                case 5: BuildRacecourseDetails(slice, beat); break;
                case 6: BuildFactoryDetails(slice, beat); break;
                case 7: BuildChurchDetails(slice, beat); break;
                case 8: BuildBridgeDetails(slice, beat); break;
                case 9: BuildEmbassyDetails(slice, beat); break;
                case 10: BuildResidenceTrainingDetails(slice, beat); break;
                case 11: BuildLaboratoryDetails(slice, beat); break;
                case 12: BuildPursuitDetails(slice, beat); break;
                case 13: BuildTownDetails(slice, beat); break;
                case 14: BuildHeadquartersDetails(slice, beat); break;
                case 15: if (!finalCourt) BuildResidenceDetails(slice, beat); break;
            }
        }

        private static void BuildCampaignPerimeter(Transform parent, int stage, int beat)
        {
            var walls = new[] { WorldMaterial("GreyBrick"), WorldMaterial("AgedPlaster"), WorldMaterial("RedBrick") };
            var stone = WorldMaterial("StoneTrim");
            var wood = WorldMaterial("InteriorWood");
            bool japanese = stage == 10 || stage == 13 || stage == 15;
            bool waterRight = stage == 3 && (beat == 0 || beat == 3) || stage == 8 && beat == 0;
            float baseY = stage == 5 && beat == 0 ? -8f : 0f;
            float heightBonus = stage == 5 && beat == 0 ? 8f : 0f;
            float backingHeight = 14f + heightBonus;
            Box(parent, "West continuous masonry backing", new Vector3(-32f, baseY + backingHeight * .5f, -10f),
                new Vector3(1f, backingHeight, 104f), walls[stage % 3]);
            Box(parent, waterRight ? "Far-bank continuous backing" : "East continuous masonry backing",
                new Vector3(waterRight ? 61f : 32f, baseY + backingHeight * .5f, -10f),
                new Vector3(1f, backingHeight, 104f), walls[(stage + 1) % 3]);
            Box(parent, "Far continuous masonry backing", new Vector3(0f, baseY + backingHeight * .5f, -73f),
                new Vector3(74f, backingHeight, 1f), walls[(stage + 2) % 3]);
            Box(parent, "Rear continuous masonry backing", new Vector3(0f, baseY + backingHeight * .5f, 43f),
                new Vector3(74f, backingHeight, 1f), walls[stage % 3]);
            BuildFacadeBlock(parent, "West perimeter architecture", new Vector3(-26f, baseY, -18f),
                new Vector3(30f, 13f + heightBonus + beat % 2 * 2f, 10f), walls[stage % 3], stone, wood, 90f, japanese);
            BuildFacadeBlock(parent, waterRight ? "Far bank warehouse silhouette" : "East perimeter architecture",
                new Vector3(waterRight ? 54f : 26f, baseY, -22f),
                new Vector3(32f, 12f + heightBonus + (stage + 1) % 3 * 2f, 10f), walls[(stage + 1) % 3], stone, wood, -90f, japanese);
            BuildFacadeBlock(parent, "Far landmark backing", new Vector3(-7f, baseY, -66f),
                new Vector3(34f, 15f + heightBonus + stage % 3 * 2f, 9f), walls[(stage + 2) % 3], stone, wood, 0f, japanese);
            BuildFacadeBlock(parent, "Rear street enclosure", new Vector3(3f, baseY, 36f),
                new Vector3(72f, 12f + heightBonus + (beat + 1) % 3 * 2f, 9f), walls[stage % 3], stone, wood, 180f, japanese);
        }

        private static void BuildFacadeBlock(Transform parent, string name, Vector3 position, Vector3 size,
            Material wall, Material trim, Material wood, float yaw, bool japanese)
        {
            var root = Group(parent, name, position, yaw);
            Box(root, "Masonry mass", Vector3.up * size.y * .5f, size, wall);
            Box(root, "Stone foundation", new Vector3(0f, .24f, size.z * .5f + .06f),
                new Vector3(size.x + .15f, .48f, .24f), trim);
            Box(root, "Deep cornice", new Vector3(0f, size.y - .18f, size.z * .5f + .18f),
                new Vector3(size.x + .45f, .34f, .5f), trim);
            Box(root, "Roof cap", new Vector3(0f, size.y + .12f, 0f),
                new Vector3(size.x + .65f, .28f, size.z + .65f), WorldMaterial("CeramicRoof"));
            if (japanese)
            {
                Box(root, "Timber dado", new Vector3(0f, 1.1f, size.z * .5f + .08f),
                    new Vector3(size.x, 2.2f, .16f), wood);
                Box(root, "Swept eave", new Vector3(0f, size.y + .45f, size.z * .5f + .65f),
                    new Vector3(size.x + 1.5f, .18f, 1.6f), WorldMaterial("CeramicRoof")).transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);
                Box(root, "Roof ridge", new Vector3(0f, size.y + 1.05f, 0f),
                    new Vector3(size.x + .8f, .32f, .42f), WorldMaterial("CeramicRoof"));
            }
            int bays = Mathf.Clamp(Mathf.FloorToInt(size.x / 4.2f), 3, 16);
            float pitch = size.x / bays;
            for (int bay = 0; bay < bays; bay++)
            {
                float x = -size.x * .5f + pitch * (bay + .5f);
                for (float y = 2.1f; y < size.y - 1f; y += 3.1f)
                {
                    Box(root, "Recessed window frame", new Vector3(x, y, size.z * .5f + .045f),
                        new Vector3(1.32f, 1.82f, .10f), wood);
                    Box(root, "Wavy period glass", new Vector3(x, y + .03f, size.z * .5f + .105f),
                        new Vector3(1.08f, 1.55f, .025f), WorldMaterial("WindowGlass"));
                    Box(root, "Window mullion", new Vector3(x, y, size.z * .5f + .135f),
                        new Vector3(.055f, 1.62f, .06f), wood);
                    Box(root, "Window transom", new Vector3(x, y + .18f, size.z * .5f + .135f),
                        new Vector3(1.12f, .05f, .06f), wood);
                    Box(root, "Projecting stone sill", new Vector3(x, y - .92f, size.z * .5f + .20f),
                        new Vector3(1.55f, .13f, .45f), trim);
                    if ((bay + Mathf.RoundToInt(y)) % 3 == 0)
                    {
                        var shutter = Box(root, "Broken shutter", new Vector3(x + .78f, y - .10f, size.z * .5f + .20f),
                            new Vector3(.36f, 1.58f, .07f), wood);
                        shutter.transform.localRotation = Quaternion.Euler(0f, 24f, -7f);
                    }
                }
                Box(root, "Facade pier", new Vector3(x - pitch * .48f, size.y * .5f, size.z * .5f + .12f),
                    new Vector3(.20f, size.y, .30f), japanese ? wood : trim);
            }
        }

        private static void BuildCampaignGrounding(Transform parent, int stage, int beat, bool interior)
        {
            var contact = AtmosphereMaterial("ContactAO", "decals/contact-ao.png",
                new Color(.02f, .025f, .03f, .72f), false, .5f, 2950);
            var scorch = AtmosphereMaterial("ScorchMark", "decals/scorch-mark.png",
                new Color(.07f, .065f, .055f, .74f), false, .45f, 2960);
            var pocks = AtmosphereMaterial("BulletPocks", "decals/bullet-pock.png",
                new Color(.26f, .25f, .22f, .76f), false, .45f, 2965);
            AtmoQuad(parent, "Player cover contact", new Vector3(0f, .018f, -1.2f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(4.3f, 2f, 1f), contact);
            foreach (int side in new[] { -1, 1 })
            {
                AtmoQuad(parent, "Building base contact", new Vector3(side * 6.1f, .017f, -20f),
                    Quaternion.Euler(90f, 0f, 0f), new Vector3(2.3f, 50f, 1f), contact);
                if (!interior)
                    BuildRubblePile(parent, new Vector3(side * (6.2f + .2f * (beat % 2)), .13f, -11f - beat * 3f - side * 7f),
                        stage * 71 + beat * 13 + side, WorldMaterial("GreyBrick"), WorldMaterial("RedBrick"),
                        WorldMaterial("StoneTrim"), WorldMaterial("InteriorWood"));
            }
            if (!interior)
            {
                BuildBarricade(parent, new Vector3(stage % 2 == 0 ? 6.25f : -6.25f, .12f, -9.5f),
                    stage % 2 == 0 ? 18f : -18f, WorldMaterial("InteriorWood"), WorldMaterial("WroughtIron"));
                foreach (var p in new[] { new Vector3(5.35f, .021f, -17f), new Vector3(-5.55f, .021f, -31f) })
                    AtmoQuad(parent, "Ground blast scar", p, Quaternion.Euler(90f, stage * 17f, 0f),
                        new Vector3(3.4f, 2.5f, 1f), scorch);
            }

            // Only mount wall-damage decals where an actual authored building wall backs the street;
            // never spawn freestanding wall slabs across open intersections, bridges, or courtyards.
            float probeX = interior ? (stage == 7 ? 10.5f : stage == 2 && (beat == 1 || beat == 3) ? 7.5f : 9.5f) : 6.4f;
            float panelY = interior ? 2.1f : 1.8f;
            var routeRoot = parent.parent != null ? parent.parent : parent;
            Physics.SyncTransforms();
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 localStart = new Vector3(side * probeX, panelY, -24f);
                Vector3 worldStart = routeRoot.TransformPoint(localStart);
                Vector3 worldDir = routeRoot.TransformDirection(Vector3.right * side);
                float maxRange = interior ? 4.2f : 5.2f;
                RaycastHit? wallHit = null;
                float bestDist = float.MaxValue;
                foreach (var hit in Physics.RaycastAll(worldStart, worldDir, maxRange, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.transform.IsChildOf(routeRoot)) continue;
                    if (Vector3.Dot(hit.normal, -worldDir) < 0.82f) continue;
                    if (hit.collider.bounds.size.y < 3.2f) continue;
                    if (hit.distance < bestDist) { bestDist = hit.distance; wallHit = hit; }
                }
                if (!wallHit.HasValue) continue;
                Vector3 localHit = routeRoot.InverseTransformPoint(wallHit.Value.point);
                var panel = Group(parent, "Chipped wall section",
                    new Vector3(localHit.x - side * 0.03f, 0f, -24f), -side * 90f);
                AtmoQuad(panel, "Impact pocks", new Vector3(-.65f, panelY + .15f, .025f), Quaternion.identity,
                    new Vector3(2.5f, 2.1f, 1f), pocks);
                AtmoQuad(panel, "Soot bloom", new Vector3(1.25f, panelY - .25f, .030f), Quaternion.identity,
                    new Vector3(2.2f, 2.4f, 1f), scorch);
            }
        }

        private static void BuildOutdoorAtmosphere(Transform parent, int stage, int beat)
        {
            var charred = WorldTint("CampaignCharredWood", "InteriorWood", new Color(.31f, .27f, .23f), .94f);
            var iron = WorldMaterial("WroughtIron");
            var scorch = AtmosphereMaterial("ScorchMark", "decals/scorch-mark.png",
                new Color(.07f, .065f, .055f, .74f), false, .45f, 2960);
            var darkSmoke = AtmosphereMaterial("CampaignDarkSmoke", "vfx/smoke-plume.png",
                new Color(.18f, .19f, .20f, .48f), false, .45f, 3020);
            var warmSmoke = AtmosphereMaterial("CampaignWarmSmoke", "vfx/smoke-plume.png",
                new Color(.58f, .36f, .20f, .34f), false, .3f, 3030);
            var fire = AtmosphereMaterial("CampaignFireCore", "vfx/ember-glow.png",
                new Color(1f, .43f, .10f, .82f), true, .05f, 3055);
            var ember = AtmosphereMaterial("CampaignEmber", "vfx/ember-glow.png",
                new Color(1f, .58f, .19f, .84f), true, 0f, 3060);
            var ray = AtmosphereMaterial(stage == 3 ? "MoonSearchBeam" : "CampaignDustBeam", "vfx/godray-beam.png",
                stage == 3 ? new Color(.66f, .79f, 1f, .075f) : new Color(1f, .86f, .62f, .065f), true, .18f, 3040);
            var fireLights = new List<Light>();
            var intensities = new List<float>();
            var colors = new List<Color>();
            var plumes = new List<Transform>();
            var plumePositions = new List<Vector3>();
            var plumeScales = new List<float>();
            bool night = stage == 3;
            var anchors = new[] { new Vector3(5.85f, .14f, -14.5f), new Vector3(-5.9f, .14f, -29f) };
            for (int i = 0; i < anchors.Length; i++)
            {
                var wreck = Group(parent, "Burning battlefield wreck", anchors[i]);
                Box(wreck, "Charred crate body", new Vector3(0f, .30f, 0f), new Vector3(.92f, .60f, .78f), charred)
                    .transform.localRotation = Quaternion.Euler(9f, 23f + stage * 7f + i * 37f, -16f);
                Box(wreck, "Split timber", new Vector3(.20f, .23f, .22f), new Vector3(1.5f, .12f, .15f), charred)
                    .transform.localRotation = Quaternion.Euler(-8f, -32f + i * 51f, 14f);
                Box(wreck, "Twisted iron strap", new Vector3(-.18f, .25f, -.15f), new Vector3(1.15f, .045f, .12f), iron)
                    .transform.localRotation = Quaternion.Euler(12f, 38f, -19f);
                AtmoQuad(wreck, "Wreck contact and soot", new Vector3(0f, .012f, 0f), Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(3.1f, 3.1f, 1f), scorch);
                AtmoQuad(wreck, "Restrained flame core", new Vector3(0f, .30f, 0f), Quaternion.identity,
                    Vector3.one * 1.25f, fire, false, CrossPlumeMesh());
                var lightGo = new GameObject("CampaignPointLight_" + i);
                lightGo.transform.SetParent(wreck, false);
                lightGo.transform.localPosition = new Vector3(i == 0 ? -.3f : .3f, 1.25f, 0f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.bounceIntensity = 0f;
                light.color = night ? new Color(1f, .58f, .26f) : new Color(1f, .43f, .15f);
                light.intensity = night ? 3.4f : stage == 12 || stage == 15 ? 2.4f : 1.9f;
                light.range = night ? 17f : 11.5f;
                fireLights.Add(light); intensities.Add(light.intensity); colors.Add(light.color);
                for (int layer = 0; layer < 2; layer++)
                {
                    Vector3 p = anchors[i] + new Vector3(0f, .75f + layer * 1.35f, 0f);
                    float scale = 2f + layer * .75f;
                    var plume = AtmoQuad(parent, "Rising fire smoke", p, Quaternion.identity, Vector3.one * scale,
                        layer == 0 ? warmSmoke : darkSmoke, false, CrossPlumeMesh());
                    plumes.Add(plume.transform); plumePositions.Add(p); plumeScales.Add(scale);
                }
            }
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = new Vector3(i == 0 ? -15f : 14f, 5.2f + i, -48f - i * 6f);
                float scale = 7f + i * 1.2f;
                var plume = AtmoQuad(parent, "District skyline smoke", p, Quaternion.identity, Vector3.one * scale,
                    darkSmoke, false, CrossPlumeMesh());
                plumes.Add(plume.transform); plumePositions.Add(p); plumeScales.Add(scale);
            }
            AtmoQuad(parent, "Side-window dust shaft", new Vector3(-6.1f, 5.3f, -21f),
                Quaternion.Euler(12f, 20f, -32f), new Vector3(3.8f, 10.5f, 1f), ray);
            AtmoQuad(parent, "Crossing searchlight shaft", new Vector3(7.2f, 5.8f, -32f),
                Quaternion.Euler(-8f, -24f, 27f), new Vector3(3.4f, 11f, 1f), ray);
            const int emberCount = 16;
            var embers = new Transform[emberCount];
            var origins = new Vector3[emberCount];
            var bounds = new Vector3[emberCount];
            for (int i = 0; i < emberCount; i++)
            {
                Vector3 p = anchors[i % 2] + new Vector3((Noise(i, stage, 1) - .5f) * 2.8f,
                    .35f + Noise(i, beat, 2) * .65f, (Noise(i, stage + beat, 3) - .5f) * 3.4f);
                embers[i] = AtmoQuad(parent, "Bounded drifting ember", p, Quaternion.identity, Vector3.one * .025f,
                    ember, false).transform;
                origins[i] = p; bounds[i] = new Vector3(.65f, 2.8f + i % 3 * .4f, .8f);
            }
            AttachAtmosphere(parent, fireLights, intensities, colors, plumes, plumePositions, plumeScales, embers, origins, bounds);
        }

        private static void BuildInteriorAtmosphere(Transform parent, int stage, int beat)
        {
            float ceiling = stage == 7 ? 10.8f : stage == 2 && beat == 0 ? 8.3f : stage == 2 && beat == 2 ? 10f : 5.8f;
            float lampY = ceiling - 1.4f;
            var brass = WorldMaterial("AgedBrass");
            var wood = WorldMaterial("InteriorWood");
            var lampMat = WorldTint("WarmLampGlass", "WindowGlass", new Color(1f, .78f, .42f), .24f);
            var ray = AtmosphereMaterial("InteriorWindowBeam", "vfx/godray-beam.png",
                new Color(1f, .87f, .63f, .075f), true, .12f, 3040);
            var dustMat = AtmosphereMaterial("InteriorDust", "vfx/ember-glow.png",
                new Color(.90f, .84f, .70f, .24f), false, .25f, 3050);
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -4.8f : 4.8f, z = i == 0 ? -12f : -30f;
                Beam(parent, "Lamp suspension", new Vector3(x, lampY + .35f, z), new Vector3(x, ceiling, z), .045f, brass);
                CampaignCylinder(parent, "Spun brass chandelier", new Vector3(x, lampY + .22f, z), .52f, .14f, brass);
                for (int arm = 0; arm < 6; arm++)
                {
                    float angle = arm * Mathf.PI / 3f;
                    Vector3 p = new Vector3(x + Mathf.Cos(angle) * .48f, lampY, z + Mathf.Sin(angle) * .48f);
                    Beam(parent, "Chandelier arm", new Vector3(x, lampY + .12f, z), p, .035f, brass);
                    Round(parent, "Frosted lamp globe", p, new Vector3(.24f, .32f, .24f), lampMat);
                }
                var lightGo = new GameObject("InteriorPointLight_" + i);
                lightGo.transform.SetParent(parent, false);
                lightGo.transform.localPosition = new Vector3(x, lampY - .12f, z);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point; light.shadows = LightShadows.None; light.bounceIntensity = 0f;
                light.color = stage == 11 && i == 0 ? new Color(.66f, .88f, .80f) : new Color(1f, .76f, .45f);
                light.intensity = stage == 11 ? 2.6f : 3.0f;
                light.range = stage == 7 ? 20f : 17f;
                Box(parent, "Ceiling lamp mounting rose", new Vector3(x, ceiling + .02f, z), new Vector3(.55f, .08f, .55f), wood);
            }
            AtmoQuad(parent, "High-window shaft left", new Vector3(-6.2f, 4.4f, -17f),
                Quaternion.Euler(12f, 18f, -36f), new Vector3(3.8f, 8.8f, 1f), ray);
            AtmoQuad(parent, "High-window shaft right", new Vector3(6.4f, 4.8f, -32f),
                Quaternion.Euler(-8f, -18f, 31f), new Vector3(3.5f, 9.2f, 1f), ray);
            const int dustCount = 16;
            var dust = new Transform[dustCount];
            var origins = new Vector3[dustCount];
            var bounds = new Vector3[dustCount];
            for (int i = 0; i < dustCount; i++)
            {
                Vector3 p = new Vector3(i % 2 == 0 ? -5.3f : 5.3f, .7f + Noise(i, stage, 1) * 2.2f,
                    -10f - Noise(i, beat, 2) * 27f);
                dust[i] = AtmoQuad(parent, "Sunlit dust mote", p, Quaternion.identity, Vector3.one * .018f,
                    dustMat, false).transform;
                origins[i] = p; bounds[i] = new Vector3(.45f, 1.4f, .55f);
            }
            AttachAtmosphere(parent, new List<Light>(), new List<float>(), new List<Color>(),
                new List<Transform>(), new List<Vector3>(), new List<float>(), dust, origins, bounds);
        }

        private static void AttachAtmosphere(Transform parent, List<Light> lights, List<float> intensities,
            List<Color> colors, List<Transform> plumes, List<Vector3> plumePositions, List<float> plumeScales,
            Transform[] motes, Vector3[] origins, Vector3[] bounds)
        {
            var atmo = parent.gameObject.AddComponent<ShanghaiBattleAtmosphere>();
            atmo.FireLights = lights.ToArray(); atmo.BaseLightIntensities = intensities.ToArray(); atmo.BaseLightColors = colors.ToArray();
            atmo.SmokePlumes = plumes.ToArray(); atmo.SmokeBasePositions = plumePositions.ToArray(); atmo.SmokeBaseScales = plumeScales.ToArray();
            atmo.Embers = motes; atmo.EmberOrigins = origins; atmo.EmberBounds = bounds;
        }

        private static GameObject CampaignCylinder(Transform parent, string name, Vector3 position,
            float radius, float height, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name; go.transform.SetParent(parent, false); go.transform.localPosition = position;
            go.transform.localScale = new Vector3(radius * 2f, height * .5f, radius * 2f);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            StageDetails?.Add(go.GetComponent<MeshFilter>()); SetStatic(go, true);
            return go;
        }

        private static void BuildBankExteriorDetails(Transform parent, int beat)
        {
            var stone = WorldMaterial("BankMarble");
            var iron = WorldMaterial("WroughtIron");
            var rubber = WorldTint("WreckRubber", "LeatherGear", new Color(.18f, .19f, .19f), .94f);
            var carPaint = WorldTint("BlastedCarPaint", "StoneTrim", new Color(.28f, .33f, .31f), .62f);
            var chrome = WorldMaterial("GunSteel");
            var wreck = Group(parent, "Bank roadblock wreck", new Vector3(6.8f, .02f, beat == 1 ? -20f : -31f), 20f);
            Box(wreck, "Crushed chassis", new Vector3(0f, .44f, 0f), new Vector3(1.74f, .28f, 3.95f), iron);
            Box(wreck, "Lower body shell", new Vector3(0f, .70f, .08f), new Vector3(1.66f, .40f, 3.65f), carPaint);
            Box(wreck, "Buckled hood", new Vector3(0f, .86f, -1.18f), new Vector3(1.38f, .24f, 1.32f), carPaint)
                .transform.localRotation = Quaternion.Euler(-7f, 0f, 4f);
            Box(wreck, "Collapsed cabin", new Vector3(0f, 1.18f, .36f), new Vector3(1.48f, .58f, 1.62f), carPaint)
                .transform.localRotation = Quaternion.Euler(4f, 0f, -5f);
            Box(wreck, "Radiator grille", new Vector3(0f, .68f, -1.92f), new Vector3(.62f, .48f, .08f), chrome);
            Box(wreck, "Front bumper", new Vector3(0f, .36f, -2.02f), new Vector3(1.68f, .09f, .08f), chrome);
            foreach (int side in new[] { -1, 1 })
            {
                Box(wreck, "Running board", new Vector3(side * .88f, .34f, .05f), new Vector3(.22f, .06f, 1.48f), iron);
                foreach (float z in new[] { -1.24f, 1.24f })
                {
                    Box(wreck, "Wheel arch fender", new Vector3(side * .84f, .74f, z), new Vector3(.28f, .10f, .86f), carPaint);
                    var wheel = CampaignCylinder(wreck, "Road wheel with hub", new Vector3(side * .86f, .37f, z), .36f, .18f, rubber);
                    wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    var hub = CampaignCylinder(wreck, "Steel wheel hub", new Vector3(side * .965f, .37f, z), .17f, .025f, chrome);
                    hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }
            for (int i = 0; i < 14; i++)
                Box(parent, "Bank impact spall", new Vector3(i % 2 == 0 ? -7.2f : 7.4f, .06f + Noise(i, beat, 1) * .15f,
                    -34f + Noise(i, beat, 2) * 7f), new Vector3(.12f + Noise(i, 2, 3) * .25f, .10f, .18f), stone)
                    .transform.localRotation = Quaternion.Euler(i * 7f, i * 31f, i * 11f);
            ModernSandbagCover(parent, "Bank entrance flank", new Vector3(-6.5f, .12f, -36f), new Vector3(2.7f, .78f, .65f));
        }

        private static void BuildBankInteriorDetails(Transform parent, int beat)
        {
            var marble = WorldMaterial("BankMarble");
            var brass = WorldMaterial("AgedBrass");
            var wood = WorldMaterial("InteriorWood");
            foreach (int side in new[] { -1, 1 })
            {
                Box(parent, "Marble dado cap", new Vector3(side * (beat == 1 || beat == 3 ? 9.65f : 11.65f), 1.55f, -15f),
                    new Vector3(.16f, .13f, 58f), marble);
                for (float z = 6f; z >= -38f; z -= 11f)
                    Box(parent, "Fallen plaster and marble", new Vector3(side * 6.4f, .08f, z),
                        new Vector3(.65f, .13f, .45f), marble).transform.localRotation = Quaternion.Euler(4f, z * 13f, 9f);
            }
            if (beat == 3)
            {
                var vault = Group(parent, "Vault precision hardware", new Vector3(-5.2f, 0f, -41.1f), -22f);
                for (int bolt = 0; bolt < 16; bolt++)
                {
                    float a = bolt * Mathf.PI / 8f;
                    var pin = CampaignCylinder(vault, "Radial locking bolt", new Vector3(Mathf.Cos(a) * 2.15f,
                        2.8f + Mathf.Sin(a) * 2.15f, .72f), .075f, .20f, bolt % 2 == 0 ? brass : WorldMaterial("GunSteel"));
                    pin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
                for (int spoke = 0; spoke < 8; spoke++)
                {
                    float a = spoke * Mathf.PI / 4f;
                    Round(vault, "Machined spoke grip", new Vector3(Mathf.Cos(a) * 1.88f, 2.8f + Mathf.Sin(a) * 1.88f, .91f),
                        new Vector3(.22f, .22f, .18f), brass);
                }
            }
            if (beat == 1)
                Box(parent, "Broken teller screen rail", new Vector3(6.1f, .18f, -15f), new Vector3(2.2f, .12f, .12f), wood)
                    .transform.localRotation = Quaternion.Euler(8f, 27f, 16f);
        }

        private static void BuildDockDetails(Transform parent, int beat)
        {
            var iron = WorldMaterial("WroughtIron");
            var rope = WorldTint("HempMooringRope", "BurlapSack", new Color(.63f, .55f, .39f), .96f);
            foreach (float z in new[] { 4f, -10f, -24f, -38f })
            {
                CampaignCylinder(parent, "Cast mooring bollard", new Vector3(8.9f, .40f, z), .20f, .8f, iron);
                Box(parent, "Bollard crossbar", new Vector3(8.9f, .70f, z), new Vector3(.68f, .14f, .16f), iron);
                for (int ring = 0; ring < 3; ring++)
                {
                    var coil = CampaignCylinder(parent, "Coiled mooring rope", new Vector3(8.15f, .035f + ring * .025f, z + .35f),
                        .32f - ring * .055f, .018f, rope);
                }
            }
            BuildBarricade(parent, new Vector3(-6.2f, .12f, -18f), 12f, WorldMaterial("InteriorWood"), iron);
            if (beat == 2)
            {
                BuildWarehouseGable(parent, 24f, 6.20f, 8.10f, new Vector3(0f, 0f, -45.98f));
                Box(parent, "Warehouse sealed ridge cap", new Vector3(0f, 7.62f, -45.88f),
                    new Vector3(4.5f, .36f, .55f), WorldMaterial("CeramicRoof"));
                Box(parent, "Continuous warehouse ridge closure", new Vector3(0f, 7.72f, -14f),
                    new Vector3(2.20f, .44f, 64f), WorldMaterial("CeramicRoof"));
            }
        }

        private static void BuildWarehouseGable(Transform parent, float width, float eaveY, float peakY, Vector3 position)
        {
            var mesh = CachedDetailMesh("WarehouseClosedGable_24m", () =>
            {
                var m = new Mesh();
                m.SetVertices(new[]
                {
                    new Vector3(-width * .5f, eaveY, 0f), new Vector3(width * .5f, eaveY, 0f), new Vector3(0f, peakY, 0f),
                    new Vector3(-width * .5f, eaveY, -.025f), new Vector3(width * .5f, eaveY, -.025f), new Vector3(0f, peakY, -.025f),
                });
                m.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(width, 0f), new Vector2(width * .5f, peakY - eaveY),
                    new Vector2(0f, 0f), new Vector2(width, 0f), new Vector2(width * .5f, peakY - eaveY) });
                m.SetTriangles(new[] { 0, 2, 1, 0, 1, 2, 3, 4, 5, 3, 5, 4 }, 0);
                m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
                return m;
            });
            DetailMesh(parent, "Closed warehouse gable", mesh, WorldMaterial("RedBrick"), position);
        }

        private static void BuildOutpostDetails(Transform parent, int beat)
        {
            foreach (int side in new[] { -1, 1 })
                ModernSandbagCover(parent, "Outpost stitched sandbag flank", new Vector3(side * 6.6f, .12f, -18f - beat * 3f),
                    new Vector3(2.8f, .82f, .72f));
            BuildBarricade(parent, new Vector3(6.4f, .12f, -32f), -24f, WorldMaterial("InteriorWood"), WorldMaterial("WroughtIron"));
            for (int i = 0; i < 12; i++)
                Box(parent, "Spent brass cartridge", new Vector3(-2.2f + i * .32f, .025f, -.35f - Noise(i, beat, 2) * .55f),
                    new Vector3(.014f, .014f, .048f), WorldMaterial("AgedBrass")).transform.localRotation = Quaternion.Euler(0f, i * 47f, 0f);
        }

        private static void BuildRacecourseDetails(Transform parent, int beat)
        {
            var iron = WorldMaterial("WroughtIron");
            var wood = WorldMaterial("InteriorWood");
            var cloth = WorldTint("RacecourseCanvas", "BurlapSack", new Color(.72f, .67f, .52f), .94f);
            for (int i = 0; i < 7; i++)
            {
                float z = 5f - i * 7f;
                Box(parent, "Race rail upright", new Vector3(6.4f, .74f, z), new Vector3(.12f, 1.48f, .12f), wood);
                Box(parent, "Race rail top", new Vector3(6.4f, 1.35f, z - 2.8f), new Vector3(.10f, .12f, 5.6f), wood);
            }
            if (beat == 2 || beat == 3)
            {
                Box(parent, "Racecourse score frame", new Vector3(6.8f, 4.1f, -37f), new Vector3(4.8f, 2.4f, .18f), wood);
                for (int i = 0; i < 5; i++)
                    Box(parent, "Scoreboard number slat", new Vector3(5.1f + i * .82f, 4.1f, -36.87f),
                        new Vector3(.54f, 1.5f, .04f), WorldMaterial("AgedBrass"));
                for (int i = 0; i < 4; i++)
                    Box(parent, "Torn grandstand canvas", new Vector3(-7.4f, 6.8f - i * .13f, -5f - i * 9f),
                        new Vector3(2.6f, .04f, 5.2f), cloth).transform.localRotation = Quaternion.Euler(0f, 0f, -8f + i * 3f);
            }
            BuildBarricade(parent, new Vector3(-6.2f, .12f, -27f), 20f, wood, iron);
        }

        private static void BuildFactoryDetails(Transform parent, int beat)
        {
            var iron = WorldMaterial("WroughtIron");
            var steel = WorldMaterial("GunSteel");
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 7.4f;
                CampaignCylinder(parent, "Riveted factory receiver", new Vector3(x, 1.25f, -20f - beat * 2f), .85f, 2.5f, iron);
                for (int band = 0; band < 4; band++)
                    CampaignCylinder(parent, "Receiver hoop", new Vector3(x, .35f + band * .62f, -20f - beat * 2f), .89f, .07f, steel);
                Beam(parent, "Industrial steam main", new Vector3(x, 2.45f, -20f - beat * 2f),
                    new Vector3(x, 4.5f, -27f), .20f, iron);
                for (int z = 0; z < 5; z++)
                {
                    Box(parent, "Wire fence post", new Vector3(side * 6.2f, 1.25f, -4f - z * 7f),
                        new Vector3(.08f, 2.5f, .08f), iron);
                    Beam(parent, "Fence diagonal tension wire", new Vector3(side * 6.2f, .25f, -4f - z * 7f),
                        new Vector3(side * 6.2f, 2.35f, -9f - z * 7f), .018f, steel);
                }
            }
        }

        private static void BuildChurchDetails(Transform parent, int beat)
        {
            if (beat == 2)
            {
                var colors = new[]
                {
                    WorldTint("StainedGlassRuby", "WindowGlass", new Color(.52f, .12f, .10f), .20f),
                    WorldTint("StainedGlassBlue", "WindowGlass", new Color(.12f, .30f, .52f), .20f),
                    WorldTint("StainedGlassAmber", "WindowGlass", new Color(.70f, .48f, .14f), .20f),
                };
                foreach (int side in new[] { -1, 1 }) for (int z = 0; z < 5; z++) for (int pane = 0; pane < 3; pane++)
                    Box(parent, "Surviving stained-glass pane", new Vector3(side * 12.64f, 7.2f + pane * .82f, 5f - z * 10f),
                        new Vector3(.025f, .68f, 2.5f), colors[(z + pane) % colors.Length]);
                foreach (int side in new[] { -1, 1 }) for (int row = 0; row < 3; row++)
                {
                    var broken = Box(parent, "Blasted pew timber", new Vector3(side * 7.2f, .18f, -9f - row * 8f),
                        new Vector3(2.8f, .14f, .25f), WorldMaterial("InteriorWood"));
                    broken.transform.localRotation = Quaternion.Euler(7f, side * (24f + row * 13f), 11f);
                }
            }
            else
            {
                ModernSandbagCover(parent, "Church square stitched defense", new Vector3(6.6f, .12f, -33f),
                    new Vector3(3.0f, .85f, .75f));
                BuildBarricade(parent, new Vector3(-6.4f, .12f, -18f), -20f,
                    WorldMaterial("InteriorWood"), WorldMaterial("WroughtIron"));
            }
        }

        private static void BuildBridgeDetails(Transform parent, int beat)
        {
            var iron = WorldMaterial("WroughtIron");
            var steel = WorldMaterial("GunSteel");
            float bridgeOffset = new[] { -48f, -32f, 0f, 54f }[beat];
            // Attach every plate to an authored RivetedBridgePost; no freestanding truss detail.
            for (float z = -10f; z >= -34f; z -= 4f)
                foreach (int side in new[] { -1, 1 })
                {
                    float worldZ = bridgeOffset + z;
                    Box(parent, "Riveted truss gusset", new Vector3(side * 6.01f, 1.85f, worldZ),
                        new Vector3(.08f, 1.05f, .95f), iron);
                    for (int rivet = 0; rivet < 6; rivet++)
                        Round(parent, "Bridge rivet head", new Vector3(side * 5.95f, 1.52f + rivet % 3 * .32f,
                            worldZ - .28f + rivet / 3 * .56f), new Vector3(.055f, .055f, .055f), steel);
                }
            if (beat == 2)
                for (float z = 8f; z >= -40f; z -= 8f)
                    foreach (int side in new[] { -1, 1 })
                    {
                        Box(parent, "Overhead portal gusset", new Vector3(side * 6.04f, 6.16f, z),
                            new Vector3(.08f, .72f, .95f), iron);
                        for (int rivet = 0; rivet < 4; rivet++)
                            Round(parent, "Portal rivet head", new Vector3(side * 5.98f, 5.94f + rivet % 2 * .38f,
                                z - .25f + rivet / 2 * .50f), new Vector3(.05f, .05f, .05f), steel);
                    }
            ModernSandbagCover(parent, "Bridgehead layered sandbags", new Vector3(-6.4f, .12f, -21f),
                new Vector3(3.2f, .90f, .72f));
        }

        private static void BuildEmbassyDetails(Transform parent, int beat)
        {
            var iron = WorldMaterial("WroughtIron");
            var stone = WorldMaterial("BankMarble");
            foreach (int side in new[] { -1, 1 })
            {
                for (int i = 0; i < 14; i++)
                {
                    float z = 8f - i * 3.4f;
                    Box(parent, "Embassy fence spear", new Vector3(side * 6.7f, 1.35f, z),
                        new Vector3(.055f, 2.7f, .055f), iron);
                    Round(parent, "Cast spear finial", new Vector3(side * 6.7f, 2.78f, z),
                        new Vector3(.13f, .24f, .13f), iron);
                }
                Box(parent, "Consular gate pier cap", new Vector3(side * 7.2f, 4.9f, -39.5f),
                    new Vector3(1.65f, .24f, 1.65f), stone);
                Box(parent, "Garden path edging", new Vector3(side * 5.6f, .08f, -18f),
                    new Vector3(.24f, .16f, 48f), stone);
            }
        }

        private static void BuildResidenceTrainingDetails(Transform parent, int beat)
        {
            var wood = WorldMaterial("InteriorWood");
            var paper = WorldTint("ResidenceLanternPaper", "AgedPlaster", new Color(.94f, .62f, .30f), .82f);
            var iron = WorldMaterial("WroughtIron");
            foreach (int side in new[] { -1, 1 }) for (int i = 0; i < 4; i++)
            {
                float x = side * 6.2f, z = 2f - i * 11f;
                // Grounded timber lantern post so brackets never float inside open courtyards.
                Box(parent, "Lantern timber post", new Vector3(x + side * .35f, 1.62f, z), new Vector3(.14f, 3.24f, .14f), wood);
                Box(parent, "Lantern timber bracket", new Vector3(x, 3.15f, z), new Vector3(.8f, .08f, .08f), wood);
                Round(parent, "Warm paper lantern", new Vector3(x - side * .32f, 2.65f, z), new Vector3(.46f, .66f, .46f), paper);
                Beam(parent, "Residence lantern suspension", new Vector3(x - side * .32f, 3.15f, z),
                    new Vector3(x - side * .32f, 2.97f, z), .025f, iron);
                Box(parent, "Lantern iron ribs", new Vector3(x - side * .32f, 2.65f, z), new Vector3(.48f, .035f, .48f), iron);
            }
            if (beat >= 2)
            {
                for (int rack = 0; rack < 3; rack++)
                {
                    var root = Group(parent, "Shin-ryu weapon rack", new Vector3(rack % 2 == 0 ? -6.3f : 6.3f, 0f, -9f - rack * 10f));
                    foreach (int side in new[] { -1, 1 })
                        Box(root, "Rack upright", new Vector3(side * .8f, .8f, 0f), new Vector3(.10f, 1.6f, .12f), wood);
                    for (int blade = 0; blade < 3; blade++)
                    {
                        Box(root, "Lacquered scabbard", new Vector3(-.55f + blade * .55f, .85f, 0f),
                            new Vector3(.055f, 1.55f, .07f), iron).transform.localRotation = Quaternion.Euler(0f, 0f, -13f + blade * 13f);
                        Box(root, "Wrapped sword handle", new Vector3(-.68f + blade * .55f, 1.62f, 0f),
                            new Vector3(.075f, .30f, .08f), WorldMaterial("LeatherGear"));
                    }
                }
            }
        }

        private static void BuildLaboratoryDetails(Transform parent, int beat)
        {
            if (beat != 2) return;
            var iron = WorldMaterial("WroughtIron");
            var glass = WorldMaterial("WindowGlass");
            var tile = WorldMaterial("LaboratoryTile");
            for (int i = 0; i < 4; i++)
            {
                float z = 2f - i * 10f;
                CampaignCylinder(parent, "Riveted specimen tank", new Vector3(6.5f, 1.25f, z), .55f, 2.5f, iron);
                CampaignCylinder(parent, "Glass inspection chamber", new Vector3(6.5f, 1.45f, z), .47f, 1.25f, glass);
                Beam(parent, "Laboratory gas conduit", new Vector3(6.5f, 2.5f, z), new Vector3(10.8f, 3.4f, z), .075f, iron);
                Box(parent, "Stained ceramic splashback", new Vector3(10.65f, 1.4f, z), new Vector3(.08f, 2.8f, 3.8f), tile);
            }
        }

        private static void BuildPursuitDetails(Transform parent, int beat)
        {
            var wood = WorldMaterial("InteriorWood");
            var iron = WorldMaterial("WroughtIron");
            for (int i = 0; i < 5; i++)
            {
                float z = 8f - i * 12f;
                Box(parent, "Pursuit splintered roadside plank", new Vector3(i % 2 == 0 ? -6f : 6f, .28f, z),
                    new Vector3(2.4f, .13f, .20f), wood).transform.localRotation = Quaternion.Euler(12f, i * 33f, -18f);
                Beam(parent, "Sagging pursuit telegraph wire", new Vector3(-8f, 7.8f, z), new Vector3(8f, 7.1f, z - 5f), .018f, iron);
            }
            BuildBarricade(parent, new Vector3(6.3f, .12f, -28f), 30f, wood, iron);
        }

        private static void BuildTownDetails(Transform parent, int beat)
        {
            var wood = WorldMaterial("InteriorWood");
            var iron = WorldMaterial("WroughtIron");
            var cart = Group(parent, "Abandoned Jiangnan handcart", new Vector3(6.5f, 0f, -20f), -18f);
            Box(cart, "Cart bed", new Vector3(0f, .62f, 0f), new Vector3(1.5f, .18f, 2.4f), wood);
            foreach (int side in new[] { -1, 1 })
            {
                var wheel = CampaignCylinder(cart, "Wooden cart wheel", new Vector3(side * .90f, .55f, 0f), .55f, .12f, wood);
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                for (int spoke = 0; spoke < 8; spoke++)
                {
                    float a = spoke * Mathf.PI / 4f;
                    Beam(cart, "Cart wheel spoke", new Vector3(side * .97f, .55f, 0f),
                        new Vector3(side * .97f, .55f + Mathf.Cos(a) * .49f, Mathf.Sin(a) * .49f), .035f, iron);
                }
                Beam(cart, "Cart handle", new Vector3(side * .55f, .62f, .8f), new Vector3(side * .55f, .42f, 3.1f), .10f, wood);
            }
            ModernSandbagCover(parent, "Town ninja position", new Vector3(-6.5f, .12f, -31f), new Vector3(2.9f, .82f, .68f));
        }

        private static void BuildHeadquartersDetails(Transform parent, int beat)
        {
            var stone = WorldMaterial("BankMarble");
            var trim = WorldMaterial("StoneTrim");
            var iron = WorldMaterial("WroughtIron");
            var brass = WorldMaterial("AgedBrass");
            var banner = WorldTint("HeadquartersBanner", "BurlapSack", new Color(.36f, .10f, .09f), .94f);
            foreach (int side in new[] { -1, 1 })
            {
                for (int i = 0; i < 3; i++)
                {
                    float z = -13f - i * 9f;
                    // Stepped neo-classical stone pier with proper molded capital and suspended command banner
                    Box(parent, "Headquarters column plinth", new Vector3(side * 6.4f, .24f, z),
                        new Vector3(1.18f, .48f, 1.18f), stone);
                    Box(parent, "Column base molding", new Vector3(side * 6.4f, .54f, z),
                        new Vector3(.88f, .12f, .88f), trim);
                    Box(parent, "Column chipped edge", new Vector3(side * 6.4f, 2.22f, z),
                        new Vector3(.62f, 3.24f, .62f), stone);
                    Box(parent, "Column capital neck", new Vector3(side * 6.4f, 3.88f, z),
                        new Vector3(.82f, .12f, .82f), trim);
                    Box(parent, "Column capital cap", new Vector3(side * 6.4f, 4.02f, z),
                        new Vector3(1.02f, .18f, 1.02f), stone);
                    // Wrought-iron bracket & weighted crimson pennant hanging cleanly BELOW the capital
                    float bx = side * 6.02f;
                    Box(parent, "Banner iron bracket", new Vector3(side * 6.12f, 3.50f, z),
                        new Vector3(.36f, .05f, .92f), iron);
                    Box(parent, "Banner top brass rod", new Vector3(bx, 3.45f, z),
                        new Vector3(.05f, .05f, .88f), brass);
                    Box(parent, "Torn command banner", new Vector3(bx, 2.58f, z),
                        new Vector3(.032f, 1.66f, .76f), banner);
                    Box(parent, "Banner gold trim", new Vector3(bx - side * 0.018f, 2.58f, z),
                        new Vector3(.012f, 1.56f, .07f), brass);
                    Box(parent, "Banner bottom weight", new Vector3(bx, 1.73f, z),
                        new Vector3(.045f, .05f, .80f), brass);
                }
                BuildBarricade(parent, new Vector3(side * 6.5f, .12f, -36f), side * 25f,
                    WorldMaterial("InteriorWood"), iron);
            }
        }

        private static void BuildResidenceDetails(Transform parent, int beat)
        {
            var wood = WorldMaterial("InteriorWood");
            var paper = WorldTint("ResidenceShojiGlow", "AgedPlaster", new Color(.96f, .88f, .66f), .84f);
            foreach (int side in new[] { -1, 1 }) for (int i = 0; i < 5; i++)
            {
                float z = 6f - i * 10f;
                Box(parent, "Residence shoji backing", new Vector3(side * 7.2f, 1.8f, z), new Vector3(.06f, 2.8f, 3.4f), paper);
                for (int bar = 0; bar < 5; bar++)
                    Box(parent, "Shoji timber lattice", new Vector3(side * 7.15f, .5f + bar * .62f, z),
                        new Vector3(.08f, .045f, 3.45f), wood);
                Round(parent, "Stone garden lantern", new Vector3(side * 6.1f, .65f, z - 2f),
                    new Vector3(.55f, 1.3f, .55f), WorldMaterial("StoneTrim"));
            }
        }

        private static void BuildDuelRefinement(Transform room)
        {
            var timber = WorldMaterial("InteriorWood");
            var brass = WorldMaterial("AgedBrass");
            var lamp = WorldTint("DuelWarmLamp", "WindowGlass", new Color(1f, .78f, .43f), .30f);
            var contact = AtmosphereMaterial("ContactAO", "decals/contact-ao.png",
                new Color(.02f, .025f, .03f, .72f), false, .5f, 2950);
            // The original TatamiFloor and its collider are untouched. Detail stays at the walls and ceiling.
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 4.9f;
                AtmoQuad(room, "Low table contact only", new Vector3(side * 4.4f, .022f, -6f),
                    Quaternion.Euler(90f, 0f, 0f), new Vector3(2.8f, 1.9f, 1f), contact);
                CampaignCylinder(room, "Duel hanging lamp shade", new Vector3(x, 2.75f, -4f), .42f, .25f, brass);
                Round(room, "Duel opal lamp", new Vector3(x, 2.58f, -4f), new Vector3(.34f, .42f, .34f), lamp);
                Beam(room, "Duel lamp suspension", new Vector3(x, 2.9f, -4f), new Vector3(x, 3.48f, -4f), .035f, brass);
                var lightGo = new GameObject("DuelWarmPoint_" + side);
                lightGo.transform.SetParent(room, false); lightGo.transform.localPosition = new Vector3(x, 2.45f, -4f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point; light.color = new Color(1f, .78f, .50f);
                light.intensity = 2.4f; light.range = 10f; light.shadows = LightShadows.None; light.bounceIntensity = 0f;
                for (int z = 2; z >= -10; z -= 3)
                    Box(room, "Shoji vertical kumiko", new Vector3(side * 6.76f, 1.65f, z),
                        new Vector3(.06f, 2.72f, .045f), timber);
            }
        }
    }
}
#endif
