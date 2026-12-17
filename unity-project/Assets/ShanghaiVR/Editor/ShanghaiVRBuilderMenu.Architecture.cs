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
                new Vector3(boat ? 17f : 56f, 0.24f, 84f),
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
                    new Vector3(2.2f, 3.4f, 0.15f), wall, true);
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

        private static bool TryMeasureLocalBounds(Transform root, Transform space, out Bounds localBounds, System.Func<Bounds, bool> filter = null)
        {
            localBounds = default;
            bool has = false;
            if (root == null || space == null) return false;
            Matrix4x4 toSpace = space.worldToLocalMatrix;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = toSpace * r.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                Bounds rb = default;
                bool rHas = false;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    Vector3 pt = m.MultiplyPoint3x4(new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z));
                    if (!rHas) { rb = new Bounds(pt, Vector3.zero); rHas = true; }
                    else rb.Encapsulate(pt);
                }
                if (!rHas) continue;
                if (filter != null && !filter(rb)) continue;
                if (!has) { localBounds = rb; has = true; }
                else localBounds.Encapsulate(rb);
            }
            return has;
        }

        // Measure the true lantern suspension rod top axis directly from the LanternGold material's actual
        // source Renderer/submesh (handling both split single-material glTFast Renderers such as RedLantern_2
        // slot 0 and unsplit multi-submesh meshes), never approximating the rod axis with fullBounds.center.
        private static bool TryMeasureLanternRodTop(Transform lanternRoot, Transform space, out Vector3 rodTopLocal, out Bounds fullBounds)
        {
            rodTopLocal = Vector3.zero;
            if (!TryMeasureLocalBounds(lanternRoot, space, out fullBounds)) return false;

            MeshFilter targetFilter = null;
            MeshRenderer targetMr = null;
            int targetMatSlot = -1;
            foreach (var mf in lanternRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                var mats = mr != null ? mr.sharedMaterials : null;
                if (mats == null || mats.Length == 0) continue;
                for (int s = 0; s < mats.Length; s++)
                {
                    if (mats[s] != null && mats[s].name.IndexOf("LanternGold", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        int candidateSub = mr.isPartOfStaticBatch ? (mr.subMeshStartIndex + s) : s;
                        if (candidateSub >= 0 && candidateSub < mf.sharedMesh.subMeshCount)
                        {
                            targetFilter = mf;
                            targetMr = mr;
                            targetMatSlot = s;
                            break;
                        }
                    }
                }
                if (targetFilter != null) break;
            }

            if (targetFilter == null)
            {
                foreach (var mf in lanternRoot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null || mf.sharedMesh.subMeshCount < 3) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mf.gameObject.name == "Lantern_Root") { targetFilter = mf; targetMr = mr; targetMatSlot = 2; break; }
                    if (targetFilter == null) { targetFilter = mf; targetMr = mr; targetMatSlot = 2; }
                }
            }

            if (targetFilter == null || targetMatSlot < 0)
            {
                Debug.LogError($"[ShanghaiVRBuilder] TryMeasureLanternRodTop: failed to locate LanternGold source Renderer/submesh under '{lanternRoot.name}'.");
                return false;
            }

            var mesh = targetFilter.sharedMesh;
            bool isBatched = targetMr != null && targetMr.isPartOfStaticBatch;
            int rodSubIndex = isBatched ? (targetMr.subMeshStartIndex + targetMatSlot) : targetMatSlot;
            if (rodSubIndex < 0 || rodSubIndex >= mesh.subMeshCount)
            {
                Debug.LogError($"[ShanghaiVRBuilder] TryMeasureLanternRodTop: rodSubIndex={rodSubIndex} out of range for '{targetFilter.gameObject.name}' (subMeshCount={mesh.subMeshCount}).");
                return false;
            }

            Vector3[] verts = null;
            List<int> tris = null;
            if (mesh.isReadable)
            {
                verts = mesh.vertices;
                if (verts != null && verts.Length > 0 && mesh.GetTopology(rodSubIndex) == MeshTopology.Triangles)
                    tris = new List<int>(mesh.GetTriangles(rodSubIndex));
            }
            else
            {
                using (var meshDataArray = MeshUtility.AcquireReadOnlyMeshData(mesh))
                {
                    if (meshDataArray.Length > 0)
                    {
                        Mesh.MeshData data = meshDataArray[0];
                        int vCount = data.vertexCount;
                        if (vCount > 0 && rodSubIndex < data.subMeshCount)
                        {
                            using (var nativeVerts = new Unity.Collections.NativeArray<Vector3>(vCount, Unity.Collections.Allocator.Temp))
                            {
                                data.GetVertices(nativeVerts);
                                verts = nativeVerts.ToArray();
                            }
                            SubMeshDescriptor sm = data.GetSubMesh(rodSubIndex);
                            if (sm.topology == MeshTopology.Triangles && sm.indexCount >= 3)
                            {
                                tris = new List<int>(sm.indexCount);
                                if (data.indexFormat == IndexFormat.UInt16)
                                {
                                    var raw16 = data.GetIndexData<ushort>();
                                    int end = sm.indexStart + sm.indexCount;
                                    if (sm.indexStart >= 0 && end <= raw16.Length)
                                    {
                                        for (int i = sm.indexStart; i + 2 < end; i += 3)
                                        {
                                            int i0 = raw16[i] + sm.baseVertex;
                                            int i1 = raw16[i + 1] + sm.baseVertex;
                                            int i2 = raw16[i + 2] + sm.baseVertex;
                                            if (i0 >= 0 && i0 < vCount && i1 >= 0 && i1 < vCount && i2 >= 0 && i2 < vCount)
                                            {
                                                tris.Add(i0);
                                                tris.Add(i1);
                                                tris.Add(i2);
                                            }
                                        }
                                    }
                                }
                                else if (data.indexFormat == IndexFormat.UInt32)
                                {
                                    var raw32 = data.GetIndexData<uint>();
                                    int end = sm.indexStart + sm.indexCount;
                                    if (sm.indexStart >= 0 && end <= raw32.Length)
                                    {
                                        for (int i = sm.indexStart; i + 2 < end; i += 3)
                                        {
                                            long i0 = (long)raw32[i] + sm.baseVertex;
                                            long i1 = (long)raw32[i + 1] + sm.baseVertex;
                                            long i2 = (long)raw32[i + 2] + sm.baseVertex;
                                            if (i0 >= 0 && i0 < vCount && i1 >= 0 && i1 < vCount && i2 >= 0 && i2 < vCount)
                                            {
                                                tris.Add((int)i0);
                                                tris.Add((int)i1);
                                                tris.Add((int)i2);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            if (verts == null || tris == null || tris.Count < 3)
            {
                Debug.LogError($"[ShanghaiVRBuilder] TryMeasureLanternRodTop: empty LanternGold triangles on '{targetFilter.gameObject.name}' submesh={rodSubIndex}.");
                return false;
            }

            Matrix4x4 l2w = isBatched ? Matrix4x4.identity : targetFilter.transform.localToWorldMatrix;
            Matrix4x4 m = space.worldToLocalMatrix * l2w;
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < tris.Count; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(verts[tris[i]]);
                if (p.y > maxY) maxY = p.y;
            }
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < tris.Count; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(verts[tris[i]]);
                if (p.y >= maxY - 0.025f)
                {
                    sum += p;
                    count++;
                }
            }
            if (count <= 0)
            {
                Debug.LogError($"[ShanghaiVRBuilder] TryMeasureLanternRodTop: no top-cap vertices found on '{targetFilter.gameObject.name}' submesh={rodSubIndex}.");
                return false;
            }
            rodTopLocal = new Vector3(sum.x / count, maxY, sum.z / count);
            return true;
        }

        // Probe real ceiling overhead (for Indoor ceiling drop) or real support floor below (for grounded posts/stanchions).
        private static bool TryFindStageCeilingY(Transform stage, float localX, float localZ, float minY, float maxY, out float ceilingLocalY)
        {
            ceilingLocalY = 0f;
            bool found = false;
            float bestY = float.PositiveInfinity;
            Physics.SyncTransforms();
            Vector3 worldOrigin = stage.TransformPoint(new Vector3(localX, minY, localZ));
            if (Physics.Raycast(worldOrigin, Vector3.up, out RaycastHit hit, maxY - minY))
            {
                float y = stage.InverseTransformPoint(hit.point).y;
                if (y >= minY + 0.15f && y <= maxY) { bestY = y; found = true; }
            }
            foreach (var r in stage.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                string n = r.gameObject.name;
                if (n.IndexOf("Lantern", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!TryMeasureLocalBounds(r.transform, stage, out Bounds rb)) continue;
                if (rb.min.x <= localX + 0.1f && rb.max.x >= localX - 0.1f &&
                    rb.min.z <= localZ + 0.1f && rb.max.z >= localZ - 0.1f &&
                    rb.min.y >= minY + 0.15f && rb.min.y <= maxY && rb.min.y < bestY)
                {
                    bestY = rb.min.y;
                    found = true;
                }
            }
            if (found) ceilingLocalY = bestY;
            return found;
        }

        private static float MeasureStageSupportFloorY(Transform stage, float localX, float localZ, float probeStartY)
        {
            Physics.SyncTransforms();
            Vector3 worldOrigin = stage.TransformPoint(new Vector3(localX, probeStartY, localZ));
            float bestY = float.NegativeInfinity;
            if (Physics.Raycast(worldOrigin, Vector3.down, out RaycastHit hit, probeStartY + 1.0f))
            {
                float y = stage.InverseTransformPoint(hit.point).y;
                if (y >= -0.25f && y <= 0.6f) bestY = y;
            }
            foreach (var r in stage.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                string n = r.gameObject.name;
                if (n.IndexOf("Lantern", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!TryMeasureLocalBounds(r.transform, stage, out Bounds rb)) continue;
                if (rb.min.x <= localX + 0.05f && rb.max.x >= localX - 0.05f &&
                    rb.min.z <= localZ + 0.05f && rb.max.z >= localZ - 0.05f &&
                    rb.max.y >= -0.15f && rb.max.y <= 0.45f && rb.max.y > bestY)
                {
                    bestY = rb.max.y;
                }
            }
            return bestY > float.NegativeInfinity ? bestY : 0f;
        }

        // Collect all triangle vertices of every MeshFilter under root transformed into target space via
        // space.worldToLocalMatrix * mf.transform.localToWorldMatrix (preserving full triangles & glTFast flips).
        private static List<Vector3> CollectTransformedMeshTriangles(Transform root, Transform space)
        {
            var result = new List<Vector3>();
            if (root == null || space == null) return result;
            Matrix4x4 toSpace = space.worldToLocalMatrix;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var r = mf.GetComponent<Renderer>();
                if (r != null && !r.enabled) continue;
                var mesh = mf.sharedMesh;
                var verts = mesh.vertices;
                var tris = mesh.triangles;
                if (verts == null || tris == null || tris.Length < 3) continue;
                Matrix4x4 m = toSpace * mf.transform.localToWorldMatrix;
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    result.Add(m.MultiplyPoint3x4(verts[tris[i]]));
                    result.Add(m.MultiplyPoint3x4(verts[tris[i + 1]]));
                    result.Add(m.MultiplyPoint3x4(verts[tris[i + 2]]));
                }
            }
            return result;
        }

        // Exact XY-ray -> triangle intersection along +Z returning the frontmost surface Z at (sampleX, sampleY).
        private static bool TryMeasureFrontmostWallZ(List<Vector3> triVerts, float sampleX, float sampleY, out float frontmostZ)
        {
            frontmostZ = float.NegativeInfinity;
            if (triVerts == null || triVerts.Count < 3) return false;
            const float eps = 1e-4f;
            bool hit = false;
            for (int i = 0; i + 2 < triVerts.Count; i += 3)
            {
                Vector3 v0 = triVerts[i];
                Vector3 v1 = triVerts[i + 1];
                Vector3 v2 = triVerts[i + 2];
                float minX = Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x));
                float maxX = Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x));
                if (sampleX < minX - eps || sampleX > maxX + eps) continue;
                float minY = Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y));
                float maxY = Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y));
                if (sampleY < minY - eps || sampleY > maxY + eps) continue;

                float denom = (v1.y - v2.y) * (v0.x - v2.x) + (v2.x - v1.x) * (v0.y - v2.y);
                if (Mathf.Abs(denom) < 1e-8f) continue;
                float a = ((v1.y - v2.y) * (sampleX - v2.x) + (v2.x - v1.x) * (sampleY - v2.y)) / denom;
                float b = ((v2.y - v0.y) * (sampleX - v2.x) + (v0.x - v2.x) * (sampleY - v2.y)) / denom;
                float c = 1f - a - b;
                if (a >= -eps && b >= -eps && c >= -eps)
                {
                    float z = a * v0.z + b * v1.z + c * v2.z;
                    if (!hit || z > frontmostZ)
                    {
                        frontmostZ = z;
                        hit = true;
                    }
                }
            }
            return hit;
        }

        // Measure frontmost Z over a local XY band (both vertices inside band and 5x3 triangle-intersection grid)
        // so sign boards/lantern bodies clear local mouldings without picking up eaves outside the band.
        private static bool TryMeasureBandMaxZ(List<Vector3> triVerts, float minX, float maxX, float minY, float maxY, out float bandMaxZ)
        {
            bandMaxZ = float.NegativeInfinity;
            if (triVerts == null || triVerts.Count < 3) return false;
            bool hit = false;
            for (int i = 0; i < triVerts.Count; i++)
            {
                Vector3 v = triVerts[i];
                if (v.x >= minX && v.x <= maxX && v.y >= minY && v.y <= maxY)
                {
                    if (!hit || v.z > bandMaxZ) { bandMaxZ = v.z; hit = true; }
                }
            }
            const int cols = 5;
            const int rows = 3;
            for (int ix = 0; ix < cols; ix++)
            {
                float gx = Mathf.Lerp(minX, maxX, ix / (float)(cols - 1));
                for (int iy = 0; iy < rows; iy++)
                {
                    float gy = Mathf.Lerp(minY, maxY, iy / (float)(rows - 1));
                    if (TryMeasureFrontmostWallZ(triVerts, gx, gy, out float gz) && (!hit || gz > bandMaxZ))
                    {
                        bandMaxZ = gz;
                        hit = true;
                    }
                }
            }
            return hit;
        }

        // Measure any same-side foreground timber gallery beam/post/rail overlapping the sign board's XY footprint
        // in front-local space so shop signs sit cleanly in front of veranda framing without occlusion.
        private static bool TryMeasureForegroundSignOccluderMaxZ(Transform stage, Transform front,
            float minX, float maxX, float minY, float maxY, float wallMinZ, out float occluderMaxZ)
        {
            occluderMaxZ = float.NegativeInfinity;
            if (stage == null || front == null) return false;
            bool hit = false;
            foreach (var r in stage.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                string n = r.gameObject.name;
                if (n != "TimberVerandaFloor" && n != "VerandaTimberPost" &&
                    n != "TimberVerandaRail" && n != "VerandaBaluster")
                    continue;
                if (!TryMeasureLocalBounds(r.transform, front, out Bounds rb)) continue;
                // Ignore gallery geometry behind the bay wall or across the opposite side of the street.
                if (rb.max.z <= wallMinZ || rb.min.z > wallMinZ + 3.0f || rb.max.z > wallMinZ + 3.5f) continue;
                if (rb.max.x < minX || rb.min.x > maxX || rb.max.y < minY || rb.min.y > maxY) continue;
                if (!hit || rb.max.z > occluderMaxZ)
                {
                    occluderMaxZ = rb.max.z;
                    hit = true;
                }
            }
            return hit;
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
            var iron = WorldMaterial("WroughtIron");
            var slenderIron = WorldTint("SlenderWroughtIron", "WroughtIron", new Color(0.18f, 0.205f, 0.215f, 1f), 0.80f);

            // Transform all imported bay triangles into front-local space once for exact per-anchor XY->Z wall probing.
            var bayTris = CollectTransformedMeshTriangles(bay.transform, front);
            float fallbackWallZ = 3.10f;
            if (TryMeasureFrontmostWallZ(bayTris, 0f, 3.75f, out float centerWallZ))
                fallbackWallZ = centerWallZ;
            else if (TryMeasureLocalBounds(bay.transform, front, out Bounds bayFull))
                fallbackWallZ = Mathf.Min(bayFull.max.z, 3.10f);

            // Real shop-signs.glb wood board is 3.10m x 0.72m x 0.090m centered at local (0,0,0); top brackets extend Y[+0.36,+0.64].
            const float SignBoardHalfW = 1.55f;
            const float SignBoardHalfH = 0.36f;
            const float SignBoardHalfD = 0.045f;
            const float signX = 3.05f;
            const float signY = 3.55f;
            float boardMinX = signX - SignBoardHalfW;
            float boardMaxX = signX + SignBoardHalfW;
            float boardMinY = signY - SignBoardHalfH;
            float boardMaxY = signY + SignBoardHalfH;

            // Measure facade relief strictly over the real 3.10m x 0.72m board footprint (not bracket-skewed bounds).
            float signBandMaxZ = TryMeasureBandMaxZ(bayTris, boardMinX, boardMaxX, boardMinY, boardMaxY, out float measuredSignBandZ)
                ? measuredSignBandZ
                : fallbackWallZ;
            float desiredBoardBackZ = signBandMaxZ + 0.08f;
            if (TryMeasureForegroundSignOccluderMaxZ(parent, front,
                    boardMinX - 0.12f, boardMaxX + 0.12f, boardMinY - 0.06f, boardMaxY + 0.06f,
                    fallbackWallZ - 0.25f, out float foregroundOccluderMaxZ))
            {
                desiredBoardBackZ = Mathf.Max(desiredBoardBackZ, foregroundOccluderMaxZ + 0.06f);
            }

            var signObj = PlaceNode(LoadModel(ModelsFolder + "/props/shop-signs.glb"),
                "Sign_" + (Mathf.RoundToInt(Mathf.Abs(z)) % 8), front,
                new Vector3(signX, signY, desiredBoardBackZ + SignBoardHalfD), 0f);
            if (signObj != null && TryMeasureLocalBounds(signObj.transform, front, out Bounds signBounds))
            {
                float strutFrontZ = desiredBoardBackZ + 0.02f;
                float strutY = signBounds.center.y;
                for (int end = -1; end <= 1; end += 2)
                {
                    float strutX = signX + end * 1.05f;
                    float strutWallZ = TryMeasureFrontmostWallZ(bayTris, strutX, strutY, out float hitStrutZ)
                        ? hitStrutZ
                        : fallbackWallZ;
                    // Embed each sign strut 0.06m (within 0.04..0.08m) into the exact triangle wall at (strutX, strutY).
                    float strutRearZ = strutWallZ - 0.06f;
                    Beam(front, "SignMountStrut", new Vector3(strutX, strutY, strutRearZ),
                        new Vector3(strutX, strutY, strutFrontZ), .032f, iron);
                }
            }

            Place(LoadModel(ModelsFolder + "/props/awning.glb"), front, new Vector3(-2.8f, 2.9f, 3.2f), Quaternion.identity);

            // Mount StreetBay lantern on solid center lintel above door (clear of shop window glass & sign lettering),
            // anchoring wall plate, forged arm, and brace to exact per-(x,y) triangle wall hits while keeping true 3rd-submesh rod top.
            var bayLantern = Place(LoadModel(ModelsFolder + "/props/lantern.glb"), front, new Vector3(0f, 3.10f, 2.75f), Quaternion.identity);
            if (bayLantern != null && TryMeasureLanternRodTop(bayLantern.transform, front, out Vector3 bayRodTop, out Bounds lb))
            {
                float lanternClearWallZ = TryMeasureBandMaxZ(bayTris, lb.min.x, lb.max.x, lb.min.y, lb.max.y, out float hitLanternBandZ)
                    ? hitLanternBandZ
                    : fallbackWallZ;
                float desiredRearZ = lanternClearWallZ + 0.16f;
                if (lb.min.z < desiredRearZ || lb.min.z > desiredRearZ + 0.35f)
                {
                    var lp = bayLantern.transform.localPosition;
                    lp.z += desiredRearZ - lb.min.z;
                    bayLantern.transform.localPosition = lp;
                    TryMeasureLanternRodTop(bayLantern.transform, front, out bayRodTop, out lb);
                }
                float armY = Mathf.Max(bayRodTop.y, lb.max.y) + 0.16f;
                float plateY = armY - 0.10f;
                float braceY = armY - 0.24f;
                float plateWallZ = TryMeasureFrontmostWallZ(bayTris, bayRodTop.x, plateY, out float hitPlateZ)
                    ? hitPlateZ
                    : fallbackWallZ;
                float armWallZ = TryMeasureFrontmostWallZ(bayTris, bayRodTop.x, armY, out float hitArmZ)
                    ? hitArmZ
                    : plateWallZ;
                float braceWallZ = TryMeasureFrontmostWallZ(bayTris, bayRodTop.x, braceY, out float hitBraceZ)
                    ? hitBraceZ
                    : plateWallZ;
                // Plate thickness 0.08m centered at plateWallZ -> rear face embedded 0.04m into wall, front face +0.04m proud.
                Box(front, "LanternWallPlate", new Vector3(bayRodTop.x, plateY, plateWallZ),
                    new Vector3(0.14f, 0.34f, 0.08f), iron);
                // Arm & brace rear ends each embedded 0.06m (within 0.04..0.08m) into their exact measured wall surface.
                float armRearZ = armWallZ - 0.06f;
                float braceRearZ = braceWallZ - 0.06f;
                Beam(front, "Lantern forged wall arm", new Vector3(bayRodTop.x, armY, armRearZ),
                    new Vector3(bayRodTop.x, armY, bayRodTop.z + 0.04f), .04f, slenderIron);
                Beam(front, "Lantern wall brace", new Vector3(bayRodTop.x, braceY, braceRearZ),
                    new Vector3(bayRodTop.x, armY, Mathf.Lerp(armWallZ, bayRodTop.z, 0.62f)), .028f, slenderIron);
                Beam(front, "Lantern short suspension", new Vector3(bayRodTop.x, armY, bayRodTop.z),
                    new Vector3(bayRodTop.x, bayRodTop.y - 0.02f, bayRodTop.z), .028f, slenderIron);
            }
            PlaceNode(LoadModel(ModelsFolder + "/props/utility-kit.glb"), "DrainPipe", front,
                new Vector3(5.7f, 0.15f, 3.12f), 0f);
        }

        private static void Building(Transform parent, string name, Vector3 pos, Vector3 size, string wall, bool columns = false, float firstWindowY = 2f)
        {
            var building = Group(parent, name, pos);
            var wallMat = WorldMaterial(wall);
            var stone = WorldMaterial("StoneTrim");
            var wood = WorldMaterial("WoodShutter");
            var glass = WorldMaterial("WindowGlass");
            // Preserve solid Masonry BoxCollider for cover/wall-blocking contract without leaving a solid MeshRenderer refilling recessed window openings.
            var masonryBlocker = new GameObject("Masonry");
            masonryBlocker.transform.SetParent(building, false);
            masonryBlocker.transform.localPosition = Vector3.up * (size.y * 0.5f);
            var masonryCol = masonryBlocker.AddComponent<BoxCollider>();
            masonryCol.size = size;
            float wallT = Mathf.Clamp(Mathf.Min(size.x, size.z) * 0.22f, 0.22f, 0.28f);
            // Recessed interior light-tight dark core behind all 4 segmented outer facades.
            Box(building, "BuildingInteriorCore", Vector3.up * (size.y * 0.5f),
                new Vector3(Mathf.Max(0.2f, size.x - wallT * 2f), Mathf.Max(0.2f, size.y - 0.08f), Mathf.Max(0.2f, size.z - wallT * 2f)),
                WorldTint("BuildingInterior_" + wall, wall, new Color(0.16f, 0.17f, 0.19f), 0.96f));
            Box(building, "Foundation", Vector3.up * 0.18f, new Vector3(size.x + 0.2f, 0.36f, size.z + 0.2f), stone);
            Box(building, "Rising damp course", Vector3.up * .48f, new Vector3(size.x + .035f, .30f, size.z + .035f),
                WorldTint("MasonryRisingDamp_" + wall, wall, new Color(.47f, .51f, .47f), .95f));
            Box(building, "Cornice shadow course", Vector3.up * (size.y - .26f), new Vector3(size.x + .24f, .13f, size.z + .24f), stone);
            Box(building, "RoofCornice", Vector3.up * size.y, new Vector3(size.x + 0.5f, 0.32f, size.z + 0.5f), stone);
            Box(building, "Roof", Vector3.up * (size.y + 0.28f), new Vector3(size.x + 0.2f, 0.26f, size.z + 0.2f),
                WorldMaterial("CeramicRoof"));
            // Vertical corner stone quoins/pilasters for clean 4-corner silhouette.
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                Box(building, "CornerTrim", new Vector3(sx * (size.x * 0.5f - 0.05f), size.y * 0.5f, sz * (size.z * 0.5f - 0.05f)),
                    new Vector3(0.22f, size.y - 0.24f, 0.22f), stone);
            for (int face = 0; face < 4; face++)
            {
                float width = face % 2 == 0 ? size.x : size.z;
                float depth = face % 2 == 0 ? size.z : size.x;
                var facade = Group(building, "Facade_" + face, Vector3.zero, face * 90f);
                int bays = Mathf.Max(2, Mathf.FloorToInt(width / 2.4f));
                float pitch = width / bays;
                float openW = Mathf.Clamp(pitch - 0.56f, 0.78f, 1.06f);
                const float openH = 1.62f;
                float outerZ = depth * 0.5f;
                float wallCenterZ = outerZ - wallT * 0.5f;
                float spanW = face % 2 == 0 ? width : Mathf.Max(0.2f, width - wallT * 2f);
                var rowCenters = new List<float>();
                for (float y = firstWindowY; y < size.y - 0.85f; y += 2.7f)
                {
                    if (y - openH * 0.5f >= 0.45f && y + openH * 0.5f <= size.y - 0.35f)
                        rowCenters.Add(y);
                }
                // Segmented masonry spandrels and window piers creating true wall openings.
                float cursorY = 0f;
                for (int r = 0; r < rowCenters.Count; r++)
                {
                    float wy = rowCenters[r];
                    float wy0 = wy - openH * 0.5f;
                    float wy1 = wy + openH * 0.5f;
                    if (wy0 > cursorY + 0.02f)
                        Box(facade, "BuildingSpandrel", new Vector3(0f, (cursorY + wy0) * 0.5f, wallCenterZ),
                            new Vector3(spanW, wy0 - cursorY, wallT), wallMat);
                    float xMin = -spanW * 0.5f;
                    float xMax = spanW * 0.5f;
                    float cursorX = xMin;
                    for (int bay = 0; bay < bays; bay++)
                    {
                        float bx = -width * 0.5f + pitch * (bay + 0.5f);
                        float ox0 = Mathf.Clamp(bx - openW * 0.5f, xMin, xMax);
                        float ox1 = Mathf.Clamp(bx + openW * 0.5f, xMin, xMax);
                        if (ox0 > cursorX + 0.02f)
                            Box(facade, "BuildingPier", new Vector3((cursorX + ox0) * 0.5f, wy, wallCenterZ),
                                new Vector3(ox0 - cursorX, openH, wallT), wallMat);
                        cursorX = Mathf.Max(cursorX, ox1);
                    }
                    if (xMax > cursorX + 0.02f)
                        Box(facade, "BuildingPier", new Vector3((cursorX + xMax) * 0.5f, wy, wallCenterZ),
                            new Vector3(xMax - cursorX, openH, wallT), wallMat);
                    cursorY = wy1;
                }
                if (size.y > cursorY + 0.02f)
                    Box(facade, "BuildingSpandrel", new Vector3(0f, (cursorY + size.y) * 0.5f, wallCenterZ),
                        new Vector3(spanW, size.y - cursorY, wallT), wallMat);

                // Fit truly recessed glass (0.21m behind outer facade), slim timber frame/mullions, sill, and lintel inside openings.
                float glassZ = outerZ - Mathf.Min(0.21f, wallT - 0.04f);
                float casingZ = glassZ + 0.045f;
                for (int bay = 0; bay < bays; bay++)
                {
                    float x = -width * 0.5f + pitch * (bay + 0.5f);
                    for (int r = 0; r < rowCenters.Count; r++)
                    {
                        float y = rowCenters[r];
                        if (x - openW * 0.5f < -spanW * 0.5f + 0.01f || x + openW * 0.5f > spanW * 0.5f - 0.01f)
                            continue;
                        Box(facade, "WindowGlass", new Vector3(x, y, glassZ),
                            new Vector3(openW - 0.10f, openH - 0.10f, 0.03f), glass);
                        // Slim recessed timber casing inside the masonry reveal.
                        const float ct = 0.055f;
                        Box(facade, "WindowCasing", new Vector3(x - openW * 0.5f + ct * 0.5f, y, casingZ),
                            new Vector3(ct, openH, 0.11f), wood);
                        Box(facade, "WindowCasing", new Vector3(x + openW * 0.5f - ct * 0.5f, y, casingZ),
                            new Vector3(ct, openH, 0.11f), wood);
                        Box(facade, "WindowCasing", new Vector3(x, y + openH * 0.5f - ct * 0.5f, casingZ),
                            new Vector3(openW - ct * 2f, ct, 0.11f), wood);
                        Box(facade, "WindowCasing", new Vector3(x, y - openH * 0.5f + ct * 0.5f, casingZ),
                            new Vector3(openW - ct * 2f, ct, 0.11f), wood);
                        Box(facade, "WindowMullion", new Vector3(x, y, glassZ + 0.025f),
                            new Vector3(0.040f, openH - ct * 2f, 0.045f), wood);
                        Box(facade, "WindowTransom", new Vector3(x, y + 0.24f, glassZ + 0.025f),
                            new Vector3(openW - ct * 2f, 0.040f, 0.045f), wood);
                        // Refined projecting stone lintel, sill, and apron.
                        Box(facade, "WindowHead", new Vector3(x, y + openH * 0.5f + 0.075f, outerZ + 0.03f),
                            new Vector3(openW + 0.18f, 0.14f, 0.20f), stone);
                        Box(facade, "WindowSill", new Vector3(x, y - openH * 0.5f - 0.045f, outerZ + 0.05f),
                            new Vector3(openW + 0.22f, 0.09f, 0.28f), stone);
                        Box(facade, "SillApron", new Vector3(x, y - openH * 0.5f - 0.135f, outerZ + 0.02f),
                            new Vector3(openW - 0.08f, 0.09f, 0.08f), stone);
                        if ((bay + face + r) % 4 == 0)
                        {
                            Box(facade, "Open timber shutter", new Vector3(x - (openW * 0.5f + 0.17f), y, outerZ + 0.03f),
                                new Vector3(0.28f, openH - 0.08f, 0.04f), wood).transform.localRotation = Quaternion.Euler(0f, -14f, 0f);
                            Box(facade, "Open timber shutter", new Vector3(x + (openW * 0.5f + 0.17f), y, outerZ + 0.03f),
                                new Vector3(0.28f, openH - 0.08f, 0.04f), wood).transform.localRotation = Quaternion.Euler(0f, 14f, 0f);
                        }
                        if ((bay + face) % 3 == 0)
                            Box(facade, "Window runoff stain", new Vector3(x + 0.28f, y - openH * 0.5f - 0.36f, outerZ + 0.01f),
                                new Vector3(0.065f, 0.42f + (bay % 2) * 0.16f, 0.015f),
                                WorldTint("WindowRunoff", "AgedPlaster", new Color(.40f, .44f, .40f), .96f));
                    }
                    if (columns)
                    {
                        Box(facade, "Pilaster", new Vector3(x - pitch * 0.43f, size.y * 0.5f, outerZ + 0.14f),
                            new Vector3(0.28f, size.y - 0.3f, 0.28f), stone);
                        Box(facade, "Capital", new Vector3(x - pitch * 0.43f, size.y - 0.38f, outerZ + 0.16f),
                            new Vector3(0.46f, 0.24f, 0.36f), stone);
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
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 forward = rotation * Vector3.forward;
            Vector3 parked = new Vector3(x, 0.12f, z);
            // Never park the sedan through a lamp or power pole, a crate or a pier: slide along the kerb until the
            // body box is clear of the static dressing that has been built so far.
            for (float step = 0.5f; step <= 9f && CarOverlaps(stage, parked, rotation); step += 0.5f)
            {
                if (!CarOverlaps(stage, parked + forward * step, rotation)) { parked += forward * step; break; }
                if (!CarOverlaps(stage, parked - forward * step, rotation)) { parked -= forward * step; break; }
            }
            var car = Place(LoadModel(ModelsFolder + "/props/car-1930.glb"), stage, parked, rotation);
            AddCoverCollider(car.transform, "CarLowerBlocker", new Vector3(0f, 0.55f, 0f), new Vector3(1.72f, 1.05f, 4f), 0f);
            AddCoverCollider(car.transform, "CarCabinBlocker", new Vector3(0f, 1.3f, -0.25f), new Vector3(1.38f, 0.55f, 1.95f), 0f);
        }

        private static bool CarOverlaps(Transform stage, Vector3 position, Quaternion rotation)
        {
            const float margin = 0.15f;
            float yaw = rotation.eulerAngles.y;
            float cosine = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad)), sine = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
            Vector3 extent = new Vector3(0.95f * cosine + 2.05f * sine + margin, 0.75f, 0.95f * sine + 2.05f * cosine + margin);
            Bounds body = new Bounds(position + Vector3.up * 0.78f, extent);
            foreach (var renderer in stage.GetComponentsInChildren<Renderer>(true))
            {
                Bounds bounds = renderer.bounds;
                // Ground, roads and walls span metres; only kerb-side dressing matters here.
                if (bounds.size.x > 6f || bounds.size.z > 6f || bounds.max.y < 0.25f || bounds.min.y > 1.7f) continue;
                if (bounds.Intersects(body)) return true;
            }
            return false;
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
                    TimberGallery(stage, -8.4f, -13f, 44f);
                    StreetSide(stage, -1, 10.5f, 4f, 3, "ShikumenBay_Grey");
                    StreetSide(stage, 1, 13f, -5f, 2, "ShikumenBay_Plaster");
                    // Shifted to open right roadside clear of TimberGallery veranda posts (x=-7.0) and left sidewalk crates.
                    Car(stage, 6.4f, 7f, 175f);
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
                    Car(stage, 7.4f, 10f, 0f);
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
                    // Keep lower facade solid behind the 5 ground-floor ArchWindow openings (V06).
                    Building(stage, "HSBCBankPortico", new Vector3(0f, 0f, -48f),
                        new Vector3(24f, 14f, 12f), "StoneTrim", true, 6.2f);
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
                    TimberGallery(stage, 9f, -18f, 44f);
                    StreetSide(stage, -1, 11f, 4f, 3, "ShikumenBay_Red");
                    StreetSide(stage, 1, 12.5f, -2f, 3, "ShikumenBay_Grey");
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
                    // Shifted clear of right StreetSide facade (x=+8.9) and utility poles (x=+8.0) (V05).
                    Tram(stage, 5.8f, -11f, 7f, true);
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
                    Car(stage, 6.6f, -31f, 15f);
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
                    // Shifted clear of right Colonnade columns (x=10.65) and GalleryBackWall.
                    Car(stage, 7.4f, 13f, 0f);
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
                    // Shifted clear of left StreetSide facade (x=-8.9) and utility poles/wires (x=-8.0) (V05).
                    Tram(stage, -5.6f, -25f, -8f, true);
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
            var iron = WorldMaterial("WroughtIron");
            float benchHalf = Mathf.Max(0.5f, (length - 1.6f) * 0.5f);
            int supportCount = Mathf.Max(2, Mathf.RoundToInt((length - 1.6f) / 2.6f) + 1);
            for (int row = 0; row < 8; row++)
            {
                float stepTop = (row + 1) * 0.52f;
                float rowX = side * row * 0.85f;
                Box(stand, "SteppedSeating", new Vector3(rowX, stepTop * 0.5f, 0f),
                    new Vector3(0.86f, stepTop, length), WorldMaterial("StoneTrim"), true);
                Box(stand, "SeatingBench", new Vector3(rowX, stepTop + 0.2f, 0f),
                    new Vector3(0.4f, 0.15f, length - 1f), WorldMaterial("WoodShutter"));
                // Evenly spaced wrought-iron bench supports bridging the 0.125m gap into both step top and bench underside (V03).
                for (int s = 0; s < supportCount; s++)
                {
                    float sz = supportCount == 1 ? 0f : Mathf.Lerp(-benchHalf, benchHalf, s / (float)(supportCount - 1));
                    Box(stand, "BenchSupport", new Vector3(rowX, stepTop + 0.0625f, sz),
                        new Vector3(0.32f, 0.145f, 0.08f), iron);
                }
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
            var lantern = LoadModel(ModelsFolder + "/props/lantern.glb");
            var crateModel = LoadModel(ModelsFolder + "/props/wood-crate.glb");
            var iron = WorldMaterial("WroughtIron");
            var slenderIron = WorldTint("SlenderWroughtIron", "WroughtIron", new Color(0.18f, 0.205f, 0.215f, 1f), 0.80f);
            var wood = WorldMaterial("WoodShutter");
            var stone = WorldMaterial("StoneTrim");
            foreach (int side in new[] { -1, 1 })
            {
                if (side == 1 && CampaignRoute.Has(index, beat, RouteFeature.Boat)) continue;
                if (indoor)
                {
                    for (int lamp = 0; lamp < 4; lamp++)
                    {
                        float lampZ = 6f - lamp * 13f;
                        var indoorLantern = Place(lantern, stage,
                            new Vector3(side * 7.3f, 4.5f, lampZ), Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f));
                        if (indoorLantern != null && TryMeasureLanternRodTop(indoorLantern.transform, stage, out Vector3 iRodTop, out Bounds ilb))
                        {
                            // Prefer direct ceiling suspension when a real overhead ceiling/roof exists; otherwise ground stanchion to real measured floor.
                            if (TryFindStageCeilingY(stage, iRodTop.x, iRodTop.z, iRodTop.y, iRodTop.y + 5.5f, out float ceilingY))
                            {
                                Box(stage, "IndoorLanternCanopy", new Vector3(iRodTop.x, ceilingY - 0.03f, iRodTop.z),
                                    new Vector3(0.20f, 0.06f, 0.20f), iron);
                                Beam(stage, "IndoorLanternDrop", new Vector3(iRodTop.x, ceilingY + 0.02f, iRodTop.z),
                                    new Vector3(iRodTop.x, iRodTop.y - 0.02f, iRodTop.z), 0.030f, slenderIron);
                            }
                            else
                            {
                                float armY = Mathf.Max(iRodTop.y, ilb.max.y) + 0.16f;
                                float stanchionX = side * 8.95f;
                                float floorY = MeasureStageSupportFloorY(stage, stanchionX, iRodTop.z, 1.5f);
                                Box(stage, "IndoorLanternPlinth", new Vector3(stanchionX, floorY + 0.10f, iRodTop.z),
                                    new Vector3(0.24f, 0.20f, 0.24f), iron);
                                Beam(stage, "IndoorLanternStanchion", new Vector3(stanchionX, floorY - 0.02f, iRodTop.z),
                                    new Vector3(stanchionX, armY + 0.06f, iRodTop.z), 0.055f, slenderIron);
                                Beam(stage, "IndoorLanternArm", new Vector3(stanchionX, armY, iRodTop.z),
                                    new Vector3(iRodTop.x - side * 0.04f, armY, iRodTop.z), 0.04f, slenderIron);
                                Beam(stage, "IndoorLanternBrace", new Vector3(stanchionX, armY - 0.36f, iRodTop.z),
                                    new Vector3(Mathf.Lerp(stanchionX, iRodTop.x, 0.58f), armY, iRodTop.z), 0.028f, slenderIron);
                                Beam(stage, "IndoorLanternDrop", new Vector3(iRodTop.x, armY, iRodTop.z),
                                    new Vector3(iRodTop.x, iRodTop.y - 0.02f, iRodTop.z), 0.028f, slenderIron);
                            }
                        }
                    }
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
                        // Secondary sidewalk clutter & stacked supply crate strictly outside the +/-4.6m combat corridor.
                        PlaceNode(clutter, i % 2 == 0 ? "SackPile" : "SmallCrate", stage,
                            new Vector3(side * (6.35f + (i % 2) * 0.45f), 0.12f, z - 6.8f), (index * 7 + beat + i) * 29f);
                        var sideCrate = Place(crateModel, stage,
                            new Vector3(side * 8.1f, 0.12f, z - 11.2f), Quaternion.Euler(0f, side * (22f + i * 19f), 0f));
                        sideCrate.transform.localScale = Vector3.one * 0.62f;
                        for (int grate = 0; grate < 5; grate++)
                            Box(stage, "StormDrain", new Vector3(side * 5.6f, 0.01f, z + grate * 0.075f),
                                new Vector3(0.36f, 0.018f, 0.035f), iron);
                        // Curb cast-iron bollards & timber roadblock posts add crisp foreground depth along sidewalks.
                        Box(stage, "CurbBollard", new Vector3(side * 5.85f, 0.44f, z - 4.2f),
                            new Vector3(0.14f, 0.72f, 0.14f), iron);
                        Box(stage, "CurbBollardCap", new Vector3(side * 5.85f, 0.82f, z - 4.2f),
                            new Vector3(0.19f, 0.07f, 0.19f), iron);
                        // Grounded freestanding iron lantern post along outer sidewalk anchored to true rod top & real measured floor.
                        var sideLantern = Place(lantern, stage, new Vector3(side * 7.85f, 3.25f, z - 5.2f),
                            Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f));
                        if (sideLantern != null && TryMeasureLanternRodTop(sideLantern.transform, stage, out Vector3 sRodTop, out Bounds slb))
                        {
                            float armY = Mathf.Max(sRodTop.y, slb.max.y) + 0.14f;
                            float postX = side * 8.45f;
                            float floorY = MeasureStageSupportFloorY(stage, postX, sRodTop.z, 1.5f);
                            Box(stage, "SideLanternBase", new Vector3(postX, floorY + 0.10f, sRodTop.z),
                                new Vector3(0.24f, 0.20f, 0.24f), iron);
                            Beam(stage, "SideLanternPost", new Vector3(postX, floorY - 0.02f, sRodTop.z),
                                new Vector3(postX, armY + 0.06f, sRodTop.z), 0.055f, slenderIron);
                            Beam(stage, "SideLanternArm", new Vector3(postX, armY, sRodTop.z),
                                new Vector3(sRodTop.x - side * 0.04f, armY, sRodTop.z), 0.038f, slenderIron);
                            Beam(stage, "SideLanternBrace", new Vector3(postX, armY - 0.34f, sRodTop.z),
                                new Vector3(Mathf.Lerp(postX, sRodTop.x, 0.58f), armY, sRodTop.z), 0.026f, slenderIron);
                            Beam(stage, "SideLanternDrop", new Vector3(sRodTop.x, armY, sRodTop.z),
                                new Vector3(sRodTop.x, sRodTop.y - 0.02f, sRodTop.z), 0.026f, slenderIron);
                        }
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
                {
                    PlaceNode(clutter, "WoodBench", stage, new Vector3(side * 8.1f, 0.12f, 14f), -side * 90f);
                    if (!garden)
                    {
                        PlaceNode(clutter, "WoodBench", stage, new Vector3(side * 8.2f, 0.12f, -22f), -side * 90f);
                        // Weathered wooden notice board / street bulletin near sidewalk edge
                        Box(stage, "StreetNoticePostL", new Vector3(side * 7.75f, 1.0f, -15.4f), new Vector3(0.09f, 2.0f, 0.09f), wood);
                        Box(stage, "StreetNoticePostR", new Vector3(side * 7.75f, 1.0f, -14.1f), new Vector3(0.09f, 2.0f, 0.09f), wood);
                        Box(stage, "StreetNoticeBoard", new Vector3(side * 7.75f, 1.48f, -14.75f), new Vector3(0.07f, 0.92f, 1.38f), wood);
                        Box(stage, "StreetNoticePaper", new Vector3(side * 7.70f, 1.48f, -14.75f), new Vector3(0.02f, 0.72f, 1.12f), stone);
                    }
                }
            }
            if (!indoor && !roof && !garden)
            {
                int rubbleCount = (index == 6 || index == 8 || index == 13 || index == 14) ? 18 : 10;
                for (int i = 0; i < rubbleCount; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1;
                    if (side == 1 && CampaignRoute.Has(index, beat, RouteFeature.Boat)) continue;
                    float z = 7f - i * (44f / rubbleCount);
                    var rubble = Box(stage, "BrokenMasonry", new Vector3(side * (5.9f + (i % 3) * 0.35f), 0.16f, z),
                        new Vector3(0.28f + i % 3 * 0.12f, 0.22f, 0.36f), WorldMaterial(i % 3 == 0 ? "RedBrick" : "StoneTrim"));
                    rubble.transform.localRotation = Quaternion.Euler(8f, i * 37f, 12f);
                }
            }
        }
    }
}
#endif
