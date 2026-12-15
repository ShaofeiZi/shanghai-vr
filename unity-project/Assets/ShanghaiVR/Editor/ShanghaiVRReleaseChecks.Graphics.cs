#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.SpatialTracking;
using UnityEngine.UI;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Input;
using Object = UnityEngine.Object;
using Pose = UnityEngine.Pose;

namespace ShanghaiVR.EditorTools
{
    public static partial class ShanghaiVRReleaseChecks
    {
        private static IEnumerator GraphicsChecks()
        {
            var p = Object.FindObjectOfType<VRPlayerController>();
            Require(p && p.Sim != null, "Graphics scene did not initialize.");
            p.StartNewCampaign(); p.QuitGame();
            var camera = p.HeadCamera.GetComponent<Camera>();
            foreach (var driver in Object.FindObjectsOfType<TrackedPoseDriver>()) driver.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.transform.localPosition = new Vector3(0, 1.65f, 0);
            p.LeftController.localPosition = new Vector3(-0.22f, 1.45f, 0.55f);
            p.LeftController.localRotation = Quaternion.Euler(-55, 0, 0);
            p.RightController.localPosition = new Vector3(0.25f, 1.50f, 0.5f);
            p.RightController.localRotation = Quaternion.identity;
            camera.fieldOfView = 70;
            var hud = p.GetComponent<ShanghaiVRHud>();
            foreach (var canvas in p.GetComponentsInChildren<Canvas>(true)) canvas.gameObject.SetActive(false);
            for (int i = 0; i < 4; i++)
            {
                camera.transform.rotation = Quaternion.Euler(0, 180 + 90 * i, 0);
                yield return null;
                foreach (var canvas in p.GetComponentsInChildren<Canvas>(true)) canvas.gameObject.SetActive(false);
                Capture(camera, "street-" + i);
            }
            camera.transform.localRotation = Quaternion.identity;
            string previous = null;
            foreach (var phase in new[] { GamePhase.Ready, GamePhase.Paused, GamePhase.Won })
            {
                // HUD fixtures only, not claims of gameplay victory or real PICO tracking.
                p.Sim.Phase = phase;
                yield return null;
                string text = CheckHud(hud, phase);
                Require(text != previous, "HUD phase fixture did not change visible content.");
                previous = text;
                Capture(camera, "hud-" + phase);
            }
            p.QuitGame(); p.StartGame();
            yield return null;
            InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
            CheckHud(hud, GamePhase.Playing); Capture(camera, "hud-Playing");
            Time.timeScale = 10f;
            for (int stage = 0; stage < GameSimulation.Stages.Length; stage++)
            {
                SelectFixtureMission(p, stage);
                for (int beat = 0; beat < CampaignRoute.Count; beat++)
                {
                foreach (var tick in DisplayStation(p,beat)) yield return tick;
                while (p.Sim.RouteTime < 4.1f && p.Sim.Phase == GamePhase.Playing) yield return null;
                CheckActiveStage(p);
                camera.transform.localRotation = Quaternion.identity;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                CheckHud(hud, GamePhase.Playing);
                Capture(camera, $"route-{stage+1:D2}-{beat+1}");
                if (stage % 4 == 0 && beat == 0)
                {
                    foreach (var direction in new[] { 90, 180, 270 })
                    {
                        camera.transform.localRotation = Quaternion.Euler(0, direction, 0);
                        yield return null;
                        Capture(camera, "chapter-" + stage / 4 + "-view-" + direction);
                    }
                }
                }
            }
            camera.transform.localRotation = Quaternion.identity;
            // Mission unlock is a rendering fixture, not a claim that gameplay completed.
            SelectFixtureMission(p, 14);
            foreach (var tick in DisplayStation(p, 2)) yield return tick;
            foreach (var enemy in p.Sim.Enemies.Where(e => e.Wave == 2 && e.Entry == EnemyEntry.Mounted)) enemy.Dead = true;
            Require(p.Sim.CollectSupply(),"Mount pickup fixture failed.");
            p.Sim.LegacyCameraEnabled = true;
            foreach (EquipmentType equipment in Enum.GetValues(typeof(EquipmentType)))
            {
                if (!p.Sim.IsWeaponAvailable(equipment)) continue;
                if (p.Sim.Equipment != equipment) Require(p.Sim.Equip(equipment), "Cannot render weapon " + equipment);
                yield return null;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                CheckWeaponHud(p, hud);
                Capture(camera, "weapon-" + equipment);
            }
            p.Sim.Equip(EquipmentType.Gun);
            yield return null;
            var pose = new Pose(p.RightController.position, p.RightController.rotation);
            InvokePlayer(p, "UpdateAimPreview", pose);
            InvokePlayer(p, "FireFromPose", pose);
            CheckHud(hud, GamePhase.Playing); Capture(camera, "weapon-tracer");
            foreach (var step in GraphicsVehicleEvidence(p, camera)) yield return step;
            SelectFixtureMission(p, 15);
            foreach (var tick in DisplayStation(p, 3)) yield return tick;
            var general = p.Sim.Enemies.Single(e => e.Encounter == EnemyEncounter.Hasegawa);
            foreach (var enemy in p.Sim.Enemies) if (enemy != general) enemy.Dead = true;
            float duelDeadline = Time.realtimeSinceStartup+10f;
            while (!Object.FindObjectOfType<ShanghaiCampaignWorld>().DuelRoomActive)
            { Require(Time.realtimeSinceStartup<duelDeadline,"Interior duel rendering fixture stalled."); yield return null; }
            p.TogglePause(); CheckHud(hud,GamePhase.Paused);
            p.GetComponentsInChildren<Canvas>(true).Where(c=>c.name!="Weapon HUD").ToList().ForEach(c=>c.gameObject.SetActive(false));
            Capture(camera,"final-duel-room");
            foreach (int chapter in new[]{0,1,2,3})
            {
                SelectFixtureMission(p,chapter*4); p.QuitGame();
                yield return null; yield return null;
                var film = p.GetComponentsInChildren<Canvas>(true).Single(c=>c.name=="Chapter story film");
                Require(film.gameObject.activeInHierarchy,"Menu story illustration is missing.");
                camera.transform.rotation=Quaternion.LookRotation(film.transform.position-camera.transform.position);
                Capture(camera,"story-chapter-"+(chapter+1));
                camera.transform.localRotation=Quaternion.identity;
            }
            Time.timeScale = 1f;
            foreach (var step in GraphicsInteractionEvidence(p, camera)) yield return step;
            p.StartNewCampaign(); p.QuitGame();
            Note("PASS 图形证据：" + Evidence + "；URP真实渲染，Unity桌面验证，非PICO真机。");
        }

