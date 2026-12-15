using UnityEngine;
using UnityEngine.Rendering;

namespace ShanghaiVR
{
    public sealed class ShanghaiCampaignWorld : MonoBehaviour
    {
        public GameObject[] StageRoots;
        public GameObject[] RouteRoots;
        public CampaignTarget[] Targets;
        public VRPlayerController Player;
        public Light Sun;
        public Material DaySky;
        public Material NightSky;
        public Material BattleDaySky;
        public Material OvercastSky;
        public Material SunsetSky;
        public Cubemap DayReflection;
        public Cubemap NightReflection;
        public Cubemap BattleDayReflection;
        public Cubemap OvercastReflection;
        public Cubemap SunsetReflection;
        public GameObject DuelChamber;
        public GameObject[] DuelCoverObjects;
        public GameObject CarPrefab;
        public bool DuelRoomActive => DuelChamber && DuelChamber.activeInHierarchy;

        public void SetDuelRoomActive(bool active)
        {
            if (DuelChamber) DuelChamber.SetActive(active);
            if (DuelCoverObjects == null) return;
            foreach (var cover in DuelCoverObjects)
                if (cover) cover.SetActive(!active);
        }

        private int _activeStage = -1;
        private int _activeRoute = -1;

        private void Awake()
        {
            if (StageRoots == null || StageRoots.Length != GameSimulation.Stages.Length)
            {
                StageRoots = new GameObject[GameSimulation.Stages.Length];
                Targets = new CampaignTarget[StageRoots.Length];
                for (int i = 0; i < StageRoots.Length; i++)
                {
                    var root = transform.Find("CampaignStage_" + i.ToString("D2"));
                    if (root == null) continue;
                    StageRoots[i] = root.gameObject;
                    Targets[i] = root.GetComponentInChildren<CampaignTarget>(true);
                }
            }
            if (Player == null) Player = FindObjectOfType<VRPlayerController>();
            if (Sun == null) Sun = RenderSettings.sun;
            if (DaySky == null) DaySky = RenderSettings.skybox;
            var sim = Player != null ? Player.Sim : null;
            ActivateRoute(sim != null ? sim.StageIndex : 0, sim != null ? sim.RouteIndex : 0);
        }

        public void ActivateStage(int stage) => ActivateRoute(stage, 0);

        public void ActivateRoute(int stage, int beat)
        {
            if (StageRoots == null || stage < 0 || stage >= StageRoots.Length ||
                beat < 0 || beat >= CampaignRoute.Count) return;
            if (RouteRoots == null || RouteRoots.Length != StageRoots.Length * CampaignRoute.Count)
            {
                RouteRoots = new GameObject[StageRoots.Length * CampaignRoute.Count];
                for (int i = 0; i < StageRoots.Length; i++)
                    for (int j = 0; j < CampaignRoute.Count; j++)
                    {
                        var route = StageRoots[i] != null ? StageRoots[i].transform.Find("Route_" + j) : null;
                        if (route != null) RouteRoots[i * CampaignRoute.Count + j] = route.gameObject;
                    }
            }
            int active = stage * CampaignRoute.Count + beat;
            SetDuelRoomActive(false);
            // Disable old colliders before enabling the new, potentially overlapping station.
            for (int i = 0; i < RouteRoots.Length; i++)
                if (i != active && RouteRoots[i] != null && RouteRoots[i].activeSelf)
                    RouteRoots[i].SetActive(false);
            for (int i = 0; i < StageRoots.Length; i++)
                if (StageRoots[i] != null && StageRoots[i].activeSelf != (i == stage))
                    StageRoots[i].SetActive(i == stage);
            if (RouteRoots[active] != null) RouteRoots[active].SetActive(true);
            _activeStage = stage;
            _activeRoute = beat;
            if (Targets != null && stage < Targets.Length && Targets[stage] != null)
                Targets[stage].ResetVisuals();
            ConfigureLighting(stage, beat);
        }

        private void Update()
        {
            var sim = Player != null ? Player.Sim : null;
            if (sim == null) return;
            if (_activeStage != sim.StageIndex || _activeRoute != sim.RouteIndex)
                ActivateRoute(sim.StageIndex, sim.RouteIndex);
            if (DuelChamber && sim.StageIndex == 15 && sim.RouteIndex == 3 && !DuelChamber.activeSelf &&
                sim.Enemies.Exists(e => e.Encounter == EnemyEncounter.Hasegawa && e.Active))
            {
                SetDuelRoomActive(true);
                ConfigureLighting(15, 3, true);
            }
            if (Targets == null || _activeStage < 0 || _activeStage >= Targets.Length) return;
            var target = Targets[_activeStage];
            if (target != null)
                target.SyncVisuals(sim.ObjectiveProgress, sim.ObjectiveHealth, sim.ObjectiveComplete);
        }

