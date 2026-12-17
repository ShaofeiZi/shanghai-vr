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
            var hud = p.GetComponent<ShanghaiVRHud>();
            var hudFlags = BindingFlags.Instance | BindingFlags.NonPublic;
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", hudFlags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", hudFlags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", hudFlags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", hudFlags);
            Require(appFocusedField != null && appPausedField != null && onFocus != null && onPause != null,
                "Graphics HUD focus/pause lifecycle members are missing.");
            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            try
            {
            onFocus.Invoke(hud, new object[] { true });
            onPause.Invoke(hud, new object[] { false });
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
                float settleDeadline = Time.realtimeSinceStartup + 1.5f;
                while ((hud.MenuAlpha < 0.99f || hud.SettlementProgress < 0.99f) && Time.realtimeSinceStartup < settleDeadline)
                    yield return null;
                string text = CheckHud(hud, phase);
                Require(text != previous, "HUD phase fixture did not change visible content.");
                previous = text;
                Capture(camera, "hud-" + phase);
            }
            p.QuitGame(); p.StartGame();
            foreach (var step in WaitPlayingSettled(p, hud, "hud-Playing")) yield return step;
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
            var storyReel = p.GetComponent<ShanghaiStoryReel>();
            foreach (int chapter in new[]{0,1,2,3})
            {
                SelectFixtureMission(p,chapter*4); p.QuitGame();
                yield return null; yield return null;
                float reelDeadline = Time.realtimeSinceStartup + 1.5f;
                while (storyReel != null && storyReel.ReelAlpha < 0.99f && Time.realtimeSinceStartup < reelDeadline)
                    yield return null;
                var film = p.GetComponentsInChildren<Canvas>(true).Single(c=>c.name=="Chapter story film");
                Require(film.gameObject.activeInHierarchy,"Menu story illustration is missing.");
                camera.transform.rotation=Quaternion.LookRotation(film.transform.position-camera.transform.position);
                Capture(camera,"story-chapter-"+(chapter+1));
                camera.transform.localRotation=Quaternion.identity;
            }
            Time.timeScale = 1f;
            foreach (var step in GraphicsInteractionEvidence(p, camera)) yield return step;
            foreach (var step in GraphicsPresentationEvidence(p, camera)) yield return step;
            foreach (var step in GraphicsPlanAMenuEvidence(p, camera)) yield return step;
            foreach (var step in GraphicsWeaponPauseEvidence(p, camera)) yield return step;
            foreach (var step in GraphicsMenuOcclusionEvidence(p, camera)) yield return step;
            foreach (var step in GraphicsRound16Evidence(p, camera)) yield return step;
            foreach (var step in GraphicsRound17Evidence(p, camera)) yield return step;
            foreach (var step in GraphicsRound18Evidence(p, camera)) yield return step;
            foreach (var step in GraphicsRound19Evidence(p, camera)) yield return step;
            foreach (var step in GraphicsRound20SceneEvidence(p, hud, camera)) yield return step;
            foreach (var step in GraphicsRound20HudMergeEvidence(p, hud, camera)) yield return step;
            foreach (var step in GraphicsRound20BuildingAndSceneSecondEvidence(p, hud, camera)) yield return step;
            foreach (var step in GraphicsRound20Evidence(p, hud, camera)) yield return step;
            foreach (var step in GraphicsRound21GameplayHudEvidence(p, hud, camera)) yield return step;
            foreach (var step in GraphicsRound22Evidence(p, hud, camera)) yield return step;
            p.StartNewCampaign(); p.QuitGame();
            Note("PASS 图形证据：" + Evidence + "；URP真实渲染，Unity桌面验证，非PICO真机。");
            }
            finally
            {
                if (hud != null)
                {
                    onFocus.Invoke(hud, new object[] { savedFocused });
                    onPause.Invoke(hud, new object[] { savedPaused });
                }
            }
        }

        private static IEnumerable GraphicsPlanAMenuEvidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var checkpointJsonField = typeof(VRPlayerController).GetField("_checkpointJson", flags);
            var checkpointWonField = typeof(VRPlayerController).GetField("_checkpointWon", flags);
            camera.transform.localRotation = Quaternion.identity;

            // 1. Ready Home without checkpoint ("开始行动").
            p.QuitGame();
            checkpointJsonField?.SetValue(p, string.Empty);
            checkpointWonField?.SetValue(p, false);
            p.ResetMenuState();
            hud.RefreshNow();
            foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
            Capture(camera, "menu-a-home-new");

            // 2. Ready Home with active checkpoint ("继续战役") and all Ready subpages.
            SelectFixtureMission(p, 2);
            p.Sim.UnlockedStage = 5;
            p.QuitGame();
            foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
            CheckActiveStage(p);
            Capture(camera, "menu-a-home-continue");

            p.OpenMenuPage(MenuPage.Missions);
            foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
            Capture(camera, "menu-a-missions");

            p.OpenMenuPage(MenuPage.Settings);
            foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
            Capture(camera, "menu-a-settings");

            p.OpenMenuPage(MenuPage.Controls);
            foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
            var bodyField = typeof(ShanghaiVRHud).GetField("_body", flags);
            var cheatPlatesField = typeof(ShanghaiVRHud).GetField("_cheatPlates", flags);
            var bodyText = bodyField?.GetValue(hud) as Text;
            var cheatPlates = cheatPlatesField?.GetValue(hud) as Image[];
            Require(bodyText != null && cheatPlates != null && cheatPlates.Length > 0,
                "Graphics menu-a-controls reflection fields missing.");
            Require(bodyText.alignment == TextAnchor.MiddleLeft && Mathf.Approximately(bodyText.lineSpacing, 1.22f) &&
                bodyText.fontSize == 24 && Mathf.Approximately(cheatPlates[0].rectTransform.anchoredPosition.y, -118f),
                $"Graphics menu-a-controls layout mismatch: align={bodyText.alignment} spacing={bodyText.lineSpacing} font={bodyText.fontSize} backY={cheatPlates[0].rectTransform.anchoredPosition.y}.");
            var ctrlGen = new TextGenerator();
            var ctrlSettings = bodyText.GetGenerationSettings(bodyText.rectTransform.rect.size);
            foreach (var line in bodyText.text.Split('\n'))
            {
                float lineW = ctrlGen.GetPreferredWidth(line, ctrlSettings);
                Require(lineW <= 840f, $"Graphics menu-a-controls line wrapped: width={lineW} > 840 ({line}).");
            }
            Require(bodyText.preferredHeight <= 316.5f,
                $"Graphics menu-a-controls preferredHeight overflow: {bodyText.preferredHeight} > 316.5.");
            Capture(camera, "menu-a-controls");

            p.OpenMenuPage(MenuPage.ConfirmNewCampaign);
            foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
            Require(bodyText.alignment == TextAnchor.MiddleCenter && Mathf.Approximately(bodyText.lineSpacing, 1f),
                $"Graphics menu-a-confirm-new leaked Controls alignment/spacing: align={bodyText.alignment} spacing={bodyText.lineSpacing}.");
            Capture(camera, "menu-a-confirm-new");

            // 3. Paused Home ("继续行动") and Assist subpage.
            p.StartNewCampaign();
            p.TogglePause();
            foreach (var step in WaitMenuSettled(hud, GamePhase.Paused)) yield return step;
            Capture(camera, "menu-a-pause-home");

            p.OpenMenuPage(MenuPage.Assist);
            foreach (var step in WaitMenuSettled(hud, GamePhase.Paused)) yield return step;
            Capture(camera, "menu-a-pause-assist");

            // 4. Paused Home with active Safety prompt (verifies non-overlapping Safety/Action/Footer layout).
            p.OpenMenuPage(MenuPage.Home);
            InvokePlayer(p, "PauseForSafety", "头显或手柄追踪暂时中断，请恢复追踪。");
            foreach (var step in WaitMenuSettled(hud, GamePhase.Paused)) yield return step;
            Capture(camera, "menu-a-pause-safety");

            p.QuitGame();
        }

        private static IEnumerable GraphicsWeaponPauseEvidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var reloadTiltField = typeof(VRPlayerController).GetField("_reloadTilt", flags);
            var reloadDipField = typeof(VRPlayerController).GetField("_reloadDip", flags);
            var recoilKickField = typeof(VRPlayerController).GetField("_recoilKick", flags);
            Require(reloadTiltField != null && reloadDipField != null && recoilKickField != null,
                "Weapon pause graphics fixture reflection hooks are missing.");
            float savedTimeScale = Time.timeScale;
            Vector3 savedRightPos = p.RightController.localPosition;
            Quaternion savedRightRot = p.RightController.localRotation;
            try
            {
                Time.timeScale = 1f;
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;
                p.RightController.localPosition = new Vector3(0.25f, 1.50f, 0.50f);
                p.RightController.localRotation = Quaternion.identity;
                p.StartNewCampaign();
                foreach (var step in WaitPlayingSettled(p, hud, "weapon-pause-enter")) yield return step;
                Require(p.Sim.TryShoot(null, false, out _, out _, out _) && p.Sim.RequestReload() && p.Sim.ReloadLeft > 0f,
                    "Weapon pause graphics fixture could not trigger real reload.");
                float deadline = Time.realtimeSinceStartup + 1.0f;
                while ((float)reloadTiltField.GetValue(p) < 24f && Time.realtimeSinceStartup < deadline) yield return null;
                float preTilt = (float)reloadTiltField.GetValue(p);
                Require(preTilt >= 24f && p.Sim.ReloadLeft > 0.25f,
                    $"Weapon pause pre-frame did not reach reload tilt: tilt={preTilt} reloadLeft={p.Sim.ReloadLeft}.");
                Capture(camera, "weapon-pause-pre");

                // First frame after active TogglePause: weapon must NOT snap to zero.
                p.TogglePause();
                yield return null;
                float firstTilt = (float)reloadTiltField.GetValue(p);
                Require(p.Sim.Phase == GamePhase.Paused && firstTilt > 8f,
                    $"Weapon pause first frame snapped to zero: pre={preTilt} first={firstTilt}.");
                Capture(camera, "weapon-pause-first");

                // Mid-settle frame: always advance at least one real frame and target a ratio of firstTilt.
                float midTarget = Mathf.Max(0.75f, firstTilt * 0.72f);
                deadline = Time.realtimeSinceStartup + 1.0f;
                do { yield return null; }
                while ((float)reloadTiltField.GetValue(p) > midTarget && Time.realtimeSinceStartup < deadline);
                float midTilt = (float)reloadTiltField.GetValue(p);
                Require(midTilt > 0.5f && midTilt < firstTilt,
                    $"Weapon pause mid frame did not capture smooth intermediate settle: first={firstTilt} mid={midTilt} target={midTarget}.");
                Capture(camera, "weapon-pause-mid");

                // Settled frame: smoothly returned to exact neutral zero.
                deadline = Time.realtimeSinceStartup + 1.2f;
                while (((float)reloadTiltField.GetValue(p) > 0.001f || (float)reloadDipField.GetValue(p) > 0.0001f) &&
                       Time.realtimeSinceStartup < deadline)
                    yield return null;
                Require((float)reloadTiltField.GetValue(p) == 0f && (float)reloadDipField.GetValue(p) == 0f &&
                    (float)recoilKickField.GetValue(p) == 0f,
                    $"Weapon pause did not settle to zero: tilt={reloadTiltField.GetValue(p)} dip={reloadDipField.GetValue(p)} kick={recoilKickField.GetValue(p)}.");
                Capture(camera, "weapon-pause-settled");

                // Resumed frame: Playing resumes real reload and smoothly re-tilts.
                p.TogglePause();
                deadline = Time.realtimeSinceStartup + 1.2f;
                while ((hud.MenuCanvasActive || (float)reloadTiltField.GetValue(p) < 12f) &&
                       p.Sim.ReloadLeft > 0f && Time.realtimeSinceStartup < deadline)
                    yield return null;
                float resumedTilt = (float)reloadTiltField.GetValue(p);
                Require(p.Sim.Phase == GamePhase.Playing && resumedTilt >= 12f,
                    $"Weapon pause resumed frame did not smoothly re-enter reload tilt: phase={p.Sim.Phase} tilt={resumedTilt} reloadLeft={p.Sim.ReloadLeft}.");
                Capture(camera, "weapon-pause-resumed");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                p.RightController.localPosition = savedRightPos;
                p.RightController.localRotation = savedRightRot;
            }
        }

        private static IEnumerable GraphicsMenuOcclusionEvidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            var hudFlags = BindingFlags.Instance | BindingFlags.NonPublic;
            var menuField = typeof(ShanghaiVRHud).GetField("_menu", hudFlags);
            var menuMaterialField = typeof(ShanghaiVRHud).GetField("_menuMaterial", hudFlags);
            var footerField = typeof(ShanghaiVRHud).GetField("_footer", hudFlags);
            var rawMaterialField = typeof(Graphic).GetField("m_Material", hudFlags);
            Require(menuField != null && menuMaterialField != null && footerField != null && rawMaterialField != null,
                "Menu occlusion graphics check reflection hooks are missing.");

            float savedTimeScale = Time.timeScale;
            Vector3 savedCamPos = camera.transform.localPosition;
            Quaternion savedCamRot = camera.transform.localRotation;
            Graphic[] menuGraphics = null;
            Material[] savedMenuRawMaterials = null;
            bool materialsRestored = true;
            try
            {
                Time.timeScale = 1f;
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;

                SelectFixtureMission(p, 2);
                p.Sim.UnlockedStage = 5;
                p.QuitGame();
                foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
                CheckActiveStage(p);
                p.OpenMenuPage(MenuPage.Missions);
                foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;

                var menuCanvas = menuField.GetValue(hud) as Canvas;
                var runtimeMenuMat = menuMaterialField.GetValue(hud) as Material;
                var footerText = footerField.GetValue(hud) as Text;
                Require(menuCanvas != null && runtimeMenuMat != null && footerText != null,
                    "Menu occlusion fixture is missing _menu, _menuMaterial, or _footer.");
                Require(p.Sim.StageIndex == 2 && p.Sim.Phase == GamePhase.Ready && p.CurrentMenuPage == MenuPage.Missions,
                    $"Menu occlusion fixture precondition failed: stage={p.Sim.StageIndex} phase={p.Sim.Phase} page={p.CurrentMenuPage}.");
                Require(Mathf.Abs(menuCanvas.transform.localPosition.z - 1.75f) < 0.001f,
                    $"Menu distance violated 1.75m constraint: z={menuCanvas.transform.localPosition.z}.");

                Material defaultGraphicMat = Graphic.defaultGraphicMaterial;
                Require(defaultGraphicMat != null, "Graphic.defaultGraphicMaterial is null.");
                Material fontMat = hud.UIFont != null ? hud.UIFont.material : null;
                Require(!ReferenceEquals(runtimeMenuMat, defaultGraphicMat) &&
                    (fontMat == null || !ReferenceEquals(runtimeMenuMat, fontMat)) &&
                    runtimeMenuMat.renderQueue == 3900,
                    $"Runtime _menuMaterial isolation/queue failed: queue={runtimeMenuMat.renderQueue}.");
                int defaultQueueBefore = defaultGraphicMat.renderQueue;
                bool defaultHasZTest = defaultGraphicMat.HasProperty("unity_GUIZTestMode");
                int defaultZTestBefore = defaultHasZTest ? defaultGraphicMat.GetInt("unity_GUIZTestMode") : -1;
                int fontQueueBefore = fontMat != null ? fontMat.renderQueue : -1;
                bool fontHasZTest = fontMat != null && fontMat.HasProperty("unity_GUIZTestMode");
                int fontZTestBefore = fontHasZTest ? fontMat.GetInt("unity_GUIZTestMode") : -1;

                menuGraphics = menuCanvas.GetComponentsInChildren<Graphic>(true);
                Require(menuGraphics.Length > 0, "Menu occlusion fixture found no menu Graphics.");
                savedMenuRawMaterials = new Material[menuGraphics.Length];
                for (int i = 0; i < menuGraphics.Length; i++)
                {
                    savedMenuRawMaterials[i] = rawMaterialField.GetValue(menuGraphics[i]) as Material;
                    Require(ReferenceEquals(savedMenuRawMaterials[i], runtimeMenuMat) &&
                        ReferenceEquals(menuGraphics[i].material, runtimeMenuMat),
                        "Menu Graphic is not using runtime _menuMaterial: " + menuGraphics[i].name);
                }

                var nonMenuGraphics = p.GetComponentsInChildren<Graphic>(true)
                    .Where(g => !g.transform.IsChildOf(menuCanvas.transform)).ToArray();
                var savedNonMenuRawMaterials = nonMenuGraphics
                    .Select(g => rawMaterialField.GetValue(g) as Material).ToArray();
                var savedNonMenuMaterials = nonMenuGraphics.Select(g => g.material).ToArray();
                for (int i = 0; i < nonMenuGraphics.Length; i++)
                    Require(!ReferenceEquals(savedNonMenuRawMaterials[i], runtimeMenuMat) &&
                        !ReferenceEquals(savedNonMenuMaterials[i], runtimeMenuMat),
                        "Non-menu Graphic unexpectedly uses runtime _menuMaterial: " + nonMenuGraphics[i].name);
                var reticleRenderer = FindEffect("White cross reticle - outlined")?.GetComponent<Renderer>();
                int reticleQueueBefore = reticleRenderer != null && reticleRenderer.sharedMaterial != null
                    ? reticleRenderer.sharedMaterial.renderQueue : -1;
                Require(reticleQueueBefore < 0 || reticleQueueBefore >= 4000,
                    $"Reticle overlay renderQueue unexpected: {reticleQueueBefore}.");

                string sampleImgRenderInfo = "none", footerRenderInfo = "none";
                var sampleImage = menuGraphics.OfType<Image>().FirstOrDefault();
                if (sampleImage != null && sampleImage.materialForRendering != null)
                {
                    var m = sampleImage.materialForRendering;
                    bool hp = m.HasProperty("unity_GUIZTestMode");
                    sampleImgRenderInfo = $"shader={m.shader.name},queue={m.renderQueue},hasProp={hp},val={(hp ? m.GetInt("unity_GUIZTestMode") : -1)}";
                }
                if (footerText.materialForRendering != null)
                {
                    var m = footerText.materialForRendering;
                    bool hp = m.HasProperty("unity_GUIZTestMode");
                    footerRenderInfo = $"shader={m.shader.name},queue={m.renderQueue},hasProp={hp},val={(hp ? m.GetInt("unity_GUIZTestMode") : -1)}";
                }

                Color32[] runtimePixels = null, beforePixels = null, restoredPixels = null;
                Capture(camera, "menu-occ-runtime", inspect: px => runtimePixels = px);

                // Temporarily revert _menu Graphics to null (default UI/Default) to capture the un-patched baseline.
                materialsRestored = false;
                try
                {
                    for (int i = 0; i < menuGraphics.Length; i++)
                        menuGraphics[i].material = null;
                    yield return null;
                    CheckHud(hud, GamePhase.Ready);
                    Capture(camera, "menu-occ-before", inspect: px => beforePixels = px);
                }
                finally
                {
                    for (int i = 0; i < menuGraphics.Length; i++)
                        if (menuGraphics[i] != null) menuGraphics[i].material = savedMenuRawMaterials[i];
                    materialsRestored = true;
                }

                yield return null;
                CheckHud(hud, GamePhase.Ready);
                Require(runtimeMenuMat != null, "Runtime _menuMaterial was unexpectedly destroyed.");
                for (int i = 0; i < menuGraphics.Length; i++)
                    Require(ReferenceEquals(rawMaterialField.GetValue(menuGraphics[i]) as Material, runtimeMenuMat),
                        "Menu Graphic did not restore runtime _menuMaterial: " + menuGraphics[i].name);
                Require(defaultGraphicMat.renderQueue == defaultQueueBefore &&
                    (!defaultHasZTest || defaultGraphicMat.GetInt("unity_GUIZTestMode") == defaultZTestBefore),
                    "Global Graphic.defaultGraphicMaterial was mutated.");
                Require(fontMat == null || (fontMat.renderQueue == fontQueueBefore &&
                    (!fontHasZTest || fontMat.GetInt("unity_GUIZTestMode") == fontZTestBefore)),
                    "UIFont.material was mutated.");
                for (int i = 0; i < nonMenuGraphics.Length; i++)
                    Require(ReferenceEquals(rawMaterialField.GetValue(nonMenuGraphics[i]) as Material, savedNonMenuRawMaterials[i]) &&
                        ReferenceEquals(nonMenuGraphics[i].material, savedNonMenuMaterials[i]),
                        "Non-menu Graphic material changed: " + nonMenuGraphics[i].name);
                if (reticleRenderer != null && reticleRenderer.sharedMaterial != null)
                    Require(reticleRenderer.sharedMaterial.renderQueue == reticleQueueBefore &&
                        reticleRenderer.sharedMaterial.renderQueue >= 4000,
                        "Reticle overlay renderQueue changed.");

                Capture(camera, "menu-occ-restored", inspect: px => restoredPixels = px);

                RectInt footerRect = ProjectRectTransformToPixels(camera, footerText.rectTransform, 1280, 720);
                int fullRuntimeDiff = CountDifferentPixels(beforePixels, runtimePixels, new RectInt(0, 0, 1280, 720));
                int footerRuntimeDiff = CountDifferentPixels(beforePixels, runtimePixels, footerRect);
                int fullRestoredDiff = CountDifferentPixels(runtimePixels, restoredPixels, new RectInt(0, 0, 1280, 720));
                int footerRestoredDiff = CountDifferentPixels(runtimePixels, restoredPixels, footerRect);
                Note($"Runtime菜单覆盖校验 menu-occ（银行1.75m，仅_menu子Graphic）：shader={runtimeMenuMat.shader.name} queue={runtimeMenuMat.renderQueue}；" +
                    $"imgRender=[{sampleImgRenderInfo}]；footerRender=[{footerRenderInfo}]；" +
                    $"diff(before->runtime): full={fullRuntimeDiff}, footerRect({footerRect.x},{footerRect.y},{footerRect.width}x{footerRect.height})={footerRuntimeDiff}；" +
                    $"diff(runtime->restored): full={fullRestoredDiff}, footer={footerRestoredDiff}；" +
                    $"仅桌面URP验证，不代表PICO 4 Ultra真机双眼立体舒适度验收。");
            }
            finally
            {
                if (!materialsRestored && menuGraphics != null && savedMenuRawMaterials != null)
                {
                    for (int i = 0; i < menuGraphics.Length; i++)
                        if (menuGraphics[i] != null) menuGraphics[i].material = savedMenuRawMaterials[i];
                }
                Time.timeScale = savedTimeScale;
                camera.transform.localPosition = savedCamPos;
                camera.transform.localRotation = savedCamRot;
                p.QuitGame();
            }
        }

        private static IEnumerable GraphicsRound16Evidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var bodyField = typeof(ShanghaiVRHud).GetField("_body", flags);
            var journalField = typeof(ShanghaiVRHud).GetField("_journal", flags);
            var statsField = typeof(ShanghaiVRHud).GetField("_stats", flags);
            var safetyField = typeof(ShanghaiVRHud).GetField("_safety", flags);
            var actionPlateField = typeof(ShanghaiVRHud).GetField("_actionPlate", flags);
            var footerField = typeof(ShanghaiVRHud).GetField("_footer", flags);
            Require(hud != null && bodyField != null && journalField != null && statsField != null &&
                safetyField != null && actionPlateField != null && footerField != null,
                "Round 16 graphics check reflection hooks are missing.");

            float savedTimeScale = Time.timeScale;
            Vector3 savedCamPos = camera.transform.localPosition;
            Quaternion savedCamRot = camera.transform.localRotation;
            try
            {
                Time.timeScale = 1f;
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;

                void AssertActiveRowsClear(string label)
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
                            Require(botI >= topJ - 0.5f || botJ >= topI - 0.5f,
                                $"{label} HUD rows overlapped: {active[i].name}=[{botI},{topI}] vs {active[j].name}=[{botJ},{topJ}].");
                        }
                    }
                }

                // 1. Real settled GamePhase.Lost at stage 2 beat 1.
                SelectFixtureMission(p, 2);
                foreach (var tick in DisplayStation(p, 1)) yield return tick;
                p.Sim.ApplyPlayerDamage(999);
                foreach (var step in WaitMenuSettled(hud, GamePhase.Lost)) yield return step;
                string lostText = CheckHud(hud, GamePhase.Lost);
                Require(!lostText.Contains("进行中") && lostText.Contains("失败位置") && lostText.Contains("第 2/4 段") &&
                    lostText.Contains("存档起点") && lostText.Contains("第 1 段"),
                    "Graphics hud-Lost copy mismatch: " + lostText);
                AssertActiveRowsClear("hud-Lost");
                Capture(camera, "hud-Lost");

                // 2. Real settled Paused ConfirmSwitchMission at stage 2 beat 1 -> target stage 1.
                SelectFixtureMission(p, 2);
                foreach (var tick in DisplayStation(p, 1)) yield return tick;
                p.TogglePause();
                p.OpenMenuPage(MenuPage.Missions);
                p.SelectMission(-1);
                p.ConfirmMenuSelection();
                Require(p.Sim.Phase == GamePhase.Paused && p.CurrentMenuPage == MenuPage.ConfirmSwitchMission && p.MenuCursor == 0,
                    $"Graphics menu-a-confirm-switch precondition failed: phase={p.Sim.Phase} page={p.CurrentMenuPage} cursor={p.MenuCursor}.");
                foreach (var step in WaitMenuSettled(hud, GamePhase.Paused)) yield return step;
                string switchText = CheckHud(hud, GamePhase.Paused);
                Require(switchText.Contains("确认切换任务") && switchText.Contains("取消"),
                    "Graphics menu-a-confirm-switch copy mismatch: " + switchText);
                AssertActiveRowsClear("menu-a-confirm-switch");
                Capture(camera, "menu-a-confirm-switch");

                Note("PASS Round16图形证据：输出真实稳态 hud-Lost.png 与 menu-a-confirm-switch.png，文案与排版无重叠；桌面URP验证，不代表PICO真机双目体验。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                camera.transform.localPosition = savedCamPos;
                camera.transform.localRotation = savedCamRot;
                p.QuitGame();
            }
        }

        private static IEnumerable GraphicsRound17Evidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var secondaryDownAtField = typeof(VRPlayerController).GetField("_secondaryDownAt", flags);
            var secondaryLongUsedField = typeof(VRPlayerController).GetField("_secondaryLongUsed", flags);
            var playerFocusedField = typeof(VRPlayerController).GetField("_hasFocus", flags);
            var playerPausedField = typeof(VRPlayerController).GetField("_applicationPaused", flags);
            var statusHudField = typeof(ShanghaiVRHud).GetField("_statusHud", flags);
            var statusRootField = typeof(ShanghaiVRHud).GetField("_statusQuitHoldRoot", flags);
            var statusBarField = typeof(ShanghaiVRHud).GetField("_statusQuitHoldBar", flags);
            var menuRootField = typeof(ShanghaiVRHud).GetField("_menuQuitHoldRoot", flags);
            var menuBarField = typeof(ShanghaiVRHud).GetField("_menuQuitHoldBar", flags);
            var hudFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var hudPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var hudOnFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var hudOnPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            Require(hud != null && secondaryDownAtField != null && secondaryLongUsedField != null &&
                playerFocusedField != null && playerPausedField != null &&
                statusHudField != null && statusRootField != null && statusBarField != null &&
                menuRootField != null && menuBarField != null && hudFocusedField != null &&
                hudPausedField != null && hudOnFocus != null && hudOnPause != null,
                "Round 17 graphics check reflection hooks are missing.");

            var statusHudCanvas = statusHudField.GetValue(hud) as Canvas;
            var statusRoot = statusRootField.GetValue(hud) as GameObject;
            var statusBar = statusBarField.GetValue(hud) as Image;
            var menuRoot = menuRootField.GetValue(hud) as GameObject;
            var menuBar = menuBarField.GetValue(hud) as Image;
            Require(statusHudCanvas != null && statusRoot != null && statusBar != null &&
                menuRoot != null && menuBar != null,
                "Round 17 graphics check HUD quit-hold objects are missing.");

            float savedTimeScale = Time.timeScale;
            Vector3 savedCamPos = camera.transform.localPosition;
            Quaternion savedCamRot = camera.transform.localRotation;
            Vector3 savedLeftPos = p.LeftController.localPosition;
            Quaternion savedLeftRot = p.LeftController.localRotation;
            Vector3 savedRightPos = p.RightController.localPosition;
            Quaternion savedRightRot = p.RightController.localRotation;
            bool savedHudFocused = (bool)hudFocusedField.GetValue(hud);
            bool savedHudPaused = (bool)hudPausedField.GetValue(hud);
            bool savedPlayerFocused = (bool)playerFocusedField.GetValue(p);
            bool savedPlayerPaused = (bool)playerPausedField.GetValue(p);
            float savedSecondaryDownAt = (float)secondaryDownAtField.GetValue(p);
            bool savedSecondaryLongUsed = (bool)secondaryLongUsedField.GetValue(p);
            Transform statusHudTransform = statusHudCanvas.transform;
            Transform savedStatusParent = statusHudTransform.parent;
            Vector3 savedStatusLocalPos = statusHudTransform.localPosition;
            Quaternion savedStatusLocalRot = statusHudTransform.localRotation;
            Vector3 savedStatusLocalScale = statusHudTransform.localScale;
            var weaponHudCanvas = p.GetComponentsInChildren<Canvas>(true)
                .SingleOrDefault(c => c.name == "Weapon HUD");
            Require(weaponHudCanvas != null && statusRoot.transform.parent == weaponHudCanvas.transform,
                $"Round 17 graphics check _statusQuitHoldRoot parent is not Weapon HUD Canvas: {statusRoot.transform.parent?.name}.");
            var statusRootRect = (RectTransform)statusRoot.transform;
            var statusLabel = statusRoot.GetComponentsInChildren<Text>(true)
                .FirstOrDefault(t => t.name == "Status Quit Hold Label");
            Require(statusLabel != null, "Round 17 graphics check Status Quit Hold Label is missing.");
            var weaponFrameTransform = weaponHudCanvas.transform.Find("Weapon Frame") ?? weaponHudCanvas.transform.Find("Weapon Background");
            Require(weaponFrameTransform != null, "Round 17 graphics check Weapon Frame/Background missing under Weapon HUD.");
            float frameBottom = -((RectTransform)weaponFrameTransform).rect.height * 0.5f;
            float quitHoldTop = statusRootRect.localPosition.y + statusRootRect.sizeDelta.y * statusRootRect.localScale.y * 0.5f;
            float quitHoldGap = frameBottom - quitHoldTop;
            Require(Vector3.Distance(statusRootRect.localScale, new Vector3(1.25f, 1.25f, 1f)) < 0.001f &&
                quitHoldGap >= 6f && quitHoldGap <= 20f &&
                Vector2.Distance(statusRootRect.sizeDelta, new Vector2(304f, 34f)) < 0.01f,
                $"Unexpected _statusQuitHoldRoot layout: scale={statusRootRect.localScale} pos={statusRootRect.localPosition} size={statusRootRect.sizeDelta} gap={quitHoldGap:F2} (frameBottom={frameBottom:F2}, quitTop={quitHoldTop:F2}).");
            Require(statusLabel.fontSize == 16 && statusLabel.preferredHeight <= statusLabel.rectTransform.rect.height + 0.5f,
                $"Status Quit Hold Label font/height invalid: fontSize={statusLabel.fontSize} preferred={statusLabel.preferredHeight} rectH={statusLabel.rectTransform.rect.height}.");

            void ClearHoldTimer()
            {
                secondaryDownAtField.SetValue(p, -1f);
                secondaryLongUsedField.SetValue(p, false);
            }

            float SampleHold(float holdStart, GamePhase expectedPhase, bool expectStatusRoot, string shotName)
            {
                secondaryLongUsedField.SetValue(p, false);
                secondaryDownAtField.SetValue(p, holdStart);
                hud.RefreshNow();
                float progress = p.SecondaryQuitProgress;
                Require(p.Sim.Phase == expectedPhase && progress > 0f && progress < 1f,
                    $"{shotName} unexpected phase/progress: phase={p.Sim.Phase} progress={progress}.");
                if (expectStatusRoot)
                {
                    Require(statusRoot.activeSelf && statusRoot.activeInHierarchy && statusBar.rectTransform.localScale.x > 0f,
                        $"{shotName} expected _statusQuitHoldRoot active with bar scale.x > 0.");
                    Require(!menuRoot.activeSelf && menuBar.rectTransform.localScale.x == 0f,
                        $"{shotName} expected _menuQuitHoldRoot hidden with bar scale.x == 0.");
                }
                else
                {
                    Require(menuRoot.activeSelf && menuRoot.activeInHierarchy && menuBar.rectTransform.localScale.x > 0f,
                        $"{shotName} expected _menuQuitHoldRoot active with bar scale.x > 0.");
                    Require(!statusRoot.activeSelf && statusBar.rectTransform.localScale.x == 0f,
                        $"{shotName} expected _statusQuitHoldRoot hidden with bar scale.x == 0.");
                }
                Capture(camera, shotName);
                ClearHoldTimer();
                return progress;
            }

            void AssertClearedAndCapture(GamePhase expectedPhase, string shotName)
            {
                ClearHoldTimer();
                hud.RefreshNow();
                Require(p.Sim.Phase == expectedPhase && p.SecondaryQuitProgress == 0f,
                    $"{shotName} expected phase={expectedPhase} and progress=0, got phase={p.Sim.Phase} progress={p.SecondaryQuitProgress}.");
                Require(!statusRoot.activeSelf && statusBar.rectTransform.localScale.x == 0f &&
                    !menuRoot.activeSelf && menuBar.rectTransform.localScale.x == 0f,
                    $"{shotName} expected both quit-hold roots hidden and both bar scale.x == 0.");
                Capture(camera, shotName);
            }

            try
            {
                Time.timeScale = 1f;
                hudOnFocus.Invoke(hud, new object[] { true });
                hudOnPause.Invoke(hud, new object[] { false });
                playerFocusedField.SetValue(p, true);
                playerPausedField.SetValue(p, false);
                ClearHoldTimer();

                // 1. Real Playing: normal right-hand weapon-holding view (early, mid, normal, cancel).
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;
                p.LeftController.localPosition = new Vector3(-0.22f, 1.45f, 0.55f);
                p.LeftController.localRotation = Quaternion.Euler(-55f, 0f, 0f);
                p.RightController.localPosition = new Vector3(0.25f, 1.50f, 0.50f);
                p.RightController.localRotation = Quaternion.identity;
                p.StartNewCampaign();
                foreach (var step in WaitPlayingSettled(p, hud, "quit-hold-playing-enter")) yield return step;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));

                float playStart = Time.unscaledTime;
                float deadline = Time.realtimeSinceStartup + 2.0f;
                while (Time.unscaledTime - playStart < 0.24f && Time.realtimeSinceStartup < deadline)
                    yield return null;
                float playEarly = SampleHold(playStart, GamePhase.Playing, true, "quit-hold-playing-early");

                float playMidTarget = Mathf.Min(1.05f, Mathf.Max(0.72f, (Time.unscaledTime - playStart) + 0.25f));
                deadline = Time.realtimeSinceStartup + 2.0f;
                while (Time.unscaledTime - playStart < playMidTarget && Time.realtimeSinceStartup < deadline)
                    yield return null;
                float playMid = SampleHold(playStart, GamePhase.Playing, true, "quit-hold-playing-mid");
                Require(playMid > playEarly, $"Playing mid progress ({playMid}) must exceed early ({playEarly}).");
                SampleHold(Mathf.Max(playStart, Time.unscaledTime - 0.6f), GamePhase.Playing, true, "quit-hold-playing-normal");

                yield return null;
                AssertClearedAndCapture(GamePhase.Playing, "quit-hold-playing-cancel");

                statusHudTransform.SetParent(savedStatusParent, false);
                statusHudTransform.localPosition = savedStatusLocalPos;
                statusHudTransform.localRotation = savedStatusLocalRot;
                statusHudTransform.localScale = savedStatusLocalScale;
                camera.transform.localPosition = savedCamPos;
                camera.transform.localRotation = savedCamRot;

                // 2. Real Paused: real menu camera angle (early, mid, cancel).
                p.TogglePause();
                foreach (var step in WaitMenuSettled(hud, GamePhase.Paused)) yield return step;

                float pauseStart = Time.unscaledTime;
                deadline = Time.realtimeSinceStartup + 2.0f;
                while (Time.unscaledTime - pauseStart < 0.24f && Time.realtimeSinceStartup < deadline)
                    yield return null;
                float pauseEarly = SampleHold(pauseStart, GamePhase.Paused, false, "quit-hold-paused-early");

                float pauseMidTarget = Mathf.Min(1.05f, Mathf.Max(0.72f, (Time.unscaledTime - pauseStart) + 0.25f));
                deadline = Time.realtimeSinceStartup + 2.0f;
                while (Time.unscaledTime - pauseStart < pauseMidTarget && Time.realtimeSinceStartup < deadline)
                    yield return null;
                float pauseMid = SampleHold(pauseStart, GamePhase.Paused, false, "quit-hold-paused-mid");
                Require(pauseMid > pauseEarly, $"Paused mid progress ({pauseMid}) must exceed early ({pauseEarly}).");

                yield return null;
                AssertClearedAndCapture(GamePhase.Paused, "quit-hold-paused-cancel");

                // 3. Real Ready: real menu camera angle, both roots hidden & bar scale.x == 0.
                p.QuitGame();
                foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
                AssertClearedAndCapture(GamePhase.Ready, "quit-hold-ready");

                Note("PASS Round17图形证据：Playing/Paused 长按退出进度条 early/mid/cancel、正常持枪视角 quit-hold-playing-normal 与 Ready 隐藏态共 8 张图校验通过。");
            }
            finally
            {
                if (statusHudTransform != null)
                {
                    statusHudTransform.SetParent(savedStatusParent, false);
                    statusHudTransform.localPosition = savedStatusLocalPos;
                    statusHudTransform.localRotation = savedStatusLocalRot;
                    statusHudTransform.localScale = savedStatusLocalScale;
                }
                camera.transform.localPosition = savedCamPos;
                camera.transform.localRotation = savedCamRot;
                p.LeftController.localPosition = savedLeftPos;
                p.LeftController.localRotation = savedLeftRot;
                p.RightController.localPosition = savedRightPos;
                p.RightController.localRotation = savedRightRot;
                Time.timeScale = savedTimeScale;
                secondaryDownAtField.SetValue(p, savedSecondaryDownAt);
                secondaryLongUsedField.SetValue(p, savedSecondaryLongUsed);
                playerFocusedField.SetValue(p, savedPlayerFocused);
                playerPausedField.SetValue(p, savedPlayerPaused);
                hudOnFocus.Invoke(hud, new object[] { savedHudFocused });
                hudOnPause.Invoke(hud, new object[] { savedHudPaused });
                p.QuitGame();
            }
        }

        private static IEnumerable GraphicsRound18Evidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.NonPublic;
            var reticleSetter = typeof(VRPlayerController).GetProperty("ReticleVisible", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetSetMethod(true);
            var simAmmoField = typeof(GameSimulation).GetField("_ammo", flags);
            var reloadTextField = typeof(ShanghaiVRHud).GetField("_reloadText", flags);
            var grenadeTextField = typeof(ShanghaiVRHud).GetField("_grenadeText", flags);
            var paperField = typeof(ShanghaiVRHud).GetField("Paper", staticFlags);
            var dangerField = typeof(ShanghaiVRHud).GetField("Danger", staticFlags);
            Require(hud != null && reticleSetter != null && simAmmoField != null &&
                reloadTextField != null && grenadeTextField != null &&
                paperField != null && dangerField != null,
                "Round 18 graphics check reflection hooks are missing.");

            var reloadText = reloadTextField.GetValue(hud) as Text;
            var grenadeText = grenadeTextField.GetValue(hud) as Text;
            var simAmmo = simAmmoField.GetValue(p.Sim) as int[];
            Require(reloadText != null && grenadeText != null && simAmmo != null,
                "Round 18 graphics check HUD/sim fields are missing.");
            Color paperColor = (Color)paperField.GetValue(null);
            Color dangerColor = (Color)dangerField.GetValue(null);

            float savedTimeScale = Time.timeScale;
            Vector3 savedCamPos = camera.transform.localPosition;
            Quaternion savedCamRot = camera.transform.localRotation;
            Vector3 savedLeftPos = p.LeftController.localPosition;
            Quaternion savedLeftRot = p.LeftController.localRotation;
            Vector3 savedRightPos = p.RightController.localPosition;
            Quaternion savedRightRot = p.RightController.localRotation;
            bool savedReticleVisible = p.ReticleVisible;
            bool savedLegacyCamera = p.Sim.LegacyCameraEnabled;
            bool savedCheatNoReload = p.Sim.CheatNoReload;
            int savedUnlockedStage = p.Sim.UnlockedStage;
            GameObject aimWall = null;

            void AssertTextAndColor(Text label, string expectedText, Color expectedColor, string caseName)
            {
                Require(p.Sim.Phase == GamePhase.Playing, $"{caseName} expected Playing phase, got {p.Sim.Phase}.");
                Require(label.text == expectedText, $"{caseName} text mismatch: expected '{expectedText}', got '{label.text}'.");
                Color actual = label.color;
                Require(Mathf.Abs(actual.r - expectedColor.r) < 0.01f &&
                    Mathf.Abs(actual.g - expectedColor.g) < 0.01f &&
                    Mathf.Abs(actual.b - expectedColor.b) < 0.01f &&
                    Mathf.Abs(actual.a - expectedColor.a) < 0.01f,
                    $"{caseName} color mismatch: expected {expectedColor}, got {actual}.");
            }

            try
            {
                // State fixtures only (not real shot tests): verify Round 18 HUD priority & left-grenade copy in URP.
                Time.timeScale = 1f;
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;
                p.LeftController.localPosition = new Vector3(-0.22f, 1.45f, 0.55f);
                p.LeftController.localRotation = Quaternion.Euler(-55f, 0f, 0f);
                p.RightController.localPosition = new Vector3(0.25f, 1.50f, 0.50f);
                p.RightController.localRotation = Quaternion.identity;

                SelectFixtureMission(p, 2);
                p.Sim.LegacyCameraEnabled = true;
                foreach (var step in WaitPlayingSettled(p, hud, "hud-r18-enter")) yield return step;
                reticleSetter.Invoke(p, new object[] { false });
                Require(!p.ReticleVisible, "Round 18 fixture failed to hide reticle without PlayerPrefs.");

                // Inline check: Gun ready with ammo + reticle hidden -> reticle hint.
                Require(p.Sim.Equip(EquipmentType.Gun), "Round 18 inline Gun ready equip failed.");
                p.Sim.Ammo = 10; p.Sim.Reserve = 30; p.Sim.ReloadLeft = 0f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "准心隐藏 · 右摇杆按下显示", paperColor, "r18-inline-gun-ready");

                // Inline check: Gun reloading + reticle hidden -> reload prompt overrides reticle hint.
                p.Sim.Ammo = 10; p.Sim.Reserve = 30; p.Sim.ReloadLeft = 0.8f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                hud.RefreshNow();
                AssertTextAndColor(reloadText, $"装填中 {p.Sim.ReloadLeft:0.0}秒", paperColor, "r18-inline-gun-reload");

                // 1. Reticle hidden + Gun empty mag with reserve.
                p.Sim.Ammo = 0; p.Sim.Reserve = 30; p.Sim.ReloadLeft = 0f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                yield return null;
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "空弹匣 · 左扳机装填", dangerColor, "hud-r18-reticle-off-empty-reserve");
                Capture(camera, "hud-r18-reticle-off-empty-reserve");

                // 2. Reticle hidden + Gun empty mag without reserve.
                p.Sim.Ammo = 0; p.Sim.Reserve = 0; p.Sim.ReloadLeft = 0f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                yield return null;
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "弹药用尽 · A/X 切换", dangerColor, "hud-r18-reticle-off-empty-no-reserve");
                Capture(camera, "hud-r18-reticle-off-empty-no-reserve");

                // 3. Reticle hidden + right-hand Grenade empty.
                Require(p.Sim.Equip(EquipmentType.Grenade), "Round 18 Grenade equip failed.");
                p.Sim.Ammo = 0; p.Sim.ReloadLeft = 0f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                yield return null;
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "投掷物用尽 · A/X 切换", dangerColor, "hud-r18-reticle-off-grenade-empty");
                Capture(camera, "hud-r18-reticle-off-grenade-empty");

                // 4. Reticle hidden + Camera winding.
                Require(p.Sim.Equip(EquipmentType.Camera), "Round 18 Camera equip failed.");
                p.Sim.Ammo = 0; p.Sim.PhotoLeft = 0.9f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                yield return null;
                hud.RefreshNow();
                AssertTextAndColor(reloadText, $"过片中 {p.Sim.PhotoLeft:0.0}秒", paperColor, "hud-r18-reticle-off-camera-winding");
                Capture(camera, "hud-r18-reticle-off-camera-winding");

                // Inline check: Camera ready (PhotoLeft <= 0 && Ammo == 0) + reticle hidden -> reticle hint.
                p.Sim.PhotoLeft = 0f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "准心隐藏 · 右摇杆按下显示", paperColor, "r18-inline-camera-ready");

                // Inline check: AimBlocked priority across Camera, Grenade, and Gun.
                aimWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                aimWall.name = "QA_R18_AimBlockWall";
                aimWall.transform.SetPositionAndRotation(
                    p.HeadCamera.position + (p.RightController.position - p.HeadCamera.position) * 0.55f,
                    p.HeadCamera.rotation);
                aimWall.transform.localScale = new Vector3(2f, 3f, 0.04f);
                Physics.SyncTransforms();

                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                Require(p.AimBlocked, "Round 18 AimBlocked wall did not block Camera.");
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "镜头受阻 · 移出掩体", dangerColor, "r18-inline-camera-blocked");

                Require(p.Sim.Equip(EquipmentType.Grenade), "Round 18 blocked Grenade equip failed.");
                p.Sim.Ammo = 1;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                Require(p.AimBlocked, "Round 18 AimBlocked wall did not block Grenade.");
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "投掷受阻 · 移出掩体", dangerColor, "r18-inline-grenade-blocked");

                Require(p.Sim.Equip(EquipmentType.Gun), "Round 18 blocked Gun equip failed.");
                p.Sim.Ammo = 10; p.Sim.ReloadLeft = 0f;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                Require(p.AimBlocked, "Round 18 AimBlocked wall did not block Gun.");
                hud.RefreshNow();
                AssertTextAndColor(reloadText, "枪口受阻 · 移出掩体", dangerColor, "r18-inline-gun-blocked");

                aimWall.SetActive(false);
                Object.Destroy(aimWall); aimWall = null;
                Physics.SyncTransforms();
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));
                Require(!p.AimBlocked, "Round 18 AimBlocked did not clear after wall destroy.");

                // 5. Left grenade zero count (CheatNoReload == false).
                p.Sim.CheatNoReload = false;
                simAmmo[(int)EquipmentType.Grenade] = 0;
                yield return null;
                hud.RefreshNow();
                AssertTextAndColor(grenadeText, "手雷 00\n已用尽 · 举手弹雷", dangerColor, "hud-r18-left-grenade-zero");
                Capture(camera, "hud-r18-left-grenade-zero");

                // 6. Left grenade infinite (CheatNoReload == true with underlying 0 count).
                p.Sim.CheatNoReload = true;
                simAmmo[(int)EquipmentType.Grenade] = 0;
                yield return null;
                hud.RefreshNow();
                AssertTextAndColor(grenadeText, "手雷 无限\n握把取雷 · 举手弹雷", paperColor, "hud-r18-left-grenade-infinite");
                Capture(camera, "hud-r18-left-grenade-infinite");

                Note("PASS Round18图形证据：输出 6 张真实URP状态夹具截图及准心/受阻/手雷优先级行内断言，未修改 PlayerPrefs。");
            }
            finally
            {
                if (aimWall != null)
                {
                    aimWall.SetActive(false);
                    Object.Destroy(aimWall);
                }
                Physics.SyncTransforms();
                reticleSetter.Invoke(p, new object[] { savedReticleVisible });
                p.Sim.LegacyCameraEnabled = savedLegacyCamera;
                p.Sim.CheatNoReload = savedCheatNoReload;
                p.Sim.UnlockedStage = savedUnlockedStage;
                Time.timeScale = savedTimeScale;
                camera.transform.localPosition = savedCamPos;
                camera.transform.localRotation = savedCamRot;
                p.LeftController.localPosition = savedLeftPos;
                p.LeftController.localRotation = savedLeftRot;
                p.RightController.localPosition = savedRightPos;
                p.RightController.localRotation = savedRightRot;
                p.QuitGame();
            }
        }

        private static IEnumerable GraphicsRound19Evidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.NonPublic;
            var feedbackField = typeof(ShanghaiVRHud).GetField("_feedback", flags);
            var feedbackGroupField = typeof(ShanghaiVRHud).GetField("_feedbackGroup", flags);
            var toastField = typeof(ShanghaiVRHud).GetField("_toast", flags);
            var noticeMethod = typeof(ShanghaiVRHud).GetMethod("Notice", flags);
            var dangerField = typeof(ShanghaiVRHud).GetField("Danger", staticFlags);
            Require(hud != null && feedbackField != null && feedbackGroupField != null &&
                toastField != null && noticeMethod != null && dangerField != null,
                "Round 19 graphics check reflection hooks are missing.");

            var feedback = feedbackField.GetValue(hud) as Canvas;
            var feedbackGroup = feedbackGroupField.GetValue(hud) as CanvasGroup;
            var toast = toastField.GetValue(hud) as Text;
            Color dangerColor = (Color)dangerField.GetValue(null);
            Require(feedback != null && feedbackGroup != null && toast != null,
                "Round 19 graphics check feedback objects are missing.");

            float savedTimeScale = Time.timeScale;
            Vector3 savedCamPos = camera.transform.localPosition;
            Quaternion savedCamRot = camera.transform.localRotation;
            Vector3 savedLeftPos = p.LeftController.localPosition;
            Quaternion savedLeftRot = p.LeftController.localRotation;
            Vector3 savedRightPos = p.RightController.localPosition;
            Quaternion savedRightRot = p.RightController.localRotation;

            try
            {
                Time.timeScale = 1f;
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;
                p.LeftController.localPosition = new Vector3(-0.22f, 1.45f, 0.55f);
                p.LeftController.localRotation = Quaternion.Euler(-55f, 0f, 0f);
                p.RightController.localPosition = new Vector3(0.25f, 1.50f, 0.50f);
                p.RightController.localRotation = Quaternion.identity;

                SelectFixtureMission(p, 2);
                foreach (var step in WaitPlayingSettled(p, hud, "hud-r19-enter")) yield return step;
                InvokePlayer(p, "UpdateAimPreview", new Pose(p.RightController.position, p.RightController.rotation));

                noticeMethod.Invoke(hud, new object[] { "爆炸威胁 · 注意掩护", 3, null });
                yield return null;
                Require(feedback.gameObject.activeSelf && Mathf.Approximately(feedbackGroup.alpha, 1f) &&
                    toast.text == "爆炸威胁 · 注意掩护" && Mathf.Abs(toast.color.r - dangerColor.r) < 0.01f,
                    $"hud-r19-notice-start precondition failed: active={feedback.gameObject.activeSelf} alpha={feedbackGroup.alpha} text={toast.text}.");
                Capture(camera, "hud-r19-notice-start");

                float deadline = Time.realtimeSinceStartup + 2.3f;
                while ((feedbackGroup.alpha >= 0.99f || feedbackGroup.alpha <= 0.01f) &&
                       feedback.gameObject.activeSelf && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Require(feedback.gameObject.activeSelf && feedbackGroup.alpha > 0.01f && feedbackGroup.alpha < 0.99f,
                    $"hud-r19-notice-fade failed to hit tail fade window: active={feedback.gameObject.activeSelf} alpha={feedbackGroup.alpha}.");
                Capture(camera, "hud-r19-notice-fade");

                deadline = Time.realtimeSinceStartup + 1.0f;
                while (feedback.gameObject.activeSelf && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Require(!feedback.gameObject.activeSelf && feedbackGroup.alpha == 0f,
                    $"hud-r19-notice-end failed to clear: active={feedback.gameObject.activeSelf} alpha={feedbackGroup.alpha}.");
                Capture(camera, "hud-r19-notice-end");

                Note("PASS Round19图形证据：输出 hud-r19-notice-start.png、hud-r19-notice-fade.png、hud-r19-notice-end.png 共 3 张，Controls 布局/零换行断言通过。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                camera.transform.localPosition = savedCamPos;
                camera.transform.localRotation = savedCamRot;
                p.LeftController.localPosition = savedLeftPos;
                p.LeftController.localRotation = savedLeftRot;
                p.RightController.localPosition = savedRightPos;
                p.RightController.localRotation = savedRightRot;
                p.QuitGame();
            }
        }

        private static RectInt ProjectRectTransformToPixels(Camera camera, RectTransform rect, int width, int height)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int i = 0; i < 4; i++)
            {
                Vector3 vp = camera.WorldToViewportPoint(corners[i]);
                int px = Mathf.Clamp(Mathf.RoundToInt(vp.x * width), 0, width - 1);
                int py = Mathf.Clamp(Mathf.RoundToInt(vp.y * height), 0, height - 1);
                minX = Mathf.Min(minX, px); minY = Mathf.Min(minY, py);
                maxX = Mathf.Max(maxX, px); maxY = Mathf.Max(maxY, py);
            }
            if (maxX < minX || maxY < minY) return new RectInt(0, 0, 0, 0);
            return new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        private static int CountDifferentPixels(Color32[] a, Color32[] b, RectInt region)
        {
            if (a == null || b == null || a.Length != b.Length) return -1;
            int count = 0;
            int xEnd = Mathf.Min(1280, region.xMax);
            int yEnd = Mathf.Min(720, region.yMax);
            for (int y = Mathf.Max(0, region.yMin); y < yEnd; y++)
                for (int x = Mathf.Max(0, region.xMin); x < xEnd; x++)
                {
                    int idx = y * 1280 + x;
                    if (Math.Abs(a[idx].r - b[idx].r) + Math.Abs(a[idx].g - b[idx].g) + Math.Abs(a[idx].b - b[idx].b) > 15)
                        count++;
                }
            return count;
        }

        private static IEnumerable WaitPlayingSettled(VRPlayerController p, ShanghaiVRHud hud, string label, float timeout = 1.5f)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while ((hud.MenuCanvasActive || p.RouteEncounter.Transitioning ||
                    p.RouteEncounter.BlinkActive || p.RouteEncounter.BlinkAlpha > 0.001f) &&
                   Time.realtimeSinceStartup < deadline)
                yield return null;
            Require(!hud.MenuCanvasActive && !p.RouteEncounter.Transitioning &&
                !p.RouteEncounter.BlinkActive && p.RouteEncounter.BlinkAlpha <= 0.001f,
                $"{label} did not settle before capture: phase={p.Sim.Phase} menuActive={hud.MenuCanvasActive} " +
                $"menuAlpha={hud.MenuAlpha} transitioning={p.RouteEncounter.Transitioning} " +
                $"blinkActive={p.RouteEncounter.BlinkActive} blinkAlpha={p.RouteEncounter.BlinkAlpha}.");
        }

        private static IEnumerable WaitMenuSettled(ShanghaiVRHud hud, GamePhase expectedPhase)
        {
            yield return null;
            float settleDeadline = Time.realtimeSinceStartup + 1.5f;
            while ((hud.MenuAlpha < 0.99f || hud.SettlementProgress < 0.99f) && Time.realtimeSinceStartup < settleDeadline)
                yield return null;
            Require(hud.MenuAlpha >= 0.99f && hud.SettlementProgress >= 0.99f,
                $"Menu {expectedPhase} did not settle before capture: active={hud.MenuCanvasActive} alpha={hud.MenuAlpha} settle={hud.SettlementProgress}.");
            CheckHud(hud, expectedPhase);
        }

        private static IEnumerable GraphicsPresentationEvidence(VRPlayerController p, Camera camera)
        {
            var hud = p.GetComponent<ShanghaiVRHud>();
            camera.transform.localRotation = Quaternion.identity;
            p.StartNewCampaign(); p.StartGame();
            foreach (var step in WaitPlayingSettled(p, hud, "anim-menu-pause-pre")) yield return step;

            // 1. Paused menu fade-in mid & settled.
            p.TogglePause();
            yield return null;
            float deadline = Time.realtimeSinceStartup + 0.5f;
            while (hud.MenuAlpha < 0.35f && Time.realtimeSinceStartup < deadline) yield return null;
            Capture(camera, "anim-menu-pause-mid");
            deadline = Time.realtimeSinceStartup + 1.0f;
            while (hud.MenuAlpha < 0.99f && Time.realtimeSinceStartup < deadline) yield return null;
            CheckHud(hud, GamePhase.Paused);
            Capture(camera, "anim-menu-pause-settled");

            // 2. Route comfort blink mid-reveal (semi-transparent warm ink over varied street) & clear.
            p.TogglePause();
            foreach (var step in WaitPlayingSettled(p, hud, "anim-route-blink-pre")) yield return step;
            p.RouteEncounter.Enter(p.Sim, true);
            deadline = Time.realtimeSinceStartup + 0.8f;
            while (p.RouteEncounter.BlinkAlpha > 0.65f && Time.realtimeSinceStartup < deadline) yield return null;
            Capture(camera, "anim-route-blink-mid");
            foreach (var step in WaitPlayingSettled(p, hud, "anim-route-blink-clear")) yield return step;
            Capture(camera, "anim-route-blink-clear");

            // 3. Settlement staggered reveal mid & settled.
            p.Sim.Score = 2450; p.Sim.Kills = 18; p.Sim.Shots = 24; p.Sim.Hits = 19;
            p.Sim.Phase = GamePhase.Won;
            yield return null;
            deadline = Time.realtimeSinceStartup + 0.8f;
            while (hud.SettlementProgress < 0.35f && Time.realtimeSinceStartup < deadline) yield return null;
            Capture(camera, "anim-won-mid");
            deadline = Time.realtimeSinceStartup + 1.2f;
            while ((hud.SettlementProgress < 0.99f || hud.MenuAlpha < 0.99f) && Time.realtimeSinceStartup < deadline)
                yield return null;
            CheckHud(hud, GamePhase.Won);
            Capture(camera, "anim-won-settled");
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
                foreach (var step in WaitPlayingSettled(p, p.GetComponent<ShanghaiVRHud>(), "reticle-stage2-enter")) yield return step;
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
            // MoveToCurrentStage compensates the XR origin from the current head pose.
            // Restore the player's pose before changing stations after a close-up capture.
            p.HeadCamera.localPosition = new Vector3(0f, 1.65f, 0f);
            p.HeadCamera.localRotation = Quaternion.identity;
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

        private static Color32[] RenderCameraPixelsOnly(Camera camera)
        {
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var prev = RenderTexture.active;
            try
            {
                var req = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                Require(RenderPipeline.SupportsRenderRequest(camera, req), "URP SingleCameraRequest unsupported in RenderCameraPixelsOnly.");
                RenderPipeline.SubmitRenderRequest(camera, req);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                image.Apply();
                return image.GetPixels32();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }

        // Shared Round20 hierarchy renderer & unique-draw-range triangle counter:
        // static-batched MeshRenderers use their real [subMeshStartIndex, subMeshStartIndex + matSlots) range deduplicated by (meshId, subMesh);
        // non-batched renderers count their own instance submeshes (each renderer draws its own instance).
        private static bool TryMeasureHierarchyRenderers(Transform root, out Bounds bounds, out int rendererCount, out int triCount)
        {
            bounds = default;
            rendererCount = 0;
            triCount = 0;
            if (root == null) return false;
            var countedBatchedSubmeshes = new HashSet<(int meshId, int subMesh)>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (rendererCount == 0) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                rendererCount++;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                int meshId = mesh.GetInstanceID();
                int subCount = mesh.subMeshCount;
                var mr = r as MeshRenderer;
                if (mr != null && mr.isPartOfStaticBatch)
                {
                    int startSub = Mathf.Max(0, mr.subMeshStartIndex);
                    int slots = mr.sharedMaterials != null ? mr.sharedMaterials.Length : 1;
                    int endSub = Mathf.Min(subCount, startSub + Mathf.Max(1, slots));
                    for (int s = startSub; s < endSub; s++)
                        if (countedBatchedSubmeshes.Add((meshId, s)))
                            triCount += (int)(mesh.GetIndexCount(s) / 3);
                }
                else
                {
                    for (int s = 0; s < subCount; s++)
                        triCount += (int)(mesh.GetIndexCount(s) / 3);
                }
            }
            return rendererCount > 0;
        }

        // Editor-legal Mesh reader for specified submesh indices:
        // - Keeps readable fast-path (Mesh.vertices + Mesh.GetTriangles).
        // - For non-readable meshes (including Builder-generated dynamic nodes & Combined Mesh without Prefab source),
        //   uses UnityEditor.MeshUtility.AcquireReadOnlyMeshData with exact SubMeshDescriptor indexStart/baseVertex/indexFormat
        //   and paired Dispose of temporary NativeArray and MeshDataArray (never mutating runtime CPU-copy contracts).
        private static bool TryReadMeshSubmeshes(Mesh mesh, List<int> submeshes, out Vector3[] verts, out List<int> indices)
        {
            verts = null;
            indices = null;
            if (mesh == null || submeshes == null || submeshes.Count == 0) return false;

            if (mesh.isReadable)
            {
                verts = mesh.vertices;
                if (verts == null || verts.Length == 0) return false;
                indices = new List<int>();
                int subCount = mesh.subMeshCount;
                for (int k = 0; k < submeshes.Count; k++)
                {
                    int s = submeshes[k];
                    if (s < 0 || s >= subCount) continue;
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    indices.AddRange(mesh.GetTriangles(s));
                }
                return indices.Count >= 3;
            }

            using (var meshDataArray = MeshUtility.AcquireReadOnlyMeshData(mesh))
            {
                if (meshDataArray.Length == 0) return false;
                Mesh.MeshData data = meshDataArray[0];
                int vCount = data.vertexCount;
                if (vCount <= 0) return false;
                using (var nativeVerts = new Unity.Collections.NativeArray<Vector3>(vCount, Unity.Collections.Allocator.Temp))
                {
                    data.GetVertices(nativeVerts);
                    verts = nativeVerts.ToArray();
                }

                indices = new List<int>();
                int subCount = data.subMeshCount;
                if (data.indexFormat == IndexFormat.UInt16)
                {
                    // Non-owning read-only view into MeshData; disposed with meshDataArray.
                    var raw16 = data.GetIndexData<ushort>();
                    for (int k = 0; k < submeshes.Count; k++)
                    {
                        int s = submeshes[k];
                        if (s < 0 || s >= subCount) continue;
                        SubMeshDescriptor sm = data.GetSubMesh(s);
                        if (sm.topology != MeshTopology.Triangles || sm.indexCount < 3) continue;
                        int start = sm.indexStart;
                        int end = start + sm.indexCount;
                        if (start < 0 || end > raw16.Length) continue;
                        int baseVert = sm.baseVertex;
                        for (int i = start; i + 2 < end; i += 3)
                        {
                            int i0 = raw16[i] + baseVert;
                            int i1 = raw16[i + 1] + baseVert;
                            int i2 = raw16[i + 2] + baseVert;
                            if (i0 >= 0 && i0 < vCount && i1 >= 0 && i1 < vCount && i2 >= 0 && i2 < vCount)
                            {
                                indices.Add(i0);
                                indices.Add(i1);
                                indices.Add(i2);
                            }
                        }
                    }
                }
                else if (data.indexFormat == IndexFormat.UInt32)
                {
                    // Non-owning read-only view into MeshData; disposed with meshDataArray.
                    var raw32 = data.GetIndexData<uint>();
                    for (int k = 0; k < submeshes.Count; k++)
                    {
                        int s = submeshes[k];
                        if (s < 0 || s >= subCount) continue;
                        SubMeshDescriptor sm = data.GetSubMesh(s);
                        if (sm.topology != MeshTopology.Triangles || sm.indexCount < 3) continue;
                        int start = sm.indexStart;
                        int end = start + sm.indexCount;
                        if (start < 0 || end > raw32.Length) continue;
                        long baseVert = sm.baseVertex;
                        for (int i = start; i + 2 < end; i += 3)
                        {
                            long i0 = (long)raw32[i] + baseVert;
                            long i1 = (long)raw32[i + 1] + baseVert;
                            long i2 = (long)raw32[i + 2] + baseVert;
                            if (i0 >= 0 && i0 < vCount && i1 >= 0 && i1 < vCount && i2 >= 0 && i2 < vCount)
                            {
                                indices.Add((int)i0);
                                indices.Add((int)i1);
                                indices.Add((int)i2);
                            }
                        }
                    }
                }
                return indices.Count >= 3;
            }
        }

        // Editor-legal mesh probe reader:
        // - For static-batched MeshRenderers (scene-level BatchingStatic built at world origin; no custom-root StaticBatchingUtility.Combine),
        //   reads only [subMeshStartIndex, subMeshStartIndex + matSlots) deduplicated by (meshId, subMesh) with Matrix4x4.identity.
        // - For non-batched renderers (including Builder DetailBatch_* meshes), reads [0, subMeshCount) with mf.transform.localToWorldMatrix.
        private static bool TryGetRendererProbeGeometry(MeshFilter mf, MeshRenderer mr,
            HashSet<(int meshId, int subMesh)> visitedBatchedSubmeshes,
            out Vector3[] verts, out List<int> indices, out Matrix4x4 l2w)
        {
            verts = null;
            indices = null;
            l2w = Matrix4x4.identity;
            if (mf == null || mf.sharedMesh == null) return false;
            var mesh = mf.sharedMesh;
            int subCount = mesh.subMeshCount;
            if (subCount <= 0) return false;

            if (mr != null && mr.isPartOfStaticBatch)
            {
                int meshId = mesh.GetInstanceID();
                int startSub = Mathf.Max(0, mr.subMeshStartIndex);
                int slots = mr.sharedMaterials != null ? mr.sharedMaterials.Length : 1;
                int endSub = Mathf.Min(subCount, startSub + Mathf.Max(1, slots));
                var freshSubs = new List<int>(Mathf.Max(0, endSub - startSub));
                for (int s = startSub; s < endSub; s++)
                {
                    if (visitedBatchedSubmeshes == null || visitedBatchedSubmeshes.Add((meshId, s)))
                        freshSubs.Add(s);
                }
                if (freshSubs.Count == 0) return false;
                l2w = Matrix4x4.identity;
                return TryReadMeshSubmeshes(mesh, freshSubs, out verts, out indices);
            }

            var allSubs = new List<int>(subCount);
            for (int s = 0; s < subCount; s++) allSubs.Add(s);
            l2w = mf.transform.localToWorldMatrix;
            return TryReadMeshSubmeshes(mesh, allSubs, out verts, out indices);
        }

        // Locate the true full-height ShikumenBay root (must own a direct WallBlocker child; prevents matching rooftop sub-nodes).
        private static Transform FindHighestShikumenBayRoot(string bayPrefix)
        {
            Transform best = null;
            float bestHeight = -1f;
            foreach (var tr in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (tr == null || !tr.gameObject.activeInHierarchy) continue;
                if (!tr.name.StartsWith(bayPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (tr.Find("WallBlocker") == null) continue;
                if (!TryMeasureHierarchyRenderers(tr, out Bounds b, out _, out _)) continue;
                if (b.size.y > bestHeight)
                {
                    bestHeight = b.size.y;
                    best = tr;
                }
            }
            return best;
        }

        // Exact XY-ray -> triangle intersection along +Z in target space (static-batch subMeshStartIndex & matrix safe).
        private static bool TryMeasureMeshSurfaceAtXY(Transform root, Transform space, float sampleX, float sampleY, out float frontmostZ)
        {
            frontmostZ = float.NegativeInfinity;
            if (root == null || space == null) return false;
            const float eps = 1e-4f;
            bool hit = false;
            Matrix4x4 toSpace = space.worldToLocalMatrix;
            var visitedBatched = new HashSet<(int meshId, int subMesh)>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null && !mr.enabled) continue;
                if (!TryGetRendererProbeGeometry(mf, mr, visitedBatched, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w))
                    continue;
                Matrix4x4 m = toSpace * l2w;
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    Vector3 v0 = m.MultiplyPoint3x4(verts[tris[i]]);
                    Vector3 v1 = m.MultiplyPoint3x4(verts[tris[i + 1]]);
                    Vector3 v2 = m.MultiplyPoint3x4(verts[tris[i + 2]]);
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
                        if (!hit || z > frontmostZ) { frontmostZ = z; hit = true; }
                    }
                }
            }
            return hit;
        }

        // Exact XZ-ray -> triangle support surface probe across active world meshes (static-batch subMeshStartIndex & matrix safe).
        private static bool TryMeasureHorizontalTriangleSupportY(Vector3 worldPos, float maxSurfaceY, Transform excludedRoot, out float supportY, out string hitName)
        {
            supportY = float.NegativeInfinity;
            hitName = "none";
            const float eps = 1e-4f;
            bool hit = false;
            float sx = worldPos.x, sz = worldPos.z;
            var visitedBatched = new HashSet<(int meshId, int subMesh)>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                if (excludedRoot != null && (mf.transform == excludedRoot || mf.transform.IsChildOf(excludedRoot))) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                Bounds rb = mr.bounds;
                if (sx < rb.min.x - 0.05f || sx > rb.max.x + 0.05f || sz < rb.min.z - 0.05f || sz > rb.max.z + 0.05f) continue;
                if (rb.min.y > maxSurfaceY + 0.05f || rb.max.y < -0.5f) continue;
                if (!TryGetRendererProbeGeometry(mf, mr, visitedBatched, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w))
                    continue;
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    Vector3 v0 = l2w.MultiplyPoint3x4(verts[tris[i]]);
                    Vector3 v1 = l2w.MultiplyPoint3x4(verts[tris[i + 1]]);
                    Vector3 v2 = l2w.MultiplyPoint3x4(verts[tris[i + 2]]);
                    float minX = Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x));
                    float maxX = Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x));
                    if (sx < minX - eps || sx > maxX + eps) continue;
                    float minZ = Mathf.Min(v0.z, Mathf.Min(v1.z, v2.z));
                    float maxZ = Mathf.Max(v0.z, Mathf.Max(v1.z, v2.z));
                    if (sz < minZ - eps || sz > maxZ + eps) continue;
                    float denom = (v1.z - v2.z) * (v0.x - v2.x) + (v2.x - v1.x) * (v0.z - v2.z);
                    if (Mathf.Abs(denom) < 1e-8f) continue;
                    float a = ((v1.z - v2.z) * (sx - v2.x) + (v2.x - v1.x) * (sz - v2.z)) / denom;
                    float b = ((v2.z - v0.z) * (sx - v2.x) + (v0.x - v2.x) * (sz - v2.z)) / denom;
                    float c = 1f - a - b;
                    if (a >= -eps && b >= -eps && c >= -eps)
                    {
                        float y = a * v0.y + b * v1.y + c * v2.y;
                        if (y >= -0.35f && y <= maxSurfaceY && (!hit || y > supportY))
                        {
                            supportY = y;
                            hitName = mf.gameObject.name;
                            hit = true;
                        }
                    }
                }
            }
            return hit;
        }

        // Measure the rear-most Z of WroughtIron mount geometry inside a local probe box in ShopFront space (static-batch & DetailBatch safe).
        private static bool TryMeasureWroughtIronRearZInBox(Transform space, Vector3 boxCenter, Vector3 boxHalf, out float minZ)
        {
            minZ = float.PositiveInfinity;
            if (space == null) return false;
            bool found = false;
            Matrix4x4 toSpace = space.worldToLocalMatrix;
            Vector3 worldCenter = space.TransformPoint(boxCenter);
            float worldRadius = boxHalf.magnitude + 0.5f;
            var visitedBatched = new HashSet<(int meshId, int subMesh)>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled || mr.sharedMaterial == null) continue;
                if (mr.sharedMaterial.name.IndexOf("WroughtIron", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (mr.bounds.SqrDistance(worldCenter) > worldRadius * worldRadius) continue;
                if (!TryGetRendererProbeGeometry(mf, mr, visitedBatched, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w))
                    continue;
                Matrix4x4 m = toSpace * l2w;
                for (int i = 0; i < tris.Count; i++)
                {
                    Vector3 lp = m.MultiplyPoint3x4(verts[tris[i]]);
                    if (Mathf.Abs(lp.x - boxCenter.x) <= boxHalf.x &&
                        Mathf.Abs(lp.y - boxCenter.y) <= boxHalf.y &&
                        Mathf.Abs(lp.z - boxCenter.z) <= boxHalf.z)
                    {
                        if (!found || lp.z < minZ) { minZ = lp.z; found = true; }
                    }
                }
            }
            return found;
        }

        private static bool IsExcludedStreetBaySupportNode(Transform node, Transform stopParent)
        {
            for (Transform t = node; t != null && t != stopParent; t = t.parent)
            {
                string n = t.name;
                if (n.IndexOf("DetailBatch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.StartsWith("Sign_", StringComparison.OrdinalIgnoreCase) ||
                    n.IndexOf("SignMountStrut", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("LanternWallPlate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("wall arm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("wall brace", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("short suspension", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Awning", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("DrainPipe", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        // Measure ONLY the real StreetBay lantern model root (excluding ShopFront wall plate, horizontal arm,
        // angled brace, short suspension, signs, awnings, and DetailBatch_* supports) and its 3rd submesh (index 2)
        // suspension rod top via legal MeshData + accurate static-batch subMeshStartIndex.
        private static string BuildRelativeAncestorPath(Transform node, Transform stopParent)
        {
            var chain = new List<string>();
            for (Transform t = node; t != null && t != stopParent; t = t.parent)
                chain.Add(t.name);
            chain.Reverse();
            return (stopParent != null ? stopParent.name : "") + "/" + string.Join("/", chain);
        }

        private static int FindMaterialSlotContaining(Material[] mats, string token)
        {
            if (mats == null || string.IsNullOrEmpty(token)) return -1;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null && mats[i].name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return i;
            }
            return -1;
        }

        private static bool TryMeasureRealLanternInSpace(Transform shopFront, out Transform lanternRoot,
            out Vector3 rodTopLocal, out Bounds lanternLocalBounds, out Bounds lanternWorldBounds, out string diag)
        {
            lanternRoot = null;
            rodTopLocal = Vector3.zero;
            lanternLocalBounds = default;
            lanternWorldBounds = default;
            diag = "shopFront=null";
            if (shopFront == null) return false;

            Vector3 expectedWorld = shopFront.TransformPoint(new Vector3(0f, 3.10f, 3.25f));
            var allFilters = shopFront.GetComponentsInChildren<MeshFilter>(true);
            var sb = new System.Text.StringBuilder();
            sb.Append($"shopFront={shopFront.name}@{shopFront.position:F3}, expectedWorld={expectedWorld:F3}, totalMeshFilters={allFilters.Length}; ");

            // Group real lantern primitive Renderers (LanternPaper / LanternWood / LanternGold) under their
            // direct child root below shopFront so split single-material imports (lantern + RedLantern_1 + RedLantern_2)
            // and unsplit multi-submesh imports are handled identically without guessing drawnSubCount >= 3.
            var rootGroups = new Dictionary<Transform, (bool hasPaper, bool hasWood, bool hasGold, MeshFilter goldMf, MeshRenderer goldMr, int goldSlot, float minDist, List<(MeshFilter mf, MeshRenderer mr)> parts)>();

            for (int idx = 0; idx < allFilters.Length; idx++)
            {
                var mf = allFilters[idx];
                if (mf == null)
                {
                    sb.Append($"[{idx}:null] ");
                    continue;
                }
                string relPath = BuildRelativeAncestorPath(mf.transform, shopFront);
                string parentName = mf.transform.parent != null ? mf.transform.parent.name : "null";
                bool active = mf.gameObject.activeInHierarchy;
                var mesh = mf.sharedMesh;
                string meshName = mesh != null ? mesh.name : "null";
                int subCount = mesh != null ? mesh.subMeshCount : -1;
                bool isReadable = mesh != null && mesh.isReadable;
                var mr = mf.GetComponent<MeshRenderer>();
                bool mrEnabled = mr != null && mr.enabled;
                bool isBatched = mr != null && mr.isPartOfStaticBatch;
                int subStart = mr != null ? mr.subMeshStartIndex : -1;
                var mats = mr != null ? mr.sharedMaterials : null;
                string matNames = mats != null
                    ? string.Join(",", mats.Select(mt => mt != null ? mt.name : "null"))
                    : "null";
                string boundsInfo = mr != null
                    ? $"bCenter={mr.bounds.center:F3},bSize={mr.bounds.size:F3},dist={Vector3.Distance(mr.bounds.center, expectedWorld):F3}"
                    : "noMr";

                string decision;
                if (mesh == null) decision = "REJECT:sharedMesh==null";
                else if (!active) decision = "REJECT:inactive";
                else if (mr == null || !mrEnabled) decision = "REJECT:mrNullOrDisabled";
                else if (IsExcludedStreetBaySupportNode(mf.transform, shopFront)) decision = "REJECT:excludedSupportNode";
                else if (mats != null && mats.Length > 0 && mats.All(mt => mt != null && mt.name.IndexOf("WroughtIron", StringComparison.OrdinalIgnoreCase) >= 0))
                    decision = "REJECT:allWroughtIron";
                else
                {
                    int paperSlot = FindMaterialSlotContaining(mats, "LanternPaper");
                    int woodSlot = FindMaterialSlotContaining(mats, "LanternWood");
                    int goldSlot = FindMaterialSlotContaining(mats, "LanternGold");
                    float dist = Vector3.Distance(mr.bounds.center, expectedWorld);
                    if (paperSlot < 0 && woodSlot < 0 && goldSlot < 0)
                        decision = $"REJECT:notLanternMaterial(matLen={(mats != null ? mats.Length : 0)})";
                    else if (dist > 2.2f)
                        decision = $"REJECT:dist={dist:F3}>2.2";
                    else
                    {
                        Transform candRoot = mf.transform;
                        while (candRoot.parent != null && candRoot.parent != shopFront)
                            candRoot = candRoot.parent;

                        if (!rootGroups.TryGetValue(candRoot, out var g))
                        {
                            g = (false, false, false, null, null, -1, float.PositiveInfinity, new List<(MeshFilter, MeshRenderer)>());
                        }
                        if (paperSlot >= 0) g.hasPaper = true;
                        if (woodSlot >= 0) g.hasWood = true;
                        if (goldSlot >= 0 && g.goldMf == null)
                        {
                            g.hasGold = true;
                            g.goldMf = mf;
                            g.goldMr = mr;
                            g.goldSlot = goldSlot;
                        }
                        if (dist < g.minDist) g.minDist = dist;
                        if (!g.parts.Any(pair => pair.mf == mf))
                            g.parts.Add((mf, mr));
                        rootGroups[candRoot] = g;
                        decision = $"MATCH_LANTERN_PRIM(root={candRoot.name},paper={paperSlot},wood={woodSlot},gold={goldSlot},dist={dist:F3})";
                    }
                }

                sb.Append($"[{idx}:node='{mf.gameObject.name}',parent='{parentName}',path='{relPath}',active={active},mesh='{meshName}',subCount={subCount},readable={isReadable},mrEn={mrEnabled},batched={isBatched},subStart={subStart},mats=[{matNames}],{boundsInfo}=>{decision}] ");
            }

            MeshFilter goldFilter = null;
            MeshRenderer goldRenderer = null;
            int goldMatSlot = -1;
            List<(MeshFilter mf, MeshRenderer mr)> matchedParts = null;
            float bestDist = float.PositiveInfinity;
            var groupSummary = new System.Text.StringBuilder();
            foreach (var kv in rootGroups)
            {
                var g = kv.Value;
                bool complete = g.hasPaper && g.hasWood && g.hasGold && g.goldMf != null && g.goldMr != null && g.goldSlot >= 0;
                groupSummary.Append($"({kv.Key.name}:paper={g.hasPaper},wood={g.hasWood},gold={g.hasGold},parts={g.parts.Count},minDist={g.minDist:F3},complete={complete}) ");
                if (complete && g.minDist < bestDist)
                {
                    bestDist = g.minDist;
                    lanternRoot = kv.Key;
                    goldFilter = g.goldMf;
                    goldRenderer = g.goldMr;
                    goldMatSlot = g.goldSlot;
                    matchedParts = g.parts;
                }
            }

            if (lanternRoot == null || goldFilter == null || goldRenderer == null || goldMatSlot < 0 || matchedParts == null || matchedParts.Count == 0)
            {
                diag = $"STAGE=SELECT_TARGET_FAILED | groups=[{groupSummary}] | {sb}";
                return false;
            }

            // Aggregate exact lantern-only bounds strictly from the matched real lantern primitive Renderers
            // (LanternPaper + LanternWood + LanternGold) via legal MeshData + accurate static-batch subMeshStartIndex.
            Matrix4x4 toSpace = shopFront.worldToLocalMatrix;
            var visitedBatched = new HashSet<(int meshId, int subMesh)>();
            bool hasBounds = false;
            int lanternVertCount = 0;
            var boundsSb = new System.Text.StringBuilder();
            for (int pIdx = 0; pIdx < matchedParts.Count; pIdx++)
            {
                var (mf, mr) = matchedParts[pIdx];
                bool gotGeom = TryGetRendererProbeGeometry(mf, mr, visitedBatched, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w);
                boundsSb.Append($"({mf.gameObject.name}:batched={mr.isPartOfStaticBatch},subStart={mr.subMeshStartIndex},gotGeom={gotGeom},tris={(gotGeom ? tris.Count / 3 : 0)}) ");
                if (!gotGeom) continue;
                Matrix4x4 mLocal = toSpace * l2w;
                for (int i = 0; i < tris.Count; i++)
                {
                    Vector3 v = verts[tris[i]];
                    Vector3 wp = l2w.MultiplyPoint3x4(v);
                    Vector3 lp = mLocal.MultiplyPoint3x4(v);
                    if (!hasBounds)
                    {
                        lanternWorldBounds = new Bounds(wp, Vector3.zero);
                        lanternLocalBounds = new Bounds(lp, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        lanternWorldBounds.Encapsulate(wp);
                        lanternLocalBounds.Encapsulate(lp);
                    }
                    lanternVertCount++;
                }
            }
            if (!hasBounds)
            {
                diag = $"STAGE=BOUNDS_ACCUM_FAILED | root={lanternRoot.name}, goldNode={goldFilter.gameObject.name}, probes=[{boundsSb}] | {sb}";
                return false;
            }

            // Measure exact LanternGold suspension rod top from goldRenderer's real drawn submesh slot:
            // staticBatch uses goldRenderer.subMeshStartIndex + goldMatSlot (never subMeshStartIndex + 2).
            int rodSubIndex = goldRenderer.isPartOfStaticBatch ? (goldRenderer.subMeshStartIndex + goldMatSlot) : goldMatSlot;
            Matrix4x4 rodL2w = goldRenderer.isPartOfStaticBatch ? Matrix4x4.identity : goldFilter.transform.localToWorldMatrix;
            if (!TryReadMeshSubmeshes(goldFilter.sharedMesh, new List<int> { rodSubIndex }, out Vector3[] rodVerts, out List<int> rodTris))
            {
                diag = $"STAGE=ROD_SUBMESH_READ_FAILED | root={lanternRoot.name}, goldNode={goldFilter.gameObject.name}, batched={goldRenderer.isPartOfStaticBatch}, subStart={goldRenderer.subMeshStartIndex}, goldMatSlot={goldMatSlot}, rodSubIndex={rodSubIndex}, meshSubCount={goldFilter.sharedMesh.subMeshCount}, readable={goldFilter.sharedMesh.isReadable}, probes=[{boundsSb}] | {sb}";
                return false;
            }

            Matrix4x4 rodToSpace = toSpace * rodL2w;
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < rodTris.Count; i++)
            {
                Vector3 p = rodToSpace.MultiplyPoint3x4(rodVerts[rodTris[i]]);
                if (p.y > maxY) maxY = p.y;
            }
            Vector3 sum = Vector3.zero;
            int topCount = 0;
            for (int i = 0; i < rodTris.Count; i++)
            {
                Vector3 p = rodToSpace.MultiplyPoint3x4(rodVerts[rodTris[i]]);
                if (p.y >= maxY - 0.025f)
                {
                    sum += p;
                    topCount++;
                }
            }
            if (topCount <= 0)
            {
                diag = $"STAGE=ROD_TOP_EMPTY | root={lanternRoot.name}, goldNode={goldFilter.gameObject.name}, rodSubIndex={rodSubIndex}, rodTris={rodTris.Count}, maxY={maxY} | {sb}";
                return false;
            }
            rodTopLocal = new Vector3(sum.x / topCount, maxY, sum.z / topCount);
            Vector3 rodTopWorld = shopFront.TransformPoint(rodTopLocal);
            diag = $"STAGE=OK | root={lanternRoot.name}, parts={matchedParts.Count}(paper+wood+gold), goldNode={goldFilter.gameObject.name}, staticBatch={goldRenderer.isPartOfStaticBatch}, goldSubStart={goldRenderer.subMeshStartIndex}, goldMatSlot={goldMatSlot}, rodSub={rodSubIndex}, drawnIndices={lanternVertCount}, rodTopLocal=({rodTopLocal.x:F3},{rodTopLocal.y:F3},{rodTopLocal.z:F3}), rodTopWorld=({rodTopWorld.x:F3},{rodTopWorld.y:F3},{rodTopWorld.z:F3}), lbMin=({lanternLocalBounds.min.x:F3},{lanternLocalBounds.min.y:F3},{lanternLocalBounds.min.z:F3}), lbMax=({lanternLocalBounds.max.x:F3},{lanternLocalBounds.max.y:F3},{lanternLocalBounds.max.z:F3}), probes=[{boundsSb}]";
            return true;
        }

        // Measure a specific WroughtIron mount part's rear face/cap in ShopFront space using whole-triangle filtering:
        // - mode 0 (Plate): wide axis-aligned rear face (triSpanX >= 0.10m, |n.z| > 0.95) excluding narrow arm/brace.
        // - mode 1 (Arm): narrow axis-aligned rear cap (all 3 verts in |x-cx|<=0.028, |y-cy|<=0.028, |n.z| > 0.95) excluding wide plate & tilted brace.
        // - mode 2 (Brace): narrow tilted rear cap (all 3 verts in |x-cx|<=0.022, |y-cy|<=0.032, |n.x|<0.2, |n.y|>0.15, |n.z|>0.15)
        //   returning BOTH centerlineRearZ (cap midpoint, unaffected by rod-radius tilt projection) and rawMinZ (rear-most vertex).
        private static bool TryMeasureWroughtIronMountPartRearZ(Transform space, Vector3 boxCenter, Vector3 boxHalf,
            int mode, out float centerlineRearZ, out float rawMinZ, out int matchedTris)
        {
            centerlineRearZ = float.PositiveInfinity;
            rawMinZ = float.PositiveInfinity;
            matchedTris = 0;
            if (space == null) return false;

            Matrix4x4 toSpace = space.worldToLocalMatrix;
            Vector3 worldCenter = space.TransformPoint(boxCenter);
            float worldRadius = boxHalf.magnitude + 0.5f;
            var visitedBatched = new HashSet<(int meshId, int subMesh)>();
            float bestCapMinZ = float.PositiveInfinity;
            float bestCapMaxZ = float.NegativeInfinity;

            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled || mr.sharedMaterial == null) continue;
                if (mr.sharedMaterial.name.IndexOf("WroughtIron", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (mr.bounds.SqrDistance(worldCenter) > worldRadius * worldRadius) continue;
                if (!TryGetRendererProbeGeometry(mf, mr, visitedBatched, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w))
                    continue;

                Matrix4x4 m = toSpace * l2w;
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    Vector3 v0 = m.MultiplyPoint3x4(verts[tris[i]]);
                    Vector3 v1 = m.MultiplyPoint3x4(verts[tris[i + 1]]);
                    Vector3 v2 = m.MultiplyPoint3x4(verts[tris[i + 2]]);

                    // Require all 3 vertices of the triangle to lie inside the part's probe box.
                    if (Mathf.Abs(v0.x - boxCenter.x) > boxHalf.x || Mathf.Abs(v1.x - boxCenter.x) > boxHalf.x || Mathf.Abs(v2.x - boxCenter.x) > boxHalf.x) continue;
                    if (Mathf.Abs(v0.y - boxCenter.y) > boxHalf.y || Mathf.Abs(v1.y - boxCenter.y) > boxHalf.y || Mathf.Abs(v2.y - boxCenter.y) > boxHalf.y) continue;
                    if (Mathf.Abs(v0.z - boxCenter.z) > boxHalf.z || Mathf.Abs(v1.z - boxCenter.z) > boxHalf.z || Mathf.Abs(v2.z - boxCenter.z) > boxHalf.z) continue;

                    Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
                    float nMag = n.magnitude;
                    if (nMag < 1e-7f) continue;
                    n /= nMag;

                    float triMinX = Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x));
                    float triMaxX = Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x));
                    float triMinZ = Mathf.Min(v0.z, Mathf.Min(v1.z, v2.z));
                    float triMaxZ = Mathf.Max(v0.z, Mathf.Max(v1.z, v2.z));

                    if (mode == 0)
                    {
                        // Plate rear face: axis-aligned Z face, wide X span (>=0.10m excludes 0.04m arm & 0.028m brace).
                        if (Mathf.Abs(n.z) < 0.95f || (triMaxX - triMinX) < 0.10f) continue;
                        matchedTris++;
                        if (triMinZ < bestCapMinZ)
                        {
                            bestCapMinZ = triMinZ;
                            bestCapMaxZ = triMaxZ;
                        }
                    }
                    else if (mode == 1)
                    {
                        // Horizontal arm rear cap: axis-aligned Z face, narrow X/Y span.
                        if (Mathf.Abs(n.z) < 0.95f) continue;
                        matchedTris++;
                        if (triMinZ < bestCapMinZ)
                        {
                            bestCapMinZ = triMinZ;
                            bestCapMaxZ = triMaxZ;
                        }
                    }
                    else
                    {
                        // Angled brace rear cap: tilted in YZ plane (both |n.y| and |n.z| > 0.15, |n.x| < 0.20).
                        if (Mathf.Abs(n.x) > 0.20f || Mathf.Abs(n.y) < 0.15f || Mathf.Abs(n.z) < 0.15f) continue;
                        matchedTris++;
                        if (triMinZ < bestCapMinZ) bestCapMinZ = triMinZ;
                        if (triMaxZ > bestCapMaxZ) bestCapMaxZ = triMaxZ;
                    }
                }
            }
            if (matchedTris == 0) return false;
            rawMinZ = bestCapMinZ;
            centerlineRearZ = (mode == 2) ? (bestCapMinZ + bestCapMaxZ) * 0.5f : bestCapMinZ;
            return true;
        }

        private static IEnumerable GraphicsRound20SceneEvidence(VRPlayerController p, ShanghaiVRHud hud, Camera camera)
        {
            float savedTimeScale = Time.timeScale;
            Vector3 savedCamLocalPos = camera.transform.localPosition;
            Quaternion savedCamLocalRot = camera.transform.localRotation;
            float savedAspect = camera.aspect;
            var drivers = Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var pauseForSafety = typeof(VRPlayerController).GetMethod("PauseForSafety", flags);
            var safetyReasonField = typeof(VRPlayerController).GetField("_safetyReason", flags);
            var safetyPausedProp = typeof(VRPlayerController).GetProperty("SafetyPaused", BindingFlags.Instance | BindingFlags.Public);
            var refreshMenuMethod = typeof(ShanghaiVRHud).GetMethod("RefreshMenu", flags);
            var safetyTextField = typeof(ShanghaiVRHud).GetField("_safety", flags);
            var actionTextField = typeof(ShanghaiVRHud).GetField("_action", flags);
            var menuAlphaField = typeof(ShanghaiVRHud).GetField("_menuAlpha", flags);
            Require(hud != null && pauseForSafety != null && safetyReasonField != null && safetyPausedProp != null &&
                refreshMenuMethod != null && safetyTextField != null && actionTextField != null && menuAlphaField != null,
                "GraphicsRound20 V08 Safety HUD reflection handles missing.");

            bool TryAggregateBounds(IEnumerable<Renderer> renderers, out Bounds agg)
            {
                agg = default;
                bool has = false;
                foreach (var r in renderers)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (!has) { agg = r.bounds; has = true; }
                    else agg.Encapsulate(r.bounds);
                }
                return has;
            }

            void AimCameraAt(Vector3 eye, Vector3 target)
            {
                camera.transform.position = eye;
                camera.transform.rotation = Quaternion.LookRotation((target - eye).normalized, Vector3.up);
            }

            try
            {
                Time.timeScale = 1f;
                camera.aspect = 1280f / 720f;

                // --- Stage 0 Beat 0: V01 StreetBay Sign + V04 StreetBay Lantern + V04 SideLanternPost ---
                SelectFixtureMission(p, 0);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < deadline, "GraphicsRound20 Stage0 transition timed out.");
                    yield return null;
                }
                float stage0Z = p.Sim.RouteZ;
                var activeRenderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                    .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy &&
                        Mathf.Abs(r.bounds.center.z - stage0Z) < 65f)
                    .ToArray();

                // Locate a preserved ShopFront group near Stage 0 without blindly assuming non-collider child names survive DetailBatch.
                var shopFront = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                    .Where(t => t != null && t.gameObject.activeInHierarchy && t.name == "ShopFront" &&
                        Mathf.Abs(t.position.z - stage0Z) < 55f)
                    .OrderBy(t => Mathf.Abs(t.position.z - (stage0Z - 12f)))
                    .FirstOrDefault();
                Require(shopFront != null, "GraphicsRound20 could not locate active ShopFront in Stage 0.");

                // 1. V01 StreetBay Sign close-up (query active renderers inside Sign_* hierarchy or sign local zone).
                var signRenderers = shopFront.GetComponentsInChildren<Renderer>(true)
                    .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy &&
                        (r.transform.name.StartsWith("Sign_") ||
                         (r.transform.parent != null && r.transform.parent.name.StartsWith("Sign_"))));
                if (!TryAggregateBounds(signRenderers, out Bounds signBounds))
                {
                    Vector3 expectedSignWorld = shopFront.TransformPoint(new Vector3(2.8f, 3.35f, 3.55f));
                    TryAggregateBounds(activeRenderers.Where(r => Vector3.Distance(r.bounds.center, expectedSignWorld) < 2.2f), out signBounds);
                }
                Require(signBounds.size.sqrMagnitude > 0.01f, "GraphicsRound20 failed to measure StreetBay Sign bounds.");
                Vector3 signEye = signBounds.center + shopFront.forward * 3.1f + shopFront.right * 1.15f + Vector3.down * 0.25f;
                AimCameraAt(signEye, signBounds.center);
                yield return null;
                // Round20 123 wall-anchor real triangle assertions against paired ShikumenBay root at shopFront.
                var pairedBay = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                    .Where(t => t != null && t.gameObject.activeInHierarchy &&
                        t.name.StartsWith("ShikumenBay_", StringComparison.OrdinalIgnoreCase) &&
                        t.Find("WallBlocker") != null &&
                        Vector3.Distance(t.position, shopFront.position) < 0.25f)
                    .FirstOrDefault();
                Require(pairedBay != null, "GraphicsRound20 123 wall-anchor: failed to locate paired ShikumenBay root for ShopFront.");
                Vector3 signLocalCenter = shopFront.InverseTransformPoint(signBounds.center);
                float leftStrutX = signLocalCenter.x - 1.05f;
                float rightStrutX = signLocalCenter.x + 1.05f;
                float strutY = signLocalCenter.y;
                Require(TryMeasureMeshSurfaceAtXY(pairedBay, shopFront, leftStrutX, strutY, out float leftWallZ),
                    $"GraphicsRound20 123 wall-anchor: no triangle wall hit at left sign strut ({leftStrutX:F2},{strutY:F2}).");
                Require(TryMeasureMeshSurfaceAtXY(pairedBay, shopFront, rightStrutX, strutY, out float rightWallZ),
                    $"GraphicsRound20 123 wall-anchor: no triangle wall hit at right sign strut ({rightStrutX:F2},{strutY:F2}).");
                Require(TryMeasureWroughtIronRearZInBox(shopFront, new Vector3(leftStrutX, strutY, leftWallZ + 0.10f), new Vector3(0.08f, 0.08f, 0.30f), out float leftRearZ),
                    "GraphicsRound20 123 wall-anchor: left SignMountStrut WroughtIron geometry not found.");
                Require(TryMeasureWroughtIronRearZInBox(shopFront, new Vector3(rightStrutX, strutY, rightWallZ + 0.10f), new Vector3(0.08f, 0.08f, 0.30f), out float rightRearZ),
                    "GraphicsRound20 123 wall-anchor: right SignMountStrut WroughtIron geometry not found.");
                Require(leftRearZ <= leftWallZ - 0.03f && leftRearZ >= leftWallZ - 0.10f,
                    $"GraphicsRound20 123 wall-anchor: left strut rearZ={leftRearZ:F3} not embedded 0.04-0.08m into wallZ={leftWallZ:F3}.");
                Require(rightRearZ <= rightWallZ - 0.03f && rightRearZ >= rightWallZ - 0.10f,
                    $"GraphicsRound20 123 wall-anchor: right strut rearZ={rightRearZ:F3} not embedded 0.04-0.08m into wallZ={rightWallZ:F3}.");

                Capture(camera, "round20-v01-streetbay-sign-closeup");
                Note($"Round20 V01 StreetBay 招牌实测: leftWallZ={leftWallZ:F3} rearZ={leftRearZ:F3} (embed={leftWallZ - leftRearZ:F3}m), rightWallZ={rightWallZ:F3} rearZ={rightRearZ:F3} (embed={rightWallZ - rightRearZ:F3}m)。");

                // 2. V04 StreetBay Lantern rod top & forged wall arm close-up + 123 wall-anchor triangle assertions.
                // Measure ONLY the real lantern model root (Paper+Wood+Gold) & its LanternGold drawn submesh rod top (never ShopFront supports).
                bool bayLanternOk = TryMeasureRealLanternInSpace(shopFront, out _, out Vector3 bayRodTop,
                    out Bounds bayLanternLocalBounds, out Bounds bayLanternBounds, out string bayLanternDiag);
                Note($"Round20 V04 StreetBay 灯笼筛选诊断 (ok={bayLanternOk}): {bayLanternDiag}");
                Debug.Log($"[Round20LanternDiag] ok={bayLanternOk} {bayLanternDiag}");
                Require(bayLanternOk,
                    "GraphicsRound20 failed to measure real StreetBay Lantern root & LanternGold rod top. " + bayLanternDiag);

                // Capture diagnostic close-up BEFORE wall-anchor assertions so visual evidence is always preserved.
                Vector3 bayLanternEye = bayLanternBounds.center + shopFront.forward * 1.85f + shopFront.right * 1.15f + Vector3.up * 0.22f;
                AimCameraAt(bayLanternEye, bayLanternBounds.center + Vector3.up * 0.16f);
                yield return null;
                Capture(camera, "round20-v04-streetbay-lantern-closeup");

                float rodX = bayRodTop.x;
                float expectedArmY = Mathf.Max(bayRodTop.y, bayLanternLocalBounds.max.y) + 0.16f;
                float expectedPlateY = expectedArmY - 0.10f;
                float expectedBraceY = expectedArmY - 0.24f;
                bool hitPlateWall = TryMeasureMeshSurfaceAtXY(pairedBay, shopFront, rodX, expectedPlateY, out float plateWallZ);
                bool hitArmWall = TryMeasureMeshSurfaceAtXY(pairedBay, shopFront, rodX, expectedArmY, out float armWallZ);
                bool hitBraceWall = TryMeasureMeshSurfaceAtXY(pairedBay, shopFront, rodX, expectedBraceY, out float braceWallZ);

                float plateRearZ = float.NaN, armRearZ = float.NaN, armRawMinZ = float.NaN, braceRearZ = float.NaN, braceRawMinZ = float.NaN;
                int plateTris = 0, armTris = 0, braceTris = 0;
                bool hitPlateRear = hitPlateWall && TryMeasureWroughtIronMountPartRearZ(shopFront,
                    new Vector3(rodX, expectedPlateY, plateWallZ), new Vector3(0.085f, 0.20f, 0.15f),
                    0, out plateRearZ, out _, out plateTris);
                bool hitArmRear = hitArmWall && TryMeasureWroughtIronMountPartRearZ(shopFront,
                    new Vector3(rodX, expectedArmY, armWallZ - 0.05f), new Vector3(0.028f, 0.028f, 0.12f),
                    1, out armRearZ, out armRawMinZ, out armTris);
                bool hitBraceRear = hitBraceWall && TryMeasureWroughtIronMountPartRearZ(shopFront,
                    new Vector3(rodX, expectedBraceY, braceWallZ - 0.05f), new Vector3(0.022f, 0.032f, 0.12f),
                    2, out braceRearZ, out braceRawMinZ, out braceTris);

                Note($"Round20 V04 StreetBay 灯笼诊断实测 ({bayLanternDiag}): rodX={rodX:F3}, plateY={expectedPlateY:F3}, armY={expectedArmY:F3}, braceY={expectedBraceY:F3}; " +
                    $"plate[wallHit={hitPlateWall} wallZ={plateWallZ:F3}, rearHit={hitPlateRear} rearZ={plateRearZ:F3} tris={plateTris}], " +
                    $"arm[wallHit={hitArmWall} wallZ={armWallZ:F3}, rearHit={hitArmRear} centerRearZ={armRearZ:F3} rawMinZ={armRawMinZ:F3} tris={armTris}], " +
                    $"brace[wallHit={hitBraceWall} wallZ={braceWallZ:F3}, rearHit={hitBraceRear} centerRearZ={braceRearZ:F3} rawMinZ={braceRawMinZ:F3} radiusProj={(hitBraceRear ? braceRearZ - braceRawMinZ : 0f):F4} tris={braceTris}]。");

                Require(hitPlateWall, $"GraphicsRound20 123 wall-anchor: no triangle wall hit at lantern plate ({rodX:F3},{expectedPlateY:F3}).");
                Require(hitArmWall, $"GraphicsRound20 123 wall-anchor: no triangle wall hit at lantern arm ({rodX:F3},{expectedArmY:F3}).");
                Require(hitBraceWall, $"GraphicsRound20 123 wall-anchor: no triangle wall hit at lantern brace ({rodX:F3},{expectedBraceY:F3}).");
                Require(hitPlateRear, $"GraphicsRound20 123 wall-anchor: LanternWallPlate WroughtIron rear face not found at ({rodX:F3},{expectedPlateY:F3},wallZ={plateWallZ:F3}).");
                Require(hitArmRear, $"GraphicsRound20 123 wall-anchor: Lantern forged wall arm WroughtIron rear cap not found at ({rodX:F3},{expectedArmY:F3},wallZ={armWallZ:F3}).");
                Require(hitBraceRear, $"GraphicsRound20 123 wall-anchor: Lantern wall brace WroughtIron tilted rear cap not found at ({rodX:F3},{expectedBraceY:F3},wallZ={braceWallZ:F3}).");
                Require(plateRearZ <= plateWallZ + 0.005f && plateRearZ >= plateWallZ - 0.09f,
                    $"GraphicsRound20 123 wall-anchor: lantern plate rearZ={plateRearZ:F3} not seated into wallZ={plateWallZ:F3}.");
                Require(armRearZ <= armWallZ - 0.03f && armRearZ >= armWallZ - 0.10f,
                    $"GraphicsRound20 123 wall-anchor: lantern arm centerRearZ={armRearZ:F3} (rawMinZ={armRawMinZ:F3}) not embedded 0.04-0.08m into wallZ={armWallZ:F3}.");
                Require(braceRearZ <= braceWallZ - 0.03f && braceRearZ >= braceWallZ - 0.10f,
                    $"GraphicsRound20 123 wall-anchor: lantern brace centerRearZ={braceRearZ:F3} (rawMinZ={braceRawMinZ:F3}) not embedded 0.04-0.08m into wallZ={braceWallZ:F3}.");

                // 3. V04 Outdoor freestanding SideLanternPost full-bounds framing (base to top arm, zero top/bottom clipping).
                // Measure every Route_* direct-child lantern group from true static-batch triangle geometry (never guess by Renderer.bounds),
                // verify root.position, true LanternGold sRodTop.z -> SideLanternBase vs real sidewalk floor, and overhead gallery clearance.
                bool HasAncestorContaining(Transform t, string token)
                {
                    while (t != null)
                    {
                        if (t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                        t = t.parent;
                    }
                    return false;
                }
                Transform ResolveRouteDirectLanternRoot(Transform t)
                {
                    Transform cur = t;
                    while (cur != null && cur.parent != null)
                    {
                        if (cur.parent.name.StartsWith("Route_", StringComparison.OrdinalIgnoreCase))
                            return cur;
                        cur = cur.parent;
                    }
                    return null;
                }
                var sideGroups = new Dictionary<Transform, (bool hasPaper, bool hasWood, bool hasGold, MeshFilter goldMf, MeshRenderer goldMr, List<(MeshFilter mf, MeshRenderer mr)> parts)>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                {
                    if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled) continue;
                    if (HasAncestorContaining(mf.transform, "ShopFront") ||
                        HasAncestorContaining(mf.transform, "ShikumenBay") ||
                        HasAncestorContaining(mf.transform, "StreetBay") ||
                        HasAncestorContaining(mf.transform, "DetailBatch")) continue;
                    var mats = mr.sharedMaterials;
                    int paperSlot = FindMaterialSlotContaining(mats, "LanternPaper");
                    int woodSlot = FindMaterialSlotContaining(mats, "LanternWood");
                    int goldSlot = FindMaterialSlotContaining(mats, "LanternGold");
                    if (paperSlot < 0 && woodSlot < 0 && goldSlot < 0) continue;
                    Transform root = ResolveRouteDirectLanternRoot(mf.transform);
                    if (root == null) continue;
                    if (Mathf.Abs(root.position.z - stage0Z) > 65f) continue;
                    if (!sideGroups.TryGetValue(root, out var g))
                        g = (false, false, false, null, null, new List<(MeshFilter, MeshRenderer)>());
                    if (paperSlot >= 0) g.hasPaper = true;
                    if (woodSlot >= 0) g.hasWood = true;
                    if (goldSlot >= 0 && g.goldMf == null)
                    {
                        g.hasGold = true;
                        g.goldMf = mf;
                        g.goldMr = mr;
                    }
                    if (!g.parts.Any(pair => pair.mf == mf))
                        g.parts.Add((mf, mr));
                    sideGroups[root] = g;
                }

                var sideDiagList = new List<(Transform root, Bounds geomBounds, Vector3 sRodTop, float sideSign, float postX, float baseZ, float armY, bool baseTopOk, float baseTopY, string baseTopHit, bool sidewalkOk, float sidewalkFloorY, string sidewalkHit, bool overheadBlocked, float overheadY, string overheadHit, bool complete)>();
                var sideGroupSummary = new System.Text.StringBuilder();
                foreach (var kv in sideGroups.OrderBy(e => e.Key.position.x < 0f ? 0 : 1).ThenByDescending(e => e.Key.position.z))
                {
                    Transform candRoot = kv.Key;
                    var g = kv.Value;
                    var visitedSide = new HashSet<(int meshId, int subMesh)>();
                    Bounds gBounds = default;
                    bool hasGeom = false;
                    foreach (var (mf, mr) in g.parts)
                    {
                        if (!TryGetRendererProbeGeometry(mf, mr, visitedSide, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w))
                            continue;
                        for (int ti = 0; ti < tris.Count; ti++)
                        {
                            Vector3 wp = l2w.MultiplyPoint3x4(verts[tris[ti]]);
                            if (!hasGeom) { gBounds = new Bounds(wp, Vector3.zero); hasGeom = true; }
                            else gBounds.Encapsulate(wp);
                        }
                    }
                    bool hasRodTop = false;
                    Vector3 sRodTopWorld = hasGeom ? new Vector3(gBounds.center.x, gBounds.max.y, gBounds.center.z) : candRoot.position;
                    if (g.goldMf != null && g.goldMr != null)
                    {
                        var visitedGold = new HashSet<(int meshId, int subMesh)>();
                        if (TryGetRendererProbeGeometry(g.goldMf, g.goldMr, visitedGold, out Vector3[] gVerts, out List<int> gTris, out Matrix4x4 gL2w) && gTris.Count > 0)
                        {
                            float maxGoldY = float.NegativeInfinity;
                            for (int ti = 0; ti < gTris.Count; ti++)
                            {
                                Vector3 wp = gL2w.MultiplyPoint3x4(gVerts[gTris[ti]]);
                                if (wp.y > maxGoldY) maxGoldY = wp.y;
                            }
                            float sumX = 0f, sumZ = 0f;
                            int topCnt = 0;
                            for (int ti = 0; ti < gTris.Count; ti++)
                            {
                                Vector3 wp = gL2w.MultiplyPoint3x4(gVerts[gTris[ti]]);
                                if (wp.y >= maxGoldY - 0.025f)
                                {
                                    sumX += wp.x;
                                    sumZ += wp.z;
                                    topCnt++;
                                }
                            }
                            if (topCnt > 0)
                            {
                                sRodTopWorld = new Vector3(sumX / topCnt, maxGoldY, sumZ / topCnt);
                                hasRodTop = true;
                            }
                        }
                    }
                    float sSign = candRoot.position.x >= 0f ? 1f : -1f;
                    float postX = sSign * 8.45f;
                    float baseZ = sRodTopWorld.z;
                    float armY = Mathf.Max(sRodTopWorld.y, hasGeom ? gBounds.max.y : candRoot.position.y) + 0.14f;
                    bool baseTopOk = TryMeasureHorizontalTriangleSupportY(new Vector3(postX, 0.30f, baseZ), 0.36f, candRoot, out float baseTopY, out string baseTopHit);
                    bool sidewalkOk = TryMeasureHorizontalTriangleSupportY(new Vector3(postX - sSign * 0.45f, 0.20f, baseZ), 0.22f, candRoot, out float sidewalkFloorY, out string sidewalkHit);
                    bool overheadHitOk = TryMeasureHorizontalTriangleSupportY(new Vector3(postX, 3.60f, baseZ), 3.60f, candRoot, out float overheadY, out string overheadHit);
                    bool overheadBlocked = overheadHitOk && overheadY >= 2.20f;
                    bool complete = g.hasPaper && g.hasWood && g.hasGold && hasGeom && hasRodTop &&
                        Mathf.Abs(candRoot.position.x) >= 7.2f && Mathf.Abs(candRoot.position.x) <= 8.6f &&
                        gBounds.center.y >= 2.6f && gBounds.center.y <= 4.3f && gBounds.size.magnitude < 2.2f;
                    sideDiagList.Add((candRoot, gBounds, sRodTopWorld, sSign, postX, baseZ, armY, baseTopOk, baseTopY, baseTopHit, sidewalkOk, sidewalkFloorY, sidewalkHit, overheadBlocked, overheadY, overheadHit, complete));
                    sideGroupSummary.Append($"[{candRoot.parent.name}/{candRoot.name} rootPos={candRoot.position:F2} geomC={gBounds.center:F2} rodTop={sRodTopWorld:F2} post=({postX:F2},{baseZ:F2}) baseTop={baseTopOk}({baseTopY:F3}:{baseTopHit}) sidewalk={sidewalkOk}({sidewalkFloorY:F3}:{sidewalkHit}) overhead={overheadBlocked}({overheadY:F2}:{overheadHit}) ok={complete}] ");
                }
                Note($"Round20 V04 Route_* 直接子级灯笼逐组诊断 (count={sideDiagList.Count}): {sideGroupSummary}");

                var selectedSide = sideDiagList
                    .Where(c => c.complete)
                    .OrderBy(c => c.overheadBlocked ? 1 : 0)
                    .ThenBy(c => (c.baseTopOk && c.sidewalkOk) ? 0 : 1)
                    .ThenBy(c => Mathf.Abs(c.baseZ - (stage0Z + 2.2f)))
                    .ThenBy(c => c.sideSign > 0f ? 0 : 1)
                    .ThenByDescending(c => c.baseZ)
                    .FirstOrDefault();
                Require(selectedSide.root != null, "GraphicsRound20 failed to locate complete Route_* direct-child SideLantern geometry in Stage 0.");

                Transform sideLanternRoot = selectedSide.root;
                Bounds sideBounds = selectedSide.geomBounds;
                float sideSign = selectedSide.sideSign;
                float fullMinY = selectedSide.sidewalkOk ? (selectedSide.sidewalkFloorY - 0.06f) : 0.06f;
                float fullMaxY = selectedSide.armY + 0.18f;
                float fullHeight = Mathf.Max(3.6f, fullMaxY - fullMinY);
                float halfFovRad = Mathf.Deg2Rad * Mathf.Clamp(camera.fieldOfView * 0.5f, 15f, 60f);
                float reqDist = (fullHeight * 0.5f) / Mathf.Tan(halfFovRad) * 1.38f;
                Vector3 sidePostTarget = new Vector3(Mathf.Lerp(selectedSide.postX, selectedSide.sRodTop.x, 0.35f), (fullMinY + fullMaxY) * 0.5f, selectedSide.baseZ);
                // Frame from the -Z street oblique side to clear nearby +Z LampPost/ShopFront while showing full freestanding post + base + lantern.
                Vector3 sidePostEye = sidePostTarget + new Vector3(-sideSign * (reqDist * 0.72f), 0.12f, -reqDist * 0.68f);
                Quaternion sidePostRot = Quaternion.LookRotation((sidePostTarget - sidePostEye).normalized, Vector3.up);
                AimCameraAt(sidePostEye, sidePostTarget);
                yield return null;
                float camPosDrift = Vector3.Distance(camera.transform.position, sidePostEye);
                float camRotDrift = Quaternion.Angle(camera.transform.rotation, sidePostRot);
                // Re-apply exact computed pose right before Capture so any post-yield frame drift cannot shift framing.
                AimCameraAt(sidePostEye, sidePostTarget);
                Capture(camera, "round20-v04-sidelantern-post-closeup");

                Vector3 vpTop = camera.WorldToViewportPoint(new Vector3(selectedSide.postX, selectedSide.armY + 0.06f, selectedSide.baseZ));
                Vector3 vpLantern = camera.WorldToViewportPoint(sideBounds.center);
                Vector3 vpBase = camera.WorldToViewportPoint(new Vector3(selectedSide.postX, selectedSide.sidewalkOk ? selectedSide.sidewalkFloorY : 0.12f, selectedSide.baseZ));
                bool vpTopIn = vpTop.z > 0.5f && vpTop.x >= 0.02f && vpTop.x <= 0.98f && vpTop.y >= 0.02f && vpTop.y <= 0.98f;
                bool vpLanternIn = vpLantern.z > 0.5f && vpLantern.x >= 0.02f && vpLantern.x <= 0.98f && vpLantern.y >= 0.02f && vpLantern.y <= 0.98f;
                bool vpBaseIn = vpBase.z > 0.5f && vpBase.x >= 0.02f && vpBase.x <= 0.98f && vpBase.y >= 0.02f && vpBase.y <= 0.98f;
                float baseHeight = (selectedSide.baseTopOk && selectedSide.sidewalkOk) ? (selectedSide.baseTopY - selectedSide.sidewalkFloorY) : float.NaN;
                Note($"Round20 V04 独立路灯架全高构图实测: root={sideLanternRoot.parent.name}/{sideLanternRoot.name}, rootPos={sideLanternRoot.position:F2}, geomCenter={sideBounds.center:F2}, sRodTop={selectedSide.sRodTop:F2}, post=({selectedSide.postX:F2},{selectedSide.baseZ:F2}), baseTop={selectedSide.baseTopOk}({selectedSide.baseTopY:F3}:{selectedSide.baseTopHit}), sidewalk={selectedSide.sidewalkOk}({selectedSide.sidewalkFloorY:F3}:{selectedSide.sidewalkHit}), baseH={baseHeight:F3}m, overheadBlocked={selectedSide.overheadBlocked}, camEye={camera.transform.position:F2}, camFwd={camera.transform.forward:F2}, yieldDrift=(pos={camPosDrift:F4}m,rot={camRotDrift:F2}deg), vpTop=({vpTop.x:F3},{vpTop.y:F3},z={vpTop.z:F2}), vpLantern=({vpLantern.x:F3},{vpLantern.y:F3},z={vpLantern.z:F2}), vpBase=({vpBase.x:F3},{vpBase.y:F3},z={vpBase.z:F2})。");

                Require(!selectedSide.overheadBlocked,
                    $"GraphicsRound20 V04 SideLanternPost selected overhead-blocked instance ({sideLanternRoot.parent.name}/{sideLanternRoot.name}, overheadY={selectedSide.overheadY:F2}:{selectedSide.overheadHit}).");
                Require(selectedSide.baseTopOk && selectedSide.sidewalkOk && baseHeight >= 0.14f && baseHeight <= 0.26f,
                    $"GraphicsRound20 V04 SideLanternPost failed real base-on-sidewalk verification (baseTopOk={selectedSide.baseTopOk} y={selectedSide.baseTopY:F3} hit={selectedSide.baseTopHit}, sidewalkOk={selectedSide.sidewalkOk} y={selectedSide.sidewalkFloorY:F3} hit={selectedSide.sidewalkHit}, baseH={baseHeight:F3}).");
                Require(vpTopIn && vpLanternIn && vpBaseIn,
                    $"GraphicsRound20 V04 SideLanternPost viewport framing clipped (vpTop={vpTop:F3}, vpLantern={vpLantern:F3}, vpBase={vpBase:F3}).");

                // --- Stage 2 Beat 0: V04 Indoor Lantern suspension & grounded stanchion close-up ---
                SelectFixtureMission(p, 2);
                deadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < deadline, "GraphicsRound20 Stage2 transition timed out.");
                    yield return null;
                }
                float stage2Z = p.Sim.RouteZ;
                var indoorLanternRenderer = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                    .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy &&
                        Mathf.Abs(r.bounds.center.z - stage2Z) < 40f &&
                        Mathf.Abs(r.bounds.center.x) >= 6.4f && Mathf.Abs(r.bounds.center.x) <= 8.4f &&
                        r.bounds.center.y >= 3.8f && r.bounds.center.y <= 5.6f &&
                        r.bounds.size.magnitude < 2.2f &&
                        (r.gameObject.name.IndexOf("Lantern", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         (r.transform.parent != null && r.transform.parent.name.IndexOf("Lantern", StringComparison.OrdinalIgnoreCase) >= 0)))
                    .OrderBy(r => Mathf.Abs(r.bounds.center.z - (stage2Z - 7f)))
                    .FirstOrDefault();
                Require(indoorLanternRenderer != null, "GraphicsRound20 failed to locate Indoor Lantern renderer in Stage 2.");
                Bounds indoorBounds = indoorLanternRenderer.bounds;
                float indoorSign = indoorBounds.center.x >= 0f ? 1f : -1f;
                Vector3 indoorEye = new Vector3(indoorBounds.center.x - indoorSign * 3.0f, indoorBounds.center.y - 0.35f, indoorBounds.center.z + 2.5f);
                AimCameraAt(indoorEye, indoorBounds.center + Vector3.up * 0.1f);
                yield return null;
                Capture(camera, "round20-v04-indoor-lantern-closeup");
                Note($"Round20 V04 Indoor 灯笼实测 bounds: center={indoorBounds.center}, maxY={indoorBounds.max.y:F3}。");

                // --- V08 Safety HUD two states (HUD state fixture only; not real OpenXR hardware tracking verification) ---
                // Wait for menu fade-in to stabilize first, then inject -> RefreshMenu -> assert -> Capture in the SAME frame
                // so Update/RefreshSafety in editor mode cannot clear _safetyReason before Capture.
                p.StartNewCampaign();
                p.QuitGame();
                camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
                camera.transform.localRotation = Quaternion.identity;
                float menuDeadline = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < menuDeadline)
                {
                    yield return null;
                    if (hud.MenuCanvasActive && (float)menuAlphaField.GetValue(hud) >= 0.99f) break;
                }
                Require(hud.MenuCanvasActive && (float)menuAlphaField.GetValue(hud) >= 0.99f,
                    $"GraphicsRound20 V08 menu did not stabilize before safety capture (active={hud.MenuCanvasActive}, alpha={(float)menuAlphaField.GetValue(hud):F2}).");

                const string missingReason = "头显追踪暂不可用，请检查周围光线。";
                pauseForSafety.Invoke(p, new object[] { missingReason });
                refreshMenuMethod.Invoke(hud, new object[] { p.Sim });
                Canvas.ForceUpdateCanvases();
                string missingSafetyText = ((Text)safetyTextField.GetValue(hud)).text;
                string missingActionText = ((Text)actionTextField.GetValue(hud)).text;
                Require(p.SafetyPaused && missingSafetyText == missingReason &&
                    missingActionText.Contains("恢复头显与双手柄追踪") && !missingActionText.Contains("追踪已恢复"),
                    $"GraphicsRound20 V08 missing-state HUD mismatch (paused={p.SafetyPaused}, safety='{missingSafetyText}', action='{missingActionText}').");
                Capture(camera, "round20-v08-safety-missing-hud");

                safetyReasonField.SetValue(p, string.Empty);
                refreshMenuMethod.Invoke(hud, new object[] { p.Sim });
                Canvas.ForceUpdateCanvases();
                string recoveredSafetyText = ((Text)safetyTextField.GetValue(hud)).text;
                string recoveredActionText = ((Text)actionTextField.GetValue(hud)).text;
                Require(p.SafetyPaused && recoveredSafetyText.StartsWith("追踪已恢复") &&
                    recoveredActionText.Contains("追踪已恢复") && !recoveredActionText.Contains("恢复头显与双手柄追踪"),
                    $"GraphicsRound20 V08 recovered-state HUD mismatch (paused={p.SafetyPaused}, safety='{recoveredSafetyText}', action='{recoveredActionText}').");
                Capture(camera, "round20-v08-safety-recovered-hud");

                Note("PASS Round20 场景第一窄轮近景图形证据（V01 招牌、V04 街面/侧边独立灯架/Indoor 灯笼；V08 两张为真实 HUD 状态夹具截图，不代表 OpenXR 硬件追踪验收）。");
            }
            finally
            {
                if (safetyReasonField != null) safetyReasonField.SetValue(p, string.Empty);
                if (safetyPausedProp != null) safetyPausedProp.SetValue(p, false);
                if (refreshMenuMethod != null && hud != null && p.Sim != null) refreshMenuMethod.Invoke(hud, new object[] { p.Sim });
                camera.transform.localPosition = savedCamLocalPos;
                camera.transform.localRotation = savedCamLocalRot;
                camera.aspect = savedAspect;
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
            }
        }

        private static IEnumerable GraphicsRound20HudMergeEvidence(VRPlayerController p, ShanghaiVRHud hud, Camera camera)
        {
            float savedTimeScale = Time.timeScale;
            Vector3 savedCamLocalPos = camera.transform.localPosition;
            Quaternion savedCamLocalRot = camera.transform.localRotation;
            float savedAspect = camera.aspect;
            var drivers = Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var wristField = typeof(ShanghaiVRHud).GetField("_wrist", flags);
            var grenadeWristField = typeof(ShanghaiVRHud).GetField("_grenadeWrist", flags);
            var frameField = typeof(ShanghaiVRHud).GetField("_weaponFrame", flags);
            var ammoField = typeof(ShanghaiVRHud).GetField("_ammoText", flags);
            var healthTextField = typeof(ShanghaiVRHud).GetField("_healthText", flags);
            var refreshWeaponMethod = typeof(ShanghaiVRHud).GetMethod("RefreshWeapon", flags);
            var updatePoseMethod = typeof(ShanghaiVRHud).GetMethod("UpdateWeaponPose", flags);
            Require(hud != null && wristField != null && grenadeWristField != null && frameField != null && ammoField != null &&
                healthTextField != null && refreshWeaponMethod != null && updatePoseMethod != null,
                "GraphicsRound20 MergedHUD reflection handles missing.");

            try
            {
                Time.timeScale = 1f;
                camera.aspect = 1280f / 720f;
                SelectFixtureMission(p, 14);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < deadline, "GraphicsRound20 MergedHUD Stage14 transition timed out.");
                    yield return null;
                }
                // Fixed natural head POV across all 6 states (never snap camera per-state or hide player arms/sleeves).
                Vector3 fixedHeadPos = new Vector3(0f, 1.65f, 0f);
                Quaternion fixedHeadRot = Quaternion.Euler(14f, 0f, 0f);
                camera.transform.localPosition = fixedHeadPos;
                camera.transform.localRotation = fixedHeadRot;
                yield return null;

                var wrist = (Canvas)wristField.GetValue(hud);
                var grenadeWrist = (Canvas)grenadeWristField.GetValue(hud);
                var frame = (Image)frameField.GetValue(hud);
                var ammoTxt = (Text)ammoField.GetValue(hud);
                var healthTxt = (Text)healthTextField.GetValue(hud);
                Require(wrist != null && wrist.gameObject.activeInHierarchy && frame != null,
                    "GraphicsRound20 MergedHUD Weapon HUD not active.");

                bool TryProjectRectTransform(RectTransform rt, out Rect pxRect, out float minDepth)
                {
                    pxRect = default;
                    minDepth = float.PositiveInfinity;
                    if (rt == null) return false;
                    var cs = new Vector3[4];
                    rt.GetWorldCorners(cs);
                    float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
                    float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 vp = camera.WorldToViewportPoint(cs[i]);
                        if (vp.z <= 0.01f) return false;
                        minDepth = Mathf.Min(minDepth, vp.z);
                        minX = Mathf.Min(minX, vp.x * 1280f);
                        maxX = Mathf.Max(maxX, vp.x * 1280f);
                        minY = Mathf.Min(minY, vp.y * 720f);
                        maxY = Mathf.Max(maxY, vp.y * 720f);
                    }
                    pxRect = Rect.MinMaxRect(minX, minY, maxX, maxY);
                    return maxX > minX && maxY > minY;
                }

                bool TryProjectRectTransformQuad(RectTransform rt, out Rect pxRect, out float minDepth, out Vector2[] quadPx)
                {
                    pxRect = default;
                    minDepth = float.PositiveInfinity;
                    quadPx = null;
                    if (rt == null) return false;
                    var cs = new Vector3[4];
                    rt.GetWorldCorners(cs);
                    var pts = new Vector2[4];
                    float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
                    float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 vp = camera.WorldToViewportPoint(cs[i]);
                        if (vp.z <= 0.01f) return false;
                        minDepth = Mathf.Min(minDepth, vp.z);
                        float px = vp.x * 1280f;
                        float py = vp.y * 720f;
                        pts[i] = new Vector2(px, py);
                        minX = Mathf.Min(minX, px);
                        maxX = Mathf.Max(maxX, px);
                        minY = Mathf.Min(minY, py);
                        maxY = Mathf.Max(maxY, py);
                    }
                    pxRect = Rect.MinMaxRect(minX, minY, maxX, maxY);
                    quadPx = pts;
                    return maxX > minX && maxY > minY;
                }

                bool IsPointInConvexQuad(Vector2 pt, Vector2[] q)
                {
                    bool hasPos = false, hasNeg = false;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 a = q[i];
                        Vector2 b = q[(i + 1) & 3];
                        float cross = (b.x - a.x) * (pt.y - a.y) - (b.y - a.y) * (pt.x - a.x);
                        if (cross > 1e-4f) hasPos = true;
                        else if (cross < -1e-4f) hasNeg = true;
                        if (hasPos && hasNeg) return false;
                    }
                    return hasPos || hasNeg;
                }

                float ComputeOverlapAreaRatio(Rect a, Rect b)
                {
                    float ox = Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin));
                    float oy = Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
                    float areaA = Mathf.Max(1f, a.width * a.height);
                    return (ox * oy) / areaA;
                }

                bool TryProjectBounds(Bounds b, out Rect pxRect, out float minDepth)
                {
                    pxRect = default;
                    minDepth = float.PositiveInfinity;
                    Vector3 c = b.center, e = b.extents;
                    float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
                    float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
                    int inFront = 0;
                    for (int ix = -1; ix <= 1; ix += 2)
                    for (int iy = -1; iy <= 1; iy += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        Vector3 pt = c + new Vector3(e.x * ix, e.y * iy, e.z * iz);
                        Vector3 vp = camera.WorldToViewportPoint(pt);
                        if (vp.z <= 0.01f) continue;
                        inFront++;
                        minDepth = Mathf.Min(minDepth, vp.z);
                        minX = Mathf.Min(minX, vp.x * 1280f);
                        maxX = Mathf.Max(maxX, vp.x * 1280f);
                        minY = Mathf.Min(minY, vp.y * 720f);
                        maxY = Mathf.Max(maxY, vp.y * 720f);
                    }
                    if (inFront == 0) return false;
                    pxRect = Rect.MinMaxRect(minX, minY, maxX, maxY);
                    return maxX > minX && maxY > minY;
                }

                IEnumerable CaptureMergedState(string shotName, string label)
                {
                    InvokePlayer(p, "SyncEquipmentVisuals");
                    camera.transform.localPosition = fixedHeadPos;
                    camera.transform.localRotation = fixedHeadRot;
                    var corners = new Vector3[4];
                    Vector3 prevCenter = Vector3.positiveInfinity;
                    float settleDeadline = Time.realtimeSinceStartup + 0.6f;
                    for (int settle = 0; settle < 6 && Time.realtimeSinceStartup < settleDeadline; settle++)
                    {
                        refreshWeaponMethod.Invoke(hud, new object[] { p.Sim });
                        updatePoseMethod.Invoke(hud, new object[] { false });
                        Canvas.ForceUpdateCanvases();
                        yield return null;
                        frame.rectTransform.GetWorldCorners(corners);
                        Vector3 curCenter = (corners[0] + corners[2]) * 0.5f;
                        if (settle >= 1 && Vector3.Distance(curCenter, prevCenter) < 0.002f) break;
                        prevCenter = curCenter;
                    }
                    refreshWeaponMethod.Invoke(hud, new object[] { p.Sim });
                    updatePoseMethod.Invoke(hud, new object[] { false });
                    Canvas.ForceUpdateCanvases();
                    Color32[] withAllPixels = null;
                    Capture(camera, shotName, inspect: px => withAllPixels = px);
                    Require(withAllPixels != null && withAllPixels.Length == 1280 * 720,
                        $"GraphicsRound20 MergedHUD [{label}] failed to capture formal 1280x720 pixels.");

                    Require(TryProjectRectTransformQuad(frame.rectTransform, out Rect hudRect, out float hudDepth, out Vector2[] hudQuad),
                        $"GraphicsRound20 MergedHUD [{label}] failed to project _weaponFrame in fixedHeadPOV.");
                    Require(hudRect.xMin >= 8f && hudRect.xMax <= 1272f && hudRect.yMin >= 8f && hudRect.yMax <= 712f,
                        $"GraphicsRound20 MergedHUD [{label}] frame clipped by viewport: rect=[{hudRect.xMin:F1},{hudRect.yMin:F1},{hudRect.xMax:F1},{hudRect.yMax:F1}].");

                    float grenadeOverlap = 0f;
                    if (grenadeWrist != null && grenadeWrist.gameObject.activeInHierarchy)
                    {
                        var gRt = grenadeWrist.transform as RectTransform;
                        if (TryProjectRectTransform(gRt, out Rect gRect, out _))
                        {
                            grenadeOverlap = ComputeOverlapAreaRatio(hudRect, gRect);
                            Require(grenadeOverlap <= 0.001f,
                                $"GraphicsRound20 MergedHUD [{label}] overlapped by active _grenadeWrist: ratio={grenadeOverlap:F4}, hud=[{hudRect.xMin:F1},{hudRect.yMin:F1},{hudRect.xMax:F1},{hudRect.yMax:F1}], grenade=[{gRect.xMin:F1},{gRect.yMin:F1},{gRect.xMax:F1},{gRect.yMax:F1}].");
                        }
                    }

                    // Collect right-hand/weapon renderers (excluding HUD/UI/reticle/muzzle/tracer/laser);
                    // AABB overlap is logged as conservative telemetry only, while blocking gate uses real same-frame pixel diff inside hudRect.
                    float maxHandAabbOverlap = 0f;
                    string worstAabbOccluder = "none";
                    var handWeaponRenderers = new List<Renderer>();
                    if (p.RightController != null)
                    {
                        foreach (var r in p.RightController.GetComponentsInChildren<Renderer>(false))
                        {
                            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                            if (r.transform.IsChildOf(wrist.transform)) continue;
                            if (grenadeWrist != null && r.transform.IsChildOf(grenadeWrist.transform)) continue;
                            if (r.GetComponentInParent<Canvas>() != null) continue;
                            if (r is LineRenderer || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                            string rn = r.name ?? "";
                            if (rn.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                rn.IndexOf("Muzzle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                rn.IndexOf("Tracer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                rn.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            handWeaponRenderers.Add(r);
                            if (!TryProjectBounds(r.bounds, out Rect rRect, out float rDepth)) continue;
                            if (rDepth > hudDepth + 0.04f) continue;
                            float ratio = ComputeOverlapAreaRatio(hudRect, rRect);
                            if (ratio > maxHandAabbOverlap)
                            {
                                maxHandAabbOverlap = ratio;
                                worstAabbOccluder = $"{rn}(d={rDepth:F3}<=hudD={hudDepth:F3})";
                            }
                        }
                    }

                    Require(handWeaponRenderers.Count > 0,
                        $"GraphicsRound20 MergedHUD [{label}] found no active right-hand/weapon renderers under RightController (cannot verify pixel occlusion).");

                    int rx0 = Mathf.Clamp(Mathf.FloorToInt(hudRect.xMin), 0, 1279);
                    int rx1 = Mathf.Clamp(Mathf.CeilToInt(hudRect.xMax), 0, 1279);
                    int ry0 = Mathf.Clamp(Mathf.FloorToInt(hudRect.yMin), 0, 719);
                    int ry1 = Mathf.Clamp(Mathf.CeilToInt(hudRect.yMax), 0, 719);
                    var savedHandEnabled = new bool[handWeaponRenderers.Count];
                    Color32[] withoutHandPixels;
                    try
                    {
                        for (int i = 0; i < handWeaponRenderers.Count; i++)
                        {
                            savedHandEnabled[i] = handWeaponRenderers[i].enabled;
                            handWeaponRenderers[i].enabled = false;
                        }
                        withoutHandPixels = RenderCameraPixelsOnly(camera);
                    }
                    finally
                    {
                        for (int i = 0; i < handWeaponRenderers.Count; i++)
                        {
                            if (handWeaponRenderers[i] != null)
                                handWeaponRenderers[i].enabled = savedHandEnabled[i];
                        }
                    }
                    Require(withoutHandPixels != null && withoutHandPixels.Length == 1280 * 720,
                        $"GraphicsRound20 MergedHUD [{label}] failed to render off-disk without-hand diagnostic pixels.");

                    int hudPixelCount = 0;
                    int occludedPixelCount = 0;
                    for (int yy = ry0; yy <= ry1; yy++)
                    for (int xx = rx0; xx <= rx1; xx++)
                    {
                        if (!IsPointInConvexQuad(new Vector2(xx + 0.5f, yy + 0.5f), hudQuad)) continue;
                        hudPixelCount++;
                        int idx = yy * 1280 + xx;
                        var a = withAllPixels[idx];
                        var b = withoutHandPixels[idx];
                        if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 24)
                            occludedPixelCount++;
                    }
                    Require(hudPixelCount > 0,
                        $"GraphicsRound20 MergedHUD [{label}] projected convex quad mask yielded zero pixels (hud=[{hudRect.xMin:F1},{hudRect.yMin:F1},{hudRect.xMax:F1},{hudRect.yMax:F1}]).");
                    float pixelOccludedRatio = occludedPixelCount / (float)hudPixelCount;
                    Require(pixelOccludedRatio <= 0.02f,
                        $"GraphicsRound20 MergedHUD [{label}] pixel-occluded by right-hand/weapon: occludedRatio={pixelOccludedRatio:F4} ({occludedPixelCount}/{hudPixelCount}quadPx, renderers={handWeaponRenderers.Count}), aabbTelemetry={maxHandAabbOverlap:F4}({worstAabbOccluder}), hud=[{hudRect.xMin:F1},{hudRect.yMin:F1},{hudRect.xMax:F1},{hudRect.yMax:F1}].");

                    Note($"Round20 MergedHUD [{label}] {shotName}.png (equip={p.Sim.Equipment}, fixedHeadPOV): ammo='{ammoTxt.text}'({ammoTxt.preferredWidth:F1}/{ammoTxt.rectTransform.rect.width:F1}), health='{healthTxt.text}'({healthTxt.preferredWidth:F1}/{healthTxt.rectTransform.rect.width:F1}), hudRect=[{hudRect.xMin:F0},{hudRect.yMin:F0},{hudRect.xMax:F0},{hudRect.yMax:F0}], grenadeOverlap={grenadeOverlap:F4}, pixelOccluded={pixelOccludedRatio:F4}({occludedPixelCount}/{hudPixelCount}quadPx, renderers={handWeaponRenderers.Count}), aabbTelemetry={maxHandAabbOverlap:F4}({worstAabbOccluder})。");
                }

                // 1. Full health + full ammo (Pistol)
                if (p.Sim.Equipment != EquipmentType.Pistol) Require(p.Sim.Equip(EquipmentType.Pistol), "GraphicsRound20 MergedHUD failed to equip Pistol.");
                p.Sim.Health = 100;
                foreach (var step in CaptureMergedState("round20-hud-merged-normal", "Normal")) yield return step;

                // 2. Low health (25 HP via ApplyPlayerDamage)
                p.Sim.ApplyPlayerDamage(75);
                foreach (var step in CaptureMergedState("round20-hud-merged-low-health", "LowHealth")) yield return step;
                p.Sim.Health = 100;

                // 3. Empty ammo via real TryShoot + 4. Active Reload via real RequestReload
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
                Require(p.Sim.Ammo == 0, $"GraphicsRound20 MergedHUD failed to empty Pistol (ammo={p.Sim.Ammo}).");
                if (p.Sim.ReloadLeft <= 0f)
                {
                    foreach (var step in CaptureMergedState("round20-hud-merged-empty-ammo", "EmptyAmmo")) yield return step;
                    Require(p.Sim.RequestReload(), "GraphicsRound20 MergedHUD RequestReload failed.");
                }
                else
                {
                    // If auto-reload started on last shot, still capture both reloading & empty view.
                    foreach (var step in CaptureMergedState("round20-hud-merged-empty-ammo", "EmptyAmmoAutoReload")) yield return step;
                }
                Require(p.Sim.ReloadLeft > 0f, "GraphicsRound20 MergedHUD ReloadLeft not active.");
                foreach (var step in CaptureMergedState("round20-hud-merged-reloading", "Reloading")) yield return step;

                // 5. Rifle (98k)
                Require(p.Sim.Equip(EquipmentType.Rifle), "GraphicsRound20 MergedHUD failed to equip Rifle.");
                foreach (var step in CaptureMergedState("round20-hud-merged-rifle", "Rifle")) yield return step;

                // 6. Camera
                Require(p.Sim.Equip(EquipmentType.Camera), "GraphicsRound20 MergedHUD failed to equip Camera.");
                foreach (var step in CaptureMergedState("round20-hud-merged-camera", "Camera")) yield return step;

                Note("PASS Round20 血量+弹药一体化随枪状态牌 6 态近景实拍（桌面 URP 状态验证，保留旧 168 图，非 PICO 真机采样）。");
            }
            finally
            {
                camera.transform.localPosition = savedCamLocalPos;
                camera.transform.localRotation = savedCamLocalRot;
                camera.aspect = savedAspect;
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
            }
        }

        private static IEnumerable GraphicsRound20BuildingAndSceneSecondEvidence(VRPlayerController p, ShanghaiVRHud hud, Camera camera)
        {
            float savedTimeScale = Time.timeScale;
            Vector3 savedCamLocalPos = camera.transform.localPosition;
            Quaternion savedCamLocalRot = camera.transform.localRotation;
            var drivers = camera.GetComponents<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++) { savedDriverEnabled[i] = drivers[i].enabled; drivers[i].enabled = false; }

            void AimCameraAt(Vector3 worldPos, Vector3 worldTarget)
            {
                camera.transform.position = worldPos;
                camera.transform.rotation = Quaternion.LookRotation((worldTarget - worldPos).normalized, Vector3.up);
            }

            IEnumerable WaitTransition(string tag)
            {
                float dl = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < dl, $"GraphicsRound20 {tag} transition timed out.");
                    yield return null;
                }
            }

            Transform FindActiveTransformByName(string exactOrPrefix, bool prefixMatch = false)
            {
                foreach (var tr in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    if (tr == null || !tr.gameObject.activeInHierarchy) continue;
                    if (prefixMatch
                        ? tr.name.StartsWith(exactOrPrefix, StringComparison.OrdinalIgnoreCase)
                        : string.Equals(tr.name, exactOrPrefix, StringComparison.OrdinalIgnoreCase))
                        return tr;
                }
                return null;
            }

            bool TryRaycastSupportExcluding(Vector3 origin, Transform excludedRoot, out float supportY, out string hitName)
            {
                supportY = float.NaN;
                hitName = "none";
                var hits = Physics.RaycastAll(origin, Vector3.down, 4.5f);
                float bestY = float.NegativeInfinity;
                for (int i = 0; i < hits.Length; i++)
                {
                    var h = hits[i];
                    if (h.collider == null) continue;
                    if (excludedRoot != null && (h.collider.transform == excludedRoot || h.collider.transform.IsChildOf(excludedRoot)))
                        continue;
                    if (h.point.y > bestY)
                    {
                        bestY = h.point.y;
                        supportY = h.point.y;
                        hitName = h.collider.name;
                    }
                }
                return !float.IsNaN(supportY);
            }

            try
            {
                // 1) Stage 0 Beat 0: Real retained ShikumenBay_Grey & ShikumenBay_Plaster instances framed from world bounds
                SelectFixtureMission(p, 0);
                foreach (var step in WaitTransition("Stage0Beat0")) yield return step;

                Transform greyBay = FindHighestShikumenBayRoot("ShikumenBay_Grey");
                Require(greyBay != null, "GraphicsRound20 failed to locate active ShikumenBay_Grey root (with WallBlocker) in Stage 0 Beat 0.");
                Require(TryMeasureHierarchyRenderers(greyBay, out Bounds greyBounds, out int greyRends, out int greyTris),
                    "GraphicsRound20 failed to measure active ShikumenBay_Grey renderers in Stage 0 Beat 0.");
                Require(greyBounds.min.y <= 0.25f && greyBounds.size.y >= 6.0f,
                    $"GraphicsRound20 ShikumenBay_Grey bounds invalid (minY={greyBounds.min.y:F2}, sizeY={greyBounds.size.y:F2}).");
                Vector3 greyCenter = new Vector3(greyBounds.center.x, greyBounds.min.y + 4.0f, greyBounds.center.z);
                AimCameraAt(greyCenter + greyBay.forward * 8.4f + greyBay.right * 2.2f + Vector3.up * 0.2f, greyCenter);
                yield return null;
                Capture(camera, "round20-building-shikumen-grey-closeup");
                Note($"Round20 建筑实测 ShikumenBay_Grey: name={greyBay.name}, boundsMin={greyBounds.min}, boundsMax={greyBounds.max}, renderers={greyRends}, uniqueDrawRangeTris={greyTris}。");

                Transform plasterBay = FindHighestShikumenBayRoot("ShikumenBay_Plaster");
                Require(plasterBay != null, "GraphicsRound20 failed to locate active ShikumenBay_Plaster root (with WallBlocker) in Stage 0 Beat 0.");
                Require(TryMeasureHierarchyRenderers(plasterBay, out Bounds plasterBounds, out int plasterRends, out int plasterTris),
                    "GraphicsRound20 failed to measure active ShikumenBay_Plaster renderers in Stage 0 Beat 0.");
                Require(plasterBounds.min.y <= 0.25f && plasterBounds.size.y >= 6.0f,
                    $"GraphicsRound20 ShikumenBay_Plaster bounds invalid (minY={plasterBounds.min.y:F2}, sizeY={plasterBounds.size.y:F2}).");
                Vector3 plasterCenter = new Vector3(plasterBounds.center.x, plasterBounds.min.y + 3.6f, plasterBounds.center.z);
                AimCameraAt(plasterCenter + plasterBay.forward * 8.2f - plasterBay.right * 2.0f + Vector3.up * 0.2f, plasterCenter);
                yield return null;
                Capture(camera, "round20-building-shikumen-plaster-closeup");
                Note($"Round20 建筑实测 ShikumenBay_Plaster: name={plasterBay.name}, boundsMin={plasterBounds.min}, boundsMax={plasterBounds.max}, renderers={plasterRends}, uniqueDrawRangeTris={plasterTris}。");

                // 2) Stage 0 Beat 1 (Stops[0,1] = B|S): ShikumenBay_Red + V02 runtime Supply crate & independent fixed wood-crate
                foreach (var step in DisplayStation(p, 1)) yield return step;

                Transform redBay = FindHighestShikumenBayRoot("ShikumenBay_Red");
                Require(redBay != null, "GraphicsRound20 failed to locate active ShikumenBay_Red root (with WallBlocker) in Stage 0 Beat 1.");
                Require(TryMeasureHierarchyRenderers(redBay, out Bounds redBounds, out int redRends, out int redTris),
                    "GraphicsRound20 failed to measure active ShikumenBay_Red renderers in Stage 0 Beat 1.");
                Require(redBounds.min.y <= 0.25f && redBounds.size.y >= 6.0f,
                    $"GraphicsRound20 ShikumenBay_Red bounds invalid (minY={redBounds.min.y:F2}, sizeY={redBounds.size.y:F2}).");
                Vector3 redCenter = new Vector3(redBounds.center.x, redBounds.min.y + 4.3f, redBounds.center.z);
                AimCameraAt(redCenter + redBay.forward * 8.6f + redBay.right * 2.2f + Vector3.up * 0.2f, redCenter);
                yield return null;
                Capture(camera, "round20-building-shikumen-red-closeup");
                Note($"Round20 建筑实测 ShikumenBay_Red: name={redBay.name}, boundsMin={redBounds.min}, boundsMax={redBounds.max}, renderers={redRends}, uniqueDrawRangeTris={redTris}。");

                // V02 Runtime Supply crate (must exist on Stage 0 Beat 1; use transform.Find("Intact") instead of internal field)
                var supplyProp = p.RouteEncounter.Props.FirstOrDefault(pr => pr != null && pr.Kind == RouteFeature.Supply && pr.gameObject.activeInHierarchy);
                Require(supplyProp != null, "GraphicsRound20 V02 active Supply RouteProp not found at Stage 0 Beat 1.");
                Transform supplyIntact = supplyProp.transform.Find("Intact");
                Require(supplyIntact != null, "GraphicsRound20 V02 Supply Intact child missing.");
                Require(TryMeasureHierarchyRenderers(supplyIntact, out Bounds sb, out int supplyRends, out _),
                    "GraphicsRound20 V02 Supply Intact has no visible enabled renderers.");
                bool supGroundHit = TryRaycastSupportExcluding(new Vector3(sb.center.x, sb.max.y + 0.5f, sb.center.z), supplyProp.transform, out float supSupportY, out string supHitName);
                bool supplyHasWoodTex = false;
                foreach (var sr in supplyIntact.GetComponentsInChildren<Renderer>(true))
                {
                    if (sr == null || !sr.enabled) continue;
                    foreach (var mat in sr.sharedMaterials)
                    {
                        if (mat == null) continue;
                        Texture t = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : mat.mainTexture;
                        if (t != null) { supplyHasWoodTex = true; break; }
                    }
                    if (supplyHasWoodTex) break;
                }
                AimCameraAt(sb.center + new Vector3(1.05f, 0.45f, 1.45f), new Vector3(sb.center.x, sb.min.y + 0.25f, sb.center.z));
                yield return null;
                Capture(camera, "round20-v02-supply-and-crate-closeup");
                Note($"Round20 V02 运行期补给箱实测: renderers={supplyRends}, minY={sb.min.y:F4}, supportHit={supGroundHit}({supHitName}, y={(supGroundHit ? supSupportY : -1f):F4}), delta={(supGroundHit ? sb.min.y - supSupportY : 0f):F4}m, woodGrainBound={supplyHasWoodTex}。");

                // V02 Fixed wood-crate independent measurement & close-up
                float s0b1z = p.Sim.RouteZ;
                var fixedCrateRenderer = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                    .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy &&
                        Mathf.Abs(r.bounds.center.z - s0b1z) < 40f &&
                        (r.gameObject.name.IndexOf("WoodCrate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         (r.transform.parent != null && r.transform.parent.name.IndexOf("wood-crate", StringComparison.OrdinalIgnoreCase) >= 0)))
                    .OrderBy(r => Mathf.Abs(r.bounds.center.z - s0b1z))
                    .FirstOrDefault();
                Require(fixedCrateRenderer != null, "GraphicsRound20 V02 failed to locate active fixed wood-crate in Stage 0 Beat 1.");
                Transform fixedCrateRoot = fixedCrateRenderer.transform.parent != null &&
                    fixedCrateRenderer.transform.parent.name.IndexOf("wood-crate", StringComparison.OrdinalIgnoreCase) >= 0
                    ? fixedCrateRenderer.transform.parent : fixedCrateRenderer.transform;
                Require(TryMeasureHierarchyRenderers(fixedCrateRoot, out Bounds fcBounds, out int fcRends, out _),
                    "GraphicsRound20 V02 failed to measure fixed wood-crate bounds.");
                bool fcGroundHit = TryMeasureHorizontalTriangleSupportY(fcBounds.center, fcBounds.min.y + 0.08f, fixedCrateRoot, out float fcSupportY, out string fcHitName);
                Require(fcGroundHit && Mathf.Abs(fcBounds.min.y - fcSupportY) <= 0.03f,
                    $"GraphicsRound20 V02 fixed wood-crate not grounded on real sidewalk/support triangle (hit={fcGroundHit}, name={fcHitName}, minY={fcBounds.min.y:F4}, supportY={fcSupportY:F4}).");
                float fcSign = fcBounds.center.x >= 0f ? 1f : -1f;
                AimCameraAt(fcBounds.center + new Vector3(-fcSign * 1.45f, 0.55f, 1.35f), new Vector3(fcBounds.center.x, fcBounds.min.y + 0.25f, fcBounds.center.z));
                yield return null;
                Capture(camera, "round20-v02-fixed-crate-closeup");
                Note($"Round20 V02 固定wood-crate真实三角支撑实测: name={fixedCrateRoot.name}, renderers={fcRends}, minY={fcBounds.min.y:F4}, support={fcHitName} y={fcSupportY:F4}, delta={fcBounds.min.y - fcSupportY:F4}m。");

                // 3) Stage 1 Beat 3 (case 7): Generic recessed-window Building() (BankOfficeWest) + V06 HSBCBankPortico ArchWindow seam
                SelectFixtureMission(p, 1);
                foreach (var step in DisplayStation(p, 3)) yield return step;

                Transform bankWest = FindActiveTransformByName("BankOfficeWest");
                Require(bankWest != null, "GraphicsRound20 failed to locate active BankOfficeWest Building() in Stage 1 Beat 3.");
                Transform bwMasonry = bankWest.Find("Masonry");
                Require(bwMasonry != null, "GraphicsRound20 BankOfficeWest Masonry blocker missing.");
                var bwCol = bwMasonry.GetComponent<BoxCollider>();
                var bwSolidRend = bwMasonry.GetComponent<MeshRenderer>();
                Require(bwCol != null && (bwSolidRend == null || !bwSolidRend.enabled),
                    "GraphicsRound20 BankOfficeWest Masonry must keep BoxCollider without an enabled solid MeshRenderer.");
                Bounds bwBounds = bwCol.bounds;
                // Measure real recessed WindowGlass X on BankOfficeWest's street-facing +X facade (static-batch & DetailBatch safe).
                float measuredGlassMaxX = float.NegativeInfinity;
                var visitedGlassBatched = new HashSet<(int meshId, int subMesh)>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                {
                    if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled || mr.sharedMaterial == null) continue;
                    if (mr.sharedMaterial.name.IndexOf("WindowGlass", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!mr.bounds.Intersects(bwBounds)) continue;
                    if (!TryGetRendererProbeGeometry(mf, mr, visitedGlassBatched, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w))
                        continue;
                    for (int vi = 0; vi < tris.Count; vi++)
                    {
                        Vector3 wp = l2w.MultiplyPoint3x4(verts[tris[vi]]);
                        if (wp.x >= bwBounds.max.x - 0.55f && wp.x <= bwBounds.max.x + 0.05f &&
                            wp.y >= bwBounds.min.y + 0.5f && wp.y <= bwBounds.max.y - 0.5f &&
                            wp.z >= bwBounds.min.z + 0.3f && wp.z <= bwBounds.max.z - 0.3f)
                        {
                            if (wp.x > measuredGlassMaxX) measuredGlassMaxX = wp.x;
                        }
                    }
                }
                float recessDepth = float.IsNegativeInfinity(measuredGlassMaxX) ? -1f : (bwBounds.max.x - measuredGlassMaxX);
                Vector3 bwTarget = new Vector3(bwBounds.max.x, bwBounds.min.y + 4.8f, bwBounds.center.z + 2.0f);
                AimCameraAt(new Vector3(bwBounds.max.x + 6.5f, bwBounds.min.y + 4.4f, bwBounds.max.z + 5.0f), bwTarget);
                yield return null;
                Capture(camera, "round20-building-generic-recessed-3q");
                Note($"Round20 通用Building实测 BankOfficeWest: colliderBoundsMin={bwBounds.min}, max={bwBounds.max}, solidMasonryRendererEnabled={bwSolidRend != null && bwSolidRend.enabled}, outerFaceX={bwBounds.max.x:F3}, glassX={measuredGlassMaxX:F3}, measuredRecess={recessDepth:F3}m。");

                Transform portico = FindActiveTransformByName("HSBCBankPortico");
                Require(portico != null, "GraphicsRound20 V06 failed to locate active HSBCBankPortico in Stage 1 Beat 3.");
                var porticoCol = portico.Find("Masonry")?.GetComponent<BoxCollider>();
                Require(porticoCol != null, "GraphicsRound20 V06 HSBCBankPortico Masonry collider missing.");
                Bounds pb = porticoCol.bounds;
                Vector3 porticoTarget = new Vector3(pb.center.x, pb.min.y + 3.5f, pb.max.z);
                AimCameraAt(new Vector3(pb.center.x + 2.0f, pb.min.y + 3.6f, pb.max.z + 11.0f), porticoTarget);
                yield return null;
                Capture(camera, "round20-v06-bank-arch-seam-closeup");
                Note($"Round20 V06 HSBCBankPortico 实测: frontZ={pb.max.z:F3}, boundsMin={pb.min}, boundsMax={pb.max}；底层拱窗区实心墙起始窗高6.2m，未确认的64站墙脚亮带未用深色板遮盖。");

                // 4) Stage 5 Beat 1 (case 21): V03 Real RacecourseGrandstand bench supports close-up & measured endpoints
                SelectFixtureMission(p, 5);
                foreach (var step in DisplayStation(p, 1)) yield return step;

                Transform grandstand = FindActiveTransformByName("RacecourseGrandstand");
                Require(grandstand != null, "GraphicsRound20 V03 failed to locate active RacecourseGrandstand in Stage 5 Beat 1 (case 21).");
                var stepCols = grandstand.GetComponentsInChildren<BoxCollider>(true)
                    .Where(c => c != null && c.name == "SteppedSeating")
                    .OrderBy(c => c.bounds.max.y)
                    .ToArray();
                Require(stepCols.Length > 0, "GraphicsRound20 V03 RacecourseGrandstand has no SteppedSeating colliders.");
                Bounds gsStep0 = stepCols[0].bounds;
                Bounds gsStepTop = stepCols[stepCols.Length - 1].bounds;
                // Measure actual WroughtIron BenchSupport vertices spanning row 0's step top to bench underside (static-batch & DetailBatch safe).
                float supMinY = float.PositiveInfinity, supMaxY = float.NegativeInfinity;
                var visitedBenchBatched = new HashSet<(int meshId, int subMesh)>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                {
                    if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled || mr.sharedMaterial == null) continue;
                    if (mr.sharedMaterial.name.IndexOf("WroughtIron", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!TryGetRendererProbeGeometry(mf, mr, visitedBenchBatched, out Vector3[] verts, out List<int> tris, out Matrix4x4 l2w))
                        continue;
                    for (int vi = 0; vi < tris.Count; vi++)
                    {
                        Vector3 wp = l2w.MultiplyPoint3x4(verts[tris[vi]]);
                        if (wp.x >= gsStep0.min.x && wp.x <= gsStep0.max.x &&
                            wp.z >= gsStep0.min.z + 0.5f && wp.z <= gsStep0.max.z - 0.5f &&
                            wp.y >= gsStep0.max.y - 0.05f && wp.y <= gsStep0.max.y + 0.25f)
                        {
                            if (wp.y < supMinY) supMinY = wp.y;
                            if (wp.y > supMaxY) supMaxY = wp.y;
                        }
                    }
                }
                float gsSide = Mathf.Sign(gsStep0.center.x);
                Vector3 gsTarget = new Vector3(Mathf.Lerp(gsStep0.center.x, gsStepTop.center.x, 0.35f), gsStep0.max.y + 1.1f, gsStep0.center.z + 2.5f);
                AimCameraAt(new Vector3(gsStep0.center.x - gsSide * 4.8f, gsStep0.max.y + 1.4f, gsStep0.center.z + 7.5f), gsTarget);
                yield return null;
                Require(!float.IsInfinity(supMinY) && !float.IsInfinity(supMaxY) &&
                    supMinY <= gsStep0.max.y + 0.005f && supMaxY >= gsStep0.max.y + 0.12f,
                    $"GraphicsRound20 V03 Grandstand BenchSupport endpoints do not bridge stepTop={gsStep0.max.y:F4} to bench underside ({gsStep0.max.y + 0.125f:F4}): span=[{supMinY:F4}..{supMaxY:F4}].");
                Capture(camera, "round20-v03-grandstand-bench-closeup");
                Note($"Round20 V03 Grandstand(Stage5Beat1)实测: rows={stepCols.Length}, row0StepTopY={gsStep0.max.y:F4}, benchSupportSpan=[{supMinY:F4}..{supMaxY:F4}]。");

                // 5) Stage 6 Beat 0 (case 24) & Stage 12 Beat 0 (case 48): V05 Both adjusted Damaged Trams real clearance Require
                SelectFixtureMission(p, 6);
                foreach (var step in WaitTransition("Stage6Beat0")) yield return step;
                Transform tram6 = FindActiveTransformByName("AbandonedTram");
                Transform bay6 = FindHighestShikumenBayRoot("ShikumenBay_Red");
                Require(tram6 != null && bay6 != null, "GraphicsRound20 V05 failed to locate AbandonedTram or ShikumenBay_Red root in Stage 6 Beat 0.");
                var tram6Cols = tram6.GetComponentsInChildren<Collider>(true);
                Require(tram6Cols.Length > 0, "GraphicsRound20 V05 Stage 6 Beat 0 AbandonedTram has no colliders.");
                Bounds t6Bounds = tram6Cols[0].bounds;
                for (int i = 1; i < tram6Cols.Length; i++) t6Bounds.Encapsulate(tram6Cols[i].bounds);
                Require(TryMeasureHierarchyRenderers(bay6, out Bounds b6Bounds, out _, out _),
                    "GraphicsRound20 V05 failed to measure ShikumenBay_Red renderers in Stage 6 Beat 0.");
                float gap6 = b6Bounds.min.x - t6Bounds.max.x;
                Require(gap6 >= 0.50f, $"GraphicsRound20 V05 Stage 6 Beat 0 tram-to-building clearance insufficient: gap={gap6:F3}m.");
                Note($"Round20 V05 Stage6Beat0 损毁电车实测: tramX=[{t6Bounds.min.x:F3}..{t6Bounds.max.x:F3}], rightBayMinX={b6Bounds.min.x:F3}, clearance={gap6:F3}m。");

                SelectFixtureMission(p, 12);
                foreach (var step in WaitTransition("Stage12Beat0")) yield return step;
                Transform tram12 = FindActiveTransformByName("AbandonedTram");
                Transform bay12 = FindHighestShikumenBayRoot("ShikumenBay_Red");
                Require(tram12 != null && bay12 != null, "GraphicsRound20 V05 failed to locate AbandonedTram or ShikumenBay_Red root in Stage 12 Beat 0.");
                var tram12Cols = tram12.GetComponentsInChildren<Collider>(true);
                Require(tram12Cols.Length > 0, "GraphicsRound20 V05 Stage 12 Beat 0 AbandonedTram has no colliders.");
                Bounds t12Bounds = tram12Cols[0].bounds;
                for (int i = 1; i < tram12Cols.Length; i++) t12Bounds.Encapsulate(tram12Cols[i].bounds);
                Require(TryMeasureHierarchyRenderers(bay12, out Bounds b12Bounds, out _, out _),
                    "GraphicsRound20 V05 failed to measure ShikumenBay_Red renderers in Stage 12 Beat 0.");
                float gap12 = t12Bounds.min.x - b12Bounds.max.x;
                Require(gap12 >= 0.50f, $"GraphicsRound20 V05 Stage 12 Beat 0 tram-to-building clearance insufficient: gap={gap12:F3}m.");
                AimCameraAt(new Vector3(t12Bounds.max.x + 5.2f, t12Bounds.min.y + 2.4f, t12Bounds.max.z + 6.5f), t12Bounds.center);
                yield return null;
                Capture(camera, "round20-v05-tram-stage12-closeup");
                Note($"Round20 V05 Stage12Beat0 损毁电车实测: tramX=[{t12Bounds.min.x:F3}..{t12Bounds.max.x:F3}], leftBayMaxX={b12Bounds.max.x:F3}, clearance={gap12:F3}m。");

                Note("PASS Round20 建筑升级与场景第二窄轮 9 张实测近景证据完成（三款石库门、通用凹窗Building、运行期补给箱、固定wood-crate、Stage5Beat1看台、两处损毁电车间距、银行拱窗接缝）。");
            }
            finally
            {
                camera.transform.localPosition = savedCamLocalPos;
                camera.transform.localRotation = savedCamLocalRot;
                Time.timeScale = savedTimeScale;
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
            }
        }
        private static IEnumerable GraphicsRound20Evidence(VRPlayerController p, ShanghaiVRHud hud, Camera camera)
        {
            float savedTimeScale = Time.timeScale;
            bool savedLegacyCamera = p.Sim != null && p.Sim.LegacyCameraEnabled;
            Vector3 savedCamLocalPos = camera.transform.localPosition;
            Quaternion savedCamLocalRot = camera.transform.localRotation;
            float savedFov = camera.fieldOfView;
            float savedAspect = camera.aspect;
            Vector3 savedRightLocalPos = p.RightController != null ? p.RightController.localPosition : Vector3.zero;
            Quaternion savedRightLocalRot = p.RightController != null ? p.RightController.localRotation : Quaternion.identity;

            var drivers = Object.FindObjectsByType<TrackedPoseDriver>(FindObjectsSortMode.None);
            var savedDriverEnabled = new bool[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                savedDriverEnabled[i] = drivers[i].enabled;
                drivers[i].enabled = false;
            }

            const BindingFlags PrivInst = BindingFlags.Instance | BindingFlags.NonPublic;
            var enemiesField = typeof(VRPlayerController).GetField("_enemyControllers", PrivInst);
            var weaponVisualsField = typeof(VRPlayerController).GetField("_weaponVisuals", PrivInst);
            var effectsField = typeof(VRPlayerController).GetField("_effects", PrivInst);
            var rightInputField = typeof(VRPlayerController).GetField("_rightInput", PrivInst);
            var handInputType = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            var sampleValuesMethod = handInputType != null ? handInputType.GetMethod("SampleValues", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
            var trackedField = handInputType != null ? handInputType.GetField("Tracked", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;

            var ecUpdateMethod = typeof(EnemyController).GetMethod("Update", PrivInst);
            var ecLateUpdateMethod = typeof(EnemyController).GetMethod("LateUpdate", PrivInst);
            var ecVisualsField = typeof(EnemyController).GetField("_visuals", PrivInst);
            var ecBaseClipField = typeof(EnemyController).GetField("_baseClip", PrivInst);
            var ecOneShotClipField = typeof(EnemyController).GetField("_oneShotClip", PrivInst);
            var ecLegacyAnimField = typeof(EnemyController).GetField("_legacyAnim", PrivInst);
            var visualsType = ecVisualsField?.FieldType;
            var visLifePhaseField = visualsType?.GetField("_lifePhase", PrivInst);
            var visCrouchField = visualsType?.GetField("_crouch", PrivInst);
            var visFallingField = visualsType?.GetField("_falling", PrivInst);
            var visLandingField = visualsType?.GetField("_landing", PrivInst);
            var visEntryPoseField = visualsType?.GetField("_entryPose", PrivInst);
            var visPoseAppliedField = visualsType?.GetField("_poseApplied", PrivInst);
            var visHipsField = visualsType?.GetField("_hips", PrivInst);
            var visComputeBootLowestMethod = visualsType?.GetMethod("ComputeBootLowestY", PrivInst);

            var rpIntactField = typeof(RouteProp).GetField("Intact", PrivInst);
            var rpRemainsField = typeof(RouteProp).GetField("Remains", PrivInst);
            var rpMaxHealthField = typeof(RouteProp).GetField("MaximumHealth", PrivInst);
            var rpMovingField = typeof(RouteProp).GetField("Moving", PrivInst);

            var reRiderField = typeof(ShanghaiRouteEncounter).GetField("_motorbikeRider", PrivInst);
            var rePhaseField = typeof(ShanghaiRouteEncounter).GetField("_motorbikePhase", PrivInst);

            var wvWeaponsField = typeof(ShanghaiWeaponVisuals).GetField("_weapons", PrivInst);
            var wvScopeCamField = typeof(ShanghaiWeaponVisuals).GetField("_scopeCamera", PrivInst);

            var fxDebrisField = typeof(ShanghaiCombatEffects).GetField("_debris", PrivInst);
            var fxSparksField = typeof(ShanghaiCombatEffects).GetField("_sparks", PrivInst);
            var fxPuffsField = typeof(ShanghaiCombatEffects).GetField("_puffs", PrivInst);
            var fxDebrisCursorField = typeof(ShanghaiCombatEffects).GetField("_debrisCursor", PrivInst);
            var fxSparkCursorField = typeof(ShanghaiCombatEffects).GetField("_sparkCursor", PrivInst);
            var fxPuffCursorField = typeof(ShanghaiCombatEffects).GetField("_puffCursor", PrivInst);
            var fxWarningsField = typeof(ShanghaiCombatEffects).GetField("_warnings", PrivInst);

            Require(enemiesField != null && weaponVisualsField != null && effectsField != null && rightInputField != null,
                "GraphicsRound20Evidence: missing VRPlayerController reflection fields.");
            Require(handInputType != null && sampleValuesMethod != null && trackedField != null,
                "GraphicsRound20Evidence: missing HandInput reflection handles.");
            Require(ecUpdateMethod != null && ecLateUpdateMethod != null && ecVisualsField != null &&
                ecBaseClipField != null && ecOneShotClipField != null && ecLegacyAnimField != null,
                "GraphicsRound20Evidence: missing EnemyController reflection handles.");
            Require(visLifePhaseField != null && visCrouchField != null && visFallingField != null &&
                visLandingField != null && visEntryPoseField != null && visPoseAppliedField != null &&
                visHipsField != null && visComputeBootLowestMethod != null,
                "GraphicsRound20Evidence: missing ShanghaiEnemyVisuals pose diagnostic reflection handles.");
            Require(rpIntactField != null && rpRemainsField != null && rpMaxHealthField != null && rpMovingField != null,
                "GraphicsRound20Evidence: missing RouteProp reflection handles.");
            Require(reRiderField != null && rePhaseField != null,
                "GraphicsRound20Evidence: missing ShanghaiRouteEncounter reflection handles.");
            Require(wvWeaponsField != null && wvScopeCamField != null,
                "GraphicsRound20Evidence: missing ShanghaiWeaponVisuals reflection handles.");
            Require(fxDebrisField != null && fxSparksField != null && fxPuffsField != null &&
                fxDebrisCursorField != null && fxSparkCursorField != null && fxPuffCursorField != null && fxWarningsField != null,
                "GraphicsRound20Evidence: missing ShanghaiCombatEffects reflection handles.");

            void AimCameraWorld(Vector3 worldPos, Vector3 lookTarget)
            {
                camera.transform.position = worldPos;
                Vector3 dir = lookTarget - worldPos;
                if (dir.sqrMagnitude > 0.0001f) camera.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }

            void RestoreHeadPov()
            {
                camera.transform.localPosition = savedCamLocalPos;
                camera.transform.localRotation = savedCamLocalRot;
                camera.fieldOfView = savedFov;
            }

            void KeepPlayerAlive()
            {
                if (p.Sim != null && p.Sim.Health < 60) p.Sim.Health = 100;
            }

            void SampleRightGrip(bool gripHeld, bool gripValid = true)
            {
                object hi = rightInputField.GetValue(p);
                Require(hi != null, "GraphicsRound20Evidence: _rightInput is null.");
                trackedField.SetValue(hi, true);
                sampleValuesMethod.Invoke(hi, new object[] { false, false, false, gripHeld, false, Vector2.zero, gripValid });
                rightInputField.SetValue(p, hi);
                InvokePlayer(p, "UpdateRifleAdsInput", default(UnityEngine.XR.InputDevice));
            }

            void CloseAdsByGrip()
            {
                InvokePlayer(p, "InvalidateInputs");
                SampleRightGrip(false, false);
                InvokePlayer(p, "InvalidateInputs");
            }

            void OpenAdsByGrip(string context)
            {
                CloseAdsByGrip();
                SampleRightGrip(false, true);
                SampleRightGrip(true, true);
                Require(p.RifleAdsActive, $"GraphicsRound20Evidence Scope ({context}): neutral+fresh SampleValues grip press did not activate RifleAdsActive.");
            }

            EnemyController EnsureEnemyActor(EnemyState state, string label)
            {
                Require(state != null, $"GraphicsRound20Evidence: missing EnemyState for {label}.");
                if (!state.Active) state.Active = true;
                var map = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                EnemyController ec = null;
                if (map == null || !map.TryGetValue(state.Id, out ec) || ec == null)
                {
                    InvokePlayer(p, "CreateEnemyActor", state.Id);
                    map = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                    if (map != null) map.TryGetValue(state.Id, out ec);
                }
                Require(ec != null, $"GraphicsRound20Evidence: failed to materialize EnemyController for {label} ({state.Id}).");
                return ec;
            }

            void StepEnemyPose(EnemyController ec, float dt)
            {
                ecUpdateMethod.Invoke(ec, null);
                ec.Sync(dt, false);
                var legacyAnim = ecLegacyAnimField.GetValue(ec) as Animation;
                if (legacyAnim != null && legacyAnim.enabled)
                    legacyAnim.Sample();
                ecLateUpdateMethod.Invoke(ec, null);
            }

            bool MeasureBodyWorldBounds(EnemyController actor, out Bounds bodyBounds)
            {
                bodyBounds = default;
                bool hasPoint = false;
                var baked = new Mesh();
                try
                {
                    foreach (var smr in actor.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    {
                        if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null ||
                            IsExcludedBodyRenderer(smr.transform, actor.transform))
                            continue;
                        baked.Clear();
                        // Match MeasureEnemyBodyLowestY convention: BakeMesh(false) + TransformPoint (avoid double scaling).
                        smr.BakeMesh(baked, false);
                        var verts = baked.vertices;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            Vector3 wp = smr.transform.TransformPoint(verts[i]);
                            if (!hasPoint) { bodyBounds = new Bounds(wp, Vector3.zero); hasPoint = true; }
                            else bodyBounds.Encapsulate(wp);
                        }
                    }
                }
                finally
                {
                    Object.DestroyImmediate(baked);
                }
                return hasPoint;
            }

            string CaptureAndVerifyActorSameFrame(EnemyController actor, string shotName, bool checkBladeHand, out string renderSyncDiag)
            {
                var allRenderers = actor.GetComponentsInChildren<Renderer>(false);
                var bodySmrs = new List<SkinnedMeshRenderer>();
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    if (allRenderers[i] is SkinnedMeshRenderer smr && smr.enabled && smr.gameObject.activeInHierarchy &&
                        smr.sharedMesh != null && !IsExcludedBodyRenderer(smr.transform, actor.transform))
                        bodySmrs.Add(smr);
                }
                Require(bodySmrs.Count > 0, $"GraphicsRound20Evidence [{shotName}] no active body SkinnedMeshRenderer found.");

                var savedForce = new bool[bodySmrs.Count];
                var savedOffscreen = new bool[bodySmrs.Count];
                for (int i = 0; i < bodySmrs.Count; i++)
                {
                    savedForce[i] = bodySmrs[i].forceMatrixRecalculationPerRender;
                    savedOffscreen[i] = bodySmrs[i].updateWhenOffscreen;
                    bodySmrs[i].forceMatrixRecalculationPerRender = true;
                    bodySmrs[i].updateWhenOffscreen = true;
                }

                float cpuMinPxY = float.PositiveInfinity, cpuMaxPxY = float.NegativeInfinity;
                float cpuMinPxX = float.PositiveInfinity, cpuMaxPxX = float.NegativeInfinity;
                var bakedMesh = new Mesh();
                try
                {
                    // 1. Save formal evidence PNG with complete real actor (body + weapon + warning + shadows untouched).
                    Capture(camera, shotName);

                    // 2. Compute CPU body-SMR projection using the exact same BakeMesh(false)+TransformPoint convention as MeasureEnemyBodyLowestY.
                    for (int s = 0; s < bodySmrs.Count; s++)
                    {
                        var smr = bodySmrs[s];
                        bakedMesh.Clear();
                        smr.BakeMesh(bakedMesh, false);
                        var verts = bakedMesh.vertices;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            Vector3 vp = camera.WorldToViewportPoint(smr.transform.TransformPoint(verts[i]));
                            if (vp.z <= 0.05f) continue;
                            float pxX = vp.x * 1280f, pxY = vp.y * 720f;
                            if (pxX < cpuMinPxX) cpuMinPxX = pxX;
                            if (pxX > cpuMaxPxX) cpuMaxPxX = pxX;
                            if (pxY < cpuMinPxY) cpuMinPxY = pxY;
                            if (pxY > cpuMaxPxY) cpuMaxPxY = pxY;
                        }
                    }

                    // 3. Two off-disk same-frame diagnostic renders:
                    //    (a) bodyOnlyPixels: only body SMRs enabled, ShadowCastingMode.Off (no katana/warning/shadow bleed)
                    //    (b) bgOnlyPixels: all actor renderers disabled
                    //    Restore all enabled flags & ShadowCastingMode in finally.
                    var savedEnabled = new bool[allRenderers.Length];
                    var savedShadows = new ShadowCastingMode[allRenderers.Length];
                    var bodySmrSet = new HashSet<Renderer>(bodySmrs);
                    Color32[] bodyOnlyPixels;
                    Color32[] bgOnlyPixels;
                    try
                    {
                        for (int i = 0; i < allRenderers.Length; i++)
                        {
                            savedEnabled[i] = allRenderers[i].enabled;
                            savedShadows[i] = allRenderers[i].shadowCastingMode;
                            bool isBody = bodySmrSet.Contains(allRenderers[i]);
                            allRenderers[i].enabled = isBody;
                            allRenderers[i].shadowCastingMode = ShadowCastingMode.Off;
                        }
                        bodyOnlyPixels = RenderCameraPixelsOnly(camera);

                        for (int i = 0; i < allRenderers.Length; i++)
                            allRenderers[i].enabled = false;
                        bgOnlyPixels = RenderCameraPixelsOnly(camera);
                    }
                    finally
                    {
                        for (int i = 0; i < allRenderers.Length; i++)
                        {
                            if (allRenderers[i] == null) continue;
                            allRenderers[i].enabled = savedEnabled[i];
                            allRenderers[i].shadowCastingMode = savedShadows[i];
                        }
                    }

                    int renMinX = 1280, renMaxX = -1, renMinY = 720, renMaxY = -1, diffPx = 0;
                    for (int y = 0; y < 720; y++)
                    {
                        int row = y * 1280;
                        for (int x = 0; x < 1280; x++)
                        {
                            int idx = row + x;
                            var a = bodyOnlyPixels[idx];
                            var b = bgOnlyPixels[idx];
                            int diff = Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                            if (diff > 24)
                            {
                                diffPx++;
                                if (x < renMinX) renMinX = x;
                                if (x > renMaxX) renMaxX = x;
                                if (y < renMinY) renMinY = y;
                                if (y > renMaxY) renMaxY = y;
                            }
                        }
                    }

                    Require(diffPx > 500 && !float.IsNaN(cpuMinPxY) && !float.IsInfinity(cpuMinPxY) && !float.IsNaN(cpuMaxPxY) && !float.IsInfinity(cpuMaxPxY),
                        $"GraphicsRound20Evidence [{shotName}] body SMR missing from diagnostic render or CPU BakeMesh (diffPx={diffPx}, cpuY=[{cpuMinPxY:F1},{cpuMaxPxY:F1}]).");

                    float clampedCpuMinY = Mathf.Clamp(cpuMinPxY, 0f, 719f);
                    float clampedCpuMaxY = Mathf.Clamp(cpuMaxPxY, 0f, 719f);
                    float dMinY = renMinY - clampedCpuMinY;
                    float dMaxY = renMaxY - clampedCpuMaxY;
                    string bladeDiag = "";
                    if (checkBladeHand)
                    {
                        Transform handR = actor.GetComponentsInChildren<Transform>(true)
                            .FirstOrDefault(t => t != null && (t.name == "Hand_R" || t.name.EndsWith("Hand_R", StringComparison.OrdinalIgnoreCase)));
                        Transform weaponMount = actor.GetComponentsInChildren<Transform>(true)
                            .FirstOrDefault(t => t != null && t.name == "WeaponMount");
                        Renderer bladeRen = actor.GetComponentsInChildren<MeshRenderer>(false)
                            .FirstOrDefault(r => r != null && r.enabled && r.gameObject.activeInHierarchy &&
                                ((r.name ?? "").IndexOf("Katana", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (r.name ?? "").IndexOf("Blade", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (r.name ?? "").IndexOf("Sword", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (weaponMount != null && r.transform.IsChildOf(weaponMount)) ||
                                 (handR != null && r.transform.IsChildOf(handR))));
                        Require(handR != null,
                            $"GraphicsRound20Evidence [{shotName}] required Hand_R bone transform not found on '{actor.name}'.");
                        Require(bladeRen != null,
                            $"GraphicsRound20Evidence [{shotName}] required active blade MeshRenderer not found on '{actor.name}' (handR='{handR.name}', weaponMount='{(weaponMount != null ? weaponMount.name : "null")}').");

                        Vector3 hv = camera.WorldToViewportPoint(handR.position);
                        int hx = Mathf.RoundToInt(hv.x * 1280f), hy = Mathf.RoundToInt(hv.y * 720f);
                        int nearHandPx = 0;
                        for (int yy = Mathf.Max(0, hy - 36); yy <= Mathf.Min(719, hy + 36); yy++)
                        for (int xx = Mathf.Max(0, hx - 36); xx <= Mathf.Min(1279, hx + 36); xx++)
                        {
                            int idx = yy * 1280 + xx;
                            var a = bodyOnlyPixels[idx]; var b = bgOnlyPixels[idx];
                            if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 24) nearHandPx++;
                        }
                        float bladeDist = Vector3.Distance(handR.position, bladeRen.bounds.ClosestPoint(handR.position));
                        bladeDiag = $" handR=({hx},{hy},bodyNearPx={nearHandPx}) bladeClosestDist={bladeDist:F3}({bladeRen.name})";
                        Require(nearHandPx >= 30,
                            $"GraphicsRound20Evidence [{shotName}] rendered body SMR pixels diverged from CPU Hand_R ({hx},{hy}): bodyNearPx={nearHandPx}.");
                        Require(bladeDist <= 0.16f,
                            $"GraphicsRound20Evidence [{shotName}] blade '{bladeRen.name}' detached from Hand_R: closestDist={bladeDist:F3}m.");
                    }

                    renderSyncDiag = $"cpuRawPxY=[{cpuMinPxY:F1},{cpuMaxPxY:F1}] cpuClampY=[{clampedCpuMinY:F1},{clampedCpuMaxY:F1}] renBodyPxY=[{renMinY},{renMaxY}] dMinY={dMinY:F1} dMaxY={dMaxY:F1} diffPx={diffPx}{bladeDiag}";
                    Require(Mathf.Abs(dMinY) <= 32f && Mathf.Abs(dMaxY) <= 32f,
                        $"GraphicsRound20Evidence [{shotName}] CPU body BakeMesh vs rendered body SMR mismatch: {renderSyncDiag}");
                    return renderSyncDiag;
                }
                finally
                {
                    Object.DestroyImmediate(bakedMesh);
                    for (int i = 0; i < bodySmrs.Count; i++)
                    {
                        if (bodySmrs[i] == null) continue;
                        bodySmrs[i].forceMatrixRecalculationPerRender = savedForce[i];
                        bodySmrs[i].updateWhenOffscreen = savedOffscreen[i];
                    }
                }
            }

            string FormatEnemyPoseDiag(EnemyController ec, string meshSummary)
            {
                string baseClip = ecBaseClipField.GetValue(ec) as string ?? "";
                string oneShotClip = ecOneShotClipField.GetValue(ec) as string ?? "";
                string animDiag = "none";
                var legacyAnim = ecLegacyAnimField.GetValue(ec) as Animation;
                if (legacyAnim != null)
                {
                    var parts = new List<string>();
                    foreach (AnimationState st in legacyAnim)
                    {
                        if (st != null && (st.enabled || st.weight > 0.001f || st.name == baseClip || st.name == oneShotClip))
                            parts.Add($"{st.name}(t={st.time:F3}/{st.length:F3},w={st.weight:F2},en={st.enabled})");
                    }
                    animDiag = parts.Count > 0 ? string.Join(",", parts) : $"enabled={legacyAnim.enabled}";
                }
                object vis = ecVisualsField.GetValue(ec);
                string visDiag = "vis=null";
                if (vis != null)
                {
                    float lp = (float)visLifePhaseField.GetValue(vis);
                    float cr = (float)visCrouchField.GetValue(vis);
                    bool fl = (bool)visFallingField.GetValue(vis);
                    float ld = (float)visLandingField.GetValue(vis);
                    float ep = (float)visEntryPoseField.GetValue(vis);
                    bool pa = (bool)visPoseAppliedField.GetValue(vis);
                    var hips = visHipsField.GetValue(vis) as Transform;
                    float bootY = (float)visComputeBootLowestMethod.Invoke(vis, null);
                    string hipsStr = hips != null ? $"hipsW={hips.position.y:F4}/L={hips.localPosition.y:F4}" : "hips=null";
                    visDiag = $"lifePhase={lp:F3},crouch={cr:F3},fall={fl},land={ld:F3},entry={ep:F3},poseApplied={pa},{hipsStr},bootSkinY={bootY:F4}";
                }
                return $"id={ec.State.Id} statePos={ec.State.Pos:F4} root={ec.transform.position:F4} moving={ec.State.Moving} crouched={ec.State.Crouched} " +
                    $"base='{baseClip}' oneShot='{oneShotClip}' anim=[{animDiag}] {visDiag} bake=[{meshSummary}]";
            }

            bool IsPropMoving(RouteProp prop) => (bool)rpMovingField.GetValue(prop);

            try
            {
                Time.timeScale = 1f;
                camera.aspect = 1280f / 720f;

                // =========================================================================
                // 1. Blade 3-phase (Stage 0 Beat 0 real Ronin, pose fixture; apply final Sync right before Capture)
                // =========================================================================
                SelectFixtureMission(p, 0);
                foreach (var step in DisplayStation(p, 0)) yield return step;
                var roninState = p.Sim.Enemies.FirstOrDefault(e => e != null && !e.Dead && e.Wave == 0 && e.Role == EnemyRole.Ronin);
                var ronin = EnsureEnemyActor(roninState, "Stage0 Beat0 Ronin");
                Vector3 roninBasePos = ronin.State.Pos;
                Vector3 toCam = (camera.transform.position - roninBasePos);
                toCam.y = 0f;
                Vector3 forwardDir = toCam.sqrMagnitude > 0.01f ? toCam.normalized : Vector3.forward;
                Vector3 sideDir = Vector3.Cross(Vector3.up, forwardDir).normalized;
                Vector3 bladeCamPos = roninBasePos + forwardDir * 2.05f + sideDir * 0.95f + Vector3.up * 1.32f;
                Vector3 bladeLookAt = roninBasePos + Vector3.up * 1.12f;

                // Approach (apply pose AFTER yield, sample Legacy Animation & verify CPU/rendered body SMR same-frame sync)
                AimCameraWorld(bladeCamPos, bladeLookAt);
                yield return null;
                ronin.State.Moving = true;
                ronin.State.Warning = 0f;
                ronin.State.Destination = roninBasePos + forwardDir * 1.5f;
                StepEnemyPose(ronin, 0.14f);
                StepEnemyPose(ronin, 0.14f);
                CaptureAndVerifyActorSameFrame(ronin, "r20-blade-approach", true, out string bladeApproachSync);
                string clipApproach = ecBaseClipField.GetValue(ronin) as string;

                // Windup
                AimCameraWorld(bladeCamPos, bladeLookAt);
                yield return null;
                ronin.State.Moving = false;
                ronin.State.Destination = roninBasePos;
                ronin.State.Warning = 0.85f;
                StepEnemyPose(ronin, 0.12f);
                StepEnemyPose(ronin, 0.12f);
                CaptureAndVerifyActorSameFrame(ronin, "r20-blade-windup", true, out string bladeWindupSync);
                string clipWindup = ecBaseClipField.GetValue(ronin) as string;

                // Slash
                AimCameraWorld(bladeCamPos, bladeLookAt);
                yield return null;
                ronin.State.Moving = false;
                ronin.State.Warning = 0f;
                ronin.TriggerFire();
                StepEnemyPose(ronin, 0.06f);
                CaptureAndVerifyActorSameFrame(ronin, "r20-blade-slash", true, out string bladeSlashSync);
                string clipSlash = ecBaseClipField.GetValue(ronin) as string;
                string oneShotSlash = ecOneShotClipField.GetValue(ronin) as string;
                Note($"Round20 Blade 3-phase (Stage0 Beat0 Ronin, pose fixture): approach='{clipApproach}' [{bladeApproachSync}], windup='{clipWindup}' [{bladeWindupSync}], slash='{clipSlash}' (oneShot='{oneShotSlash}') [{bladeSlashSync}].");

                // =========================================================================
                // 2. Ground & Deck Crouch 3-phase (same-frame final Sync + PlayMode 1cm/6cm boot-ground Require)
                // =========================================================================
                // 2A. Ground Rifleman (Stage 0 Beat 0, pose fixture)
                var groundState = p.Sim.Enemies.FirstOrDefault(e => e != null && !e.Dead && e.Wave == 0 && e.Role == EnemyRole.Rifleman && e.Entry == EnemyEntry.OnFoot);
                var groundActor = EnsureEnemyActor(groundState, "Stage0 Beat0 Ground Rifleman");
                Require(FindPhysicalGroundY(groundActor, out float gGroundY, out string gGroundHit),
                    "GraphicsRound20Evidence: ground Rifleman missing physical ground.");
                Vector3 gBase = groundActor.transform.position;
                groundActor.State.Moving = false;
                groundActor.State.Destination = groundActor.State.Pos;
                groundActor.State.Crouched = false;
                StepEnemyPose(groundActor, 0.25f);
                Require(MeasureBodyWorldBounds(groundActor, out Bounds gBodyBounds),
                    "GraphicsRound20Evidence: failed measuring ground Rifleman full body bounds for camera framing.");
                float gBodyH = Mathf.Max(1.45f, gBodyBounds.size.y);
                float gHalfFovRad = Mathf.Max(20f, camera.fieldOfView) * 0.5f * Mathf.Deg2Rad;
                float gCamDist = Mathf.Max(2.25f, (gBodyH * 0.72f) / Mathf.Tan(gHalfFovRad));
                Vector3 gLook = new Vector3(gBodyBounds.center.x, gBodyBounds.center.y, gBodyBounds.center.z);
                Vector3 gCamPos = gLook + new Vector3(1.55f, 0f, 0.65f).normalized * gCamDist + Vector3.up * 0.08f;

                AimCameraWorld(gCamPos, gLook);
                yield return null;
                groundActor.State.Moving = false;
                groundActor.State.Destination = groundActor.State.Pos;
                groundActor.State.Crouched = false;
                StepEnemyPose(groundActor, 0.25f);
                StepEnemyPose(groundActor, 0.25f);
                Require(MeasureEnemyBodyLowestY(groundActor, out float gStandY, out string gStandSummary),
                    "GraphicsRound20Evidence: failed measuring ground Rifleman standing lowestY.");
                string gStandDiag = FormatEnemyPoseDiag(groundActor, gStandSummary);
                CaptureAndVerifyActorSameFrame(groundActor, "r20-crouch-ground-standing", false, out string gStandSync);
                Require(gStandY >= gGroundY - 0.01f && gStandY <= gGroundY + 0.06f,
                    $"GraphicsRound20Evidence: ground Rifleman standing boot Y={gStandY:F4} out of range for groundY={gGroundY:F4}. {gStandDiag} | {gStandSync}");

                AimCameraWorld(gCamPos, gLook);
                yield return null;
                groundActor.State.Moving = false;
                groundActor.State.Crouched = true;
                StepEnemyPose(groundActor, 0.25f);
                StepEnemyPose(groundActor, 0.25f);
                Require(MeasureEnemyBodyLowestY(groundActor, out float gCrouchY, out string gCrouchSummary),
                    "GraphicsRound20Evidence: failed measuring ground Rifleman crouching lowestY.");
                string gCrouchDiag = FormatEnemyPoseDiag(groundActor, gCrouchSummary);
                CaptureAndVerifyActorSameFrame(groundActor, "r20-crouch-ground-crouching", false, out string gCrouchSync);
                Require(gCrouchY >= gGroundY - 0.01f && gCrouchY <= gGroundY + 0.06f,
                    $"GraphicsRound20Evidence: ground Rifleman crouching boot Y={gCrouchY:F4} out of range for groundY={gGroundY:F4}. {gCrouchDiag} | {gCrouchSync}");

                AimCameraWorld(gCamPos, gLook);
                yield return null;
                groundActor.State.Moving = false;
                groundActor.State.Crouched = false;
                for (int i = 0; i < 4; i++) StepEnemyPose(groundActor, 0.25f);
                Require(MeasureEnemyBodyLowestY(groundActor, out float gRestoredY, out string gRestoredSummary),
                    "GraphicsRound20Evidence: failed measuring ground Rifleman restored lowestY.");
                string gRestoredDiag = FormatEnemyPoseDiag(groundActor, gRestoredSummary);
                CaptureAndVerifyActorSameFrame(groundActor, "r20-crouch-ground-restored", false, out string gRestoredSync);
                Require(gRestoredY >= gGroundY - 0.01f && gRestoredY <= gGroundY + 0.06f,
                    $"GraphicsRound20Evidence: ground Rifleman restored boot Y={gRestoredY:F4} out of range for groundY={gGroundY:F4}. {gRestoredDiag} | {gRestoredSync}");
                Note($"Round20 Ground Crouch (Stage0 Beat0 Rifleman, pose fixture, ground='{gGroundHit}' y={gGroundY:F3}, bodyY=[{gBodyBounds.min.y:F3},{gBodyBounds.max.y:F3}], cam={gCamPos:F3}->{gLook:F3}): stand={gStandY:F3} [{gStandSync}], crouch={gCrouchY:F3} [{gCrouchSync}], restored={gRestoredY:F3} [{gRestoredSync}] | standDiag=({gStandDiag}) | crouchDiag=({gCrouchDiag}) | restoredDiag=({gRestoredDiag}).");

                // 2B. Elevated Deck Sniper (Stage 14 Beat 1, pose fixture)
                SelectFixtureMission(p, 14);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                var deckState = p.Sim.Enemies
                    .Where(e => e != null && !e.Dead && e.Wave == p.Sim.RouteIndex && e.Role == EnemyRole.Sniper && e.Entry == EnemyEntry.OnFoot && e.Pos.y > 2.5f)
                    .OrderByDescending(e => e.IsPresent)
                    .FirstOrDefault();
                var deckActor = EnsureEnemyActor(deckState, "Stage14 Beat1 Elevated Sniper");
                Require(FindPhysicalGroundY(deckActor, out float dDeckY, out string dDeckHit),
                    "GraphicsRound20Evidence: elevated Sniper missing physical Deck.");
                Require(dDeckY > 3.0f, $"GraphicsRound20Evidence: expected elevated Deck >3.0m, got {dDeckY:F3} ({dDeckHit}).");
                Vector3 dBase = deckActor.transform.position;
                float dSideSign = dBase.x >= 0f ? -1f : 1f;
                deckActor.State.Moving = false;
                deckActor.State.Destination = deckActor.State.Pos;
                deckActor.State.Crouched = false;
                StepEnemyPose(deckActor, 0.25f);
                Require(MeasureBodyWorldBounds(deckActor, out Bounds dBodyBounds),
                    "GraphicsRound20Evidence: failed measuring deck Sniper full body bounds for camera framing.");
                float dBodyH = Mathf.Max(1.45f, dBodyBounds.size.y);
                float dHalfFovRad = Mathf.Max(20f, camera.fieldOfView) * 0.5f * Mathf.Deg2Rad;
                float dCamDist = Mathf.Max(2.25f, (dBodyH * 0.72f) / Mathf.Tan(dHalfFovRad));
                Vector3 dLook = new Vector3(dBodyBounds.center.x, dBodyBounds.center.y, dBodyBounds.center.z);
                Vector3 dCamPos = dLook + new Vector3(dSideSign * 1.55f, 0f, 0.85f).normalized * dCamDist + Vector3.up * 0.08f;

                AimCameraWorld(dCamPos, dLook);
                yield return null;
                deckActor.State.Moving = false;
                deckActor.State.Destination = deckActor.State.Pos;
                deckActor.State.Crouched = false;
                StepEnemyPose(deckActor, 0.25f);
                StepEnemyPose(deckActor, 0.25f);
                Require(MeasureEnemyBodyLowestY(deckActor, out float dStandY, out string dStandSummary),
                    "GraphicsRound20Evidence: failed measuring deck Sniper standing lowestY.");
                string dStandDiag = FormatEnemyPoseDiag(deckActor, dStandSummary);
                CaptureAndVerifyActorSameFrame(deckActor, "r20-crouch-deck-standing", false, out string dStandSync);
                Require(dStandY >= dDeckY - 0.01f && dStandY <= dDeckY + 0.06f,
                    $"GraphicsRound20Evidence: deck Sniper standing boot Y={dStandY:F4} out of range for deckY={dDeckY:F4}. {dStandDiag} | {dStandSync}");

                AimCameraWorld(dCamPos, dLook);
                yield return null;
                deckActor.State.Moving = false;
                deckActor.State.Crouched = true;
                StepEnemyPose(deckActor, 0.25f);
                StepEnemyPose(deckActor, 0.25f);
                Require(MeasureEnemyBodyLowestY(deckActor, out float dCrouchY, out string dCrouchSummary),
                    "GraphicsRound20Evidence: failed measuring deck Sniper crouching lowestY.");
                string dCrouchDiag = FormatEnemyPoseDiag(deckActor, dCrouchSummary);
                CaptureAndVerifyActorSameFrame(deckActor, "r20-crouch-deck-crouching", false, out string dCrouchSync);
                Require(dCrouchY >= dDeckY - 0.01f && dCrouchY <= dDeckY + 0.06f,
                    $"GraphicsRound20Evidence: deck Sniper crouching boot Y={dCrouchY:F4} out of range for deckY={dDeckY:F4}. {dCrouchDiag} | {dCrouchSync}");

                AimCameraWorld(dCamPos, dLook);
                yield return null;
                deckActor.State.Moving = false;
                deckActor.State.Crouched = false;
                for (int i = 0; i < 4; i++) StepEnemyPose(deckActor, 0.25f);
                Require(MeasureEnemyBodyLowestY(deckActor, out float dRestoredY, out string dRestoredSummary),
                    "GraphicsRound20Evidence: failed measuring deck Sniper restored lowestY.");
                string dRestoredDiag = FormatEnemyPoseDiag(deckActor, dRestoredSummary);
                CaptureAndVerifyActorSameFrame(deckActor, "r20-crouch-deck-restored", false, out string dRestoredSync);
                Require(dRestoredY >= dDeckY - 0.01f && dRestoredY <= dDeckY + 0.06f,
                    $"GraphicsRound20Evidence: deck Sniper restored boot Y={dRestoredY:F4} out of range for deckY={dDeckY:F4}. {dRestoredDiag} | {dRestoredSync}");
                Note($"Round20 Deck Crouch (Stage14 Beat1 Sniper, pose fixture, deck='{dDeckHit}' y={dDeckY:F3}, bodyY=[{dBodyBounds.min.y:F3},{dBodyBounds.max.y:F3}], cam={dCamPos:F3}->{dLook:F3}): stand={dStandY:F3} [{dStandSync}], crouch={dCrouchY:F3} [{dCrouchSync}], restored={dRestoredY:F3} [{dRestoredSync}] | standDiag=({dStandDiag}) | crouchDiag=({dCrouchDiag}) | restoredDiag=({dRestoredDiag}).");

                // =========================================================================
                // 3. Hostage Single-Shot Lost (Stage 2 Beat 1)
                // =========================================================================
                SelectFixtureMission(p, 2);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                CheckActiveStage(p);
                Require(p.Sim.StageIndex == 2 && p.Sim.RouteIndex == 1 && p.Sim.Phase == GamePhase.Playing,
                    $"GraphicsRound20Evidence Hostage expected Stage 2 Beat 1 Playing, got S{p.Sim.StageIndex}B{p.Sim.RouteIndex} {p.Sim.Phase}.");
                RouteProp hostage = p.RouteEncounter.Props.FirstOrDefault(pr => pr != null && (pr.Kind & RouteFeature.Hostage) != 0 && pr.gameObject.activeInHierarchy && !pr.Consumed);
                Require(hostage != null && hostage.HitCollider != null && hostage.HitCollider.enabled,
                    "GraphicsRound20Evidence Hostage prop missing or inactive in Stage 2 Beat 1.");
                if (p.Sim.Equipment != EquipmentType.Pistol) Require(p.Sim.Equip(EquipmentType.Pistol), "GraphicsRound20Evidence Hostage failed to equip Pistol.");
                float hReadyDeadline = Time.realtimeSinceStartup + 5f;
                while ((p.Sim.Cooldown > 0f || p.Sim.ReloadLeft > 0f || p.Sim.Ammo <= 0) && Time.realtimeSinceStartup < hReadyDeadline)
                {
                    KeepPlayerAlive();
                    if (p.Sim.Ammo <= 0 && p.Sim.ReloadLeft <= 0f) p.Sim.RequestReload();
                    yield return null;
                }
                Vector3 hCenter = hostage.HitCollider.bounds.center;
                RestoreHeadPov();
                AimCameraWorld(camera.transform.position, hCenter);
                yield return null;
                Capture(camera, "r20-hostage-before");

                bool hostageShot = FireAtProp(p, hostage);
                Require(hostageShot, $"GraphicsRound20Evidence Hostage FireAtProp failed ({DescribeClosestShotToProp(p, hostage)}).");
                Require(p.Sim.ObjectiveHealth == 0 && p.Sim.Phase == GamePhase.Lost && p.Sim.FailureReason == "人质遇难，任务失败",
                    $"GraphicsRound20Evidence Hostage single-shot did not trigger Lost (objHp={p.Sim.ObjectiveHealth}, phase={p.Sim.Phase}, reason='{p.Sim.FailureReason}').");
                foreach (var step in WaitMenuSettled(hud, GamePhase.Lost)) yield return step;
                RestoreHeadPov();
                yield return null;
                Capture(camera, "r20-hostage-shot-lost");
                Note($"Round20 Hostage single-shot Lost captured (Stage2 Beat1, phase={p.Sim.Phase}, reason='{p.Sim.FailureReason}').");

                // =========================================================================
                // 4. Deck Natural Relocation (Require real move + Deck/boot) + Rear Wall Blocked (exact wallCol match)
                // =========================================================================
                SelectFixtureMission(p, 14);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                float expectedZ = p.Sim.RouteZ - 18f;
                var allBoxes = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None);
                var rearWalls = allBoxes.Where(c => c != null && c.enabled && c.gameObject.activeInHierarchy &&
                    c.gameObject.name == "RearBuildingWall" && Mathf.Abs(c.bounds.center.z - expectedZ) < 5f).ToArray();
                Require(rearWalls.Length >= 1, $"GraphicsRound20Evidence: RearBuildingWall not found near z={expectedZ:F1}.");
                var wallCol = rearWalls[0];

                // 4A. Natural Deck relocation (Burst -> Reload -> Reposition without ever editing Pos/Destination)
                var relocState = p.Sim.Enemies
                    .Where(e => e != null && !e.Dead && e.Wave == p.Sim.RouteIndex && e.Role == EnemyRole.Sniper && e.Pos.y > 2.5f && e.Entry == EnemyEntry.OnFoot)
                    .OrderByDescending(e => e.IsPresent)
                    .FirstOrDefault();
                var relocActor = EnsureEnemyActor(relocState, "Stage14 Beat1 Deck Reloc Sniper");
                Vector3 posA = relocState.Pos;
                int cycleA = relocState.AttackCycle;
                float relocSide = posA.x >= 0f ? -1f : 1f;
                Vector3 relocCam = new Vector3(posA.x + relocSide * 3.2f, posA.y + 1.15f, posA.z + 3.4f);
                AimCameraWorld(relocCam, posA + Vector3.up * 0.9f);
                yield return null;
                Capture(camera, "r20-deck-position-a");

                RestoreHeadPov();
                bool naturallyRelocated = false;
                float maxNaturalMove = 0f;
                Time.timeScale = 4f;
                float relocDeadline = Time.realtimeSinceStartup + 12f;
                while (Time.realtimeSinceStartup < relocDeadline && !relocState.Dead)
                {
                    KeepPlayerAlive();
                    float moved = Vector2.Distance(new Vector2(relocState.Pos.x, relocState.Pos.z), new Vector2(posA.x, posA.z));
                    if (moved > maxNaturalMove) maxNaturalMove = moved;
                    if (relocState.AttackCycle > cycleA && moved >= 0.25f && !relocState.Moving)
                    {
                        naturallyRelocated = true;
                        break;
                    }
                    yield return null;
                }
                Time.timeScale = 1f;
                Vector3 posB = relocState.Pos;
                Require(naturallyRelocated,
                    $"GraphicsRound20Evidence Deck natural relocation did not complete within 12s (cycle {cycleA}->{relocState.AttackCycle}, maxHorizMove={maxNaturalMove:F3}m, intent={relocState.Intent}, moving={relocState.Moving}, posA={posA}, posB={posB}).");
                AimCameraWorld(relocCam, posB + Vector3.up * 0.9f);
                yield return null;
                StepEnemyPose(relocActor, 0f);
                Require(FindPhysicalGroundY(relocActor, out float relocDeckY, out string relocDeckHit),
                    "GraphicsRound20Evidence Deck relocation: relocated Sniper has no physical Deck beneath feet.");
                Require(relocDeckY > 3.0f, $"GraphicsRound20Evidence Deck relocation: expected Deck >3.0m, got {relocDeckY:F3} ({relocDeckHit}).");
                Require(MeasureEnemyBodyLowestY(relocActor, out float relocBootY, out _),
                    "GraphicsRound20Evidence Deck relocation: failed measuring relocated Sniper boot Y.");
                Require(relocBootY >= relocDeckY - 0.01f && relocBootY <= relocDeckY + 0.06f,
                    $"GraphicsRound20Evidence Deck relocation: boot Y={relocBootY:F4} out of range for deckY={relocDeckY:F4}.");
                Capture(camera, "r20-deck-position-b");
                Note($"Round20 Deck Natural Relocation (Stage14 Beat1): cycle {cycleA}->{relocState.AttackCycle}, horizMove={maxNaturalMove:F3}m, deck='{relocDeckHit}' y={relocDeckY:F3}, bootY={relocBootY:F3}.");

                // 4B. Rear Wall Blocked: aim cleanly above ground cover into selected wallCol and Require exact collider match
                RestoreHeadPov();
                Vector3 behindWallTarget = new Vector3(wallCol.bounds.center.x, wallCol.bounds.max.y - 0.55f, wallCol.bounds.min.z - 1.5f);
                Pose wallAimPose = AimPoseForPoint(p, behindWallTarget);
                InvokePlayer(p, "ApplyAimPose", wallAimPose, false);
                InvokePlayer(p, "UpdateAimPreview", wallAimPose);
                object wallShot = InvokePlayer(p, "ResolveShot", wallAimPose);
                bool wallHasHit = ShotValue<bool>(wallShot, "HasHit");
                Require(wallHasHit, "GraphicsRound20Evidence RearWallBlocked: ResolveShot returned no hit.");
                RaycastHit wallHit = ShotValue<RaycastHit>(wallShot, "Hit");
                Require(wallHit.collider == wallCol,
                    $"GraphicsRound20Evidence RearWallBlocked: expected exact selected RearBuildingWall '{wallCol.name}', got '{(wallHit.collider != null ? wallHit.collider.name : "null")}' at {wallHit.point}.");
                AimCameraWorld(camera.transform.position, wallHit.point);
                yield return null;
                Capture(camera, "r20-rear-wall-blocked");
                Note($"Round20 RearWallBlocked: exact collider='{wallHit.collider.name}' dist={wallHit.distance:F2}m point={wallHit.point}.");

                // =========================================================================
                // 5. 98K Rifle Scope (same-frame neutral+fresh SampleValues grip after final yield; no _xrObserved/scope.enabled bypass)
                // =========================================================================
                SelectFixtureMission(p, 0);
                foreach (var step in DisplayStation(p, 0)) yield return step;
                p.Sim.CheatUnlockAllWeapons();
                if (p.Sim.Equipment != EquipmentType.Rifle)
                    Require(p.Sim.Equip(EquipmentType.Rifle), "GraphicsRound20Evidence Scope: failed to equip Rifle (98K).");
                InvokePlayer(p, "SyncEquipmentVisuals");
                InvokePlayer(p, "ResetWeaponFeel");
                CloseAdsByGrip();
                yield return null;

                object wvObj = weaponVisualsField.GetValue(p);
                Require(wvObj != null, "GraphicsRound20Evidence Scope: _weaponVisuals is null.");
                Camera scopeCam = (Camera)wvScopeCamField.GetValue(wvObj);
                Require(scopeCam != null, "GraphicsRound20Evidence Scope: _scopeCamera is null.");

                void RenderScopeFeed()
                {
                    var feed = scopeCam.targetTexture;
                    Require(scopeCam.enabled && feed != null, "GraphicsRound20Evidence Scope: live feed target is missing.");
                    // A SingleCameraRequest for the head camera does not render other cameras.
                    // Render the real scope target first, as URP does before the head camera in play.
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = feed };
                    Require(RenderPipeline.SupportsRenderRequest(scopeCam, request), "GraphicsRound20Evidence Scope: live feed request unsupported.");
                    RenderPipeline.SubmitRenderRequest(scopeCam, request);
                    var previousTarget = RenderTexture.active;
                    var probe = new Texture2D(feed.width, feed.height, TextureFormat.RGB24, false);
                    try
                    {
                        RenderTexture.active = feed;
                        probe.ReadPixels(new Rect(0, 0, feed.width, feed.height), 0, 0);
                        probe.Apply();
                        var pixels = probe.GetPixels32();
                        int lit = pixels.Count(pixel => pixel.r > 12 || pixel.g > 12 || pixel.b > 12);
                        var first = pixels[0];
                        int varied = pixels.Count(pixel =>
                            Math.Abs(pixel.r - first.r) + Math.Abs(pixel.g - first.g) + Math.Abs(pixel.b - first.b) > 25);
                        Require(lit > pixels.Length / 10 && varied > pixels.Length / 50,
                            $"GraphicsRound20Evidence Scope: blank live feed (lit={lit}, varied={varied}, pixels={pixels.Length}).");
                        Note($"Round20 Scope real target pixels: lit={lit}, varied={varied}, pixels={pixels.Length}.");
                    }
                    finally
                    {
                        RenderTexture.active = previousTarget;
                        Object.DestroyImmediate(probe);
                    }
                    hud.RefreshNow();
                    Canvas.ForceUpdateCanvases();
                }

                RestoreHeadPov();
                float baseMainFov = camera.fieldOfView;
                Require(!p.RifleAdsActive && !scopeCam.enabled, "GraphicsRound20Evidence Scope: ADS/_scopeCamera should be off before grip.");
                hud.RefreshNow();
                Canvas.ForceUpdateCanvases();
                Capture(camera, "r20-scope-off");

                // Same-frame scope-on via real neutral + fresh press SampleValues (no yield between OpenAdsByGrip and Capture,
                // because non-XR Editor frames call SetScopeActive(false,false) in UpdateHandheldPose).
                Pose neutralRightPose = new Pose(p.RightController.position, p.RightController.rotation);
                InvokePlayer(p, "UpdateAimPreview", neutralRightPose);
                InvokePlayer(p, "ApplyAimPose", neutralRightPose, false);
                OpenAdsByGrip("ScopeOn");
                Require(scopeCam.enabled && Mathf.Approximately(scopeCam.fieldOfView, 6.5f),
                    $"GraphicsRound20Evidence ScopeOn: _scopeCamera not enabled or FOV!=6.5 (enabled={scopeCam.enabled}, fov={scopeCam.fieldOfView:F2}).");
                Require(Mathf.Abs(camera.fieldOfView - baseMainFov) < 0.01f,
                    $"GraphicsRound20Evidence ScopeOn: main camera FOV changed during ADS ({baseMainFov:F2} -> {camera.fieldOfView:F2}).");
                RenderScopeFeed();
                Capture(camera, "r20-scope-on");
                CloseAdsByGrip();

                // Prepare live enemy target, wait one final frame, then re-sample actual collider center and run
                // aim -> OpenAdsByGrip -> projection check -> Capture(main & scope) -> FireFromPose all in the SAME frame.
                var scopeTargetState = p.Sim.Enemies.FirstOrDefault(e => e != null && !e.Dead && e.Wave == 0 && e.IsPresent)
                    ?? p.Sim.Enemies.FirstOrDefault(e => e != null && !e.Dead && e.Wave == 0);
                var scopeTargetActor = EnsureEnemyActor(scopeTargetState, "Stage0 Beat0 Scope Target");
                yield return null;
                KeepPlayerAlive();
                StepEnemyPose(scopeTargetActor, 0f);
                scopeTargetActor.BeginPhysicsPose();
                var targetProxies = scopeTargetActor.GetComponentsInChildren<EnemyHitProxy>(true);
                var bodyProxy = targetProxies.FirstOrDefault(pr => pr != null && !pr.IsHeadshot && pr.GetComponent<Collider>() != null)
                    ?? targetProxies.FirstOrDefault(pr => pr != null && pr.GetComponent<Collider>() != null);
                Require(bodyProxy != null, "GraphicsRound20Evidence Scope: target EnemyHitProxy collider missing.");
                Vector3 scopeAimPoint = bodyProxy.GetComponent<Collider>().bounds.center;
                scopeTargetActor.EndPhysicsPose();

                RestoreHeadPov();
                AimCameraWorld(camera.transform.position, scopeAimPoint);
                Pose scopePose = AimPoseForPoint(p, scopeAimPoint);
                InvokePlayer(p, "UpdateAimPreview", scopePose);
                InvokePlayer(p, "ApplyAimPose", scopePose, false);
                OpenAdsByGrip("ScopeAimTarget");

                object scopeShot = InvokePlayer(p, "ResolveShot", scopePose);
                bool scopeHasHit = ShotValue<bool>(scopeShot, "HasHit");
                bool scopeBlocked = ShotValue<bool>(scopeShot, "Blocked");
                RaycastHit scopeHit = ShotValue<RaycastHit>(scopeShot, "Hit");
                var scopeProxy = !scopeBlocked && scopeHasHit && scopeHit.collider != null ? scopeHit.collider.GetComponent<EnemyHitProxy>() : null;
                Require(scopeProxy != null && scopeProxy.EnemyId == scopeTargetState.Id,
                    $"GraphicsRound20Evidence Scope: ResolveShot did not hit target EnemyHitProxy '{scopeTargetState.Id}' (blocked={scopeBlocked}, hasHit={scopeHasHit}, hit='{(scopeHit.collider != null ? scopeHit.collider.name : "null")}').");
                Require(scopeCam.enabled && Mathf.Approximately(scopeCam.fieldOfView, 6.5f),
                    $"GraphicsRound20Evidence Scope: _scopeCamera disabled or FOV!=6.5 during same-frame ADS (enabled={scopeCam.enabled}, fov={scopeCam.fieldOfView:F2}).");
                Vector3 vp = scopeCam.WorldToViewportPoint(p.AimPoint);
                Require(vp.z > 0f && Mathf.Abs(vp.x - 0.5f) < 0.01f && Mathf.Abs(vp.y - 0.5f) < 0.01f,
                    $"GraphicsRound20Evidence Scope: AimPoint did not project to scope center within 0.01 tolerance (vp={vp}).");

                RenderScopeFeed();
                Capture(camera, "r20-scope-aim-target");
                Capture(scopeCam, "r20-scope-camera-zoom");

                int targetHpBefore = scopeTargetState.Hp;
                int ammoBefore = p.Sim.Ammo;
                InvokePlayer(p, "FireFromPose", scopePose);
                Require(p.Sim.Ammo == ammoBefore - 1,
                    $"GraphicsRound20Evidence Scope: FireFromPose did not consume 1 round (ammo {ammoBefore}->{p.Sim.Ammo}).");
                Require(scopeTargetState.Hp < targetHpBefore || scopeTargetState.Dead,
                    $"GraphicsRound20Evidence Scope: FireFromPose did not damage/kill target '{scopeTargetState.Id}' (hp {targetHpBefore}->{scopeTargetState.Hp}, dead={scopeTargetState.Dead}).");
                Note($"Round20 98K Scope (same-frame SampleValues neutral+fresh grip): mainFov={camera.fieldOfView:F2}, scopeCamFov={scopeCam.fieldOfView:F2}, aimVp=({vp.x:F4},{vp.y:F4},z={vp.z:F2}), targetHp={targetHpBefore}->{scopeTargetState.Hp}, ammo={ammoBefore}->{p.Sim.Ammo}.");
                CloseAdsByGrip();
                yield return null;

                // =========================================================================
                // 6. Four RouteProp Vehicles Before/After (no black Spent base after blast)
                // =========================================================================
                var vehicleCases = new[]
                {
                    new { Stage = 1, Beat = 1, Kind = RouteFeature.CarBlast, Tag = "car" },
                    new { Stage = 0, Beat = 3, Kind = RouteFeature.Truck, Tag = "truck" },
                    new { Stage = 3, Beat = 0, Kind = RouteFeature.Motorbike, Tag = "motorbike" },
                    new { Stage = 3, Beat = 3, Kind = RouteFeature.Boat, Tag = "boat" }
                };

                foreach (var vc in vehicleCases)
                {
                    SelectFixtureMission(p, vc.Stage);
                    if (vc.Beat > 0)
                    {
                        foreach (var step in DisplayStation(p, vc.Beat)) yield return step;
                    }
                    else
                    {
                        float tDeadline = Time.realtimeSinceStartup + 15f;
                        while (p.RouteEncounter.Transitioning)
                        {
                            Require(Time.realtimeSinceStartup < tDeadline, $"GraphicsRound20Evidence {vc.Tag} transition timed out.");
                            yield return null;
                        }
                    }

                    RouteProp vProp = p.RouteEncounter.Props.FirstOrDefault(pr => pr != null && (pr.Kind & vc.Kind) != 0 && pr.gameObject.activeInHierarchy && !pr.Consumed);
                    Require(vProp != null, $"GraphicsRound20Evidence {vc.Tag} active RouteProp not found at S{vc.Stage}B{vc.Beat}.");

                    float hitDeadline = Time.realtimeSinceStartup + 12f;
                    bool vHittable = false;
                    while (Time.realtimeSinceStartup < hitDeadline)
                    {
                        KeepPlayerAlive();
                        if (vProp.gameObject.activeInHierarchy && !vProp.Consumed && vProp.HitCollider != null && vProp.HitCollider.enabled)
                        {
                            Pose vPose = AimPoseForPoint(p, vProp.HitCollider.bounds.center);
                            object vShot = InvokePlayer(p, "ResolveShot", vPose);
                            if (!p.AimBlocked && ShotValue<bool>(vShot, "HasHit") &&
                                ShotValue<RaycastHit>(vShot, "Hit").collider.GetComponentInParent<RouteProp>() == vProp)
                            {
                                vHittable = true;
                                break;
                            }
                        }
                        yield return null;
                    }
                    Require(vHittable, $"GraphicsRound20Evidence {vc.Tag} never became hittable.");

                    Bounds vBounds = vProp.HitCollider.bounds;
                    Vector3 vFootprint = new Vector3(vBounds.center.x, vBounds.min.y + 0.35f, vBounds.center.z);
                    Vector3 vCamPos = vBounds.center + new Vector3(3.4f, 2.2f, 4.2f);
                    AimCameraWorld(vCamPos, vFootprint);
                    yield return null;
                    Capture(camera, $"r20-vehicle-{vc.Tag}-before");

                    if (p.Sim.Equipment != EquipmentType.Pistol) Require(p.Sim.Equip(EquipmentType.Pistol), $"GraphicsRound20Evidence {vc.Tag} failed to equip Pistol.");
                    int vMaxHp = (int)rpMaxHealthField.GetValue(vProp);
                    int vFired = 0;
                    float vFireDeadline = Time.realtimeSinceStartup + 25f;
                    while (!vProp.Consumed && vFired < vMaxHp && Time.realtimeSinceStartup < vFireDeadline)
                    {
                        KeepPlayerAlive();
                        if (p.Sim.Ammo <= 0 && p.Sim.ReloadLeft <= 0f) p.Sim.RequestReload();
                        if (p.Sim.Cooldown > 0f || p.Sim.ReloadLeft > 0f) { yield return null; continue; }
                        if (FireAtProp(p, vProp)) vFired++;
                        else yield return null;
                    }
                    Require(vProp.Consumed, $"GraphicsRound20Evidence {vc.Tag} not consumed via FireAtProp (fired={vFired}/{vMaxHp}).");

                    Time.timeScale = 2f;
                    float clearDeadline = Time.realtimeSinceStartup + 1.8f;
                    while (Time.realtimeSinceStartup < clearDeadline) { KeepPlayerAlive(); yield return null; }
                    Time.timeScale = 1f;

                    var intactTf = (Transform)rpIntactField.GetValue(vProp);
                    var remainsTf = (Transform)rpRemainsField.GetValue(vProp);
                    Require(intactTf != null && !intactTf.gameObject.activeInHierarchy, $"GraphicsRound20Evidence {vc.Tag} Intact still active after Consume.");
                    var spentRenderers = vProp.GetComponentsInChildren<Renderer>(true)
                        .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy &&
                            (r.gameObject.name.IndexOf("Spent", StringComparison.OrdinalIgnoreCase) >= 0 || (remainsTf != null && r.transform.IsChildOf(remainsTf))))
                        .ToArray();
                    Require(spentRenderers.Length == 0,
                        $"GraphicsRound20Evidence {vc.Tag} still shows black Spent base after Consume ({string.Join(",", spentRenderers.Select(r => r.gameObject.name))}).");

                    AimCameraWorld(vCamPos, vFootprint);
                    yield return null;
                    Capture(camera, $"r20-vehicle-{vc.Tag}-after");
                    Note($"Round20 Vehicle {vc.Tag} (S{vc.Stage}B{vc.Beat}): consumed in {vFired}/{vMaxHp} shots, spentBaseRenderers=0.");
                }

                // =========================================================================
                // 7. ArmoredCar & Tank Death (legitimate designed wreck vs illegal Spent base)
                // =========================================================================
                var enemyWreckCases = new[]
                {
                    new { Stage = 7, Role = EnemyRole.ArmoredCar, ShotName = "r20-armored-car-death", Label = "ArmoredCar" },
                    new { Stage = 14, Role = EnemyRole.Tank, ShotName = "r20-tank-death", Label = "Tank" }
                };

                foreach (var ew in enemyWreckCases)
                {
                    SelectFixtureMission(p, ew.Stage);
                    var ewState = p.Sim.Enemies.FirstOrDefault(e => e != null && e.Role == ew.Role);
                    Require(ewState != null, $"GraphicsRound20Evidence {ew.Label} not found on Stage {ew.Stage}.");
                    if (ewState.Wave > 0)
                    {
                        foreach (var step in DisplayStation(p, ewState.Wave)) yield return step;
                    }
                    else
                    {
                        float tDeadline = Time.realtimeSinceStartup + 15f;
                        while (p.RouteEncounter.Transitioning)
                        {
                            Require(Time.realtimeSinceStartup < tDeadline, $"GraphicsRound20Evidence {ew.Label} transition timed out.");
                            yield return null;
                        }
                    }
                    var ewActor = EnsureEnemyActor(ewState, ew.Label);
                    ewActor.Sync(0.05f, false);
                    int intactCount = ewActor.GetComponentsInChildren<Renderer>(true).Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
                    int guard = 0;
                    while (!ewState.Dead && guard < 12)
                    {
                        guard++;
                        p.Sim.ApplyExplosion(ewState.Pos, 4f, 20, new[] { ewState.Id });
                    }
                    Require(ewState.Dead, $"GraphicsRound20Evidence {ew.Label} was not destroyed by ApplyExplosion.");
                    ewActor.Sync(0.25f, false);
                    Require(ewActor.TerminalVisualActive, $"GraphicsRound20Evidence {ew.Label} did not enter TerminalVisualActive.");
                    object ewVis = ecVisualsField.GetValue(ewActor);
                    var ewWreckField = ewVis != null ? ewVis.GetType().GetField("_wreck", PrivInst) : null;
                    Transform ewWreck = ewWreckField != null ? (Transform)ewWreckField.GetValue(ewVis) : null;
                    Require(ewWreck != null && ewWreck.gameObject.activeInHierarchy, $"GraphicsRound20Evidence {ew.Label} legitimate _wreck missing or inactive.");
                    int terminalCount = ewActor.GetComponentsInChildren<Renderer>(true).Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
                    Require(terminalCount >= intactCount, $"GraphicsRound20Evidence {ew.Label} lost renderers on death ({intactCount}->{terminalCount}).");

                    Require(TryMeasureHierarchyRenderers(ewActor.transform, out Bounds ewBounds, out _, out _),
                        $"GraphicsRound20Evidence {ew.Label} failed to measure wreck bounds.");
                    AimCameraWorld(ewBounds.center + new Vector3(4.2f, 2.6f, 5.2f), ewBounds.center);
                    yield return null;
                    Capture(camera, ew.ShotName);
                    Note($"Round20 {ew.Label} death (S{ew.Stage}W{ewState.Wave}): TerminalVisualActive=true, _wreck active, renderers={intactCount}->{terminalCount}.");
                }

                // =========================================================================
                // 8. W01 All Available Weapons Root & Renderer Sync (deduplicated _weapons dictionary + key/SmgModel consistency)
                // =========================================================================
                SelectFixtureMission(p, 0);
                foreach (var step in DisplayStation(p, 0)) yield return step;
                p.Sim.CheatUnlockAllWeapons();
                // Explicit extra-gameplay fixture so EquipmentType.Camera is available for full 8-weapon coverage.
                p.Sim.LegacyCameraEnabled = true;
                object wvObjW01 = weaponVisualsField.GetValue(p);
                Require(wvObjW01 != null, "GraphicsRound20Evidence W01: _weaponVisuals is null.");
                var weaponsDict = wvWeaponsField.GetValue(wvObjW01) as IDictionary;
                Require(weaponsDict != null && weaponsDict.Count > 0, "GraphicsRound20Evidence W01: _weapons dictionary empty.");

                // Verify _weapons[Gun].Root == SmgModel.transform when SmgModel is present.
                if (p.SmgModel != null && weaponsDict.Contains(EquipmentType.Gun))
                {
                    object gunEntry = weaponsDict[EquipmentType.Gun];
                    var gunRootField = gunEntry.GetType().GetField("Root", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Transform gunRoot = gunRootField != null ? (Transform)gunRootField.GetValue(gunEntry) : null;
                    Require(gunRoot == p.SmgModel.transform,
                        $"GraphicsRound20Evidence W01: _weapons[Gun].Root ({(gunRoot != null ? gunRoot.name : "null")}) != SmgModel.transform ({p.SmgModel.name}).");
                }

                string InspectWeaponFrame(EquipmentType eq, string tag, out Transform activeRoot)
                {
                    activeRoot = null;
                    var uniqueActiveRoots = new HashSet<Transform>();
                    int inactiveVisibleRenderers = 0;
                    foreach (DictionaryEntry de in weaponsDict)
                    {
                        var keyEq = (EquipmentType)de.Key;
                        var rootField = de.Value.GetType().GetField("Root", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        Require(rootField != null, $"GraphicsRound20Evidence W01: Weapon.Root field missing for {keyEq}.");
                        Transform rTf = (Transform)rootField.GetValue(de.Value);
                        Require(rTf != null, $"GraphicsRound20Evidence W01: Weapon.Root is null for {keyEq}.");
                        bool isActive = rTf.gameObject.activeInHierarchy;
                        if (keyEq == eq)
                        {
                            Require(isActive, $"GraphicsRound20Evidence W01 [{eq} {tag}]: expected matching key Root '{rTf.name}' to be active.");
                            activeRoot = rTf;
                            uniqueActiveRoots.Add(rTf);
                        }
                        else
                        {
                            Require(!isActive, $"GraphicsRound20Evidence W01 [{eq} {tag}]: non-current key '{keyEq}' Root '{rTf.name}' remained active.");
                            inactiveVisibleRenderers += rTf.GetComponentsInChildren<Renderer>(true)
                                .Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy);
                        }
                    }
                    bool smgOn = p.SmgModel != null && p.SmgModel.activeInHierarchy;
                    bool smgMatch = (eq == EquipmentType.Gun) ? smgOn : !smgOn;
                    int visibleRenderers = activeRoot != null
                        ? activeRoot.GetComponentsInChildren<Renderer>(true).Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy)
                        : 0;
                    bool activeTfMatch = activeRoot != null && p.ActiveWeaponTransform == activeRoot;
                    Require(uniqueActiveRoots.Count == 1 && visibleRenderers > 0 && inactiveVisibleRenderers == 0 && smgMatch && activeTfMatch,
                        $"GraphicsRound20Evidence W01 [{eq} {tag}] mismatch: uniqueActiveRoots={uniqueActiveRoots.Count}, visibleRenderers={visibleRenderers}, inactiveVisible={inactiveVisibleRenderers}, smgOn={smgOn}, activeTfMatch={activeTfMatch}.");
                    return $"{tag}:uniqueRoots={uniqueActiveRoots.Count},renderers={visibleRenderers},smg={smgOn},tfMatch={activeTfMatch}";
                }

                int w01ShotCount = 0;
                foreach (EquipmentType eq in Enum.GetValues(typeof(EquipmentType)))
                {
                    RestoreHeadPov();
                    if (eq == EquipmentType.HeavyGun)
                    {
                        // Fixed-gun equipment fixture: its ownership and availability belong
                        // to a Mount station; CampaignChecks tests the actual guard/pickup path.
                        SelectFixtureMission(p, 8);
                        foreach (var step in DisplayStation(p, 3)) yield return step;
                        foreach (var guardState in p.Sim.Enemies.Where(e => e.Wave == 3 && e.Entry == EnemyEntry.Mounted))
                            guardState.Dead = true;
                        Require(p.Sim.CollectSupply() && CampaignRoute.Has(p.Sim.StageIndex, p.Sim.RouteIndex, RouteFeature.Mount),
                            "GraphicsRound20Evidence W01: fixed gun was not issued at the real Mount station.");
                        RestoreHeadPov();
                    }
                    Require(p.Sim.IsWeaponAvailable(eq),
                        $"GraphicsRound20Evidence W01: expected weapon {eq} available (LegacyCameraEnabled={p.Sim.LegacyCameraEnabled}).");
                    if (p.Sim.Equipment != eq)
                        Require(p.Sim.Equip(eq), $"GraphicsRound20Evidence W01: Equip({eq}) returned false.");
                    InvokePlayer(p, "SyncEquipmentVisuals");
                    string sameFrameDiag = InspectWeaponFrame(eq, "same", out _);
                    yield return null;
                    string nextFrameDiag = InspectWeaponFrame(eq, "next", out Transform curRoot);
                    if (TryMeasureHierarchyRenderers(curRoot, out Bounds wBounds, out _, out _))
                    {
                        float dist = Mathf.Clamp(wBounds.size.magnitude * 1.45f, 0.35f, 1.35f);
                        AimCameraWorld(wBounds.center + camera.transform.right * (dist * 0.55f) + Vector3.up * (dist * 0.22f) + camera.transform.forward * (dist * 0.8f), wBounds.center);
                    }
                    // Capture before another player LateUpdate moves the handheld model
                    // in response to the close-up head camera position.
                    hud.RefreshNow();
                    Canvas.ForceUpdateCanvases();
                    Capture(camera, $"r20-w01-weapon-{eq.ToString().ToLowerInvariant()}");
                    RestoreHeadPov();
                    w01ShotCount++;
                    Note($"Round20 W01 {eq}{(eq == EquipmentType.Camera ? " (extra gameplay LegacyCameraEnabled fixture)" : "")}: {sameFrameDiag}; {nextFrameDiag}.");
                }
                Require(w01ShotCount == 8, $"GraphicsRound20Evidence W01: expected 8 weapon shots, got {w01ShotCount}.");

                // =========================================================================
                // 9. Motorbike Bound Rider + Same-Wave Other Motorbike Entries (Stage 3 Beat 0)
                // =========================================================================
                SelectFixtureMission(p, 3);
                float motoTransDeadline = Time.realtimeSinceStartup + 15f;
                while (p.RouteEncounter.Transitioning)
                {
                    Require(Time.realtimeSinceStartup < motoTransDeadline, "GraphicsRound20Evidence Motorbike transition timed out.");
                    yield return null;
                }
                RouteProp motoProp = p.RouteEncounter.Props.FirstOrDefault(pr => pr != null && pr.Kind == RouteFeature.Motorbike && pr.gameObject.activeInHierarchy && !pr.Consumed);
                Require(motoProp != null, "GraphicsRound20Evidence Motorbike prop missing in Stage 3 Beat 0.");
                EnemyState boundRider = (EnemyState)reRiderField.GetValue(p.RouteEncounter);
                Require(boundRider != null, "GraphicsRound20Evidence Motorbike _motorbikeRider is null in Stage 3 Beat 0.");

                float rideDeadline = Time.realtimeSinceStartup + 12f;
                bool sawSyncedRide = false;
                while (Time.realtimeSinceStartup < rideDeadline && !boundRider.Dead)
                {
                    KeepPlayerAlive();
                    if (boundRider.Active && boundRider.IsPresent && boundRider.Intent == EnemyIntent.Flank && !boundRider.Crouched)
                    {
                        sawSyncedRide = true;
                        break;
                    }
                    yield return null;
                }
                Require(sawSyncedRide, $"GraphicsRound20Evidence Motorbike bound rider did not enter synced Flank ride (active={boundRider.Active}, intent={boundRider.Intent}, phase={rePhaseField.GetValue(p.RouteEncounter)}).");
                Vector3 motoPos1 = motoProp.transform.position;
                AimCameraWorld(motoPos1 + new Vector3(3.2f, 1.35f, 1.8f), motoPos1 + Vector3.up * 0.9f);
                yield return null;
                Capture(camera, "r20-moto-seq-1-riding");

                int mShots = 0;
                float mKillDeadline = Time.realtimeSinceStartup + 8f;
                while (!boundRider.Dead && mShots < 12 && Time.realtimeSinceStartup < mKillDeadline)
                {
                    KeepPlayerAlive();
                    if (p.Sim.Cooldown <= 0f && p.Sim.ReloadLeft <= 0f)
                    {
                        mShots++;
                        p.Sim.TryShoot(boundRider.Id, true, out _, out _, out _);
                    }
                    if (!boundRider.Dead) yield return null;
                }
                Require(boundRider.Dead, "GraphicsRound20Evidence Motorbike failed to kill bound rider.");
                float mStopDeadline = Time.realtimeSinceStartup + 6f;
                while (IsPropMoving(motoProp) && Time.realtimeSinceStartup < mStopDeadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                }
                Require(!IsPropMoving(motoProp), "GraphicsRound20Evidence Motorbike did not stop after bound rider death.");
                Vector3 motoPos2 = motoProp.transform.position;
                AimCameraWorld(motoPos2 + new Vector3(3.2f, 1.35f, 1.8f), motoPos2 + Vector3.up * 0.85f);
                yield return null;
                Capture(camera, "r20-moto-seq-2-rider-dead");

                var otherMotoStates = p.Sim.Enemies.Where(e => e != null && e.Wave == 0 && e.Entry == EnemyEntry.Motorbike && e != boundRider).ToList();
                Time.timeScale = 2f;
                float otherDeadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < otherDeadline)
                {
                    KeepPlayerAlive();
                    if (otherMotoStates.Any(e => e.Active && e.IsPresent && !e.Dead)) break;
                    yield return null;
                }
                Time.timeScale = 1f;
                var activeOther = otherMotoStates.FirstOrDefault(e => e.Active && e.IsPresent && !e.Dead);
                if (activeOther != null)
                {
                    AimCameraWorld(activeOther.Pos + new Vector3(2.8f, 1.35f, 2.2f), activeOther.Pos + Vector3.up * 0.9f);
                }
                else
                {
                    AimCameraWorld(motoPos2 + new Vector3(4.2f, 1.8f, 4.2f), motoPos2 + Vector3.up * 0.9f);
                }
                yield return null;
                Capture(camera, "r20-moto-seq-3-others");
                string otherSummary = string.Join("; ", otherMotoStates.Select(e => $"{e.Id}:active={e.Active},present={e.IsPresent},intent={e.Intent},crouch={e.Crouched},dead={e.Dead}"));
                Note($"Round20 Motorbike Sequence (Stage3 Beat0): boundRider='{boundRider.Id}' killed in {mShots} shots, stopped={(!IsPropMoving(motoProp))}, otherMotoCount={otherMotoStates.Count} [{otherSummary}].");

                // =========================================================================
                // 10. V07 Real Explosion Debris 3-Stage (track exact blast slots via cursors; Require expiry after real max Duration+Delay)
                // =========================================================================
                SelectFixtureMission(p, 1);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                RouteProp v07Prop = p.RouteEncounter.Props.FirstOrDefault(pr => pr != null && (pr.Kind & RouteFeature.CarBlast) != 0 && pr.gameObject.activeInHierarchy && !pr.Consumed);
                Require(v07Prop != null && v07Prop.HitCollider != null, "GraphicsRound20Evidence V07: CarBlast prop missing in Stage 1 Beat 1.");
                Vector3 blastCenter = v07Prop.HitCollider.bounds.center;
                Vector3 v07CamPos = blastCenter + new Vector3(2.6f, 1.45f, 3.1f);
                AimCameraWorld(v07CamPos, blastCenter + Vector3.up * 0.35f);

                object fxObj = effectsField.GetValue(p);
                Require(fxObj != null, "GraphicsRound20Evidence V07: _effects is null.");
                var debrisArr = fxDebrisField.GetValue(fxObj) as Array;
                var sparksArr = fxSparksField.GetValue(fxObj) as Array;
                var puffsArr = fxPuffsField.GetValue(fxObj) as Array;
                Require(debrisArr != null && debrisArr.Length > 0 && sparksArr != null && sparksArr.Length > 0 && puffsArr != null && puffsArr.Length > 0,
                    "GraphicsRound20Evidence V07: _debris/_sparks/_puffs arrays missing or empty.");

                const BindingFlags PoolMemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var debrisElemType = debrisArr.GetValue(0).GetType();
                var puffElemType = puffsArr.GetValue(0).GetType();
                var dcTransformF = debrisElemType.GetField("Transform", PoolMemberFlags);
                var dcLeftF = debrisElemType.GetField("Left", PoolMemberFlags);
                var dcDurationF = debrisElemType.GetField("Duration", PoolMemberFlags);
                var puffTransformF = puffElemType.GetField("Transform", PoolMemberFlags);
                var puffLeftF = puffElemType.GetField("Left", PoolMemberFlags);
                var puffDurationF = puffElemType.GetField("Duration", PoolMemberFlags);
                var puffDelayF = puffElemType.GetField("Delay", PoolMemberFlags);
                Require(dcTransformF != null && dcLeftF != null && dcDurationF != null &&
                    puffTransformF != null && puffLeftF != null && puffDurationF != null && puffDelayF != null,
                    "GraphicsRound20Evidence V07: Transform/Left/Duration/Delay fields missing on pool element types.");

                int debrisCur0 = (int)fxDebrisCursorField.GetValue(fxObj);
                int sparkCur0 = (int)fxSparkCursorField.GetValue(fxObj);
                int puffCur0 = (int)fxPuffCursorField.GetValue(fxObj);

                InvokePlayer(p, "ExplodeRouteProp", blastCenter, 4.5f, 10, false);

                int debrisCur1 = (int)fxDebrisCursorField.GetValue(fxObj);
                int sparkCur1 = (int)fxSparkCursorField.GetValue(fxObj);
                int puffCur1 = (int)fxPuffCursorField.GetValue(fxObj);

                // Record exact pool slots allocated by THIS explosion and track whether any later event (e.g. enemy fire) overwrites a slot.
                var trackedSlots = new List<(string pool, object item, FieldInfo tfF, FieldInfo leftF, FieldInfo durF, FieldInfo delayF, float initDuration, float initDelay)>();
                void CollectBlastSlots(string poolName, Array arr, int c0, int c1, FieldInfo tfF, FieldInfo leftF, FieldInfo durF, FieldInfo delayF)
                {
                    int allocated = Mathf.Min(arr.Length, Mathf.Max(0, c1 - c0));
                    for (int k = 0; k < allocated; k++)
                    {
                        int idx = (c0 + k) % arr.Length;
                        object item = arr.GetValue(idx);
                        Require(item != null, $"GraphicsRound20Evidence V07: null entry in {poolName}[{idx}].");
                        float dur = (float)durF.GetValue(item);
                        float delay = delayF != null ? (float)delayF.GetValue(item) : 0f;
                        trackedSlots.Add((poolName, item, tfF, leftF, durF, delayF, dur, delay));
                    }
                }
                CollectBlastSlots("_debris", debrisArr, debrisCur0, debrisCur1, dcTransformF, dcLeftF, dcDurationF, null);
                CollectBlastSlots("_sparks", sparksArr, sparkCur0, sparkCur1, dcTransformF, dcLeftF, dcDurationF, null);
                CollectBlastSlots("_puffs", puffsArr, puffCur0, puffCur1, puffTransformF, puffLeftF, puffDurationF, puffDelayF);

                Require(trackedSlots.Count > 0,
                    $"GraphicsRound20Evidence V07: ExplodeRouteProp allocated no pool slots (debris {debrisCur0}->{debrisCur1}, sparks {sparkCur0}->{sparkCur1}, puffs {puffCur0}->{puffCur1}).");

                float maxBlastLifetime = 0f;
                var prevLeft = new float[trackedSlots.Count];
                var reusedByLaterEvent = new bool[trackedSlots.Count];
                for (int i = 0; i < trackedSlots.Count; i++)
                {
                    var s = trackedSlots[i];
                    prevLeft[i] = (float)s.leftF.GetValue(s.item);
                    float totalLife = s.initDuration + Mathf.Max(0f, s.initDelay);
                    if (totalLife > maxBlastLifetime) maxBlastLifetime = totalLife;
                }
                Require(maxBlastLifetime >= 2.4f,
                    $"GraphicsRound20Evidence V07: unexpected short blast max(Duration+Delay)={maxBlastLifetime:F2}s.");

                void UpdateBlastSlotReuseTracking()
                {
                    for (int i = 0; i < trackedSlots.Count; i++)
                    {
                        if (reusedByLaterEvent[i]) continue;
                        var s = trackedSlots[i];
                        float curLeft = (float)s.leftF.GetValue(s.item);
                        float curDur = (float)s.durF.GetValue(s.item);
                        if (curLeft > prevLeft[i] + 0.01f || Mathf.Abs(curDur - s.initDuration) > 0.001f)
                            reusedByLaterEvent[i] = true;
                        else
                            prevLeft[i] = curLeft;
                    }
                }

                string MeasureBlastSlots(string stageTag, out int activeUnreused, out int reusedCount)
                {
                    UpdateBlastSlotReuseTracking();
                    int activeDebris = 0, activeSparks = 0, activePuffs = 0;
                    reusedCount = 0;
                    float maxScale = 0f, minCamDist = float.MaxValue;
                    var mats = new HashSet<string>();
                    for (int i = 0; i < trackedSlots.Count; i++)
                    {
                        if (reusedByLaterEvent[i]) { reusedCount++; continue; }
                        var s = trackedSlots[i];
                        float left = (float)s.leftF.GetValue(s.item);
                        Transform tf = (Transform)s.tfF.GetValue(s.item);
                        bool alive = left > 0f || (tf != null && tf.gameObject.activeInHierarchy);
                        if (alive)
                        {
                            if (s.pool == "_debris") activeDebris++;
                            else if (s.pool == "_sparks") activeSparks++;
                            else activePuffs++;
                            if (tf != null && tf.gameObject.activeInHierarchy)
                            {
                                float sc = Mathf.Max(tf.localScale.x, Mathf.Max(tf.localScale.y, tf.localScale.z));
                                if (sc > maxScale) maxScale = sc;
                                float d = Vector3.Distance(camera.transform.position, tf.position);
                                if (d < minCamDist) minCamDist = d;
                                var mr = tf.GetComponent<Renderer>();
                                if (mr != null && mr.sharedMaterial != null) mats.Add(mr.sharedMaterial.name);
                            }
                        }
                    }
                    activeUnreused = activeDebris + activeSparks + activePuffs;
                    string distStr = minCamDist < float.MaxValue ? $"{minCamDist:F2}m" : "n/a";
                    return $"{stageTag}: debris={activeDebris}, sparks={activeSparks}, puffs={activePuffs}, reused={reusedCount}, maxScale={maxScale:F3}, minCamDist={distStr}, mats=[{string.Join(",", mats)}]";
                }

                float v07SimElapsed = 0f;
                float v07WallDeadline = Time.realtimeSinceStartup + 12f;
                while (v07SimElapsed < 0.06f && Time.realtimeSinceStartup < v07WallDeadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    v07SimElapsed += Time.deltaTime;
                    UpdateBlastSlotReuseTracking();
                }
                AimCameraWorld(v07CamPos, blastCenter + Vector3.up * 0.35f);
                string v07Diag1 = MeasureBlastSlots("start", out int v07Count1, out _);
                Require(v07Count1 > 0, $"GraphicsRound20Evidence V07: no active blast debris/sparks/puffs at start frame ({v07Diag1}).");
                Capture(camera, "r20-v07-blast-start");

                while (v07SimElapsed < 0.35f && Time.realtimeSinceStartup < v07WallDeadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    v07SimElapsed += Time.deltaTime;
                    UpdateBlastSlotReuseTracking();
                }
                AimCameraWorld(v07CamPos, blastCenter + Vector3.up * 0.35f);
                string v07Diag2 = MeasureBlastSlots("mid", out int v07Count2, out _);
                Require(v07Count2 > 0, $"GraphicsRound20Evidence V07: no active blast debris/sparks/puffs at mid frame ({v07Diag2}).");
                Capture(camera, "r20-v07-blast-mid");

                // Wait until real max(Duration + Delay) + margin has elapsed in simulation time, checking slot reuse each frame.
                float clearTargetSimTime = maxBlastLifetime + 0.35f;
                Time.timeScale = 2f;
                float v07ClearDeadline = Time.realtimeSinceStartup + 10f;
                while (v07SimElapsed < clearTargetSimTime && Time.realtimeSinceStartup < v07ClearDeadline)
                {
                    KeepPlayerAlive();
                    yield return null;
                    v07SimElapsed += Time.deltaTime;
                    UpdateBlastSlotReuseTracking();
                }
                Time.timeScale = 1f;
                Require(v07SimElapsed >= clearTargetSimTime,
                    $"GraphicsRound20Evidence V07: clear wait timed out at simElapsed={v07SimElapsed:F2}s < target={clearTargetSimTime:F2}s.");
                AimCameraWorld(v07CamPos, blastCenter + Vector3.up * 0.35f);
                string v07Diag3 = MeasureBlastSlots("clear", out int v07Count3, out int v07Reused3);
                Require(v07Count3 == 0,
                    $"GraphicsRound20Evidence V07: {v07Count3} un-reused blast slot(s) still active after simElapsed={v07SimElapsed:F2}s (maxLife={maxBlastLifetime:F2}s): {v07Diag3}.");
                Capture(camera, "r20-v07-blast-clear");
                Note($"Round20 V07 Real Explosion Debris (tracked={trackedSlots.Count}, maxLife={maxBlastLifetime:F2}s, simClear={v07SimElapsed:F2}s, reusedByLater={v07Reused3}, shells excluded): {v07Diag1} | {v07Diag2} | {v07Diag3}.");

                // =========================================================================
                // 11. V09 Real Grenadier Station (Stage 0 Beat 1) + Real LaunchEnemyProjectile (NO SpawnProjectile fallback)
                // =========================================================================
                SelectFixtureMission(p, 0);
                foreach (var step in DisplayStation(p, 1)) yield return step;
                RestoreHeadPov();
                yield return null;

                var grenadierState = p.Sim.Enemies.FirstOrDefault(e => e != null && !e.Dead && e.Wave == 1 && e.Role == EnemyRole.Grenadier);
                Require(grenadierState != null, "GraphicsRound20Evidence V09: real EnemyRole.Grenadier not found in Stage 0 Beat 1 roster.");
                // Wait bounded for real Grenadier spawn & standing line-of-sight (without modifying roster or bypassing bore check).
                Time.timeScale = 2f;
                float gSpawnDeadline = Time.realtimeSinceStartup + 10f;
                EnemyController grenadierActor = null;
                while (Time.realtimeSinceStartup < gSpawnDeadline && !grenadierState.Dead)
                {
                    KeepPlayerAlive();
                    if (grenadierState.Active && grenadierState.IsPresent)
                    {
                        var curMap = (Dictionary<string, EnemyController>)enemiesField.GetValue(p);
                        if (curMap != null) curMap.TryGetValue(grenadierState.Id, out grenadierActor);
                        if (grenadierActor != null && grenadierActor.MuzzlePoint != null && !grenadierState.Crouched) break;
                    }
                    yield return null;
                }
                Time.timeScale = 1f;
                if (grenadierActor == null) grenadierActor = EnsureEnemyActor(grenadierState, "Stage0 Beat1 Grenadier");
                grenadierState.Crouched = false;
                StepEnemyPose(grenadierActor, 0.12f);
                Require(grenadierState.IsPresent && grenadierActor.MuzzlePoint != null,
                    $"GraphicsRound20Evidence V09: Grenadier not present or missing MuzzlePoint (present={grenadierState.IsPresent}, active={grenadierState.Active}, hasMuzzle={grenadierActor.MuzzlePoint != null}).");

                InvokePlayer(p, "LaunchEnemyProjectile", new SimEvent { Kind = "enemy-grenade", EnemyId = grenadierState.Id, Damage = 18 });
                var warningsArr = fxWarningsField.GetValue(fxObj) as LineRenderer[];
                Require(warningsArr != null, "GraphicsRound20Evidence V09: _warnings array is null.");
                yield return null;

                int activeWarnLines = 0;
                int totalWarnVerts = 0;
                float minWarnEyeDist = float.MaxValue;
                float warnStartWidth = 0f, warnEndWidth = 0f;
                float minWarnEyeSegDist = float.MaxValue;
                foreach (var lr in warningsArr)
                {
                    if (lr == null || !lr.gameObject.activeInHierarchy || lr.positionCount <= 1) continue;
                    activeWarnLines++;
                    totalWarnVerts += lr.positionCount;
                    warnStartWidth = lr.startWidth;
                    warnEndWidth = lr.endWidth;
                    Vector3 camPos = camera.transform.position;
                    for (int k = 0; k < lr.positionCount; k++)
                    {
                        Vector3 pk = lr.GetPosition(k);
                        float d = Vector3.Distance(camPos, pk);
                        if (d < minWarnEyeDist) minWarnEyeDist = d;
                        if (k > 0)
                        {
                            Vector3 prev = lr.GetPosition(k - 1);
                            Vector3 ab = pk - prev;
                            float abSq = ab.sqrMagnitude;
                            float proj = abSq > 1e-10f ? Mathf.Clamp01(Vector3.Dot(camPos - prev, ab) / abSq) : 0f;
                            float segDist = Vector3.Distance(camPos, prev + ab * proj);
                            if (segDist < minWarnEyeSegDist) minWarnEyeSegDist = segDist;
                        }
                    }
                }
                Require(activeWarnLines > 0,
                    $"GraphicsRound20Evidence V09: real LaunchEnemyProjectile from Grenadier '{grenadierState.Id}' produced no active _warnings line (pos={grenadierState.Pos}, muzzle={grenadierActor.MuzzlePoint.position}, crouched={grenadierState.Crouched}).");
                Require(minWarnEyeSegDist >= 1.35f - 0.02f,
                    $"GraphicsRound20Evidence V09: active _warnings segment intruded into near-eye safety sphere (minEyeSegDist={minWarnEyeSegDist:F3}m < 1.33m, minEyeVertDist={minWarnEyeDist:F3}m).");
                Capture(camera, "r20-v09-grenade-warning-near-eye");
                Note($"Round20 V09 Real Grenadier Warning (Stage0 Beat1, LaunchEnemyProjectile, warning kept active): id={grenadierState.Id}, activeLines={activeWarnLines}, verts={totalWarnVerts}, minEyeDist={minWarnEyeDist:F3}m, minEyeSegDist={minWarnEyeSegDist:F3}m, nearClip={camera.nearClipPlane:F3}m, width={warnStartWidth:F4}..{warnEndWidth:F4}.");

                Note("PASS Round20 图形与视觉候选统一证据完成（11 项 / 43 新图：刀光3、地面/高台蹲起6、人质单发失败2、高台自然重定位与后墙3、98K瞄镜4、4类载具前后8、装甲车/坦克死亡2、W01全可用武器8、摩托3、V07爆炸3、V09真实Grenadier预警1）。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                camera.transform.localPosition = savedCamLocalPos;
                camera.transform.localRotation = savedCamLocalRot;
                camera.fieldOfView = savedFov;
                camera.aspect = savedAspect;
                if (p.RightController != null)
                {
                    p.RightController.localPosition = savedRightLocalPos;
                    p.RightController.localRotation = savedRightLocalRot;
                }
                if (p.Sim != null) p.Sim.LegacyCameraEnabled = savedLegacyCamera;
                CloseAdsByGrip();
                for (int i = 0; i < drivers.Length; i++) if (drivers[i] != null) drivers[i].enabled = savedDriverEnabled[i];
            }
        }

        private static IEnumerable GraphicsRound21GameplayHudEvidence(VRPlayerController p, ShanghaiVRHud hud, Camera camera)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var playerField = typeof(ShanghaiVRHud).GetField("_player", flags);
            var statusHudField = typeof(ShanghaiVRHud).GetField("_statusHud", flags);
            var feedbackField = typeof(ShanghaiVRHud).GetField("_feedback", flags);
            var objectiveField = typeof(ShanghaiVRHud).GetField("_objectiveText", flags);
            var toastField = typeof(ShanghaiVRHud).GetField("_toast", flags);
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            var observeMethod = typeof(ShanghaiVRHud).GetMethod("ObserveFeedback", flags);
            Require(hud != null && playerField != null && statusHudField != null && feedbackField != null &&
                objectiveField != null && toastField != null && appFocusedField != null && appPausedField != null &&
                onFocus != null && onPause != null && observeMethod != null,
                "Round 21 Graphics HUD reflection hooks are missing.");
            Require(ReferenceEquals(playerField.GetValue(hud), p),
                "Round 21 Graphics HUD must be bound to the active VRPlayerController instance.");

            var statusHud = statusHudField.GetValue(hud) as Canvas;
            var feedback = feedbackField.GetValue(hud) as Canvas;
            var objectiveTxt = objectiveField.GetValue(hud) as Text;
            var toast = toastField.GetValue(hud) as Text;
            Require(statusHud != null && feedback != null && objectiveTxt != null && toast != null,
                "Round 21 Graphics HUD UI references are missing.");

            float savedTimeScale = Time.timeScale;
            Vector3 savedCamLocalPos = camera.transform.localPosition;
            Quaternion savedCamLocalRot = camera.transform.localRotation;
            float savedFov = camera.fieldOfView;
            float savedAspect = camera.aspect;
            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            try
            {
                Time.timeScale = 1f;
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });

                SelectFixtureMission(p, 0);
                foreach (var tick in DisplayStation(p, 1)) yield return tick;
                Require(p.RouteEncounter.RouteIndex == p.Sim.RouteIndex && !p.RouteEncounter.Transitioning,
                    $"Round21 Graphics RouteEncounter did not sync to Beat 1 (sim={p.Sim.RouteIndex}, enc={p.RouteEncounter.RouteIndex}, trans={p.RouteEncounter.Transitioning}).");
                Require(p.Sim.RouteIndex == 1 && !p.Sim.SupplyCollected,
                    $"Round21 Graphics setup must reach Stage 0 Beat 1 with supply uncollected (route={p.Sim.RouteIndex}, supply={p.Sim.SupplyCollected}).");
                camera.transform.localPosition = new Vector3(0f, 1.62f, 0f);
                camera.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                camera.fieldOfView = 60f;
                camera.aspect = 16f / 9f;
                CheckActiveStage(p);

                // 1. N02: Stage 0 Beat 1 supply + segment/squad progress coexistence (wait real unscaled frames past 0.1s HUD refresh).
                float waitUntil = Time.unscaledTime + 0.16f;
                while (Time.unscaledTime < waitUntil) yield return null;
                string objSupply = objectiveTxt.text ?? string.Empty;
                Require(statusHud.enabled && objSupply.Contains("本段") && objSupply.Contains("/14") && objSupply.Contains("增援") && objSupply.Contains("可取补给"),
                    $"Round21 Graphics N02 HUD mismatch (enabled={statusHud.enabled}, obj='{objSupply}').");
                Capture(camera, "r21-hud-s0b1-supply-progress");

                // 2. N01: Supply collected + Squad 1 arrival notice.
                p.Sim.CollectSupply();
                for (int i = 0; i < p.Sim.Enemies.Count; i++)
                {
                    var e = p.Sim.Enemies[i];
                    if (e.Wave == 1 && e.Squad == 0) { e.Dead = true; e.Active = false; e.Hp = 0; e.Moving = false; e.Warning = 0f; }
                }
                p.Sim.Step(0.05f);
                Require(p.Sim.SquadIndex == 1, $"Round21 Graphics N01 must advance to Squad 1 (got {p.Sim.SquadIndex}).");
                observeMethod.Invoke(hud, null);
                waitUntil = Time.unscaledTime + 0.16f;
                while (Time.unscaledTime < waitUntil) yield return null;
                string objAfterSupply = objectiveTxt.text ?? string.Empty;
                Require(objAfterSupply.Contains("守住本段") && objAfterSupply.Contains("/14") && !objAfterSupply.Contains("可取补给") &&
                    feedback.gameObject.activeInHierarchy && feedback.enabled &&
                    (toast.text ?? string.Empty).Contains($"第 2/{p.Sim.SquadCount} 批增援到达"),
                    $"Round21 Graphics N01 HUD mismatch (obj='{objAfterSupply}', active={feedback.gameObject.activeInHierarchy}, fb={feedback.enabled}, toast='{toast.text}').");
                Capture(camera, "r21-hud-squad-arrival");

                // 3. Tactical interrupt notice on priority threat kill.
                var eInt = p.Sim.Enemies.Find(e => e.Wave == 1 && !e.Removed);
                Require(eInt != null, "Round21 Graphics interrupt check requires a remaining Beat 1 enemy.");
                eInt.Active = true; eInt.Role = EnemyRole.Grenadier; eInt.Hp = 2; eInt.Warning = 0.65f;
                p.Sim.Equip(EquipmentType.Pistol);
                for (int s = 0; s < 20 && p.Sim.Cooldown > 0f; s++) p.Sim.Step(0.05f);
                Require(p.Sim.TryShoot(eInt.Id, true, out _, out bool killedInt, out _) && killedInt,
                    "Round21 Graphics tactical interrupt shot must kill warning grenadier.");
                observeMethod.Invoke(hud, null);
                yield return null;
                Require(feedback.enabled && (toast.text ?? string.Empty).Contains("精准打断 +50分"),
                    $"Round21 Graphics tactical interrupt toast mismatch (fb={feedback.enabled}, toast='{toast.text}').");
                Capture(camera, "r21-hud-tactical-interrupt");

                Note("PASS Round21 图形HUD增量证据完成（3 新图：r21-hud-s0b1-supply-progress、r21-hud-squad-arrival、r21-hud-tactical-interrupt；完整保留既有226图）。");
            }
            finally
            {
                Time.timeScale = savedTimeScale;
                camera.transform.localPosition = savedCamLocalPos;
                camera.transform.localRotation = savedCamLocalRot;
                camera.fieldOfView = savedFov;
                camera.aspect = savedAspect;
                onFocus.Invoke(hud, new object[] { savedFocused });
                onPause.Invoke(hud, new object[] { savedPaused });
            }
        }

        private static IEnumerable GraphicsRound22Evidence(VRPlayerController p, ShanghaiVRHud hud, Camera camera)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var appFocusedField = typeof(ShanghaiVRHud).GetField("_appFocused", flags);
            var appPausedField = typeof(ShanghaiVRHud).GetField("_appPaused", flags);
            var onFocus = typeof(ShanghaiVRHud).GetMethod("OnApplicationFocus", flags);
            var onPause = typeof(ShanghaiVRHud).GetMethod("OnApplicationPause", flags);
            var observeMethod = typeof(ShanghaiVRHud).GetMethod("ObserveFeedback", flags);
            var toastField = typeof(ShanghaiVRHud).GetField("_toast", flags);
            var toast = toastField?.GetValue(hud) as Text;
            bool savedFocused = (bool)appFocusedField.GetValue(hud);
            bool savedPaused = (bool)appPausedField.GetValue(hud);
            Vector3 savedCamLocalPos = camera.transform.localPosition;
            Quaternion savedCamLocalRot = camera.transform.localRotation;
            float savedFov = camera.fieldOfView;
            float savedAspect = camera.aspect;
            try
            {
                onFocus.Invoke(hud, new object[] { true });
                onPause.Invoke(hud, new object[] { false });
                camera.transform.localPosition = new Vector3(0f, 1.62f, 0f);
                camera.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                camera.fieldOfView = 60f;
                camera.aspect = 16f / 9f;

                // 1 & 2. Officer rally cue active -> broken reverse confirmation.
                SelectFixtureMission(p, 0);
                while (p.RouteEncounter.Transitioning) yield return null;
                for (int i = 0; i < p.Sim.Enemies.Count; i++)
                {
                    var e = p.Sim.Enemies[i];
                    if (e.Wave == 0) { e.Dead = true; e.Active = false; e.Hp = 0; e.Moving = false; e.Warning = 0f; }
                }
                for (int f = 0; f < 240 && (p.Sim.RouteIndex < 1 || p.RouteEncounter.RouteIndex != p.Sim.RouteIndex || p.RouteEncounter.Transitioning); f++)
                {
                    if (p.Sim.RouteIndex < 1) p.Sim.Step(0.05f);
                    yield return null;
                }
                var officer = p.Sim.Enemies.Find(e => e.Wave == 1 && !e.Removed && e.Role == EnemyRole.Officer)
                    ?? p.Sim.Enemies.Find(e => e.Wave == 1 && !e.Removed);
                Require(officer != null, "Round22 Graphics requires a Beat 1 officer enemy.");
                officer.Active = true; officer.Role = EnemyRole.Officer; officer.Suppression = 0f; officer.Warning = 0f;
                p.Sim.Step(0.05f);
                observeMethod.Invoke(hud, null);
                yield return null; yield return null;
                Require(p.Sim.OfficerRallying && (toast.text ?? string.Empty).Contains("敌军官指挥中"),
                    $"Round22 Graphics officer cue toast mismatch (got '{toast.text}').");
                Capture(camera, "r22-hud-officer-cue");

                officer.Suppression = 0.9f;
                p.Sim.Step(0.05f);
                observeMethod.Invoke(hud, null);
                yield return null; yield return null;
                Require(!p.Sim.OfficerRallying && (toast.text ?? string.Empty).Contains("敌军官指挥已瓦解"),
                    $"Round22 Graphics officer broken toast mismatch (got '{toast.text}').");
                Capture(camera, "r22-hud-officer-broken");

                // 3. Controls menu tactical legend.
                p.QuitGame();
                p.OpenMenuPage(MenuPage.Controls);
                foreach (var step in WaitMenuSettled(hud, GamePhase.Ready)) yield return step;
                camera.transform.localRotation = Quaternion.identity;
                Capture(camera, "r22-menu-controls-tactical");

                // 4. Transition settlement panel with 2-line tactical counters & replay badges.
                SelectFixtureMission(p, 0);
                while (p.RouteEncounter.Transitioning) yield return null;
                foreach (var e in p.Sim.Enemies) { e.Dead = true; e.Active = false; e.Hp = 0; }
                p.Sim.Step(0.05f);
                for (int f = 0; f < 240 && p.Sim.Phase != GamePhase.Transition; f++)
                {
                    p.Sim.Step(0.05f);
                    yield return null;
                }
                foreach (var step in WaitMenuSettled(hud, GamePhase.Transition)) yield return step;
                Capture(camera, "r22-settlement-badges");

                Note("PASS Round22 图形增量证据完成（4 新图：r22-hud-officer-cue、r22-hud-officer-broken、r22-menu-controls-tactical、r22-settlement-badges；合计233张）。");
            }
            finally
            {
                camera.transform.localPosition = savedCamLocalPos;
                camera.transform.localRotation = savedCamLocalRot;
                camera.fieldOfView = savedFov;
                camera.aspect = savedAspect;
                onFocus.Invoke(hud, new object[] { savedFocused });
                onPause.Invoke(hud, new object[] { savedPaused });
            }
        }

    }
}
#endif