        private static IEnumerable GraphicsVehicleEvidence(VRPlayerController p, Camera camera)
        {
            Vector3 originalPosition = camera.transform.localPosition;
            Quaternion originalRotation = camera.transform.localRotation;
            foreach (var fixture in new[]
            {
                new { Stage = 7, Beat = 3, Role = EnemyRole.ArmoredCar, Name = "vehicle-armored-car" },
                new { Stage = 14, Beat = 3, Role = EnemyRole.Tank, Name = "vehicle-type97-chi-ha" },
            })
            {
                SelectFixtureMission(p, fixture.Stage);
                foreach (var tick in DisplayStation(p, fixture.Beat)) yield return tick;
                Time.timeScale = 10f;
                float deadline = Time.realtimeSinceStartup + 12f;
                EnemyController vehicle = null;
                while (vehicle == null && Time.realtimeSinceStartup < deadline)
                {
                    // Vehicle targets belong to later squads. Release those squads exactly as the existing
                    // station fixture does, while preserving every vehicle for its close-up evidence.
                    foreach (var enemy in p.Sim.Enemies.Where(e => e.Wave == p.Sim.RouteIndex && !e.IsVehicle))
                        enemy.Dead = true;
                    vehicle = Object.FindObjectsOfType<EnemyController>().FirstOrDefault(c =>
                        c.State != null && c.State.IsPresent && c.State.Role == fixture.Role);
                    if (vehicle == null) yield return null;
                }
                Time.timeScale = 1f;
                Require(vehicle != null, "Vehicle graphics fixture did not spawn: " + fixture.Name);
                Vector3 target = vehicle.transform.position + Vector3.up * 1.05f;
                camera.transform.position = target + new Vector3(4.7f, 2.25f, 5.7f);
                camera.transform.rotation = Quaternion.LookRotation(target - camera.transform.position, Vector3.up);
                yield return null;
                Capture(camera, fixture.Name);
                camera.transform.localPosition = originalPosition;
                camera.transform.localRotation = originalRotation;
            }
        }

