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
            CheckNavGridPhysicsBehavior();
            foreach (var step in CheckSampledInputIsolationAndWeaponSwitch(p)) yield return step;
            foreach (var step in CheckRound19ControlsAndNotice(p)) yield return step;
            foreach (var step in CheckRound20RifleScope(p)) yield return step;
            foreach (var step in CheckRound20BootAndBladeGeometry(p)) yield return step;
            foreach (var step in CheckRound20Motorbike(p)) yield return step;
            foreach (var step in CheckRound20HostageChecks(p)) yield return step;
            foreach (var step in CheckRound20RoutePropVehiclesAndEnemyWrecks(p)) yield return step;
            foreach (var step in CheckRound20WallAndDeckSupport(p)) yield return step;
            foreach (var step in CheckRound20SafetyHudStates(p)) yield return step;
            foreach (var step in CheckRound20MergedWeaponHud(p)) yield return step;
            foreach (var step in CheckRound21GameplayAndHud(p)) yield return step;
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
                foreach (var step in CheckPresentationAnimations(p)) yield return step;
                foreach (var step in CheckMenuHomeAndPages(p)) yield return step;
                foreach (var step in CheckRound14Polish(p)) yield return step;
                foreach (var step in CheckMenuOverlayMaterial(p)) yield return step;
                foreach (var step in CheckRound16Polish(p)) yield return step;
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

        private static IEnumerable CheckMenuHomeAndPages(VRPlayerController p)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var handType = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            var sampleValues = handType?.GetMethod("SampleValues");
            var invalidateHand = handType?.GetMethod("Invalidate");
            var trackedField = handType?.GetField("Tracked");
            var rightField = typeof(VRPlayerController).GetField("_rightInput", flags);
            var checkpointJsonField = typeof(VRPlayerController).GetField("_checkpointJson", flags);
            var checkpointWonField = typeof(VRPlayerController).GetField("_checkpointWon", flags);
            var loadCheckpoint = typeof(VRPlayerController).GetMethod("LoadCheckpoint", flags);
            var selectedSetter = typeof(VRPlayerController).GetProperty("SelectedMission", BindingFlags.Instance | BindingFlags.Public)?.GetSetMethod(true);
            var handleMenuNav = typeof(VRPlayerController).GetMethod("HandleMenuNavigation", flags);
            var dispatchPrimary = typeof(VRPlayerController).GetMethod("DispatchPrimaryInput", flags);
            var handleSecondary = typeof(VRPlayerController).GetMethod("HandleSecondaryInput", flags);
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            var statsField = typeof(ShanghaiVRHud).GetField("_stats", flags);
            var safetyField = typeof(ShanghaiVRHud).GetField("_safety", flags);
            var actionPlateField = typeof(ShanghaiVRHud).GetField("_actionPlate", flags);
            var actionField = typeof(ShanghaiVRHud).GetField("_action", flags);
            var footerField = typeof(ShanghaiVRHud).GetField("_footer", flags);
            Require(handType != null && sampleValues != null && invalidateHand != null && trackedField != null &&
                rightField != null && checkpointJsonField != null && checkpointWonField != null &&
                loadCheckpoint != null && selectedSetter != null &&
                handleMenuNav != null && dispatchPrimary != null && handleSecondary != null &&
                appFocusedField != null && appPausedField != null && onFocus != null && onPause != null &&
                statsField != null && safetyField != null && actionPlateField != null && actionField != null && footerField != null,
                "Plan A menu regression reflection hooks are missing.");

            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            GameDifficulty savedDifficulty = p.Difficulty;
            float savedVolume = p.MasterVolume;
            bool savedReticleVisible = p.ReticleVisible;
            float savedReticleScale = p.ReticleScale;
            try
            {
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });

                void FeedRight(bool primary, bool trigger, Vector2 stick)
                {
                    object input = rightField.GetValue(p);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { primary, false, trigger, false, false, stick, true });
                    rightField.SetValue(p, input);
                }

                void ArmRight()
                {
                    object input = rightField.GetValue(p);
                    invalidateHand.Invoke(input, null);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { false, false, false, false, false, Vector2.zero, true });
                    rightField.SetValue(p, input);
                    handleMenuNav.Invoke(p, null);
                }

                // 1. No-checkpoint Ready Home: primary CTA is "开始行动" and trigger starts stage 0.
                p.QuitGame();
                checkpointJsonField.SetValue(p, string.Empty);
                checkpointWonField.SetValue(p, false);
                PlayerPrefs.DeleteKey(ShanghaiVRPreferences.CampaignKey);
                PlayerPrefs.DeleteKey(ShanghaiVRPreferences.CampaignKey + ".won");
                p.ResetMenuState();
                yield return null;
                string homeNoSave = CheckHud(hud, GamePhase.Ready);
                Require(homeNoSave.Contains("开始行动") && !homeNoSave.Contains("继续战役") &&
                    p.CurrentMenuPage == MenuPage.Home && p.MenuCursor == 0,
                    "No-checkpoint Ready Home did not show 开始行动 as default entry.");
                ArmRight();
                FeedRight(false, true, Vector2.zero);
                handleMenuNav.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 0,
                    "Trigger confirm on no-checkpoint Ready Home did not start stage 0.");

                // 2. Active-checkpoint Ready Home: primary CTA is "继续战役", calls ContinueCampaign even after browsing missions.
                p.Sim.UnlockedStage = 2;
                p.Sim.StartMission(2);
                p.Sim.Score = 777;
                p.Sim.Kills = 5;
                p.QuitGame();
                yield return null;
                string homeContinue = CheckHud(hud, GamePhase.Ready);
                Require(homeContinue.Contains("继续战役") && p.HasCheckpoint &&
                    p.CurrentMenuPage == MenuPage.Home && p.MenuCursor == 0,
                    "Active-checkpoint Ready Home did not show 继续战役.");
                p.SelectMission(-1);
                Require(p.CurrentMenuPage == MenuPage.Missions && p.SelectedMission == 1,
                    "SelectMission did not open Missions page or move selection.");
                p.OpenMenuPage(MenuPage.Home);
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 2,
                    $"Ready Home 继续战役 did not invoke true ContinueCampaign (got stage {p.Sim.StageIndex}, phase {p.Sim.Phase}).");

                // 3. Completed-campaign checkpoint Ready Home via real CreateCheckpoint/LoadCheckpoint -> "查看战役结算" -> GamePhase.Won.
                var wonCp = p.Sim.CreateCheckpoint();
                wonCp.StageIndex = GameSimulation.Stages.Length - 1;
                wonCp.UnlockedStage = GameSimulation.Stages.Length - 1;
                wonCp.CompletedStages = (1 << GameSimulation.Stages.Length) - 1;
                wonCp.CompletedCampaign = true;
                wonCp.Score = 1200;
                wonCp.Kills = 16;
                wonCp.Shots = 20;
                wonCp.Hits = 16;
                wonCp.Elapsed = 120f;
                PlayerPrefs.SetString(ShanghaiVRPreferences.CampaignKey, JsonUtility.ToJson(wonCp));
                PlayerPrefs.SetInt(ShanghaiVRPreferences.CampaignKey + ".won", 1);
                PlayerPrefs.Save();
                loadCheckpoint.Invoke(p, null);
                p.ResetMenuState();
                yield return null;
                string homeWon = CheckHud(hud, GamePhase.Ready);
                Require(homeWon.Contains("查看战役结算") && p.HasCompletedCampaignCheckpoint,
                    "Completed-campaign Ready Home did not show 查看战役结算.");
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Won,
                    "Ready Home 查看战役结算 did not open Won settlement.");

                // 4. Locked mission cannot be started through real StartSelectedMission / Missions confirm.
                p.StartNewCampaign();
                p.QuitGame();
                p.Sim.UnlockedStage = 1;
                p.OpenMenuPage(MenuPage.Missions);
                selectedSetter.Invoke(p, new object[] { 5 });
                p.ConfirmMenuSelection(); // invokes real StartSelectedMission()
                Require(p.Sim.Phase == GamePhase.Ready && p.Sim.StageIndex == 0,
                    $"Locked mission 5 was allowed by StartSelectedMission: phase={p.Sim.Phase} stage={p.Sim.StageIndex}.");
                selectedSetter.Invoke(p, new object[] { 0 });
                for (int i = 0; i < 6; i++) p.SelectMission(1);
                Require(p.SelectedMission == 1 && p.CurrentMenuPage == MenuPage.Missions,
                    $"SelectMission exceeded UnlockedStage: selected={p.SelectedMission}.");
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 1,
                    $"Missions confirm started wrong stage: {p.Sim.StageIndex}.");

                // 5. Settings persist in PlayerPrefs without mutating checkpoint or score.
                p.Sim.Score = 640;
                p.Sim.Kills = 4;
                p.QuitGame();
                string savedCpBefore = (string)checkpointJsonField.GetValue(p);
                int scoreBefore = p.Sim.Score, killsBefore = p.Sim.Kills;
                p.OpenMenuPage(MenuPage.Settings);
                GameDifficulty diffBefore = p.Difficulty;
                float volBefore = p.MasterVolume;
                bool retVisBefore = p.ReticleVisible;
                float retScaleBefore = p.ReticleScale;
                p.ConfirmMenuSelection(); // Difficulty
                p.MoveMenuCursor(1); p.ConfirmMenuSelection(); // Volume
                p.MoveMenuCursor(1); p.ConfirmMenuSelection(); // ReticleVisible
                p.MoveMenuCursor(1); p.ConfirmMenuSelection(); // ReticleScale
                Require(p.Difficulty != diffBefore && Mathf.Abs(p.MasterVolume - volBefore) > 0.01f &&
                    p.ReticleVisible != retVisBefore && Mathf.Abs(p.ReticleScale - retScaleBefore) > 0.01f,
                    "Settings page options did not update player settings.");
                Require(PlayerPrefs.GetInt(ShanghaiVRPreferences.DifficultyKey, -1) == (int)p.Difficulty &&
                    Mathf.Abs(PlayerPrefs.GetFloat(ShanghaiVRPreferences.MasterVolumeKey, -1f) - p.MasterVolume) < 0.01f &&
                    PlayerPrefs.GetInt(ShanghaiVRPreferences.ReticleVisibleKey, -1) == (p.ReticleVisible ? 1 : 0) &&
                    Mathf.Abs(PlayerPrefs.GetFloat(ShanghaiVRPreferences.ReticleScaleKey, -1f) - p.ReticleScale) < 0.01f,
                    "Settings changes did not persist to PlayerPrefs.");
                Require((string)checkpointJsonField.GetValue(p) == savedCpBefore &&
                    p.Sim.Score == scoreBefore && p.Sim.Kills == killsBefore,
                    "Settings changes mutated checkpoint or score/kills.");

                // 6. New Campaign confirmation: Cancel does NOT Reset; Confirm DOES Reset.
                p.OpenMenuPage(MenuPage.ConfirmNewCampaign);
                Require(p.MenuCursor == 0, "ConfirmNewCampaign default cursor must be Cancel (0).");
                p.ConfirmMenuSelection(); // Cancel
                Require(p.CurrentMenuPage == MenuPage.Home && p.Sim.Phase == GamePhase.Ready &&
                    p.Sim.Score == scoreBefore && p.Sim.Kills == killsBefore && p.HasCheckpoint,
                    "Canceling ConfirmNewCampaign mutated progress or checkpoint.");
                p.OpenMenuPage(MenuPage.ConfirmNewCampaign);
                p.MoveMenuCursor(1); // Confirm
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 0 && p.Sim.Score == 0,
                    "Confirming ConfirmNewCampaign did not reset and start stage 0.");

                // 7. Paused Home resume, Assist defaults, B/Y short/long contracts, Ready->Ready reset, held inputs no repeat.
                p.TogglePause();
                yield return null;
                string pausedHome = CheckHud(hud, GamePhase.Paused);
                Require(pausedHome.Contains("继续行动") && p.CurrentMenuPage == MenuPage.Home && p.MenuCursor == 0,
                    "Paused Home did not default to 继续行动.");
                p.OpenMenuPage(MenuPage.Assist);
                Require(!p.Sim.CheatGodMode && !p.Sim.CheatNoReload, "Assist defaults were unexpectedly enabled.");
                // Short B/Y from Paused subpage resumes combat immediately.
                handleSecondary.Invoke(p, new object[] { true, 100f });
                handleSecondary.Invoke(p, new object[] { false, 100.1f });
                Require(p.Sim.Phase == GamePhase.Playing && p.CurrentMenuPage == MenuPage.Home,
                    "Short B/Y in Paused subpage did not resume combat.");

                // 8. Safety prompt in browsing mode: Safety, ActionPlate/Action, Stats and Footer must not vertically overlap.
                p.TogglePause();
                InvokePlayer(p, "PauseForSafety", "QA 安全提示排版检查");
                yield return null;
                CheckHud(hud, GamePhase.Paused);
                var statsRect = ((Text)statsField.GetValue(hud)).rectTransform;
                var safetyText = (Text)safetyField.GetValue(hud);
                var safetyRect = safetyText.rectTransform;
                var actionPlate = (Image)actionPlateField.GetValue(hud);
                var actionPlateRect = actionPlate.rectTransform;
                var actionText = (Text)actionField.GetValue(hud);
                var footerRect = ((Text)footerField.GetValue(hud)).rectTransform;
                float TopOf(RectTransform r) => r.anchoredPosition.y + r.sizeDelta.y * 0.5f;
                float BottomOf(RectTransform r) => r.anchoredPosition.y - r.sizeDelta.y * 0.5f;
                Require(p.SafetyPaused && !string.IsNullOrEmpty(p.SafetyMessage) && safetyText.text == p.SafetyMessage &&
                    actionPlate.gameObject.activeSelf && actionText.gameObject.activeSelf && !string.IsNullOrEmpty(actionText.text),
                    "Safety browsing HUD did not render both Safety reason and Action guidance.");
                Require(BottomOf(statsRect) > TopOf(safetyRect) &&
                    BottomOf(safetyRect) > TopOf(actionPlateRect) &&
                    BottomOf(actionPlateRect) > TopOf(footerRect) &&
                    BottomOf(footerRect) >= -440f,
                    $"Safety browsing HUD rows overlapped or overflowed: stats=[{BottomOf(statsRect)},{TopOf(statsRect)}] " +
                    $"safety=[{BottomOf(safetyRect)},{TopOf(safetyRect)}] action=[{BottomOf(actionPlateRect)},{TopOf(actionPlateRect)}] " +
                    $"footer=[{BottomOf(footerRect)},{TopOf(footerRect)}].");

                // Ready subpage short B/Y returns Home; long B/Y Ready->Ready clears subpage/cursor.
                p.QuitGame();
                p.OpenMenuPage(MenuPage.Settings);
                handleSecondary.Invoke(p, new object[] { true, 110f });
                handleSecondary.Invoke(p, new object[] { false, 110.1f });
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Home,
                    "Short B/Y in Ready subpage did not return Home.");
                p.OpenMenuPage(MenuPage.Controls);
                handleSecondary.Invoke(p, new object[] { true, 120f });
                handleSecondary.Invoke(p, new object[] { true, 121.3f });
                handleSecondary.Invoke(p, new object[] { false, 121.4f });
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Home && p.MenuCursor == 0,
                    "Long B/Y Ready->Ready did not reset menu page and cursor.");

                // Held right stick down and held trigger must NEVER repeat.
                ArmRight();
                for (int f = 0; f < 5; f++)
                {
                    FeedRight(false, false, new Vector2(0f, -0.9f));
                    handleMenuNav.Invoke(p, null);
                }
                Require(p.MenuCursor == 1, $"Held right stick repeated cursor movement: cursor={p.MenuCursor}.");
                ArmRight();
                p.OpenMenuPage(MenuPage.Settings);
                GameDifficulty heldDiffBefore = p.Difficulty;
                for (int f = 0; f < 5; f++)
                {
                    FeedRight(false, true, Vector2.zero);
                    handleMenuNav.Invoke(p, null);
                }
                int expectedDiff = ((int)heldDiffBefore + 1) % 3;
                Require((int)p.Difficulty == expectedDiff,
                    $"Held trigger repeated confirm action: before={heldDiffBefore} after={p.Difficulty}.");

                // 9. InitializeUI idempotency & Disable zero residual.
                int tfBefore = p.GetComponentsInChildren<Transform>(true).Length;
                int cgBefore = p.GetComponentsInChildren<CanvasGroup>(true).Length;
                hud.InitializeUI(); hud.InitializeUI();
                Require(tfBefore == p.GetComponentsInChildren<Transform>(true).Length &&
                    cgBefore == p.GetComponentsInChildren<CanvasGroup>(true).Length,
                    "Repeated InitializeUI grew objects/CanvasGroups after Plan A menu.");
                hud.enabled = false;
                Require(!hud.MenuCanvasActive && hud.MenuAlpha == 0f, "Disabling HUD left Plan A menu Canvas active.");
                Note("PASS 方案A战役首页与分页回归：无存档/续玩/通关入口、真实StartSelectedMission锁关拦截、设置持久化不动存档、新战役二次确认、暂停与安全提示防重叠排版、B/Y契约、按住不连发及禁用零残留。");
            }
            finally
            {
                while (p.Difficulty != savedDifficulty) p.CycleDifficulty();
                while (Mathf.Abs(p.MasterVolume - savedVolume) > 0.01f) p.CycleMasterVolume();
                if (p.ReticleVisible != savedReticleVisible) p.ToggleReticle();
                for (int guardStep = 0; guardStep < 12 && Mathf.Abs(p.ReticleScale - savedReticleScale) > 0.01f; guardStep++)
                    p.AdjustReticleSize(p.ReticleScale < savedReticleScale ? 1 : -1);
                if (hud != null)
                {
                    onFocus.Invoke(hud, new object[] { savedFocused });
                    onPause.Invoke(hud, new object[] { savedPaused });
                    hud.enabled = true;
                }
                p.ResetMenuState();
            }
        }

        private static IEnumerable CheckRound14Polish(VRPlayerController p)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var handType = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            var sampleValues = handType?.GetMethod("SampleValues");
            var invalidateHand = handType?.GetMethod("Invalidate");
            var trackedField = handType?.GetField("Tracked");
            var readyField = handType?.GetField("Ready");
            var rightField = typeof(VRPlayerController).GetField("_rightInput", flags);
            var loadCheckpoint = typeof(VRPlayerController).GetMethod("LoadCheckpoint", flags);
            var selectedSetter = typeof(VRPlayerController).GetProperty("SelectedMission", BindingFlags.Instance | BindingFlags.Public)?.GetSetMethod(true);
            var masterVolumeSetter = typeof(VRPlayerController).GetProperty("MasterVolume", BindingFlags.Instance | BindingFlags.Public)?.GetSetMethod(true);
            var safetyPausedSetter = typeof(VRPlayerController).GetProperty("SafetyPaused", BindingFlags.Instance | BindingFlags.Public)?.GetSetMethod(true);
            var handleMenuNav = typeof(VRPlayerController).GetMethod("HandleMenuNavigation", flags);
            var dispatchPrimary = typeof(VRPlayerController).GetMethod("DispatchPrimaryInput", flags);
            var handleSecondary = typeof(VRPlayerController).GetMethod("HandleSecondaryInput", flags);
            var tickWeaponFeel = typeof(VRPlayerController).GetMethod("TickWeaponFeel", flags);
            var reloadTiltField = typeof(VRPlayerController).GetField("_reloadTilt", flags);
            var reloadDipField = typeof(VRPlayerController).GetField("_reloadDip", flags);
            var recoilKickField = typeof(VRPlayerController).GetField("_recoilKick", flags);
            var reloadHapticAtField = typeof(VRPlayerController).GetField("_reloadHapticAt", flags);
            var xrObservedField = typeof(VRPlayerController).GetField("_xrObserved", flags);
            var hasFocusField = typeof(VRPlayerController).GetField("_hasFocus", flags);
            var appPausedCtrlField = typeof(VRPlayerController).GetField("_applicationPaused", flags);
            var safetyReasonField = typeof(VRPlayerController).GetField("_safetyReason", flags);
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var hudAudioField = typeof(ShanghaiVRHud).GetField("_audio", flags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            Require(handType != null && sampleValues != null && invalidateHand != null && trackedField != null && readyField != null &&
                rightField != null && loadCheckpoint != null && selectedSetter != null && masterVolumeSetter != null && safetyPausedSetter != null &&
                handleMenuNav != null && dispatchPrimary != null && handleSecondary != null && tickWeaponFeel != null &&
                reloadTiltField != null && reloadDipField != null && recoilKickField != null && reloadHapticAtField != null &&
                xrObservedField != null && hasFocusField != null && appPausedCtrlField != null && safetyReasonField != null &&
                appFocusedField != null && appPausedField != null && hudAudioField != null && onFocus != null && onPause != null,
                "Round 14 regression reflection hooks are missing.");

            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            bool hadVolumeKey = PlayerPrefs.HasKey(ShanghaiVRPreferences.MasterVolumeKey);
            float savedVolumePref = hadVolumeKey ? PlayerPrefs.GetFloat(ShanghaiVRPreferences.MasterVolumeKey, 1f) : 1f;
            float savedVolume = p.MasterVolume;
            float savedListenerVolume = AudioListener.volume;
            float savedScale = Time.timeScale;
            Vector3 savedRightLocalPos = p.RightController.localPosition;
            Quaternion savedRightLocalRot = p.RightController.localRotation;
            try
            {
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });
                Time.timeScale = 1f;

                void FeedRight(bool primary, bool trigger, Vector2 stick)
                {
                    object input = rightField.GetValue(p);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { primary, false, trigger, false, false, stick, true });
                    rightField.SetValue(p, input);
                }

                void ArmRight()
                {
                    object input = rightField.GetValue(p);
                    invalidateHand.Invoke(input, null);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { false, false, false, false, false, Vector2.zero, true });
                    rightField.SetValue(p, input);
                    handleMenuNav.Invoke(p, null);
                }

                void SetupCompletedCampaign()
                {
                    var wonCp = p.Sim.CreateCheckpoint();
                    wonCp.StageIndex = GameSimulation.Stages.Length - 1;
                    wonCp.UnlockedStage = GameSimulation.Stages.Length - 1;
                    wonCp.CompletedStages = (1 << GameSimulation.Stages.Length) - 1;
                    wonCp.CompletedCampaign = true;
                    wonCp.Score = 1200;
                    wonCp.Kills = 16;
                    wonCp.Shots = 20;
                    wonCp.Hits = 16;
                    wonCp.Elapsed = 120f;
                    PlayerPrefs.SetString(ShanghaiVRPreferences.CampaignKey, JsonUtility.ToJson(wonCp));
                    PlayerPrefs.SetInt(ShanghaiVRPreferences.CampaignKey + ".won", 1);
                    PlayerPrefs.Save();
                    loadCheckpoint.Invoke(p, null);
                    p.ResetMenuState();
                }

                // 1. Won controller A/X routes through Ready/ConfirmNewCampaign with default Cancel and neutral re-arm.
                SetupCompletedCampaign();
                p.ContinueCampaign();
                yield return null;
                string wonText = CheckHud(hud, GamePhase.Won);
                Require(p.Sim.Phase == GamePhase.Won && wonText.Contains("进入确认"),
                    "Won HUD did not display confirmation hint for controller A/X.");
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.ConfirmNewCampaign &&
                    p.MenuCursor == 0 && p.HasCompletedCampaignCheckpoint && p.Sim.Score == 1200,
                    $"Won A/X did not route to ConfirmNewCampaign safely: phase={p.Sim.Phase} page={p.CurrentMenuPage} cursor={p.MenuCursor} score={p.Sim.Score}.");
                Require(!(bool)readyField.GetValue(rightField.GetValue(p)),
                    "Won A/X -> ConfirmNewCampaign did not invalidate hand input for neutral re-arm.");
                // Without neutral re-arm, continued A/X cannot punch through confirmation.
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.ConfirmNewCampaign &&
                    p.MenuCursor == 0 && p.Sim.Score == 1200,
                    "Un-rearmed A/X punched through ConfirmNewCampaign.");
                // Cancel returns Ready/Home; primary CTA re-enters Won directly without double confirmation.
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Home &&
                    p.HasCompletedCampaignCheckpoint && p.Sim.Score == 1200,
                    "Canceling ConfirmNewCampaign from Won did not preserve completed campaign.");
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Won,
                    "Completed-campaign Ready Home CTA did not re-open Won settlement directly.");
                // Long B/Y from Won returns Ready/Home and preserves completed campaign checkpoint.
                handleSecondary.Invoke(p, new object[] { true, 130f });
                handleSecondary.Invoke(p, new object[] { true, 131.3f });
                handleSecondary.Invoke(p, new object[] { false, 131.4f });
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Home && p.MenuCursor == 0 &&
                    p.HasCompletedCampaignCheckpoint && p.Sim.Score == 1200,
                    "Long B/Y from Won did not return Ready/Home while preserving completed campaign.");
                p.ContinueCampaign();
                Require(p.Sim.Phase == GamePhase.Won, "Could not re-enter Won after long B/Y check.");
                // Confirm cursor 1 resets and starts stage 0.
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                ArmRight();
                p.MoveMenuCursor(1);
                Require(p.MenuCursor == 1, "ConfirmNewCampaign cursor did not move to Confirm (1).");
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 0 && p.Sim.Score == 0,
                    "Confirming new campaign from Won path did not reset to stage 0.");

                // Legacy direct API RestartGame() on Won still starts a new campaign immediately; Lost A/X still retries current beat.
                SetupCompletedCampaign();
                p.ContinueCampaign();
                Require(p.Sim.Phase == GamePhase.Won, "Legacy RestartGame fixture did not enter Won.");
                p.RestartGame();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 0 && p.Sim.Score == 0,
                    "Direct public RestartGame() on Won broke legacy immediate StartNewCampaign contract.");
                p.Sim.Phase = GamePhase.Lost;
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 0,
                    "Lost controller A/X did not keep direct RetryCurrentBeat contract.");

                // 2. Menu layered feedback gating: shared pitch stays 1, no-change/locked/safety/mute guards hold.
                p.QuitGame();
                var hudAudio = (AudioSource)hudAudioField.GetValue(hud);
                Require(hudAudio != null && Mathf.Approximately(hudAudio.pitch, 1f),
                    "HUD AudioSource missing or pitch was altered before menu feedback check.");
                p.OpenMenuPage(MenuPage.Controls);
                p.MoveMenuCursor(1);
                Require(p.MenuCursor == 0 && Mathf.Approximately(hudAudio.pitch, 1f),
                    "Single-option Controls page moved cursor or altered audio pitch.");
                p.Sim.UnlockedStage = 1;
                p.OpenMenuPage(MenuPage.Missions);
                selectedSetter.Invoke(p, new object[] { 1 });
                p.SelectMission(1); // clamped at UnlockedStage
                Require(p.SelectedMission == 1, "SelectMission exceeded UnlockedStage clamp.");
                selectedSetter.Invoke(p, new object[] { 5 });
                p.ConfirmMenuSelection(); // locked stage rejected
                Require(p.Sim.Phase == GamePhase.Ready, "Locked mission confirmation unexpectedly started game.");
                hud.PlayMenuMove(); hud.PlayConfirm(); hud.PlayMenuBack();
                Require(Mathf.Approximately(hudAudio.pitch, 1f), "Menu feedback altered shared AudioSource.pitch.");
                // Mute (MasterVolume == 0) silences AudioListener without disabling safety/menu behavior.
                int volGuard = 0;
                while (p.MasterVolume > 0.01f && volGuard++ < 6) p.CycleMasterVolume();
                Require(p.MasterVolume <= 0.01f && AudioListener.volume <= 0.01f,
                    $"MasterVolume 0 did not silence AudioListener: master={p.MasterVolume} listener={AudioListener.volume}.");
                hud.PlayMenuMove(); hud.PlayConfirm(); hud.PlayMenuBack();
                masterVolumeSetter.Invoke(p, new object[] { savedVolume });
                AudioListener.volume = savedListenerVolume;
                // SafetyPaused / unfocused / app-paused Play gate never throws or mutates pitch.
                InvokePlayer(p, "PauseForSafety", "QA menu audio gate");
                onFocus.Invoke(hud, new object[] { false });
                hud.PlayMenuMove(); hud.PlayConfirm(); hud.PlayMenuBack();
                onFocus.Invoke(hud, new object[] { true });
                Require(Mathf.Approximately(hudAudio.pitch, 1f), "Safety/unfocused menu feedback altered AudioSource.pitch.");

                // 3. Active Paused smooth weapon settle, Safety/lifecycle/clear immediate reset, _reloadHapticAt safety & aim ray invariance.
                p.StartNewCampaign();
                while (p.RouteEncounter.Transitioning) yield return null;
                p.RightController.localPosition = new Vector3(0.25f, 1.50f, 0.50f);
                p.RightController.localRotation = Quaternion.identity;
                Pose fixedPose = new Pose(p.RightController.position, p.RightController.rotation);
                object shotNeutral = InvokePlayer(p, "ResolveShot", fixedPose);
                Ray neutralRay = ShotValue<Ray>(shotNeutral, "Ray");
                Require(p.Sim.TryShoot(null, false, out _, out _, out _) && p.Sim.RequestReload() && p.Sim.ReloadLeft > 0f,
                    "Round 14 weapon feel fixture could not start a real reload.");
                float deadline = Time.realtimeSinceStartup + 1.0f;
                while (((float)reloadTiltField.GetValue(p) < 20f || (float)reloadDipField.GetValue(p) < 0.03f) &&
                       Time.realtimeSinceStartup < deadline)
                    yield return null;
                float tiltPrePause = (float)reloadTiltField.GetValue(p);
                float dipPrePause = (float)reloadDipField.GetValue(p);
                float reloadLeftPrePause = p.Sim.ReloadLeft;
                Require(tiltPrePause >= 20f && dipPrePause >= 0.03f && reloadLeftPrePause > 0.2f,
                    $"Reload tilt did not build before pause: tilt={tiltPrePause} dip={dipPrePause} reloadLeft={reloadLeftPrePause}.");
                // Aim ray must remain invariant while visually tilted.
                object shotTilted = InvokePlayer(p, "ResolveShot", fixedPose);
                Ray tiltedRay = ShotValue<Ray>(shotTilted, "Ray");
                Require(Vector3.Distance(neutralRay.origin, tiltedRay.origin) < 0.0005f &&
                    Vector3.Angle(neutralRay.direction, tiltedRay.direction) < 0.05f,
                    "Visual reload tilt shifted ResolveShot ray origin or direction.");

                // Active Paused with Time.timeScale == 0f settles smoothly on unscaled time without snapping or mutating ReloadLeft.
                Time.timeScale = 0f;
                reloadHapticAtField.SetValue(p, Time.unscaledTime + 0.01f);
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Paused && (float)reloadHapticAtField.GetValue(p) < 0f,
                    "TogglePause did not clear pending _reloadHapticAt.");
                Require((float)reloadTiltField.GetValue(p) >= tiltPrePause - 0.01f,
                    "TogglePause snapped _reloadTilt to zero immediately instead of smooth settle.");
                float prevTilt = (float)reloadTiltField.GetValue(p);
                bool sawMidSettle = false;
                deadline = Time.realtimeSinceStartup + 1.2f;
                while (((float)reloadTiltField.GetValue(p) > 0f ||
                        (float)reloadDipField.GetValue(p) > 0f ||
                        (float)recoilKickField.GetValue(p) > 0f) &&
                       Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    float curTilt = (float)reloadTiltField.GetValue(p);
                    Require(curTilt <= prevTilt + 0.001f,
                        $"Paused weapon settle regressed upward: {prevTilt} -> {curTilt}.");
                    if (curTilt > 0.5f && curTilt < tiltPrePause - 0.5f) sawMidSettle = true;
                    prevTilt = curTilt;
                    Require(Mathf.Approximately(p.Sim.ReloadLeft, reloadLeftPrePause),
                        $"Paused weapon settle mutated Sim.ReloadLeft: {reloadLeftPrePause} -> {p.Sim.ReloadLeft}.");
                }
                Require(sawMidSettle && (float)reloadTiltField.GetValue(p) == 0f && (float)reloadDipField.GetValue(p) == 0f &&
                    (float)recoilKickField.GetValue(p) == 0f,
                    $"Active Paused did not settle smoothly to zero: mid={sawMidSettle} tilt={reloadTiltField.GetValue(p)} dip={reloadDipField.GetValue(p)}.");

                // Resume Playing ramps back smoothly while still reloading and never replays cleared _reloadHapticAt.
                Time.timeScale = 1f;
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Playing && (float)reloadTiltField.GetValue(p) == 0f &&
                    (float)reloadHapticAtField.GetValue(p) < 0f,
                    "Resume snapped reload tilt or restored stale _reloadHapticAt.");
                deadline = Time.realtimeSinceStartup + 0.8f;
                while ((float)reloadTiltField.GetValue(p) < 12f && p.Sim.ReloadLeft > 0f && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Require((float)reloadTiltField.GetValue(p) >= 12f,
                    $"Resume did not smoothly re-enter reload tilt: tilt={reloadTiltField.GetValue(p)} reloadLeft={p.Sim.ReloadLeft}.");

                // SafetyPaused, focus-loss, and ClearCombat(true) immediately zero feel and cancel _reloadHapticAt.
                reloadHapticAtField.SetValue(p, Time.unscaledTime + 0.01f);
                recoilKickField.SetValue(p, 0.02f);
                InvokePlayer(p, "PauseForSafety", "QA immediate reset");
                Require((float)reloadTiltField.GetValue(p) == 0f && (float)reloadDipField.GetValue(p) == 0f &&
                    (float)recoilKickField.GetValue(p) == 0f && (float)reloadHapticAtField.GetValue(p) < 0f,
                    "PauseForSafety did not immediately reset weapon feel and pending reload haptic.");
                p.StartNewCampaign();
                while (p.RouteEncounter.Transitioning) yield return null;
                reloadTiltField.SetValue(p, 22f);
                reloadDipField.SetValue(p, 0.03f);
                reloadHapticAtField.SetValue(p, Time.unscaledTime + 0.01f);
                p.QuitGame();
                Require((float)reloadTiltField.GetValue(p) == 0f && (float)reloadDipField.GetValue(p) == 0f &&
                    (float)recoilKickField.GetValue(p) == 0f && (float)reloadHapticAtField.GetValue(p) < 0f,
                    "QuitGame/ClearCombat(true) did not immediately reset weapon feel and pending reload haptic.");
                p.StartNewCampaign();
                while (p.RouteEncounter.Transitioning) yield return null;
                reloadTiltField.SetValue(p, 22f);
                reloadHapticAtField.SetValue(p, Time.unscaledTime + 0.01f);
                InvokePlayer(p, "OnApplicationFocus", false);
                Require((float)reloadTiltField.GetValue(p) == 0f && (float)reloadHapticAtField.GetValue(p) < 0f,
                    "OnApplicationFocus(false) did not immediately reset weapon feel and pending reload haptic.");
                InvokePlayer(p, "OnApplicationFocus", true);

                // Delayed _reloadHapticAt expiry when SafetyPaused was still false on this frame, but real RefreshSafety() fails.
                p.StartNewCampaign();
                while (p.RouteEncounter.Transitioning) yield return null;
                bool savedXrObs = (bool)xrObservedField.GetValue(p);
                bool savedCtrlFocus = (bool)hasFocusField.GetValue(p);
                bool savedCtrlAppPaused = (bool)appPausedCtrlField.GetValue(p);
                string savedSafetyReason = (string)safetyReasonField.GetValue(p);
                bool savedSafetyPaused = p.SafetyPaused;
                try
                {
                    reloadTiltField.SetValue(p, 18f);
                    recoilKickField.SetValue(p, 0.015f);
                    reloadHapticAtField.SetValue(p, Time.unscaledTime - 0.001f);
                    xrObservedField.SetValue(p, true);
                    hasFocusField.SetValue(p, false);
                    appPausedCtrlField.SetValue(p, false);
                    safetyReasonField.SetValue(p, string.Empty);
                    safetyPausedSetter.Invoke(p, new object[] { false });
                    tickWeaponFeel.Invoke(p, new object[] { 0.016f, 0.016f });
                    Require((float)reloadHapticAtField.GetValue(p) < 0f && p.SafetyPaused &&
                        p.Sim.Phase == GamePhase.Paused && (float)reloadTiltField.GetValue(p) == 0f &&
                        (float)recoilKickField.GetValue(p) == 0f,
                        $"Expired _reloadHapticAt did not cancel via real RefreshSafety when SafetyPaused started false: hapticAt={reloadHapticAtField.GetValue(p)} safety={p.SafetyPaused} phase={p.Sim.Phase} tilt={reloadTiltField.GetValue(p)}.");
                }
                finally
                {
                    xrObservedField.SetValue(p, savedXrObs);
                    hasFocusField.SetValue(p, savedCtrlFocus);
                    appPausedCtrlField.SetValue(p, savedCtrlAppPaused);
                    safetyReasonField.SetValue(p, savedSafetyReason);
                    safetyPausedSetter.Invoke(p, new object[] { savedSafetyPaused });
                }

                Note("PASS Round14回归：Won手柄A/X经确认且中性重臂防穿透、Won长按B/Y保留通关、公开RestartGame/Lost旧契约保留、菜单桌面门控/静音状态与pitch不变、主动暂停非缩放平滑回稳与安全/清场/失焦/到期RefreshSafety失败立即取消归零且射线准直不变（桌面状态回归，不代表实际声学或真机振动验收）。");
            }
            finally
            {
                Time.timeScale = savedScale;
                if (hadVolumeKey) PlayerPrefs.SetFloat(ShanghaiVRPreferences.MasterVolumeKey, savedVolumePref);
                else PlayerPrefs.DeleteKey(ShanghaiVRPreferences.MasterVolumeKey);
                PlayerPrefs.Save();
                masterVolumeSetter.Invoke(p, new object[] { savedVolume });
                AudioListener.volume = savedListenerVolume;
                if (p != null && p.RightController != null)
                {
                    p.RightController.localPosition = savedRightLocalPos;
                    p.RightController.localRotation = savedRightLocalRot;
                    InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                }
                if (hud != null)
                {
                    onFocus.Invoke(hud, new object[] { savedFocused });
                    onPause.Invoke(hud, new object[] { savedPaused });
                }
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckMenuOverlayMaterial(VRPlayerController p)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var menuField = typeof(ShanghaiVRHud).GetField("_menu", flags);
            var menuMaterialField = typeof(ShanghaiVRHud).GetField("_menuMaterial", flags);
            var rawMaterialField = typeof(Graphic).GetField("m_Material", flags);
            Require(hud != null && menuField != null && menuMaterialField != null && rawMaterialField != null,
                "Menu overlay material regression reflection hooks are missing.");

            ShanghaiVRHud qaHud = null;
            try
            {
                var menuCanvas = menuField.GetValue(hud) as Canvas;
                var menuMat = menuMaterialField.GetValue(hud) as Material;
                var defaultMat = Graphic.defaultGraphicMaterial;
                var fontMat = hud.UIFont != null ? hud.UIFont.material : null;
                bool hadFontMaterial = fontMat != null;
                Require(menuCanvas != null && menuMat != null && defaultMat != null,
                    "HUD menu canvas, menu overlay material, or default graphic material is missing.");
                Require(!ReferenceEquals(menuMat, defaultMat),
                    "HUD _menuMaterial aliased global Graphic.defaultGraphicMaterial.");
                Require(fontMat == null || !ReferenceEquals(menuMat, fontMat),
                    "HUD _menuMaterial aliased UIFont.material.");
                Require(menuMat.renderQueue == 3900,
                    $"HUD _menuMaterial renderQueue mismatch: expected 3900, got {menuMat.renderQueue}.");
                Require(Mathf.Abs(menuCanvas.transform.localPosition.z - 1.75f) < 0.001f,
                    $"HUD menu distance violated 1.75m constraint: z={menuCanvas.transform.localPosition.z}.");
                Require(defaultMat.renderQueue != 3900 && (fontMat == null || fontMat.renderQueue != 3900),
                    "Global default or font material renderQueue was unexpectedly mutated to 3900.");

                var menuGraphics = menuCanvas.GetComponentsInChildren<Graphic>(true);
                Require(menuGraphics.Length > 0, "Menu canvas contains no Graphic components.");
                for (int i = 0; i < menuGraphics.Length; i++)
                {
                    var raw = rawMaterialField.GetValue(menuGraphics[i]) as Material;
                    Require(ReferenceEquals(raw, menuMat) && ReferenceEquals(menuGraphics[i].material, menuMat),
                        "Menu Graphic did not share the single HUD _menuMaterial: " + menuGraphics[i].name);
                }

                var nonMenuGraphics = p.GetComponentsInChildren<Graphic>(true)
                    .Where(g => !g.transform.IsChildOf(menuCanvas.transform)).ToArray();
                for (int i = 0; i < nonMenuGraphics.Length; i++)
                {
                    var raw = rawMaterialField.GetValue(nonMenuGraphics[i]) as Material;
                    Require(!ReferenceEquals(raw, menuMat) && !ReferenceEquals(nonMenuGraphics[i].material, menuMat),
                        "Non-menu Graphic unexpectedly used HUD _menuMaterial: " + nonMenuGraphics[i].name);
                }

                // InitializeUI idempotency must preserve the exact same _menuMaterial instance.
                hud.InitializeUI();
                hud.InitializeUI();
                Require(ReferenceEquals(menuMaterialField.GetValue(hud) as Material, menuMat),
                    "Repeated InitializeUI created a duplicate _menuMaterial.");

                // OnDisable/OnEnable preserves and reuses the exact same _menuMaterial instance.
                hud.enabled = false;
                yield return null;
                Require(menuMat != null && ReferenceEquals(menuMaterialField.GetValue(hud) as Material, menuMat),
                    "OnDisable destroyed or cleared _menuMaterial instead of preserving for reuse.");
                hud.enabled = true;
                yield return null;
                Require(ReferenceEquals(menuMaterialField.GetValue(hud) as Material, menuMat),
                    "Re-enabling HUD did not reuse the existing _menuMaterial.");
                for (int i = 0; i < menuGraphics.Length; i++)
                    Require(ReferenceEquals(rawMaterialField.GetValue(menuGraphics[i]) as Material, menuMat),
                        "Re-enabling HUD detached _menuMaterial from menu Graphic: " + menuGraphics[i].name);

                // OnDestroy destroys only its own clone without touching main HUD or global/font materials.
                qaHud = p.gameObject.AddComponent<ShanghaiVRHud>();
                qaHud.InitializeUI();
                var qaMat = menuMaterialField.GetValue(qaHud) as Material;
                Require(qaMat != null && !ReferenceEquals(qaMat, menuMat) &&
                    !ReferenceEquals(qaMat, defaultMat) && (fontMat == null || !ReferenceEquals(qaMat, fontMat)),
                    "Standalone QA HUD did not allocate an isolated _menuMaterial clone.");
                Object.Destroy(qaHud);
                qaHud = null;
                yield return null;
                Require(qaMat == null, "HUD OnDestroy leaked _menuMaterial instead of destroying its clone.");
                Require(menuMat != null && defaultMat != null && (!hadFontMaterial || fontMat != null),
                    "Destroying a HUD instance corrupted main _menuMaterial or global/font materials.");

                Note("PASS 菜单覆盖材质回归：单一_menuMaterial克隆(queue=3900)仅作用于_menu全部Graphic、1.75m不变、非菜单/全局/字体隔离、InitializeUI幂等、OnDisable复用、临时QA HUD销毁释放自身克隆且不破坏主HUD、全局与原字体材质。");
            }
            finally
            {
                if (qaHud != null) Object.Destroy(qaHud);
                if (hud != null) hud.enabled = true;
            }
        }

        private static IEnumerable CheckRound16Polish(VRPlayerController p)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var handType = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            var sampleValues = handType?.GetMethod("SampleValues");
            var invalidateHand = handType?.GetMethod("Invalidate");
            var trackedField = handType?.GetField("Tracked");
            var readyField = handType?.GetField("Ready");
            var rightField = typeof(VRPlayerController).GetField("_rightInput", flags);
            var leftField = typeof(VRPlayerController).GetField("_leftInput", flags);
            var checkpointJsonField = typeof(VRPlayerController).GetField("_checkpointJson", flags);
            var selectedSetter = typeof(VRPlayerController).GetProperty("SelectedMission", BindingFlags.Instance | BindingFlags.Public)?.GetSetMethod(true);
            var masterVolumeSetter = typeof(VRPlayerController).GetProperty("MasterVolume", BindingFlags.Instance | BindingFlags.Public)?.GetSetMethod(true);
            var handleMenuNav = typeof(VRPlayerController).GetMethod("HandleMenuNavigation", flags);
            var browseMissions = typeof(VRPlayerController).GetMethod("BrowseMissions", flags);
            var dispatchPrimary = typeof(VRPlayerController).GetMethod("DispatchPrimaryInput", flags);
            var handleSecondary = typeof(VRPlayerController).GetMethod("HandleSecondaryInput", flags);
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var hudAudioField = typeof(ShanghaiVRHud).GetField("_audio", flags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            var bodyField = typeof(ShanghaiVRHud).GetField("_body", flags);
            var journalField = typeof(ShanghaiVRHud).GetField("_journal", flags);
            var statsField = typeof(ShanghaiVRHud).GetField("_stats", flags);
            var safetyField = typeof(ShanghaiVRHud).GetField("_safety", flags);
            var actionPlateField = typeof(ShanghaiVRHud).GetField("_actionPlate", flags);
            var footerField = typeof(ShanghaiVRHud).GetField("_footer", flags);
            Require(hud != null && handType != null && sampleValues != null && invalidateHand != null && trackedField != null && readyField != null &&
                rightField != null && leftField != null && checkpointJsonField != null && selectedSetter != null && masterVolumeSetter != null &&
                handleMenuNav != null && browseMissions != null && dispatchPrimary != null && handleSecondary != null &&
                appFocusedField != null && appPausedField != null && hudAudioField != null && onFocus != null && onPause != null &&
                bodyField != null && journalField != null && statsField != null && safetyField != null && actionPlateField != null && footerField != null,
                "Round 16 regression reflection hooks are missing.");

            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            bool hadVolumeKey = PlayerPrefs.HasKey(ShanghaiVRPreferences.MasterVolumeKey);
            float savedVolumePref = hadVolumeKey ? PlayerPrefs.GetFloat(ShanghaiVRPreferences.MasterVolumeKey, 1f) : 1f;
            float savedVolume = p.MasterVolume;
            float savedListenerVolume = AudioListener.volume;
            float savedScale = Time.timeScale;
            try
            {
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });
                Time.timeScale = 1f;

                void FeedRight(bool primary, bool trigger, Vector2 stick)
                {
                    object input = rightField.GetValue(p);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { primary, false, trigger, false, false, stick, true });
                    rightField.SetValue(p, input);
                }

                void ArmRight()
                {
                    object input = rightField.GetValue(p);
                    invalidateHand.Invoke(input, null);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { false, false, false, false, false, Vector2.zero, true });
                    rightField.SetValue(p, input);
                    handleMenuNav.Invoke(p, null);
                }

                void FeedLeft(Vector2 stick)
                {
                    object input = leftField.GetValue(p);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { false, false, false, false, false, stick, true });
                    leftField.SetValue(p, input);
                }

                void ArmLeft()
                {
                    object input = leftField.GetValue(p);
                    invalidateHand.Invoke(input, null);
                    trackedField.SetValue(input, true);
                    sampleValues.Invoke(input, new object[] { false, false, false, false, false, Vector2.zero, true });
                    leftField.SetValue(p, input);
                    browseMissions.Invoke(p, null);
                }

                void AssertNoVerticalOverlap(string label)
                {
                    var active = new List<(string name, RectTransform rect)>();
                    void AddIfActive(string n, Component c)
                    {
                        if (c != null && c.gameObject.activeInHierarchy)
                        {
                            if (c is Text t && string.IsNullOrWhiteSpace(t.text)) return;
                            active.Add((n, (RectTransform)c.transform));
                        }
                    }
                    AddIfActive("body", bodyField.GetValue(hud) as Component);
                    AddIfActive("journal", journalField.GetValue(hud) as Component);
                    AddIfActive("stats", statsField.GetValue(hud) as Component);
                    AddIfActive("safety", safetyField.GetValue(hud) as Component);
                    AddIfActive("actionPlate", actionPlateField.GetValue(hud) as Component);
                    AddIfActive("footer", footerField.GetValue(hud) as Component);
                    float TopOf(RectTransform r) => r.anchoredPosition.y + r.sizeDelta.y * 0.5f;
                    float BottomOf(RectTransform r) => r.anchoredPosition.y - r.sizeDelta.y * 0.5f;
                    for (int i = 0; i < active.Count; i++)
                    {
                        float topI = TopOf(active[i].rect), botI = BottomOf(active[i].rect);
                        Require(botI >= -440f && topI <= 440f,
                            $"{label} HUD row {active[i].name} out of bounds: [{botI},{topI}].");
                        for (int j = i + 1; j < active.Count; j++)
                        {
                            float topJ = TopOf(active[j].rect), botJ = BottomOf(active[j].rect);
                            bool separated = botI >= topJ - 0.5f || botJ >= topI - 0.5f;
                            Require(separated,
                                $"{label} HUD rows overlapped: {active[i].name}=[{botI},{topI}] vs {active[j].name}=[{botJ},{topJ}].");
                        }
                    }
                }

                // 1. Paused mission switch confirmation: default Cancel, neutral re-arm, left stick / SelectMission locked.
                SelectFixtureMission(p, 2);
                foreach (var tick in DisplayStation(p, 1)) yield return tick;
                p.Sim.UnlockedStage = 5;
                p.Sim.Score = 450;
                p.TogglePause();
                yield return null;
                string pausedHomeText = CheckHud(hud, GamePhase.Paused);
                Require(pausedHomeText.Contains("返回后从已保存任务起点续玩") && !pausedHomeText.Contains("保留本关起点存档"),
                    "Paused Home footer did not clarify saved checkpoint semantics.");
                string cpBeforeSwitch = (string)checkpointJsonField.GetValue(p);
                p.OpenMenuPage(MenuPage.Missions);
                p.SelectMission(-1); // target stage 1
                Require(p.SelectedMission == 1 && p.CurrentMenuPage == MenuPage.Missions,
                    "Paused Missions fixture did not select unlocked stage 1.");
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Paused && p.CurrentMenuPage == MenuPage.ConfirmSwitchMission &&
                    p.MenuCursor == 0 && p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1 && p.Sim.Score == 450,
                    $"Paused Missions confirm did not route safely to ConfirmSwitchMission: phase={p.Sim.Phase} page={p.CurrentMenuPage} cursor={p.MenuCursor}.");
                Require(!(bool)readyField.GetValue(rightField.GetValue(p)) && !(bool)readyField.GetValue(leftField.GetValue(p)),
                    "Entering ConfirmSwitchMission did not invalidate both hands for neutral re-arm.");

                // Held A/X and held right trigger without neutral re-arm cannot punch through confirmation.
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                FeedRight(false, true, Vector2.zero);
                handleMenuNav.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Paused && p.CurrentMenuPage == MenuPage.ConfirmSwitchMission &&
                    p.MenuCursor == 0 && p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1,
                    "Un-rearmed A/X or right trigger punched through ConfirmSwitchMission.");

                // Left stick BrowseMissions and SelectMission cannot change SelectedMission or leave ConfirmSwitchMission.
                ArmLeft();
                FeedLeft(new Vector2(0.9f, 0f));
                browseMissions.Invoke(p, null);
                p.SelectMission(1);
                p.SelectMission(-1);
                Require(p.CurrentMenuPage == MenuPage.ConfirmSwitchMission && p.SelectedMission == 1,
                    $"ConfirmSwitchMission allowed mission change or page escape: page={p.CurrentMenuPage} selected={p.SelectedMission}.");

                // HUD copy & non-overlap on different-stage ConfirmSwitchMission.
                yield return null;
                string diffSwitchText = CheckHud(hud, GamePhase.Paused);
                Require(diffSwitchText.Contains("确认切换任务") && diffSwitchText.Contains("取消") &&
                    diffSwitchText.Contains("放弃本关未结算成绩与段内进度") && diffSwitchText.Contains("第 1 段重新开始") &&
                    diffSwitchText.Contains("已完成关卡与解锁记录保留"),
                    "ConfirmSwitchMission different-stage copy is missing or incomplete.");
                AssertNoVerticalOverlap("ConfirmSwitchMission-diff");

                // Cancel (cursor 0) returns to Missions and preserves exact stage/route/score/checkpoint.
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Paused && p.CurrentMenuPage == MenuPage.Missions &&
                    p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1 && p.Sim.Score == 450 &&
                    (string)checkpointJsonField.GetValue(p) == cpBeforeSwitch,
                    "Canceling ConfirmSwitchMission mutated stage, route, score, or checkpoint.");

                // Locked / out-of-range mission (including -1 and Stages.Length) rejected before entering and when confirming.
                foreach (int invalidTarget in new[] { 9, -1, GameSimulation.Stages.Length })
                {
                    p.OpenMenuPage(MenuPage.Missions);
                    selectedSetter.Invoke(p, new object[] { invalidTarget });
                    p.ConfirmMenuSelection();
                    Require(p.Sim.Phase == GamePhase.Paused && p.CurrentMenuPage == MenuPage.Missions &&
                        p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1 && p.Sim.Score == 450 &&
                        (string)checkpointJsonField.GetValue(p) == cpBeforeSwitch,
                        $"Invalid mission {invalidTarget} entered ConfirmSwitchMission or mutated state.");
                    p.OpenMenuPage(MenuPage.ConfirmSwitchMission);
                    Require(p.CurrentMenuPage == MenuPage.Home,
                        $"Public OpenMenuPage(ConfirmSwitchMission) did not reject invalid SelectedMission={invalidTarget}.");
                    selectedSetter.Invoke(p, new object[] { 1 });
                    p.OpenMenuPage(MenuPage.ConfirmSwitchMission);
                    Require(p.CurrentMenuPage == MenuPage.ConfirmSwitchMission, "Valid Paused ConfirmSwitchMission failed to open.");
                    p.MoveMenuCursor(1);
                    selectedSetter.Invoke(p, new object[] { invalidTarget });
                    p.ConfirmMenuSelection();
                    Require(p.Sim.Phase == GamePhase.Paused && p.CurrentMenuPage == MenuPage.ConfirmSwitchMission &&
                        p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1 && p.Sim.Score == 450 &&
                        (string)checkpointJsonField.GetValue(p) == cpBeforeSwitch,
                        $"ConfirmSwitchMission confirm did not reject invalid SelectedMission={invalidTarget}.");
                }

                // Same-stage confirmation copy ("确认重开本关") & short B/Y resume contract.
                selectedSetter.Invoke(p, new object[] { 2 });
                p.OpenMenuPage(MenuPage.ConfirmSwitchMission);
                yield return null;
                string sameSwitchText = CheckHud(hud, GamePhase.Paused);
                Require(sameSwitchText.Contains("确认重开本关") && sameSwitchText.Contains("取消") &&
                    sameSwitchText.Contains("放弃本关未结算成绩与段内进度") && sameSwitchText.Contains("第 1 段重新开始") &&
                    sameSwitchText.Contains("已完成关卡与解锁记录保留"),
                    "ConfirmSwitchMission same-stage restart copy is missing or incomplete.");
                AssertNoVerticalOverlap("ConfirmSwitchMission-same");
                handleSecondary.Invoke(p, new object[] { true, 200f });
                handleSecondary.Invoke(p, new object[] { false, 200.1f });
                Require(p.Sim.Phase == GamePhase.Playing && p.CurrentMenuPage == MenuPage.Home &&
                    p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1,
                    "Short B/Y on ConfirmSwitchMission did not resume combat at original beat.");

                // Confirm (cursor 1) restarts same stage at beat 0; confirm different stage switches at beat 0.
                p.TogglePause();
                p.OpenMenuPage(MenuPage.Missions);
                selectedSetter.Invoke(p, new object[] { 2 });
                p.ConfirmMenuSelection();
                ArmRight();
                p.MoveMenuCursor(1);
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 0,
                    "Confirming same-stage ConfirmSwitchMission did not restart stage 2 at beat 0.");
                p.TogglePause();
                p.OpenMenuPage(MenuPage.Missions);
                p.SelectMission(-1); // stage 1
                p.ConfirmMenuSelection();
                ArmRight();
                p.MoveMenuCursor(1);
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 1 && p.Sim.RouteIndex == 0,
                    "Confirming different-stage ConfirmSwitchMission did not switch to stage 1 beat 0.");

                // Public OpenMenuPage(ConfirmSwitchMission) rejects Ready; Ready Missions confirm & public StartSelectedMission / RestartGame stay direct.
                p.QuitGame();
                p.OpenMenuPage(MenuPage.ConfirmSwitchMission);
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Home,
                    "Public OpenMenuPage(ConfirmSwitchMission) did not reject Ready phase.");
                p.OpenMenuPage(MenuPage.Missions);
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 1,
                    "Ready Missions confirm no longer starts selected mission directly.");
                p.TogglePause();
                selectedSetter.Invoke(p, new object[] { 0 });
                p.StartSelectedMission();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 0,
                    "Public StartSelectedMission() in Paused broke direct API contract.");

                // 1b. Transition -> TogglePause -> Quit -> ContinueCampaign saves NEXT stage checkpoint and avoids false current-stage copy.
                SelectFixtureMission(p, 2);
                foreach (var tick in DisplayStation(p, CampaignRoute.Count - 1)) yield return tick;
                Time.timeScale = 10f;
                float transDeadline = Time.realtimeSinceStartup + 10f;
                while (p.Sim.Phase == GamePhase.Playing && Time.realtimeSinceStartup < transDeadline)
                {
                    foreach (var enemy in p.Sim.Enemies.Where(e => e.Wave == p.Sim.RouteIndex)) enemy.Dead = true;
                    yield return null;
                }
                Time.timeScale = 1f;
                Require(p.Sim.Phase == GamePhase.Transition,
                    $"Stage 2 did not enter GamePhase.Transition after clearing final beat (phase={p.Sim.Phase}).");
                p.TogglePause();
                yield return null;
                Require(p.Sim.Phase == GamePhase.Paused, "TogglePause from Transition did not enter Paused.");
                string transPauseText = CheckHud(hud, GamePhase.Paused);
                Require(transPauseText.Contains("返回后从已保存任务起点续玩") && !transPauseText.Contains("保留本关起点存档"),
                    "Transition->Paused footer did not show neutral checkpoint prompt.");
                handleSecondary.Invoke(p, new object[] { true, 205f });
                handleSecondary.Invoke(p, new object[] { true, 206.3f });
                handleSecondary.Invoke(p, new object[] { false, 206.4f });
                Require(p.Sim.Phase == GamePhase.Ready && p.HasCheckpoint,
                    "Long B/Y from Transition->Paused did not return to Ready with checkpoint.");
                p.ContinueCampaign();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 3 && p.Sim.RouteIndex == 0,
                    $"ContinueCampaign after Transition->Paused->Quit did not start next stage (3,0): got ({p.Sim.StageIndex},{p.Sim.RouteIndex}).");

                // 2. Real Lost failure at stage 2 beat 1: accurate copy, no "进行中", no overlap, A/X retries beat 1, long B/Y -> Ready -> Continue at beat 0.
                SelectFixtureMission(p, 2);
                foreach (var tick in DisplayStation(p, 1)) yield return tick;
                p.Sim.ApplyPlayerDamage(999);
                yield return null;
                float settleDeadline = Time.realtimeSinceStartup + 1.5f;
                while ((hud.MenuAlpha < 0.99f || hud.SettlementProgress < 0.99f) && Time.realtimeSinceStartup < settleDeadline)
                    yield return null;
                string lostText = CheckHud(hud, GamePhase.Lost);
                Require(!lostText.Contains("进行中") && lostText.Contains("失败位置") && lostText.Contains("第 2/4 段") &&
                    lostText.Contains("存档起点") && lostText.Contains("第 1 段"),
                    "Lost HUD copy did not match failure beat and stage-start checkpoint semantics: " + lostText);
                AssertNoVerticalOverlap("GamePhase-Lost");
                ArmRight();
                FeedRight(true, false, Vector2.zero);
                dispatchPrimary.Invoke(p, null);
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1,
                    "Lost A/X did not retry current beat (stage 2 beat 1).");
                p.Sim.ApplyPlayerDamage(999);
                Require(p.Sim.Phase == GamePhase.Lost, "Could not re-enter Lost for long B/Y check.");
                handleSecondary.Invoke(p, new object[] { true, 210f });
                handleSecondary.Invoke(p, new object[] { true, 211.3f });
                handleSecondary.Invoke(p, new object[] { false, 211.4f });
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Home && p.HasCheckpoint,
                    "Long B/Y from Lost did not return to Ready Home with checkpoint.");
                p.ContinueCampaign();
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 0,
                    "ContinueCampaign after Lost long B/Y did not resume at stage 2 beat 0.");

                // 3. Long-press B/Y feedback gating: Ready->Ready, unfocused, SafetyPaused-at-entry, MasterVolume==0, pitch==1.
                var hudAudio = (AudioSource)hudAudioField.GetValue(hud);
                Require(hudAudio != null && Mathf.Approximately(hudAudio.pitch, 1f),
                    "HUD AudioSource missing or pitch altered before Round 16 secondary feedback check.");
                p.QuitGame();
                handleSecondary.Invoke(p, new object[] { true, 220f });
                handleSecondary.Invoke(p, new object[] { true, 221.3f });
                handleSecondary.Invoke(p, new object[] { false, 221.4f });
                Require(p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Home && Mathf.Approximately(hudAudio.pitch, 1f),
                    "Ready->Ready long B/Y broke Ready state or altered pitch.");
                p.StartGame();
                InvokePlayer(p, "PauseForSafety", "QA long B/Y safety gate");
                onFocus.Invoke(hud, new object[] { false });
                handleSecondary.Invoke(p, new object[] { true, 230f });
                handleSecondary.Invoke(p, new object[] { true, 231.3f });
                handleSecondary.Invoke(p, new object[] { false, 231.4f });
                onFocus.Invoke(hud, new object[] { true });
                Require(p.Sim.Phase == GamePhase.Ready && Mathf.Approximately(hudAudio.pitch, 1f),
                    "SafetyPaused/unfocused long B/Y altered pitch or failed QuitGame.");
                p.StartGame();
                InvokePlayer(p, "PauseForSafety", "QA long B/Y safety-at-entry gate");
                Require(p.SafetyPaused, "PauseForSafety did not set SafetyPaused before long B/Y check.");
                handleSecondary.Invoke(p, new object[] { true, 235f });
                handleSecondary.Invoke(p, new object[] { true, 236.3f });
                handleSecondary.Invoke(p, new object[] { false, 236.4f });
                Require(p.Sim.Phase == GamePhase.Ready && !p.SafetyPaused && Mathf.Approximately(hudAudio.pitch, 1f) &&
                    hudAudio.enabled && hudAudio.gameObject.activeInHierarchy,
                    "SafetyPaused-at-entry long B/Y failed clean Ready return or altered AudioSource state/pitch.");
                int volGuard = 0;
                while (p.MasterVolume > 0.01f && volGuard++ < 6) p.CycleMasterVolume();
                Require(p.MasterVolume <= 0.01f && AudioListener.volume <= 0.01f, "Could not mute MasterVolume for long B/Y gate check.");
                p.StartGame();
                handleSecondary.Invoke(p, new object[] { true, 240f });
                handleSecondary.Invoke(p, new object[] { true, 241.3f });
                handleSecondary.Invoke(p, new object[] { false, 241.4f });
                Require(p.Sim.Phase == GamePhase.Ready && AudioListener.volume <= 0.01f && Mathf.Approximately(hudAudio.pitch, 1f) &&
                    hudAudio.enabled && hudAudio.gameObject.activeInHierarchy,
                    "Muted long B/Y broke silence, AudioSource state, or pitch invariant.");

                Note("PASS Round16回归：暂停切关二次确认（默认取消/中性重臂防穿透/左摇杆与SelectMission锁定/同关与异关文案防重叠/锁关及-1与Stages.Length越界双重拦截/取消保原段原分原存档/B/Y短按恢复/确认切关与重开）、Transition暂停退出续玩下一关起点、Ready与公开API旧契约、失败态精准文案防重叠与A/X重打本段/长按B/Y归首页续玩段1、及SafetyPaused入口/静音长按B/Y状态门控与pitch==1（仅验证桌面状态/静音门控，无音频设备无法观测实际声学输出，亦不代表PICO真机触觉验收）。");
            }
            finally
            {
                Time.timeScale = savedScale;
                if (hadVolumeKey) PlayerPrefs.SetFloat(ShanghaiVRPreferences.MasterVolumeKey, savedVolumePref);
                else PlayerPrefs.DeleteKey(ShanghaiVRPreferences.MasterVolumeKey);
                PlayerPrefs.Save();
                masterVolumeSetter.Invoke(p, new object[] { savedVolume });
                AudioListener.volume = savedListenerVolume;
                if (hud != null)
                {
                    onFocus.Invoke(hud, new object[] { savedFocused });
                    onPause.Invoke(hud, new object[] { savedPaused });
                }
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckPresentationAnimations(VRPlayerController p)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            var reel = p.GetComponent<ShanghaiStoryReel>();
            var camera = p.HeadCamera.GetComponent<Camera>();
            float savedScale = Time.timeScale;
            Vector3 savedRightLocalPos = p.RightController.localPosition;
            Quaternion savedRightLocalRot = p.RightController.localRotation;
            var hudFlags = BindingFlags.Instance | BindingFlags.NonPublic;
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", hudFlags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", hudFlags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", hudFlags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", hudFlags);
            Require(appFocusedField != null && appPausedField != null && onFocus != null && onPause != null,
                "HUD focus/pause lifecycle members are missing.");
            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            try
            {
                // Headless batchmode starts unfocused; establish foreground focus precondition via real HUD callbacks.
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });
                Time.timeScale = 1f;
                p.StartNewCampaign();
                p.StartGame();
                float deadline = Time.realtimeSinceStartup + 1.2f;
                while (hud.MenuCanvasActive && Time.realtimeSinceStartup < deadline) yield return null;
                Require(!hud.MenuCanvasActive && hud.MenuAlpha == 0f,
                    "Menu fade-out did not complete cleanly after entering Playing.");

                Vector3 camPosBefore = p.HeadCamera.localPosition;
                Quaternion camRotBefore = p.HeadCamera.localRotation;
                float fovBefore = camera != null ? camera.fieldOfView : 0f;
                int countBefore = hud.MenuTransitionCount;

                // 1. Paused menu fade-in runs on unscaled time, triggers once per phase change, and never restarts on 10Hz refresh.
                Time.timeScale = 0f;
                p.TogglePause();
                yield return null;
                Require(hud.MenuTransitionCount == countBefore + 1,
                    $"Paused phase change should trigger menu transition once: {countBefore} -> {hud.MenuTransitionCount}.");
                float earlyAlpha = hud.MenuAlpha;
                Require(hud.MenuCanvasActive && earlyAlpha >= 0.04f && earlyAlpha < 0.99f,
                    $"Paused menu fade-in expected active alpha in [0.04, 0.99), got active={hud.MenuCanvasActive} alpha={earlyAlpha}.");
                float lastAlpha = earlyAlpha;
                deadline = Time.realtimeSinceStartup + 1.2f;
                while (hud.MenuAlpha < 0.99f && Time.realtimeSinceStartup < deadline)
                {
                    hud.RefreshNow();
                    Require(hud.MenuTransitionCount == countBefore + 1,
                        "10Hz RefreshNow restarted menu transition animation.");
                    Require(hud.MenuAlpha + 0.001f >= lastAlpha,
                        $"Menu fade-in regressed on refresh: {lastAlpha} -> {hud.MenuAlpha}.");
                    lastAlpha = hud.MenuAlpha;
                    yield return null;
                }
                Require(hud.MenuAlpha >= 0.99f, $"Paused menu did not settle to full readability: alpha={hud.MenuAlpha}.");
                CheckHud(hud, GamePhase.Paused);
                Require(reel == null || (reel.ReelCanvasActive && reel.ReelAlpha >= 0.04f),
                    $"Story reel alpha was culled while visible: focused={appFocusedField.GetValue(hud)} appPaused={appPausedField.GetValue(hud)} safety={p.SafetyPaused} phase={p.Sim.Phase} canvasActive={reel?.ReelCanvasActive} alpha={reel?.ReelAlpha}.");

                // 2. Selected option subtle planar response without moving camera or whole VR panel.
                int savedUnlocked = p.Sim.UnlockedStage;
                p.Sim.UnlockedStage = Mathf.Max(savedUnlocked, 2);
                p.SelectMission(1);
                yield return null;
                float peakScale = hud.SelectedPlateScale;
                deadline = Time.realtimeSinceStartup + 0.6f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    peakScale = Mathf.Max(peakScale, hud.SelectedPlateScale);
                    if (hud.SelectedPlateScale <= 1.001f && peakScale > 1.005f) break;
                    yield return null;
                }
                Require(peakScale > 1.005f && peakScale <= 1.045f && hud.SelectedPlateScale <= 1.002f,
                    $"Selection feedback out of planar range: peak={peakScale}, settled={hud.SelectedPlateScale}.");
                Require(Vector3.Distance(p.HeadCamera.localPosition, camPosBefore) < 0.0001f &&
                    Quaternion.Angle(p.HeadCamera.localRotation, camRotBefore) < 0.01f &&
                    (camera == null || Mathf.Abs(camera.fieldOfView - fovBefore) < 0.01f),
                    "Menu animation mutated head camera pose or FOV.");

                // 3. Route comfort blink covers warp at alpha=1 and clears on unscaled time even when Time.timeScale==0.
                p.TogglePause();
                yield return null;
                p.RouteEncounter.Enter(p.Sim, true);
                Require(p.RouteEncounter.Transitioning && p.RouteEncounter.BlinkActive && p.RouteEncounter.BlinkAlpha >= 0.99f,
                    $"Route blink did not cover warp opaquely: active={p.RouteEncounter.BlinkActive} alpha={p.RouteEncounter.BlinkAlpha}.");
                bool sawMidBlink = false;
                deadline = Time.realtimeSinceStartup + 1.2f;
                while (p.RouteEncounter.Transitioning && Time.realtimeSinceStartup < deadline)
                {
                    float a = p.RouteEncounter.BlinkAlpha;
                    if (a > 0.05f && a < 0.95f) sawMidBlink = true;
                    yield return null;
                }
                Require(!p.RouteEncounter.Transitioning && !p.RouteEncounter.BlinkActive && p.RouteEncounter.BlinkAlpha == 0f && sawMidBlink,
                    $"Route blink failed unscaled fade: transitioning={p.RouteEncounter.Transitioning} active={p.RouteEncounter.BlinkActive} alpha={p.RouteEncounter.BlinkAlpha} mid={sawMidBlink}.");
                Require(Vector3.Distance(p.HeadCamera.localPosition, camPosBefore) < 0.0001f &&
                    Quaternion.Angle(p.HeadCamera.localRotation, camRotBefore) < 0.01f,
                    "Route transition forced camera movement or rotation.");

                // 4. Settlement staggered reveal does not mutate Sim/timeScale and interrupts cleanly.
                Time.timeScale = 1f;
                p.Sim.Score = 1280;
                p.Sim.Kills = 9;
                p.Sim.Shots = 12;
                p.Sim.Hits = 9;
                int snapScore = p.Sim.Score, snapKills = p.Sim.Kills, snapShots = p.Sim.Shots, snapHits = p.Sim.Hits;
                p.Sim.Phase = GamePhase.Won;
                yield return null;
                float earlySettle = hud.SettlementProgress;
                Require(earlySettle < 0.5f, $"Settlement skipped staggered reveal: early={earlySettle}.");
                Require(p.Sim.Score == snapScore && p.Sim.Kills == snapKills && p.Sim.Shots == snapShots &&
                    p.Sim.Hits == snapHits && Mathf.Abs(Time.timeScale - 1f) < 0.001f,
                    "Settlement reveal mutated simulation stats or Time.timeScale.");
                deadline = Time.realtimeSinceStartup + 1.5f;
                while ((hud.SettlementProgress < 0.99f || hud.MenuAlpha < 0.99f) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Require(hud.SettlementProgress >= 0.99f && hud.MenuAlpha >= 0.99f,
                    $"Settlement did not settle cleanly: settle={hud.SettlementProgress} menu={hud.MenuAlpha}.");
                CheckHud(hud, GamePhase.Won);
                Require(hud.VisibleStatsText.Contains("分数 1280") && hud.VisibleStatsText.Contains("击倒 9"),
                    "Settled Won HUD did not show exact final stats: " + hud.VisibleStatsText);

                p.Sim.Phase = GamePhase.Lost;
                yield return null;
                Require(hud.SettlementProgress < 0.5f, "Lost phase did not start fresh settlement reveal.");
                p.QuitGame();
                yield return null;
                Require(p.Sim.Phase == GamePhase.Ready, "QuitGame did not interrupt settlement immediately.");

                // 5. InitializeUI idempotency and zero residual Canvas/mask on disable.
                int transformsBefore = p.GetComponentsInChildren<Transform>(true).Length;
                int groupsBefore = p.GetComponentsInChildren<CanvasGroup>(true).Length;
                hud.InitializeUI(); hud.InitializeUI();
                Require(transformsBefore == p.GetComponentsInChildren<Transform>(true).Length &&
                    groupsBefore == p.GetComponentsInChildren<CanvasGroup>(true).Length,
                    "Repeated InitializeUI grew Transform or CanvasGroup count.");

                p.StartGame();
                p.RouteEncounter.Enter(p.Sim, true);
                hud.enabled = false;
                p.RouteEncounter.enabled = false;
                Require(!hud.MenuCanvasActive && hud.MenuAlpha == 0f && !hud.StoryVisible && hud.StoryAlpha == 0f &&
                    !p.RouteEncounter.BlinkActive && p.RouteEncounter.BlinkAlpha == 0f,
                    "Disable left lingering Canvas or route blink mask.");

                // 6. Round 12 edge-case regression: StoryReel isolation on HUD-only disable & focus/pause, plus monotonic DismissStory.
                hud.enabled = true;
                p.RouteEncounter.enabled = true;
                Time.timeScale = 1f;
                p.StartNewCampaign();
                p.StartGame();
                p.TogglePause();
                deadline = Time.realtimeSinceStartup + 0.8f;
                while (reel != null && (!reel.ReelCanvasActive || reel.ReelAlpha < 0.04f) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Require(reel != null && reel.ReelCanvasActive && reel.ReelAlpha >= 0.04f,
                    "StoryReel did not become active in Paused state.");
                // 6a. Disabling HUD alone hides StoryReel immediately; re-enabling restores a single unique chapter Canvas.
                hud.enabled = false;
                Require(!reel.ReelCanvasActive && reel.ReelAlpha == 0f,
                    "Disabling HUD alone in Paused left chapter StoryReel Canvas active.");
                hud.enabled = true;
                yield return null; yield return null;
                int filmCanvasCount = p.GetComponentsInChildren<Canvas>(true).Count(c => c.name == "Chapter story film");
                Require(filmCanvasCount == 1 && reel.ReelCanvasActive && reel.ReelAlpha >= 0.04f,
                    $"Re-enabling HUD broke StoryReel uniqueness or restore: count={filmCanvasCount} active={reel.ReelCanvasActive} alpha={reel.ReelAlpha}.");

                // 6b. HUD focus-loss and app-pause callbacks hide StoryReel immediately and keep it hidden across subsequent frames.
                onFocus.Invoke(hud, new object[] { false });
                Require(!reel.ReelCanvasActive && reel.ReelAlpha == 0f, "OnApplicationFocus(false) did not hide StoryReel immediately.");
                for (int f = 0; f < 3; f++)
                {
                    yield return null;
                    Require(!reel.ReelCanvasActive && reel.ReelAlpha == 0f, "StoryReel resurrected while unfocused.");
                }
                onFocus.Invoke(hud, new object[] { true });
                yield return null; yield return null;
                Require(reel.ReelCanvasActive && reel.ReelAlpha >= 0.04f, "StoryReel did not restore after OnApplicationFocus(true).");

                onPause.Invoke(hud, new object[] { true });
                Require(!reel.ReelCanvasActive && reel.ReelAlpha == 0f, "OnApplicationPause(true) did not hide StoryReel immediately.");
                for (int f = 0; f < 3; f++)
                {
                    yield return null;
                    Require(!reel.ReelCanvasActive && reel.ReelAlpha == 0f, "StoryReel resurrected while app-paused.");
                }
                onPause.Invoke(hud, new object[] { false });
                yield return null;

                // 6c. DismissStory during early/mid fade-in decreases alpha monotonically without jump; repeat DismissStory does not restart.
                foreach (float targetMinAlpha in new[] { 0.04f, 0.20f })
                {
                    p.QuitGame();
                    yield return null;
                    p.RightController.localPosition = new Vector3(0.25f, 1.50f, 0.50f);
                    p.RightController.localRotation = Quaternion.identity;
                    p.StartNewCampaign();
                    InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                    deadline = Time.realtimeSinceStartup + 1.0f;
                    while ((!hud.StoryVisible || hud.StoryAlpha < targetMinAlpha) && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Require(hud.StoryVisible && !string.IsNullOrEmpty(hud.VisibleStory) &&
                        hud.StoryAlpha >= targetMinAlpha && hud.StoryAlpha < 0.99f,
                        $"Story card did not reach fade-in window [{targetMinAlpha}, 0.99): visible={hud.StoryVisible} alpha={hud.StoryAlpha} phase={p.Sim.Phase} focused={appFocusedField.GetValue(hud)} appPaused={appPausedField.GetValue(hud)} storyLen={hud.VisibleStory?.Length ?? 0}.");
                    float prevAlpha = hud.StoryAlpha;
                    hud.DismissStory();
                    bool repeated = false;
                    deadline = Time.realtimeSinceStartup + 0.8f;
                    while (hud.StoryVisible && Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                        float current = hud.StoryAlpha;
                        Require(current <= prevAlpha + 0.0001f,
                            $"DismissStory jumped alpha upward from {prevAlpha} to {current} (targetMin={targetMinAlpha}).");
                        prevAlpha = current;
                        if (!repeated && hud.StoryVisible)
                        {
                            repeated = true;
                            hud.DismissStory();
                        }
                    }
                    Require(!hud.StoryVisible && hud.StoryAlpha == 0f,
                        $"Story card did not finish hiding after DismissStory (targetMin={targetMinAlpha}).");
                }
                Note("PASS 表现层动效回归：菜单淡入淡出/10Hz不重启/暂停态非缩放驱动/选中微响应/路线遮罩全覆盖与零残留/结算分段揭示与即时打断/StoryReel失焦禁用隔离/故事卡单调收起。");
            }
            finally
            {
                Time.timeScale = savedScale;
                if (p != null && p.RightController != null)
                {
                    p.RightController.localPosition = savedRightLocalPos;
                    p.RightController.localRotation = savedRightLocalRot;
                    InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                }
                if (hud != null)
                {
                    onFocus.Invoke(hud, new object[] { savedFocused });
                    onPause.Invoke(hud, new object[] { savedPaused });
                    hud.enabled = true;
                }
                if (p != null && p.RouteEncounter != null) p.RouteEncounter.enabled = true;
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
            InvokePlayer(p, "HandleSecondaryInput", (bool)sampledType.GetField("Secondary").GetValue(sampledHand), 40f);
            SampleGrip(false, false, true);
            bool secondaryAfterLoss = (bool)sampledType.GetField("Secondary").GetValue(sampledHand);
            InvokePlayer(p, "HandleSecondaryInput", secondaryAfterLoss, 40.1f);
            Require(secondaryAfterLoss && p.Sim.Phase == GamePhase.Playing,
                "Missing grip sample dropped held B/Y or triggered a short-release pause.");
            SampleGrip(true, true, true); SampleGrip(false, true, true);
            Require(!p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock && ActiveFriendlyProjectiles(p) == sampledProjectiles,
                "Hold -> missing sample -> held -> release threw or consumed the stale grenade.");
            SampleGrip(false, true, false);
            bool releasedAfterGripLoss = (bool)InvokePlayer(p, "HandleSecondaryInput",
                (bool)sampledType.GetField("Secondary").GetValue(sampledHand), 40.2f);
            Require(releasedAfterGripLoss && p.Sim.Phase == GamePhase.Paused,
                "Held B/Y did not pause on genuine release after a transient missing grip sample.");
            p.TogglePause();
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
                if (index == 1) InvokePlayer(p, "ExplodeRouteProp", blast, 1.2f, 12, false);
                else InvokePlayer(p, "Explode", blast, 1.2f, 12, false, false);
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
            var motorbikeRiderField = typeof(ShanghaiRouteEncounter)
                .GetField("_motorbikeRider", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(motorbikeRiderField != null, "ShanghaiRouteEncounter._motorbikeRider field is missing.");
            var routePropMovingField = typeof(RouteProp)
                .GetField("Moving", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(routePropMovingField != null, "RouteProp.Moving field is missing.");
            bool checkedStation = false, escortMoved = false;
            bool sawDuelRoom = false;
            string lastAimDiag = "none";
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
                        " alive=" + string.Join(",", p.Sim.Enemies.Where(e => e.IsPresent).Select(e => e.Id + "/" + e.Role + "/" + e.Intent + "/" + e.Hp)) +
                        " lastDiag=" + lastAimDiag);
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
                        lastAimDiag = "none";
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
                        string transportDiag = null;
                        if (vehicle)
                        {
                            Vector3 currentVehicle = vehicle.transform.position;
                            float vehicleDelta = Vector3.Distance(initialVehicle, currentVehicle);
                            int motorbikeCandidates = p.Sim.Enemies.Count(e => e.Wave == beat && e.Entry == EnemyEntry.Motorbike);
                            var boundRider = motorbikeRiderField.GetValue(p.RouteEncounter) as EnemyState;
                            string boundRiderId = boundRider != null ? boundRider.Id : "null";
                            bool vehicleMoving = (bool)routePropMovingField.GetValue(vehicle);
                            transportDiag =
                                $"stage={stage} beat={beat} time={p.Sim.RouteTime:F3} kind={vehicle.Kind} " +
                                $"initial={initialVehicle:F3} current={currentVehicle:F3} delta={vehicleDelta:F4} " +
                                $"moving={vehicleMoving} rider={boundRiderId} waveMotorbikeCandidates={motorbikeCandidates} " +
                                $"rideDistance={p.RouteEncounter.RideDistance:F3}";
                            int activeTransportCount = p.RouteEncounter.Props.Count(t => t.gameObject.activeSelf &&
                                (t.Kind & (RouteFeature.Truck | RouteFeature.Motorbike | RouteFeature.Boat)) != 0);
                            bool riderlessSoleMotorbike = vehicle.Kind == RouteFeature.Motorbike &&
                                activeTransportCount == 1 && motorbikeCandidates == 0;
                            if (riderlessSoleMotorbike)
                            {
                                Require(boundRider == null && !vehicleMoving && vehicleDelta <= 0.01f,
                                    "Riderless motorbike did not remain stationary: " + transportDiag);
                                Note($"无骑手摩托驻停校验通过：{stage + 1:D2}.{beat + 1} ({transportDiag})");
                            }
                            else
                            {
                                Require(vehicleDelta > .1f, "Transport did not arrive in motion: " + transportDiag);
                                movingTransports++;
                            }
                        }
                        if (CampaignRoute.Has(stage, beat, RouteFeature.CarRide))
                        {
                            string rideDiag = transportDiag ??
                                $"stage={stage} beat={beat} time={p.Sim.RouteTime:F3} kind=none rideDistance={p.RouteEncounter.RideDistance:F3}";
                            Require(p.RouteEncounter.RideDistance > 0, "Ride stalled: " + rideDiag);
                        }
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
                    string frameDiag = null;
                    foreach (var enemy in actors.Where(e => e.State != null && e.State.IsPresent)
                        .OrderBy(e => e.State.Role == EnemyRole.Suicide ? 0 : e.State.Role == EnemyRole.Grenadier ? 1 : 2)
                        .ThenBy(e => Vector3.Distance(e.transform.position, p.HeadCamera.position)))
                    {
                        // Observe the surrender/draw cue; firing into the protected phase
                        // can empty the pistol immediately before the one-shot duel.
                        if (enemy.State.PhaseLeft > 0 || enemy.State.Encounter == EnemyEncounter.Hasegawa &&
                            enemy.State.Warning < .5f) continue;
                        var proxies = enemy.GetComponentsInChildren<EnemyHitProxy>()
                            .OrderByDescending(h => h.IsHeadshot).ToArray();
                        var rawCenters = new Vector3[proxies.Length];
                        for (int pi = 0; pi < proxies.Length; pi++)
                        {
                            var rawCol = proxies[pi].GetComponent<Collider>();
                            if (rawCol && rawCol.enabled) rawCenters[pi] = rawCol.bounds.center;
                        }
                        var enemyDiagEntries = frameDiag == null ? new List<string>(proxies.Length) : null;
                        enemy.BeginPhysicsPose();
                        try
                        {
                            Physics.SyncTransforms();
                            for (int pi = 0; pi < proxies.Length; pi++)
                            {
                                var proxy = proxies[pi];
                                var collider = proxy.GetComponent<Collider>();
                                if (!collider || !collider.enabled) continue;
                                Vector3 rawCenter = rawCenters[pi];
                                Vector3 posedCenter = collider.bounds.center;
                                Pose pose = AimPoseForPoint(p, posedCenter);
                                object shot = InvokePlayer(p, "ResolveShot", pose);
                                var contact = ShotValue<RaycastHit>(shot, "Hit");
                                bool hasHit = ShotValue<bool>(shot, "HasHit");
                                bool blocked = ShotValue<bool>(shot, "Blocked");
                                bool observerBlocked = ShotValue<bool>(shot, "ObserverBlocked");
                                Ray ray = ShotValue<Ray>(shot, "Ray");
                                string hitEnemyId = contact.collider ? (contact.collider.GetComponent<EnemyHitProxy>()?.EnemyId ?? "none") : "none";
                                if (enemy.State.Encounter == EnemyEncounter.Hasegawa)
                                    Note($"决斗命中检查：蓄力={enemy.State.IntentTime:F2} 保护={enemy.State.PhaseLeft:F2} " +
                                        $"头部={proxy.IsHeadshot} 遮挡={p.AimBlocked} " +
                                        $"最近碰撞={(contact.collider ? contact.collider.name : "none")} 装备={p.Sim.Equipment} 弹量={p.Sim.Ammo}");
                                if (p.AimBlocked || !hasHit || hitEnemyId != enemy.State.Id)
                                {
                                    if (enemyDiagEntries != null && enemyDiagEntries.Count < 3)
                                    {
                                        string closestName = contact.collider ? contact.collider.name : "none";
                                        enemyDiagEntries.Add(
                                            $"proxy={proxy.name}(head={proxy.IsHeadshot}) rawCenter={rawCenter:F3} posedCenter={posedCenter:F3} " +
                                            $"rayO={ray.origin:F3} rayD={ray.direction:F3} closest={closestName} " +
                                            $"hasHit={hasHit} blocked={blocked} obsBlocked={observerBlocked} hitEnemyId={hitEnemyId}");
                                    }
                                    continue;
                                }
                                int before = p.Sim.Shots;
                                InvokePlayer(p, "FireFromPose", pose);
                                Require(p.Sim.Shots == before + 1, "Physical bot shot did not reach firing pipeline.");
                                lastAimDiag = "none";
                                fired = true; break;
                            }
                        }
                        finally
                        {
                            enemy.EndPhysicsPose();
                        }
                        if (fired) break;
                        if (frameDiag == null && enemyDiagEntries != null && enemyDiagEntries.Count > 0)
                        {
                            frameDiag = $"stage={stage} beat={beat} enemy={enemy.State.Id}/{enemy.State.Role}/{enemy.State.Intent}/{enemy.State.Hp} " +
                                $"pos={enemy.State.Pos:F3} cover={enemy.State.CoverPosition:F3} dest={enemy.State.Destination:F3} crouched={enemy.State.Crouched} " +
                                $"probes=[{string.Join(" | ", enemyDiagEntries)}]";
                        }
                    }
                    if (!fired && frameDiag != null) lastAimDiag = frameDiag;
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
            var beforeStepper = before.PathStepper;
            var beforeCover = before.CoverResolver;
            var beforeDifficulty = before.Difficulty;
            Require(beforeStepper != null && beforeCover != null, "Initial simulation lost navigation callbacks before persistence check.");
            string state = JsonUtility.ToJson(before);
            foreach (string malformed in new[] { "", "{", "{}", "{\"Version\":-1}", new string('x', 32769) })
                Require(!(bool)restore.Invoke(p, new object[] { malformed }) && ReferenceEquals(before, p.Sim) &&
                    ReferenceEquals(beforeStepper, p.Sim.PathStepper) && ReferenceEquals(beforeCover, p.Sim.CoverResolver) &&
                    beforeDifficulty == p.Sim.Difficulty && state == JsonUtility.ToJson(p.Sim),
                    "Invalid saved data changed the active campaign or navigation/difficulty state.");
            int stage = p.Sim.StageIndex, unlocked = p.Sim.UnlockedStage;
            GameDifficulty savedDifficulty = p.Difficulty;
            var seenDifficulties = new HashSet<GameDifficulty>();
            for (int step = 0; step < 3; step++)
            {
                p.CycleDifficulty();
                seenDifficulties.Add(p.Difficulty);
                Require(p.Sim.Difficulty == p.Difficulty &&
                    PlayerPrefs.GetInt(ShanghaiVRPreferences.DifficultyKey, -1) == (int)p.Difficulty,
                    "CycleDifficulty did not synchronize simulation or isolated PlayerPrefs: " + p.Difficulty);

                var simBeforeLoad = p.Sim;
                cached.SetValue(p, string.Empty);
                Require(!p.HasCheckpoint, "Could not clear cached checkpoint in test.");
                load.Invoke(p, null);
                Require(p.HasCheckpoint && !ReferenceEquals(simBeforeLoad, p.Sim) &&
                    p.Sim.Phase == GamePhase.Ready && p.Sim.StageIndex == stage && p.Sim.UnlockedStage == unlocked,
                    "Persistent PlayerPrefs reload did not recover the saved mission.");
                Require(p.Sim.PathStepper != null && p.Sim.CoverResolver != null && p.Sim.Difficulty == p.Difficulty,
                    "LoadCheckpoint dropped navigation callbacks or difficulty: " + p.Difficulty);

                var simBeforeContinue = p.Sim;
                p.ContinueCampaign();
                Require(!ReferenceEquals(simBeforeContinue, p.Sim) && p.Sim.Phase == GamePhase.Playing &&
                    p.Sim.StageIndex == stage && p.Sim.PathStepper != null && p.Sim.CoverResolver != null &&
                    p.Sim.Difficulty == p.Difficulty,
                    "ContinueCampaign dropped navigation callbacks or difficulty: " + p.Difficulty);
                Vector3 resolvedCover = p.Sim.CoverResolver(0, GameSimulation.GetCoverPositions(stage, 0)[0]);
                Require(!float.IsNaN(resolvedCover.x) && !float.IsNaN(resolvedCover.z),
                    "CoverResolver returned non-finite position after ContinueCampaign.");
                if (p.Sim.Enemies.Count > 0)
                {
                    Vector3 stepped = p.Sim.PathStepper(p.Sim.Enemies[0], resolvedCover, 0.25f);
                    Require(!float.IsNaN(stepped.x) && !float.IsNaN(stepped.z),
                        "PathStepper returned non-finite position after ContinueCampaign.");
                }
                p.QuitGame();
            }
            Require(seenDifficulties.Count == 3 && p.Difficulty == savedDifficulty && p.Sim.Difficulty == savedDifficulty,
                "Persistence difficulty check did not cover all three difficulties and restore baseline.");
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

        public static void RunNavGridChecks()
        {
            try
            {
                CheckNavGridPhysicsBehavior();
                Debug.Log("PICO_NAVGRID_CHECKS_SUCCESS");
            }
            catch (Exception e)
            {
                Note("FAIL NavGrid物理行为回归：" + e);
                throw;
            }
        }

        private static void CheckNavGridPhysicsBehavior()
        {
            const float routeZ = 5000f;
            const float maxStep = 0.25f;
            const float stepTol = 0.001f;
            const float probeY = 0.9f;
            const float capsuleRadius = 0.18f;
            const int wallLayerMask = 1 << 0;

            var fixtureRoot = new GameObject("QA_NavGridFixture");
            var failures = new List<string>();
            try
            {
                Physics.SyncTransforms();
                var preExisting = Physics.OverlapBox(new Vector3(0f, 1.2f, routeZ - 18f), new Vector3(8f, 3f, 22f),
                    Quaternion.identity, wallLayerMask, QueryTriggerInteraction.Ignore);
                Require(preExisting.Length == 0,
                    "NavGrid isolated zone at routeZ=5000 is not empty: " + string.Join(",", preExisting.Select(c => c.name)));

                void ClearWalls()
                {
                    for (int i = fixtureRoot.transform.childCount - 1; i >= 0; i--)
                        Object.DestroyImmediate(fixtureRoot.transform.GetChild(i).gameObject);
                    Physics.SyncTransforms();
                }

                GameObject AddWall(string name, Vector3 center, Vector3 size)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = name;
                    go.layer = 0;
                    go.transform.SetParent(fixtureRoot.transform, false);
                    go.transform.position = center;
                    go.transform.localScale = size;
                    return go;
                }

                EnemyState MakeEnemy(string id, Vector3 pos)
                {
                    return new EnemyState
                    {
                        Id = id,
                        Pos = pos,
                        Active = true,
                        Wave = 0,
                        Squad = 0,
                        CoverIndex = 0,
                        Role = EnemyRole.Rifleman,
                        Entry = EnemyEntry.OnFoot,
                        Hp = 10,
                        MaxHp = 10,
                        Pace = 2.5f
                    };
                }

                void VerifyStep(string label, int stepIdx, Vector3 prev, Vector3 next, float stepLimit = maxStep)
                {
                    float dist = Vector3.Distance(prev, next);
                    if (dist > stepLimit + stepTol)
                        throw new InvalidOperationException($"{label} step {stepIdx}: displacement {dist:F4}m > stepLimit+tol ({stepLimit + stepTol:F4}m), prev={prev}, next={next}");
                    Vector3 p0 = new Vector3(prev.x, probeY, prev.z);
                    Vector3 p1 = new Vector3(next.x, probeY, next.z);
                    if (dist > 0.0005f)
                    {
                        if (Physics.Linecast(p0, p1, out RaycastHit lineHit, wallLayerMask, QueryTriggerInteraction.Ignore))
                            throw new InvalidOperationException($"{label} step {stepIdx}: Linecast hit {lineHit.collider.name} at {lineHit.point}, prev={prev}, next={next}");
                        Vector3 dir = (p1 - p0) / dist;
                        if (Physics.SphereCast(p0, capsuleRadius, dir, out RaycastHit sphereHit, dist, wallLayerMask, QueryTriggerInteraction.Ignore))
                            throw new InvalidOperationException($"{label} step {stepIdx}: SphereCast(r={capsuleRadius}) hit {sphereHit.collider.name} at {sphereHit.point}, prev={prev}, next={next}");
                    }
                }

                void RunCase(string name, Action body)
                {
                    try
                    {
                        ClearWalls();
                        body();
                    }
                    catch (Exception ex)
                    {
                        failures.Add(name + ": " + ex.Message);
                    }
                }

                // Case 1: Partial wall with right-side opening; agent must detour through opening and reach goal.
                RunCase("Case1_PartialWallDetour", () =>
                {
                    AddWall("QA_PartialWall", new Vector3(-1.75f, 1.2f, routeZ - 15.0f), new Vector3(7.5f, 2.4f, 0.6f));
                    Physics.SyncTransforms();
                    var grid = new ShanghaiNavGrid();
                    grid.Rebuild(routeZ);
                    var enemy = MakeEnemy("nav-c1", new Vector3(-2.25f, 0f, routeZ - 22.25f));
                    Vector3 goal = new Vector3(-2.25f, 0f, routeZ - 8.25f);
                    var list = new List<EnemyState> { enemy };
                    float maxX = enemy.Pos.x;
                    float now = 0f;
                    for (int s = 0; s < 160; s++)
                    {
                        Vector3 prev = enemy.Pos;
                        Vector3 next = grid.StepAgent(enemy, goal, maxStep, list, now);
                        VerifyStep("Case1", s, prev, next);
                        enemy.Pos = next;
                        maxX = Mathf.Max(maxX, enemy.Pos.x);
                        now += 0.1f;
                        if (Vector3.Distance(enemy.Pos, goal) <= 0.6f) break;
                    }
                    float finalDist = Vector3.Distance(enemy.Pos, goal);
                    if (maxX <= 2.2f)
                        throw new InvalidOperationException($"Did not detour through right opening: maxX={maxX:F3} (expected > 2.2), finalPos={enemy.Pos}");
                    if (finalDist > 0.6f)
                        throw new InvalidOperationException($"Did not reach goal around partial wall: finalDist={finalDist:F3}m (expected <= 0.6), finalPos={enemy.Pos}");
                });

                // Case 2: Sealed full-corridor wall; neither far start nor wall-adjacent start may cross or teleport.
                RunCase("Case2_SealedWallNoCross", () =>
                {
                    AddWall("QA_SealedWall", new Vector3(0f, 1.2f, routeZ - 15.0f), new Vector3(13.0f, 2.4f, 0.6f));
                    Physics.SyncTransforms();
                    var grid = new ShanghaiNavGrid();
                    grid.Rebuild(routeZ);
                    Vector3 goal = new Vector3(0.25f, 0f, routeZ - 8.25f);
                    float wallBackZ = routeZ - 15.3f;

                    var subCases = new[]
                    {
                        new { Tag = "Case2a_FarStart", Id = "nav-c2-far", Start = new Vector3(0.25f, 0f, routeZ - 22.25f), Steps = 80 },
                        new { Tag = "Case2b_WallAdjacent", Id = "nav-c2-adj", Start = new Vector3(0.25f, 0f, routeZ - 15.75f), Steps = 40 }
                    };
                    foreach (var sc in subCases)
                    {
                        var enemy = MakeEnemy(sc.Id, sc.Start);
                        var list = new List<EnemyState> { enemy };
                        float now = 0f;
                        for (int s = 0; s < sc.Steps; s++)
                        {
                            Vector3 prev = enemy.Pos;
                            Vector3 next = grid.StepAgent(enemy, goal, maxStep, list, now);
                            VerifyStep(sc.Tag, s, prev, next);
                            enemy.Pos = next;
                            if (enemy.Pos.z >= wallBackZ)
                                throw new InvalidOperationException($"{sc.Tag} step {s}: crossed sealed wall plane z={enemy.Pos.z:F3} >= {wallBackZ:F3}");
                            now += 0.1f;
                        }
                    }
                });

                // Case 3: L-shaped corner wall; diagonal start->goal must not corner-cut across wall corner.
                RunCase("Case3_LCornerNoCut", () =>
                {
                    AddWall("QA_LWall_Horiz", new Vector3(-2.24f, 1.2f, routeZ - 14.99f), new Vector3(4.52f, 2.4f, 1.02f));
                    AddWall("QA_LWall_Vert", new Vector3(-0.50f, 1.2f, routeZ - 18.00f), new Vector3(1.00f, 2.4f, 5.00f));
                    Physics.SyncTransforms();
                    var grid = new ShanghaiNavGrid();
                    grid.Rebuild(routeZ);
                    var enemy = MakeEnemy("nav-c3", new Vector3(1.25f, 0f, routeZ - 15.75f));
                    Vector3 goal = new Vector3(-1.25f, 0f, routeZ - 13.25f);
                    var list = new List<EnemyState> { enemy };
                    float now = 0f;
                    for (int s = 0; s < 100; s++)
                    {
                        Vector3 prev = enemy.Pos;
                        Vector3 next = grid.StepAgent(enemy, goal, maxStep, list, now);
                        VerifyStep("Case3", s, prev, next);
                        enemy.Pos = next;
                        now += 0.1f;
                        if (Vector3.Distance(enemy.Pos, goal) <= 0.6f) break;
                    }
                    float finalDist = Vector3.Distance(enemy.Pos, goal);
                    if (finalDist > 0.6f)
                        throw new InvalidOperationException($"Did not reach goal around L-corner: finalDist={finalDist:F3}m (expected <= 0.6), finalPos={enemy.Pos}");
                });

                // Case 4: Strict single-step bound under 2-enemy wall-hugging crowd separation.
                RunCase("Case4_StepBoundWithSeparation", () =>
                {
                    AddWall("QA_CorridorWall", new Vector3(0f, 1.2f, routeZ - 18.0f), new Vector3(0.6f, 2.4f, 16.0f));
                    Physics.SyncTransforms();
                    var grid = new ShanghaiNavGrid();
                    grid.Rebuild(routeZ);
                    var enemyA = MakeEnemy("nav-c4-a", new Vector3(0.55f, 0f, routeZ - 22.25f));
                    var enemyB = MakeEnemy("nav-c4-b", new Vector3(0.95f, 0f, routeZ - 22.20f));
                    Vector3 goalA = new Vector3(0.75f, 0f, routeZ - 12.25f);
                    Vector3 goalB = new Vector3(1.05f, 0f, routeZ - 12.25f);
                    var list = new List<EnemyState> { enemyA, enemyB };
                    float now = 0f;
                    for (int s = 0; s < 80; s++)
                    {
                        Vector3 prevA = enemyA.Pos;
                        Vector3 nextA = grid.StepAgent(enemyA, goalA, maxStep, list, now);
                        VerifyStep("Case4_EnemyA", s, prevA, nextA);
                        enemyA.Pos = nextA;
                        if (enemyA.Pos.x <= 0.3f)
                            throw new InvalidOperationException($"Case4_EnemyA step {s}: crossed wall plane x={enemyA.Pos.x:F3} <= 0.3");

                        Vector3 prevB = enemyB.Pos;
                        Vector3 nextB = grid.StepAgent(enemyB, goalB, maxStep, list, now);
                        VerifyStep("Case4_EnemyB", s, prevB, nextB);
                        enemyB.Pos = nextB;
                        if (enemyB.Pos.x <= 0.3f)
                            throw new InvalidOperationException($"Case4_EnemyB step {s}: crossed wall plane x={enemyB.Pos.x:F3} <= 0.3");

                        now += 0.1f;
                    }
                });

                // Case 5: Rebuild invalidates cached agent path for the same enemy.Id and reroutes around moved wall.
                RunCase("Case5_RebuildCacheInvalidation", () =>
                {
                    AddWall("QA_WallLeft", new Vector3(-1.75f, 1.2f, routeZ - 15.0f), new Vector3(7.5f, 2.4f, 0.6f));
                    Physics.SyncTransforms();
                    var grid = new ShanghaiNavGrid();
                    grid.Rebuild(routeZ);
                    var enemy = MakeEnemy("nav-c5-same-id", new Vector3(0.25f, 0f, routeZ - 22.25f));
                    Vector3 goal = new Vector3(0.25f, 0f, routeZ - 8.25f);
                    var list = new List<EnemyState> { enemy };
                    float now = 0f;
                    for (int s = 0; s < 12; s++)
                    {
                        Vector3 prev = enemy.Pos;
                        Vector3 next = grid.StepAgent(enemy, goal, maxStep, list, now);
                        VerifyStep("Case5_Phase1", s, prev, next);
                        enemy.Pos = next;
                        now += 0.05f;
                    }
                    if (enemy.Pos.x <= 0.5f)
                        throw new InvalidOperationException($"Phase1 did not start detouring right before Rebuild: pos={enemy.Pos}");

                    ClearWalls();
                    AddWall("QA_WallRight", new Vector3(1.75f, 1.2f, routeZ - 15.0f), new Vector3(7.5f, 2.4f, 0.6f));
                    Physics.SyncTransforms();
                    grid.Rebuild(routeZ);
                    enemy.Pos = new Vector3(0.25f, 0f, routeZ - 22.25f);
                    float minX = enemy.Pos.x;
                    for (int s = 0; s < 160; s++)
                    {
                        Vector3 prev = enemy.Pos;
                        Vector3 next = grid.StepAgent(enemy, goal, maxStep, list, now);
                        VerifyStep("Case5_Phase2", s, prev, next);
                        enemy.Pos = next;
                        minX = Mathf.Min(minX, enemy.Pos.x);
                        now += 0.1f;
                        if (Vector3.Distance(enemy.Pos, goal) <= 0.6f) break;
                    }
                    float finalDist = Vector3.Distance(enemy.Pos, goal);
                    if (minX >= -2.2f)
                        throw new InvalidOperationException($"Phase2 did not reroute through left opening after Rebuild: minX={minX:F3} (expected < -2.2), finalPos={enemy.Pos}");
                    if (finalDist > 0.6f)
                        throw new InvalidOperationException($"Phase2 did not reach goal after Rebuild: finalDist={finalDist:F3}m (expected <= 0.6), finalPos={enemy.Pos}");
                });

                // Case 6: Thin-wall 0.20m sphere-contact same-side escape (exact Stage 4 Beat 1 RearBuildingWall geometry),
                // verifying both standard 0.25m step and realistic small-dt 0.04m step with independent per-step displacement bounds.
                RunCase("Case6_ThinWallContactEscape", () =>
                {
                    AddWall("QA_RearBuildingWall", new Vector3(-5.15f, 1.7f, routeZ - 19.32f), new Vector3(2.2f, 3.4f, 0.15f));
                    Physics.SyncTransforms();
                    var grid = new ShanghaiNavGrid();
                    grid.Rebuild(routeZ);
                    float wallBackZ = routeZ - 19.395f;
                    Vector3 startPos = new Vector3(-4.548f, 0f, routeZ - 19.583f);
                    Vector3 goal = new Vector3(1.75f, 0f, routeZ - 21.75f);

                    var stepProfiles = new[]
                    {
                        new { Tag = "Case6a_Step025", Id = "nav-c6-025", StepLimit = maxStep, Dt = 0.1f, MaxSteps = 160 },
                        new { Tag = "Case6b_SmallStep004", Id = "nav-c6-004", StepLimit = 0.04f, Dt = 0.016f, MaxSteps = 450 }
                    };

                    foreach (var prof in stepProfiles)
                    {
                        var enemy = MakeEnemy(prof.Id, startPos);
                        var list = new List<EnemyState> { enemy };
                        float now = 0f;
                        bool escapedStart = false;
                        for (int s = 0; s < prof.MaxSteps; s++)
                        {
                            Vector3 prev = enemy.Pos;
                            Vector3 next = grid.StepAgent(enemy, goal, prof.StepLimit, list, now);
                            VerifyStep(prof.Tag, s, prev, next, prof.StepLimit);
                            enemy.Pos = next;
                            if (enemy.Pos.x >= -6.25f && enemy.Pos.x <= -4.05f && enemy.Pos.z >= wallBackZ)
                                throw new InvalidOperationException($"{prof.Tag} step {s}: crossed thin RearBuildingWall plane z={enemy.Pos.z:F3} >= {wallBackZ:F3}");
                            if (Vector3.Distance(enemy.Pos, startPos) > 0.10f) escapedStart = true;
                            now += prof.Dt;
                            if (Vector3.Distance(enemy.Pos, goal) <= 0.6f) break;
                        }
                        float finalDist = Vector3.Distance(enemy.Pos, goal);
                        if (!escapedStart)
                            throw new InvalidOperationException($"{prof.Tag}: stalled in thin-wall sphere contact at {enemy.Pos}");
                        if (finalDist > 0.6f)
                            throw new InvalidOperationException($"{prof.Tag}: did not reach goal after thin-wall escape: finalDist={finalDist:F3}m (expected <= 0.6), finalPos={enemy.Pos}");
                    }
                });

                if (failures.Count > 0)
                    throw new InvalidOperationException($"NavGrid physics regression failed ({failures.Count}/6):\n- " + string.Join("\n- ", failures));
                Note("PASS NavGrid物理行为回归：局部墙绕行、封闭墙不可穿（含贴墙起点）、L角不切角（Linecast+SphereCast0.18）、双敌分离步距约束、Rebuild改道、薄墙球接触同侧脱离（0.25m与0.04m小步）全部通过。");
            }
            finally
            {
                if (fixtureRoot) Object.DestroyImmediate(fixtureRoot);
                Physics.SyncTransforms();
            }
        }

        private static IEnumerable CheckSampledInputIsolationAndWeaponSwitch(VRPlayerController p)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var handType = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            var sampleValues = handType.GetMethod("SampleValues");
            var rightField = typeof(VRPlayerController).GetField("_rightInput", flags);
            var leftField = typeof(VRPlayerController).GetField("_leftInput", flags);
            var weaponLatchedField = typeof(VRPlayerController).GetField("_weaponLatched", flags);
            var reticleLatchedField = typeof(VRPlayerController).GetField("_reticleLatched", flags);

            bool HandBool(object h, string name) => (bool)handType.GetField(name).GetValue(h);
            Vector2 HandStick(object h) => (Vector2)handType.GetField("Stick").GetValue(h);
            object SampleHand(FieldInfo field, bool primary, bool secondary, bool trigger, bool grip,
                bool stickClick, Vector2 stick, bool gripValid)
            {
                object h = field.GetValue(p);
                handType.GetField("Tracked").SetValue(h, true);
                sampleValues.Invoke(h, new object[] { primary, secondary, trigger, grip, stickClick, stick, gripValid });
                field.SetValue(p, h);
                return h;
            }
            void ResetAndArmBothHands()
            {
                InvokePlayer(p, "InvalidateInputs");
                SampleHand(rightField, false, false, false, false, false, Vector2.zero, true);
                SampleHand(leftField, false, false, false, false, false, Vector2.zero, true);
            }

            bool savedReticleVisible = p.ReticleVisible;
            float savedReticleScale = p.ReticleScale;
            var failures = new List<string>();
            void Check(string tag, bool condition, string message)
            {
                if (!condition) failures.Add($"{tag}: {message}");
            }

            try
            {
                foreach (var driver in Object.FindObjectsOfType<TrackedPoseDriver>()) driver.enabled = false;
                p.HeadCamera.localPosition = new Vector3(0f, 1.65f, 0f);
                p.HeadCamera.localRotation = Quaternion.identity;

                // Case 1: Grip sample loss isolation (other inputs & held B/Y continue; left grip cancels safely without phantom throw).
                SelectFixtureMission(p, 2);
                while (p.RouteEncounter.Transitioning) yield return null;
                var leftPose = new Pose(p.HeadCamera.position + new Vector3(-.25f, -.18f, -.34f), Quaternion.LookRotation(Vector3.back));
                var rightPose = new Pose(p.HeadCamera.position + new Vector3(.25f, -.15f, -.34f), Quaternion.LookRotation(Vector3.back));
                p.LeftController.SetPositionAndRotation(leftPose.position, leftPose.rotation);
                p.RightController.SetPositionAndRotation(rightPose.position, rightPose.rotation);
                try
                {
                    // 1a. When !gripValid, trigger/primary/stickClick/stick on the same hand still sample and dispatch.
                    ResetAndArmBothHands();
                    reticleLatchedField.SetValue(p, false);
                    p.Sim.TryShoot(null, false, out _, out _, out _);
                    bool reticleBefore = p.ReticleVisible;
                    float scaleBefore = p.ReticleScale;

                    var rUnknown = SampleHand(rightField, true, false, true, false, true, new Vector2(0.85f, 0f), false);
                    Check("Case1a_OtherInputsOnGripLoss", HandBool(rUnknown, "Ready"),
                        "!gripValid invalidated Ready on the whole hand.");
                    Check("Case1a_OtherInputsOnGripLoss", HandBool(rUnknown, "Trigger") && HandBool(rUnknown, "TriggerPressed"),
                        "!gripValid dropped trigger held/edge.");
                    Check("Case1a_OtherInputsOnGripLoss", HandBool(rUnknown, "PrimaryPressed"),
                        "!gripValid dropped primary button press edge.");
                    Check("Case1a_OtherInputsOnGripLoss", HandBool(rUnknown, "StickPressed") && HandStick(rUnknown).x >= 0.7f,
                        "!gripValid dropped stick click or stick axis.");
                    Check("Case1a_OtherInputsOnGripLoss", !HandBool(rUnknown, "GripSampleValid") && !HandBool(rUnknown, "Grip") &&
                        !HandBool(rUnknown, "GripPressed") && !HandBool(rUnknown, "GripReleased"),
                        "!gripValid leaked a grip state or release edge.");

                    InvokePlayer(p, "DispatchStickClick");
                    Check("Case1a_OtherInputsOnGripLoss", p.ReticleVisible != reticleBefore,
                        "DispatchStickClick failed to toggle reticle during !gripValid.");
                    InvokePlayer(p, "AdjustReticleInput");
                    Check("Case1a_OtherInputsOnGripLoss", !Mathf.Approximately(p.ReticleScale, scaleBefore),
                        "AdjustReticleInput failed to adjust reticle scale during !gripValid.");

                    var lUnknown = SampleHand(leftField, false, false, true, false, false, Vector2.zero, false);
                    Check("Case1a_OtherInputsOnGripLoss", HandBool(lUnknown, "Ready") && HandBool(lUnknown, "TriggerPressed"),
                        "Left !gripValid dropped left trigger reload edge.");
                    if (HandBool(lUnknown, "TriggerPressed")) p.Sim.RequestReload();
                    Check("Case1a_OtherInputsOnGripLoss", p.Sim.ReloadLeft > 0f,
                        "Left trigger reload did not start during !gripValid.");

                    // 1b. Held B/Y (Secondary) is neither cancelled nor turned into a repeated short-press by !gripValid.
                    ResetAndArmBothHands();
                    SampleHand(leftField, false, true, false, false, false, Vector2.zero, true);
                    InvokePlayer(p, "CancelInvalidLeftGripSample");
                    InvokePlayer(p, "HandleSecondaryInput",
                        HandBool(rightField.GetValue(p), "Secondary") || HandBool(leftField.GetValue(p), "Secondary"), 100f);
                    Check("Case1b_SecondaryHoldSurvivesGripLoss", p.Sim.Phase == GamePhase.Playing,
                        "Initial B/Y hold unexpectedly changed phase.");

                    var lSecLost = SampleHand(leftField, false, true, false, false, false, Vector2.zero, false);
                    InvokePlayer(p, "CancelInvalidLeftGripSample");
                    InvokePlayer(p, "HandleSecondaryInput",
                        HandBool(rightField.GetValue(p), "Secondary") || HandBool(lSecLost, "Secondary"), 100.1f);
                    Check("Case1b_SecondaryHoldSurvivesGripLoss", HandBool(lSecLost, "Secondary") &&
                        !HandBool(lSecLost, "SecondarySampleLost") && !HandBool(lSecLost, "SecondaryPressed"),
                        "!gripValid dropped held Secondary or flagged SecondarySampleLost.");
                    Check("Case1b_SecondaryHoldSurvivesGripLoss", p.Sim.Phase == GamePhase.Playing,
                        "!gripValid turned held B/Y into an unintended short-press pause.");

                    var lSecRec = SampleHand(leftField, false, true, false, false, false, Vector2.zero, true);
                    InvokePlayer(p, "CancelInvalidLeftGripSample");
                    InvokePlayer(p, "HandleSecondaryInput",
                        HandBool(rightField.GetValue(p), "Secondary") || HandBool(lSecRec, "Secondary"), 100.2f);
                    Check("Case1b_SecondaryHoldSurvivesGripLoss", HandBool(lSecRec, "Secondary") && !HandBool(lSecRec, "SecondaryPressed"),
                        "Recovering gripValid while B/Y remained held fabricated a duplicate SecondaryPressed edge.");
                    Check("Case1b_SecondaryHoldSurvivesGripLoss", p.Sim.Phase == GamePhase.Playing,
                        "Recovering gripValid while B/Y remained held changed phase prematurely.");

                    var lSecRel = SampleHand(leftField, false, false, false, false, false, Vector2.zero, true);
                    InvokePlayer(p, "CancelInvalidLeftGripSample");
                    bool pausedOnRelease = (bool)InvokePlayer(p, "HandleSecondaryInput",
                        HandBool(rightField.GetValue(p), "Secondary") || HandBool(lSecRel, "Secondary"), 100.3f);
                    Check("Case1b_SecondaryHoldSurvivesGripLoss", pausedOnRelease && p.Sim.Phase == GamePhase.Paused,
                        "Releasing B/Y after transient !gripValid failed to pause (hold was cancelled by grip loss).");
                    if (p.Sim.Phase == GamePhase.Paused) p.TogglePause();

                    // 1c. Left grip loss emits no GripReleased/throw; recovering while still held cannot resume old throw;
                    // valid neutral grip + fresh press/release throws cleanly.
                    ResetAndArmBothHands();
                    if (p.Sim.Equipment != EquipmentType.Pistol) p.Sim.Equip(EquipmentType.Pistol);
                    int stock = p.Sim.GrenadeCount;
                    int friendly = ActiveFriendlyProjectiles(p);
                    void StepLeftGrip(bool gripHeld, bool gripValid)
                    {
                        var lh = SampleHand(leftField, false, false, false, gripHeld, false, Vector2.zero, gripValid);
                        InvokePlayer(p, "CancelInvalidLeftGripSample");
                        if (HandBool(lh, "Ready"))
                            InvokePlayer(p, "UpdateLeftGrenadeFromPose", leftPose,
                                HandBool(lh, "Grip"), HandBool(lh, "GripPressed"), HandBool(lh, "GripReleased"));
                    }
                    StepLeftGrip(true, true);
                    Check("Case1c_LeftGripLossSafety", p.LeftGrenadeHeld, "Valid left grip press did not acquire a grenade.");
                    StepLeftGrip(false, false);
                    var lgLost = leftField.GetValue(p);
                    Check("Case1c_LeftGripLossSafety", !HandBool(lgLost, "GripSampleValid") && !HandBool(lgLost, "GripReleased") &&
                        !p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock && ActiveFriendlyProjectiles(p) == friendly,
                        "Left !gripValid fabricated GripReleased or threw/consumed grenade.");
                    StepLeftGrip(true, true);
                    var lgStillHeld = leftField.GetValue(p);
                    Check("Case1c_LeftGripLossSafety", !HandBool(lgStillHeld, "GripPressed") && !HandBool(lgStillHeld, "Grip") &&
                        !p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock && ActiveFriendlyProjectiles(p) == friendly,
                        "Recovering gripValid while still held resumed or re-armed the old throw.");
                    StepLeftGrip(false, true);
                    var lgNeutral = leftField.GetValue(p);
                    Check("Case1c_LeftGripLossSafety", HandBool(lgNeutral, "GripSampleValid") && !HandBool(lgNeutral, "GripReleased") &&
                        !p.LeftGrenadeHeld && p.Sim.GrenadeCount == stock && ActiveFriendlyProjectiles(p) == friendly,
                        "Neutral grip sample after loss fabricated a release or threw.");
                    StepLeftGrip(true, true);
                    Check("Case1c_LeftGripLossSafety", HandBool(leftField.GetValue(p), "GripPressed") && p.LeftGrenadeHeld,
                        "Fresh left grip press after valid neutral sample did not arm a new grenade.");
                    StepLeftGrip(false, true);
                    Check("Case1c_LeftGripLossSafety", HandBool(leftField.GetValue(p), "GripReleased") && !p.LeftGrenadeHeld &&
                        p.Sim.GrenadeCount == stock - 1 && ActiveFriendlyProjectiles(p) == friendly + 1,
                        "Fresh left grip release after valid neutral sample did not throw exactly one grenade.");
                }
                catch (Exception ex)
                {
                    failures.Add("Case1_GripSampleLossIsolation exception: " + ex.Message);
                }

                // Case 2: Right-stick & Playing A/X weapon switch preserve trigger held/Ready + latches;
                // disconnect & pause/resume still require global neutral re-arm.
                SelectFixtureMission(p, 2);
                while (p.RouteEncounter.Transitioning) yield return null;
                try
                {
                    // 2a. Right-stick CycleWeaponStick preserves right trigger held & Ready with latch discipline.
                    ResetAndArmBothHands();
                    weaponLatchedField.SetValue(p, false);
                    EquipmentType eq0 = p.Sim.Equipment;
                    SampleHand(rightField, false, false, true, false, false, new Vector2(0f, 0.85f), true);
                    InvokePlayer(p, "CycleWeaponStick");
                    var rh1 = rightField.GetValue(p);
                    EquipmentType eq1 = p.Sim.Equipment;
                    Check("Case2a_StickWeaponSwitch", eq1 != eq0, "Right stick deflection did not switch weapon.");
                    Check("Case2a_StickWeaponSwitch", HandBool(rh1, "Ready") && HandBool(rh1, "Trigger"),
                        "CycleWeaponStick invalidated _rightInput (dropped Ready or right trigger held).");

                    SampleHand(rightField, false, false, true, false, false, new Vector2(0f, 0.85f), true);
                    InvokePlayer(p, "CycleWeaponStick");
                    var rh2 = rightField.GetValue(p);
                    Check("Case2a_StickWeaponSwitch", p.Sim.Equipment == eq1,
                        "Held stick deflection switched weapon a second time despite latch.");
                    Check("Case2a_StickWeaponSwitch", HandBool(rh2, "Ready") && HandBool(rh2, "Trigger") && !HandBool(rh2, "TriggerPressed"),
                        "Held trigger after stick switch lost Ready/Trigger or fabricated duplicate TriggerPressed.");

                    SampleHand(rightField, false, false, true, false, false, Vector2.zero, true);
                    InvokePlayer(p, "CycleWeaponStick");
                    var rh3 = rightField.GetValue(p);
                    Check("Case2a_StickWeaponSwitch", p.Sim.Equipment == eq1 && HandBool(rh3, "Ready") &&
                        HandBool(rh3, "Trigger") && !HandBool(rh3, "TriggerPressed"),
                        "Centering stick while holding trigger unexpectedly switched or dropped trigger.");

                    SampleHand(rightField, false, false, true, false, false, new Vector2(0f, 0.85f), true);
                    InvokePlayer(p, "CycleWeaponStick");
                    var rh4 = rightField.GetValue(p);
                    Check("Case2a_StickWeaponSwitch", p.Sim.Equipment != eq1,
                        "Second stick deflection after release did not re-switch weapon.");
                    Check("Case2a_StickWeaponSwitch", HandBool(rh4, "Ready") && HandBool(rh4, "Trigger") && !HandBool(rh4, "TriggerPressed"),
                        "Second stick switch dropped Ready/Trigger or fabricated duplicate TriggerPressed.");

                    // 2b. Playing-state A/X weapon switch preserves right trigger held & Ready with no duplicate edges.
                    var dispatchPrimary = typeof(VRPlayerController).GetMethod("DispatchPrimaryInput", flags);
                    if (dispatchPrimary == null)
                    {
                        failures.Add("Case2b_PrimaryWeaponSwitch: VRPlayerController.DispatchPrimaryInput private entry is missing (Playing A/X switch is still inlined in PollOpenXRInputs with _rightInput.Invalidate()).");
                    }
                    else
                    {
                        ResetAndArmBothHands();
                        EquipmentType a0 = p.Sim.Equipment;
                        SampleHand(rightField, true, false, true, false, false, Vector2.zero, true);
                        dispatchPrimary.Invoke(p, null);
                        var ar1 = rightField.GetValue(p);
                        EquipmentType a1 = p.Sim.Equipment;
                        Check("Case2b_PrimaryWeaponSwitch", a1 != a0, "Playing A press did not switch weapon.");
                        Check("Case2b_PrimaryWeaponSwitch", HandBool(ar1, "Ready") && HandBool(ar1, "Trigger"),
                            "Playing A weapon switch invalidated _rightInput (dropped Ready or right trigger held).");

                        SampleHand(rightField, true, false, true, false, false, Vector2.zero, true);
                        dispatchPrimary.Invoke(p, null);
                        var ar2 = rightField.GetValue(p);
                        Check("Case2b_PrimaryWeaponSwitch", p.Sim.Equipment == a1 && !HandBool(ar2, "PrimaryPressed"),
                            "Held A button switched twice or fabricated duplicate PrimaryPressed.");
                        Check("Case2b_PrimaryWeaponSwitch", HandBool(ar2, "Ready") && HandBool(ar2, "Trigger") && !HandBool(ar2, "TriggerPressed"),
                            "Held trigger during held A lost Ready/Trigger or fabricated duplicate TriggerPressed.");

                        SampleHand(rightField, false, false, true, false, false, Vector2.zero, true);
                        dispatchPrimary.Invoke(p, null);
                        var ar3 = rightField.GetValue(p);
                        Check("Case2b_PrimaryWeaponSwitch", p.Sim.Equipment == a1 && HandBool(ar3, "Ready") &&
                            HandBool(ar3, "Trigger") && !HandBool(ar3, "TriggerPressed"),
                            "Releasing A while holding trigger unexpectedly switched or dropped trigger.");

                        SampleHand(rightField, true, false, true, false, false, Vector2.zero, true);
                        dispatchPrimary.Invoke(p, null);
                        var ar4 = rightField.GetValue(p);
                        Check("Case2b_PrimaryWeaponSwitch", p.Sim.Equipment != a1 && HandBool(ar4, "Ready") &&
                            HandBool(ar4, "Trigger") && !HandBool(ar4, "TriggerPressed"),
                            "Fresh A press after release did not re-switch or broke trigger held/Ready.");
                    }

                    // 2c. Disconnect (PauseForSafety) and Pause/Resume (TogglePause) still require global neutral re-arm.
                    ResetAndArmBothHands();
                    SampleHand(rightField, false, false, true, false, false, Vector2.zero, true);
                    InvokePlayer(p, "PauseForSafety", "QA disconnect rearm");
                    Check("Case2c_DisconnectAndPauseRearm", !HandBool(rightField.GetValue(p), "Ready") &&
                        !HandBool(leftField.GetValue(p), "Ready"),
                        "PauseForSafety did not invalidate both hands.");
                    var dTrig = SampleHand(rightField, false, false, true, false, false, Vector2.zero, true);
                    Check("Case2c_DisconnectAndPauseRearm", !HandBool(dTrig, "Ready") && !HandBool(dTrig, "Trigger") && !HandBool(dTrig, "TriggerPressed"),
                        "Disconnect recovery re-armed while trigger was still held.");
                    var dStick = SampleHand(rightField, false, false, false, false, false, new Vector2(0.5f, 0f), true);
                    Check("Case2c_DisconnectAndPauseRearm", !HandBool(dStick, "Ready"),
                        "Disconnect recovery re-armed while stick was non-neutral.");
                    var dNeut = SampleHand(rightField, false, false, false, false, false, Vector2.zero, true);
                    Check("Case2c_DisconnectAndPauseRearm", HandBool(dNeut, "Ready"),
                        "Neutral valid sample did not re-arm hand after disconnect.");

                    // Resume from safety pause (Paused -> Playing) must invalidate and require neutral re-arm.
                    p.TogglePause();
                    Check("Case2c_DisconnectAndPauseRearm", p.Sim.Phase == GamePhase.Playing && !p.SafetyPaused &&
                        !HandBool(rightField.GetValue(p), "Ready") && !HandBool(leftField.GetValue(p), "Ready"),
                        "Resuming from pause did not require global neutral re-arm.");
                    var resTrig = SampleHand(rightField, false, false, true, false, false, Vector2.zero, true);
                    Check("Case2c_DisconnectAndPauseRearm", !HandBool(resTrig, "Ready") && !HandBool(resTrig, "Trigger"),
                        "Resume re-armed while trigger was held.");
                    var resNeut = SampleHand(rightField, false, false, false, false, false, Vector2.zero, true);
                    Check("Case2c_DisconnectAndPauseRearm", HandBool(resNeut, "Ready"),
                        "Neutral valid sample did not re-arm after resume.");

                    // Playing -> Paused via TogglePause must also invalidate and require neutral re-arm.
                    SampleHand(rightField, false, false, true, false, false, Vector2.zero, true);
                    p.TogglePause();
                    Check("Case2c_DisconnectAndPauseRearm", p.Sim.Phase == GamePhase.Paused &&
                        !HandBool(rightField.GetValue(p), "Ready") && !HandBool(leftField.GetValue(p), "Ready"),
                        "Entering pause did not require global neutral re-arm.");
                    var pPrim = SampleHand(rightField, true, false, false, false, false, Vector2.zero, true);
                    Check("Case2c_DisconnectAndPauseRearm", !HandBool(pPrim, "Ready") && !HandBool(pPrim, "PrimaryPressed"),
                        "Pause menu re-armed while primary button was held.");
                    var pNeut = SampleHand(rightField, false, false, false, false, false, Vector2.zero, true);
                    Check("Case2c_DisconnectAndPauseRearm", HandBool(pNeut, "Ready"),
                        "Neutral valid sample did not re-arm in pause menu.");
                    p.TogglePause();
                }
                catch (Exception ex)
                {
                    failures.Add("Case2_WeaponSwitchPreservesTriggerAndLatches exception: " + ex.Message);
                }

                if (failures.Count > 0)
                    throw new InvalidOperationException($"Sampled input isolation & weapon switch regression failed ({failures.Count} failures):\n- " + string.Join("\n- ", failures));
                Note("PASS 采样输入隔离与切枪回归：握把丢样不阻断其他按键/B/Y/扳机且左握把不误投，右摇杆与A/X切枪保持扳机held/Ready与闩锁，断连与暂停恢复仍需全局中性重臂。");
            }
            finally
            {
                if (p.ReticleVisible != savedReticleVisible) p.ToggleReticle();
                int guard = 0;
                while (p.ReticleScale > savedReticleScale + 0.001f && guard++ < 24) p.AdjustReticleSize(-1);
                while (p.ReticleScale < savedReticleScale - 0.001f && guard++ < 48) p.AdjustReticleSize(1);
                InvokePlayer(p, "InvalidateInputs");
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound19ControlsAndNotice(VRPlayerController p)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.NonPublic;
            var bodyField = typeof(ShanghaiVRHud).GetField("_body", flags);
            var statsField = typeof(ShanghaiVRHud).GetField("_stats", flags);
            var cheatPlatesField = typeof(ShanghaiVRHud).GetField("_cheatPlates", flags);
            var feedbackField = typeof(ShanghaiVRHud).GetField("_feedback", flags);
            var feedbackGroupField = typeof(ShanghaiVRHud).GetField("_feedbackGroup", flags);
            var toastField = typeof(ShanghaiVRHud).GetField("_toast", flags);
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            var noticeMethod = typeof(ShanghaiVRHud).GetMethod("Notice", flags);
            var dangerField = typeof(ShanghaiVRHud).GetField("Danger", staticFlags);
            Require(hud != null && bodyField != null && statsField != null && cheatPlatesField != null &&
                feedbackField != null && feedbackGroupField != null && toastField != null &&
                appFocusedField != null && appPausedField != null && onFocus != null && onPause != null &&
                noticeMethod != null && dangerField != null,
                "Round 19 PlayMode reflection hooks are missing.");

            var body = bodyField.GetValue(hud) as Text;
            var stats = statsField.GetValue(hud) as Text;
            var cheatPlates = cheatPlatesField.GetValue(hud) as Image[];
            var feedback = feedbackField.GetValue(hud) as Canvas;
            var feedbackGroup = feedbackGroupField.GetValue(hud) as CanvasGroup;
            var toast = toastField.GetValue(hud) as Text;
            Color dangerColor = (Color)dangerField.GetValue(null);
            Require(body != null && stats != null && cheatPlates != null && cheatPlates.Length > 0 &&
                feedback != null && feedbackGroup != null && toast != null,
                "Round 19 PlayMode HUD references are missing.");

            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            float savedScale = Time.timeScale;
            try
            {
                Time.timeScale = 1f;
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });

                // 1. Controls page layout, alignment, line spacing, zero-wrap, and non-contamination on switch.
                p.QuitGame();
                p.OpenMenuPage(MenuPage.Controls);
                yield return null;
                CheckHud(hud, GamePhase.Ready);
                Require(body.alignment == TextAnchor.MiddleLeft && Mathf.Approximately(body.lineSpacing, 1.22f) &&
                    body.fontSize == 24,
                    $"Controls body typography mismatch: align={body.alignment} spacing={body.lineSpacing} font={body.fontSize}.");
                Require(body.rectTransform.sizeDelta == new Vector2(840f, 316f) &&
                    body.rectTransform.anchoredPosition == new Vector2(0f, 86f) &&
                    Mathf.Approximately(cheatPlates[0].rectTransform.anchoredPosition.y, -118f),
                    $"Controls layout rect mismatch: size={body.rectTransform.sizeDelta} pos={body.rectTransform.anchoredPosition} backY={cheatPlates[0].rectTransform.anchoredPosition.y}.");
                const string expectedControlsStats = "菜单按住摇杆可切旧版相机 · 战斗按下右摇杆开关准心\n战术：左手靠护木稳枪 · 爆头回弹+1 · 打断警告+50分 · 压制军官";
                Require(stats.text == expectedControlsStats,
                    $"Controls stats mismatch: '{stats.text}'.");
                var statsGen = new TextGenerator();
                var statsSettings = stats.GetGenerationSettings(stats.rectTransform.rect.size);
                var statsLines = stats.text.Split('\n');
                Require(statsLines.Length == 2, $"Controls stats expected 2 lines, got {statsLines.Length}.");
                for (int i = 0; i < statsLines.Length; i++)
                {
                    float sw = statsGen.GetPreferredWidth(statsLines[i], statsSettings);
                    Require(sw <= 856f, $"Controls stats line {i + 1} wrapped: width={sw} > 856 ({statsLines[i]}).");
                }
                Require(stats.preferredHeight <= 64.5f,
                    $"Controls stats preferredHeight overflow: {stats.preferredHeight} > 64.5.");
                var lines = body.text.Split('\n');
                Require(lines.Length == 6, $"Controls expected 6 lines, got {lines.Length}.");
                var gen = new TextGenerator();
                var genSettings = body.GetGenerationSettings(body.rectTransform.rect.size);
                for (int i = 0; i < lines.Length; i++)
                {
                    float w = gen.GetPreferredWidth(lines[i], genSettings);
                    Require(w <= 840f, $"Controls line {i + 1} wrapped: width={w} > 840 ({lines[i]}).");
                }
                Require(body.preferredHeight <= 316.5f,
                    $"Controls preferredHeight overflow: {body.preferredHeight} > 316.5.");

                p.OpenMenuPage(MenuPage.Missions);
                yield return null;
                Require(body.alignment == TextAnchor.MiddleCenter && Mathf.Approximately(body.lineSpacing, 1f),
                    $"Missions leaked Controls alignment/spacing: align={body.alignment} spacing={body.lineSpacing}.");
                p.OpenMenuPage(MenuPage.ConfirmNewCampaign);
                yield return null;
                Require(body.alignment == TextAnchor.MiddleCenter && Mathf.Approximately(body.lineSpacing, 1f),
                    $"ConfirmNewCampaign leaked Controls alignment/spacing: align={body.alignment} spacing={body.lineSpacing}.");

                // 2. Notice priority, duration, tail fade-out (0.22s), expiry, and non-resurrection.
                p.StartNewCampaign();
                while (p.RouteEncounter.Transitioning) yield return null;
                hud.RefreshNow();

                // Priority check: priority 1 (1.1s) cannot preempt active priority 3 (2.0s).
                noticeMethod.Invoke(hud, new object[] { "高优先级警告", 3, null });
                yield return null;
                Require(feedback.gameObject.activeSelf && Mathf.Approximately(feedbackGroup.alpha, 1f) &&
                    toast.text == "高优先级警告" && Mathf.Abs(toast.color.r - dangerColor.r) < 0.01f,
                    $"High-priority Notice failed immediate readability: active={feedback.gameObject.activeSelf} alpha={feedbackGroup.alpha} text={toast.text}.");
                noticeMethod.Invoke(hud, new object[] { "低优先级提示", 1, null });
                yield return null;
                Require(toast.text == "高优先级警告", "Lower-priority Notice preempted active higher-priority Notice.");

                // Wait for priority 3 (2.0s) to enter tail fade-out (remaining < 0.22s) and expire.
                float deadline = Time.realtimeSinceStartup + 2.5f;
                bool sawFade = false;
                while (feedback.gameObject.activeSelf && Time.realtimeSinceStartup < deadline)
                {
                    if (feedbackGroup.alpha > 0.01f && feedbackGroup.alpha < 0.99f)
                    {
                        float aBefore = feedbackGroup.alpha;
                        hud.RefreshNow();
                        Require(feedbackGroup.alpha <= aBefore + 0.001f,
                            $"RefreshNow reset Notice fade alpha: {aBefore} -> {feedbackGroup.alpha}.");
                        sawFade = true;
                    }
                    yield return null;
                }
                Require(sawFade && !feedback.gameObject.activeSelf && feedbackGroup.alpha == 0f,
                    $"Notice tail fade/expiry failed: sawFade={sawFade} active={feedback.gameObject.activeSelf} alpha={feedbackGroup.alpha}.");

                // Priority 1 duration (~1.1s) also fades out and clears.
                noticeMethod.Invoke(hud, new object[] { "短提示", 1, null });
                yield return null;
                Require(feedback.gameObject.activeSelf && Mathf.Approximately(feedbackGroup.alpha, 1f) && toast.text == "短提示",
                    "Low-priority Notice did not appear at alpha 1.");
                deadline = Time.realtimeSinceStartup + 1.6f;
                bool sawShortFade = false;
                while (feedback.gameObject.activeSelf && Time.realtimeSinceStartup < deadline)
                {
                    if (feedbackGroup.alpha > 0.01f && feedbackGroup.alpha < 0.99f) sawShortFade = true;
                    yield return null;
                }
                Require(sawShortFade && !feedback.gameObject.activeSelf && feedbackGroup.alpha == 0f,
                    $"Short Notice (1.1s) fade/expiry failed: sawFade={sawShortFade} active={feedback.gameObject.activeSelf} alpha={feedbackGroup.alpha}.");

                // Lifecycle non-resurrection: focus loss, app pause, hud.enabled=false, PauseForSafety.
                void TriggerAndVerifyCleared(string tag, Action hideAction, Action restoreAction)
                {
                    noticeMethod.Invoke(hud, new object[] { "旧提示-" + tag, 3, null });
                    Require(feedback.gameObject.activeSelf && Mathf.Approximately(feedbackGroup.alpha, 1f),
                        $"{tag}: Notice did not arm before lifecycle hide.");
                    hideAction();
                    Require(!feedback.gameObject.activeSelf && feedbackGroup.alpha == 0f,
                        $"{tag}: Notice stayed active or non-zero alpha on hide.");
                    restoreAction();
                    Require(!feedback.gameObject.activeSelf && feedbackGroup.alpha == 0f && string.IsNullOrEmpty(toast.text),
                        $"{tag}: old Notice resurrected on restore.");
                }

                TriggerAndVerifyCleared("OnApplicationFocus",
                    () => { onFocus.Invoke(hud, new object[] { false }); hud.RefreshNow(); },
                    () => { onFocus.Invoke(hud, new object[] { true }); hud.RefreshNow(); });
                TriggerAndVerifyCleared("OnApplicationPause",
                    () => { onPause.Invoke(hud, new object[] { true }); hud.RefreshNow(); },
                    () => { onPause.Invoke(hud, new object[] { false }); hud.RefreshNow(); });
                TriggerAndVerifyCleared("HudDisable",
                    () => { hud.enabled = false; },
                    () => { hud.enabled = true; hud.RefreshNow(); });
                TriggerAndVerifyCleared("SafetyPause",
                    () => { InvokePlayer(p, "PauseForSafety", "QA Notice safety"); hud.RefreshNow(); },
                    () => { p.TogglePause(); hud.RefreshNow(); });

                Note("PASS Round19回归：Controls 六行左对齐/1.22行距/返回y-118/零换行/切页不污染、Notice 优先级/1.1s与2.0s时长/末0.22s淡出/生命周期不重现。");
            }
            finally
            {
                Time.timeScale = savedScale;
                if (hud != null)
                {
                    hud.enabled = true;
                    onFocus.Invoke(hud, new object[] { savedFocused });
                    onPause.Invoke(hud, new object[] { savedPaused });
                }
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound20RifleScope(VRPlayerController p)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var handType = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            var sampleValues = handType?.GetMethod("SampleValues");
            var rightField = typeof(VRPlayerController).GetField("_rightInput", flags);
            var visualsField = typeof(VRPlayerController).GetField("_weaponVisuals", flags);
            var recoilKickField = typeof(VRPlayerController).GetField("_recoilKick", flags);
            var recoilPitchField = typeof(VRPlayerController).GetField("_recoilPitch", flags);
            var recoilRollField = typeof(VRPlayerController).GetField("_recoilRoll", flags);
            var reloadTiltField = typeof(VRPlayerController).GetField("_reloadTilt", flags);
            var reloadDipField = typeof(VRPlayerController).GetField("_reloadDip", flags);
            var updateAds = typeof(VRPlayerController).GetMethod("UpdateRifleAdsInput", flags);
            var scopeCameraField = typeof(ShanghaiWeaponVisuals).GetField("_scopeCamera", flags);
            var scopeOcularField = typeof(ShanghaiWeaponVisuals).GetField("_scopeOcular", flags);
            var scopeRtField = typeof(ShanghaiWeaponVisuals).GetField("_scopeRT", flags);
            Require(handType != null && sampleValues != null && rightField != null && visualsField != null &&
                recoilKickField != null && recoilPitchField != null && recoilRollField != null &&
                reloadTiltField != null && reloadDipField != null && updateAds != null &&
                scopeCameraField != null && scopeOcularField != null && scopeRtField != null,
                "Round 20 rifle scope regression reflection hooks are missing.");

            var drivers = Object.FindObjectsOfType<TrackedPoseDriver>();
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++) savedDriverEnabled[i] = drivers[i].enabled;
            Vector3 savedHeadLocalPos = p.HeadCamera.localPosition;
            Quaternion savedHeadLocalRot = p.HeadCamera.localRotation;
            Vector3 savedRightLocalPos = p.RightController.localPosition;
            Quaternion savedRightLocalRot = p.RightController.localRotation;
            Vector3 savedLeftLocalPos = p.LeftController.localPosition;
            Quaternion savedLeftLocalRot = p.LeftController.localRotation;
            LayerMask savedObstacleMask = p.ObstacleMask;
            GameObject target = null;
            GameObject tempRoot = null;
            ShanghaiWeaponVisuals tempVisuals = null;

            bool HandBool(object h, string name) => (bool)handType.GetField(name).GetValue(h);
            object SampleRight(bool primary, bool secondary, bool trigger, bool grip, bool stickClick, Vector2 stick, bool gripValid)
            {
                object h = rightField.GetValue(p);
                handType.GetField("Tracked").SetValue(h, true);
                sampleValues.Invoke(h, new object[] { primary, secondary, trigger, grip, stickClick, stick, gripValid });
                rightField.SetValue(p, h);
                return h;
            }
            void StepAdsInput()
            {
                updateAds.Invoke(p, new object[] { default(UnityEngine.XR.InputDevice) });
            }

            try
            {
                p.StartNewCampaign();
                float waitDeadline = Time.realtimeSinceStartup + 5f;
                while (p.RouteEncounter.Transitioning && Time.realtimeSinceStartup < waitDeadline) yield return null;
                Require(!p.RouteEncounter.Transitioning, "Round 20 rifle scope fixture stalled during route transition.");

                for (int i = 0; i < drivers.Length; i++) drivers[i].enabled = false;
                p.HeadCamera.localPosition = new Vector3(0f, 1.65f, 0f);
                p.HeadCamera.localRotation = Quaternion.identity;

                p.Sim.CheatUnlockAllWeapons();
                Require(p.Sim.Equip(EquipmentType.Rifle), "Could not equip Kar98k rifle for Round 20 scope check.");
                InvokePlayer(p, "SyncEquipmentVisuals");
                var visuals = visualsField.GetValue(p) as ShanghaiWeaponVisuals;
                var scopeCam = visuals != null ? scopeCameraField.GetValue(visuals) as Camera : null;
                var scopeOcular = visuals != null ? scopeOcularField.GetValue(visuals) as Transform : null;
                Require(visuals != null && scopeCam != null && scopeOcular != null,
                    "Kar98k scope camera or ocular anchor is missing.");

                void OpenAdsByGrip(string context)
                {
                    InvokePlayer(p, "InvalidateInputs");
                    SampleRight(false, false, false, false, false, Vector2.zero, true);
                    StepAdsInput();
                    SampleRight(false, false, false, true, false, Vector2.zero, true);
                    StepAdsInput();
                    Require(p.RifleAdsActive && scopeCam.enabled,
                        $"{context}: valid grip press did not open 98K ADS and enable _scopeCamera.");
                }

                // 1. Real HandInput.SampleValues toggle: neutral -> press opens -> held no re-toggle -> neutral -> press closes.
                InvokePlayer(p, "InvalidateInputs");
                SampleRight(false, false, false, false, false, Vector2.zero, true);
                StepAdsInput();
                Require(!p.RifleAdsActive && !scopeCam.enabled, "Neutral right grip unexpectedly opened ADS.");

                SampleRight(false, false, false, true, false, Vector2.zero, true);
                StepAdsInput();
                Require(p.RifleAdsActive && scopeCam.enabled, "Right grip press did not open ADS or enable _scopeCamera.");

                for (int hold = 0; hold < 4; hold++)
                {
                    SampleRight(false, false, false, true, false, Vector2.zero, true);
                    StepAdsInput();
                    Require(p.RifleAdsActive && scopeCam.enabled, "Held right grip unexpectedly re-toggled ADS off.");
                }

                SampleRight(false, false, false, false, false, Vector2.zero, true);
                StepAdsInput();
                Require(p.RifleAdsActive && scopeCam.enabled, "Releasing right grip to neutral unexpectedly closed toggle ADS.");

                SampleRight(false, false, false, true, false, Vector2.zero, true);
                StepAdsInput();
                Require(!p.RifleAdsActive && !scopeCam.enabled, "Second right grip press did not close ADS and disable _scopeCamera.");

                // 2. Grip sample loss closes ADS immediately; recovering gripValid while still held does not re-open;
                // only valid neutral + fresh press re-opens; trigger & primary on same hand stay functional.
                OpenAdsByGrip("GripLossSetup");
                var lostHand = SampleRight(true, false, true, false, false, Vector2.zero, false);
                StepAdsInput();
                Require(!p.RifleAdsActive && !scopeCam.enabled,
                    "Grip sample loss (gripValid=false) did not immediately close ADS and disable _scopeCamera.");
                Require(HandBool(lostHand, "Ready") && HandBool(lostHand, "Trigger") &&
                    HandBool(lostHand, "TriggerPressed") && HandBool(lostHand, "PrimaryPressed"),
                    "Right grip sample loss disabled trigger or primary button sampling on the same hand.");

                SampleRight(false, false, false, true, false, Vector2.zero, true);
                StepAdsInput();
                Require(!p.RifleAdsActive && !scopeCam.enabled,
                    "Recovering gripValid=true while grip remained held re-opened ADS.");

                SampleRight(false, false, false, false, false, Vector2.zero, true);
                StepAdsInput();
                Require(!p.RifleAdsActive && !scopeCam.enabled,
                    "Valid neutral grip sample after loss unexpectedly opened ADS.");

                SampleRight(false, false, false, true, false, Vector2.zero, true);
                StepAdsInput();
                Require(p.RifleAdsActive && scopeCam.enabled,
                    "Fresh grip press after valid neutral sample did not re-open ADS.");

                SampleRight(false, false, false, false, false, Vector2.zero, true);
                StepAdsInput();
                SampleRight(false, false, false, true, false, Vector2.zero, true);
                StepAdsInput();
                Require(!p.RifleAdsActive && !scopeCam.enabled, "Failed to close ADS before proximity check.");

                // 3. After closing ADS, bringing head near ocular and left hand near foregrip must NOT auto-open ADS.
                p.HeadCamera.position = scopeOcular.position + Vector3.forward * 0.04f;
                if (p.ActiveWeaponTransform != null && p.LeftController != null)
                    p.LeftController.position = p.ActiveWeaponTransform.position + p.ActiveWeaponTransform.forward * 0.22f;
                InvokePlayer(p, "UpdateHandheldPose");
                Require(!p.RifleAdsActive && !scopeCam.enabled,
                    "Head-near-ocular + two-hand braced pose auto-opened ADS without grip press.");
                p.HeadCamera.localPosition = new Vector3(0f, 1.65f, 0f);
                p.HeadCamera.localRotation = Quaternion.identity;

                // 4. Aim alignment under non-zero controller tilt and visual kick; ResolveShot/FireFromPose hit center target;
                // main XR HeadCamera FOV, stereoTargetEye, and TrackedPoseDriver states remain untouched.
                var headCam = p.HeadCamera.GetComponent<Camera>();
                Require(headCam != null, "Main HeadCamera component is missing.");
                float headFovBefore = headCam.fieldOfView;
                StereoTargetEyeMask headEyeBefore = headCam.stereoTargetEye;
                var driverStatesBefore = drivers.Select(d => d.enabled).ToArray();

                target = GameObject.CreatePrimitive(PrimitiveType.Cube);
                target.name = "QA_Round20ScopeTarget";
                target.layer = 30;
                target.transform.position = p.HeadCamera.position + new Vector3(1.8f, 0.45f, -18f);
                target.transform.localScale = new Vector3(2.4f, 2.4f, 0.25f);
                p.ObstacleMask = 1 << 30;
                Physics.SyncTransforms();

                Pose tiltedAim = AimPoseForPoint(p, target.transform.position);
                recoilKickField.SetValue(p, 0.025f);
                recoilPitchField.SetValue(p, -6.5f);
                recoilRollField.SetValue(p, 3.2f);
                reloadTiltField.SetValue(p, 14f);
                reloadDipField.SetValue(p, 0.02f);

                InvokePlayer(p, "UpdateAimPreview", tiltedAim);
                InvokePlayer(p, "ApplyAimPose", tiltedAim, true);
                OpenAdsByGrip("AlignmentCheck");

                Require(Mathf.Approximately(scopeCam.fieldOfView, 6.5f),
                    $"98K scope camera FOV mismatch: expected 6.5, got {scopeCam.fieldOfView}.");
                Vector3 vp = scopeCam.WorldToViewportPoint(p.AimPoint);
                Require(vp.z > 0f && Mathf.Abs(vp.x - 0.5f) < 0.01f && Mathf.Abs(vp.y - 0.5f) < 0.01f,
                    $"Real AimPoint did not project to scope camera center under tilt+kick: viewport={vp}.");

                object shot = InvokePlayer(p, "ResolveShot", tiltedAim);
                var hit = ShotValue<RaycastHit>(shot, "Hit");
                Require(!p.AimBlocked && ShotValue<bool>(shot, "HasHit") && hit.collider.gameObject == target &&
                    Vector3.Distance(hit.point, p.AimPoint) < 0.001f,
                    "ResolveShot with same pose did not hit the scope-centered target.");

                int ammoBefore = p.Sim.Ammo, shotsBefore = p.Sim.Shots;
                InvokePlayer(p, "FireFromPose", tiltedAim);
                Require(p.Sim.Ammo == ammoBefore - 1 && p.Sim.Shots == shotsBefore + 1,
                    "FireFromPose with scope-aligned pose did not fire one round.");
                Require(Mathf.Approximately(headCam.fieldOfView, headFovBefore) &&
                    headCam.stereoTargetEye == headEyeBefore &&
                    drivers.Select((d, idx) => d.enabled == driverStatesBefore[idx]).All(ok => ok),
                    "98K ADS mutated main XR HeadCamera FOV, stereoTargetEye, or TrackedPoseDriver.");

                InvokePlayer(p, "ResetWeaponFeel");
                p.ObstacleMask = savedObstacleMask;
                Object.Destroy(target);
                target = null;

                // 5. All lifecycle/pause/safety/weapon-switch/disable exit paths disable _scopeCamera on the same frame
                // and restoring does not auto-reopen ADS.
                OpenAdsByGrip("ExitTogglePause");
                p.TogglePause();
                Require(!p.RifleAdsActive && !scopeCam.enabled, "TogglePause did not disable 98K ADS/_scopeCamera on the same frame.");
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Playing && !p.RifleAdsActive && !scopeCam.enabled,
                    "Resuming from TogglePause auto-reopened 98K ADS.");

                OpenAdsByGrip("ExitFocusLoss");
                InvokePlayer(p, "OnApplicationFocus", false);
                Require(!p.RifleAdsActive && !scopeCam.enabled, "OnApplicationFocus(false) did not disable 98K ADS/_scopeCamera immediately.");
                InvokePlayer(p, "OnApplicationFocus", true);
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Playing && !p.RifleAdsActive && !scopeCam.enabled,
                    "Restoring focus/pause auto-reopened 98K ADS.");

                OpenAdsByGrip("ExitSafetyPause");
                InvokePlayer(p, "PauseForSafety", "QA Round20 scope safety");
                Require(!p.RifleAdsActive && !scopeCam.enabled, "PauseForSafety did not disable 98K ADS/_scopeCamera immediately.");
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Playing && !p.RifleAdsActive && !scopeCam.enabled,
                    "Resuming from PauseForSafety auto-reopened 98K ADS.");

                OpenAdsByGrip("ExitWeaponSwitch");
                SampleRight(true, false, false, false, false, Vector2.zero, true);
                InvokePlayer(p, "DispatchPrimaryInput");
                Require(p.Sim.Equipment != EquipmentType.Rifle && !p.RifleAdsActive && !scopeCam.enabled,
                    "Weapon switch away from Rifle did not immediately close ADS and disable _scopeCamera.");
                Require(p.Sim.Equip(EquipmentType.Rifle), "Could not re-equip Rifle after weapon-switch exit check.");
                InvokePlayer(p, "SyncEquipmentVisuals");
                Require(!p.RifleAdsActive && !scopeCam.enabled,
                    "Re-equipping Rifle auto-reopened 98K ADS.");

                OpenAdsByGrip("ExitControllerDisable");
                p.enabled = false;
                Require(!p.RifleAdsActive && !scopeCam.enabled, "Disabling VRPlayerController did not immediately disable _scopeCamera.");
                p.enabled = true;
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Playing && !p.RifleAdsActive && !scopeCam.enabled,
                    "Re-enabling VRPlayerController auto-reopened 98K ADS.");

                // 6. Isolated temporary ShanghaiWeaponVisuals.Dispose() disables camera, detaches targetTexture, releases RT.
                tempRoot = new GameObject("QA_Round20TempScopeVisuals");
                tempVisuals = new ShanghaiWeaponVisuals(tempRoot.transform, null, null, null, null, null, p.WeaponsKit);
                tempVisuals.SetEquipment(EquipmentType.Rifle, true);
                tempVisuals.SetScopeActive(true, true);
                var tempCam = scopeCameraField.GetValue(tempVisuals) as Camera;
                var tempRt = scopeRtField.GetValue(tempVisuals) as RenderTexture;
                Require(tempCam != null && tempRt != null && tempCam.enabled && tempCam.targetTexture == tempRt && tempRt.IsCreated(),
                    "Temporary ShanghaiWeaponVisuals did not create and activate isolated 98K scope camera/RT.");
                tempVisuals.Dispose();
                tempVisuals = null;
                Require(!tempCam.enabled && tempCam.targetTexture == null && !tempRt.IsCreated(),
                    "ShanghaiWeaponVisuals.Dispose() did not disable _scopeCamera, clear targetTexture, or release _scopeRT.");

                Note("PASS Round20 98K瞄准镜回归：真实SampleValues握把开关/丢样防重开与同手按键隔离、贴脸不自动开镜、倾斜+后坐视觉偏移下准心与实射对齐且主XR相机不变、暂停/失焦/安全暂停/切枪/禁用同帧停渲染且恢复不自开、独立实例Dispose释放RT（测试采样上下文，不代表OpenXR真机硬件验证）。");
            }
            finally
            {
                if (tempVisuals != null) tempVisuals.Dispose();
                if (tempRoot != null) Object.Destroy(tempRoot);
                if (target != null) Object.Destroy(target);
                p.ObstacleMask = savedObstacleMask;
                if (!p.enabled) p.enabled = true;
                InvokePlayer(p, "OnApplicationFocus", true);
                InvokePlayer(p, "ResetWeaponFeel");
                InvokePlayer(p, "InvalidateInputs");
                p.HeadCamera.localPosition = savedHeadLocalPos;
                p.HeadCamera.localRotation = savedHeadLocalRot;
                p.RightController.localPosition = savedRightLocalPos;
                p.RightController.localRotation = savedRightLocalRot;
                p.LeftController.localPosition = savedLeftLocalPos;
                p.LeftController.localRotation = savedLeftLocalRot;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static readonly HashSet<string> Round20ExcludedBodyNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "WeaponMount", "ThreatCue", "Enemy_Katana", "Enemy_Arisaka", "KatanaAssembly",
            "WakizashiAssembly", "DuelPistol", "OpticalScope", "ScopeMountFront", "ScopeMountRear",
            "ScopeLens", "BurningEngine"
        };

        private static bool IsExcludedBodyRenderer(Transform t, Transform root)
        {
            for (Transform cur = t; cur != null && cur != root; cur = cur.parent)
                if (Round20ExcludedBodyNames.Contains(cur.name) || cur.GetComponent<EnemyHitProxy>() != null)
                    return true;
            return false;
        }

        internal static bool MeasureEnemyBodyLowestY(EnemyController enemy, out float lowestY, out string meshSummary)
        {
            lowestY = float.PositiveInfinity;
            meshSummary = "";
            if (enemy == null) return false;
            var entries = new List<string>();
            foreach (var r in enemy.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || IsExcludedBodyRenderer(r.transform, enemy.transform))
                    continue;
                float meshMin = float.PositiveInfinity;
                if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null) continue;
                    var baked = new Mesh();
                    try
                    {
                        smr.BakeMesh(baked, false);
                        Vector3[] verts = baked.vertices;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            float y = smr.transform.TransformPoint(verts[i]).y;
                            if (y < meshMin) meshMin = y;
                        }
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(baked);
                    }
                }
                else if (r is MeshRenderer)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    Vector3[] verts = mf.sharedMesh.vertices;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        float y = mf.transform.TransformPoint(verts[i]).y;
                        if (y < meshMin) meshMin = y;
                    }
                }
                if (meshMin < float.PositiveInfinity)
                {
                    if (meshMin < lowestY) lowestY = meshMin;
                    entries.Add($"{r.name}={meshMin:F4}");
                }
            }
            meshSummary = string.Join(", ", entries);
            return entries.Count > 0;
        }

        internal static bool FindPhysicalGroundY(EnemyController enemy, out float groundY, out string hitName)
        {
            groundY = float.NegativeInfinity;
            hitName = "";
            if (enemy == null) return false;
            Vector3 origin = new Vector3(enemy.transform.position.x, enemy.transform.position.y + 1.2f, enemy.transform.position.z);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.transform.IsChildOf(enemy.transform) ||
                    col.GetComponentInParent<EnemyController>() != null ||
                    col.GetComponentInParent<EnemyHitProxy>() != null)
                    continue;
                if (hits[i].point.y > enemy.transform.position.y + 0.5f) continue;
                if (!found || hits[i].point.y > groundY)
                {
                    groundY = hits[i].point.y;
                    hitName = col.gameObject.name;
                    found = true;
                }
            }
            return found;
        }

        private static IEnumerable CheckRound20BootAndBladeGeometry(VRPlayerController p)
        {
            float savedTimeScale = Time.timeScale;
            var drivers = UnityEngine.Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            var enemiesField = typeof(VRPlayerController).GetField("_enemyControllers", BindingFlags.Instance | BindingFlags.NonPublic);
            var beforeAnim = typeof(EnemyController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            var afterAnim = typeof(EnemyController).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            var baseClipField = typeof(EnemyController).GetField("_baseClip", BindingFlags.Instance | BindingFlags.NonPublic);
            var oneShotClipField = typeof(EnemyController).GetField("_oneShotClip", BindingFlags.Instance | BindingFlags.NonPublic);
            var visualsField = typeof(EnemyController).GetField("_visuals", BindingFlags.Instance | BindingFlags.NonPublic);
            var legacyAnimField = typeof(EnemyController).GetField("_legacyAnim", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(enemiesField != null && beforeAnim != null && afterAnim != null &&
                baseClipField != null && oneShotClipField != null && visualsField != null && legacyAnimField != null,
                "Round20 boot/blade reflection handles missing.");

            void StepPose(EnemyController ec, float dt, bool paused)
            {
                beforeAnim.Invoke(ec, null);
                ec.Sync(dt, paused);
                afterAnim.Invoke(ec, null);
            }

            EnemyController EnsurePoseFixtureActor(EnemyState state, string label)
            {
                Require(state != null, $"Round20 pose fixture state '{label}' not found.");
                if (!state.Active) state.Active = true;
                var curMap = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                EnemyController ec = null;
                if (curMap == null || !curMap.TryGetValue(state.Id, out ec) || ec == null)
                {
                    InvokePlayer(p, "CreateEnemyActor", state.Id);
                    curMap = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                    if (curMap != null) curMap.TryGetValue(state.Id, out ec);
                }
                Require(ec != null, $"Round20 pose fixture '{label}' actor failed to create for id='{state.Id}'.");
                if (!ec.gameObject.activeSelf) ec.gameObject.SetActive(true);
                StepPose(ec, 0.05f, false);
                Require(ec.State.IsPresent && ec.gameObject.activeInHierarchy,
                    $"Round20 pose fixture '{label}' is not active/visible (IsPresent={ec.State.IsPresent}, activeInHierarchy={ec.gameObject.activeInHierarchy}).");
                return ec;
            }

            float GetLifePhase(EnemyController ec)
            {
                object vis = visualsField.GetValue(ec);
                Require(vis != null, "Round20 enemy visuals missing for _lifePhase.");
                var f = vis.GetType().GetField("_lifePhase", BindingFlags.Instance | BindingFlags.NonPublic);
                Require(f != null, "Round20 ShanghaiEnemyVisuals._lifePhase field missing.");
                return (float)f.GetValue(vis);
            }

            void SetLifePhase(EnemyController ec, float phase)
            {
                object vis = visualsField.GetValue(ec);
                Require(vis != null, "Round20 enemy visuals missing for _lifePhase restore.");
                var f = vis.GetType().GetField("_lifePhase", BindingFlags.Instance | BindingFlags.NonPublic);
                Require(f != null, "Round20 ShanghaiEnemyVisuals._lifePhase field missing.");
                f.SetValue(vis, phase);
            }

            float CaptureAnimTime(EnemyController ec, out string clipName)
            {
                clipName = (string)baseClipField.GetValue(ec) ?? "";
                var anim = legacyAnimField.GetValue(ec) as Animation;
                if (anim != null && clipName.Length > 0 && anim[clipName] != null)
                    return anim[clipName].time;
                return -1f;
            }

            void RestoreAnimTime(EnemyController ec, string clipName, float animTime)
            {
                var anim = legacyAnimField.GetValue(ec) as Animation;
                if (anim != null && animTime >= 0f && !string.IsNullOrEmpty(clipName) && anim[clipName] != null)
                {
                    anim[clipName].time = animTime;
                    anim.Sample();
                }
            }

            try
            {
                Time.timeScale = 1f;

                // 1. Ground Rifleman pose fixture (stage 0 beat 0 real instance):
                // standing -> crouching -> 6x dt=0 stability cycles -> standing recovery at identical animation/_lifePhase
                SelectFixtureMission(p, 0);
                foreach (var step in DisplayStation(p, 0)) yield return step;
                var rifleState = p.Sim.Enemies
                    .Where(e => e != null && !e.Dead &&
                        e.Wave == p.Sim.RouteIndex && e.Role == EnemyRole.Rifleman)
                    .OrderByDescending(e => e.IsPresent)
                    .FirstOrDefault();
                var rifleman = EnsurePoseFixtureActor(rifleState, "stage0-beat0 Rifleman");
                var rifleHead = rifleman.GetComponentsInChildren<EnemyHitProxy>().Single(h => h.IsHeadshot);
                Vector3 groundPos = new Vector3(1.6f, 0f, p.Sim.CurrentStage.RigZ - 6f);
                rifleman.State.Pos = groundPos;
                rifleman.State.Destination = groundPos;
                rifleman.State.Moving = false;
                rifleman.State.Crouched = false;
                StepPose(rifleman, 0.25f, false);
                StepPose(rifleman, 0.25f, false);
                float gStandLifePhase = GetLifePhase(rifleman);
                float gStandAnimTime = CaptureAnimTime(rifleman, out string gStandClip);

                Require(FindPhysicalGroundY(rifleman, out float groundY, out string groundHit),
                    "Round20 ground Rifleman has no physical ground collider beneath feet.");
                Require(MeasureEnemyBodyLowestY(rifleman, out float gStandBefore, out string gStandSummary),
                    "Round20 failed to measure ground Rifleman standing body mesh.");
                Note($"Round20 boot ground stand (pose fixture): mesh=[{gStandSummary}], lowestY={gStandBefore:F4}, groundY={groundY:F4} ({groundHit}), delta={gStandBefore - groundY:F4}");
                Require(gStandBefore >= groundY - 0.01f && gStandBefore <= groundY + 0.06f,
                    $"Ground Rifleman standing boot Y={gStandBefore:F4} out of range for groundY={groundY:F4} (delta={gStandBefore - groundY:F4}).");

                Vector3 standHeadPos = rifleHead.transform.position;
                object standShot = InvokePlayer(p, "ResolveShot", AimPoseForPoint(p, standHeadPos));
                Require(ShotValue<bool>(standShot, "HasHit") && ShotValue<RaycastHit>(standShot, "Hit").collider.gameObject == rifleHead.gameObject,
                    "Round20 ground Rifleman standing head was not hittable.");

                rifleman.State.Crouched = true;
                StepPose(rifleman, 0.25f, false);
                StepPose(rifleman, 0.25f, false);
                Require(MeasureEnemyBodyLowestY(rifleman, out float gCrouchY, out string gCrouchSummary),
                    "Round20 failed to measure ground Rifleman crouching body mesh.");
                Note($"Round20 boot ground crouch (pose fixture): mesh=[{gCrouchSummary}], lowestY={gCrouchY:F4}, groundY={groundY:F4}, delta={gCrouchY - groundY:F4}");
                Require(gCrouchY >= groundY - 0.01f && gCrouchY <= groundY + 0.06f,
                    $"Ground Rifleman crouching boot Y={gCrouchY:F4} out of range for groundY={groundY:F4} (delta={gCrouchY - groundY:F4}).");

                Vector3 crouchHeadPos = rifleHead.transform.position;
                object crouchShot = InvokePlayer(p, "ResolveShot", AimPoseForPoint(p, crouchHeadPos));
                Require(ShotValue<bool>(crouchShot, "HasHit") && ShotValue<RaycastHit>(crouchShot, "Hit").collider.gameObject == rifleHead.gameObject,
                    "Round20 ground Rifleman crouched head was not hittable.");
                object staleStandShot = InvokePlayer(p, "ResolveShot", AimPoseForPoint(p, standHeadPos));
                Require(!ShotValue<bool>(staleStandShot, "HasHit") || ShotValue<RaycastHit>(staleStandShot, "Hit").collider.gameObject != rifleHead.gameObject,
                    "Round20 ground Rifleman crouched head remained hittable at standing height.");

                // 6x repeated/nested pose queries at dt=0 (same _lifePhase / animation instant, no breathing drift false positive)
                for (int i = 0; i < 6; i++)
                {
                    StepPose(rifleman, 0f, false);
                    rifleman.BeginPhysicsPose();
                    rifleman.BeginPhysicsPose();
                    rifleman.EndPhysicsPose();
                    rifleman.EndPhysicsPose();
                    Require(MeasureEnemyBodyLowestY(rifleman, out float iterY, out _),
                        "Round20 failed to measure ground Rifleman during 6x stability cycle.");
                    Require(Mathf.Abs(iterY - gCrouchY) < 0.005f,
                        $"Ground Rifleman crouch boot drifted on dt=0 cycle {i}: {iterY:F4} vs {gCrouchY:F4}.");
                    Require(Vector3.Distance(rifleHead.transform.position, crouchHeadPos) < 0.002f,
                        $"Ground Rifleman crouch head drifted on dt=0 cycle {i}.");
                }

                rifleman.State.Crouched = false;
                for (int i = 0; i < 4; i++) StepPose(rifleman, 0.25f, false);
                SetLifePhase(rifleman, gStandLifePhase);
                RestoreAnimTime(rifleman, gStandClip, gStandAnimTime);
                StepPose(rifleman, 0f, false);
                Require(MeasureEnemyBodyLowestY(rifleman, out float gStandAfter, out string gStandAfterSummary),
                    "Round20 failed to measure ground Rifleman recovered standing body mesh.");
                Note($"Round20 boot ground stand-recover (same phase): mesh=[{gStandAfterSummary}], lowestY={gStandAfter:F4}, drift={gStandAfter - gStandBefore:F4}");
                Require(Mathf.Abs(gStandAfter - gStandBefore) < 0.005f,
                    $"Ground Rifleman standing recovery drifted: {gStandAfter:F4} vs {gStandBefore:F4}.");
                Require(gStandAfter >= groundY - 0.01f && gStandAfter <= groundY + 0.06f,
                    $"Ground Rifleman recovered standing boot Y={gStandAfter:F4} out of range for groundY={groundY:F4}.");

                // Rifleman legacy 'fire' clip contract
                rifleman.TriggerFire();
                StepPose(rifleman, 0.04f, false);
                string rifleOneShot = (string)oneShotClipField.GetValue(rifleman) ?? "";
                var rifleLegacy = legacyAnimField.GetValue(rifleman) as Animation;
                Require(rifleOneShot == "fire" || (rifleLegacy != null && rifleLegacy.IsPlaying("fire")),
                    $"Rifleman TriggerFire broke legacy 'fire' contract (oneShot='{rifleOneShot}').");

                // 2. Ronin 3-phase katana pose fixture (stage 0 beat 0 real instance):
                // base clip must be idle/walk (oneShot 'fire' is legally overridden procedurally for blade users),
                // and final right arm/hand/blade orientation must change across approach -> windup -> slash.
                var roninState = p.Sim.Enemies
                    .Where(e => e != null && !e.Dead &&
                        e.Wave == p.Sim.RouteIndex &&
                        (e.Role == EnemyRole.Ronin || e.Encounter == EnemyEncounter.SwordMaster))
                    .OrderByDescending(e => e.IsPresent)
                    .FirstOrDefault();
                var ronin = EnsurePoseFixtureActor(roninState, "stage0-beat0 Ronin");
                object roninVisuals = visualsField.GetValue(ronin);
                Require(roninVisuals != null, "Round20 Ronin visuals missing.");
                var poseBonesField = roninVisuals.GetType().GetField("_poseBones", BindingFlags.Instance | BindingFlags.NonPublic);
                var poseBones = poseBonesField != null ? poseBonesField.GetValue(roninVisuals) as Transform[] : null;
                Require(poseBones != null && poseBones.Length > 11 && poseBones[4] != null && poseBones[5] != null && poseBones[11] != null,
                    "Round20 Ronin arm/hand pose bones (UpperArm_R/ForeArm_R/Hand_R) missing.");
                Require(ronin.MuzzlePoint != null, "Round20 Ronin blade tip (MuzzlePoint) missing.");

                Vector3 roninPos = new Vector3(-1.4f, 0f, p.Sim.CurrentStage.RigZ - 5.5f);
                ronin.State.Pos = roninPos;
                ronin.State.Crouched = false;

                Vector3 BladeDir()
                {
                    Vector3 d = ronin.MuzzlePoint.position - poseBones[11].position;
                    return d.sqrMagnitude > 0.0001f ? d.normalized : ronin.MuzzlePoint.forward;
                }

                void AssertBladeBaseClip(string phase)
                {
                    string b = (string)baseClipField.GetValue(ronin) ?? "";
                    Require(b == "idle" || b == "walk",
                        $"Ronin phase '{phase}' base clip expected idle/walk, got '{b}'.");
                }

                // Phase A: approaching
                ronin.State.Moving = true;
                ronin.State.Destination = roninPos + Vector3.forward * 2f;
                ronin.State.Warning = 0f;
                StepPose(ronin, 0.12f, false);
                StepPose(ronin, 0.12f, false);
                AssertBladeBaseClip("approach");
                Quaternion ua1 = poseBones[4].rotation, fa1 = poseBones[5].rotation, h1 = poseBones[11].rotation;
                Vector3 b1 = BladeDir();

                // Phase B: windup
                ronin.State.Moving = false;
                ronin.State.Destination = roninPos;
                ronin.State.Warning = 0.85f;
                StepPose(ronin, 0.12f, false);
                StepPose(ronin, 0.12f, false);
                AssertBladeBaseClip("windup");
                Quaternion ua2 = poseBones[4].rotation, fa2 = poseBones[5].rotation, h2 = poseBones[11].rotation;
                Vector3 b2 = BladeDir();

                // Phase C: slash (procedural blade arm override runs over one-shot 'fire')
                ronin.State.Moving = false;
                ronin.State.Warning = 0f;
                ronin.TriggerFire();
                StepPose(ronin, 0.06f, false);
                AssertBladeBaseClip("slash");
                Quaternion ua3 = poseBones[4].rotation, fa3 = poseBones[5].rotation, h3 = poseBones[11].rotation;
                Vector3 b3 = BladeDir();

                float ua12 = Quaternion.Angle(ua1, ua2), fa12 = Quaternion.Angle(fa1, fa2), h12 = Quaternion.Angle(h1, h2), b12 = Vector3.Angle(b1, b2);
                float ua23 = Quaternion.Angle(ua2, ua3), fa23 = Quaternion.Angle(fa2, fa3), h23 = Quaternion.Angle(h2, h3), b23 = Vector3.Angle(b2, b3);
                float ua13 = Quaternion.Angle(ua1, ua3), fa13 = Quaternion.Angle(fa1, fa3), h13 = Quaternion.Angle(h1, h3), b13 = Vector3.Angle(b1, b3);
                Note($"Round20 Ronin pose deltas (deg, pose fixture): approach->windup UA={ua12:F1} FA={fa12:F1} H={h12:F1} Blade={b12:F1}; " +
                    $"windup->slash UA={ua23:F1} FA={fa23:F1} H={h23:F1} Blade={b23:F1}; approach->slash Blade={b13:F1}");
                Require(ua12 > 2f && fa12 > 2f && h12 > 2f && b12 > 2f,
                    $"Ronin approach->windup pose did not change arm/blade sufficiently (UA={ua12:F1}, FA={fa12:F1}, H={h12:F1}, Blade={b12:F1}).");
                Require(ua23 > 2f && fa23 > 2f && h23 > 2f && b23 > 2f,
                    $"Ronin windup->slash pose did not change arm/blade sufficiently (UA={ua23:F1}, FA={fa23:F1}, H={h23:F1}, Blade={b23:F1}).");
                Require(ua13 > 2f || fa13 > 2f || h13 > 2f || b13 > 2f,
                    "Ronin slash pose collapsed back to identical approach pose.");

                // 3. Elevated Deck Sniper pose fixture (stage 14 beat 1 real OnFoot instance):
                // standing -> crouching -> 6x dt=0 cycles -> standing recovery at identical animation/_lifePhase
                SelectFixtureMission(p, 14);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                var elevatedState = p.Sim.Enemies
                    .Where(e => e != null && !e.Dead &&
                        e.Wave == p.Sim.RouteIndex &&
                        e.Role == EnemyRole.Sniper && e.Entry == EnemyEntry.OnFoot && e.Pos.y > 2.5f)
                    .OrderByDescending(e => e.IsPresent)
                    .FirstOrDefault();
                var elevated = EnsurePoseFixtureActor(elevatedState, "stage14-beat1 elevated OnFoot Sniper");
                elevated.State.Destination = elevated.State.Pos;
                elevated.State.Moving = false;
                elevated.State.Crouched = false;
                StepPose(elevated, 0.25f, false);
                StepPose(elevated, 0.25f, false);
                float eStandLifePhase = GetLifePhase(elevated);
                float eStandAnimTime = CaptureAnimTime(elevated, out string eStandClip);

                Require(FindPhysicalGroundY(elevated, out float deckY, out string deckHit) && deckY > 3.0f,
                    $"Round20 elevated Sniper has no physical elevated Deck beneath feet (deckY={deckY:F3}, hit='{deckHit}').");
                Require(MeasureEnemyBodyLowestY(elevated, out float eStandBefore, out string eStandSummary),
                    "Round20 failed to measure elevated Sniper standing body mesh.");
                Note($"Round20 boot deck stand (pose fixture): mesh=[{eStandSummary}], lowestY={eStandBefore:F4}, deckY={deckY:F4} ({deckHit}), delta={eStandBefore - deckY:F4}");
                Require(eStandBefore >= deckY - 0.01f && eStandBefore <= deckY + 0.06f,
                    $"Elevated Sniper standing boot Y={eStandBefore:F4} out of range for deckY={deckY:F4} (delta={eStandBefore - deckY:F4}).");

                elevated.State.Crouched = true;
                StepPose(elevated, 0.25f, false);
                StepPose(elevated, 0.25f, false);
                Require(MeasureEnemyBodyLowestY(elevated, out float eCrouchY, out string eCrouchSummary),
                    "Round20 failed to measure elevated Sniper crouching body mesh.");
                Note($"Round20 boot deck crouch (pose fixture): mesh=[{eCrouchSummary}], lowestY={eCrouchY:F4}, deckY={deckY:F4}, delta={eCrouchY - deckY:F4}");
                Require(eCrouchY >= deckY - 0.01f && eCrouchY <= deckY + 0.06f,
                    $"Elevated Sniper crouching boot Y={eCrouchY:F4} out of range for deckY={deckY:F4} (delta={eCrouchY - deckY:F4}).");

                for (int i = 0; i < 6; i++)
                {
                    StepPose(elevated, 0f, false);
                    elevated.BeginPhysicsPose();
                    elevated.BeginPhysicsPose();
                    elevated.EndPhysicsPose();
                    elevated.EndPhysicsPose();
                    Require(MeasureEnemyBodyLowestY(elevated, out float iterY, out _),
                        "Round20 failed to measure elevated Sniper during 6x stability cycle.");
                    Require(Mathf.Abs(iterY - eCrouchY) < 0.005f,
                        $"Elevated Sniper crouch boot drifted on dt=0 cycle {i}: {iterY:F4} vs {eCrouchY:F4}.");
                }

                elevated.State.Crouched = false;
                for (int i = 0; i < 4; i++) StepPose(elevated, 0.25f, false);
                SetLifePhase(elevated, eStandLifePhase);
                RestoreAnimTime(elevated, eStandClip, eStandAnimTime);
                StepPose(elevated, 0f, false);
                Require(MeasureEnemyBodyLowestY(elevated, out float eStandAfter, out string eStandAfterSummary),
                    "Round20 failed to measure elevated Sniper recovered standing body mesh.");
                Note($"Round20 boot deck stand-recover (same phase): mesh=[{eStandAfterSummary}], lowestY={eStandAfter:F4}, drift={eStandAfter - eStandBefore:F4}");
                Require(Mathf.Abs(eStandAfter - eStandBefore) < 0.005f,
                    $"Elevated Sniper standing recovery drifted: {eStandAfter:F4} vs {eStandBefore:F4}.");
                Require(eStandAfter >= deckY - 0.01f && eStandAfter <= deckY + 0.06f,
                    $"Elevated Sniper recovered standing boot Y={eStandAfter:F4} out of range for deckY={deckY:F4}.");

                // 4. Real Drop elevated Sniper (stage 14 beat 1):
                // Select real target EnemyState from p.Sim.Enemies; release only other same-wave predecessors without
                // touching Drop Active/Pos/AttackCycle or calling CreateEnemyActor, then wait for genuine IsPresent
                // spawn, map actor creation, and real 5m -> 3.8m arrival at Destination before checking Deck & _falling.
                var dropState = p.Sim.Enemies.FirstOrDefault(e => e != null && !e.Dead &&
                    e.Wave == p.Sim.RouteIndex &&
                    e.Role == EnemyRole.Sniper && e.Entry == EnemyEntry.Drop);
                Require(dropState != null, "Round20 elevated Drop Sniper state not found in stage 14 beat 1.");
                float dropInitialY = dropState.Pos.y;
                bool sawDropPresent = false;
                bool sawDropHigh = dropInitialY > 4.2f;
                EnemyController dropSniper = null;
                Time.timeScale = 6f;
                float dropDeadline = Time.realtimeSinceStartup + 12f;
                while (Time.realtimeSinceStartup < dropDeadline && !dropState.Dead)
                {
                    foreach (var other in p.Sim.Enemies.Where(e => e.Wave == p.Sim.RouteIndex && e != dropState))
                        other.Dead = true;
                    if (dropState.IsPresent)
                    {
                        sawDropPresent = true;
                        if (dropState.Pos.y > 4.2f) sawDropHigh = true;
                        var curMap = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                        if (curMap != null) curMap.TryGetValue(dropState.Id, out dropSniper);
                        bool arrived = dropSniper != null && dropSniper.gameObject.activeInHierarchy &&
                            !dropState.Moving &&
                            Vector3.Distance(dropState.Pos, dropState.Destination) <= 0.15f &&
                            dropState.Pos.y >= 3.5f && dropState.Pos.y <= 3.95f;
                        if (arrived) break;
                    }
                    yield return null;
                }
                Time.timeScale = 1f;
                Require(sawDropPresent && dropState.IsPresent && dropSniper != null && dropSniper.gameObject.activeInHierarchy && !dropState.Dead,
                    $"Elevated Drop Sniper did not genuinely spawn/create actor (sawPresent={sawDropPresent}, isPresent={dropState.IsPresent}, hasActor={dropSniper != null}, active={(dropSniper != null && dropSniper.gameObject.activeInHierarchy)}, dead={dropState.Dead}).");
                Require(sawDropHigh && !dropState.Moving &&
                    Vector3.Distance(dropState.Pos, dropState.Destination) <= 0.15f &&
                    dropState.Pos.y >= 3.5f && dropState.Pos.y <= 3.95f,
                    $"Elevated Drop Sniper did not complete 5m->3.8m arrival (initY={dropInitialY:F2}, sawHigh={sawDropHigh}, moving={dropState.Moving}, pos={dropState.Pos}, dest={dropState.Destination}).");

                StepPose(dropSniper, 0f, false);
                object dropVisuals = visualsField.GetValue(dropSniper);
                Require(dropVisuals != null, "Round20 Drop Sniper visuals missing.");
                var fallingField = dropVisuals.GetType().GetField("_falling", BindingFlags.Instance | BindingFlags.NonPublic);
                Require(fallingField != null, "Round20 ShanghaiEnemyVisuals._falling field missing.");
                bool dropFalling = (bool)fallingField.GetValue(dropVisuals);
                Require(FindPhysicalGroundY(dropSniper, out float dropDeckY, out string dropDeckHit) && dropDeckY > 3.0f,
                    $"Round20 landed Drop Sniper has no physical Deck beneath feet (deckY={dropDeckY:F3}, hit='{dropDeckHit}').");
                Require(MeasureEnemyBodyLowestY(dropSniper, out float dropBootY, out string dropBootSummary),
                    "Round20 failed to measure landed Drop Sniper body mesh.");
                Note($"Round20 elevated Drop sniper landed (5m->3.8m): initY={dropInitialY:F2}, posY={dropSniper.State.Pos.y:F3}, destY={dropSniper.State.Destination.y:F3}, moving={dropSniper.State.Moving}, _falling={dropFalling}, mesh=[{dropBootSummary}], lowestY={dropBootY:F4}, deckY={dropDeckY:F4} ({dropDeckHit}), delta={dropBootY - dropDeckY:F4}");
                Require(!dropFalling,
                    $"Elevated Drop Sniper remained in _falling=true after landing on Deck (posY={dropSniper.State.Pos.y:F3}, deckY={dropDeckY:F3}).");
                Require(dropBootY >= dropDeckY - 0.01f && dropBootY <= dropDeckY + 0.06f,
                    $"Landed Drop Sniper boot Y={dropBootY:F4} out of range for deckY={dropDeckY:F4} (delta={dropBootY - dropDeckY:F4}).");

                Note("PASS Round20 靴底几何与浪人持刀姿态专项回归。");
                Note("范围：地面/高台站蹲与浪人三阶段为PlayMode姿态夹具与独立BakeMesh实测，Drop为清同Wave前序兵后的真实5m->3.8m落地实测；均不代表PICO 4 Ultra真机或完整自然战斗验收。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound20Motorbike(VRPlayerController p)
        {
            float savedTimeScale = Time.timeScale;
            var drivers = UnityEngine.Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var riderField = typeof(ShanghaiRouteEncounter).GetField("_motorbikeRider", flags);
            var phaseField = typeof(ShanghaiRouteEncounter).GetField("_motorbikePhase", flags);
            var velField = typeof(ShanghaiRouteEncounter).GetField("_motorbikeVelocity", flags);
            var spawnedField = typeof(ShanghaiRouteEncounter).GetField("_motorbikeRiderSpawned", flags);
            var movingField = typeof(RouteProp).GetField("Moving", flags);
            Require(riderField != null && phaseField != null && velField != null && spawnedField != null && movingField != null,
                "Round20 Motorbike reflection handles missing on ShanghaiRouteEncounter/RouteProp.");

            bool IsBikeMoving(RouteProp prop) => (bool)movingField.GetValue(prop);

            RouteProp FindMotorbikeProp()
            {
                foreach (var prop in p.RouteEncounter.Props)
                    if (prop != null && prop.Kind == RouteFeature.Motorbike) return prop;
                return null;
            }

            EnemyState FindEarliestMotorbikeRider()
            {
                EnemyState earliest = null;
                foreach (var e in p.Sim.Enemies)
                {
                    if (e.Wave != p.Sim.RouteIndex || e.Entry != EnemyEntry.Motorbike) continue;
                    if (earliest == null || e.Squad < earliest.Squad ||
                        (e.Squad == earliest.Squad && e.SpawnAt < earliest.SpawnAt))
                        earliest = e;
                }
                return earliest;
            }

            void KeepPlayerAlive()
            {
                if (p.Sim != null && p.Sim.Health < 50) p.Sim.Health = 100;
            }

            try
            {
                Time.timeScale = 1f;

                // --- Pass 1: Stage 3 Beat 0 (real delayed spawn -> Flank sync -> kill while moving -> coast decay -> stop -> consume) ---
                SelectFixtureMission(p, 3);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Round20 Motorbike Pass1 transition timed out.");
                    yield return null;
                }
                Require(p.Sim.StageIndex == 3 && p.Sim.RouteIndex == 0 && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 Motorbike Pass1 expected Stage 3 Beat 0 Playing, got Stage {p.Sim.StageIndex} Beat {p.Sim.RouteIndex} Phase {p.Sim.Phase}.");

                var bike = FindMotorbikeProp();
                Require(bike != null && bike.gameObject.activeInHierarchy && !bike.Consumed && bike.HitCollider.enabled,
                    "Round20 Motorbike Pass1 prop missing or inactive.");
                var rider1 = FindEarliestMotorbikeRider();
                Require(rider1 != null, "Round20 Motorbike Pass1 earliest EnemyEntry.Motorbike rider not found.");
                Require(ReferenceEquals(riderField.GetValue(p.RouteEncounter), rider1),
                    "Round20 Motorbike Pass1 did not bind earliest EnemyEntry.Motorbike rider.");
                var anchor1 = p.Sim.Enemies.FirstOrDefault(e => e.Wave == 0 && e != rider1 && !e.Dead);
                Require(anchor1 != null, "Round20 Motorbike Pass1 needs another wave-0 enemy to prevent wave completion.");

                // 1. Delayed spawn must NOT falsely stop the incoming motorbike before rider.Active.
                if (!rider1.Active)
                {
                    Vector3 enterPos0 = bike.transform.localPosition;
                    float enterDeadline = Time.realtimeSinceStartup + 5f;
                    float enterMoved = 0f;
                    while (!rider1.Active && Time.realtimeSinceStartup < enterDeadline)
                    {
                        KeepPlayerAlive();
                        yield return null;
                        enterMoved = Vector3.Distance(bike.transform.localPosition, enterPos0);
                        if (enterMoved > 0.15f) break;
                    }
                    Require(enterMoved > 0.15f,
                        $"Round20 Motorbike stalled before delayed rider spawn (moved={enterMoved:F4}, phase={phaseField.GetValue(p.RouteEncounter)}).");
                }

                // 2. Wait for real rider spawn and active Flank riding; verify seat-offset sync.
                Vector3 expectedSeatOffset = new Vector3(0f, 0f, -0.35f);
                deadline = Time.realtimeSinceStartup + 12f;
                Vector3 lastRidePos = bike.transform.localPosition;
                float measuredRideSpeed = 0f;
                int syncedFrames = 0;
                while (Time.realtimeSinceStartup < deadline)
                {
                    KeepPlayerAlive();
                    lastRidePos = bike.transform.localPosition;
                    yield return null;
                    float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
                    Vector3 curPos = bike.transform.localPosition;
                    float stepSpeed = Vector3.Distance(curPos, lastRidePos) / dt;
                    if (rider1.Active && rider1.IsPresent && rider1.Intent == EnemyIntent.Flank && !rider1.Crouched)
                    {
                        Vector3 expectedLocal = (rider1.Pos - p.RouteEncounter.transform.position) + expectedSeatOffset;
                        expectedLocal.y = 0f;
                        float offsetErr = Vector3.Distance(curPos, expectedLocal);
                        if (stepSpeed > 1.5f && offsetErr < 0.35f)
                        {
                            measuredRideSpeed = stepSpeed;
                            syncedFrames++;
                            if (syncedFrames >= 3) break;
                        }
                    }
                }
                Require(syncedFrames >= 3 && rider1.IsPresent && rider1.Intent == EnemyIntent.Flank,
                    $"Round20 Motorbike did not reach synced Flank riding (syncedFrames={syncedFrames}, speed={measuredRideSpeed:F2}, phase={phaseField.GetValue(p.RouteEncounter)}, riderActive={rider1.Active}, intent={rider1.Intent}).");

                // 3. Kill rider while moving via real GameSimulation.TryShoot; sample coasting decay -> full stop -> no restart.
                float killDeadline = Time.realtimeSinceStartup + 8f;
                int shotAttempts = 0;
                while (!rider1.Dead && shotAttempts < 12 && Time.realtimeSinceStartup < killDeadline)
                {
                    KeepPlayerAlive();
                    if (p.Sim.Cooldown <= 0f && p.Sim.ReloadLeft <= 0f)
                    {
                        shotAttempts++;
                        p.Sim.TryShoot(rider1.Id, true, out _, out _, out _);
                    }
                    if (!rider1.Dead) yield return null;
                }
                Require(rider1.Dead && !anchor1.Dead && p.Sim.StageIndex == 3 && p.Sim.RouteIndex == 0 && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 Motorbike Pass1 failed to kill moving rider cleanly (dead={rider1.Dead}, anchorDead={anchor1.Dead}, shots={shotAttempts}, phase={p.Sim.Phase}).");

                Vector3 coastStartPos = bike.transform.localPosition;
                Vector3 coastPrevPos = coastStartPos;
                float earlyCoastSpeed = -1f;
                float lateCoastSpeed = -1f;
                int stillFrames = 0;
                float coastDeadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < coastDeadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
                    Vector3 curPos = bike.transform.localPosition;
                    float distStep = Vector3.Distance(curPos, coastPrevPos);
                    float speed = distStep / dt;
                    coastPrevPos = curPos;
                    if (earlyCoastSpeed < 0f && speed > 0.2f) earlyCoastSpeed = speed;
                    if (speed > 0.05f) lateCoastSpeed = speed;
                    if (distStep < 0.0005f && !IsBikeMoving(bike)) stillFrames++;
                    else stillFrames = 0;
                    if (stillFrames >= 15) break;
                }
                float totalCoastDist = Vector3.Distance(bike.transform.localPosition, coastStartPos);
                Require(stillFrames >= 15 && !IsBikeMoving(bike),
                    $"Round20 Motorbike did not decelerate to a full stop after rider death (stillFrames={stillFrames}, moving={IsBikeMoving(bike)}, phase={phaseField.GetValue(p.RouteEncounter)}).");
                Require(earlyCoastSpeed > 0.5f && totalCoastDist > 0.15f && totalCoastDist < 4.5f,
                    $"Round20 Motorbike coasting distance/speed out of expected range (earlySpeed={earlyCoastSpeed:F2}, lateSpeed={lateCoastSpeed:F2}, dist={totalCoastDist:F3}).");
                Require(lateCoastSpeed < earlyCoastSpeed,
                    $"Round20 Motorbike speed did not decay during coasting (early={earlyCoastSpeed:F2}, late={lateCoastSpeed:F2}).");

                Vector3 stoppedPos = bike.transform.localPosition;
                float routeTimeAtStop = p.Sim.RouteTime;
                Note($"Round20 Motorbike stopped after coasting: earlySpeed={earlyCoastSpeed:F2}, lateSpeed={lateCoastSpeed:F2}, totalCoastDist={totalCoastDist:F3}m, phase={phaseField.GetValue(p.RouteEncounter)}, routeTime={routeTimeAtStop:F3}s.");
                float holdDeadline = Time.realtimeSinceStartup + 2f;
                int holdFrames = 0;
                while (p.Sim.RouteTime < routeTimeAtStop + 0.25f && Time.realtimeSinceStartup < holdDeadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    holdFrames++;
                    Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 3 && p.Sim.RouteIndex == 0,
                        $"Round20 Motorbike stop hold left Stage 3 Beat 0 Playing (phase={p.Sim.Phase}, stage={p.Sim.StageIndex}, beat={p.Sim.RouteIndex}, frames={holdFrames}).");
                }
                float routeTimeAdvanced = p.Sim.RouteTime - routeTimeAtStop;
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.StageIndex == 3 && p.Sim.RouteIndex == 0,
                    $"Round20 Motorbike stop hold ended outside Stage 3 Beat 0 Playing (phase={p.Sim.Phase}, stage={p.Sim.StageIndex}, beat={p.Sim.RouteIndex}).");
                Require(p.Sim.RouteTime > routeTimeAtStop + 0.1f,
                    $"Round20 Motorbike stop hold did not advance RouteTime (advanced={routeTimeAdvanced:F4}s, frames={holdFrames}, routeTime={p.Sim.RouteTime:F3}s).");
                Require(Vector3.Distance(bike.transform.localPosition, stoppedPos) < 0.001f && !IsBikeMoving(bike) &&
                    bike.gameObject.activeSelf && !bike.Consumed && bike.HitCollider.enabled,
                    $"Round20 Motorbike drifted, restarted, or became unhittable after stopping (drift={Vector3.Distance(bike.transform.localPosition, stoppedPos):F4}, moving={IsBikeMoving(bike)}, active={bike.gameObject.activeSelf}, consumed={bike.Consumed}, advanced={routeTimeAdvanced:F4}s, frames={holdFrames}).");

                // 4. Consume via real RouteEncounter.Hit and verify zero updates afterward.
                int hitGuard = bike.Health + 3;
                for (int i = 0; i < hitGuard && !bike.Consumed; i++)
                {
                    Require(p.RouteEncounter.Hit(bike, 1),
                        $"Round20 Motorbike Hit returned false before consume at step {i} (hp={bike.Health}).");
                }
                Require(bike.Consumed && !bike.HitCollider.enabled,
                    "Round20 Motorbike was not consumed after real Hit calls.");
                Vector3 consumedPos = bike.transform.localPosition;
                for (int i = 0; i < 10; i++)
                {
                    KeepPlayerAlive();
                    yield return null;
                    p.RouteEncounter.Tick(0.02f);
                }
                Require(Vector3.Distance(bike.transform.localPosition, consumedPos) < 0.0001f &&
                    ((Vector3)velField.GetValue(p.RouteEncounter)).sqrMagnitude < 1e-6f,
                    "Round20 Motorbike continued updating after Consumed.");

                // --- Pass 2: Re-enter Stage 3 Beat 0 -> Enter reset, Pause/Resume freeze, stationary-rider zero-velocity fixture ---
                SelectFixtureMission(p, 3);
                deadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Round20 Motorbike Pass2 transition timed out.");
                    yield return null;
                }
                var rider2 = FindEarliestMotorbikeRider();
                Require(rider2 != null && !ReferenceEquals(rider2, rider1),
                    "Round20 Motorbike Pass2 did not create/bind a fresh rider on re-enter.");
                Require(ReferenceEquals(riderField.GetValue(p.RouteEncounter), rider2) &&
                    bike.gameObject.activeInHierarchy && !bike.Consumed && bike.HitCollider.enabled && IsBikeMoving(bike) &&
                    phaseField.GetValue(p.RouteEncounter).ToString() == "Entering",
                    $"Round20 Motorbike Pass2 Enter reset incomplete (consumed={bike.Consumed}, moving={IsBikeMoving(bike)}, phase={phaseField.GetValue(p.RouteEncounter)}).");

                // 5. Pause/Resume freeze while motorbike is actively moving.
                Vector3 prePausePos = bike.transform.localPosition;
                deadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    if (Vector3.Distance(bike.transform.localPosition, prePausePos) > 0.1f) break;
                }
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Paused, "Round20 Motorbike Pass2 failed to enter Paused phase.");
                Vector3 pausedPos = bike.transform.localPosition;
                Quaternion pausedRot = bike.transform.localRotation;
                for (int i = 0; i < 10; i++)
                {
                    yield return null;
                    p.RouteEncounter.Tick(0.02f);
                }
                Require(Vector3.Distance(bike.transform.localPosition, pausedPos) < 0.0001f &&
                    Quaternion.Angle(bike.transform.localRotation, pausedRot) < 0.01f,
                    "Round20 Motorbike moved or rotated while Paused.");
                p.TogglePause();
                Require(p.Sim.Phase == GamePhase.Playing, "Round20 Motorbike Pass2 failed to resume Playing phase.");

                // 6. Stationary-rider fixture: rider rides to build non-zero speed, then holds stationary for several frames -> old speed clears to 0 -> kill rider -> no ghost coast.
                deadline = Time.realtimeSinceStartup + 12f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    if (rider2.Active && rider2.IsPresent && rider2.Intent == EnemyIntent.Flank && !rider2.Crouched &&
                        ((Vector3)velField.GetValue(p.RouteEncounter)).magnitude > 1.0f)
                        break;
                }
                Require(rider2.Active && rider2.IsPresent && rider2.Intent == EnemyIntent.Flank &&
                    ((Vector3)velField.GetValue(p.RouteEncounter)).magnitude > 1.0f,
                    "Round20 Motorbike Pass2 failed to build active riding speed before stationary fixture.");

                // Freeze rider movement in Flank (Pace=0 keeps Intent==Flank and !Crouched while stationary).
                rider2.Pace = 0f;
                float settleDeadline = Time.realtimeSinceStartup + 2.5f;
                int zeroVelFrames = 0;
                float stationaryVel = float.MaxValue;
                float settleOffsetErr = float.MaxValue;
                while (Time.realtimeSinceStartup < settleDeadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    Vector3 expectedLocal = (rider2.Pos - p.RouteEncounter.transform.position) + expectedSeatOffset;
                    expectedLocal.y = 0f;
                    settleOffsetErr = Vector3.Distance(bike.transform.localPosition, expectedLocal);
                    stationaryVel = ((Vector3)velField.GetValue(p.RouteEncounter)).magnitude;
                    if (settleOffsetErr < 0.01f && stationaryVel < 0.01f)
                    {
                        zeroVelFrames++;
                        if (zeroVelFrames >= 5) break;
                    }
                    else
                    {
                        zeroVelFrames = 0;
                    }
                }
                Require(zeroVelFrames >= 5 && settleOffsetErr < 0.01f && stationaryVel < 0.01f,
                    $"Round20 Motorbike failed to converge to stationary zero velocity (frames={zeroVelFrames}, offsetErr={settleOffsetErr:F4}, vel={stationaryVel:F3}).");

                var anchor2 = p.Sim.Enemies.FirstOrDefault(e => e.Wave == 0 && e != rider2 && !e.Dead);
                Require(anchor2 != null, "Round20 Motorbike Pass2 anchor enemy missing.");
                killDeadline = Time.realtimeSinceStartup + 8f;
                shotAttempts = 0;
                while (!rider2.Dead && shotAttempts < 12 && Time.realtimeSinceStartup < killDeadline)
                {
                    KeepPlayerAlive();
                    if (p.Sim.Cooldown <= 0f && p.Sim.ReloadLeft <= 0f)
                    {
                        shotAttempts++;
                        p.Sim.TryShoot(rider2.Id, true, out _, out _, out _);
                    }
                    if (!rider2.Dead) yield return null;
                }
                Require(rider2.Dead && !anchor2.Dead,
                    $"Round20 Motorbike Pass2 failed to kill stationary rider (dead={rider2.Dead}, anchorDead={anchor2.Dead}).");
                Vector3 staticKillPos = bike.transform.localPosition;
                for (int i = 0; i < 20; i++)
                {
                    KeepPlayerAlive();
                    yield return null;
                }
                float ghostDrift = Vector3.Distance(bike.transform.localPosition, staticKillPos);
                Require(ghostDrift < 0.002f && !IsBikeMoving(bike),
                    $"Round20 Motorbike ghost-coasted after killing stationary rider (drift={ghostDrift:F4}, moving={IsBikeMoving(bike)}, phase={phaseField.GetValue(p.RouteEncounter)}).");

                Note($"PASS Round20 摩托车骑手绑定与失能滑行停住回归：rideSpeed={measuredRideSpeed:F2}, earlyCoast={earlyCoastSpeed:F2}, lateCoast={lateCoastSpeed:F2}, coastDist={totalCoastDist:F3}m, staticGhostDrift={ghostDrift:F4}m。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static string DescribeClosestShotToProp(VRPlayerController p, RouteProp prop)
        {
            if (prop == null || prop.HitCollider == null) return "prop/HitCollider=null";
            var pose = AimPoseForPoint(p, prop.HitCollider.bounds.center);
            var shot = InvokePlayer(p, "ResolveShot", pose);
            bool hasHit = ShotValue<bool>(shot, "HasHit");
            string hitName = hasHit ? ShotValue<RaycastHit>(shot, "Hit").collider.name : "none";
            float hitDist = hasHit ? ShotValue<RaycastHit>(shot, "Hit").distance : -1f;
            return $"AimBlocked={p.AimBlocked}, HasHit={hasHit}, closestCollider='{hitName}', dist={hitDist:F2}";
        }

        private static IEnumerable CheckRound20HostageChecks(VRPlayerController p)
        {
            float savedTimeScale = Time.timeScale;
            var drivers = UnityEngine.Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            void KeepPlayerAlive()
            {
                if (p.Sim != null && p.Sim.Health < 50) p.Sim.Health = 100;
            }

            RouteProp FindHostageProp()
            {
                foreach (var prop in p.RouteEncounter.Props)
                    if (prop != null && (prop.Kind & RouteFeature.Hostage) != 0) return prop;
                return null;
            }

            try
            {
                Time.timeScale = 1f;

                // --- Pass 1: Stage 2 Beat 1 Hostage single-shot Pistol via FireAtProp ---
                SelectFixtureMission(p, 2);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                Require(p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1 && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 Hostage Pass1 expected Stage 2 Beat 1 Playing, got Stage {p.Sim.StageIndex} Beat {p.Sim.RouteIndex} Phase {p.Sim.Phase}.");
                int aliveCaptors = p.Sim.Enemies.Count(e => e.Wave == 1 && !e.Dead && !e.Captured && !e.Retreated);
                Require(aliveCaptors > 0 && p.Sim.EscortProgress < 1f && p.Sim.ObjectiveHealth > 0,
                    $"Round20 Hostage Pass1 captor/escort invalid (aliveCaptors={aliveCaptors}, escort={p.Sim.EscortProgress:F2}, objHp={p.Sim.ObjectiveHealth}).");

                var hostage = FindHostageProp();
                Require(hostage != null && hostage.gameObject.activeInHierarchy && !hostage.Consumed && hostage.HitCollider.enabled,
                    "Round20 Hostage Pass1 prop missing or inactive.");
                if (p.Sim.Equipment != EquipmentType.Pistol)
                    Require(p.Sim.Equip(EquipmentType.Pistol), "Round20 Hostage Pass1 failed to equip Pistol.");
                Require(p.Sim.Equipment == EquipmentType.Pistol && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 Hostage Pass1 expected Pistol in Playing phase (equip={p.Sim.Equipment}, phase={p.Sim.Phase}).");

                float readyDeadline = Time.realtimeSinceStartup + 5f;
                while ((p.Sim.Cooldown > 0f || p.Sim.ReloadLeft > 0f || p.Sim.Ammo <= 0) && Time.realtimeSinceStartup < readyDeadline)
                {
                    KeepPlayerAlive();
                    if (p.Sim.Ammo <= 0 && p.Sim.ReloadLeft <= 0f) p.Sim.RequestReload();
                    yield return null;
                }
                Require(p.Sim.EscortProgress < 1f && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 Hostage Pass1 lost active hostage state before shot (escort={p.Sim.EscortProgress:F2}, phase={p.Sim.Phase}).");

                string shotDiag = DescribeClosestShotToProp(p, hostage);
                bool fired = FireAtProp(p, hostage);
                Require(fired, $"Round20 Hostage Pass1 Pistol FireAtProp failed ({shotDiag}).");
                Require(p.Sim.ObjectiveHealth == 0 && p.Sim.Phase == GamePhase.Lost && p.Sim.FailureReason == "人质遇难，任务失败",
                    $"Round20 Hostage Pass1 single Pistol shot did not immediately fail (objHp={p.Sim.ObjectiveHealth}, phase={p.Sim.Phase}, reason='{p.Sim.FailureReason}').");

                int lostStage = p.Sim.StageIndex;
                int lostBeat = p.Sim.RouteIndex;
                p.Sim.Step(0.2f);
                yield return null;
                p.Sim.Step(0.2f);
                Require(p.Sim.Phase == GamePhase.Lost && p.Sim.StageIndex == lostStage && p.Sim.RouteIndex == lostBeat,
                    $"Round20 Hostage Pass1 subsequent Step advanced route after Lost (phase={p.Sim.Phase}, stage={p.Sim.StageIndex}, beat={p.Sim.RouteIndex}).");

                // --- Pass 2: Second independent entry into Stage 2 Beat 1 -> real player Explode path ---
                SelectFixtureMission(p, 2);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                Require(p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1 && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 Hostage Pass2 expected Stage 2 Beat 1 Playing, got Stage {p.Sim.StageIndex} Beat {p.Sim.RouteIndex} Phase {p.Sim.Phase}.");
                aliveCaptors = p.Sim.Enemies.Count(e => e.Wave == 1 && !e.Dead && !e.Captured && !e.Retreated);
                Require(aliveCaptors > 0 && p.Sim.EscortProgress < 1f && p.Sim.ObjectiveHealth > 0,
                    $"Round20 Hostage Pass2 captor/escort invalid (aliveCaptors={aliveCaptors}, escort={p.Sim.EscortProgress:F2}, objHp={p.Sim.ObjectiveHealth}).");

                hostage = FindHostageProp();
                Require(hostage != null && hostage.gameObject.activeInHierarchy && !hostage.Consumed && hostage.HitCollider.enabled,
                    "Round20 Hostage Pass2 prop missing or inactive.");
                Vector3 blastCenter = hostage.HitCollider.bounds.center;
                InvokePlayer(p, "Explode", blastCenter, 4f, 12, false, false);
                Require(p.Sim.ObjectiveHealth == 0 && p.Sim.Phase == GamePhase.Lost && p.Sim.FailureReason == "人质遇难，任务失败",
                    $"Round20 Hostage Pass2 player Explode did not immediately fail (objHp={p.Sim.ObjectiveHealth}, phase={p.Sim.Phase}, reason='{p.Sim.FailureReason}').");
                p.Sim.Step(0.2f);
                Require(p.Sim.Phase == GamePhase.Lost && p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1,
                    $"Round20 Hostage Pass2 subsequent Step advanced route after Explode Lost (phase={p.Sim.Phase}, stage={p.Sim.StageIndex}, beat={p.Sim.RouteIndex}).");

                Note("PASS Round20 人质单发手枪与玩家爆炸立即失败回归（Stage2 Beat1，保留挟持者与 EscortProgress<1）。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound20RoutePropVehiclesAndEnemyWrecks(VRPlayerController p)
        {
            float savedTimeScale = Time.timeScale;
            var drivers = UnityEngine.Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var intactField = typeof(RouteProp).GetField("Intact", flags);
            var remainsField = typeof(RouteProp).GetField("Remains", flags);
            var maxHealthField = typeof(RouteProp).GetField("MaximumHealth", flags);
            var enemiesField = typeof(VRPlayerController).GetField("_enemyControllers", flags);
            var visualsField = typeof(EnemyController).GetField("_visuals", flags);
            Require(intactField != null && remainsField != null && maxHealthField != null &&
                enemiesField != null && visualsField != null,
                "Round20 RouteProp/EnemyController reflection handles missing.");

            void KeepPlayerAlive()
            {
                if (p.Sim != null && p.Sim.Health < 50) p.Sim.Health = 100;
            }

            IEnumerable VerifyRoutePropConsume(int stage, int beat, RouteFeature kind, string label, bool expectSpentBase)
            {
                SelectFixtureMission(p, stage);
                if (beat > 0)
                {
                    foreach (var step in DisplayStation(p, beat)) yield return step;
                }
                else
                {
                    float tDeadline = Time.realtimeSinceStartup + 15f;
                    while (p.RouteEncounter.Transitioning)
                    {
                        Require(Time.realtimeSinceStartup < tDeadline, $"Round20 {label} transition timed out.");
                        yield return null;
                    }
                }
                Require(p.Sim.StageIndex == stage && p.Sim.RouteIndex == beat && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 {label} expected Stage {stage} Beat {beat} Playing, got Stage {p.Sim.StageIndex} Beat {p.Sim.RouteIndex} Phase {p.Sim.Phase}.");
                int waveAlive = p.Sim.Enemies.Count(e => e.Wave == beat && !e.Dead && !e.Captured && !e.Retreated);
                Require(waveAlive > 0, $"Round20 {label} has no live wave enemy to prevent auto-advance.");

                RouteProp prop = null;
                foreach (var candidate in p.RouteEncounter.Props)
                {
                    if (candidate != null && (candidate.Kind & kind) != 0 && candidate.gameObject.activeInHierarchy && !candidate.Consumed)
                    {
                        prop = candidate;
                        break;
                    }
                }
                Require(prop != null, $"Round20 {label} active RouteProp not found at Stage {stage} Beat {beat}.");

                // Bounded wait until moving/entering prop is hittable by real ResolveShot.
                float aimDeadline = Time.realtimeSinceStartup + 12f;
                bool hittable = false;
                while (Time.realtimeSinceStartup < aimDeadline)
                {
                    KeepPlayerAlive();
                    if (prop.gameObject.activeInHierarchy && !prop.Consumed && prop.HitCollider != null && prop.HitCollider.enabled)
                    {
                        var pose = AimPoseForPoint(p, prop.HitCollider.bounds.center);
                        var shot = InvokePlayer(p, "ResolveShot", pose);
                        if (!p.AimBlocked && ShotValue<bool>(shot, "HasHit") &&
                            ShotValue<RaycastHit>(shot, "Hit").collider.GetComponentInParent<RouteProp>() == prop)
                        {
                            hittable = true;
                            break;
                        }
                    }
                    yield return null;
                }
                Require(hittable, $"Round20 {label} never became hittable ({DescribeClosestShotToProp(p, prop)}).");

                if (p.Sim.Equipment != EquipmentType.Pistol)
                    Require(p.Sim.Equip(EquipmentType.Pistol), $"Round20 {label} failed to equip Pistol.");
                Require(p.Sim.Equipment == EquipmentType.Pistol && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 {label} expected Pistol in Playing phase (equip={p.Sim.Equipment}, phase={p.Sim.Phase}).");
                int maxHp = (int)maxHealthField.GetValue(prop);
                Require(maxHp > 0, $"Round20 {label} invalid MaximumHealth={maxHp}.");

                int firedShots = 0;
                int missedAttempts = 0;
                float fireDeadline = Time.realtimeSinceStartup + 25f;
                while (!prop.Consumed && firedShots < maxHp && Time.realtimeSinceStartup < fireDeadline)
                {
                    KeepPlayerAlive();
                    if (p.Sim.Ammo <= 0 && p.Sim.ReloadLeft <= 0f) p.Sim.RequestReload();
                    if (p.Sim.Cooldown > 0f || p.Sim.ReloadLeft > 0f)
                    {
                        yield return null;
                        continue;
                    }
                    bool shotOk = FireAtProp(p, prop);
                    if (shotOk)
                    {
                        firedShots++;
                    }
                    else
                    {
                        missedAttempts++;
                        Require(missedAttempts <= 40,
                            $"Round20 {label} FireAtProp repeatedly failed ({DescribeClosestShotToProp(p, prop)}, fired={firedShots}, hp={prop.Health}).");
                        yield return null;
                    }
                }
                Require(prop.Consumed && firedShots > 0 && firedShots <= maxHp,
                    $"Round20 {label} not consumed within MaximumHealth={maxHp} via real FireAtProp (consumed={prop.Consumed}, fired={firedShots}, hp={prop.Health}, {DescribeClosestShotToProp(p, prop)}).");

                var intact = (Transform)intactField.GetValue(prop);
                var remains = (Transform)remainsField.GetValue(prop);
                Require(intact != null && !intact.gameObject.activeInHierarchy,
                    $"Round20 {label} Intact remained visible after Consume.");
                Require(prop.HitCollider != null && !prop.HitCollider.enabled,
                    $"Round20 {label} HitCollider remained enabled after Consume.");

                var visibleRenderers = prop.GetComponentsInChildren<Renderer>(true)
                    .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy)
                    .ToArray();
                bool hasSpentBase = visibleRenderers.Any(r =>
                    r.gameObject.name.IndexOf("Spent", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (remains != null && r.transform.IsChildOf(remains)));
                if (expectSpentBase)
                {
                    Require(hasSpentBase,
                        $"Round20 {label} static barrel expected legacy Spent remains visible after Consume, found {visibleRenderers.Length} renderers.");
                }
                else
                {
                    Require(!hasSpentBase,
                        $"Round20 {label} vehicle still shows black Spent base after Consume (renderers={string.Join(",", visibleRenderers.Select(r => r.gameObject.name))}).");
                }

                int scoreBefore = p.Sim.Score;
                int hitsBefore = p.Sim.Hits;
                bool repeatHit = p.RouteEncounter.Hit(prop, 5);
                Require(!repeatHit && p.Sim.Score == scoreBefore && p.Sim.Hits == hitsBefore,
                    $"Round20 {label} repeat Hit after Consume triggered re-explosion or duplicate reward (repeatHit={repeatHit}, scoreDelta={p.Sim.Score - scoreBefore}, hitsDelta={p.Sim.Hits - hitsBefore}).");
                Note($"Round20 {label} (Stage {stage} Beat {beat}) consumed in {firedShots}/{maxHp} real shots; spentBaseVisible={hasSpentBase}.");
            }

            IEnumerable VerifyEnemyVehicleWreck(int stage, EnemyRole role, string label)
            {
                SelectFixtureMission(p, stage);
                var targetState = p.Sim.Enemies.FirstOrDefault(e => e.Role == role);
                Require(targetState != null, $"Round20 {label} EnemyState not found on Stage {stage}.");
                if (targetState.Wave > 0)
                {
                    foreach (var step in DisplayStation(p, targetState.Wave)) yield return step;
                }
                else
                {
                    float tDeadline = Time.realtimeSinceStartup + 15f;
                    while (p.RouteEncounter.Transitioning)
                    {
                        Require(Time.realtimeSinceStartup < tDeadline, $"Round20 {label} transition timed out.");
                        yield return null;
                    }
                }
                // Ensure target vehicle is spawned and actor exists (preserve another enemy if present).
                if (!targetState.Active) targetState.Active = true;
                var map = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                EnemyController ec = null;
                if (map == null || !map.TryGetValue(targetState.Id, out ec) || ec == null)
                {
                    InvokePlayer(p, "CreateEnemyActor", targetState.Id);
                    map = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                    if (map != null) map.TryGetValue(targetState.Id, out ec);
                }
                Require(ec != null, $"Round20 {label} EnemyController missing for id='{targetState.Id}'.");
                ec.Sync(0.05f, false);
                int intactVisibleRenderers = ec.GetComponentsInChildren<Renderer>(true)
                    .Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
                Require(intactVisibleRenderers > 0,
                    $"Round20 {label} intact vehicle model has no visible renderers.");

                // Destroy via real GameSimulation.ApplyExplosion (no direct Hp mutation).
                int blastGuard = 0;
                while (!targetState.Dead && blastGuard < 10)
                {
                    blastGuard++;
                    p.Sim.ApplyExplosion(targetState.Pos, 4f, 20, new[] { targetState.Id });
                }
                Require(targetState.Dead, $"Round20 {label} was not destroyed by real ApplyExplosion.");
                ec.Sync(0.25f, false);
                Require(ec.TerminalVisualActive,
                    $"Round20 {label} did not enter TerminalVisualActive on death.");
                object vis = visualsField.GetValue(ec);
                Require(vis != null, $"Round20 {label} visuals missing.");
                var wreckField = vis.GetType().GetField("_wreck", flags);
                Require(wreckField != null, $"Round20 {label} ShanghaiEnemyVisuals._wreck field missing.");
                var wreck = (Transform)wreckField.GetValue(vis);
                Require(wreck != null && wreck.gameObject.activeInHierarchy,
                    $"Round20 {label} legitimate terminal wreck visual is missing or inactive.");
                int terminalVisibleRenderers = ec.GetComponentsInChildren<Renderer>(true)
                    .Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
                Require(terminalVisibleRenderers >= intactVisibleRenderers,
                    $"Round20 {label} terminal wreck lost vehicle model renderers (intact={intactVisibleRenderers}, terminal={terminalVisibleRenderers}).");
                Note($"Round20 {label} (Stage {stage} Wave {targetState.Wave}) terminal wreck verified: intactRenderers={intactVisibleRenderers}, terminalRenderers={terminalVisibleRenderers}.");
            }

            try
            {
                Time.timeScale = 1f;
                foreach (var step in VerifyRoutePropConsume(1, 1, RouteFeature.CarBlast, "CarBlast", false)) yield return step;
                foreach (var step in VerifyRoutePropConsume(0, 3, RouteFeature.Truck, "Truck", false)) yield return step;
                foreach (var step in VerifyRoutePropConsume(3, 0, RouteFeature.Motorbike, "Motorbike", false)) yield return step;
                foreach (var step in VerifyRoutePropConsume(3, 3, RouteFeature.Boat, "Boat", false)) yield return step;
                foreach (var step in VerifyRoutePropConsume(0, 1, RouteFeature.Barrel, "StaticBarrel", true)) yield return step;
                foreach (var step in VerifyEnemyVehicleWreck(7, EnemyRole.ArmoredCar, "ArmoredCar")) yield return step;
                foreach (var step in VerifyEnemyVehicleWreck(14, EnemyRole.Tank, "Tank")) yield return step;
                Note("PASS Round20 四类 RouteProp 车辆无黑底盘残骸、静态油桶旧契约与 ArmoredCar/Tank 合法终结残骸回归。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound20WallAndDeckSupport(VRPlayerController p)
        {
            float savedTimeScale = Time.timeScale;
            var drivers = UnityEngine.Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }
            GameObject behindTarget = null;
            GameObject frontTarget = null;

            try
            {
                Time.timeScale = 1f;
                // Stage 14 Beat 1 has real elevated BuildingGallery_-1 / BuildingGallery_1 with Deck (3.8m) and RearBuildingWall.
                SelectFixtureMission(p, 14);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                Require(p.Sim.StageIndex == 14 && p.Sim.RouteIndex == 1 && p.Sim.Phase == GamePhase.Playing,
                    $"Round20 Wall/Deck expected Stage 14 Beat 1 Playing, got Stage {p.Sim.StageIndex} Beat {p.Sim.RouteIndex} Phase {p.Sim.Phase}.");

                float expectedZ = p.Sim.RouteZ - 18f;
                var allBoxes = UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None);
                var walls = allBoxes.Where(c => c != null && c.enabled && c.gameObject.activeInHierarchy &&
                    c.gameObject.name == "RearBuildingWall" && Mathf.Abs(c.bounds.center.z - expectedZ) < 5f).ToArray();
                var decks = allBoxes.Where(c => c != null && c.enabled && c.gameObject.activeInHierarchy &&
                    c.gameObject.name == "Deck" && Mathf.Abs(c.bounds.center.z - expectedZ) < 5f).ToArray();
                Require(walls.Length >= 2 && decks.Length >= 2,
                    $"Round20 Wall/Deck expected >=2 active RearBuildingWall and Deck BoxColliders near z={expectedZ:F1}, found walls={walls.Length}, decks={decks.Length}.");

                var wallCol = walls[0];
                var deckCol = decks.FirstOrDefault(d => d.transform.parent == wallCol.transform.parent) ?? decks[0];
                Require(Mathf.Abs(deckCol.bounds.max.y - 3.8f) < 0.05f,
                    $"Round20 Deck top Y={deckCol.bounds.max.y:F3} does not match expected 3.8m.");

                // 1. Two-sided closest Raycast on RearBuildingWall (below wall top) and unobstructed pass above wall.
                Vector3 wallCenter = wallCol.bounds.center;
                Vector3 frontOrigin = new Vector3(wallCenter.x, wallCenter.y, wallCol.bounds.max.z + 2.0f);
                Vector3 backOrigin = new Vector3(wallCenter.x, wallCenter.y, wallCol.bounds.min.z - 2.0f);
                Require(Physics.Raycast(frontOrigin, Vector3.back, out RaycastHit frontHit, 4.0f) && frontHit.collider == wallCol,
                    $"Round20 RearBuildingWall front-side raycast did not hit wall as closest collider (hit='{(frontHit.collider != null ? frontHit.collider.name : "none")}').");
                Require(Physics.Raycast(backOrigin, Vector3.forward, out RaycastHit backHit, 4.0f) && backHit.collider == wallCol,
                    $"Round20 RearBuildingWall back-side raycast did not hit wall as closest collider (hit='{(backHit.collider != null ? backHit.collider.name : "none")}').");

                float aboveWallY = deckCol.bounds.max.y + 1.0f;
                Vector3 aboveOrigin = new Vector3(wallCenter.x, aboveWallY, wallCol.bounds.max.z + 2.0f);
                bool hitWallAbove = Physics.Raycast(aboveOrigin, Vector3.back, out RaycastHit aboveHit, 4.0f) && aboveHit.collider == wallCol;
                Require(!hitWallAbove,
                    $"Round20 RearBuildingWall blocked raycast above deck at y={aboveWallY:F2} (hit='{aboveHit.collider?.name}').");

                // 2. Real ResolveShot: enable ONLY behindTarget first so frontTarget can never mask RearBuildingWall;
                //    then disable behindTarget and enable frontTarget to verify unobstructed front hit.
                Vector3 behindPos = new Vector3(wallCenter.x, wallCenter.y, wallCol.bounds.min.z - 1.2f);
                Vector3 frontPos = new Vector3(wallCenter.x, wallCenter.y, wallCol.bounds.max.z + 1.2f);

                behindTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
                behindTarget.name = "QA_WallBehindTarget";
                behindTarget.transform.position = behindPos;
                behindTarget.transform.localScale = Vector3.one * 0.6f;
                Physics.SyncTransforms();

                var behindPose = AimPoseForPoint(p, behindPos);
                var behindShot = InvokePlayer(p, "ResolveShot", behindPose);
                bool behindHasHit = ShotValue<bool>(behindShot, "HasHit");
                RaycastHit behindRayHit = behindHasHit ? ShotValue<RaycastHit>(behindShot, "Hit") : default;
                Collider behindHitCol = behindHasHit ? behindRayHit.collider : null;
                Require(behindHasHit && behindHitCol == wallCol,
                    $"Round20 ResolveShot toward behindTarget did not hit RearBuildingWall as closest collider (hasHit={behindHasHit}, hit='{(behindHitCol != null ? behindHitCol.name : "none")}', dist={behindRayHit.distance:F2}, hitPt={behindRayHit.point}, rayOrigin={behindPose.position}, target={behindPos}, AimBlocked={p.AimBlocked}).");

                behindTarget.SetActive(false);
                frontTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
                frontTarget.name = "QA_WallFrontTarget";
                frontTarget.transform.position = frontPos;
                frontTarget.transform.localScale = Vector3.one * 0.6f;
                Physics.SyncTransforms();

                var frontPose = AimPoseForPoint(p, frontPos);
                var frontShot = InvokePlayer(p, "ResolveShot", frontPose);
                bool frontHasHit = ShotValue<bool>(frontShot, "HasHit");
                RaycastHit frontRayHit = frontHasHit ? ShotValue<RaycastHit>(frontShot, "Hit") : default;
                Collider frontHitCol = frontHasHit ? frontRayHit.collider : null;
                Require(frontHasHit && frontHitCol != null && frontHitCol.gameObject == frontTarget,
                    $"Round20 ResolveShot failed to hit frontTarget as closest collider in front of RearBuildingWall (hasHit={frontHasHit}, hit='{(frontHitCol != null ? frontHitCol.name : "none")}', dist={frontRayHit.distance:F2}, hitPt={frontRayHit.point}, rayOrigin={frontPose.position}, target={frontPos}, AimBlocked={p.AimBlocked}).");

                // 3. Planned elevated platform stance geometry (CoverPosition) Deck(3.8m) support & player LoS
                //    (active elevated enemy live Pos boot/landing geometry is covered separately by CheckRound20BootAndBladeGeometry).
                var elevated = p.Sim.Enemies.FirstOrDefault(e => e.Wave == 1 && e.CoverPosition.y > 3.0f);
                Require(elevated != null, "Round20 Wall/Deck planned elevated enemy CoverPosition not found on Stage 14 Beat 1.");
                Vector3 plannedStancePos = elevated.CoverPosition;
                var supportDeck = decks.FirstOrDefault(d =>
                    plannedStancePos.x >= d.bounds.min.x - 0.05f && plannedStancePos.x <= d.bounds.max.x + 0.05f &&
                    plannedStancePos.z >= d.bounds.min.z - 0.05f && plannedStancePos.z <= d.bounds.max.z + 0.05f);
                Require(supportDeck != null,
                    $"Round20 planned elevated stance CoverPosition={plannedStancePos} lies outside all Deck bounds.");
                Require(Physics.Raycast(new Vector3(plannedStancePos.x, plannedStancePos.y + 0.6f, plannedStancePos.z), Vector3.down, out RaycastHit deckSupportHit, 1.5f) &&
                    deckSupportHit.collider == supportDeck && Mathf.Abs(deckSupportHit.point.y - 3.8f) < 0.05f,
                    $"Round20 planned elevated stance lacks physical Deck support at 3.8m (hit='{(deckSupportHit.collider != null ? deckSupportHit.collider.name : "none")}', y={deckSupportHit.point.y:F3}).");

                Vector3 plannedEye = new Vector3(plannedStancePos.x, plannedStancePos.y + 1.45f, plannedStancePos.z);
                Vector3 toPlayer = p.HeadCamera.position - plannedEye;
                bool losBlockedByWall = Physics.Raycast(plannedEye, toPlayer.normalized, out RaycastHit losHit, toPlayer.magnitude) &&
                    losHit.collider != null && losHit.collider.gameObject.name == "RearBuildingWall";
                Require(!losBlockedByWall,
                    $"Round20 planned elevated stance LoS to player is sealed off by RearBuildingWall (hit='{losHit.collider?.name}', dist={losHit.distance:F2}).");

                Note($"PASS Round20 RearBuildingWall 双向阻挡/分步单目标 ResolveShot(behindHit='{behindHitCol.name}'@{behindRayHit.distance:F2}m, frontHit='{frontHitCol.name}'@{frontRayHit.distance:F2}m) 与计划平台站位几何 Deck(3.8m) 支撑回归：walls={walls.Length}, decks={decks.Length}, deckTopY={supportDeck.bounds.max.y:F3}, plannedSupportY={deckSupportHit.point.y:F3}（活跃高台兵靴底/落地已由 Boot 专项实跑覆盖）。");
            }
            finally
            {
                if (behindTarget != null) UnityEngine.Object.Destroy(behindTarget);
                if (frontTarget != null) UnityEngine.Object.Destroy(frontTarget);
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound20SafetyHudStates(VRPlayerController p)
        {
            float savedTimeScale = Time.timeScale;
            var drivers = UnityEngine.Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            var hud = p.GetComponent<ShanghaiVRHud>();
            Require(hud != null, "Round20 SafetyHUD ShanghaiVRHud component missing.");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var pauseForSafety = typeof(VRPlayerController).GetMethod("PauseForSafety", flags);
            var safetyReasonField = typeof(VRPlayerController).GetField("_safetyReason", flags);
            var safetyPausedProp = typeof(VRPlayerController).GetProperty("SafetyPaused", BindingFlags.Instance | BindingFlags.Public);
            var safetyTextField = typeof(ShanghaiVRHud).GetField("_safety", flags);
            var actionTextField = typeof(ShanghaiVRHud).GetField("_action", flags);
            var refreshMenuMethod = typeof(ShanghaiVRHud).GetMethod("RefreshMenu", flags);
            Require(pauseForSafety != null && safetyReasonField != null && safetyPausedProp != null &&
                safetyTextField != null && actionTextField != null && refreshMenuMethod != null,
                "Round20 SafetyHUD reflection handles missing.");

            void VerifyBothSafetyStates(string phaseLabel, string expectedActionKey)
            {
                // State 1: Missing tracking sample (real PauseForSafety with non-empty reason).
                const string missingReason = "头显追踪暂不可用，请检查周围光线。";
                pauseForSafety.Invoke(p, new object[] { missingReason });
                refreshMenuMethod.Invoke(hud, new object[] { p.Sim });
                var safetyText = ((Text)safetyTextField.GetValue(hud)).text;
                var actionText = ((Text)actionTextField.GetValue(hud)).text;
                Require(p.SafetyPaused && p.SafetyMessage == missingReason && safetyText == missingReason,
                    $"Round20 SafetyHUD [{phaseLabel}] missing-tracking safety line mismatch (paused={p.SafetyPaused}, msg='{p.SafetyMessage}', hud='{safetyText}').");
                Require(actionText.Contains("恢复头显与双手柄追踪") && !actionText.Contains("追踪已恢复") && actionText.Contains(expectedActionKey),
                    $"Round20 SafetyHUD [{phaseLabel}] missing-tracking action line invalid (action='{actionText}').");

                // State 2: Tracking recovered, still waiting for key release (_safetyReason empty, SafetyPaused true).
                safetyReasonField.SetValue(p, string.Empty);
                refreshMenuMethod.Invoke(hud, new object[] { p.Sim });
                safetyText = ((Text)safetyTextField.GetValue(hud)).text;
                actionText = ((Text)actionTextField.GetValue(hud)).text;
                Require(p.SafetyPaused && p.SafetyMessage.StartsWith("追踪已恢复") && safetyText == p.SafetyMessage,
                    $"Round20 SafetyHUD [{phaseLabel}] recovered safety line mismatch (paused={p.SafetyPaused}, msg='{p.SafetyMessage}', hud='{safetyText}').");
                Require(actionText.Contains("追踪已恢复") && !actionText.Contains("恢复头显与双手柄追踪") && actionText.Contains(expectedActionKey),
                    $"Round20 SafetyHUD [{phaseLabel}] recovered action line contradicted SafetyMessage (action='{actionText}').");
            }

            try
            {
                Time.timeScale = 1f;
                // 1. Ready phase
                p.StartNewCampaign();
                p.QuitGame();
                yield return null;
                Require(p.Sim.Phase == GamePhase.Ready, $"Round20 SafetyHUD expected Ready phase, got {p.Sim.Phase}.");
                VerifyBothSafetyStates("Ready", "A/X");

                // Clear safety before entering Playing -> Paused
                safetyReasonField.SetValue(p, string.Empty);
                safetyPausedProp.SetValue(p, false);
                SelectFixtureMission(p, 0);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Round20 SafetyHUD transition timed out.");
                    yield return null;
                }
                p.TogglePause();
                yield return null;
                Require(p.Sim.Phase == GamePhase.Paused, $"Round20 SafetyHUD expected Paused phase, got {p.Sim.Phase}.");
                VerifyBothSafetyStates("Paused", "B/Y");

                Note("PASS Round20 V08 安全暂停 HUD 两态（缺样态与追踪恢复待松键态）在 Ready/Paused 下文案一致、无同屏矛盾。");
            }
            finally
            {
                safetyReasonField.SetValue(p, string.Empty);
                safetyPausedProp.SetValue(p, false);
                if (p.Sim != null) refreshMenuMethod.Invoke(hud, new object[] { p.Sim });
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound20MergedWeaponHud(VRPlayerController p)
        {
            float savedTimeScale = Time.timeScale;
            var drivers = UnityEngine.Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            var hud = p.GetComponent<ShanghaiVRHud>();
            Require(hud != null, "Round20 MergedHUD ShanghaiVRHud component missing.");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var wristField = typeof(ShanghaiVRHud).GetField("_wrist", flags);
            var frameField = typeof(ShanghaiVRHud).GetField("_weaponFrame", flags);
            var titleField = typeof(ShanghaiVRHud).GetField("_weaponTitle", flags);
            var ammoField = typeof(ShanghaiVRHud).GetField("_ammoText", flags);
            var reserveField = typeof(ShanghaiVRHud).GetField("_reserveText", flags);
            var capacityField = typeof(ShanghaiVRHud).GetField("_capacityText", flags);
            var healthTextField = typeof(ShanghaiVRHud).GetField("_healthText", flags);
            var healthBarField = typeof(ShanghaiVRHud).GetField("_health", flags);
            var reloadTextField = typeof(ShanghaiVRHud).GetField("_reloadText", flags);
            var reloadBarField = typeof(ShanghaiVRHud).GetField("_reload", flags);
            var refreshWeaponMethod = typeof(ShanghaiVRHud).GetMethod("RefreshWeapon", flags);
            var dangerColor = (Color)typeof(ShanghaiVRHud).GetField("Danger", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var brassColor = (Color)typeof(ShanghaiVRHud).GetField("AgedBrass", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var goldColor = (Color)typeof(ShanghaiVRHud).GetField("Gold", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Require(wristField != null && frameField != null && titleField != null && ammoField != null &&
                reserveField != null && capacityField != null && healthTextField != null && healthBarField != null &&
                reloadTextField != null && reloadBarField != null && refreshWeaponMethod != null,
                "Round20 MergedHUD reflection handles missing.");

            Rect LocalRectInWrist(RectTransform rt, RectTransform wristRect)
            {
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
                float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 lp = wristRect.InverseTransformPoint(corners[i]);
                    if (lp.x < minX) minX = lp.x;
                    if (lp.y < minY) minY = lp.y;
                    if (lp.x > maxX) maxX = lp.x;
                    if (lp.y > maxY) maxY = lp.y;
                }
                return Rect.MinMaxRect(minX, minY, maxX, maxY);
            }

            bool ColorClose(Color a, Color b) =>
                Mathf.Abs(a.r - b.r) < 0.03f && Mathf.Abs(a.g - b.g) < 0.03f && Mathf.Abs(a.b - b.b) < 0.03f;

            try
            {
                Time.timeScale = 1f;
                // Stage 14 Beat 0 has Pistol, Rifle (98k), and Camera all legitimately available.
                SelectFixtureMission(p, 14);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Round20 MergedHUD transition timed out.");
                    yield return null;
                }
                yield return null;

                var wrist = (Canvas)wristField.GetValue(hud);
                var wristRt = (RectTransform)wrist.transform;
                var frame = (Image)frameField.GetValue(hud);
                var bgTransform = wrist.transform.Find("Weapon Background");
                var healthTrackTransform = wrist.transform.Find("Health Track");
                Require(wrist != null && wrist.gameObject.activeInHierarchy && frame != null && bgTransform != null && healthTrackTransform != null,
                    "Round20 MergedHUD Weapon Frame / Weapon Background / Health Track missing or inactive.");

                var titleTxt = (Text)titleField.GetValue(hud);
                var ammoTxt = (Text)ammoField.GetValue(hud);
                var reserveTxt = (Text)reserveField.GetValue(hud);
                var capacityTxt = (Text)capacityField.GetValue(hud);
                var healthTxt = (Text)healthTextField.GetValue(hud);
                var healthBar = (Image)healthBarField.GetValue(hud);
                var reloadTxt = (Text)reloadTextField.GetValue(hud);
                var reloadBar = (Image)reloadBarField.GetValue(hud);

                void AssertMergedGeometry(string stateLabel)
                {
                    refreshWeaponMethod.Invoke(hud, new object[] { p.Sim });
                    Canvas.ForceUpdateCanvases();
                    Rect frameRect = LocalRectInWrist(frame.rectTransform, wristRt);
                    Rect bgRect = LocalRectInWrist((RectTransform)bgTransform, wristRt);
                    Require(bgRect.xMin > frameRect.xMin + 0.5f && bgRect.xMax < frameRect.xMax - 0.5f &&
                        bgRect.yMin > frameRect.yMin + 0.5f && bgRect.yMax < frameRect.yMax - 0.5f,
                        $"Round20 MergedHUD [{stateLabel}] Weapon Background is not cleanly inset inside closed Weapon Frame (bg={bgRect}, frame={frameRect}).");

                    var rects = new (string name, RectTransform rt)[]
                    {
                        ("Equipment", titleTxt.rectTransform),
                        ("Ammo", ammoTxt.rectTransform),
                        ("Reserve", reserveTxt.rectTransform),
                        ("Capacity", capacityTxt.rectTransform),
                        ("HealthValue", healthTxt.rectTransform),
                        ("HealthTrack", (RectTransform)healthTrackTransform),
                        ("ReloadState", reloadTxt.rectTransform)
                    };
                    var localRects = new Rect[rects.Length];
                    for (int i = 0; i < rects.Length; i++)
                    {
                        Require(rects[i].rt.IsChildOf(wrist.transform), $"Round20 MergedHUD [{stateLabel}] {rects[i].name} not child of Weapon HUD.");
                        localRects[i] = LocalRectInWrist(rects[i].rt, wristRt);
                        Require(localRects[i].xMin >= bgRect.xMin - 0.5f && localRects[i].xMax <= bgRect.xMax + 0.5f &&
                            localRects[i].yMin >= bgRect.yMin - 0.5f && localRects[i].yMax <= bgRect.yMax + 0.5f,
                            $"Round20 MergedHUD [{stateLabel}] {rects[i].name} rect {localRects[i]} overflows Weapon Background {bgRect}.");
                    }
                    for (int i = 0; i < localRects.Length; i++)
                    for (int j = i + 1; j < localRects.Length; j++)
                    {
                        Require(!localRects[i].Overlaps(localRects[j]),
                            $"Round20 MergedHUD [{stateLabel}] {rects[i].name} ({localRects[i]}) overlaps {rects[j].name} ({localRects[j]}).");
                    }
                    var bgImage = bgTransform.GetComponent<Image>();
                    Require(bgImage != null && bgImage.color.a >= 0.90f,
                        $"Round20 MergedHUD [{stateLabel}] Weapon Background alpha too low ({(bgImage != null ? bgImage.color.a : -1f):F2}); inner plaque must be near-opaque dark ink.");
                    // Verify ALL key text labels (including long titles and bottom live status) do not wrap or overflow their boxes.
                    foreach (var pair in new[] { ("Equipment", titleTxt), ("Ammo", ammoTxt), ("HealthValue", healthTxt), ("Reserve", reserveTxt), ("Capacity", capacityTxt), ("ReloadState", reloadTxt) })
                    {
                        float pw = pair.Item2.preferredWidth;
                        float ph = pair.Item2.preferredHeight;
                        Rect r = pair.Item2.rectTransform.rect;
                        Require(pw <= r.width + 1.5f && ph <= r.height + 1.5f,
                            $"Round20 MergedHUD [{stateLabel}] {pair.Item1} text '{pair.Item2.text}' overflows box (pref={pw:F1}x{ph:F1}, rect={r.width:F1}x{r.height:F1}).");
                    }
                }

                // Physical world size bounds check.
                var worldCorners = new Vector3[4];
                frame.rectTransform.GetWorldCorners(worldCorners);
                float physW = Vector3.Distance(worldCorners[0], worldCorners[3]);
                float physH = Vector3.Distance(worldCorners[0], worldCorners[1]);
                Require(physW >= 0.06f && physW <= 0.22f && physH >= 0.04f && physH <= 0.14f,
                    $"Round20 MergedHUD physical size out of range (w={physW:F4}m, h={physH:F4}m).");

                // 1. Normal full health + full ammo (Pistol)
                if (p.Sim.Equipment != EquipmentType.Pistol) Require(p.Sim.Equip(EquipmentType.Pistol), "Round20 MergedHUD failed to equip Pistol.");
                p.Sim.Health = 100;
                AssertMergedGeometry("Normal");
                Require(ammoTxt.text == p.Sim.Ammo.ToString("00") && healthTxt.text == "生命 100" &&
                    ColorClose(frame.color, brassColor) && ColorClose(healthBar.color, goldColor),
                    $"Round20 MergedHUD Normal state invalid (ammo='{ammoTxt.text}', health='{healthTxt.text}').");

                // 2. Low health via real ApplyPlayerDamage(75) -> Health 25
                p.Sim.ApplyPlayerDamage(75);
                AssertMergedGeometry("LowHealth");
                Require(p.Sim.Health == 25 && healthTxt.text == "生命 25" &&
                    ColorClose(healthBar.color, dangerColor) && ColorClose(healthTxt.color, dangerColor) && ColorClose(frame.color, dangerColor),
                    $"Round20 MergedHUD LowHealth state did not highlight bar/text/frame in Danger (hp={p.Sim.Health}, text='{healthTxt.text}').");
                p.Sim.Health = 100;

                // 3. Empty ammo via real TryShoot -> 4. Real RequestReload (distinguish independent empty vs auto-reload truthfully)
                float emptyDeadline = Time.realtimeSinceStartup + 12f;
                int guard = 0;
                while (p.Sim.Ammo > 0 && guard < 20 && Time.realtimeSinceStartup < emptyDeadline)
                {
                    if (p.Sim.Health < 50) p.Sim.Health = 100;
                    if (p.Sim.Cooldown <= 0f && p.Sim.ReloadLeft <= 0f)
                    {
                        guard++;
                        p.Sim.TryShoot(null, false, out _, out _, out _);
                    }
                    if (p.Sim.Ammo > 0) yield return null;
                }
                Require(p.Sim.Ammo == 0, $"Round20 MergedHUD failed to empty Pistol via real TryShoot (ammo={p.Sim.Ammo}).");
                bool independentEmptyObserved = false;
                if (p.Sim.ReloadLeft <= 0f)
                {
                    independentEmptyObserved = true;
                    AssertMergedGeometry("EmptyAmmo");
                    Require(ammoTxt.text == "00" && ColorClose(ammoTxt.color, dangerColor),
                        $"Round20 MergedHUD EmptyAmmo state invalid (ammo='{ammoTxt.text}').");
                    Require(p.Sim.RequestReload(), "Round20 MergedHUD RequestReload failed from empty mag.");
                }
                Require(p.Sim.ReloadLeft > 0f, "Round20 MergedHUD ReloadLeft not active during reload check.");
                AssertMergedGeometry("Reloading");
                Require(reloadTxt.text.Contains("装填中") && ColorClose(reloadBar.color, goldColor),
                    $"Round20 MergedHUD Reloading state invalid (reloadText='{reloadTxt.text}').");

                // 5. Rifle (98k)
                Require(p.Sim.Equip(EquipmentType.Rifle), "Round20 MergedHUD failed to equip Rifle.");
                AssertMergedGeometry("Rifle");
                Require(titleTxt.text.Contains(p.Sim.CurrentWeapon.Name), $"Round20 MergedHUD Rifle title mismatch ('{titleTxt.text}').");

                // 6. Camera (ready + photo advancing state)
                Require(p.Sim.Equip(EquipmentType.Camera), "Round20 MergedHUD failed to equip Camera.");
                AssertMergedGeometry("CameraReady");
                Require(ammoTxt.text == "就绪" || ammoTxt.text == "过片", $"Round20 MergedHUD Camera ammo label invalid ('{ammoTxt.text}').");
                if (p.Sim.PhotoLeft <= 0f)
                {
                    p.Sim.TryShoot(null, false, out _, out _, out _);
                    if (p.Sim.PhotoLeft > 0f)
                    {
                        AssertMergedGeometry("CameraAdvancing");
                        Require(ammoTxt.text == "过片" && reloadTxt.text.Contains("过片中"),
                            $"Round20 MergedHUD Camera advancing state invalid (ammo='{ammoTxt.text}', status='{reloadTxt.text}').");
                    }
                }

                string emptySummary = independentEmptyObserved ? "独立空弹+真实装填" : "空弹后自动装填(未出现独立非装填空弹态)";
                Note($"PASS Round20 血量+剩余弹数一体化随枪状态牌回归：phys={physW:F3}x{physH:F3}m，不透明深色内牌+闭合铜框，{emptySummary}及正常/低血/步枪/相机全文本无重叠无溢出（桌面PlayMode状态验证，非真机采样）。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
                p.StartNewCampaign();
                p.QuitGame();
            }
        }

        private static IEnumerable CheckRound21GameplayAndHud(VRPlayerController p)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.NonPublic;
            var playerField = typeof(ShanghaiVRHud).GetField("_player", flags);
            var statusHudField = typeof(ShanghaiVRHud).GetField("_statusHud", flags);
            var feedbackField = typeof(ShanghaiVRHud).GetField("_feedback", flags);
            var feedbackGroupField = typeof(ShanghaiVRHud).GetField("_feedbackGroup", flags);
            var objectiveField = typeof(ShanghaiVRHud).GetField("_objectiveText", flags);
            var toastField = typeof(ShanghaiVRHud).GetField("_toast", flags);
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            var noticeMethod = typeof(ShanghaiVRHud).GetMethod("Notice", flags);
            var observeMethod = typeof(ShanghaiVRHud).GetMethod("ObserveFeedback", flags);
            var dangerField = typeof(ShanghaiVRHud).GetField("Danger", staticFlags);
            Require(hud != null && playerField != null && statusHudField != null && feedbackField != null &&
                feedbackGroupField != null && objectiveField != null && toastField != null &&
                appFocusedField != null && appPausedField != null && onFocus != null && onPause != null &&
                noticeMethod != null && observeMethod != null && dangerField != null,
                "Round 21 PlayMode HUD reflection hooks are missing.");
            Require(ReferenceEquals(playerField.GetValue(hud), p),
                "Round 21 PlayMode HUD must be bound to the active VRPlayerController instance.");

            var statusHud = statusHudField.GetValue(hud) as Canvas;
            var feedback = feedbackField.GetValue(hud) as Canvas;
            var feedbackGroup = feedbackGroupField.GetValue(hud) as CanvasGroup;
            var objectiveTxt = objectiveField.GetValue(hud) as Text;
            var toast = toastField.GetValue(hud) as Text;
            Color dangerColor = (Color)dangerField.GetValue(null);
            Require(statusHud != null && feedback != null && feedbackGroup != null && objectiveTxt != null && toast != null,
                "Round 21 PlayMode HUD UI references are missing.");

            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            float savedScale = Time.timeScale;
            try
            {
                Time.timeScale = 1f;
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });

                // 1. N02: Stage 0 Beat 1 supply + segment/squad progress coexistence, then supply-collected cleanup.
                SelectFixtureMission(p, 0);
                while (p.RouteEncounter.Transitioning) yield return null;
                // Advance from Beat 0 to Beat 1 cleanly.
                for (int i = 0; i < p.Sim.Enemies.Count; i++)
                {
                    var e = p.Sim.Enemies[i];
                    if (e.Wave == 0) { e.Dead = true; e.Active = false; e.Hp = 0; e.Moving = false; e.Warning = 0f; }
                }
                for (int f = 0; f < 160 && (p.Sim.RouteIndex < 1 || p.RouteEncounter.Transitioning); f++)
                {
                    p.Sim.Step(0.05f);
                    yield return null;
                }
                Require(p.Sim.RouteIndex == 1 && !p.Sim.SupplyCollected,
                    $"Round21 N02 setup must reach Stage 0 Beat 1 with supply uncollected (route={p.Sim.RouteIndex}, supply={p.Sim.SupplyCollected}).");
                // Wait real unscaled frames past ShanghaiVRHud.TextRefreshSeconds (0.1s) so LateUpdate refreshes LiveObjective naturally.
                float waitUntil = Time.unscaledTime + 0.16f;
                while (Time.unscaledTime < waitUntil) yield return null;
                string objBefore = objectiveTxt.text ?? string.Empty;
                Require(objBefore.Contains("本段") && objBefore.Contains("/14") && objBefore.Contains("增援") && objBefore.Contains("可取补给"),
                    $"Round21 N02 HUD must show Beat 1 segment progress + squad + supply together before pickup (got '{objBefore}').");
                p.Sim.CollectSupply();
                waitUntil = Time.unscaledTime + 0.16f;
                while (Time.unscaledTime < waitUntil) yield return null;
                string objAfter = objectiveTxt.text ?? string.Empty;
                Require(objAfter.Contains("守住本段") && objAfter.Contains("/14") && objAfter.Contains("增援") && !objAfter.Contains("可取补给"),
                    $"Round21 N02 HUD must clear supply prompt and retain Beat 1 progress after pickup (got '{objAfter}').");

                // 2. N01: Squad arrival notice in ObserveFeedback when SquadIndex advances from 0 to 1.
                Require(p.Sim.SquadIndex == 0 && p.Sim.SquadCount >= 2,
                    $"Round21 N01 setup requires Squad 0 of >=2 squads (idx={p.Sim.SquadIndex}, cnt={p.Sim.SquadCount}).");
                for (int i = 0; i < p.Sim.Enemies.Count; i++)
                {
                    var e = p.Sim.Enemies[i];
                    if (e.Wave == 1 && e.Squad == 0) { e.Dead = true; e.Active = false; e.Hp = 0; e.Moving = false; e.Warning = 0f; }
                }
                p.Sim.Step(0.05f);
                Require(p.Sim.SquadIndex == 1, $"Round21 N01 clearing Squad 0 must open Squad 1 (got {p.Sim.SquadIndex}).");
                observeMethod.Invoke(hud, null);
                yield return null;
                Require(feedback.gameObject.activeInHierarchy && feedback.enabled &&
                    (toast.text ?? string.Empty).Contains($"第 2/{p.Sim.SquadCount} 批增援到达"),
                    $"Round21 N01 squad arrival notice missing or wrong (active={feedback.gameObject.activeInHierarchy}, enabled={feedback.enabled}, toast='{toast.text}').");

                // 3. New Round 21 tactical feedback notices + Priority-3 danger preemption.
                var beat1Enemies = p.Sim.Enemies.FindAll(e => e.Wave == 1 && !e.Removed);
                Require(beat1Enemies.Count >= 4, $"Round21 tactical notice check needs >=4 remaining Beat 1 enemies (got {beat1Enemies.Count}).");
                var eInt = beat1Enemies[0]; eInt.Active = true; eInt.Role = EnemyRole.Grenadier; eInt.Hp = 2; eInt.Warning = 0.65f;
                p.Sim.Equip(EquipmentType.Pistol);
                for (int s = 0; s < 20 && p.Sim.Cooldown > 0f; s++) p.Sim.Step(0.05f);
                Require(p.Sim.TryShoot(eInt.Id, true, out _, out bool killedInt, out _) && killedInt,
                    "Round21 PlayMode tactical interrupt shot must kill warning grenadier.");
                observeMethod.Invoke(hud, null);
                yield return null;
                Require((toast.text ?? string.Empty).Contains("精准打断 +50分"),
                    $"Round21 tactical interrupt notice mismatch (got '{toast.text}').");

                var eB0 = beat1Enemies[1]; var eB1 = beat1Enemies[2];
                eB0.Active = eB1.Active = true; eB0.Hp = eB1.Hp = 2;
                eB0.Pos = new Vector3(-1.9f, 0f, p.Sim.RouteZ - 13.6f);
                eB1.Pos = new Vector3(-1.3f, 0f, p.Sim.RouteZ - 13.6f);
                Require(p.Sim.ApplyExplosion(new Vector3(-1.9f, 0.49f, p.Sim.RouteZ - 13.6f), 6f, 18, new[] { eB0.Id, eB1.Id }),
                    "Round21 PlayMode multi-kill blast must register.");
                observeMethod.Invoke(hud, null);
                yield return null;
                Require((toast.text ?? string.Empty).Contains("爆炸多杀 ×2！") &&
                    (p.Sim.LastBlastHeal > 0 ? toast.text.Contains($"+{p.Sim.LastBlastHeal} HP") : !toast.text.Contains("HP")),
                    $"Round21 multi-kill blast notice mismatch (heal={p.Sim.LastBlastHeal}, got '{toast.text}').");

                // 3b. Precision refund +1 stays visible under active Priority-2 notice and preserves +1 with Combo >= 2.
                var eRef = beat1Enemies[3];
                eRef.Active = true; eRef.Role = EnemyRole.Rifleman; eRef.Hp = 2; eRef.Warning = 0f;
                p.Sim.Equip(EquipmentType.Pistol);
                for (int s = 0; s < 20 && p.Sim.Cooldown > 0f; s++) p.Sim.Step(0.05f);
                int refBefore = p.Sim.PrecisionRefunds;
                Require(p.Sim.TryShoot(eRef.Id, true, out _, out bool killedRef, out _) && killedRef && p.Sim.PrecisionRefunds > refBefore,
                    "Round21 PlayMode precision refund shot must refund one round.");
                observeMethod.Invoke(hud, null);
                yield return null;
                Require((toast.text ?? string.Empty).Contains("爆头回弹 +1"),
                    $"Round21 precision refund notice must stay visible and keep '+1' (got '{toast.text}').");

                // 3c. Officer rally -> broken reverse confirmation notice.
                var offCheck = beat1Enemies.Find(e => !e.Removed && e.Id != eInt.Id && e.Id != eB0.Id && e.Id != eB1.Id && e.Id != eRef.Id);
                if (offCheck != null)
                {
                    offCheck.Active = true; offCheck.Role = EnemyRole.Officer; offCheck.Suppression = 0f; offCheck.Warning = 0f;
                    p.Sim.Step(0.05f);
                    observeMethod.Invoke(hud, null);
                    yield return null;
                    Require(p.Sim.OfficerRallying && (toast.text ?? string.Empty).Contains("敌军官指挥中"),
                        $"Round21 officer rally notice missing (rally={p.Sim.OfficerRallying}, toast='{toast.text}').");
                    offCheck.Suppression = 0.85f;
                    p.Sim.Step(0.05f);
                    observeMethod.Invoke(hud, null);
                    yield return null;
                    Require(!p.Sim.OfficerRallying && (toast.text ?? string.Empty).Contains("敌军官指挥已瓦解"),
                        $"Round21 officer rally-broken notice missing (rally={p.Sim.OfficerRallying}, toast='{toast.text}').");
                }

                // 3d. Settlement ResultLine includes tactical counters & stays inside 880x78 box.
                var resultMethod = typeof(ShanghaiVRHud).GetMethod("ResultLine", staticFlags);
                Require(resultMethod != null, "Round21 PlayMode ResultLine reflection hook missing.");
                string resLine = resultMethod.Invoke(null, new object[] { p.Sim }) as string ?? string.Empty;
                Require(resLine.Contains("回弹 ") && resLine.Contains("打断 ") && resLine.Contains("多杀 "),
                    $"Round21 settlement ResultLine must include tactical counters (got '{resLine}').");
                string badges = p.Sim.ReplayBadges();
                Require(badges.Contains("破局") || badges.Contains("神准") || badges.Contains("稳守"),
                    $"Round22 ReplayBadges should reflect achieved tactical state (got '{badges}').");

                // 3d-2. Explicit TextGenerator overflow check for settlement _stats under worst-case numbers + 3 badges.
                var statsField = typeof(ShanghaiVRHud).GetField("_stats", flags);
                var statsTxt = statsField?.GetValue(hud) as Text;
                Require(statsTxt != null, "Round22 PlayMode _stats reflection hook missing.");
                var settleGen = new TextGenerator();
                int savedFont = statsTxt.fontSize;
                Vector2 savedSize = statsTxt.rectTransform.sizeDelta;
                statsTxt.fontSize = 18;
                statsTxt.rectTransform.sizeDelta = new Vector2(880f, 78f);
                string worstCase = "已完成 16/16 关 · 进度 100%\n分数 99999 · 击倒 999 · 拍摄 99 · 命中率 100%\n回弹 999 · 打断 99 · 多杀 99 · [神准 破局 稳守]";
                var settleSettings = statsTxt.GetGenerationSettings(new Vector2(880f, 78f));
                float maxLineW = 0f;
                foreach (var ln in worstCase.Split('\n'))
                    maxLineW = Mathf.Max(maxLineW, settleGen.GetPreferredWidth(ln, settleSettings));
                float totalH = settleGen.GetPreferredHeight(worstCase, settleSettings);
                statsTxt.fontSize = savedFont;
                statsTxt.rectTransform.sizeDelta = savedSize;
                Require(maxLineW <= 860f && totalH <= 78f,
                    $"Round22 settlement _stats worst-case overflow (maxLineW={maxLineW}, totalH={totalH}).");

                // 3d-3. Explicit 3-tier LastBlastHeal honesty check (100->0, 97->3, 80->5) WITH isolated fresh GameSimulation per tier + real HUD ObserveFeedback toast verification.
                var simProp = typeof(VRPlayerController).GetProperty("Sim", BindingFlags.Instance | BindingFlags.Public);
                var twoHandProp = typeof(VRPlayerController).GetProperty("TwoHandStabilized", BindingFlags.Instance | BindingFlags.Public);
                var observedField = typeof(ShanghaiVRHud).GetField("_observed", flags);
                var stageField = typeof(ShanghaiVRHud).GetField("_stage", flags);
                var routeField = typeof(ShanghaiVRHud).GetField("_route", flags);
                var elapsedField = typeof(ShanghaiVRHud).GetField("_elapsed", flags);
                var stageTimeField = typeof(ShanghaiVRHud).GetField("_stageTime", flags);
                var phaseField = typeof(ShanghaiVRHud).GetField("_phase", flags);
                var multiField = typeof(ShanghaiVRHud).GetField("_multiKillBlasts", flags);
                var healthValField = typeof(ShanghaiVRHud).GetField("_healthValue", flags);
                var toastUntilField = typeof(ShanghaiVRHud).GetField("_toastUntil", flags);
                var noticePriorityField = typeof(ShanghaiVRHud).GetField("_noticePriority", flags);
                var noticeTextField = typeof(ShanghaiVRHud).GetField("_notice", flags);
                var carBlastEventsField = typeof(ShanghaiVRHud).GetField("_carBlastEvents", flags);
                var carBlastPendingField = typeof(ShanghaiVRHud).GetField("_carBlastPendingToast", flags);
                var carBlastPendingCountField = typeof(ShanghaiVRHud).GetField("_carBlastPendingCount", flags);
                var stage7BrokenField = typeof(ShanghaiVRHud).GetField("_stage7EscortBrokenNoticed", flags);
                var stage7PendingField = typeof(ShanghaiVRHud).GetField("_stage7EscortPendingToast", flags);
                var twoHandNoticedField = typeof(ShanghaiVRHud).GetField("_twoHandNoticed", flags);
                var shotsField = typeof(ShanghaiVRHud).GetField("_shots", flags);
                var hitsField = typeof(ShanghaiVRHud).GetField("_hits", flags);
                var killsField = typeof(ShanghaiVRHud).GetField("_kills", flags);
                var capturesField = typeof(ShanghaiVRHud).GetField("_captures", flags);
                var grenadeThrowsField = typeof(ShanghaiVRHud).GetField("_grenadeThrows", flags);
                var interruptsField = typeof(ShanghaiVRHud).GetField("_interrupts", flags);
                var precisionRefundsField = typeof(ShanghaiVRHud).GetField("_precisionRefunds", flags);
                var squadIndexField = typeof(ShanghaiVRHud).GetField("_squadIndex", flags);
                var equipmentField = typeof(ShanghaiVRHud).GetField("_equipment", flags);
                var reloadLeftField = typeof(ShanghaiVRHud).GetField("_reloadLeft", flags);
                var ammoField = typeof(ShanghaiVRHud).GetField("_ammo", flags);
                Require(simProp != null && twoHandProp != null && observedField != null && stageField != null &&
                    routeField != null && elapsedField != null && stageTimeField != null && phaseField != null &&
                    multiField != null && healthValField != null && toastUntilField != null && noticePriorityField != null &&
                    noticeTextField != null && carBlastEventsField != null && carBlastPendingField != null &&
                    carBlastPendingCountField != null && stage7BrokenField != null && stage7PendingField != null &&
                    twoHandNoticedField != null && shotsField != null && hitsField != null && killsField != null &&
                    capturesField != null && grenadeThrowsField != null && interruptsField != null &&
                    precisionRefundsField != null && squadIndexField != null && equipmentField != null &&
                    reloadLeftField != null && ammoField != null,
                    "Round22 Batch4 HUD/Sim reflection hooks missing.");

                void SyncHudBaseline(GameSimulation s)
                {
                    observedField.SetValue(hud, true);
                    stageField.SetValue(hud, s.StageIndex);
                    routeField.SetValue(hud, s.RouteIndex);
                    elapsedField.SetValue(hud, s.Elapsed);
                    stageTimeField.SetValue(hud, s.StageTime);
                    phaseField.SetValue(hud, s.Phase);
                    multiField.SetValue(hud, s.MultiKillBlasts);
                    healthValField.SetValue(hud, s.Health);
                    carBlastEventsField.SetValue(hud, s.CarBlastEvents);
                    shotsField.SetValue(hud, s.Shots);
                    hitsField.SetValue(hud, s.Hits);
                    killsField.SetValue(hud, s.Kills);
                    capturesField.SetValue(hud, s.Captures);
                    grenadeThrowsField.SetValue(hud, s.GrenadeThrows);
                    interruptsField.SetValue(hud, s.TacticalInterrupts);
                    precisionRefundsField.SetValue(hud, s.PrecisionRefunds);
                    squadIndexField.SetValue(hud, s.SquadIndex);
                    equipmentField.SetValue(hud, s.Equipment);
                    reloadLeftField.SetValue(hud, s.ReloadLeft);
                    ammoField.SetValue(hud, s.Ammo);
                }

                var savedSim = p.Sim;
                bool savedTwoHand = (bool)twoHandProp.GetValue(p);
                var savedHudState = new
                {
                    observed = observedField.GetValue(hud),
                    stage = stageField.GetValue(hud),
                    route = routeField.GetValue(hud),
                    elapsed = elapsedField.GetValue(hud),
                    stageTime = stageTimeField.GetValue(hud),
                    phase = phaseField.GetValue(hud),
                    multi = multiField.GetValue(hud),
                    health = healthValField.GetValue(hud),
                    toastUntil = toastUntilField.GetValue(hud),
                    noticePriority = noticePriorityField.GetValue(hud),
                    noticeText = noticeTextField.GetValue(hud),
                    carBlastEvents = carBlastEventsField.GetValue(hud),
                    carBlastPending = carBlastPendingField.GetValue(hud),
                    carBlastPendingCount = carBlastPendingCountField.GetValue(hud),
                    stage7Broken = stage7BrokenField.GetValue(hud),
                    stage7Pending = stage7PendingField.GetValue(hud),
                    twoHandNoticed = twoHandNoticedField.GetValue(hud),
                    shots = shotsField.GetValue(hud),
                    hits = hitsField.GetValue(hud),
                    kills = killsField.GetValue(hud),
                    captures = capturesField.GetValue(hud),
                    grenadeThrows = grenadeThrowsField.GetValue(hud),
                    interrupts = interruptsField.GetValue(hud),
                    precisionRefunds = precisionRefundsField.GetValue(hud),
                    squadIndex = squadIndexField.GetValue(hud),
                    equipment = equipmentField.GetValue(hud),
                    reloadLeft = reloadLeftField.GetValue(hud),
                    ammo = ammoField.GetValue(hud)
                };
                try
                {
                    int[] testHp = { 100, 97, 80 };
                    int[] expectHeal = { 0, 3, 5 };
                    for (int t = 0; t < testHp.Length; t++)
                    {
                        var tierSim = new GameSimulation(1937);
                        tierSim.StartMission(0);
                        var rem = tierSim.Enemies.FindAll(e => e.Wave == 0 && !e.Removed);
                        Require(rem.Count >= 2, $"Round22 LastBlastHeal toast tier {testHp[t]} needs >=2 alive enemies (got {rem.Count}).");
                        rem[0].Active = rem[1].Active = true; rem[0].Hp = rem[1].Hp = 1;
                        rem[0].Pos = new Vector3(-1.4f, 0f, tierSim.RouteZ - 12f);
                        rem[1].Pos = new Vector3(-1.0f, 0f, tierSim.RouteZ - 12f);
                        tierSim.Health = testHp[t];
                        tierSim.Combo = 0;
                        tierSim.ComboAt = -10f;
                        simProp.SetValue(p, tierSim);
                        SyncHudBaseline(tierSim);
                        toastUntilField.SetValue(hud, 0f);
                        noticePriorityField.SetValue(hud, 0);
                        carBlastPendingField.SetValue(hud, false);
                        stage7PendingField.SetValue(hud, false);
                        twoHandProp.SetValue(p, false);
                        twoHandNoticedField.SetValue(hud, true);
                        Require(tierSim.ApplyExplosion(new Vector3(-1.2f, 0.5f, tierSim.RouteZ - 12f), 6f, 20, new[] { rem[0].Id, rem[1].Id }),
                            $"Round22 LastBlastHeal tier {testHp[t]} blast failed.");
                        Require(tierSim.LastBlastHeal == expectHeal[t] && tierSim.Health == Mathf.Min(100, testHp[t] + expectHeal[t]),
                            $"Round22 LastBlastHeal tier {testHp[t]} mismatch (got heal={tierSim.LastBlastHeal}, hp={tierSim.Health}).");
                        observeMethod.Invoke(hud, null);
                        string hToast = toast.text ?? string.Empty;
                        bool okToast = expectHeal[t] == 0
                            ? hToast.Contains("爆炸多杀 ×2！") && !hToast.Contains("HP")
                            : hToast.Contains($"+{expectHeal[t]} HP");
                        Require(okToast, $"Round22 LastBlastHeal tier {testHp[t]} toast mismatch (got '{hToast}').");
                    }

                    // 3d-3b. Batch4 P2#1: TwoHandStabilized first-time notice defers cleanly under active Priority-3 danger warning.
                    {
                        var thSim = new GameSimulation(1937);
                        thSim.StartMission(0);
                        simProp.SetValue(p, thSim);
                        SyncHudBaseline(thSim);
                        carBlastPendingField.SetValue(hud, false);
                        stage7PendingField.SetValue(hud, false);
                        twoHandNoticedField.SetValue(hud, false);
                        twoHandProp.SetValue(p, true);
                        noticeMethod.Invoke(hud, new object[] { "高危预警", 3, null });
                        observeMethod.Invoke(hud, null);
                        Require(toast.text == "高危预警" && !(bool)twoHandNoticedField.GetValue(hud),
                            $"Batch4 TwoHandStabilized preempted Priority-3 or marked noticed prematurely (toast='{toast.text}').");
                        toastUntilField.SetValue(hud, 0f);
                        noticePriorityField.SetValue(hud, 0);
                        observeMethod.Invoke(hud, null);
                        Require((toast.text ?? string.Empty).Contains("双手稳枪已就绪") && (bool)twoHandNoticedField.GetValue(hud),
                            $"Batch4 TwoHandStabilized failed to display after Priority-3 expiry (toast='{toast.text}').");
                        toastUntilField.SetValue(hud, 0f);
                        noticePriorityField.SetValue(hud, 0);
                        noticeTextField.SetValue(hud, string.Empty);
                        toast.text = string.Empty;
                        observeMethod.Invoke(hud, null);
                        Require(string.IsNullOrEmpty(toast.text),
                            $"Batch4 TwoHandStabilized repeated after already shown (toast='{toast.text}').");
                    }
                }
                finally
                {
                    simProp.SetValue(p, savedSim);
                    twoHandProp.SetValue(p, savedTwoHand);
                    observedField.SetValue(hud, savedHudState.observed);
                    stageField.SetValue(hud, savedHudState.stage);
                    routeField.SetValue(hud, savedHudState.route);
                    elapsedField.SetValue(hud, savedHudState.elapsed);
                    stageTimeField.SetValue(hud, savedHudState.stageTime);
                    phaseField.SetValue(hud, savedHudState.phase);
                    multiField.SetValue(hud, savedHudState.multi);
                    healthValField.SetValue(hud, savedHudState.health);
                    toastUntilField.SetValue(hud, savedHudState.toastUntil);
                    noticePriorityField.SetValue(hud, savedHudState.noticePriority);
                    noticeTextField.SetValue(hud, savedHudState.noticeText);
                    carBlastEventsField.SetValue(hud, savedHudState.carBlastEvents);
                    carBlastPendingField.SetValue(hud, savedHudState.carBlastPending);
                    carBlastPendingCountField.SetValue(hud, savedHudState.carBlastPendingCount);
                    stage7BrokenField.SetValue(hud, savedHudState.stage7Broken);
                    stage7PendingField.SetValue(hud, savedHudState.stage7Pending);
                    twoHandNoticedField.SetValue(hud, savedHudState.twoHandNoticed);
                    shotsField.SetValue(hud, savedHudState.shots);
                    hitsField.SetValue(hud, savedHudState.hits);
                    killsField.SetValue(hud, savedHudState.kills);
                    capturesField.SetValue(hud, savedHudState.captures);
                    grenadeThrowsField.SetValue(hud, savedHudState.grenadeThrows);
                    interruptsField.SetValue(hud, savedHudState.interrupts);
                    precisionRefundsField.SetValue(hud, savedHudState.precisionRefunds);
                    squadIndexField.SetValue(hud, savedHudState.squadIndex);
                    equipmentField.SetValue(hud, savedHudState.equipment);
                    reloadLeftField.SetValue(hud, savedHudState.reloadLeft);
                    ammoField.SetValue(hud, savedHudState.ammo);
                }

                // 3d-4. CarBlast real source attribution, counterexamples & Batch4 Priority-3 preemption recovery.
                {
                    var cb = new GameSimulation(1937);
                    cb.UnlockedStage = 1;
                    cb.StartMission(1);
                    foreach (var e in cb.Enemies) if (e.Wave == 0) { e.Dead = true; e.Active = false; }
                    for (int s = 0; s < 120 && cb.RouteIndex < 1; s++) cb.Step(0.05f);
                    Require(cb.RouteIndex == 1 && CampaignRoute.Has(1, 1, RouteFeature.CarBlast), "Round22 CarBlast setup must reach Stage 1 Beat 1.");
                    var cbE = cb.Enemies.FindAll(e => e.Wave == 1 && !e.Removed);
                    Require(cbE.Count >= 2, "Round22 CarBlast needs >=2 enemies.");
                    cbE[0].Active = cbE[1].Active = true; cbE[0].Hp = cbE[1].Hp = 10; cbE[0].Suppression = cbE[1].Suppression = 0f;
                    cbE[0].Pos = new Vector3(0f, 0f, cb.RouteZ - 12f);
                    cbE[1].Pos = new Vector3(7.5f, 0f, cb.RouteZ - 12f);
                    // 1) Ordinary empty blast must NOT suppress or count as CarBlast.
                    Require(!cb.ApplyExplosion(new Vector3(0f, 0.5f, cb.RouteZ - 12f), 5f, 4, new string[0]) &&
                        cbE[1].Suppression == 0f && cb.CarBlastEvents == 0,
                        "Round22 ordinary empty blast must not trigger CarBlast shockwave.");
                    // 2) Ordinary grenade/rocket hit on CarBlast stage must NOT trigger CarBlast shockwave.
                    Require(cb.ApplyExplosion(new Vector3(0f, 0.5f, cb.RouteZ - 12f), 5f, 4, new[] { cbE[0].Id }) &&
                        cbE[1].Suppression == 0f && cb.CarBlastEvents == 0,
                        $"Round22 ordinary blast hit must not trigger CarBlast shockwave (got {cbE[1].Suppression}).");
                    // 3) Real CarBlast prop explosion with 0 direct hits still suppresses nearby infantry within radius+4m (9m).
                    int prevCbEv = cb.CarBlastEvents;
                    Require(!cb.ApplyExplosion(new Vector3(0f, 0.5f, cb.RouteZ - 12f), 5f, 4, new string[0], true) &&
                        cbE[1].Suppression >= 0.34f && cb.CarBlastEvents == prevCbEv + 1 && cb.LastCarBlastSuppressed >= 1,
                        $"Round22 real CarBlast (0 direct hits) must suppress bystander (got sup={cbE[1].Suppression}, ev={cb.CarBlastEvents}, n={cb.LastCarBlastSuppressed}).");
                    // Batch4 P2#2a: CarBlast pending toast survives active Priority-3 danger warning and fires once on expiry.
                    var prevSimCb = p.Sim;
                    try
                    {
                        simProp.SetValue(p, cb);
                        SyncHudBaseline(cb);
                        carBlastEventsField.SetValue(hud, prevCbEv);
                        carBlastPendingField.SetValue(hud, false);
                        stage7PendingField.SetValue(hud, false);
                        twoHandNoticedField.SetValue(hud, true);
                        noticeMethod.Invoke(hud, new object[] { "爆炸预警", 3, null });
                        observeMethod.Invoke(hud, null);
                        Require(toast.text == "爆炸预警" && (bool)carBlastPendingField.GetValue(hud),
                            $"Batch4 CarBlast preempted Priority-3 or lost pending flag (toast='{toast.text}').");
                        toastUntilField.SetValue(hud, 0f);
                        noticePriorityField.SetValue(hud, 0);
                        observeMethod.Invoke(hud, null);
                        Require((toast.text ?? string.Empty).Contains("路障引爆！") && !(bool)carBlastPendingField.GetValue(hud),
                            $"Batch4 CarBlast failed to fire once after Priority-3 expiry (toast='{toast.text}').");
                        toastUntilField.SetValue(hud, 0f);
                        noticePriorityField.SetValue(hud, 0);
                        noticeTextField.SetValue(hud, string.Empty);
                        toast.text = string.Empty;
                        observeMethod.Invoke(hud, null);
                        Require(string.IsNullOrEmpty(toast.text),
                            $"Batch4 CarBlast pending toast re-fired after completion (toast='{toast.text}').");
                    }
                    finally
                    {
                        simProp.SetValue(p, prevSimCb);
                        observedField.SetValue(hud, savedHudState.observed);
                        stageField.SetValue(hud, savedHudState.stage);
                        routeField.SetValue(hud, savedHudState.route);
                        elapsedField.SetValue(hud, savedHudState.elapsed);
                        stageTimeField.SetValue(hud, savedHudState.stageTime);
                        phaseField.SetValue(hud, savedHudState.phase);
                        multiField.SetValue(hud, savedHudState.multi);
                        healthValField.SetValue(hud, savedHudState.health);
                        toastUntilField.SetValue(hud, savedHudState.toastUntil);
                        noticePriorityField.SetValue(hud, savedHudState.noticePriority);
                        noticeTextField.SetValue(hud, savedHudState.noticeText);
                        carBlastEventsField.SetValue(hud, savedHudState.carBlastEvents);
                        carBlastPendingField.SetValue(hud, savedHudState.carBlastPending);
                        carBlastPendingCountField.SetValue(hud, savedHudState.carBlastPendingCount);
                        stage7BrokenField.SetValue(hud, savedHudState.stage7Broken);
                        stage7PendingField.SetValue(hud, savedHudState.stage7Pending);
                        twoHandNoticedField.SetValue(hud, savedHudState.twoHandNoticed);
                    }
                    // 4) carBlastSource=true on non-CarBlast stage (Stage 0 Beat 0) must NOT suppress bystander outside hit list.
                    var ncb = new GameSimulation(1937);
                    ncb.StartMission(0);
                    var ncbE = ncb.Enemies.FindAll(e => e.Wave == 0 && !e.Removed);
                    ncbE[0].Active = ncbE[1].Active = true; ncbE[0].Hp = ncbE[1].Hp = 10; ncbE[0].Suppression = ncbE[1].Suppression = 0f;
                    ncbE[0].Pos = new Vector3(0f, 0f, ncb.RouteZ - 12f);
                    ncbE[1].Pos = new Vector3(7.5f, 0f, ncb.RouteZ - 12f);
                    Require(!ncb.ApplyExplosion(new Vector3(0f, 0.5f, ncb.RouteZ - 12f), 5f, 4, new string[0], true) &&
                        ncbE[1].Suppression == 0f && ncb.CarBlastEvents == 0,
                        $"Round22 non-CarBlast stage must not trigger CarBlast shockwave (got {ncbE[1].Suppression}).");
                }

                // 3d-5. Stage 7 Beat 3 ArmoredCar escort fire-rate coupling, Stage7EscortSuppressed flag, RetryCurrentBeat reset & Batch4 preemption recovery.
                {
                    GameSimulation BuildStage7Beat3(bool escortSuppressed)
                    {
                        var s7 = new GameSimulation(1937);
                        s7.UnlockedStage = 7;
                        s7.StartMission(7);
                        for (int w = 0; w < 3; w++)
                        {
                            foreach (var e in s7.Enemies) if (e.Wave == w) { e.Dead = true; e.Active = false; }
                            for (int st = 0; st < 200 && s7.RouteIndex <= w; st++) s7.Step(0.05f);
                        }
                        var car = s7.Enemies.Find(e => e.Wave == 3 && e.Role == EnemyRole.ArmoredCar && !e.Removed);
                        var esc = s7.Enemies.Find(e => e.Wave == 3 && (e.Role == EnemyRole.Grenadier || e.Role == EnemyRole.MachineGunner) && !e.Removed);
                        Require(s7.RouteIndex == 3 && car != null && esc != null, "Round22 Stage 7 Beat 3 escort setup missing car/escort.");
                        foreach (var e in s7.Enemies) if (e.Wave == 3) { e.Active = false; e.Suppression = 0.9f; }
                        car.Active = true; car.FireIn = 4f; car.Intent = EnemyIntent.Cover; car.IntentTime = 0f; car.Suppression = 0f;
                        esc.Active = true; esc.Suppression = escortSuppressed ? 0.9f : 0f;
                        for (int st = 0; st < 4; st++) s7.Step(0.05f);
                        return s7;
                    }
                    var s7Active = BuildStage7Beat3(false);
                    var s7Suppressed = BuildStage7Beat3(true);
                    float withEscort = s7Active.Enemies.Find(e => e.Wave == 3 && e.Role == EnemyRole.ArmoredCar && !e.Removed).FireIn;
                    float noEscort = s7Suppressed.Enemies.Find(e => e.Wave == 3 && e.Role == EnemyRole.ArmoredCar && !e.Removed).FireIn;
                    Require(withEscort + 0.03f < noEscort,
                        $"Round22 Stage 7 Beat 3 ArmoredCar must fire faster with unsuppressed escort (with={withEscort:0.000}, suppressed={noEscort:0.000}).");
                    Require(!s7Active.Stage7EscortSuppressed && s7Suppressed.Stage7EscortSuppressed,
                        $"Batch4 Stage7EscortSuppressed mismatch (active={s7Active.Stage7EscortSuppressed}, suppressed={s7Suppressed.Stage7EscortSuppressed}).");

                    // Batch4 P2#2b: Escort suppressed toast survives active Priority-3 danger warning and fires once on expiry.
                    var prevSimS7 = p.Sim;
                    try
                    {
                        simProp.SetValue(p, s7Suppressed);
                        SyncHudBaseline(s7Suppressed);
                        carBlastPendingField.SetValue(hud, false);
                        stage7BrokenField.SetValue(hud, false);
                        stage7PendingField.SetValue(hud, false);
                        twoHandNoticedField.SetValue(hud, true);
                        noticeMethod.Invoke(hud, new object[] { "装甲车威胁", 3, null });
                        observeMethod.Invoke(hud, null);
                        Require(toast.text == "装甲车威胁" && (bool)stage7PendingField.GetValue(hud) && !(bool)stage7BrokenField.GetValue(hud),
                            $"Batch4 Stage7EscortSuppressed preempted Priority-3 or lost pending flag (toast='{toast.text}').");
                        toastUntilField.SetValue(hud, 0f);
                        noticePriorityField.SetValue(hud, 0);
                        observeMethod.Invoke(hud, null);
                        Require((toast.text ?? string.Empty).Contains("护卫已压制 · 装甲车射速放缓") &&
                            !(bool)stage7PendingField.GetValue(hud) && (bool)stage7BrokenField.GetValue(hud),
                            $"Batch4 Stage7EscortSuppressed failed to fire once after Priority-3 expiry (toast='{toast.text}').");
                        toastUntilField.SetValue(hud, 0f);
                        noticePriorityField.SetValue(hud, 0);
                        noticeTextField.SetValue(hud, string.Empty);
                        toast.text = string.Empty;
                        observeMethod.Invoke(hud, null);
                        Require(string.IsNullOrEmpty(toast.text),
                            $"Batch4 Stage7EscortSuppressed toast re-fired after completion (toast='{toast.text}').");
                    }
                    finally
                    {
                        simProp.SetValue(p, prevSimS7);
                        observedField.SetValue(hud, savedHudState.observed);
                        stageField.SetValue(hud, savedHudState.stage);
                        routeField.SetValue(hud, savedHudState.route);
                        elapsedField.SetValue(hud, savedHudState.elapsed);
                        stageTimeField.SetValue(hud, savedHudState.stageTime);
                        phaseField.SetValue(hud, savedHudState.phase);
                        multiField.SetValue(hud, savedHudState.multi);
                        healthValField.SetValue(hud, savedHudState.health);
                        toastUntilField.SetValue(hud, savedHudState.toastUntil);
                        noticePriorityField.SetValue(hud, savedHudState.noticePriority);
                        noticeTextField.SetValue(hud, savedHudState.noticeText);
                        carBlastEventsField.SetValue(hud, savedHudState.carBlastEvents);
                        carBlastPendingField.SetValue(hud, savedHudState.carBlastPending);
                        carBlastPendingCountField.SetValue(hud, savedHudState.carBlastPendingCount);
                        stage7BrokenField.SetValue(hud, savedHudState.stage7Broken);
                        stage7PendingField.SetValue(hud, savedHudState.stage7Pending);
                        twoHandNoticedField.SetValue(hud, savedHudState.twoHandNoticed);
                    }
                    s7Suppressed.RetryCurrentBeat();
                    Require(!s7Suppressed.Stage7EscortSuppressed, "Batch4 RetryCurrentBeat must reset Stage7EscortSuppressed.");
                }

                // 3d-6. Batch4 P2#3: ReplayBadgeGoalHint() 0/1/2/3-badge cases & worst-case 2-badge + goalHint TextGenerator fit.
                {
                    var refundProp = typeof(GameSimulation).GetProperty("PrecisionRefunds", BindingFlags.Instance | BindingFlags.Public);
                    var interruptProp = typeof(GameSimulation).GetProperty("TacticalInterrupts", BindingFlags.Instance | BindingFlags.Public);
                    var multiProp = typeof(GameSimulation).GetProperty("MultiKillBlasts", BindingFlags.Instance | BindingFlags.Public);
                    Require(refundProp != null && interruptProp != null && multiProp != null,
                        "Batch4 ReplayBadgeGoalHint GameSimulation reflection hooks missing.");
                    var bSim = new GameSimulation(1937);
                    bSim.StartMission(0);
                    bSim.Shots = 10; bSim.Hits = 0; bSim.Health = 50;
                    refundProp.SetValue(bSim, 0); interruptProp.SetValue(bSim, 0); multiProp.SetValue(bSim, 0);
                    Require(bSim.ReplayBadges() == "" && bSim.ReplayBadgeGoalHint() == "下次目标:命中65%或回弹0/3",
                        $"Batch4 0-badge goal hint mismatch (badges='{bSim.ReplayBadges()}', hint='{bSim.ReplayBadgeGoalHint()}').");
                    refundProp.SetValue(bSim, 3);
                    Require(bSim.ReplayBadges() == "神准" && bSim.ReplayBadgeGoalHint() == "下次目标:打断0/2或多杀1次",
                        $"Batch4 1-badge goal hint mismatch (badges='{bSim.ReplayBadges()}', hint='{bSim.ReplayBadgeGoalHint()}').");
                    multiProp.SetValue(bSim, 1);
                    Require(bSim.ReplayBadges() == "神准 破局" && bSim.ReplayBadgeGoalHint() == "下次目标:通关生命≥75(当前50)",
                        $"Batch4 2-badge goal hint mismatch (badges='{bSim.ReplayBadges()}', hint='{bSim.ReplayBadgeGoalHint()}').");
                    bSim.Health = 100;
                    Require(bSim.ReplayBadges() == "神准 破局 稳守" && bSim.ReplayBadgeGoalHint() == "",
                        $"Batch4 3-badge goal hint must be empty (badges='{bSim.ReplayBadges()}', hint='{bSim.ReplayBadgeGoalHint()}').");

                    int sFont = statsTxt.fontSize;
                    Vector2 sSize = statsTxt.rectTransform.sizeDelta;
                    statsTxt.fontSize = 18;
                    statsTxt.rectTransform.sizeDelta = new Vector2(880f, 78f);
                    var sSettings = statsTxt.GetGenerationSettings(new Vector2(880f, 78f));
                    string[] worstGoalCases =
                    {
                        "已完成 16/16 关 · 进度 100%\n分数 99999 · 击倒 999 · 拍摄 99 · 命中率 100%\n回弹 999 · 打断 99 · 多杀 99 · [神准 破局] · 下次目标:通关生命≥75(当前74)",
                        "已完成 16/16 关 · 进度 100%\n分数 99999 · 击倒 999 · 拍摄 99 · 命中率 100%\n回弹 999 · 打断 99 · 多杀 99 · [破局 稳守] · 下次目标:命中65%或回弹2/3"
                    };
                    foreach (var wc in worstGoalCases)
                    {
                        float maxW = 0f;
                        foreach (var ln in wc.Split('\n'))
                            maxW = Mathf.Max(maxW, settleGen.GetPreferredWidth(ln, sSettings));
                        float totH = settleGen.GetPreferredHeight(wc, sSettings);
                        Require(maxW <= 860f && totH <= 78f,
                            $"Batch4 2-badge + goalHint overflow (maxW={maxW}, totH={totH}, text='{wc}').");
                    }
                    statsTxt.fontSize = sFont;
                    statsTxt.rectTransform.sizeDelta = sSize;
                }

                // 3d-7. Batch5: same-frame Priority-4 damage warning must win without consuming any of the 5 retryable notices.
                {
                    var offNoticedField = typeof(ShanghaiVRHud).GetField("_officerRallyNoticed", flags);
                    var offRallyField = typeof(ShanghaiVRHud).GetField("_officerRallying", flags);
                    var offBrokenField = typeof(ShanghaiVRHud).GetField("_officerRallyBrokenNoticed", flags);
                    var offRallyProp = typeof(GameSimulation).GetProperty("OfficerRallying", BindingFlags.Instance | BindingFlags.Public);
                    var s7SupProp = typeof(GameSimulation).GetProperty("Stage7EscortSuppressed", BindingFlags.Instance | BindingFlags.Public);
                    Require(offNoticedField != null && offRallyField != null && offBrokenField != null &&
                        offRallyProp != null && s7SupProp != null,
                        "Batch5 same-frame preemption reflection hooks missing.");
                    var savedOffNoticed = offNoticedField.GetValue(hud);
                    var savedOffRally = offRallyField.GetValue(hud);
                    var savedOffBroken = offBrokenField.GetValue(hud);
                    var prevSimB5 = p.Sim;
                    bool prevTwoHandB5 = (bool)twoHandProp.GetValue(p);
                    try
                    {
                        void RunSameFrameCase(string label, Action<GameSimulation> arm, string expectedToast, Func<bool> stillPending, Func<bool> consumed)
                        {
                            var sim = new GameSimulation(1937);
                            sim.StartMission(0);
                            sim.Health = 90;
                            simProp.SetValue(p, sim);
                            SyncHudBaseline(sim);
                            healthValField.SetValue(hud, 100);
                            toastUntilField.SetValue(hud, 0f);
                            noticePriorityField.SetValue(hud, 0);
                            noticeTextField.SetValue(hud, string.Empty);
                            toast.text = string.Empty;
                            carBlastPendingField.SetValue(hud, false);
                            stage7PendingField.SetValue(hud, false);
                            stage7BrokenField.SetValue(hud, false);
                            twoHandNoticedField.SetValue(hud, true);
                            twoHandProp.SetValue(p, false);
                            offNoticedField.SetValue(hud, false);
                            offRallyField.SetValue(hud, false);
                            offBrokenField.SetValue(hud, false);
                            offRallyProp.SetValue(sim, false);
                            s7SupProp.SetValue(sim, false);
                            arm(sim);

                            observeMethod.Invoke(hud, null);
                            Require((toast.text ?? string.Empty).Contains("受到攻击 · 蹲下避弹") && stillPending(),
                                $"Batch5 {label}: same-frame Priority-4 must win and keep notice unconsumed (toast='{toast.text}', pending={stillPending()}).");

                            toastUntilField.SetValue(hud, 0f);
                            noticePriorityField.SetValue(hud, 0);
                            observeMethod.Invoke(hud, null);
                            Require((toast.text ?? string.Empty).Contains(expectedToast) && consumed(),
                                $"Batch5 {label}: deferred notice did not fire once after expiry (toast='{toast.text}', consumed={consumed()}).");

                            toastUntilField.SetValue(hud, 0f);
                            noticePriorityField.SetValue(hud, 0);
                            noticeTextField.SetValue(hud, string.Empty);
                            toast.text = string.Empty;
                            observeMethod.Invoke(hud, null);
                            Require(string.IsNullOrEmpty(toast.text),
                                $"Batch5 {label}: notice repeated after already consumed (toast='{toast.text}').");
                        }

                        RunSameFrameCase("CarBlast",
                            _ => { carBlastPendingField.SetValue(hud, true); carBlastPendingCountField.SetValue(hud, 2); },
                            "路障引爆！",
                            () => (bool)carBlastPendingField.GetValue(hud),
                            () => !(bool)carBlastPendingField.GetValue(hud));

                        RunSameFrameCase("Stage7Escort",
                            sim => { s7SupProp.SetValue(sim, true); },
                            "护卫已压制 · 装甲车射速放缓",
                            () => (bool)stage7PendingField.GetValue(hud) && !(bool)stage7BrokenField.GetValue(hud),
                            () => !(bool)stage7PendingField.GetValue(hud) && (bool)stage7BrokenField.GetValue(hud));

                        RunSameFrameCase("TwoHandStabilized",
                            _ => { twoHandProp.SetValue(p, true); twoHandNoticedField.SetValue(hud, false); },
                            "双手稳枪已就绪",
                            () => !(bool)twoHandNoticedField.GetValue(hud),
                            () => (bool)twoHandNoticedField.GetValue(hud));

                        RunSameFrameCase("OfficerRally",
                            sim => { offRallyProp.SetValue(sim, true); },
                            "敌军官指挥中",
                            () => !(bool)offNoticedField.GetValue(hud),
                            () => (bool)offNoticedField.GetValue(hud) && (bool)offRallyField.GetValue(hud));

                        RunSameFrameCase("OfficerRallyBroken",
                            sim => { offNoticedField.SetValue(hud, true); offRallyField.SetValue(hud, true); offRallyProp.SetValue(sim, false); },
                            "敌军官指挥已瓦解",
                            () => !(bool)offBrokenField.GetValue(hud),
                            () => (bool)offBrokenField.GetValue(hud) && !(bool)offRallyField.GetValue(hud));
                    }
                    finally
                    {
                        simProp.SetValue(p, prevSimB5);
                        twoHandProp.SetValue(p, prevTwoHandB5);
                        offNoticedField.SetValue(hud, savedOffNoticed);
                        offRallyField.SetValue(hud, savedOffRally);
                        offBrokenField.SetValue(hud, savedOffBroken);
                        observedField.SetValue(hud, savedHudState.observed);
                        stageField.SetValue(hud, savedHudState.stage);
                        routeField.SetValue(hud, savedHudState.route);
                        elapsedField.SetValue(hud, savedHudState.elapsed);
                        stageTimeField.SetValue(hud, savedHudState.stageTime);
                        phaseField.SetValue(hud, savedHudState.phase);
                        multiField.SetValue(hud, savedHudState.multi);
                        healthValField.SetValue(hud, savedHudState.health);
                        toastUntilField.SetValue(hud, savedHudState.toastUntil);
                        noticePriorityField.SetValue(hud, savedHudState.noticePriority);
                        noticeTextField.SetValue(hud, savedHudState.noticeText);
                        carBlastEventsField.SetValue(hud, savedHudState.carBlastEvents);
                        carBlastPendingField.SetValue(hud, savedHudState.carBlastPending);
                        carBlastPendingCountField.SetValue(hud, savedHudState.carBlastPendingCount);
                        stage7BrokenField.SetValue(hud, savedHudState.stage7Broken);
                        stage7PendingField.SetValue(hud, savedHudState.stage7Pending);
                        twoHandNoticedField.SetValue(hud, savedHudState.twoHandNoticed);
                    }
                }

                // 3e. Stage 10 SwordMasters distinct combat cadences.
                var stage10Sim = new GameSimulation(1937);
                stage10Sim.UnlockedStage = 10;
                stage10Sim.StartMission(10);
                var sm = stage10Sim.Enemies.FindAll(e => e.Encounter == EnemyEncounter.SwordMaster);
                Require(sm.Count == 3 && !Mathf.Approximately(sm[0].Interval, sm[1].Interval) &&
                    !Mathf.Approximately(sm[0].Pace, sm[1].Pace),
                    "Round22 Stage 10 SwordMasters must have distinct combat cadences.");

                // Priority-3 danger warning must preempt active Priority-2 tactical notice with Danger color.
                noticeMethod.Invoke(hud, new object[] { "爆炸威胁 · 注意掩护", 3, null });
                yield return null;
                Require(toast.text == "爆炸威胁 · 注意掩护" && Vector4.Distance(toast.color, dangerColor) < 0.05f,
                    $"Round21 Priority-3 danger notice must preempt tactical notice in Danger color (text='{toast.text}', color={toast.color}).");

                // 4. Runtime Pause / Resume / RetryCurrentBeat counter consistency.
                int snapInt = p.Sim.TacticalInterrupts, snapRef = p.Sim.PrecisionRefunds, snapMulti = p.Sim.MultiKillBlasts;
                Require(snapInt >= 1 && snapRef >= 1 && snapMulti >= 1,
                    $"Round21 PlayMode counters must be active before pause/retry (int={snapInt}, ref={snapRef}, multi={snapMulti}).");
                p.TogglePause();
                yield return null;
                Require(p.Sim.Phase == GamePhase.Paused && p.Sim.TacticalInterrupts == snapInt &&
                    p.Sim.PrecisionRefunds == snapRef && p.Sim.MultiKillBlasts == snapMulti,
                    "Round21 PlayMode pause must preserve tactical counters.");
                p.TogglePause();
                yield return null;
                Require(p.Sim.Phase == GamePhase.Playing && p.Sim.TacticalInterrupts == snapInt &&
                    p.Sim.PrecisionRefunds == snapRef && p.Sim.MultiKillBlasts == snapMulti,
                    "Round21 PlayMode resume must preserve tactical counters.");
                p.Sim.RetryCurrentBeat();
                yield return null;
                Require(p.Sim.RouteIndex == 1 && p.Sim.TacticalInterrupts == 0 && p.Sim.PrecisionRefunds == 0 &&
                    p.Sim.MultiKillBlasts == 0 && p.Sim.LastBlastKills == 0 && !p.Sim.OfficerRallying,
                    "Round21 PlayMode RetryCurrentBeat must cleanly reset Beat 1 tactical counters and transient flags.");

                // 3e. Round23 real OfficerRallyCue behavior: distance scaling cap, facing dot, NotifyNearMiss hide, depth-tested material.
                var r23OfficerState = p.Sim.Enemies.Find(e => e.Wave == 1 && !e.Removed && e.Role == EnemyRole.Officer);
                Require(r23OfficerState != null, "Round23 PlayMode requires a real Beat 1 Officer enemy.");
                p.Sim.CheatGodMode = true;
                Time.timeScale = 4f;
                float r23Deadline = Time.realtimeSinceStartup + 15f;
                while (!r23OfficerState.IsPresent && Time.realtimeSinceStartup < r23Deadline)
                {
                    if (p.Sim.Phase != GamePhase.Playing) break;
                    yield return null;
                }
                Time.timeScale = 1f;
                Require(r23OfficerState.IsPresent, "Round23 PlayMode Officer did not become present.");
                var r23EnemiesField = typeof(VRPlayerController).GetField("_enemyControllers", flags);
                var r23VisualsField = typeof(EnemyController).GetField("_visuals", flags);
                Require(r23EnemiesField != null && r23VisualsField != null, "Round23 PlayMode reflection fields missing.");
                EnemyController r23Officer = null;
                r23Deadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < r23Deadline)
                {
                    var r23Map = r23EnemiesField.GetValue(p) as Dictionary<string, EnemyController>;
                    if (r23Map != null && r23Map.TryGetValue(r23OfficerState.Id, out r23Officer) &&
                        r23Officer != null && r23Officer.gameObject.activeInHierarchy)
                        break;
                    yield return null;
                }
                Require(r23Officer != null, "Round23 PlayMode Officer actor did not materialize.");
                object r23Vis = r23VisualsField.GetValue(r23Officer);
                var r23CueField = r23Vis?.GetType().GetField("_rallyCue", flags);
                var r23RendField = r23Vis?.GetType().GetField("_rallyRenderer", flags);
                var r23FaceMethod = r23Vis?.GetType().GetMethod("FaceOfficerRallyCue", flags, null, Type.EmptyTypes, null);
                var r23WarningViewField = r23Vis?.GetType().GetField("_warningView", flags);
                Require(r23CueField != null && r23RendField != null && r23FaceMethod != null && r23WarningViewField != null,
                    "Round23 PlayMode OfficerRallyCue reflection members missing.");
                var r23Cue = r23CueField.GetValue(r23Vis) as Transform;
                var r23Rend = r23RendField.GetValue(r23Vis) as Renderer;
                var r23View = r23WarningViewField.GetValue(r23Vis) as Transform;
                Require(r23Cue != null && r23Rend != null && r23View != null,
                    "Round23 PlayMode OfficerRallyCue objects or _warningView missing.");
                r23OfficerState.Suppression = 0f;
                r23OfficerState.FireIn = 999f;
                yield return null;
                yield return null;
                Require(r23Cue.gameObject.activeInHierarchy, "Round23 PlayMode OfficerRallyCue must be active when unsuppressed.");
                // Depth-tested material invariant (no ZTest Always / overlay queue > 3500).
                var r23Mat = r23Rend.sharedMaterial;
                Require(r23Mat != null && r23Mat.renderQueue < 4000,
                    $"Round23 PlayMode OfficerRallyCue must stay depth-tested (queue={r23Mat?.renderQueue}).");
                Vector3 r23SavedViewPos = r23View.position;
                Quaternion r23SavedViewRot = r23View.rotation;
                try
                {
                    Vector3 r23CuePos = r23Cue.position;
                    float SampleCueScale(float dist)
                    {
                        Vector3 eye = r23CuePos + new Vector3(0f, 0f, dist);
                        r23View.SetPositionAndRotation(eye, Quaternion.LookRotation(r23CuePos - eye));
                        r23FaceMethod.Invoke(r23Vis, null);
                        float dot = Vector3.Dot(r23Cue.forward, (eye - r23Cue.position).normalized);
                        Require(dot > 0.99f, $"Round23 PlayMode OfficerRallyCue facingDot={dot:F3} at {dist}m.");
                        return r23Cue.localScale.x;
                    }
                    float s6 = SampleCueScale(6f);
                    float s18 = SampleCueScale(18f);
                    float s25 = SampleCueScale(25f);
                    Require(s18 > s6 * 1.8f && s25 > s6 * 1.8f && s18 <= 0.09f * 2.201f && s25 <= 0.09f * 2.201f,
                        $"Round23 PlayMode OfficerRallyCue distance scale out of bounds: s6={s6:F4}, s18={s18:F4}, s25={s25:F4}.");
                }
                finally
                {
                    r23View.SetPositionAndRotation(r23SavedViewPos, r23SavedViewRot);
                }
                // Real suppression via NotifyNearMiss hides cue while keeping Head active.
                Transform r23Head = r23Officer.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "Head");
                Require(r23Head != null, "Round23 PlayMode Officer Head bone missing.");
                p.Sim.NotifyNearMiss(r23OfficerState.Pos + Vector3.up, 2.5f);
                for (int rf = 0; rf < 3; rf++) yield return null;
                Require(r23OfficerState.IsPresent && r23OfficerState.Suppression >= 0.45f &&
                    !r23Cue.gameObject.activeInHierarchy && r23Head.gameObject.activeInHierarchy,
                    $"Round23 PlayMode suppression did not hide cue while keeping Head active (supp={r23OfficerState.Suppression:F2}, cue={r23Cue.gameObject.activeInHierarchy}, head={r23Head.gameObject.activeInHierarchy}).");
                r23OfficerState.Suppression = 0f;
                for (int rf = 0; rf < 3; rf++) yield return null;
                Require(r23Cue.gameObject.activeInHierarchy, "Round23 PlayMode OfficerRallyCue did not reactivate after suppression cleared.");

                Note("PASS Round21 玩法与HUD闭环回归：N02补给+本段/增援并存与拾取清除、N01增援到达提示、精准打断/爆炸多杀提示与Priority-3危险抢占、暂停/重试计数一致（桌面PlayMode验证，非真机采样）。");
                Note("PASS Round23 军官3D标记行为断言：6m/18m/25m朝向dot>0.99、上限2.2x距离补偿、NotifyNearMiss真实压制隐藏与深度测试队列通过。");
            }
            finally
            {
                Time.timeScale = savedScale;
                onFocus.Invoke(hud, new object[] { savedFocused });
                onPause.Invoke(hud, new object[] { savedPaused });
                p.StartNewCampaign();
                p.QuitGame();
            }
        }
    }
}
#endif
