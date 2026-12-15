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

        // --- Batch 3 atmosphere: single-mesh 3D rain curtain + distant storm lightning ---
        // RainColumns x RainRows = 140 thin diagonal rain-streak quads tile a 3-16m hollow
        // cylinder around the tracked head. Rows repeat every RainRowSpacing metres, so the
        // Mathf.Repeat scroll wraps exactly onto the next row's dashes with no visible seam:
        // one procedural Mesh, one MeshRenderer draw call, zero ParticleSystemRenderer, zero GC.
        private const int RainColumns = 36;          // silky dense falling streak columns around the player
        private const int RainRows = 8;              // vertically tiled rows per column
        private const int RainQuadCount = RainColumns * RainRows;
        private const float RainRowSpacing = 2.2f;   // vertical wrap tile (Mathf.Repeat period)
        private const float RainFallSpeed = 9.5f;    // visible fall speed, metres per second
        private const float RainInnerRadius = 3.8f;  // hollow cylinder inner wall (clear of hands/cover)
        private const float RainOuterRadius = 17f;   // hollow cylinder outer wall
        private const float LightningDuration = .14f; // total double-blink flash length
        private const float LightningSunBoost = .55f; // Sun.intensity added at the blink peak
        private const float LightningAmbientBoost = .18f;
        private static readonly Color RainTint = new Color(.78f, .86f, .94f, .18f); // fine translucent silver-blue drizzle
        private GameObject _rainObject;
        private Transform _rainTransform;
        private Mesh _rainMesh;
        private Material _rainMaterial;
        private float _rainScroll;
        private bool _rainActive;
        private bool _stormActive;
        private float _baseSunIntensity = 1.85f;     // lightning always restores to the stage template
        private float _baseAmbientIntensity = .9f;
        private float _lightningTimer;               // deterministic countdown to the next flash
        private float _lightningFlash;               // remaining flash duration, 0 when idle
        private int _lightningCount;                 // deterministic sequence index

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
            // Rain and lightning are presentation-only: they freeze with the session and never step the sim.
            TickWeather(Player.SafetyPaused || sim.Phase != GamePhase.Playing);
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
            _baseAmbientIntensity = ambient; // lightning boosts must restore to the exact stage template
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogDensity = fog;
            if (Sun != null)
            {
                Sun.color = sunColor;
                Sun.intensity = intensity;
                _baseSunIntensity = intensity;
                Sun.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            // Stage/route weather (rain + lightning) re-resolves after every lighting template
            // change, including the duel-room override, so it can never desync from the stage.
            ConfigureWeather(stage, interior);
        }

        // Outdoor rain/storm stations keep the curtain; interior beats and the duel room drop it.
        private void ConfigureWeather(int stage, bool interior)
        {
            _rainActive = !interior && (stage == 1 || stage == 3 || stage == 6 || stage == 7 ||
                stage == 8 || stage == 11 || stage == 14);
            _stormActive = !interior && (stage == 3 || stage == 8 || stage == 14);
            EndLightningFlash(); // a stage switch always restores Sun/ambient exactly first
            _lightningCount++;
            _lightningTimer = NextLightningDelay(_lightningCount);
            // Editor validation calls ActivateRoute directly; never fabricate scene objects there.
            if (_rainActive && Application.isPlaying) EnsureRainCurtain();
            if (_rainObject != null && _rainObject.activeSelf != _rainActive)
                _rainObject.SetActive(_rainActive);
        }

        // Deterministic 11-17s storm cadence: a fixed sine-hash sequence, never Random.
        private static float NextLightningDelay(int count)
        {
            return Mathf.Clamp(14f + 3f * Mathf.Sin(count * 2.3999632f), 11f, 17f);
        }

        // Scrolls the curtain straight down through the 3D volume around the tracked head and
        // runs the distant lightning. No per-frame allocations; frozen while paused/menu/safety.
        private void TickWeather(bool paused)
        {
            if (_rainTransform != null && _rainActive)
            {
                Vector3 center = Player != null && Player.HeadCamera != null
                    ? Player.HeadCamera.position : transform.position;
                // Wrapped at the row tile so the offset never grows large enough to cost precision.
                if (!paused)
                    _rainScroll = Mathf.Repeat(_rainScroll + Time.deltaTime * RainFallSpeed, RainRowSpacing);
                _rainTransform.position = new Vector3(center.x, -_rainScroll, center.z);
            }
            if (paused)
            {
                if (_lightningFlash > 0f) EndLightningFlash(); // pause always restores lighting
                return;
            }
            if (_lightningFlash > 0f)
            {
                _lightningFlash -= Time.deltaTime;
                if (_lightningFlash <= 0f)
                {
                    EndLightningFlash();
                    return;
                }
                ApplyLightning(LightningBlink(LightningDuration - _lightningFlash));
                return;
            }
            if (!_stormActive) return;
            _lightningTimer -= Time.deltaTime;
            if (_lightningTimer > 0f) return;
            _lightningCount++;
            _lightningTimer = NextLightningDelay(_lightningCount);
            _lightningFlash = LightningDuration;
            ApplyLightning(LightningBlink(0f));
        }

        // Brief 0.14s double-blink envelope: bright flash, dip, brighter re-flash, quick fade.
        private static float LightningBlink(float elapsed)
        {
            if (elapsed < .05f) return 1f;
            if (elapsed < .07f) return .2f;
            if (elapsed < .105f) return .85f;
            return Mathf.Max(0f, 1f - (elapsed - .105f) / .035f);
        }

        private void ApplyLightning(float blink)
        {
            if (Sun != null) Sun.intensity = _baseSunIntensity + LightningSunBoost * blink;
            RenderSettings.ambientIntensity = _baseAmbientIntensity + LightningAmbientBoost * blink;
        }

        private void EndLightningFlash()
        {
            _lightningFlash = 0f;
            if (Sun != null) Sun.intensity = _baseSunIntensity;
            RenderSettings.ambientIntensity = _baseAmbientIntensity;
        }

        private void EnsureRainCurtain()
        {
            if (_rainObject != null) return;
            var shader = Resources.Load<Shader>("ShanghaiVR/WarAtmosphereUnlit");
            if (shader == null) return; // release checks guarantee this shader; rain simply stays off without it
            _rainMesh = BuildRainMesh();
            _rainMaterial = new Material(shader) { name = "RainCurtain", enableInstancing = true };
            _rainMaterial.SetColor("_BaseColor", RainTint);
            _rainMaterial.SetFloat("_SrcBlend", 5f);      // SrcAlpha
            _rainMaterial.SetFloat("_DstBlend", 10f);     // OneMinusSrcAlpha
            _rainMaterial.SetFloat("_ZTest", 4f);         // depth-tested: rain never shows through cover
            _rainMaterial.SetFloat("_FogStrength", .55f); // distant streaks melt into the storm fog
            _rainObject = new GameObject("RainCurtain");
            _rainObject.layer = 2; // Ignore Raycast: never blocks aim, shots, or AI line of sight
            _rainObject.transform.SetParent(transform, false);
            _rainObject.AddComponent<MeshFilter>().sharedMesh = _rainMesh;
            var rainRenderer = _rainObject.AddComponent<MeshRenderer>();
            rainRenderer.sharedMaterial = _rainMaterial;
            rainRenderer.shadowCastingMode = ShadowCastingMode.Off;
            rainRenderer.receiveShadows = false;
            _rainTransform = _rainObject.transform;
            _rainObject.SetActive(_rainActive);
        }

        // One draw call: 140 thin slanted rain-streak quads in a 3-16m hollow cylinder around the
        // player, tiled vertically every RainRowSpacing so the Repeat scroll wraps seamlessly.
        // Column dashes face the cylinder axis, so streaks stay edge-visible from the tracked head.
        private static Mesh BuildRainMesh()
        {
            var vertices = new Vector3[RainQuadCount * 4];
            var colors = new Color[RainQuadCount * 4];
            var uvs = new Vector2[RainQuadCount * 4];
            var triangles = new int[RainQuadCount * 6];
            Vector3 wind = new Vector3(.83f, 0f, .55f).normalized; // one storm wind direction
            int quad = 0;
            for (int column = 0; column < RainColumns; column++)
            {
                // Golden-angle placement spreads columns evenly but irregularly; no Random, no GC.
                float angle = column * 2.3999632f + Frac(column * .35713f) * .5f;
                float radius = RainInnerRadius + (RainOuterRadius - RainInnerRadius) * Frac(column * .618034f);
                float length = .72f + .46f * Frac(column * .7548566f);
                float width = .0065f + .005f * Frac(column * .3819231f);
                float lean = .11f + .08f * Frac(column * .5228622f);
                Vector3 base0 = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Vector3 slant = Vector3.up * length + wind * (lean * length); // diagonal streak
                Vector3 tangent = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (width * .5f);
                for (int row = -1; row < RainRows - 1; row++)
                {
                    Vector3 bottom = base0 + Vector3.up * (row * RainRowSpacing);
                    Vector3 top = bottom + slant;
                    int v = quad * 4;
                    vertices[v] = bottom - tangent;
                    vertices[v + 1] = bottom + tangent;
                    vertices[v + 2] = top - tangent;
                    vertices[v + 3] = top + tangent;
                    colors[v] = colors[v + 1] = new Color(1f, 1f, 1f, 1f);        // streak head
                    colors[v + 2] = colors[v + 3] = new Color(1f, 1f, 1f, .25f); // soft tail
                    uvs[v] = new Vector2(0f, 0f);
                    uvs[v + 1] = new Vector2(1f, 0f);
                    uvs[v + 2] = new Vector2(0f, 1f);
                    uvs[v + 3] = new Vector2(1f, 1f);
                    int t = quad * 6;
                    triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                    triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
                    quad++;
                }
            }
            var mesh = new Mesh { name = "Rain curtain" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float Frac(float value) => value - Mathf.Floor(value);

        private void OnDestroy()
        {
            if (_rainObject != null) Destroy(_rainObject);
            if (_rainMesh != null) Destroy(_rainMesh);
            if (_rainMaterial != null) Destroy(_rainMaterial);
            _rainObject = null;
            _rainTransform = null;
            _rainMesh = null;
            _rainMaterial = null;
        }
    }
}