        private static IEnumerable GraphicsInteractionEvidence(VRPlayerController p, Camera camera)
        {
            GameObject wall = null, guard = null;
            try
            {
                // Stage 0 Huangpu Alley: capture enemy close-up and live 5-layer explosion VFX for visual QA.
                SelectFixtureMission(p, 0);
                while (p.RouteEncounter.Transitioning) yield return null;
                Time.timeScale = 10f;
                float stage0Deadline = Time.realtimeSinceStartup + 8f;
                while (!Object.FindObjectsOfType<EnemyController>().Any(c => c.State != null && c.State.IsPresent) &&
                       Time.realtimeSinceStartup < stage0Deadline)
                    yield return null;
                Time.timeScale = 1f;
                var liveEnemy = Object.FindObjectsOfType<EnemyController>().FirstOrDefault(c => c.State != null && c.State.IsPresent);
                if (liveEnemy != null)
                {
                    Vector3 savedPos = camera.transform.position;
                    Quaternion savedRot = camera.transform.rotation;
                    Vector3 ePos = liveEnemy.transform.position;
                    camera.transform.position = ePos + new Vector3(0.45f, 1.38f, 2.35f);
                    camera.transform.LookAt(ePos + Vector3.up * 1.15f);
                    yield return null;
                    Capture(camera, "huangpu-enemy-closeup");
                    camera.transform.position = savedPos;
                    camera.transform.rotation = savedRot;
                }
                // Trigger a live explosion ahead in Huangpu Alley and step 4 frames so fireball, smoke, shockwave & debris are captured!
                var effectsField = typeof(VRPlayerController).GetField("_effects", BindingFlags.Instance | BindingFlags.NonPublic);
                var fx = effectsField?.GetValue(p) as ShanghaiCombatEffects;
                if (fx != null)
                {
                    fx.Impact(new Vector3(-0.6f, 0.05f, p.HeadCamera.position.z - 12.5f), Vector3.up, true);
                    for (int step = 0; step < 5; step++) { fx.Tick(0.035f); yield return null; }
                    Capture(camera, "huangpu-explosion");
                }

                SelectFixtureMission(p, 1);
                while (p.RouteEncounter.Transitioning) yield return null;
                Time.timeScale = 10f;
                while (p.Sim.RouteTime < 4.1f) yield return null;
                Time.timeScale = 1f;
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                foreach (int direction in new[] { 90, 180, 270 })
                {
                    camera.transform.localRotation = Quaternion.Euler(0f, direction, 0f);
                    yield return null;
                    Capture(camera, "bank-sample-view-" + direction);
                }
                camera.transform.localPosition = new Vector3(0f, 1.34f, .12f);
                camera.transform.localRotation = Quaternion.Euler(13f, 0f, 0f);
                yield return null;
                Capture(camera, "bank-sample-close-cover");
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;

                SelectFixtureMission(p, 2);
                Time.timeScale = 10f;
                float deadline = Time.realtimeSinceStartup + 10f;
                while (!Object.FindObjectsOfType<EnemyController>().Any(c => c.State.IsPresent))
                {
                    Require(Time.realtimeSinceStartup < deadline, "Reticle hit graphics fixture had no live target.");
                    yield return null;
                }
                Time.timeScale = 1f;
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "QA graphics reticle wall";
                wall.transform.SetPositionAndRotation(p.HeadCamera.position + p.HeadCamera.forward * 3f, p.HeadCamera.rotation);
                wall.transform.localScale = new Vector3(4f, 3f, .10f);
                Physics.SyncTransforms();
                Pose aim = AimPoseForPoint(p, wall.transform.position);
                InvokePlayer(p, "UpdateAimPreview", aim);
                yield return null;
                int[] clearReticlePixels = CaptureReticleRegions(camera, "reticle-clear");
                Quaternion wallRotation = wall.transform.rotation;
                wall.transform.rotation = Quaternion.AngleAxis(37f, Vector3.up) * wallRotation;
                Physics.SyncTransforms();
                InvokePlayer(p, "UpdateAimPreview", aim);
                yield return null;
                int[] obliqueReticlePixels = CaptureReticleRegions(camera, "reticle-oblique");
                for (int region = 0; region < 5; region++)
                    Require(obliqueReticlePixels[region] > 0 && obliqueReticlePixels[region] >= clearReticlePixels[region] * .60f,
                        "Oblique wall clipped reticle region " + region + ": clear=" + clearReticlePixels[region] + ", oblique=" + obliqueReticlePixels[region]);
                wall.transform.rotation = wallRotation;
                Physics.SyncTransforms();
                InvokePlayer(p, "UpdateAimPreview", aim);
                Vector2 unitPixels = Vector2.zero;
                CaptureReticleRegions(camera, "reticle-size-100", pixels => unitPixels = pixels);
                float savedScale = p.ReticleScale;
                foreach (float scale in new[] { .7f, 1.6f })
                {
                    while (p.ReticleScale > scale + .001f) p.AdjustReticleSize(-1);
                    while (p.ReticleScale < scale - .001f) p.AdjustReticleSize(1);
                    InvokePlayer(p, "UpdateAimPreview", aim);
                    Vector2 actualPixels = Vector2.zero;
                    CaptureReticleRegions(camera, "reticle-size-" + Mathf.RoundToInt(scale * 100f), pixels => actualPixels = pixels);
                    Require(Mathf.Abs(actualPixels.x - unitPixels.x * scale / savedScale) <= 2.5f &&
                        Mathf.Abs(actualPixels.y - unitPixels.y * scale / savedScale) <= 2.5f,
                        "Projected pixel dimensions ignore the reticle size setting: " + scale + " -> " + actualPixels);
                }
                while (p.ReticleScale > savedScale + .001f) p.AdjustReticleSize(-1);
                while (p.ReticleScale < savedScale - .001f) p.AdjustReticleSize(1);
                InvokePlayer(p, "UpdateAimPreview", aim);
                guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                guard.name = "QA graphics blocked grip";
                guard.transform.SetPositionAndRotation(p.HeadCamera.position + (aim.position - p.HeadCamera.position) * .55f,
                    p.HeadCamera.rotation);
                guard.transform.localScale = new Vector3(2f, 3f, .035f);
                Physics.SyncTransforms();
                InvokePlayer(p, "UpdateAimPreview", aim);
                yield return null;
                Capture(camera, "reticle-blocked");
                Object.Destroy(guard); guard = null;
                Object.Destroy(wall); wall = null;
                yield return null;

                var enemy = Object.FindObjectsOfType<EnemyController>().First(c => c.State.IsPresent);
                var head = enemy.GetComponentsInChildren<EnemyHitProxy>().First(h => h.IsHeadshot).GetComponent<Collider>();
                aim = AimPoseForPoint(p, head.bounds.center);
                int hits = p.Sim.Hits;
                InvokePlayer(p, "FireFromPose", aim);
                InvokePlayer(p, "UpdateAimPreview", aim);
                Require(p.Sim.Hits > hits && FindEffect("Confirmed hit marker").gameObject.activeSelf,
                    "Actual enemy hit did not produce the graphics hit marker.");
                Capture(camera, "reticle-hit");

                Pose left = new Pose(p.LeftController.position, p.LeftController.rotation);
                InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
                Require(p.LeftGrenadeHeld && p.LeftGrenadePreviewCount > 2, "Left grenade graphics fixture could not arm.");
                CheckHud(p.GetComponent<ShanghaiVRHud>(), GamePhase.Playing);
                Capture(camera, "left-grenade-held-right-pistol");
                camera.transform.localRotation = Quaternion.Euler(-7f, -10f, 0f);
                yield return null;
                Capture(camera, "left-grenade-arc");
                InvokePlayer(p, "CancelLeftGrenade");
                camera.transform.localRotation = Quaternion.identity;
                Note("PASS 专项图形：银行后街转身/近景、白十字/受阻/实际命中、左手持雷右手持枪与真实抛物线。");
            }
            finally
            {
                InvokePlayer(p, "CancelLeftGrenade");
                if (guard) Object.Destroy(guard);
                if (wall) Object.Destroy(wall);
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;
                Time.timeScale = 1f;
            }
        }

