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
    [InitializeOnLoad]
    public static partial class ShanghaiVRReleaseChecks
    {
        private const string ScenePath = "Assets/ShanghaiVR/Scenes/ShanghaiMain.unity";
        private static string ResultsRoot => Environment.GetEnvironmentVariable("SHANGHAI_VR_CHECKS_OUTPUT") ?? "/tmp/shanghai-vr-v143";
        private static string Evidence => Path.Combine(ResultsRoot, "evidence");
        private static string Report => Path.Combine(ResultsRoot, "release-checks-result.md");
        private const string Key = "ShanghaiVR.ReleaseChecks.";
        private static IEnumerator routine;
        private static int lastFrame = -1;
        private static string runtimeError;
        private static bool finished;

        [Serializable]
        private sealed class PreferenceState
        {
            public bool CampaignExists, BackupExists, WonExists, BackupWonExists, ScaleExists, VisibleExists;
            public string Campaign, Backup;
            public int Won, BackupWon, Visible;
            public float Scale;
        }

        private static void CapturePlayerPrefs()
        {
            string campaign = "ShanghaiVR.Campaign.v" + GameSimulation.CheckpointVersion;
            var state = new PreferenceState
            {
                CampaignExists = PlayerPrefs.HasKey(campaign), Campaign = PlayerPrefs.GetString(campaign, ""),
                BackupExists = PlayerPrefs.HasKey(campaign + ".backup"), Backup = PlayerPrefs.GetString(campaign + ".backup", ""),
                WonExists = PlayerPrefs.HasKey(campaign + ".won"), Won = PlayerPrefs.GetInt(campaign + ".won", 0),
                BackupWonExists = PlayerPrefs.HasKey(campaign + ".backup.won"),
                BackupWon = PlayerPrefs.GetInt(campaign + ".backup.won", 0),
                ScaleExists = PlayerPrefs.HasKey("ShanghaiVR.ReticleScale"),
                Scale = PlayerPrefs.GetFloat("ShanghaiVR.ReticleScale", 1f),
                VisibleExists = PlayerPrefs.HasKey("ShanghaiVR.ReticleVisible"),
                Visible = PlayerPrefs.GetInt("ShanghaiVR.ReticleVisible", 1),
            };
            SessionState.SetString(Key + "PlayerPrefs", JsonUtility.ToJson(state));
        }

        private static void RestorePlayerPrefs()
        {
            string json = SessionState.GetString(Key + "PlayerPrefs", "");
            if (string.IsNullOrEmpty(json)) return;
            var state = JsonUtility.FromJson<PreferenceState>(json);
            string campaign = "ShanghaiVR.Campaign.v" + GameSimulation.CheckpointVersion;
            RestoreString(campaign, state.CampaignExists, state.Campaign);
            RestoreString(campaign + ".backup", state.BackupExists, state.Backup);
            RestoreInt(campaign + ".won", state.WonExists, state.Won);
            RestoreInt(campaign + ".backup.won", state.BackupWonExists, state.BackupWon);
            RestoreFloat("ShanghaiVR.ReticleScale", state.ScaleExists, state.Scale);
            RestoreInt("ShanghaiVR.ReticleVisible", state.VisibleExists, state.Visible);
            PlayerPrefs.Save();
            Require(PlayerPrefs.GetString(campaign, "") == state.Campaign &&
                PlayerPrefs.GetString(campaign + ".backup", "") == state.Backup &&
                PlayerPrefs.GetInt(campaign + ".won", 0) == state.Won &&
                PlayerPrefs.GetInt(campaign + ".backup.won", 0) == state.BackupWon &&
                Mathf.Approximately(PlayerPrefs.GetFloat("ShanghaiVR.ReticleScale", 1f), state.Scale) &&
                PlayerPrefs.GetInt("ShanghaiVR.ReticleVisible", 1) == state.Visible &&
                PlayerPrefs.HasKey(campaign) == state.CampaignExists &&
                PlayerPrefs.HasKey(campaign + ".backup") == state.BackupExists &&
                PlayerPrefs.HasKey(campaign + ".won") == state.WonExists &&
                PlayerPrefs.HasKey(campaign + ".backup.won") == state.BackupWonExists &&
                PlayerPrefs.HasKey("ShanghaiVR.ReticleScale") == state.ScaleExists &&
                PlayerPrefs.HasKey("ShanghaiVR.ReticleVisible") == state.VisibleExists,
                "Release checks did not restore the pre-existing Editor PlayerPrefs.");
            SessionState.EraseString(Key + "PlayerPrefs");
        }

        private static void RestoreString(string key, bool exists, string value)
        { if (exists) PlayerPrefs.SetString(key, value); else PlayerPrefs.DeleteKey(key); }
        private static void RestoreInt(string key, bool exists, int value)
        { if (exists) PlayerPrefs.SetInt(key, value); else PlayerPrefs.DeleteKey(key); }
        private static void RestoreFloat(string key, bool exists, float value)
        { if (exists) PlayerPrefs.SetFloat(key, value); else PlayerPrefs.DeleteKey(key); }

        static ShanghaiVRReleaseChecks()
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += ObserveLog;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Key + "CompletionPending", false))
                    FinishCompletion();
            };
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && SessionState.GetBool(Key + "CompletionPending", false))
                    FinishCompletion();
            };
        }
        // Run these with -batchmode -executeMethod, WITHOUT -quit; SessionState survives PlayMode domain reload.
        public static void ExportEditorPreferenceSnapshot()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode && ShanghaiVRPreferences.Prefix == "",
                "Snapshot must run outside PlayMode and outside any QA namespace.");
            string output = Environment.GetEnvironmentVariable("SHANGHAI_VR_PREFS_SNAPSHOT");
            Require(!string.IsNullOrEmpty(output), "Set SHANGHAI_VR_PREFS_SNAPSHOT to a private local file.");
            CapturePlayerPrefs();
            File.WriteAllText(output, SessionState.GetString(Key + "PlayerPrefs", ""));
            SessionState.EraseString(Key + "PlayerPrefs");
            Debug.Log("PICO_EDITOR_PREFS_SNAPSHOT_EXPORTED");
        }

        public static void RunPlayModeChecks() => Begin("Runtime");
        public static void RunGraphicsChecks() => Begin("Graphics");
        public static void RunCampaignChecks() => Begin("Campaign");
        public static void RunRuntimeFailureChecks() => Begin("Runtime", "failure");
        public static void RunCampaignFailureChecks() => Begin("Campaign", "failure");
        public static void RunGraphicsFailureChecks() => Begin("Graphics", "failure");
        public static void RunRuntimeTimeoutChecks() => Begin("Runtime", "timeout");
        public static void RunCampaignTimeoutChecks() => Begin("Campaign", "timeout");
        public static void RunGraphicsTimeoutChecks() => Begin("Graphics", "timeout");
        private static void Begin(string mode, string fault = "")
        {
            try
            {
                Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Start checks from EditMode.");
                Require(!Environment.GetCommandLineArgs().Contains("-quit"), "Remove -quit: the asynchronous checks exit themselves.");
                if (mode == "Graphics") Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Graphics checks require a GPU; remove -nographics.");
                Require(ShanghaiVRPreferences.Prefix == "", "Another preference-isolated check is still active.");
                CapturePlayerPrefs();
                string baseline = Environment.GetEnvironmentVariable("SHANGHAI_VR_EXPECT_PREFS_SNAPSHOT");
                if (!string.IsNullOrEmpty(baseline))
                {
                    Require(File.ReadAllText(baseline) == SessionState.GetString(Key + "PlayerPrefs", ""),
                        "A previous Editor process changed persisted production preference values or key existence.");
                    Debug.Log("PICO_EDITOR_PREFS_MATCHED_BASELINE");
                }
                ValidateScene();
                SessionState.SetString(ShanghaiVRPreferences.NamespaceSessionKey,
                    "ShanghaiVR.QA." + Guid.NewGuid().ToString("N") + ".");
                SessionState.SetString(Key + "Fault", fault);
                routine = null; lastFrame = -1; runtimeError = null; finished = false;
                SessionState.SetString(Key + "Mode", mode);
                SessionState.SetString(Key + "Deadline", DateTime.UtcNow.AddSeconds(mode == "Runtime" ? 360 : 900).Ticks.ToString());
                Note("RUNNING " + mode + "：Unity 桌面验证，不代表 PICO 真机验收；无需连接头显。");
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e) { Complete(mode, e); }
        }

        private static void ObserveLog(string text, string stack, LogType type)
        {
            if (!finished && SessionState.GetString(Key + "Mode", "") != "" &&
                (type == LogType.Error || type == LogType.Exception || type == LogType.Assert))
                runtimeError = text + "\n" + stack;
        }

        private static void Tick()
        {
            string mode = SessionState.GetString(Key + "Mode", "");
            if (mode == "" || finished) return;
            try
            {
                Require(DateTime.UtcNow.Ticks < long.Parse(SessionState.GetString(Key + "Deadline", "0")), "Release check timeout; frame=" + Time.frameCount);
                Require(runtimeError == null, "Unity runtime error: " + runtimeError);
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if (!EditorApplication.isPlaying) { Require(routine == null, "PlayMode stopped before completion."); return; }
                EditorApplication.QueuePlayerLoopUpdate();
                if (Time.frameCount == lastFrame || Time.frameCount < 3) return;
                lastFrame = Time.frameCount;
                string fault = SessionState.GetString(Key + "Fault", "");
                if (fault != "")
                {
                    var player = Object.FindObjectOfType<VRPlayerController>();
                    Require(player && player.Sim != null, "Fault fixture did not initialize the player.");
                    player.StartNewCampaign();
                    Require(player.Sim.Phase == GamePhase.Playing, "Fault must occur with an entered mission.");
                    if (fault == "timeout")
                    {
                        SessionState.SetString(Key + "Deadline", "0");
                        SessionState.EraseString(Key + "Fault");
                        return;
                    }
                    throw new InvalidOperationException("Injected release check failure in Playing.");
                }
                if (routine == null) routine = mode == "Graphics" ? GraphicsChecks() :
                    mode == "Campaign" ? CampaignChecks() : PlayChecks();
                if (!routine.MoveNext()) { Require(runtimeError == null, "Unity runtime error: " + runtimeError); Complete(mode, null); }
            }
            catch (Exception e) { Complete(mode, e); }
        }

        private static void Complete(string mode, Exception error)
        {
            if (SessionState.GetBool(Key + "CompletionPending", false)) return;
            finished = true;
            SessionState.SetString(Key + "ResultMode", mode);
            SessionState.SetString(Key + "ResultError", error?.ToString() ?? "");
            SessionState.SetBool(Key + "CompletionPending", true);
            SessionState.EraseString(Key + "Mode"); SessionState.EraseString(Key + "Deadline");
            SessionState.EraseString(Key + "Fault");
            // Keep the QA namespace alive through OnDisable/OnApplicationQuit and domain reload.
            // Success must only be published AFTER every PlayMode callback has finished.
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            else FinishCompletion();
        }

        private static void FinishCompletion()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !SessionState.GetBool(Key + "CompletionPending", false)) return;
            string mode = SessionState.GetString(Key + "ResultMode", "");
            string error = SessionState.GetString(Key + "ResultError", "");
            try
            {
                RestorePlayerPrefs();
                string prefix = ShanghaiVRPreferences.Prefix;
                if (prefix != "")
                    foreach (string suffix in new[] { "ShanghaiVR.Campaign.v" + GameSimulation.CheckpointVersion,
                        "ShanghaiVR.Campaign.v" + GameSimulation.CheckpointVersion + ".backup",
                        "ShanghaiVR.Campaign.v" + GameSimulation.CheckpointVersion + ".won",
                        "ShanghaiVR.Campaign.v" + GameSimulation.CheckpointVersion + ".backup.won",
                        "ShanghaiVR.ReticleScale", "ShanghaiVR.ReticleVisible" })
                        PlayerPrefs.DeleteKey(prefix + suffix);
                PlayerPrefs.Save();
            }
            catch (Exception restoreError) { error += "\nPreference restoration failed: " + restoreError; }
            SessionState.EraseString(ShanghaiVRPreferences.NamespaceSessionKey);
            SessionState.EraseBool(Key + "CompletionPending");
            SessionState.EraseString(Key + "ResultMode"); SessionState.EraseString(Key + "ResultError");
            bool success = error == "";
            Note((success ? "PASS " : "FAIL ") + mode + "：" + (success ? "检查完成，退出PlayMode后Editor PlayerPrefs已恢复。" : error));
            Debug.Log("PICO_PREFS_FINALIZED_AFTER_PLAYMODE");
            if (success) Debug.Log(mode == "Graphics" ? "PICO_GRAPHICS_CHECKS_SUCCESS" :
                mode == "Campaign" ? "PICO_CAMPAIGN_CHECKS_SUCCESS" : "PICO_RUNTIME_CHECKS_SUCCESS");
            else Debug.LogError(error);
            EditorApplication.Exit(success ? 0 : 1);
        }
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        private static void Note(string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.AppendAllText(Report, DateTime.UtcNow.ToString("O") + " " + text + "\n\n");
        }
    }
}
#endif
