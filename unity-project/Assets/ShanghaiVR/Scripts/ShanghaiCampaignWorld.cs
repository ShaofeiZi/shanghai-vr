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
        public GameObject DuelChamber;
        public bool DuelRoomActive => DuelChamber && DuelChamber.activeInHierarchy;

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
            if (DuelChamber) DuelChamber.SetActive(false);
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
                DuelChamber.SetActive(true);
                ConfigureLighting(2,0);
            }
            if (Targets == null || _activeStage < 0 || _activeStage >= Targets.Length) return;
            var target = Targets[_activeStage];
            if (target != null)
                target.SyncVisuals(sim.ObjectiveProgress, sim.ObjectiveHealth, sim.ObjectiveComplete);
        }

        private void ConfigureLighting(int stage, int beat)
        {
            var theme = GameSimulation.Stages[stage].Theme;
            Color sky, horizon, ground, sunColor;
            float fog, intensity, yaw;
            switch (theme)
            {
                case StageTheme.Bund:
                    sky = new Color(0.72f, 0.80f, 0.86f);
                    horizon = new Color(0.49f, 0.57f, 0.62f);
                    ground = new Color(0.25f, 0.28f, 0.29f);
                    sunColor = new Color(1f, 0.94f, 0.83f);
                    fog = 0.0065f; intensity = 1.55f; yaw = -48f;
                    break;
                case StageTheme.Alleys:
                    sky = new Color(0.69f, 0.76f, 0.81f);
                    horizon = new Color(0.46f, 0.51f, 0.53f);
                    ground = new Color(0.24f, 0.25f, 0.25f);
                    sunColor = new Color(0.93f, 0.96f, 1f);
                    fog = 0.009f; intensity = 1.5f; yaw = 32f;
                    break;
                case StageTheme.Warehouse:
                    sky = new Color(0.72f, 0.75f, 0.77f);
                    horizon = new Color(0.54f, 0.51f, 0.47f);
                    ground = new Color(0.28f, 0.25f, 0.22f);
                    sunColor = new Color(1f, 0.88f, 0.73f);
                    fog = 0.0095f; intensity = 1.6f; yaw = -65f;
                    break;
                default:
                    sky = new Color(0.65f, 0.73f, 0.82f);
                    horizon = new Color(0.45f, 0.50f, 0.57f);
                    ground = new Color(0.22f, 0.25f, 0.27f);
                    sunColor = new Color(0.91f, 0.95f, 1f);
                    fog = 0.008f; intensity = 1.55f; yaw = 58f;
                    break;
            }
            bool night = stage == 0 || stage == 3;
            if (night)
            {
                sky = new Color(0.43f, 0.51f, 0.64f);
                horizon = new Color(0.32f, 0.39f, 0.50f);
                ground = new Color(0.20f, 0.24f, 0.31f);
                sunColor = new Color(0.58f, 0.71f, 1f);
                intensity = 1.1f;
                fog = 0.009f;
            }
            if (stage == 4)
            {
                sky = new Color(.57f,.61f,.64f); horizon = new Color(.42f,.47f,.49f);
                sunColor = new Color(.80f,.85f,.90f); intensity=.8f; fog=.012f;
            }
            bool bankSample = stage == 1 && beat == 0;
            if (bankSample)
            {
                // Rain has just stopped: cooler sky, lower uniform fill, restrained warm break in the cloud.
                sky = new Color(.57f, .66f, .73f); horizon = new Color(.37f, .43f, .46f);
                ground = new Color(.19f, .22f, .22f); sunColor = new Color(1f, .90f, .76f);
                intensity = 1.28f; yaw = -27f; fog = .0047f;
            }
            if (stage == 12)
            {
                sky = new Color(.88f,.61f,.40f); horizon = new Color(.66f,.46f,.31f);
                sunColor = new Color(1f,.74f,.44f); intensity=1.25f; fog=.006f;
            }
            bool interior = stage == 2 || (stage == 7 && beat == 2) ||
                (stage == 11 && beat == 2) || (stage == 3 && beat == 2);
            if (interior)
            {
                // Enclosed rooms use readable ambient fill; no realtime lamp/shadow budget.
                sky = Color.Lerp(sky, new Color(0.69f, 0.67f, 0.60f), 0.38f);
                horizon = Color.Lerp(horizon, new Color(0.53f, 0.51f, 0.46f), 0.45f);
                ground = Color.Lerp(ground, new Color(0.32f, 0.30f, 0.27f), 0.45f);
                fog *= 0.4f;
            }
            if (DaySky != null)
            {
                RenderSettings.skybox = night && NightSky != null ? NightSky : DaySky;
                if (!night) DaySky.SetFloat("_Exposure", bankSample ? .68f : .78f);
            }
            RenderSettings.reflectionIntensity = night ? 0.35f : bankSample ? 1.05f : 0.9f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = horizon;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.ambientIntensity = bankSample ? .70f : night ? .72f : .80f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogDensity = fog;
            if (Sun == null) return;
            Sun.color = sunColor;
            Sun.intensity = intensity;
            Sun.transform.rotation = Quaternion.Euler(48f, yaw, 0f);
        }
    }
}