        private static void SelectFixtureMission(VRPlayerController p, int stage)
        {
            p.Sim.UnlockedStage = GameSimulation.Stages.Length - 1;
            p.QuitGame();
            while (p.SelectedMission != stage) p.SelectMission(stage > p.SelectedMission ? 1 : -1);
            p.StartSelectedMission();
            Require(p.Sim.StageIndex == stage && p.Sim.Phase == GamePhase.Playing, "Selected mission did not enter: " + stage);
        }

        private static void CheckActiveStage(VRPlayerController p)
        {
            var world = GameObject.Find("ShanghaiWorld");
            Require(world, "Missing campaign world in PlayMode.");
            var active = world.transform.Cast<Transform>().Where(t => t.name.StartsWith("CampaignStage_") && t.gameObject.activeSelf).ToArray();
            Require(active.Length == 1 && active[0].name == "CampaignStage_" + p.Sim.StageIndex.ToString("00"),
                "Runtime active mission differs from simulation.");
            Require(active[0].Find("Route_" + p.Sim.RouteIndex).gameObject.activeInHierarchy &&
                p.RouteEncounter && p.RouteEncounter.StageIndex == p.Sim.StageIndex &&
                p.RouteEncounter.RouteIndex == p.Sim.RouteIndex, "Scenery, interactive props and rules disagree about the current stop.");
            Require(Mathf.Abs(p.HeadCamera.position.z - p.Sim.RouteZ) < 0.01f, "Head did not enter actual route location.");
        }

