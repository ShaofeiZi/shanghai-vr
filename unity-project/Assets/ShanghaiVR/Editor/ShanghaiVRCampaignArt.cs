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
            bool interior = stage == 2 || stage == 7 && beat == 2 || stage == 11 && beat == 2 || stage == 3 && beat == 2;
            if (stage == 0)
            {
                // Preserve the authored Huangpu treatment, adding only distant rear/side closure for true 360 views.
                BuildCampaignPerimeter(slice, stage, beat);
                BuildShanghaiSkyline(slice, stage, beat);
                BuildStreetFacadeDepth(slice, stage, beat);
                return;
            }
            bool finalCourt = stage == 15 && beat == 3;
            if (!interior)
            {
                BuildCampaignPerimeter(slice, stage, beat);
                BuildShanghaiSkyline(slice, stage, beat);
                if (stage != 5 || beat != 0) BuildStreetFacadeDepth(slice, stage, beat);
            }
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

        private static void BuildShanghaiSkyline(Transform parent, int stage, int beat)
        {
            float baseY = stage == 5 && beat == 0 ? -8f : 0f;
            var granite = WorldTint("SkylineGranite", "StoneTrim", new Color(.43f, .46f, .44f), .91f);
            var darkBrick = WorldTint("SkylineDarkBrick", "GreyBrick", new Color(.29f, .31f, .30f), .95f);
            var redBrick = WorldTint("SkylineRedBrick", "RedBrick", new Color(.43f, .29f, .24f), .94f);
            var slate = WorldTint("SkylineSlate", "CeramicRoof", new Color(.18f, .22f, .24f), .91f);
            var iron = WorldMaterial("WroughtIron");
            var bronze = WorldTint("SkylineBronze", "AgedBrass", new Color(.34f, .25f, .13f), .63f);
            var copper = WorldTint("SassoonCopperPatina", "CeramicRoof", new Color(.17f, .39f, .32f), .74f);
            var tankWood = WorldTint("SkylineTankStaves", "WoodShutter", new Color(.38f, .31f, .23f), .93f);
            var heights = new[] { 14f, 19f, 23f, 16f, 21f, 15f, 25f, 18f, 22f };

            // A continuous, stepped rear layer: every roof remains within the authored -64..-82 m backdrop zone.
            for (int i = 0; i < 9; i++)
            {
                float height = heights[(i + stage + beat) % heights.Length];
                float width = 8.6f + Noise(i, stage, beat) * .8f;
                float mainHeight = height - 1.55f;
                var root = Group(parent, "1937 stepped tenement silhouette",
                    new Vector3(-40f + i * 10f, baseY, -79f - i % 2 * 1.5f));
                var masonry = i % 3 == 0 ? redBrick : darkBrick;
                Box(root, "Dark brick tenement mass", Vector3.up * mainHeight * .5f,
                    new Vector3(width, mainHeight, 3f), masonry);
                Box(root, "Stepped slate setback", new Vector3(0f, height - 1f, 0f),
                    new Vector3(width * .72f, 1.1f, 2.65f), slate);
                Box(root, "Roofline crown", new Vector3(0f, height - .225f, 0f),
                    new Vector3(width * .43f, .45f, 2.2f), masonry);
                foreach (float grooveX in new[] { -.24f, .24f })
                    Box(root, "Distant vertical facade shadow", new Vector3(width * grooveX, mainHeight * .54f, 1.515f),
                        new Vector3(.32f, mainHeight * .67f, .035f), slate);
            }

            // 江海关钟楼: granite setbacks, luminous amber dial, bronze pyramid and needle; total height 28 m.
            var customs = Group(parent, "江海关钟楼 Customs House 1937", new Vector3(-18f, baseY, -76.2f));
            Box(customs, "Customs granite shaft", new Vector3(0f, 8.5f, 0f), new Vector3(5.8f, 17f, 5.2f), granite);
            Box(customs, "Customs first Art-Deco setback", new Vector3(0f, 19f, 0f), new Vector3(5f, 4f, 4.8f), granite);
            Box(customs, "Customs clock stage", new Vector3(0f, 23f, 0f), new Vector3(4.4f, 4f, 4.2f), granite);
            Box(customs, "Customs crown cornice", new Vector3(0f, 25.17f, 0f), new Vector3(4.8f, .34f, 4.6f), bronze);
            foreach (float x in new[] { -2.12f, 2.12f })
                Box(customs, "Customs vertical granite rib", new Vector3(x, 9.5f, 2.64f),
                    new Vector3(.24f, 14.8f, .16f), WorldMaterial("BankPaleMarble"));
            var clockRim = CampaignCylinder(customs, "Customs bronze clock rim", new Vector3(0f, 23.1f, 2.14f),
                1.40f, .12f, bronze);
            clockRim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Round(customs, "Customs amber clock face", new Vector3(0f, 23.1f, 2.215f),
                new Vector3(2.48f, 2.48f, .10f), WorldMaterial("WarmWindowGlass"));
            Beam(customs, "Clock minute hand", new Vector3(0f, 23.1f, 2.285f),
                new Vector3(.12f, 24.16f, 2.285f), .055f, iron);
            Beam(customs, "Clock hour hand", new Vector3(0f, 23.1f, 2.29f),
                new Vector3(-.70f, 22.75f, 2.29f), .07f, iron);
            SkylinePyramid(customs, "Customs bronze pyramidal roof", new Vector3(0f, 25.34f, 0f),
                new Vector3(4.7f, 2.1f, 4.5f), bronze);
            Beam(customs, "Customs roof needle", new Vector3(0f, 27.42f, 0f), new Vector3(0f, 28f, 0f), .11f, bronze);

            // 沙逊大厦: the Bund's copper-green, stepped Art-Deco pyramid, exactly 26 m to its finial.
            var sassoon = Group(parent, "沙逊大厦 Cathay Sassoon House 1937", new Vector3(9f, baseY, -76.5f));
            Box(sassoon, "Sassoon granite lower mass", new Vector3(0f, 7.5f, 0f), new Vector3(10f, 15f, 6f), granite);
            Box(sassoon, "Sassoon first setback", new Vector3(0f, 16.75f, 0f), new Vector3(8.2f, 3.5f, 5.4f), darkBrick);
            Box(sassoon, "Sassoon upper setback", new Vector3(0f, 19.5f, 0f), new Vector3(6.4f, 2f, 4.8f), granite);
            Box(sassoon, "Sassoon copper roof cornice", new Vector3(0f, 20.65f, 0f), new Vector3(7f, .30f, 5.4f), copper);
            foreach (float x in new[] { -3.3f, -1.1f, 1.1f, 3.3f })
                Box(sassoon, "Sassoon recessed vertical bay", new Vector3(x, 8.1f, 3.025f),
                    new Vector3(.65f, 11.6f, .05f), slate);
            SkylinePyramid(sassoon, "Sassoon copper-green pyramid", new Vector3(0f, 20.8f, 0f),
                new Vector3(7.2f, 4.8f, 5.8f), copper);
            Beam(sassoon, "Sassoon pyramid finial", new Vector3(0f, 25.58f, 0f), new Vector3(0f, 26f, 0f), .10f, copper);

            // Industrial counter-silhouette: a stave tank braced on iron legs and a tapered brick chimney.
            var waterTower = Group(parent, "Bund industrial stave water tower", new Vector3(31f, baseY, -75.5f));
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
            {
                Beam(waterTower, "Water tower steel leg", new Vector3(x * 1.3f, 0f, z * 1.3f),
                    new Vector3(x * 1.1f, 16.65f, z * 1.1f), .15f, iron);
                Beam(waterTower, "Water tower diagonal leg brace", new Vector3(x * 1.25f, 9f, z * 1.25f),
                    new Vector3(-x * 1.15f, 16.4f, z * 1.15f), .075f, iron);
            }
            CampaignCylinder(waterTower, "Timber stave tank", new Vector3(0f, 18.25f, 0f), 1.8f, 3.3f, tankWood);
            for (int band = 0; band < 4; band++)
                CampaignCylinder(waterTower, "Tank iron hoop", new Vector3(0f, 16.78f + band * .93f, 0f), 1.84f, .075f, iron);
            for (int stave = 0; stave < 12; stave++)
            {
                float a = stave * Mathf.PI / 6f;
                Box(waterTower, "Tank stave seam", new Vector3(Mathf.Cos(a) * 1.805f, 18.25f, Mathf.Sin(a) * 1.805f),
                    new Vector3(.035f, 3.15f, .035f), iron);
            }
            CampaignCylinder(waterTower, "Tank rim cap", new Vector3(0f, 19.94f, 0f), 1.94f, .16f, iron);
            Round(waterTower, "Tank shallow metal roof", new Vector3(0f, 20.08f, 0f), new Vector3(3.85f, .75f, 3.85f), slate);

            var chimney = Group(parent, "Smoking red-brick factory chimney", new Vector3(39f, baseY, -76f));
            Box(chimney, "Chimney lower brick stack", new Vector3(0f, 5f, 0f), new Vector3(1.9f, 10f, 1.9f), redBrick);
            Box(chimney, "Chimney tapered middle stack", new Vector3(0f, 14f, 0f), new Vector3(1.55f, 8f, 1.55f), redBrick);
            Box(chimney, "Chimney upper brick stack", new Vector3(0f, 21.5f, 0f), new Vector3(1.22f, 7f, 1.22f), redBrick);
            Box(chimney, "Chimney soot-dark crown", new Vector3(0f, 25.18f, 0f), new Vector3(1.48f, .36f, 1.48f), slate);
            var smoke = AtmosphereMaterial("SkylineChimneySmoke", "vfx/smoke-plume.png",
                new Color(.25f, .26f, .27f, .26f), false, .5f, 3020);
            AtmoQuad(chimney, "Chimney low drifting smoke", new Vector3(0f, 25.32f, 0f), Quaternion.identity,
                Vector3.one * 4.2f, smoke, true, CrossPlumeMesh());
            AtmoQuad(chimney, "Chimney high dispersing smoke", new Vector3(1.25f, 27.6f, -.3f), Quaternion.identity,
                Vector3.one * 5.6f, smoke, true, CrossPlumeMesh());
        }

        private static void SkylinePyramid(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var mesh = CachedDetailMesh("Campaign_ClosedUnitPyramid", () =>
            {
                var m = new Mesh();
                m.SetVertices(new[]
                {
                    new Vector3(-.5f, 0f, .5f), new Vector3(.5f, 0f, .5f), new Vector3(0f, 1f, 0f),
                    new Vector3(.5f, 0f, .5f), new Vector3(.5f, 0f, -.5f), new Vector3(0f, 1f, 0f),
                    new Vector3(.5f, 0f, -.5f), new Vector3(-.5f, 0f, -.5f), new Vector3(0f, 1f, 0f),
                    new Vector3(-.5f, 0f, -.5f), new Vector3(-.5f, 0f, .5f), new Vector3(0f, 1f, 0f),
                    new Vector3(-.5f, 0f, -.5f), new Vector3(.5f, 0f, -.5f),
                    new Vector3(.5f, 0f, .5f), new Vector3(-.5f, 0f, .5f),
                });
                var uv = new List<Vector2>();
                foreach (var vertex in m.vertices) uv.Add(new Vector2(vertex.x + .5f, vertex.y));
                m.SetUVs(0, uv);
                m.SetTriangles(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 12, 14, 15 }, 0);
                m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
                return m;
            });
            var roof = DetailMesh(parent, name, mesh, material, position);
            roof.transform.localScale = size;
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

        private static void BuildStreetFacadeDepth(Transform parent, int stage, int beat)
        {
            var routeRoot = parent.parent != null ? parent.parent : parent;
            var iron = WorldMaterial("WroughtIron");
            var canvas = WorldTint("ShopfrontAwningCanvas", "BurlapSack", new Color(.25f, .31f, .28f), .93f);
            Physics.SyncTransforms();
            foreach (int side in new[] { -1, 1 })
            {
                if (side == 1 && CampaignRoute.Has(stage, beat, RouteFeature.Boat)) continue;
                foreach (float z in new[] { -12f, -30f })
                {
                    if (!TryCampaignStreetWall(routeRoot, side, z, out float wallX, out float wallTop)) continue;

                    // Juliet deck and open iron railing stand clear of window glass and remain outside x +/-5.5.
                    float railX = wallX - side * .66f;
                    Box(parent, "Juliet balcony iron deck", new Vector3(wallX - side * .31f, 4f, z),
                        new Vector3(.68f, .12f, 2.2f), iron);
                    foreach (float y in new[] { 4.12f, 4.92f })
                        Box(parent, "Juliet balcony horizontal rail", new Vector3(railX, y, z),
                            new Vector3(.055f, .055f, 2.24f), iron);
                    for (int bar = 0; bar < 7; bar++)
                        Box(parent, "Juliet balcony vertical railing bar", new Vector3(railX, 4.48f, z - 1.02f + bar * .34f),
                            new Vector3(.045f, .86f, .045f), iron);
                    foreach (float end in new[] { -1.07f, 1.07f })
                    {
                        Box(parent, "Juliet balcony return rail", new Vector3(wallX - side * .33f, 4.92f, z + end),
                            new Vector3(.68f, .055f, .055f), iron);
                        Beam(parent, "Juliet balcony cast-iron corbel", new Vector3(wallX, 3.46f, z + end * .72f),
                            new Vector3(railX, 3.94f, z + end * .72f), .075f, iron);
                    }

                    // Sloped canvas is wall-led, with two forged struts; its inner edge never enters the corridor.
                    var awning = Box(parent, "Sloped shopfront canvas awning",
                        new Vector3(wallX - side * .405f, 3.15f, z), new Vector3(.89f, .075f, 2.65f), canvas);
                    awning.transform.localRotation = Quaternion.Euler(0f, 0f, side * 12f);
                    Box(parent, "Awning forged front lip", new Vector3(wallX - side * .85f, 3.055f, z),
                        new Vector3(.055f, .12f, 2.70f), iron);
                    foreach (float offset in new[] { -1.06f, 1.06f })
                    {
                        Box(parent, "Awning wall cleat", new Vector3(wallX, 2.70f, z + offset),
                            new Vector3(.10f, .28f, .13f), iron);
                        Beam(parent, "Awning dark iron support strut", new Vector3(wallX, 2.64f, z + offset),
                            new Vector3(wallX - side * .80f, 3.07f, z + offset), .055f, iron);
                    }

                    // A separate stave breaks the flat wall plane without masking the balcony or awning.
                    float pipeZ = z + 1.62f;
                    float pipeX = wallX - side * .11f;
                    float pipeTop = Mathf.Clamp(wallTop - .25f, 4.8f, 11.8f);
                    CampaignCylinder(parent, "Cast-iron vertical downpipe", new Vector3(pipeX, (pipeTop + .25f) * .5f, pipeZ),
                        .055f, pipeTop - .25f, iron);
                    for (float y = .85f; y < pipeTop; y += 2.1f)
                    {
                        CampaignCylinder(parent, "Downpipe socket collar", new Vector3(pipeX, y, pipeZ), .068f, .045f, iron);
                        Box(parent, "Downpipe masonry bracket", new Vector3(wallX - side * .055f, y, pipeZ),
                            new Vector3(.22f, .045f, .12f), iron);
                    }
                    Beam(parent, "Downpipe gutter elbow", new Vector3(pipeX, pipeTop - .08f, pipeZ),
                        new Vector3(wallX + side * .03f, pipeTop + .13f, pipeZ), .075f, iron);
                }
            }
        }

        private static bool TryCampaignStreetWall(Transform routeRoot, int side, float z, out float wallX, out float wallTop)
        {
            wallX = 0f; wallTop = 0f;
            Vector3 localStart = new Vector3(side * 6.4f, 4f, z);
            Vector3 worldStart = routeRoot.TransformPoint(localStart);
            Vector3 worldDir = routeRoot.TransformDirection(Vector3.right * side);
            RaycastHit? bestHit = null;
            float bestDistance = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(worldStart, worldDir, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(routeRoot)) continue;
                if (Vector3.Dot(hit.normal, -worldDir) < .82f) continue;
                if (hit.collider.bounds.size.y < 5.2f || hit.collider.bounds.size.z < 2.8f) continue;
                if (hit.distance < bestDistance) { bestDistance = hit.distance; bestHit = hit; }
            }
            if (!bestHit.HasValue) return false;
            Vector3 localHit = routeRoot.InverseTransformPoint(bestHit.Value.point);
            if (bestHit.Value.collider.name == "WallBlocker") localHit.x -= side * .34f;
            // The 0.85 m awning plus its lip must leave the complete combat corridor untouched.
            if (Mathf.Abs(localHit.x) < 6.38f) return false;
            wallX = localHit.x;
            var bounds = bestHit.Value.collider.bounds;
            wallTop = routeRoot.InverseTransformPoint(bounds.center + Vector3.up * bounds.extents.y).y;
            return true;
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
            BuildBankWainscot(parent, beat);
            BuildBankCofferedCeiling(parent, beat);
            BuildBankChandelierHalos(parent, beat);
            if (beat == 0) BuildBankColumnMouldings(parent);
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

        private static void BuildBankWainscot(Transform parent, int beat)
        {
            float halfWidth = beat == 1 || beat == 3 ? 10f : 12f;
            var walnut = WorldMaterial("WalnutWood");
            var brass = WorldMaterial("AgedBrass");
            foreach (int side in new[] { -1, 1 })
                for (float z = 1f; z >= -35f; z -= 12f)
                {
                    // Panels occupy the solid piers between the authored red-door bays, never the doors themselves.
                    Box(parent, "Bank dark walnut wainscot panel", new Vector3(side * (halfWidth - .37f), .78f, z),
                        new Vector3(.11f, 1.38f, 8.6f), walnut);
                    Box(parent, "Bank walnut raised baseboard", new Vector3(side * (halfWidth - .45f), .16f, z),
                        new Vector3(.15f, .18f, 8.72f), walnut);
                    Box(parent, "Bank walnut panel top bead", new Vector3(side * (halfWidth - .44f), 1.45f, z),
                        new Vector3(.13f, .075f, 8.70f), walnut);
                    Box(parent, "Bank aged-brass chair rail", new Vector3(side * (halfWidth - .47f), 1.61f, z),
                        new Vector3(.10f, .055f, 8.76f), brass);
                    for (int stile = 0; stile < 5; stile++)
                        Box(parent, "Bank walnut wainscot stile", new Vector3(side * (halfWidth - .45f), .80f, z - 4.18f + stile * 2.09f),
                            new Vector3(.14f, 1.22f, .075f), walnut);
                }
        }

        private static void BuildBankColumnMouldings(Transform parent)
        {
            var pale = WorldMaterial("BankPaleMarble");
            var marble = WorldMaterial("BankMarble");
            foreach (int side in new[] { -1, 1 })
                for (float z = 10f; z >= -38f; z -= 12f)
                {
                    float x = side * 8f;
                    Box(parent, "Bank column square plinth", new Vector3(x, .08f, z), new Vector3(1.52f, .16f, 1.52f), marble);
                    Box(parent, "Bank column plinth torus", new Vector3(x, .54f, z), new Vector3(1.38f, .12f, 1.38f), pale);
                    Box(parent, "Bank column base necking", new Vector3(x, .65f, z), new Vector3(.98f, .14f, .98f), marble);
                    Box(parent, "Bank capital neck molding", new Vector3(x, 7.91f, z), new Vector3(.96f, .14f, .96f), marble);
                    Box(parent, "Bank capital echinus", new Vector3(x, 7.99f, z), new Vector3(1.24f, .12f, 1.24f), pale);
                    Box(parent, "Bank capital molded abacus", new Vector3(x, 8.56f, z), new Vector3(1.68f, .16f, 1.68f), marble);
                }
        }

        private static void BuildBankCofferedCeiling(Transform parent, int beat)
        {
            float halfWidth = beat == 1 || beat == 3 ? 10f : 12f;
            float shellHeight = beat == 0 ? 9f : beat == 1 ? 6.5f : beat == 2 ? 11f : 6f;
            float beamY = shellHeight - .48f;
            const float innerX = 5.58f;
            float outerX = halfWidth - .32f;
            var timber = WorldTint("BankCofferDarkTimber", "WalnutWood", new Color(.40f, .30f, .21f), .81f);
            foreach (int side in new[] { -1, 1 })
            {
                // Side-aisle coffers preserve the central glazed vault and the complete combat footprint below.
                foreach (float x in new[] { innerX + .09f, (innerX + outerX) * .5f, outerX })
                    Box(parent, "Bank longitudinal dark-timber coffer beam", new Vector3(side * x, beamY, -14f),
                        new Vector3(x == innerX + .09f ? .18f : .14f, .20f, 58f), timber);
                for (float z = 14f; z >= -38f; z -= 8f)
                    Box(parent, "Bank coffered ceiling cross-beam", new Vector3(side * (innerX + outerX) * .5f, beamY, z),
                        new Vector3(outerX - innerX, .22f, .24f), timber);
            }
        }

        private static void BuildBankChandelierHalos(Transform parent, int beat)
        {
            float ceiling = beat == 0 ? 8.3f : beat == 2 ? 10f : 5.8f;
            float lampY = ceiling - 1.4f;
            var halo = AtmosphereMaterial("BankChandelierHalo", "vfx/ember-glow.png",
                new Color(1f, .63f, .26f, .10f), true, .05f, 3045);
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = new Vector3(i == 0 ? -4.8f : 4.8f, lampY, i == 0 ? -12f : -30f);
                AtmoQuad(parent, "Subtle warm chandelier halo", p, Quaternion.identity,
                    new Vector3(2.3f, 2.3f, 1f), halo);
                AtmoQuad(parent, "Subtle warm chandelier halo cross", p, Quaternion.Euler(0f, 90f, 0f),
                    new Vector3(2.3f, 2.3f, 1f), halo);
            }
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
                BuildChurchGothicRefinement(parent);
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

        private static void BuildChurchGothicRefinement(Transform parent)
        {
            var timber = WorldTint("ChurchGothicDarkTimber", "WalnutWood", new Color(.32f, .24f, .17f), .90f);
            var amber = WorldTint("ChurchAmberAccent", "WarmWindowGlass", new Color(.95f, .55f, .16f), .18f);
            var cobalt = WorldTint("ChurchCobaltAccent", "WarmWindowGlass", new Color(.10f, .24f, .68f), .18f);
            if (amber.HasProperty("emissiveFactor")) amber.SetColor("emissiveFactor", new Color(.55f, .26f, .05f));
            if (cobalt.HasProperty("emissiveFactor")) cobalt.SetColor("emissiveFactor", new Color(.035f, .09f, .42f));
            foreach (int side in new[] { -1, 1 })
            {
                for (float z = 5f; z > -40f; z -= 10f)
                {
                    // Dark side trusses parallel the existing braces; no new member crosses the nave/combat footprint.
                    Beam(parent, "Gothic dark-timber principal rafter", new Vector3(side * 5.58f, 11.57f, z + .18f),
                        new Vector3(side * 12f, 10.5f, z + .18f), .18f, timber);
                    Beam(parent, "Gothic side tie beam", new Vector3(side * 5.58f, 10.48f, z),
                        new Vector3(side * 12.25f, 10.48f, z), .18f, timber);
                    Beam(parent, "Gothic truss vertical strut", new Vector3(side * 8f, 10.48f, z),
                        new Vector3(side * 8f, 11.19f, z), .14f, timber);
                    Beam(parent, "Gothic truss knee brace", new Vector3(side * 5.58f, 10.48f, z),
                        new Vector3(side * 8f, 11.18f, z), .14f, timber);
                    Box(parent, "Amber stained-glass vertical accent", new Vector3(side * 12.59f, 7.96f, z - .78f),
                        new Vector3(.035f, 2.28f, .095f), amber);
                    Box(parent, "Cobalt stained-glass vertical accent", new Vector3(side * 12.59f, 7.96f, z + .78f),
                        new Vector3(.035f, 2.28f, .095f), cobalt);
                }
                Box(parent, "Gothic inner longitudinal purlin", new Vector3(side * 5.68f, 11.55f, -14f),
                    new Vector3(.16f, .18f, 48f), timber);
                Box(parent, "Gothic outer longitudinal purlin", new Vector3(side * 10.4f, 10.80f, -14f),
                    new Vector3(.16f, .18f, 48f), timber);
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
