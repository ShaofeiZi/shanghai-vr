namespace ShanghaiVR
{
    // Release checks use their own persistent keys, including during quit/domain-reload callbacks.
    // Player builds always keep the original keys, preserving installed 1.4.2 save compatibility.
    public static class ShanghaiVRPreferences
    {
        public const string NamespaceSessionKey = "ShanghaiVR.ReleaseChecks.PreferenceNamespace";
        public static string Prefix
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.SessionState.GetString(NamespaceSessionKey, "");
#else
                return "";
#endif
            }
        }
        public static string CampaignKey => Prefix + "ShanghaiVR.Campaign.v" + GameSimulation.CheckpointVersion;
        public static string ReticleScaleKey => Prefix + "ShanghaiVR.ReticleScale";
        public static string ReticleVisibleKey => Prefix + "ShanghaiVR.ReticleVisible";
        public static string DifficultyKey => Prefix + "ShanghaiVR.Difficulty";
        public static string MasterVolumeKey => Prefix + "ShanghaiVR.MasterVolume";
    }
}