        private static void CheckWeaponHud(VRPlayerController p, ShanghaiVRHud hud)
        {
            CheckHud(hud, GamePhase.Playing);
            var display = p.GetComponentsInChildren<Canvas>(true).Single(c => c.name == "Weapon HUD");
            Require(p.ActiveWeaponTransform && p.ActiveMuzzlePoint && display.gameObject.activeInHierarchy &&
                display.transform.IsChildOf(p.ActiveWeaponTransform), "Status is not attached to active weapon: " + p.Sim.Equipment);
            var rect = (RectTransform)display.transform;
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            float width = Vector3.Distance(corners[0], corners[3]), height = Vector3.Distance(corners[0], corners[1]);
            Require(width > .1f && width < .32f && height > .07f && height < .28f, "Weapon status is not compact metre-scale UI.");
            var camera = p.HeadCamera.GetComponent<Camera>();
            Vector3 center = camera.WorldToViewportPoint(display.transform.position);
            Require(center.z > 0 && (Mathf.Abs(center.x - .5f) > .06f || Mathf.Abs(center.y - .5f) > .08f),
                "Weapon status obscures central sightline.");
            Require(display.GetComponentsInChildren<Text>().Any(t => p.Sim.Equipment == EquipmentType.Camera
                ? t.text.Contains("相机") && t.text.Contains("额外玩法") : t.text.Contains(p.Sim.CurrentWeapon.Name)),
                "Weapon status does not reflect current equipment.");
        }

