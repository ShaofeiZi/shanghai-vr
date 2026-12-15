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
        private static IEnumerator PlayChecks()
        {
            var p = Object.FindObjectOfType<VRPlayerController>();
            Require(p && p.Sim != null, "Player Start did not initialize simulation.");
            var hud = p.GetComponent<ShanghaiVRHud>();
            ShanghaiVRRegressionChecks.ValidateObserverContactsAndMarkers();
            ShanghaiVRRegressionChecks.CheckSampledInputDispatch(p);
            p.StartNewCampaign();
            p.QuitGame();
            Vector3 origin = p.XROrigin.position;
            Quaternion rotation = p.XROrigin.rotation;
            int frame = Time.frameCount;
            for (int i = 0; i < 8; i++) yield return null;
            Require(Time.frameCount > frame && p.Sim.Phase == GamePhase.Ready && p.Sim.Elapsed == 0 &&
                p.Sim.StageTime == 0 && p.Sim.Enemies.All(e => !e.Active), "Ready auto-started or frames did not advance.");
            Require(p.Sim.Health == 100 && p.Sim.Ammo == p.Sim.CurrentWeapon.Capacity && p.Sim.StageIndex == 0 &&
                p.Sim.Enemies.Count == GameSimulation.Stages[0].Count && p.Sim.Score == 0, "Ready initial loadout/stage is incorrect.");
            string readyUI = CheckHud(hud, GamePhase.Ready);
            int objects = p.GetComponentsInChildren<Transform>(true).Length, audio = p.GetComponents<AudioSource>().Length;
            hud.InitializeUI(); hud.InitializeUI();
            Require(objects == p.GetComponentsInChildren<Transform>(true).Length && audio == p.GetComponents<AudioSource>().Length, "InitializeUI is not idempotent.");
            p.StartGame();
            Require(p.Sim.Phase == GamePhase.Playing && p.Sim.Equipment == EquipmentType.Pistol && p.Sim.RouteIndex == 0,
                "Campaign did not start on the first street with the original pistol.");
            while (!p.Sim.Enemies.Any(e => e.IsPresent)) yield return null;
            var enemy = Object.FindObjectsOfType<EnemyController>().First(c => c.State.IsPresent);
            var animation = enemy.GetComponentInChildren<Animation>();
            Require(animation != null && enemy.HasLegacyAnimation && enemy.HasRequiredAnimationClips && enemy.HasBoneHitProxies && enemy.HasMuzzleAnchor && enemy.HitProxiesEnabled, "Imported enemy animation/anchors/hit proxies are incomplete.");
            float animationDeadline = Time.realtimeSinceStartup + 0.25f;
            while (!animation.isPlaying && Time.realtimeSinceStartup < animationDeadline) yield return null;
            var clip = animation.Cast<AnimationState>().FirstOrDefault(s => animation.IsPlaying(s.name));
            Require(clip != null, "Enemy animation is not actually playing. active=" + animation.gameObject.activeInHierarchy +
                " enabled=" + animation.enabled + " frozen=" + enemy.AnimationFrozen + " states=" +
                string.Join(";", animation.Cast<AnimationState>().Select(s =>
                    $"{s.name}:enabled={s.enabled},speed={s.speed},time={s.time},weight={s.weight}")));
            float clipTime = clip.time, elapsedBefore = p.Sim.Elapsed, until = Time.realtimeSinceStartup + 1f;
            bool advanced = false;
            while (Time.realtimeSinceStartup < until)
            {
                if (Mathf.Abs(clip.time - clipTime) > 0.001f && p.Sim.Elapsed > elapsedBefore)
                { advanced = true; break; }
                yield return null;
            }
            Require(advanced, $"Playing simulation/animation did not advance: phase={p.Sim.Phase} safety={p.SafetyPaused} " +
                $"elapsed={p.Sim.Elapsed}/{elapsedBefore} clip={clip.time}/{clipTime} frozen={enemy.AnimationFrozen}.");
            p.TogglePause();
            for (int i = 0; i < 2; i++) yield return null;
            Require(p.Sim.Phase == GamePhase.Paused, "TogglePause failed.");
            string paused = JsonUtility.ToJson(p.Sim);
            clipTime = clip.time; var position = enemy.transform.position;
            string pausedUI = CheckHud(hud, GamePhase.Paused);
            Require(pausedUI != readyUI, "Paused HUD did not change visible text.");
            until = Time.realtimeSinceStartup + 0.15f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Require(enemy.AnimationFrozen && JsonUtility.ToJson(p.Sim) == paused && enemy.transform.position == position &&
                Mathf.Abs(clip.time - clipTime) < 0.0001f, "Pause did not freeze full simulation, transform and Animation.");
            p.TogglePause();
            yield return null;
            Require(p.Sim.Phase == GamePhase.Playing, "Resume failed.");
            clipTime = clip.time; until = Time.realtimeSinceStartup + 0.1f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Require(!enemy.AnimationFrozen && clip.time != clipTime && JsonUtility.ToJson(p.Sim) != paused, "Resume did not restart simulation and Animation.");
            var hitProxy = AimAt(p, enemy);
            int hp = enemy.State.Hp, shots = p.Sim.Shots;
            // Hardware-independent integration: actual Physics hit -> combat API -> real player Update/visuals.
            Require(p.Sim.TryShoot(hitProxy.EnemyId, hitProxy.IsHeadshot, out bool hit, out bool killed, out _) &&
                hit && killed, "Combat rejected the physical headshot.");
            Require(p.Sim.Shots == shots + 1 && enemy.State.Hp < hp && enemy.State.Dead, "Physical headshot did not damage/kill the target.");
            for (int i = 0; i < 2; i++) yield return null;
            Require(!enemy.HitProxiesEnabled && enemy.GetComponentsInChildren<Collider>(true).All(c => !c.enabled), "Dead enemy still has enabled colliders.");
            Physics.SyncTransforms();
            Require(!Physics.Raycast(p.RightController.position, p.RightController.forward, out var deadHit, 2f) ||
                deadHit.collider.GetComponent<EnemyHitProxy>()?.EnemyId != enemy.State.Id, "Dead target still blocks physical rays.");
            while (!p.Sim.Enemies.Any(e => e.IsPresent)) yield return null;
            var captured = Object.FindObjectsOfType<EnemyController>().First(c => c.State.IsPresent);
            Require(p.Sim.Equip(EquipmentType.Camera), "Cannot equip capture camera.");
            yield return null;
            Require(p.FoldingCameraModel.activeSelf && !p.SmgModel.activeSelf, "Equipment visuals did not switch.");
            hitProxy = AimAt(p, captured);
            Require(p.Sim.TryTakePhoto(hitProxy.EnemyId, out bool taken) && taken, "Combat rejected the physical capture.");
            captured.TriggerCapture();
            Require(captured.State.Captured && p.Sim.Captures == 1, "Physical capture did not register.");
            yield return null;
            var scale = captured.transform.localScale;
            Require(captured.TerminalVisualActive && !captured.HitProxiesEnabled && scale.x < 1 && captured.gameObject.activeSelf, "Capture did not begin visible shrinking.");
            p.TogglePause();
            for (int i = 0; i < 2; i++) yield return null;
            scale = captured.transform.localScale; paused = JsonUtility.ToJson(p.Sim);
            until = Time.realtimeSinceStartup + 0.15f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Require(captured.AnimationFrozen && captured.gameObject.activeSelf && captured.transform.localScale == scale &&
                JsonUtility.ToJson(p.Sim) == paused, "Paused capture scale/state advanced.");
            p.TogglePause();
            float smallest = scale.x;
            while (captured && captured.gameObject.activeSelf) { smallest = Mathf.Min(smallest, captured.transform.localScale.x); yield return null; }
            Require(smallest < scale.x, "Capture did not resume shrinking.");
            // A failed later mission retries its own checkpoint, rather than discarding campaign progress.
            p.Sim.UnlockedStage = 2;
            p.QuitGame();
            p.SelectMission(1); p.SelectMission(1);
            p.StartSelectedMission();
            Require(p.Sim.StageIndex == 2, "Mission selection did not start the selected unlocked mission.");
            p.Sim.ApplyPlayerDamage(25); p.Sim.RequestReload();
            p.XROrigin.position += new Vector3(2, 0, -8);
            p.XROrigin.rotation = Quaternion.Euler(0, 90, 0);
            p.RetryCurrentMission();
            Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 2 && p.Sim.Health == 100 &&
                p.Sim.StageTime == 0 && p.Sim.Ammo == p.Sim.CurrentWeapon.Capacity &&
                Mathf.Abs(p.HeadCamera.position.z - GameSimulation.Stages[2].RigZ) < 0.01f &&
                Quaternion.Angle(p.XROrigin.rotation, rotation) < 0.01f &&
                !p.SafetyPaused && string.IsNullOrEmpty(p.SafetyMessage), "Retry did not restore the current mission/rig/loadout.");
            for (int i = 0; i < 2; i++) yield return null;
            var controllers = Object.FindObjectsOfType<EnemyController>(true);
            Require(controllers.Length <= 24 && controllers.All(c => !c.gameObject.activeSelf),
                "Retry left stale active enemies or preallocated an entire mission.");
            p.QuitGame();
            for (int i = 0; i < 3; i++) yield return null;
            Require(p.Sim.Phase == GamePhase.Ready && p.HasCheckpoint && p.Sim.UnlockedStage >= 2, "Quit discarded checkpoint or did not return Ready.");
            string returnedUI = CheckHud(hud, GamePhase.Ready);
            Require(!p.SafetyPaused && string.IsNullOrEmpty(p.SafetyMessage) &&
                returnedUI.Contains("血战上海滩"), "Quit did not restore a clean Ready menu.");
            CheckPersistence(p);
            p.ContinueCampaign();
            Require(p.Sim.StageIndex == 2 && p.Sim.Phase == GamePhase.Playing, "Continue lost the saved mission checkpoint.");
            p.QuitGame();
            CheckSecondaryShortcuts(p);
            foreach (var step in PhysicalShotChecks(p)) yield return step;
            foreach (var step in IndependentLeftGrenadeChecks(p)) yield return step;
            foreach (var step in ExplosionHitMarkerChecks(p)) yield return step;
            foreach (var step in CheckEnemyPhysicsPose(p)) yield return step;
            foreach (var step in HudLifecycleChecks(p)) yield return step;
            Note("PASS 真实帧循环：Ready、Start、Pause/Resume、物理爆头/收影、死敌碰撞禁用、收影缩放暂停、本关重试、退出保存、持久化重载和继续。");
            Note("范围：真实场景Pose驱动同一枪口/物理/特效管线；未验证OpenXR硬件按钮采样，未伪造已追踪设备。");
        }

        private static IEnumerable HudLifecycleChecks(VRPlayerController p)
        {
            SelectFixtureMission(p, 2);
            while (p.RouteEncounter.Transitioning) yield return null;
            Pose left = new Pose(p.LeftController.position, p.LeftController.rotation);
            int stock = p.Sim.GrenadeCount, friendly = ActiveFriendlyProjectiles(p);
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
            Require(p.LeftGrenadeHeld, "HUD lifecycle fixture could not arm a grenade.");
            var hud = p.GetComponent<ShanghaiVRHud>();
            hud.enabled = false;
            Require(!p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock && ActiveFriendlyProjectiles(p) == friendly,
                "Disabling HUD did not cancel the pending left throw without consuming stock.");
            Object.Destroy(hud);
            yield return null;
            Require(!p.GetComponentsInChildren<Canvas>(true).Any(c => c.name == "Left Grenade HUD"),
                "HUD teardown orphaned the left grenade canvas on the controller.");
            var recreated = p.gameObject.AddComponent<ShanghaiVRHud>();
            recreated.InitializeUI();
            yield return null;
            Require(p.GetComponentsInChildren<Canvas>(true).Count(c => c.name == "Left Grenade HUD") == 1,
                "HUD recreation did not restore exactly one left grenade canvas.");
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            Require(p.Sim.GrenadeCount == stock && ActiveFriendlyProjectiles(p) == friendly,
                "HUD recreation accepted the old grip release.");
            p.StartNewCampaign(); p.QuitGame();
            Note("PASS HUD生命周期：真实禁用/销毁取消待投掷，旧松把无效，Canvas重建唯一。");
        }

        private static IEnumerable PhysicalShotChecks(VRPlayerController p)
        {
            p.StartNewCampaign();
            while (p.RouteEncounter.Transitioning) yield return null;
            foreach (var driver in Object.FindObjectsOfType<TrackedPoseDriver>()) driver.enabled = false;
            p.HeadCamera.localPosition = new Vector3(0, 1.65f, 0);
            p.HeadCamera.localRotation = Quaternion.identity;
            Vector3 hand = p.HeadCamera.position + new Vector3(.18f, -.13f, -.32f);
            var aim = new Pose(hand, Quaternion.LookRotation(Vector3.back));
            p.RightController.SetPositionAndRotation(aim.position, aim.rotation);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "QA physical shot target";
            wall.transform.position = p.HeadCamera.position + Vector3.back * 4;
            wall.transform.localScale = new Vector3(6, 4, .12f);
            GameObject guard = null;
            try
            {
                Physics.SyncTransforms();
                object solution = InvokePlayer(p, "ResolveShot", aim);
                var contact = ShotValue<RaycastHit>(solution, "Hit");
                Require(!p.AimBlocked && ShotValue<bool>(solution, "HasHit") && contact.collider.gameObject == wall &&
                    Vector3.Distance(p.AimPoint, contact.point) < .0001f, "Reticle did not resolve nearest physical wall.");
                Ray ray = ShotValue<Ray>(solution, "Ray");
                Require(Vector3.Distance(ray.origin, p.ActiveMuzzlePoint.position) < .0001f, "Shot starts away from active muzzle.");
                int ammo = p.Sim.Ammo, shots = p.Sim.Shots;
                InvokePlayer(p, "UpdateAimPreview", aim);
                CheckCrosshair(p, false);
                CheckReticleDistanceAndSize(p, wall, aim);
                guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                guard.name = "QA unrelated foreground between observer and aim contact";
                guard.transform.position = p.HeadCamera.position + Vector3.back + Vector3.right * .045f;
                guard.transform.localScale = new Vector3(.08f, 3f, .035f);
                Physics.SyncTransforms();
                solution = InvokePlayer(p, "ResolveShot", aim);
                Require(!p.AimBlocked && ShotValue<RaycastHit>(solution, "Hit").collider.gameObject == wall &&
                    p.AimObserverBlocked, "Observer-specific foreground was not distinguished from the muzzle target.");
                InvokePlayer(p, "UpdateAimPreview", aim);
                Require(!FindEffect("White cross reticle - outlined").gameObject.activeSelf,
                    "Overlay reticle shows through an unrelated foreground collider.");
                Object.Destroy(guard); guard = null;
                yield return null;
                InvokePlayer(p, "UpdateAimPreview", aim);
                CheckCrosshair(p, false);

                // Same BoxCollider: the front face occludes the observer while the muzzle hits its side.
                wall.SetActive(false);
                guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                guard.name = "QA same collider corner occlusion";
                guard.transform.position = p.HeadCamera.position + Vector3.back * 5f;
                guard.transform.localScale = new Vector3(1f, 3f, 1f);
                Vector3 cornerTarget = p.HeadCamera.position + Vector3.right * .5f + Vector3.back * 5.1f;
                Vector3 cornerHand = p.HeadCamera.position + Vector3.right * .65f;
                var cornerAim = new Pose(cornerHand, Quaternion.LookRotation(cornerTarget - cornerHand));
                for (int iteration = 0; iteration < 3; iteration++)
                {
                    solution = InvokePlayer(p, "ResolveShot", cornerAim);
                    cornerAim.rotation = Quaternion.LookRotation(cornerTarget - ShotValue<Ray>(solution, "Ray").origin);
                }
                p.RightController.SetPositionAndRotation(cornerAim.position, cornerAim.rotation);
                Physics.SyncTransforms();
                solution = InvokePlayer(p, "ResolveShot", cornerAim);
                Require(!p.AimBlocked && ShotValue<bool>(solution, "HasHit") &&
                    ShotValue<RaycastHit>(solution, "Hit").collider.gameObject == guard && p.AimObserverBlocked,
                    "Same-collider front face incorrectly exempted a side-surface aim point from observer occlusion.");
                InvokePlayer(p, "UpdateAimPreview", cornerAim);
                Require(!FindEffect("White cross reticle - outlined").gameObject.activeSelf,
                    "Overlay reticle rendered around a same-collider corner.");
                Object.Destroy(guard); guard = null;
                wall.SetActive(true);
                p.RightController.SetPositionAndRotation(aim.position, aim.rotation);
                Physics.SyncTransforms();
                yield return null;
                InvokePlayer(p, "UpdateAimPreview", aim);
                CheckCrosshair(p, false);
                InvokePlayer(p, "FireFromPose", aim);
                Require(p.Sim.Ammo == ammo - 1 && p.Sim.Shots == shots + 1, "Pose-based native firing did not consume one round.");
                InvokePlayer(p, "UpdateAimPreview", aim);
                Require(!FindEffect("Confirmed hit marker").gameObject.activeSelf, "A wall impact displayed an enemy hit marker.");
                var traces = Object.FindObjectsOfType<LineRenderer>().Where(l => l.name == "Shot tracer").ToArray();
                Require(traces.Any(l => l.positionCount == 2 && Vector3.Distance(l.GetPosition(0), ray.origin) < .0001f &&
                    Vector3.Distance(l.GetPosition(1), contact.point) < .0001f), "Visible tracer does not end at actual physics contact.");
                CheckWeaponHud(p, p.GetComponent<ShanghaiVRHud>());
                CheckHudSightlines(p.HeadCamera);
                while (p.Sim.Cooldown > 0) yield return null;
                guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                guard.name = "QA thin wall between head and hand";
                guard.transform.position = p.HeadCamera.position + Vector3.back * .16f;
                guard.transform.localScale = new Vector3(2, 3, .035f);
                Physics.SyncTransforms();
                solution = InvokePlayer(p, "ResolveShot", aim);
                contact = ShotValue<RaycastHit>(solution, "Hit");
                Require(p.AimBlocked && contact.collider.gameObject == guard &&
                    Vector3.Distance(p.AimPoint, contact.point) < .0001f, "Hand and muzzle beyond a thin wall bypass head-to-hand obstruction.");
                InvokePlayer(p, "UpdateAimPreview", aim);
                CheckCrosshair(p, true);
                shots = p.Sim.Shots;
                InvokePlayer(p, "FireFromPose", aim);
                Require(p.Sim.Shots == shots + 1 && !Object.FindObjectsOfType<LineRenderer>().Any(l => l.name == "Shot tracer"),
                    "Blocked firing displayed a tracer beyond the blocker.");
                Object.Destroy(guard); guard = null;
                yield return null;
                while (p.Sim.Cooldown > 0) yield return null;
                solution = InvokePlayer(p, "ResolveShot", aim);
                ray = ShotValue<Ray>(solution, "Ray");
                Vector3 incoming = ray.GetPoint(1.4f);
                InvokePlayer(p, "SpawnProjectile", 0, incoming, Vector3.zero, true, true, 3f, 15, null, null, false);
                var projectileField = typeof(VRPlayerController).GetField("_projectiles", BindingFlags.Instance | BindingFlags.NonPublic);
                var projectiles = (Array)projectileField.GetValue(p);
                string projectileBefore = JsonUtility.ToJson(projectiles.GetValue(0));
                p.TogglePause();
                InvokePlayer(p, "TickProjectiles", .05f);
                Require(projectileBefore == JsonUtility.ToJson(projectiles.GetValue(0)), "Pause advanced a live projectile.");
                p.TogglePause();
                solution = InvokePlayer(p, "ResolveShot", aim);
                Require(ShotValue<int>(solution, "ProjectileIndex") == 0 && !ShotValue<bool>(solution, "HasHit"),
                    "Incoming grenade/rocket is not interceptable before a farther wall.");
                int health = p.Sim.Health;
                InvokePlayer(p, "FireFromPose", aim);
                Require(!(bool)projectiles.GetValue(0).GetType().GetField("Active").GetValue(projectiles.GetValue(0)) &&
                    p.Sim.Health == health, "Projectile interception did not neutralize its damage.");
                SelectFixtureMission(p, 14);
                while (p.RouteEncounter.Transitioning) yield return null;
                hand = p.HeadCamera.position + new Vector3(.18f, -.13f, -.32f);
                aim = new Pose(hand, Quaternion.LookRotation(Vector3.back));
                wall.transform.position = p.HeadCamera.position + Vector3.back * 4;
                Physics.SyncTransforms();
                Require(p.Sim.Equip(EquipmentType.Grenade), "Grenade cannot be equipped for ballistic validation.");
                solution = InvokePlayer(p, "ResolveShot", aim);
                Require(ShotValue<int>(solution, "PathCount") > 2 && !p.AimBlocked &&
                    ShotValue<RaycastHit>(solution, "Hit").collider.gameObject == wall, "Grenade arc does not resolve first physical obstruction.");
                foreach (var tick in DisplayStation(p, 2)) yield return tick;
                foreach (var enemy in p.Sim.Enemies.Where(e => e.Wave == 2 && e.Entry == EnemyEntry.Mounted)) enemy.Dead = true;
                Require(p.Sim.CollectSupply(), "Defeated mount guard did not release the fixed gun.");
                Require(p.Sim.Equip(EquipmentType.HeavyGun), "Mounted weapon is unavailable in the tank mission.");
                wall.transform.position = p.HeadCamera.position + Vector3.back * 4;
                Physics.SyncTransforms();
                aim = AimPoseForPoint(p, wall.transform.position);
                solution = InvokePlayer(p, "ResolveShot", aim);
                Require(Vector3.Dot(p.ActiveWeaponTransform.position - p.HeadCamera.position, p.HeadCamera.forward) > .3f &&
                    !p.AimBlocked && ShotValue<RaycastHit>(solution, "Hit").collider.gameObject == wall,
                    "Mounted weapon is behind the player or cannot shoot above the barricade.");
                CheckWeaponHud(p, p.GetComponent<ShanghaiVRHud>());
                ammo = p.Sim.Ammo;
                InvokePlayer(p, "FireFromPose", aim);
                Require(p.Sim.Ammo == ammo - 1, "Mounted weapon cannot fire through the native pose pipeline.");
                SelectFixtureMission(p, 2);
                while (p.RouteEncounter.Transitioning) yield return null;
                var civilian = p.RouteEncounter.Props.Single(t => t.Kind == RouteFeature.Civilian && t.gameObject.activeSelf);
                int civilianHealth = p.Sim.ObjectiveHealth;
                Require(FireAtProp(p,civilian) && p.Sim.ObjectiveHealth < civilianHealth,
                    "Hitting the visible civilian did not affect the escort rules.");
                SelectFixtureMission(p, 12);
                foreach (var tick in DisplayStation(p, 1)) yield return tick;
                while (p.Sim.RouteTime < .4f) yield return null;
                float ride = p.RouteEncounter.RideDistance, time = p.Sim.RouteTime;
                p.TogglePause();
                for (int frame = 0; frame < 12; frame++) yield return null;
                Require(Mathf.Approximately(ride,p.RouteEncounter.RideDistance) && p.Sim.RouteTime == time,
                    "Pause advanced the moving carriage or route clock.");
                p.TogglePause();
                while (p.Sim.RouteTime < time + .2f) yield return null;
                Require(p.RouteEncounter.RideDistance>ride && Mathf.Abs(p.HeadCamera.position.z-p.Sim.RouteZ)<.01f,
                    "Moving carriage does not resume independently of physical head pose.");
                Note("PASS 实际射击管线：准星/枪口/命中/曳光同源、薄墙拦截、持枪HUD、敌方投射物拦截、手雷弧线首碰撞。");
                Note("PASS 场景交互：射中实际平民触发误伤；登车后场景行进，暂停冻结、恢复继续，头部位置不被拖动。");
            }
            finally
            {
                if (guard) Object.Destroy(guard);
                Object.Destroy(wall);
                p.StartNewCampaign(); p.QuitGame();
            }
        }

        private static Transform FindEffect(string name) => Object.FindObjectsOfType<Transform>(true)
            .Single(t => t.name == name && t.gameObject.scene.IsValid());

        private static void CheckCrosshair(VRPlayerController p, bool blocked)
        {
            var reticle = FindEffect("White cross reticle - outlined");
            var outline = FindEffect("Reticle contrast outline");
            Require(reticle.gameObject.activeSelf && outline.gameObject.activeSelf, "Outlined crosshair is not visible.");
            var renderer = reticle.GetComponent<MeshRenderer>();
            Require(renderer.sharedMaterial.name.Contains(blocked ? "hostile" : "reticle white"),
                "Crosshair did not show the expected clear/blocked colour.");
            Require(renderer.sharedMaterial.shader.name == "ShanghaiVR/StereoOverlayUnlit" &&
                renderer.sharedMaterial.renderQueue >= 4000,
                "Crosshair is not using the stereo overlay pass and can be depth-clipped by its own surface.");
            Require(outline.GetComponent<MeshRenderer>().sharedMaterial.name.Contains("dark outline"),
                "Crosshair contrast outline is missing.");
            Require(Vector3.Distance(reticle.position, p.AimPoint) <= .035f, "Crosshair drifted from the actual shot contact.");
            Vector3 toHead = (p.HeadCamera.position - reticle.position).normalized;
            Require(Vector3.Dot(reticle.forward, toHead) > .995f, "Crosshair thins on an oblique surface instead of facing the viewer.");
            var camera = p.HeadCamera.GetComponent<Camera>();
            foreach (float eyeOffset in new[] { -.032f, .032f })
            {
                Vector3 eye = p.HeadCamera.position + p.HeadCamera.right * eyeOffset;
                float eyeDistance = Vector3.Distance(eye, reticle.position);
                // At a 16 cm head-to-hand blocker the red contact and wrist warning are the cue;
                // do not confuse extreme near-plane parallax with the normal-distance readability check.
                if (eyeDistance < .30f)
                {
                    Require(eyeDistance > camera.nearClipPlane, "Blocked contact is clipped by the near plane.");
                    continue;
                }
                Vector3 equivalentPoint = reticle.position + p.HeadCamera.position - eye;
                Vector3 viewport = camera.WorldToViewportPoint(equivalentPoint);
                Require(viewport.z > 0 && viewport.x > .01f && viewport.x < .99f && viewport.y > .01f && viewport.y < .99f,
                    "Crosshair is not readable from both eye offsets.");
            }
        }

        private static void CheckReticleDistanceAndSize(VRPlayerController p, GameObject wall, Pose aim)
        {
            var reticle = FindEffect("White cross reticle - outlined");
            Vector3 originalPosition = wall.transform.position;
            Quaternion originalRotation = wall.transform.rotation;
            float originalScale = p.ReticleScale;
            bool originalVisibility = p.ReticleVisible;
            int originalLayer = wall.layer;
            LayerMask originalMask = p.ObstacleMask;
            wall.layer = 30; p.ObstacleMask = 1 << 30;
            try
            {
                if (!originalVisibility) p.ToggleReticle();

                float Measure()
                {
                    object shot = InvokePlayer(p, "ResolveShot", aim);
                    Require(ShotValue<bool>(shot, "HasHit") && ShotValue<RaycastHit>(shot, "Hit").collider.gameObject == wall,
                        "Reticle measurement hit an unrelated collider instead of the moved test wall.");
                    InvokePlayer(p, "UpdateAimPreview", aim);
                    return reticle.localScale.x / Vector3.Distance(reticle.position, p.HeadCamera.position);
                }
                void SetScale(float target)
                {
                    int guard = 0;
                    while (p.ReticleScale > target + .001f && guard++ < 24) p.AdjustReticleSize(-1);
                    while (p.ReticleScale < target - .001f && guard++ < 48) p.AdjustReticleSize(1);
                    Require(Mathf.Approximately(p.ReticleScale, target), "Reticle scale did not reach " + target);
                    Measure();
                }

                SetScale(1f);
                var angular = new List<float>();
                var measuredDistances = new List<float>();
                foreach (float distance in new[] { 1.2f, 4f, 25f })
                {
                    wall.transform.position = p.HeadCamera.position + Vector3.back * distance;
                    Physics.SyncTransforms();
                    Measure();
                    CheckCrosshair(p, false);
                    float actualDistance = Vector3.Distance(p.HeadCamera.position, p.AimPoint);
                    Require(Mathf.Abs(actualDistance - distance) < .25f, "Moved wall contact did not match the requested distance.");
                    measuredDistances.Add(actualDistance);
                    angular.Add(reticle.localScale.x / Vector3.Distance(reticle.position, p.HeadCamera.position));
                }
                Require(measuredDistances[1] - measuredDistances[0] > 2f && measuredDistances[2] - measuredDistances[1] > 20f,
                    "Distance fixture did not actually change its contact distance.");
                float minimum = angular.Min(), maximum = angular.Max();
                Require((maximum - minimum) / minimum < .03f,
                    "Crosshair angular size differs at 1.2/4/25m: " + string.Join(",", angular));

                wall.transform.position = originalPosition;
                wall.transform.rotation = Quaternion.Euler(0f, 37f, 0f);
                Physics.SyncTransforms(); Measure(); CheckCrosshair(p, false);
                wall.transform.rotation = originalRotation;
                Physics.SyncTransforms(); Measure();
                float unit = reticle.localScale.x / Vector3.Distance(reticle.position, p.HeadCamera.position);
                SetScale(1.15f);
                float enlarged = reticle.localScale.x / Vector3.Distance(reticle.position, p.HeadCamera.position);
                Require(Mathf.Abs(enlarged / unit - 1.15f) < .02f, "Rendered scale ignores the 115% setting.");
                SetScale(.7f);
                float small = reticle.localScale.x / Vector3.Distance(reticle.position, p.HeadCamera.position);
                Require(Mathf.Abs(small / unit - .7f) < .02f, "Rendered scale ignores the 70% boundary.");
                p.AdjustReticleSize(-1); Measure();
                Require(Mathf.Approximately(p.ReticleScale, .7f), "Reticle scale exceeded its lower clamp.");
                SetScale(1.6f);
                float large = reticle.localScale.x / Vector3.Distance(reticle.position, p.HeadCamera.position);
                Require(Mathf.Abs(large / unit - 1.6f) < .02f, "Rendered scale ignores the 160% boundary.");
                p.AdjustReticleSize(1); Measure();
                Require(Mathf.Approximately(p.ReticleScale, 1.6f), "Reticle scale exceeded its upper clamp.");
                SetScale(originalScale);

                Vector3 pointBeforeToggle = p.AimPoint;
                p.ToggleReticle();
                Require(!p.ReticleVisible && !reticle.gameObject.activeSelf &&
                    Vector3.Distance(pointBeforeToggle, p.AimPoint) < .001f,
                    "Hiding the reticle changed the real shot query or left its renderer active.");
                p.ToggleReticle();
                Require(p.ReticleVisible && reticle.gameObject.activeSelf, "Reticle toggle did not restore visibility.");
                wall.transform.position = originalPosition;
                wall.transform.rotation = originalRotation;
                Physics.SyncTransforms(); Measure();
            }
            finally
            {
                wall.layer = originalLayer; p.ObstacleMask = originalMask;
                wall.transform.position = originalPosition; wall.transform.rotation = originalRotation;
                Physics.SyncTransforms();
            }
        }

        private static IEnumerable IndependentLeftGrenadeChecks(VRPlayerController p)
        {
            SelectFixtureMission(p, 2);
            while (p.RouteEncounter.Transitioning) yield return null;
            foreach (var driver in Object.FindObjectsOfType<TrackedPoseDriver>()) driver.enabled = false;
            p.HeadCamera.localPosition = new Vector3(0f, 1.65f, 0f);
            p.HeadCamera.localRotation = Quaternion.identity;
            var left = new Pose(p.HeadCamera.position + new Vector3(-.25f, -.18f, -.34f), Quaternion.LookRotation(Vector3.back));
            var right = new Pose(p.HeadCamera.position + new Vector3(.25f, -.15f, -.34f), Quaternion.LookRotation(Vector3.back));
            p.LeftController.SetPositionAndRotation(left.position, left.rotation);
            p.RightController.SetPositionAndRotation(right.position, right.rotation);
            int stock = p.Sim.GrenadeCount, ammo = p.Sim.Ammo, shots = p.Sim.Shots;
            // Same detector and validity hook as PollOpenXRInputs; an unknown sample must cancel, not throw.
            var sampledField = typeof(VRPlayerController).GetField("_leftInput", BindingFlags.Instance | BindingFlags.NonPublic);
            object sampledHand = sampledField.GetValue(p);
            var sampledType = sampledHand.GetType();
            sampledType.GetField("Tracked").SetValue(sampledHand, true);
            var sampleValues = sampledType.GetMethod("SampleValues");
            void SampleGrip(bool held, bool valid, bool secondary = false)
            {
                sampleValues.Invoke(sampledHand, new object[] { false, secondary, false, held, false, Vector2.zero, valid });
                sampledField.SetValue(p, sampledHand);
                InvokePlayer(p, "CancelInvalidLeftGripSample");
                if ((bool)sampledType.GetField("Ready").GetValue(sampledHand))
                    InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, (bool)sampledType.GetField("Grip").GetValue(sampledHand),
                        (bool)sampledType.GetField("GripPressed").GetValue(sampledHand), (bool)sampledType.GetField("GripReleased").GetValue(sampledHand));
            }
            SampleGrip(false, true); SampleGrip(true, true, true);
            Require(p.LeftGrenadeHeld, "Sampled grip did not acquire a grenade.");
            int sampledProjectiles = ActiveFriendlyProjectiles(p);
            InvokePlayer(p, "HandleSecondaryInput", true, 40f);
            SampleGrip(false, false, true);
            bool phantomPause = (bool)InvokePlayer(p, "HandleSecondaryInput", false, 40.1f);
            Require(!phantomPause && p.Sim.Phase == GamePhase.Playing,
                "Missing grip sample turned the cleared B/Y state into a short-release pause.");
            SampleGrip(true, true); SampleGrip(false, true);
            Require(!p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock && ActiveFriendlyProjectiles(p) == sampledProjectiles,
                "Hold -> missing sample -> held -> release threw or consumed the stale grenade.");
            var rightField = typeof(VRPlayerController).GetField("_rightInput", BindingFlags.Instance | BindingFlags.NonPublic);
            object rightHand = rightField.GetValue(p);
            var rightType = rightHand.GetType();
            rightType.GetField("Tracked").SetValue(rightHand, true);
            void SampleRightPause(bool held)
            {
                rightType.GetMethod("SampleValues").Invoke(rightHand,
                    new object[] { false, held, false, false, false, Vector2.zero, true });
                rightField.SetValue(p, rightHand);
            }
            SampleRightPause(false); SampleRightPause(true);
            InvokePlayer(p, "HandleSecondaryInput", true, 45f);
            SampleGrip(false, false);
            SampleRightPause(false);
            InvokePlayer(p, "CancelInvalidLeftGripSample");
            bool validPause = (bool)InvokePlayer(p, "HandleSecondaryInput", false, 45.1f);
            Require(validPause && p.Sim.Phase == GamePhase.Paused,
                "An unrelated missing left grip suppressed a valid right-hand B release.");
            p.TogglePause();
            Note("PASS 缺样取消：未知握把不出雷、不假放开B/Y，另一手有效暂停仍能分派，库存不变。");
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
            Require(p.LeftGrenadeHeld && p.LeftGrenadePreviewCount > 2 && !p.LeftGrenadeBlocked,
                "Left grip did not acquire a grenade with a visible ballistic preview.");
            var leftVisual = FindEffect("Left hand independent grenade");
            var leftHand = FindEffect("Hua Chenglong - left grenade hand");
            Require(leftVisual.gameObject.activeInHierarchy && leftHand.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled) &&
                p.ActiveWeaponTransform && p.ActiveWeaponTransform.gameObject.activeInHierarchy,
                "Left grenade/hand and right weapon are not simultaneously visible.");
            Require(FindEffect("Left grenade trajectory").gameObject.activeSelf &&
                FindEffect("Left grenade landing marker").gameObject.activeSelf,
                "Left grenade trajectory or landing marker is not visible.");
            InvokePlayer(p, "FireFromPose", right);
            Require(p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock && p.Sim.Ammo == ammo - 1 &&
                p.Sim.Shots == shots + 1 && p.Sim.Equipment == EquipmentType.Pistol,
                "Right firing while holding a left grenade changed equipment or shared stock.");
            Require(p.Sim.RequestReload() && p.Sim.ReloadLeft > 0f, "Left-trigger reload path no longer works while holding.");
            yield return null;
            left.position += Vector3.back * .10f;
            p.LeftController.SetPositionAndRotation(left.position, left.rotation);
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, false, false);
            Vector3 previewOrigin = p.LeftGrenadeOrigin;
            float reload = p.Sim.ReloadLeft;
            bool previewBlocked = p.LeftGrenadeBlocked;
            int previewCount = p.LeftGrenadePreviewCount;
            int friendlyBefore = ActiveFriendlyProjectiles(p);
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            int friendlyAfter = ActiveFriendlyProjectiles(p);
            Require(!leftVisual.gameObject.activeSelf && !FindEffect("Left grenade trajectory").gameObject.activeSelf &&
                !FindEffect("Left grenade landing marker").gameObject.activeSelf,
                "Released left grenade visuals or trajectory remained behind.");
            Require(!p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock - 1 &&
                friendlyAfter == friendlyBefore + 1 && p.Sim.Equipment == EquipmentType.Pistol &&
                p.Sim.ReloadLeft == reload, $"Left release mismatch: held={p.LeftGrenadeHeld} stock={p.Sim.GrenadeCount}/{stock} " +
                $"friendly={friendlyBefore}->{friendlyAfter} equipment={p.Sim.Equipment} reload={p.Sim.ReloadLeft}/{reload} " +
                $"blocked={previewBlocked} path={previewCount} origin={previewOrigin}");
            var projectiles = ProjectileArray(p);
            Require(projectiles.Cast<object>().Any(item => (bool)item.GetType().GetField("Active").GetValue(item) &&
                !(bool)item.GetType().GetField("Hostile").GetValue(item) &&
                Vector3.Distance((Vector3)item.GetType().GetField("Position").GetValue(item), previewOrigin) < .0001f),
                "Actual left projectile origin differs from the previewed release origin.");

            // A pending hold is cancelled by pause; the already released projectile remains frozen, not deleted.
            string frozen = ProjectileSnapshot(p);
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
            Require(p.LeftGrenadeHeld, "Could not arm the pause cancellation fixture.");
            p.TogglePause();
            InvokePlayer(p, "TickProjectiles", .05f);
            int pausedStock = p.Sim.GrenadeCount;
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            Require(!p.LeftGrenadeHeld && p.Sim.GrenadeCount == pausedStock && frozen == ProjectileSnapshot(p),
                "Pause released a pending grenade or advanced an already live projectile.");
            p.TogglePause();
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            Require(p.Sim.GrenadeCount == pausedStock && ActiveFriendlyProjectiles(p) == friendlyBefore + 1,
                "An old grip release threw after resume without a new deliberate press.");

            // Focus/tracking safety uses the same cancellation path and also requires a fresh hold.
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
            InvokePlayer(p, "OnApplicationFocus", false);
            Require(!p.LeftGrenadeHeld && p.Sim.GrenadeCount == pausedStock, "Focus loss left a pending grenade armed.");
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            InvokePlayer(p, "OnApplicationFocus", true);
            p.TogglePause();
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            Require(p.Sim.GrenadeCount == pausedStock, "Focus recovery converted an old release into a throw.");

            // Moving a wall between head and grip after acquisition blocks release without consuming stock.
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
            var guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            guard.name = "QA left grip obstruction";
            guard.transform.position = p.HeadCamera.position + (left.position - p.HeadCamera.position) * .55f;
            guard.transform.localScale = new Vector3(2f, 3f, .035f);
            Physics.SyncTransforms();
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, false, false);
            Require(p.LeftGrenadeBlocked, "Left preview passes through a grip-to-head wall.");
            friendlyBefore = ActiveFriendlyProjectiles(p);
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            Require(p.Sim.GrenadeCount == pausedStock && ActiveFriendlyProjectiles(p) == friendlyBefore,
                "A blocked left grip spawned or consumed a grenade.");
            Object.Destroy(guard);
            yield return null;

            // A ray cannot escape a collider containing its origin. The head-overlap guard must fail closed too.
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
            guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            guard.name = "QA head embedded in thin wall";
            guard.transform.position = p.HeadCamera.position;
            guard.transform.localScale = new Vector3(2f, 3f, .08f);
            Physics.SyncTransforms();
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, false, false);
            Require(p.LeftGrenadeBlocked, "Head embedded in a wall did not block the left release.");
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, false, false, true);
            Require(p.Sim.GrenadeCount == pausedStock, "Head-inside-wall release consumed a grenade.");
            Object.Destroy(guard); guard = null;
            yield return null;

            InvokePlayer(p, "UpdateLeftGrenadeFromPose", left, true, true, false);
            yield return null;
            Pose fast = left; fast.position += Vector3.right * 20f;
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", fast, true, false, false);
            Require(p.LeftGrenadeVelocity.magnitude <= 12.001f, "Left-hand release velocity exceeded its safety cap.");
            var inputField = typeof(VRPlayerController).GetField("_leftInput", BindingFlags.Instance | BindingFlags.NonPublic);
            object snapInput = inputField.GetValue(p);
            var inputType = snapInput.GetType();
            inputType.GetField("Ready").SetValue(snapInput, true);
            inputType.GetField("Stick").SetValue(snapInput, new Vector2(.8f, 0f));
            inputField.SetValue(p, snapInput);
            typeof(VRPlayerController).GetField("_snapLatched", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(p, false);
            var historyField = typeof(VRPlayerController).GetField("_leftMotion", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(((IList)historyField.GetValue(p)).Count >= 2, "Snap fixture lacks prior motion history.");
            InvokePlayer(p, "SnapTurn");
            Require(((IList)historyField.GetValue(p)).Count == 1 && p.LeftGrenadeVelocity.magnitude < 5f,
                "Snap turn injected rig rotation into left release velocity.");
            InvokePlayer(p, "PauseForSafety", "QA tracking recovery");
            InvokePlayer(p, "UpdateLeftGrenadeFromPose", fast, false, false, true);
            Require(!p.LeftGrenadeHeld && p.Sim.GrenadeCount == pausedStock, "Tracking recovery threw a cancelled grenade.");
            p.StartNewCampaign(); p.QuitGame();
            Note("PASS 左手独立手雷：右枪射击/换弹不中断、共享库存、同源弧线、墙内释放拒绝、暂停/失焦/追踪取消且旧松把不误投。");
        }

        private static IEnumerable ExplosionHitMarkerChecks(VRPlayerController p)
        {
            SelectFixtureMission(p, 2);
            while (p.RouteEncounter.Transitioning) yield return null;
            while (Object.FindObjectsOfType<EnemyController>().Count(c => c.State.IsPresent) < 3) yield return null;
            var enemies = Object.FindObjectsOfType<EnemyController>().Where(c => c.State.IsPresent).Take(3).ToArray();
            Require(p.Sim.TryThrowGrenadeIndependent() && p.Sim.TryThrowGrenadeIndependent(),
                "Explosion chain fixture could not consume two legitimate grenades.");
            Vector3 lastBlast = Vector3.zero;
            for (int index = 0; index < enemies.Length; index++)
            {
                var enemy = enemies[index];
                Vector3 blast = enemy.State.Pos + Vector3.up * .9f;
                lastBlast = blast;
                int hp = enemy.State.Hp;
                if (index == 1) InvokePlayer(p, "ExplodeRouteProp", blast, 1.2f, 12);
                else InvokePlayer(p, "Explode", blast, 1.2f, 12, false);
                Require(enemy.State.Hp < hp || enemy.State.Dead, "Chain explosion did not damage its intended target.");
                InvokePlayer(p, "UpdateAimPreview", AimPoseForPoint(p, blast));
                Require(FindEffect("Confirmed hit marker").gameObject.activeSelf,
                    "A real blast hit was hidden by global hit accounting at index " + index);
                if (index == 1)
                {
                    Require(p.Sim.Hits == p.Sim.Shots, "Chain fixture did not reach the old Hits == Shots boundary.");
                    InvokePlayer(p, "ClearCombat", false);
                }
            }
            Require(p.Sim.Hits == p.Sim.Shots && p.Sim.GrenadeThrows == 2,
                "Explosion chain changed the legacy capped statistics unexpectedly.");
            var otherWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            otherWall.name = "QA different aim location after blast";
            otherWall.transform.SetPositionAndRotation(p.HeadCamera.position + Vector3.right * 3f + Vector3.back * 3f,
                p.HeadCamera.rotation);
            otherWall.transform.localScale = new Vector3(2f, 3f, .1f);
            Physics.SyncTransforms();
            InvokePlayer(p, "UpdateAimPreview", AimPoseForPoint(p, otherWall.transform.position));
            var marker = FindEffect("Confirmed hit marker");
            Require(marker.gameObject.activeSelf && Vector3.Distance(marker.position, lastBlast) < .04f &&
                Vector3.Distance(p.AimPoint, lastBlast) > .5f,
                "Hit marker followed the new reticle instead of remaining at the actual blast location.");
            Object.Destroy(otherWall);
            p.StartNewCampaign(); p.QuitGame();
            Note("PASS 爆炸命中反馈：连锁占满 Hits 后仍确认伤害，命中叉固定在爆炸点A而非当前准心B。");
        }

        private static Array ProjectileArray(VRPlayerController p) => (Array)typeof(VRPlayerController)
            .GetField("_projectiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p);

        private static string ProjectileSnapshot(VRPlayerController p) =>
            string.Join("|", ProjectileArray(p).Cast<object>().Select(JsonUtility.ToJson).ToArray());

        private static int ActiveFriendlyProjectiles(VRPlayerController p)
        {
            int count = 0;
            foreach (var item in ProjectileArray(p))
            {
                var type = item.GetType();
                if ((bool)type.GetField("Active").GetValue(item) && !(bool)type.GetField("Hostile").GetValue(item)) count++;
            }
            return count;
        }

        private static object InvokePlayer(VRPlayerController player, string method, params object[] arguments)
        {
            var entry = typeof(VRPlayerController).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(entry != null, "Missing player integration entry: " + method);
            return entry.Invoke(player, arguments);
        }

        private static T ShotValue<T>(object solution, string field) => (T)solution.GetType().GetField(field).GetValue(solution);

        private static IEnumerable CheckEnemyPhysicsPose(VRPlayerController p)
        {
            p.StartNewCampaign();
            var enemies = (Dictionary<string, EnemyController>)typeof(VRPlayerController)
                .GetField("_enemyControllers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p);
            while (!enemies.Values.Any(e => e && e.State.IsPresent)) yield return null;
            var enemy = enemies.Values.First(e => e && e.State.IsPresent);
            enemy.State.Active = true;
            enemy.State.Crouched = true;
            enemy.State.Pos = new Vector3(2f, 0, p.Sim.CurrentStage.RigZ - 5f);
            enemy.Sync(.25f, false);
            var beforeAnimation = typeof(EnemyController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            var afterAnimation = typeof(EnemyController).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            var head = enemy.GetComponentsInChildren<EnemyHitProxy>().Single(h => h.IsHeadshot);
            foreach (bool restored in new[] { false, true })
            {
                afterAnimation.Invoke(enemy, null);
                Vector3 visibleHead = head.transform.position;
                if (restored) beforeAnimation.Invoke(enemy, null);
                Vector3 before = head.transform.position;
                for (int repeat = 0; repeat < 6; repeat++)
                {
                    Pose pose = AimPoseForPoint(p, visibleHead);
                    var shot = InvokePlayer(p, "ResolveShot", pose);
                    Require(ShotValue<bool>(shot, "HasHit") && ShotValue<RaycastHit>(shot, "Hit").collider.gameObject == head.gameObject,
                        "Visible crouched head differs from physics before/after animation restoration.");
                    Require(Vector3.Distance(before, head.transform.position) < .0001f, "Physics pose scope changed the animation base pose.");
                    shot = InvokePlayer(p, "ResolveShot", AimPoseForPoint(p, visibleHead + Vector3.up * .53f));
                    Require(!ShotValue<bool>(shot, "HasHit") ||
                        ShotValue<RaycastHit>(shot, "Hit").collider.gameObject != head.gameObject,
                        "Crouched head remains hittable at its standing height.");
                }
            }
            enemy.Sync(0, true);
            afterAnimation.Invoke(enemy, null);
            Vector3 pausedHead = head.transform.position;
            enemy.BeginPhysicsPose(); enemy.BeginPhysicsPose();
            enemy.EndPhysicsPose(); enemy.EndPhysicsPose();
            Require(Vector3.Distance(pausedHead, head.transform.position) < .0001f, "Nested query altered paused pose.");
            enemy.Sync(0, false);
            afterAnimation.Invoke(enemy, null);
            Vector3 resumedHead = head.transform.position;
            beforeAnimation.Invoke(enemy, null);
            int headshots = p.Sim.Headshots;
            Pose confirmedAim = AimPoseForPoint(p, resumedHead);
            InvokePlayer(p, "FireFromPose", confirmedAim);
            InvokePlayer(p, "UpdateAimPreview", confirmedAim);
            Require(p.Sim.Headshots == headshots + 1 && enemy.State.Dead &&
                FindEffect("Confirmed hit marker").gameObject.activeSelf,
                "Crouched headshot after resume did not reach native damage or confirm the rendered hit marker.");
            Note("PASS 骨骼碰撞：下蹲头部在姿态撤销前后均准确命中，站姿高度不误中，重复/嵌套查询与暂停恢复不累积变形。");
            p.StartNewCampaign(); p.QuitGame();
        }

        private static IEnumerator CampaignChecks()
        {
            var p = Object.FindObjectOfType<VRPlayerController>();
            Require(p && p.Sim != null, "Campaign player did not initialize.");
            foreach (var driver in Object.FindObjectsOfType<TrackedPoseDriver>()) driver.enabled = false;
            p.HeadCamera.localPosition = new Vector3(0, 1.65f, 0);
            p.HeadCamera.localRotation = Quaternion.identity;
            p.StartNewCampaign();
            int stage = -1, entered = 0, leastHealth = 100, lastStation = -1, supplyShots = 0, barrelShots = 0;
            bool attemptedProp = false;
            var stations = new HashSet<int>();
            var issued = new HashSet<EquipmentType>();
            var live = new HashSet<string>();
            int peakCharacters = 0, peakCombatants = 0, escorts = 0, movingTransports = 0;
            int lastSquad = -1, squadsSeen = 0;
            var registry = (Dictionary<string,EnemyController>)typeof(VRPlayerController)
                .GetField("_enemyControllers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p);
            bool checkedStation = false, escortMoved = false;
            bool sawDuelRoom = false;
            Vector3 initialVehicle = default;
            RouteProp vehicle = null;
            float started = Time.realtimeSinceStartup;
            float oldScale = Time.timeScale;
            Time.timeScale = 30f;
            try
            {
                while (p.Sim.Phase != GamePhase.Won)
                {
                    Require(Time.realtimeSinceStartup - started < 820f && p.Sim.RouteTime < 220f,
                        "Campaign bot timed out: stage=" + p.Sim.StageIndex + " route=" + p.Sim.RouteIndex + " time=" + p.Sim.RouteTime +
                        " alive=" + string.Join(",", p.Sim.Enemies.Where(e => e.IsPresent).Select(e => e.Id + "/" + e.Role + "/" + e.Intent + "/" + e.Hp)));
                    Require(p.Sim.Phase != GamePhase.Lost, "Campaign bot lost at " + p.Sim.CurrentStage.Name +
                        ": " + p.Sim.FailureReason + " time=" + p.Sim.StageTime);
                    if (p.Sim.StageIndex != stage)
                    {
                        if (stage >= 0) Note("自动物理通关 " + (stage + 1) + "；该关最低生命=" + leastHealth);
                        stage = p.Sim.StageIndex; entered++; leastHealth = 100; issued.Clear();
                        CheckActiveStage(p);
                        Require(p.HasCheckpoint && p.Sim.CreateCheckpoint().StageIndex == stage,
                            "Campaign stage entry was not saved.");
                    }
                    int beat = p.Sim.RouteIndex;
                    int station = stage * CampaignRoute.Count + beat;
                    if (station != lastStation)
                    {
                        Require(station == lastStation + 1 && stations.Add(station), "Route skipped or repeated: " + station);
                        lastStation = station; lastSquad = -1; attemptedProp = checkedStation = escortMoved = false;
                        CheckActiveStage(p);
                        vehicle = p.RouteEncounter.Props.FirstOrDefault(t => t.gameObject.activeSelf &&
                            (t.Kind & (RouteFeature.Truck | RouteFeature.Motorbike | RouteFeature.Boat)) != 0);
                        if (vehicle) initialVehicle = vehicle.transform.position;
                        Require(Quaternion.Angle(p.XROrigin.rotation, Quaternion.Euler(0, 180, 0)) < .05f,
                            "Route transfer turned the viewer.");
                        Note($"到达 {stage+1:D2}.{beat+1} {CampaignRoute.Get(stage, beat).Place}；Z={p.HeadCamera.position.z:F1}，事件={CampaignRoute.Get(stage,beat).Features}。");
                    }
                    if (p.Sim.SquadIndex != lastSquad)
                    {
                        Require(p.Sim.SquadIndex == lastSquad+1, "Reinforcement order skipped a group.");
                        lastSquad = p.Sim.SquadIndex; squadsSeen++;
                    }
                    if (!checkedStation && p.Sim.RouteTime >= 1.25f)
                    {
                        foreach (RouteFeature flag in new[] {RouteFeature.Supply,RouteFeature.Hostage,RouteFeature.Civilian,
                            RouteFeature.Barrel,RouteFeature.CarBlast,RouteFeature.Motorbike,RouteFeature.Boat,RouteFeature.Truck})
                            if (CampaignRoute.Has(stage, beat, flag))
                                Require(p.RouteEncounter.Props.Any(t => t.gameObject.activeSelf && (t.Kind & flag) != 0 && t.HitCollider),
                                    "Missing playable event at " + station + ": " + flag);
                        if (vehicle) { Require(Vector3.Distance(initialVehicle,vehicle.transform.position)>.1f,"Transport did not arrive in motion."); movingTransports++; }
                        if (CampaignRoute.Has(stage,beat,RouteFeature.CarRide)) Require(p.RouteEncounter.RideDistance > 0,"Ride stalled.");
                        checkedStation = true;
                    }
                    if (!escortMoved && CampaignRoute.Has(stage, beat, RouteFeature.Hostage) && p.Sim.EscortProgress > .35f)
                    { Require(p.RouteEncounter.Props.Any(t => (t.Kind & RouteFeature.Hostage) != 0 &&
                        t.transform.localPosition.x > 1.1f), "Hostage did not physically evacuate."); escortMoved=true; escorts++; }
                    leastHealth = Mathf.Min(leastHealth, p.Sim.Health);
                    if (!sawDuelRoom && stage == 15 && beat == 3 &&
                        p.Sim.Enemies.Exists(e => e.Encounter == EnemyEncounter.Hasegawa && e.IsPresent && e.PhaseLeft < 1.5f))
                    {
                        Require(Object.FindObjectOfType<ShanghaiCampaignWorld>().DuelRoomActive,
                            "Final opponent appeared outside the original interior duel setting.");
                        sawDuelRoom = true;
                    }
                    if (p.Sim.Phase != GamePhase.Playing || p.Sim.Cooldown > 0 || p.Sim.ReloadLeft > 0)
                    { yield return null; continue; }
                    if (p.Sim.IsWeaponAvailable(EquipmentType.Gun) && issued.Add(EquipmentType.Gun)) p.Sim.Equip(EquipmentType.Gun);
                    if (p.Sim.IsWeaponAvailable(EquipmentType.MachineGun) && issued.Add(EquipmentType.MachineGun))
                        p.Sim.Equip(EquipmentType.MachineGun);
                    if (p.Sim.Ammo == 0)
                    {
                        if (!p.Sim.RequestReload()) p.Sim.Equip(EquipmentType.Pistol);
                        yield return null; continue;
                    }
                    bool fired = false;
                    if (!attemptedProp && p.Sim.RouteTime >= 1f)
                    {
                        // Sample actual interactive scenery from a player's accessible shot path.
                        // Do not shoot a barrel if a protected civilian shares the location.
                        var props = p.RouteEncounter.Props;
                        foreach (var prop in props.Where(t => t.gameObject.activeInHierarchy && !t.Consumed && ((t.Kind & RouteFeature.Supply) != 0 &&
                            (!t.Opened || !CampaignRoute.Has(stage,beat,RouteFeature.Mount|RouteFeature.Hostage)) ||
                            (!CampaignRoute.Has(stage, beat, RouteFeature.Civilian | RouteFeature.Hostage) &&
                             (t.Kind == RouteFeature.Barrel || t.Kind == RouteFeature.CarBlast)))).OrderByDescending(t => (t.Kind & RouteFeature.Supply) != 0))
                        {
                            if (!FireAtProp(p, prop)) continue;
                            if (prop.Consumed && (prop.Kind & RouteFeature.Supply) != 0)
                            { Require(p.Sim.SupplyCollected, "Supply disappeared without reward."); supplyShots++; }
                            else if (prop.Consumed) barrelShots++;
                            attemptedProp = prop.Consumed; fired = true; break;
                        }
                    }
                    if (fired) { yield return null; continue; }
                    var actors = registry.Values;
                    peakCharacters = Mathf.Max(peakCharacters, actors.Count);
                    peakCombatants = Mathf.Max(peakCombatants,actors.Count(a => a && a.State != null && a.State.IsPresent));
                    foreach (var actor in actors.Where(a=>a.State != null && a.State.IsPresent)) live.Add(actor.State.Id);
                    foreach (var enemy in actors.Where(e => e.State != null && e.State.IsPresent)
                        .OrderBy(e => e.State.Role == EnemyRole.Suicide ? 0 : e.State.Role == EnemyRole.Grenadier ? 1 : 2)
                        .ThenBy(e => Vector3.Distance(e.transform.position, p.HeadCamera.position)))
                    {
                        // Observe the surrender/draw cue; firing into the protected phase
                        // can empty the pistol immediately before the one-shot duel.
                        if (enemy.State.PhaseLeft > 0 || enemy.State.Encounter == EnemyEncounter.Hasegawa &&
                            enemy.State.Warning < .5f) continue;
                        foreach (var proxy in enemy.GetComponentsInChildren<EnemyHitProxy>().OrderByDescending(h => h.IsHeadshot))
                        {
                            var collider = proxy.GetComponent<Collider>();
                            if (!collider || !collider.enabled) continue;
                            Pose pose = AimPoseForPoint(p, collider.bounds.center);
                            object shot = InvokePlayer(p, "ResolveShot", pose);
                            var contact = ShotValue<RaycastHit>(shot, "Hit");
                            if (enemy.State.Encounter == EnemyEncounter.Hasegawa)
                                Note($"决斗命中检查：蓄力={enemy.State.IntentTime:F2} 保护={enemy.State.PhaseLeft:F2} " +
                                    $"头部={proxy.IsHeadshot} 遮挡={p.AimBlocked} " +
                                    $"最近碰撞={(contact.collider ? contact.collider.name : "none")} 装备={p.Sim.Equipment} 弹量={p.Sim.Ammo}");
                            if (p.AimBlocked || !ShotValue<bool>(shot, "HasHit") ||
                                contact.collider.GetComponent<EnemyHitProxy>()?.EnemyId != enemy.State.Id) continue;
                            int before = p.Sim.Shots;
                            InvokePlayer(p, "FireFromPose", pose);
                            Require(p.Sim.Shots == before + 1, "Physical bot shot did not reach firing pipeline.");
                            fired = true; break;
                        }
                        if (fired) break;
                    }
                    if (!fired && p.Sim.CurrentStage.ObjectiveKind == ObjectiveKind.Demolish && !p.Sim.ObjectiveComplete)
                    {
                        var target = Object.FindObjectsOfType<CampaignTarget>().FirstOrDefault(t => !t.Civilian && t.StageIndex == stage);
                        Require(target, "Demolition objective is absent from active mission.");
                        var collider = target.GetComponent<Collider>();
                        Pose pose = AimPoseForPoint(p, collider.bounds.center);
                        object shot = InvokePlayer(p, "ResolveShot", pose);
                        if (!p.AimBlocked && ShotValue<bool>(shot, "HasHit") &&
                            ShotValue<RaycastHit>(shot, "Hit").collider.GetComponentInParent<CampaignTarget>() == target)
                            InvokePlayer(p, "FireFromPose", pose);
                    }
                    yield return null;
                }
                int expectedEscorts = Enumerable.Range(0,64).Count(i => CampaignRoute.Has(i/4,i%4,RouteFeature.Hostage));
                Note($"贯通计数：关卡={entered} 地点={stations.Count} 补给={supplyShots} 破坏={barrelShots} " +
                    $"护送={escorts}/{expectedEscorts} 载具={movingTransports} 角色峰值={peakCharacters}/{peakCombatants} " +
                    $"增援={squadsSeen} 室内决斗={sawDuelRoom} 完成位={p.Sim.CreateCheckpoint().CompletedStages}");
                Require(entered == 16 && stations.Count == 64 && supplyShots > 0 && barrelShots > 0 && escorts == expectedEscorts &&
                    movingTransports >= 10 && peakCharacters <= 24 && peakCombatants <= GameSimulation.MaxConcurrentEnemies &&
                    squadsSeen >= stations.Count * 2 && sawDuelRoom &&
                    p.Sim.CompletedCampaign && p.Sim.CreateCheckpoint().CompletedStages == 65535,
                    "Walkthrough did not visit all 64 stops and interact with actual supplies and scenery.");
                Note("自动物理通关 16；该关最低生命=" + leastHealth);
                Note($"PASS 四章16关64地点集成贯通：增援{squadsSeen}批，实物领取补给{supplyShots}处、实际破坏场景{barrelShots}处、{escorts}次护送和{movingTransports}处运载物位移；观测敌人ID={live.Count}，同屏战斗角色峰值={peakCombatants}，含终态角色峰值={peakCharacters}；" +
                    "shots=" + p.Sim.Shots + " hits=" + p.Sim.Hits + " kills=" + p.Sim.Kills +
                    "。加速自动瞄准测试，不代表人工游戏时长或头显操作验收。");
            }
            finally
            {
                Time.timeScale = oldScale;
                p.StartNewCampaign(); p.QuitGame();
            }
        }

        private static Pose AimPoseForPoint(VRPlayerController p, Vector3 target)
        {
            Vector3 hand = p.HeadCamera.position + new Vector3(.18f, -.13f, -.32f);
            var pose = new Pose(hand, Quaternion.LookRotation(target - hand));
            for (int iteration = 0; iteration < 3; iteration++)
            {
                var shot = InvokePlayer(p, "ResolveShot", pose);
                var ray = ShotValue<Ray>(shot, "Ray");
                pose.rotation = Quaternion.LookRotation(target - ray.origin);
            }
            p.RightController.SetPositionAndRotation(pose.position, pose.rotation);
            return pose;
        }

        private static bool FireAtProp(VRPlayerController p, RouteProp prop)
        {
            foreach (var col in prop.GetComponentsInChildren<Collider>())
            {
                if (!col.enabled || col.isTrigger) continue;
                var pose = AimPoseForPoint(p, col.bounds.center);
                var shot = InvokePlayer(p, "ResolveShot", pose);
                if (p.AimBlocked || !ShotValue<bool>(shot, "HasHit") ||
                    ShotValue<RaycastHit>(shot, "Hit").collider.GetComponentInParent<RouteProp>() != prop) continue;
                int shots = p.Sim.Shots;
                InvokePlayer(p, "FireFromPose", pose);
                return p.Sim.Shots > shots;
            }
            return false;
        }

        // Isolate an authored stop for graphics/equipment regressions only.
        // CampaignChecks exercises the normal gameplay path without this fixture.
        private static IEnumerable DisplayStation(VRPlayerController p, int beat)
        {
            float deadline = Time.realtimeSinceStartup + 40f;
            while (p.Sim.RouteIndex < beat)
            {
                Require(Time.realtimeSinceStartup < deadline && p.Sim.Phase == GamePhase.Playing, "Station fixture stalled.");
                foreach (var enemy in p.Sim.Enemies.Where(e => e.Wave == p.Sim.RouteIndex)) enemy.Dead = true;
                yield return null;
            }
            while (p.RouteEncounter.Transitioning) yield return null;
        }

        private static void CheckPersistence(VRPlayerController p)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var restore = typeof(VRPlayerController).GetMethod("RestoreSavedCheckpoint", flags);
            var load = typeof(VRPlayerController).GetMethod("LoadCheckpoint", flags);
            var cached = typeof(VRPlayerController).GetField("_checkpointJson", flags);
            Require(restore != null && load != null && cached != null, "Persistent checkpoint entry points are missing.");
            var before = p.Sim;
            string state = JsonUtility.ToJson(before);
            foreach (string malformed in new[] { "", "{", "{}", "{\"Version\":-1}", new string('x', 32769) })
                Require(!(bool)restore.Invoke(p, new object[] { malformed }) && ReferenceEquals(before, p.Sim) &&
                    state == JsonUtility.ToJson(p.Sim), "Invalid saved data changed the active campaign.");
            int stage = p.Sim.StageIndex, unlocked = p.Sim.UnlockedStage;
            cached.SetValue(p, string.Empty);
            Require(!p.HasCheckpoint, "Could not clear cached checkpoint in test.");
            load.Invoke(p, null);
            Require(p.HasCheckpoint && p.Sim.Phase == GamePhase.Ready && p.Sim.StageIndex == stage &&
                p.Sim.UnlockedStage == unlocked, "Persistent PlayerPrefs reload did not recover the saved mission.");
        }

        private static void CheckSecondaryShortcuts(VRPlayerController p)
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var input = typeof(VRPlayerController).GetMethod("HandleSecondaryInput", flags);
            var invalidate = typeof(VRPlayerController).GetMethod("InvalidateInputs", flags);
            Require(input != null && invalidate != null, "Secondary input entry is missing.");
            p.StartGame(); p.TogglePause();
            input.Invoke(p, new object[] { true, 10f });
            Require(p.Sim.Phase == GamePhase.Paused, "Holding B/Y resumed combat on press.");
            input.Invoke(p, new object[] { true, 11.3f });
            Require(p.Sim.Phase == GamePhase.Ready, "Long B/Y did not return to Ready.");
            foreach (var phase in new[] { GamePhase.Won, GamePhase.Lost })
            {
                p.StartGame(); p.Sim.Phase = phase;
                input.Invoke(p, new object[] { true, 20f });
                input.Invoke(p, new object[] { true, 21.3f });
                Require(p.Sim.Phase == GamePhase.Ready, "Terminal long B/Y did not return: " + phase);
            }
            p.StartGame(); p.TogglePause();
            input.Invoke(p, new object[] { true, 30f });
            input.Invoke(p, new object[] { false, 30.1f });
            Require(p.Sim.Phase == GamePhase.Playing, "Short B/Y did not resume on release.");
            p.TogglePause();
            input.Invoke(p, new object[] { true, 40f });
            invalidate.Invoke(p, null);
            input.Invoke(p, new object[] { false, 42f });
            Require(p.Sim.Phase == GamePhase.Paused, "Invalidated input retained a short/long press.");
            p.QuitGame();
            Note("PASS 按键分派：Paused/Won/Lost长按返回Ready，短按松开恢复，归零清除计时；不代表真机按钮采样。");
        }

        private static EnemyHitProxy AimAt(VRPlayerController p, EnemyController enemy)
        {
            Physics.SyncTransforms();
            var head = enemy.GetComponentsInChildren<EnemyHitProxy>().First(h => h.IsHeadshot).GetComponent<Collider>();
            p.RightController.SetPositionAndRotation(head.bounds.center + Vector3.forward * 1.5f, Quaternion.LookRotation(Vector3.back));
            Physics.SyncTransforms();
            Require(Physics.Raycast(p.RightController.position, p.RightController.forward, out var hit, 2f) &&
                hit.collider.GetComponent<EnemyHitProxy>()?.EnemyId == enemy.State.Id &&
                hit.collider.GetComponent<EnemyHitProxy>().IsHeadshot, "Real Physics ray does not reach target head.");
            return hit.collider.GetComponent<EnemyHitProxy>();
        }

        private static string CheckHud(ShanghaiVRHud hud, GamePhase phase)
        {
            hud.RefreshNow(); Canvas.ForceUpdateCanvases();
            Require(hud.IsInitialized && hud.UIFont && hud.VisiblePhase == phase.ToString(), "HUD initialization/font/phase failed: " + phase);
            var texts = hud.GetComponentsInChildren<Text>().Where(t => t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text)).ToArray();
            Require(texts.Length > 0 && texts.All(t => t.font == hud.UIFont), "HUD has no visible bundled-font text: " + phase);
            Require(texts.All(t => t.materialForRendering && t.materialForRendering.shader && !ShaderUtil.ShaderHasError(t.materialForRendering.shader)), "HUD text shader is missing/broken.");
            Require(texts.SelectMany(t => t.text).Where(c => !char.IsWhiteSpace(c)).All(c => hud.UIFont.HasCharacter(c)), "HUD font lacks visible glyphs.");
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                Require(texts.Any(t => t.canvasRenderer.GetMesh()?.vertexCount > 0 && !t.canvasRenderer.cull), "HUD has no rendered text geometry.");
            return string.Join("\n", texts.Select(t => t.text));
        }
    }
}
#endif