        private void ConfigureLighting(int stage, int beat, bool duelRoom = false)
        {
            bool night = stage == 3;
            bool interior = duelRoom || stage == 2 || stage == 7 && beat == 2 ||
                stage == 11 && beat == 2 || stage == 3 && beat == 2;
            bool sunset = !night && (stage == 12 || stage == 15);
            bool overcast = !night && !sunset && (stage == 1 || stage == 2 || stage == 6 ||
                stage == 7 || stage == 8 || stage == 11 || stage == 14);

            // Four readable lighting templates. No baked lightmaps, HDR camera, SSAO, or extra shadow lights.
            // Ambient fill remains deliberately high enough to preserve enemies and cover in every direction.
            Color sky = new Color(.76f, .84f, .94f);
            Color horizon = new Color(.74f, .69f, .60f);
            Color ground = new Color(.38f, .36f, .33f);
            Color sunColor = new Color(1f, .91f, .76f);
            float intensity = 2.15f, ambient = .90f, fog = .0066f, pitch = 36f, yaw = -38f;
            if (overcast)
            {
                sky = new Color(.72f, .80f, .88f);
                horizon = new Color(.59f, .65f, .68f);
                ground = new Color(.34f, .36f, .36f);
                sunColor = new Color(.96f, .94f, .90f);
                intensity = 1.85f; ambient = .84f; fog = .0072f; pitch = 36f; yaw = 32f;
            }
            if (sunset)
            {
                sky = new Color(.91f, .75f, .59f);
                horizon = new Color(.73f, .55f, .41f);
                ground = new Color(.38f, .32f, .27f);
                sunColor = new Color(1f, .78f, .54f);
                intensity = 2.10f; ambient = .82f; fog = .0065f; pitch = 26f; yaw = -52f;
            }
            if (night)
            {
                sky = new Color(.48f, .59f, .76f);
                horizon = new Color(.39f, .47f, .59f);
                ground = new Color(.29f, .33f, .40f);
                sunColor = new Color(.66f, .79f, 1f);
                intensity = 1.55f; ambient = .66f; fog = .0095f; pitch = 38f; yaw = -48f;
            }
            if (interior)
            {
                sky = Color.Lerp(sky, new Color(.82f, .79f, .70f), .48f);
                horizon = Color.Lerp(horizon, new Color(.66f, .62f, .53f), .52f);
                ground = Color.Lerp(ground, new Color(.40f, .37f, .32f), .55f);
                sunColor = night ? new Color(.78f, .84f, 1f) : new Color(1f, .88f, .69f);
                intensity = night ? 1.35f : 1.45f;
                ambient = .82f; fog = .0030f; pitch = 42f; yaw = -32f;
            }
            if (stage == 0)
            {
                fog = beat == 0 ? .0068f : .0062f;
                ambient = .90f; intensity = 2.15f; pitch = 36f; yaw = -38f;
            }

            Material selectedSky = sunset ? SunsetSky : overcast ? OvercastSky : BattleDaySky;
            Cubemap reflection = sunset ? SunsetReflection : overcast ? OvercastReflection : BattleDayReflection;
            float exposure = sunset ? .58f : overcast ? .54f : 1.12f;
            if (night)
            {
                selectedSky = NightSky; reflection = NightReflection; exposure = .84f;
            }
            if (selectedSky == null) selectedSky = DaySky;
            if (selectedSky != null)
            {
                selectedSky.SetFloat("_Exposure", interior && !night ? Mathf.Max(exposure, .78f) : exposure);
                RenderSettings.skybox = selectedSky;
            }
            if (reflection == null) reflection = DayReflection;
            if (reflection != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = reflection;
            }
            RenderSettings.reflectionIntensity = night ? .45f : interior ? .78f : overcast ? .72f : .96f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = horizon;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.ambientIntensity = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogDensity = fog;
            if (Sun == null) return;
            Sun.color = sunColor;
            Sun.intensity = intensity;
            Sun.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }
    }
}