        private static void CheckHudSightlines(Transform head)
        {
            var clear = typeof(ShanghaiVRHud).GetMethod("ClearSightlines", BindingFlags.Static | BindingFlags.NonPublic);
            Require(clear != null, "Missing joint HUD sightline avoidance.");
            for (int yaw = -80; yaw <= 80; yaw += 10)
            for (int pitch = -60; pitch <= 60; pitch += 20)
            {
                var direction = head.rotation * Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;
                foreach (var local in new[] { new Vector3(.2f, 0, .5f), new Vector3(-.1f, -.08f, .4f), new Vector3(0, 0, .3f) })
                {
                    Vector3 position = (Vector3)clear.Invoke(null, new object[] { head.TransformPoint(local), direction, head });
                    foreach (float eye in new[] { -.034f, 0, .034f })
                    foreach (var rayDirection in new[] { head.forward, direction })
                    {
                        Vector3 delta = position - (head.position + head.right * eye);
                        float depth = Vector3.Dot(delta, rayDirection);
                        Require(depth <= 0 || (delta - rayDirection * depth).magnitude > .166f,
                            "HUD/notice obscures gaze or aim after joint avoidance: " + yaw + "/" + pitch);
                    }
                }
            }
            Note("PASS HUD 双视线避让回归：左右眼、抬枪、侧向瞄准、完整反馈板与平滑旋转包围边界。");
        }

        private static int[] CaptureReticleRegions(Camera camera, string name, Action<Vector2> size = null)
        {
            var reticle = FindEffect("White cross reticle - outlined");
            var outline = FindEffect("Reticle contrast outline");
            var marker = FindEffect("Confirmed hit marker");
            bool reticleActive = reticle.gameObject.activeSelf, outlineActive = outline.gameObject.activeSelf, markerActive = marker.gameObject.activeSelf;
            Color32[] baseline = null, enabled = null;
            try
            {
                reticle.gameObject.SetActive(false); outline.gameObject.SetActive(false); marker.gameObject.SetActive(false);
                Capture(camera, name + "-off", inspect: pixels => baseline = pixels);
            }
            finally
            {
                reticle.gameObject.SetActive(reticleActive); outline.gameObject.SetActive(outlineActive); marker.gameObject.SetActive(markerActive);
            }
            Capture(camera, name, inspect: pixels => enabled = pixels);
            Vector3 centre = camera.WorldToViewportPoint(reticle.position);
            Vector3 right = camera.WorldToViewportPoint(reticle.TransformPoint(Vector3.right));
            Vector3 up = camera.WorldToViewportPoint(reticle.TransformPoint(Vector3.up));
            Vector2 c = new Vector2(centre.x * 1280f, centre.y * 720f);
            Vector2 r = new Vector2((right.x - centre.x) * 1280f, (right.y - centre.y) * 720f);
            Vector2 u = new Vector2((up.x - centre.x) * 1280f, (up.y - centre.y) * 720f);
            int[] counts = new int[5];
            int minX = 1280, minY = 720, maxX = -1, maxY = -1;
            for (int y = Mathf.Max(0, (int)c.y - 40); y < Mathf.Min(720, (int)c.y + 41); y++)
                for (int x = Mathf.Max(0, (int)c.x - 40); x < Mathf.Min(1280, (int)c.x + 41); x++)
                {
                    int i = y * 1280 + x;
                    var a = enabled[i]; var b = baseline[i];
                    if (a.r < 180 || a.g < 180 || a.b < 180 || a.r + a.g + a.b - b.r - b.g - b.b < 60) continue;
                    Vector2 delta = new Vector2(x + .5f, y + .5f) - c;
                    float dx = Vector2.Dot(delta, r) / r.sqrMagnitude, dy = Vector2.Dot(delta, u) / u.sqrMagnitude;
                    if (Mathf.Abs(dx) > .9f || Mathf.Abs(dy) > .9f) continue;
                    int region = Mathf.Abs(dx) < .18f && Mathf.Abs(dy) < .18f ? 0 :
                        Mathf.Abs(dx) > Mathf.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy < 0 ? 3 : 4);
                    counts[region]++;
                    minX = Mathf.Min(minX, x); minY = Mathf.Min(minY, y);
                    maxX = Mathf.Max(maxX, x); maxY = Mathf.Max(maxY, y);
                }
            Require(counts.All(count => count > 0), "Missing reticle centre/arm after background subtraction: " + name + "=" + string.Join(",", counts));
            size?.Invoke(new Vector2(maxX - minX + 1, maxY - minY + 1));
            Note("准心背景差分五区 " + name + "：" + string.Join(",", counts) + "; pixels=" + (maxX - minX + 1) + "x" + (maxY - minY + 1));
            return counts;
        }

        private static int Capture(Camera camera, string name, bool measureReticle = false, Action<Color32[]> inspect = null)
        {
            int reticlePixels = 0;
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                Require(RenderPipeline.SupportsRenderRequest(camera, request), "URP SingleCameraRequest is unsupported.");
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
                var pixels = image.GetPixels32();
                inspect?.Invoke(pixels);
                if (measureReticle)
                    for (int y = 310; y < 410; y++)
                        for (int x = 590; x < 690; x++)
                        {
                            var pixel = pixels[y * 1280 + x];
                            if (pixel.r > 225 && pixel.g > 225 && pixel.b > 225) reticlePixels++;
                        }
                int varied = 0, magenta = 0, nearBlack = 0, blown = 0; long lumaSum = 0;
                bool readabilityFrame = name.StartsWith("route-", StringComparison.Ordinal) ||
                    name.StartsWith("chapter-", StringComparison.Ordinal) || name.StartsWith("vehicle-", StringComparison.Ordinal) ||
                    name == "final-duel-room";
                var first = pixels[0];
                foreach (var pixel in pixels)
                {
                    if (Math.Abs(pixel.r - first.r) + Math.Abs(pixel.g - first.g) + Math.Abs(pixel.b - first.b) > 25) varied++;
                    if (pixel.r > 220 && pixel.b > 220 && pixel.g < 45) magenta++;
                    if (readabilityFrame)
                    {
                        int luma = (pixel.r * 77 + pixel.g * 150 + pixel.b * 29) >> 8;
                        lumaSum += luma;
                        if (pixel.r < 12 && pixel.g < 12 && pixel.b < 12) nearBlack++;
                        if (pixel.r > 248 && pixel.g > 248 && pixel.b > 248) blown++;
                    }
                }
                float meanLuma = readabilityFrame ? lumaSum / (float)pixels.Length : 0f;
                float blackFraction = readabilityFrame ? nearBlack / (float)pixels.Length : 0f;
                float blownFraction = readabilityFrame ? blown / (float)pixels.Length : 0f;
                Directory.CreateDirectory(Evidence);
                File.WriteAllBytes(Path.Combine(Evidence, name + ".png"), image.EncodeToPNG());
                Require(varied > pixels.Length / 50 && magenta < pixels.Length / 100, "Blank/error-shader screenshot: " + name);
                if (readabilityFrame)
                    Require(meanLuma >= 42f && meanLuma <= 225f && blackFraction <= .35f && blownFraction <= .10f,
                        $"Unreadable exposure in {name}: mean={meanLuma:0.0}, nearBlack={blackFraction:P1}, blown={blownFraction:P1}");
                long triangles = 0; int renderers = 0;
                foreach (var renderer in Object.FindObjectsOfType<Renderer>())
                {
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    Mesh mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : filter ? filter.sharedMesh : null;
                    if (!mesh) continue;
                    renderers++;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles += mesh.GetIndexCount(sub) / 3;
                }
                Note($"截图 {name}.png：1280x720；无空白/错误shader；活动网格渲染器={renderers}，场景三角形={triangles}" +
                    (readabilityFrame ? $"，亮度={meanLuma:0.0}/255，近黑={blackFraction:P1}，过曝={blownFraction:P1}" : "") +
                    "；桌面场景统计，不代表PICO帧率。");
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(image); }
            return reticlePixels;
        }
    }
}
#endif
