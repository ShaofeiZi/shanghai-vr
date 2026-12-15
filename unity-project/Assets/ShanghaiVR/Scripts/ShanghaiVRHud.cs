using System;
using UnityEngine;
using UnityEngine.UI;

namespace ShanghaiVR
{
    /// <summary>Weapon-space status and controller-operated campaign menus.</summary>
    public class ShanghaiVRHud : MonoBehaviour
    {
        private const float TextRefreshSeconds = 0.1f;
        private const float WeaponUIScale = 0.00048f;
        private const float StatusUIScale = 0.00044f;
        private const float HealthBarWidth = 176f;
        private const float ReloadBarWidth = 204f;
        private const float DamageFlashSeconds = 0.45f;
        private const float DamageFlashPeak = 0.55f;
        private const float DirectionalHitSeconds = 0.72f;
        private const float DirectionalHitPeak = 0.85f;
        private static readonly string[] ChapterStories =
        {
            "1937年，上海。市民华成龙投身抗敌，从保住一封求救电报开始，赶往银行与码头。",
            "南洋侨胞送来抗战捐款。保住物资之后，更要把落入敌手的人救回来。",
            "白渡桥通向使馆区。沿着守军退却的道路，浪人据点与俱乐部里的秘密逐渐显露。",
            "日军增援登陆，形势骤变。华成龙追击长谷川清，试图打乱敌军指挥。"
        };
        private static readonly string[] MissionPreludes =
        {
            "大北电报公司告急。穿过黄浦小巷，为报务员争取发出求救电报的时间。",
            "电报带来新的消息：汇丰银行的黄金正被日军夺取。先突破银行外围。",
            "守军退进银行，员工仍被扣押。黄金就在地下，开枪前先辨认人质。",
            "黄金保住了，运金援军却还蒙在鼓里。赶赴夜码头，截住龟田的船队。",
            "南洋侨胞的捐款运到中国银行。附近据点派兵争夺，必须保护卸货与转运。",
            "离开银行进攻据点，中了调虎离山之计。侨胞被掳到跑马场，立即追救。",
            "跑马场未能救出所有人。沿押送车队的来路，追进日军秘密基地。",
            "获救者带来消息：筹款负责人被转移到联合教堂。赶在装甲追兵之前救人。",
            "筹款人员脱险。夺取白渡桥，才能打开通往市区与使馆区的道路。",
            "桥头已经控制。沿街进入使馆区，击退掩护撤退的守军与装甲增援。",
            "使馆区的抵抗告一段落。神道盟藏身民宅，院里还有三名新阴流高手。",
            "浪人据点清除，军官俱乐部却传出异响。穿过花园，查明房间里的实验。",
            "日军增援已经登陆。登车追击长谷川清，赶在敌军重新组织攻势之前行动。",
            "摩托化援兵从小镇追来。先阻断追兵，再追逼退向司令部的目标。",
            "后路暂时安全。突破池岸、高台与长廊，赶在援军到来前进入司令部。",
            "司令部扑空，长谷川清已退回私人官邸。追过服部的护卫，警惕最后的欺骗。"
        };
        private static readonly Color Ink = new Color(0.035f, 0.042f, 0.048f, 0.92f);
        private static readonly Color PlaqueInk = new Color(0.048f, 0.052f, 0.058f, 0.64f);
        private static readonly Color AgedBrass = new Color(0.72f, 0.56f, 0.30f, 0.86f);
        private static readonly Color Paper = new Color(0.89f, 0.86f, 0.78f);
        private static readonly Color Gold = new Color(0.85f, 0.65f, 0.33f);
        private static readonly Color Muted = new Color(0.62f, 0.67f, 0.68f);
        private static readonly Color Danger = new Color(0.95f, 0.36f, 0.22f);
        private static readonly Color Track = new Color(0.16f, 0.19f, 0.21f, 0.85f);
        private static readonly Color DamageCrimson = new Color(0.76f, 0.018f, 0.035f, 0f);
        private static readonly Color DirectionalHitCrimson = new Color(0.94f, 0.025f, 0.055f, 0f);
        private VRPlayerController _player;
        // Keep the legacy field for scene checks; it now denotes the compact sight-side ammo display.
        private Canvas _menu, _wrist, _statusHud, _feedback, _story;
        private Canvas _grenadeWrist;
        private Canvas _damageVignette;
        private Image[] _damageEdges;
        private Canvas _directionalHitHud;
        private RectTransform _hitDirPivot;
        private Image _hitDirCore, _hitDirGlow;
        private Sprite _hitDirCoreSprite, _hitDirGlowSprite;
        private Texture2D _hitDirCoreTexture, _hitDirGlowTexture;
        private float _hitDirAngle, _hitDirLeft;
        private Text _grenadeText;
        private Text _eyebrow, _title, _missionHeader, _body, _action, _stats, _safety, _footer;
        private Text _journal, _storyHeading, _storyBody;
        private Text _weaponTitle, _ammoText, _reserveText, _capacityText, _healthText;
        private Text _reloadText, _missionText, _objectiveText, _toast;
        private Transform _missionChoices;
        private Text[] _missionNumbers;
        private Image[] _missionPlates;
        private Image _health, _reload;
        private AudioSource _audio;
        private AudioClip[] _sounds;
        private bool[] _ownedSounds;
        private ShanghaiStoryAudio _storyAudio;
        private ShanghaiStoryReel _storyReel;
        private Transform _weaponParent;
        private Quaternion _readRotation;
        private bool _poseReady, _observed, _bossRecovering;
        private EnemyState _noticedBoss;
        private int _bossPhase;
        private GamePhase? _visiblePhase;
        private float _refreshAt, _toastUntil, _warningAt, _reloadLeft, _stageTime, _elapsed;
        private float _damagePulseStartedAt = -DamageFlashSeconds;
        private int _shots, _photos, _hits, _kills, _captures, _healthValue, _ammo, _stage;
        private int _grenadeThrows;
        private int _noticePriority;
        private string _notice = "";
        private string _consequence = "", _storyCopy = "";
        private int _route;
        private float _storyLeft, _escort;
        private bool _supplyCollected, _routeFinished, _appFocused = true, _appPaused;
        private EquipmentType _equipment;
        private GamePhase _phase = GamePhase.Ready;

        private enum Sound
        {
            Shot, Pistol, Rifle, Heavy, Rocket, Throw, Shutter,
            ReloadStart, ReloadEnd, Confirm, Danger, Stage, Victory, Defeat,
            Explosion, Headshot, Hit, Shell
        }

        public bool IsInitialized => _menu != null && _wrist != null && _statusHud != null && _feedback != null;
        public string VisiblePhase { get; private set; }
        public Font UIFont { get; private set; }
        public string VisibleStory => _storyCopy;
        public bool StoryVisible => _story != null && _story.gameObject.activeSelf;

        private void Start() => InitializeUI();

        private void OnEnable() => Application.onBeforeRender += BeforeRenderPose;

        private void OnDisable()
        {
            Application.onBeforeRender -= BeforeRenderPose;
            _player?.CancelPendingThrowForLifecycle();
            if (_audio != null) _audio.Stop();
            _storyAudio?.SetPaused(true);
            if (_menu != null) SetActive(_menu.gameObject, false);
            if (_wrist != null) SetActive(_wrist.gameObject, false);
            if (_statusHud != null) SetActive(_statusHud.gameObject, false);
            if (_grenadeWrist != null) SetActive(_grenadeWrist.gameObject, false);
            if (_damageVignette != null) SetActive(_damageVignette.gameObject, false);
            _damagePulseStartedAt = -DamageFlashSeconds;
            _hitDirLeft = 0f;
            SetDirectionalHitAlpha(0f);
            if (_story != null) SetActive(_story.gameObject, false);
            _poseReady = false;
        }

        private void OnApplicationFocus(bool focused)
        {
            _appFocused = focused;
            if (!focused) SuspendAudio();
        }

        private void OnApplicationPause(bool paused)
        {
            _appPaused = paused;
            if (paused) SuspendAudio();
        }

        private void SuspendAudio()
        {
            if (_audio != null) _audio.Stop();
            _storyAudio?.SetPaused(true);
            if (_damageVignette != null) SetActive(_damageVignette.gameObject, false);
            _hitDirLeft = 0f;
            SetDirectionalHitAlpha(0f);
            if (_story != null) SetActive(_story.gameObject, false);
        }

        public void InitializeUI()
        {
            if (IsInitialized) return;
            _player = GetComponent<VRPlayerController>();
            if (_player == null || _player.HeadCamera == null)
                throw new InvalidOperationException("HUD requires the player and head camera.");
            UIFont = Resources.Load<Font>("ShanghaiVR/ChineseUI");
            if (UIFont == null) throw new InvalidOperationException("Bundled Chinese UI font is missing.");

            BuildMenu();
            BuildWeaponDisplay();
            BuildDamageVignette();
            BuildDirectionalHitHud();
            BuildStoryDisplay();
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0;
            _audio.volume = 0.56f;
            int count = Enum.GetValues(typeof(Sound)).Length;
            _sounds = new AudioClip[count];
            _ownedSounds = new bool[count];
            for (int i = 0; i < count; i++)
            {
                var kind = (Sound)i;
                var loaded = Resources.Load<AudioClip>("ShanghaiVR/Audio/" + AudioResourceName(kind));
                if (loaded != null)
                {
                    _sounds[i] = loaded;
                    _ownedSounds[i] = false;
                }
                else
                {
                    _sounds[i] = MakeSound(kind);
                    _ownedSounds[i] = true;
                }
            }
            _storyAudio = new ShanghaiStoryAudio(transform);
            _storyReel = gameObject.AddComponent<ShanghaiStoryReel>();
            RefreshNow();
        }

        private void BuildMenu()
        {
            _menu = CanvasAt("VR Campaign Menu", _player.HeadCamera, new Vector3(0, -0.035f, 1.75f),
                new Vector2(920, 880), 0.00145f);
            Panel(_menu.transform, "Background", new Vector2(920, 880), Vector2.zero, Ink);
            Panel(_menu.transform, "Top Rule", new Vector2(856, 3), new Vector2(0, 424), Gold);
            _eyebrow = Label(_menu.transform, "Chapter", new Vector2(856, 32), new Vector2(0, 397), 21, Gold);
            _title = Label(_menu.transform, "Title", new Vector2(856, 62), new Vector2(0, 346), 42, Paper);
            _missionHeader = Label(_menu.transform, "Mission", new Vector2(856, 40), new Vector2(0, 292), 25, Gold);

            _missionChoices = new GameObject("Unlocked Missions", typeof(RectTransform)).transform;
            _missionChoices.SetParent(_menu.transform, false);
            int count = GameSimulation.Stages.Length;
            _missionNumbers = new Text[count];
            _missionPlates = new Image[count];
            int columns = Mathf.Min(8, Mathf.Max(1, count));
            for (int i = 0; i < count; i++)
            {
                Vector2 position = new Vector2((i % columns - (columns - 1) * 0.5f) * 104, 249 - i / columns * 39);
                _missionPlates[i] = Panel(_missionChoices, "Mission Plate " + i, new Vector2(96, 32), position, Track);
                _missionNumbers[i] = Label(_missionChoices, "Mission Number " + i, new Vector2(96, 32), position, 20, Paper);
            }
            _body = Label(_menu.transform, "Briefing", new Vector2(856, 178), new Vector2(0, 97), 24, Paper);
            _journal = Label(_menu.transform, "Route Journal", new Vector2(856, 94), new Vector2(0, -54), 21, Gold);
            _stats = Label(_menu.transform, "Results and Checkpoint", new Vector2(856, 58), new Vector2(0, -140), 19, Muted);
            _safety = Label(_menu.transform, "Safety", new Vector2(856, 60), new Vector2(0, -205), 20, Danger);
            Panel(_menu.transform, "Action Plate", new Vector2(856, 76), new Vector2(0, -280),
                new Color(0.21f, 0.17f, 0.10f));
            _action = Label(_menu.transform, "Controller Shortcut", new Vector2(840, 74), new Vector2(0, -280), 24, Gold);
            _footer = Label(_menu.transform, "Controls", new Vector2(856, 90), new Vector2(0, -378), 18, Muted);
        }

        private void BuildStoryDisplay()
        {
            // World-locked at arrival: the player can turn to read without chasing a head-locked card.
            _story = CanvasAt("Route Story", null, Vector3.zero, new Vector2(640, 320), 0.0011f);
            Panel(_story.transform, "Story Background", new Vector2(640, 320), Vector2.zero, Ink);
            Panel(_story.transform, "Story Rule", new Vector2(592, 2), new Vector2(0, 146), Gold);
            _storyHeading = Label(_story.transform, "Story Heading", new Vector2(592, 40), new Vector2(0, 116), 22, Gold);
            _storyBody = Label(_story.transform, "Story Text", new Vector2(592, 204), new Vector2(0, -8), 22, Paper);
            _storyBody.alignment = TextAnchor.MiddleLeft;
            Text hint = Label(_story.transform, "Story Controls", new Vector2(592, 32), new Vector2(0, -134), 18, Muted);
            SetText(hint, "开火收起提示 · B/Y 暂停阅读当前行程");
            SetActive(_story.gameObject, false);
        }

        private void BuildWeaponDisplay()
        {
            // 1. Compact sight-side ammo plaque mounted cleanly next to the weapon rear sight (0.11m x 0.074m).
            const float w = 228f, h = 154f;
            _wrist = CanvasAt("Weapon HUD", transform, Vector3.zero, new Vector2(w, h), WeaponUIScale);
            Panel(_wrist.transform, "Weapon Background", new Vector2(w, h), Vector2.zero, PlaqueInk);
            Panel(_wrist.transform, "Weapon Rule", new Vector2(w - 10f, 2f), new Vector2(0, h * 0.5f - 2f), AgedBrass);
            Panel(_wrist.transform, "Weapon Bottom Rule", new Vector2(w - 10f, 1.5f), new Vector2(0, -h * 0.5f + 2f), AgedBrass);
            Panel(_wrist.transform, "Weapon Left Rule", new Vector2(1.5f, h - 8f), new Vector2(-w * 0.5f + 2f, 0), AgedBrass);
            Panel(_wrist.transform, "Weapon Right Rule", new Vector2(1.5f, h - 8f), new Vector2(w * 0.5f - 2f, 0), AgedBrass);
            _weaponTitle = Label(_wrist.transform, "Equipment", new Vector2(212, 24), new Vector2(0, 56), 17, Gold);
            _ammoText = Label(_wrist.transform, "Ammo", new Vector2(108, 66), new Vector2(-50, 12), 50, Paper);
            _reserveText = Label(_wrist.transform, "Reserve", new Vector2(102, 26), new Vector2(54, 24), 17, Paper);
            _capacityText = Label(_wrist.transform, "Capacity", new Vector2(102, 22), new Vector2(54, -2), 15, Muted);
            _reloadText = Label(_wrist.transform, "Reload State", new Vector2(210, 22), new Vector2(0, -39), 14, Paper);
            Panel(_wrist.transform, "Reload Track", new Vector2(ReloadBarWidth, 5), new Vector2(0, -58), Track);
            _reload = Bar(_wrist.transform, "Reload Progress", ReloadBarWidth, 5, new Vector2(-ReloadBarWidth * 0.5f, -58), AgedBrass);

            // 2. Fixed bottom-right viewport status HUD (head-locked in lower-right peripheral view,
            // placed at z=0.72m in front of waist-high cover barriers so it never clips into cover!).
            const float sw = 304f, sh = 114f;
            _statusHud = CanvasAt("Viewport Status HUD", _player.HeadCamera,
                new Vector3(0.48f, -0.24f, 0.72f), new Vector2(sw, sh), StatusUIScale);
            _statusHud.transform.localRotation = Quaternion.Euler(14f, 24f, 0f);
            Panel(_statusHud.transform, "Status Background", new Vector2(sw, sh), Vector2.zero, PlaqueInk);
            Panel(_statusHud.transform, "Status Top Rule", new Vector2(sw - 12f, 2f), new Vector2(0, sh * 0.5f - 2f), AgedBrass);
            Panel(_statusHud.transform, "Status Bottom Rule", new Vector2(sw - 12f, 1.5f), new Vector2(0, -sh * 0.5f + 2f), AgedBrass);
            Panel(_statusHud.transform, "Status Left Rule", new Vector2(1.5f, sh - 8f), new Vector2(-sw * 0.5f + 2f, 0), AgedBrass);
            Panel(_statusHud.transform, "Status Right Rule", new Vector2(1.5f, sh - 8f), new Vector2(sw * 0.5f - 2f, 0), AgedBrass);
            _healthText = Label(_statusHud.transform, "Health Value", new Vector2(88, 26), new Vector2(-96, 31), 18, Paper);
            Panel(_statusHud.transform, "Health Track", new Vector2(HealthBarWidth, 8), new Vector2(46, 31), Track);
            _health = Bar(_statusHud.transform, "Health", HealthBarWidth, 8, new Vector2(46 - HealthBarWidth * 0.5f, 31), Gold);
            _missionText = Label(_statusHud.transform, "Remaining Threats", new Vector2(284, 24), new Vector2(0, -2), 17, Paper);
            _objectiveText = Label(_statusHud.transform, "Objective Progress", new Vector2(284, 24), new Vector2(0, -32), 16, Muted);

            // Notices stack cleanly right above the fixed bottom-right status panel (never dangling off the weapon).
            _feedback = CanvasAt("Weapon Feedback", _statusHud.transform, new Vector3(0, 86, 0),
                new Vector2(sw, 44), 1f);
            Panel(_feedback.transform, "Notice Background", new Vector2(sw, 44), Vector2.zero, PlaqueInk);
            Panel(_feedback.transform, "Notice Rule", new Vector2(sw - 12f, 1.5f), new Vector2(0, 20f), AgedBrass);
            _toast = Label(_feedback.transform, "Notice", new Vector2(288, 40), Vector2.zero, 17, Gold);

            _grenadeWrist = CanvasAt("Left Grenade HUD", _player.LeftController, Vector3.zero,
                new Vector2(168, 62), .00048f);
            Panel(_grenadeWrist.transform, "Grenade Background", new Vector2(168, 62), Vector2.zero, PlaqueInk);
            Panel(_grenadeWrist.transform, "Grenade Rule", new Vector2(158, 1.5f), new Vector2(0, 29f), AgedBrass);
            Panel(_grenadeWrist.transform, "Grenade Bottom Rule", new Vector2(158, 1.5f), new Vector2(0, -29f), AgedBrass);
            _grenadeText = Label(_grenadeWrist.transform, "Grenade Count", new Vector2(156, 52), Vector2.zero, 16, Paper);
        }

        private void BuildDamageVignette()
        {
            // Four peripheral-only quads: the centre remains completely open for aiming and HUD reading.
            const float width = 1400f, height = 1400f, border = 36f;
            _damageVignette = CanvasAt("Damage Vignette", _player.HeadCamera,
                new Vector3(0, 0, 0.58f), new Vector2(width, height), 0.00085f);
            _damageEdges = new[]
            {
                Panel(_damageVignette.transform, "Top Edge", new Vector2(width, border),
                    new Vector2(0, (height - border) * 0.5f), DamageCrimson),
                Panel(_damageVignette.transform, "Bottom Edge", new Vector2(width, border),
                    new Vector2(0, -(height - border) * 0.5f), DamageCrimson),
                Panel(_damageVignette.transform, "Left Edge", new Vector2(border, height - border * 2f),
                    new Vector2(-(width - border) * 0.5f, 0), DamageCrimson),
                Panel(_damageVignette.transform, "Right Edge", new Vector2(border, height - border * 2f),
                    new Vector2((width - border) * 0.5f, 0), DamageCrimson)
            };
            SetActive(_damageVignette.gameObject, false);
        }

        private void BuildDirectionalHitHud()
        {
            _directionalHitHud = CanvasAt("Directional Hit HUD", _player.HeadCamera,
                new Vector3(0, 0, 0.56f), new Vector2(420, 420), 0.001f);
            _hitDirPivot = new GameObject("Attacker Direction Pivot", typeof(RectTransform)).GetComponent<RectTransform>();
            _hitDirPivot.SetParent(_directionalHitHud.transform, false);
            _hitDirPivot.anchorMin = _hitDirPivot.anchorMax = new Vector2(0.5f, 0.5f);
            _hitDirPivot.anchoredPosition = Vector2.zero;
            _hitDirPivot.sizeDelta = new Vector2(420, 420);

            // Two small runtime-owned sprites form a sharp, tapered chevron and a wider soft echo.
            _hitDirGlowSprite = CreateChevronSprite("Directional hit glow", 144, 16, 6.4f, out _hitDirGlowTexture);
            _hitDirCoreSprite = CreateChevronSprite("Directional hit core", 96, 28, 6.8f, out _hitDirCoreTexture);
            _hitDirGlow = Panel(_hitDirPivot, "Crimson Chevron Glow", new Vector2(72, 8),
                new Vector2(0, 155), DirectionalHitCrimson);
            _hitDirGlow.sprite = _hitDirGlowSprite;
            _hitDirCore = Panel(_hitDirPivot, "Crimson Chevron Core", new Vector2(48, 14),
                new Vector2(0, 155), DirectionalHitCrimson);
            _hitDirCore.sprite = _hitDirCoreSprite;
            SetDirectionalHitAlpha(0f);
        }

        private static Sprite CreateChevronSprite(string name, int width, int height, float thickness,
            out Texture2D texture)
        {
            var pixels = new Color32[width * height];
            float wingX = width * 0.46f;
            float apexY = height * 0.30f;
            float wingY = -height * 0.28f;
            float slope = (apexY - wingY) / wingX;
            float slopeScale = Mathf.Sqrt(1f + slope * slope);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float localX = Mathf.Abs(x + 0.5f - width * 0.5f);
                    float localY = y + 0.5f - height * 0.5f;
                    float along = Mathf.Clamp01(localX / wingX);
                    float lineY = Mathf.Lerp(apexY, wingY, along);
                    float distance = Mathf.Abs(localY - lineY) / slopeScale;
                    float halfWidth = Mathf.Lerp(thickness, thickness * 0.42f, along) * 0.5f;
                    float coverage = Mathf.Clamp01(halfWidth - distance + 0.65f) *
                        Mathf.Clamp01(wingX - localX + 0.5f);
                    pixels[y * width + x] = new Color32(255, 255, 255,
                        (byte)Mathf.RoundToInt(coverage * 255f));
                }
            }
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = name + " Texture",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.name = name;
            return sprite;
        }

        public void NotifyIncomingHit(Vector3 attackerWorldPos)
        {
            if (_directionalHitHud == null || _hitDirPivot == null || _player == null || _player.HeadCamera == null)
                return;
            Vector3 localDir = _player.HeadCamera.InverseTransformPoint(attackerWorldPos);
            if (!Finite(localDir)) return;
            _hitDirAngle = Mathf.Atan2(-localDir.x, localDir.z) * Mathf.Rad2Deg;
            _hitDirLeft = DirectionalHitSeconds;
            Quaternion rotation = Quaternion.Euler(0f, 0f, _hitDirAngle);
            if (_hitDirPivot.localRotation != rotation) _hitDirPivot.localRotation = rotation;
            UpdateDirectionalHit(0f);
        }

        private void UpdateDirectionalHit(float delta)
        {
            if (_directionalHitHud == null) return;
            var sim = _player.Sim;
            bool canShow = isActiveAndEnabled && sim != null && sim.Phase == GamePhase.Playing &&
                !_player.SafetyPaused && _appFocused && !_appPaused;
            if (!canShow)
            {
                _hitDirLeft = 0f;
                SetDirectionalHitAlpha(0f);
                return;
            }
            if (_hitDirLeft <= 0f)
            {
                SetDirectionalHitAlpha(0f);
                return;
            }
            _hitDirLeft = Mathf.Max(0f, _hitDirLeft - Mathf.Max(0f, delta));
            float alpha = DirectionalHitPeak * Mathf.Clamp01(_hitDirLeft / DirectionalHitSeconds);
            SetDirectionalHitAlpha(alpha);
        }

        private void SetDirectionalHitAlpha(float alpha)
        {
            if (_directionalHitHud == null) return;
            if (alpha <= 0.005f) alpha = 0f;
            Color core = DirectionalHitCrimson;
            core.a = alpha;
            Color glow = core;
            glow.a = alpha * 0.32f;
            if (_hitDirCore != null) SetColor(_hitDirCore, core);
            if (_hitDirGlow != null) SetColor(_hitDirGlow, glow);
            SetActive(_directionalHitHud.gameObject, alpha > 0.005f);
        }

        private void LateUpdate()
        {
            if (!IsInitialized || _player.Sim == null) return;
            UpdateDamageVignette();
            UpdateDirectionalHit(Time.unscaledDeltaTime);
            ObserveFeedback();
            TickStory();
            _storyReel.Tick(_player,UIFont,Time.unscaledDeltaTime);
            UpdateWeaponPose(true);
            UpdateVisibility();
            if (Time.unscaledTime >= _refreshAt) RefreshNow();
        }

        // Run after the controller's late tracked model pose; this only moves transforms.
        [BeforeRenderOrder(11000)]
        private void BeforeRenderPose()
        {
            if (isActiveAndEnabled && IsInitialized && _player.Sim != null)
                UpdateWeaponPose(false);
        }

        private void UpdateWeaponPose(bool smooth)
        {
            Transform anchor = _player.ActiveWeaponTransform;
            if (anchor == null) anchor = _player.RightController;
            if (anchor == null) return;
            if (_weaponParent != anchor)
            {
                _wrist.transform.SetParent(anchor, false);
                _weaponParent = anchor;
                _poseReady = false;
            }
            Transform head = _player.HeadCamera;
            Transform muzzle = _player.ActiveMuzzlePoint;
            Vector3 origin = muzzle != null ? muzzle.position : anchor.position;
            Vector3 forward = _player.AimPoint - origin;
            // A hit between hand and muzzle can lie behind the muzzle. Never infer GLB +Z.
            if (_player.AimBlocked || !Finite(forward) || forward.sqrMagnitude < 0.0001f)
                forward = muzzle != null ? muzzle.position - anchor.position : Vector3.zero;
            if (!Finite(forward) || forward.sqrMagnitude < 0.0001f)
                forward = _player.RightController != null ? _player.RightController.forward : head.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(head.up, forward);
            if (right.sqrMagnitude < 0.01f) right = Vector3.ProjectOnPlane(head.right, forward);
            right.Normalize();
            Vector3 up = Vector3.Cross(forward, right).normalized;
            Vector3 offset = WeaponOffset(_player.Sim.Equipment);
            Vector3 position = anchor.position + right * offset.x + up * offset.y + forward * offset.z;
            position = ClearSightlines(position, _player.AimBlocked ? head.forward :
                _player.AimPoint - head.position, head);

            Vector3 awayFromHead = position - head.position;
            if (awayFromHead.sqrMagnitude < 0.0001f) return;
            // Compact sight-side ammo badge: keep tightly beside the rear sight without laggy drift.
            Quaternion facing = Quaternion.LookRotation(awayFromHead, head.up);
            _readRotation = facing;
            _poseReady = true;
            _wrist.transform.SetPositionAndRotation(position, _readRotation);
            Vector3 scale = anchor.lossyScale;
            Vector3 localScale = new Vector3(ScaleFor(scale.x), ScaleFor(scale.y), ScaleFor(scale.z));
            if (_wrist.transform.localScale != localScale) _wrist.transform.localScale = localScale;
            UpdateGrenadePose();
        }

        private void UpdateGrenadePose()
        {
            if (_grenadeWrist == null || _player.LeftController == null) return;
            Transform left = _player.LeftController, head = _player.HeadCamera;
            Vector3 position = left.position + left.up * 0.165f - left.right * 0.055f - left.forward * 0.03f;
            Vector3 away = position - head.position;
            if (away.sqrMagnitude < .0001f) return;
            _grenadeWrist.transform.SetPositionAndRotation(position, Quaternion.LookRotation(away, head.up));
        }

        private static float ScaleFor(float parentScale)
        {
            return WeaponUIScale / (Mathf.Abs(parentScale) < 0.00001f ? 1f : parentScale);
        }

        private static Vector3 ClearSightlines(Vector3 position, Vector3 direction, Transform head)
        {
            if (!Finite(direction) || direction.sqrMagnitude < 0.0001f) direction = head.forward;
            direction.Normalize();
            if (Vector3.Dot(direction, head.forward) <= 0) direction = head.forward;
            Vector3 delta = position - head.position;
            float gazeDepth = Vector3.Dot(delta, head.forward), aimDepth = Vector3.Dot(delta, direction);
            // A sphere contains the panel, notice, both eye offsets and any smoothed rotation.
            float margin = 0.21f + Mathf.Max(0, Mathf.Max(gazeDepth, aimDepth)) * 0.04f;
            bool gazeClear = gazeDepth <= 0 || (delta - head.forward * gazeDepth).sqrMagnitude >= margin * margin;
            bool aimClear = aimDepth <= 0 || (delta - direction * aimDepth).sqrMagnitude >= margin * margin;
            if (gazeClear && aimClear) return position;
            // Move perpendicular to BOTH rays, so clearing one can never re-enter the other.
            Vector3 escape = Vector3.Cross(head.forward, direction);
            if (escape.sqrMagnitude < 0.00000001f) escape = -head.up;
            else escape.Normalize();
            float vertical = Vector3.Dot(escape, head.up);
            if (vertical > 0.001f || (Mathf.Abs(vertical) <= 0.001f && Vector3.Dot(escape, head.right) > 0))
                escape = -escape;
            return position + escape * Mathf.Max(0, margin + 0.002f - Vector3.Dot(delta, escape));
        }

        private static Vector3 WeaponOffset(EquipmentType equipment)
        {
            // Mount the compact ammo badge directly beside the outer (right) side of the rear iron sight
            // so it stays locked next to the sights without ever entering the center gaze/aim cone.
            switch (equipment)
            {
                case EquipmentType.Rifle: return new Vector3(0.115f, 0.068f, 0.10f);
                case EquipmentType.MachineGun: return new Vector3(0.125f, 0.072f, 0.08f);
                case EquipmentType.Rocket: return new Vector3(0.155f, 0.068f, 0.08f);
                case EquipmentType.HeavyGun: return new Vector3(0.32f, 0.11f, -0.02f);
                case EquipmentType.Camera: return new Vector3(0.125f, 0.055f, 0.03f);
                case EquipmentType.Pistol:
                case EquipmentType.Grenade: return new Vector3(0.105f, 0.062f, 0.055f);
                default: return new Vector3(0.115f, 0.066f, 0.07f);
            }
        }

        private void UpdateVisibility()
        {
            var sim = _player.Sim;
            if (_visiblePhase != sim.Phase)
            {
                _visiblePhase = sim.Phase;
                VisiblePhase = sim.Phase.ToString();
            }
            bool playing = sim.Phase == GamePhase.Playing;
            SetActive(_menu.gameObject, !playing);
            SetActive(_wrist.gameObject, playing && _weaponParent != null && _weaponParent.gameObject.activeInHierarchy);
            SetActive(_statusHud.gameObject, playing);
            SetActive(_feedback.gameObject, playing && Time.unscaledTime < _toastUntil);
            SetActive(_grenadeWrist.gameObject, playing && _player.LeftController != null &&
                !_player.LeftGrenadeHeld && sim.Equipment != EquipmentType.Grenade &&
                sim.IsWeaponAvailable(EquipmentType.Grenade));
            bool storySafe = playing && !_player.SafetyPaused && _appFocused && !_appPaused && _storyLeft > 0;
            if (storySafe)
            {
                Vector3 fromHead = _story.transform.position - _player.HeadCamera.position;
                Vector3 aim = _player.AimPoint - _player.HeadCamera.position;
                // Hide only while the gun points through the card; looking at it remains possible.
                storySafe = aim.sqrMagnitude < 0.0001f || Vector3.Dot(fromHead, aim) <= 0 ||
                    Vector3.Cross(fromHead, aim.normalized).sqrMagnitude > 0.19f;
            }
            SetActive(_story.gameObject, storySafe);
            UpdateDamageVignette();
            UpdateDirectionalHit(0f);
        }

        private void UpdateDamageVignette()
        {
            if (_damageVignette == null) return;
            var sim = _player.Sim;
            bool canShow = sim != null && sim.Phase == GamePhase.Playing &&
                !_player.SafetyPaused && _appFocused && !_appPaused;
            if (!canShow)
            {
                _damagePulseStartedAt = -DamageFlashSeconds;
                SetDamageVignetteAlpha(0f);
                return;
            }

            float alpha = 0f;
            if (_observed && sim.Health < _healthValue)
                _damagePulseStartedAt = Time.unscaledTime;
            float age = Time.unscaledTime - _damagePulseStartedAt;
            if (age >= 0f && age < DamageFlashSeconds)
            {
                // One smooth 0 -> 0.55 -> 0 damage pulse, completed in 0.45 seconds.
                float pulse = Mathf.Sin(age / DamageFlashSeconds * Mathf.PI);
                alpha = DamageFlashPeak * pulse * pulse;
            }
            if (sim.Health > 0 && sim.Health <= 30)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (Mathf.PI * 2f / 1.2f));
                float heartbeat = Mathf.Lerp(0.08f, 0.24f, wave * wave);
                alpha = Mathf.Max(alpha, heartbeat);
            }
            SetDamageVignetteAlpha(alpha);
        }

        private void SetDamageVignetteAlpha(float alpha)
        {
            if (alpha <= 0.005f) alpha = 0f;
            Color color = DamageCrimson;
            color.a = alpha;
            for (int i = 0; i < _damageEdges.Length; i++) SetColor(_damageEdges[i], color);
            SetActive(_damageVignette.gameObject, alpha > 0.005f);
        }

        public void RefreshNow()
        {
            if (!IsInitialized || _player.Sim == null) return;
            _refreshAt = Time.unscaledTime + TextRefreshSeconds;
            UpdateWeaponPose(false);
            UpdateVisibility();
            var sim = _player.Sim;
            if (sim.Phase == GamePhase.Playing)
            {
                RefreshWeapon(sim);
                SetText(_toast, _notice);
                SetColor(_toast, _noticePriority >= 3 ? Danger : Gold);
                SetText(_storyBody, _storyCopy);
            }
            else RefreshMenu(sim);
        }

        private void RefreshWeapon(GameSimulation sim)
        {
            var weapon = sim.CurrentWeapon;
            var available = sim.AvailableWeapons;
            int slot = Array.IndexOf(available, sim.Equipment);
            bool camera = sim.Equipment == EquipmentType.Camera;
            SetText(_weaponTitle, $"{(camera ? "相机（额外玩法）" : weapon.Name)}  {slot + 1}/{available.Length}");
            bool grenade = sim.Equipment == EquipmentType.Grenade;
            int ammoSize = camera ? 38 : 54;
            if (_ammoText.fontSize != ammoSize) _ammoText.fontSize = ammoSize;
            SetText(_ammoText, camera ? (sim.PhotoLeft > 0 ? "过片" : "就绪") : sim.Ammo.ToString("00"));
            SetColor(_ammoText, !camera && sim.Ammo == 0 ? Danger : Paper);
            SetText(_reserveText, camera ? $"拍摄 {sim.Captures}" : sim.Reserve < 0 ? "备用 无限" : $"备用 {sim.Reserve}");
            SetText(_capacityText, camera ? "无需弹药" : grenade ? "投掷物" : $"容量 {weapon.Capacity}");
            SetText(_healthText, $"生命 {sim.Health}");
            SetBar(_health, sim.Health / 100f);
            SetColor(_health, sim.Health <= 30 ? Danger : Gold);
            float progress = 0;
            string state;
            if (camera)
            {
                progress = 1 - Mathf.Clamp01(sim.PhotoLeft / Mathf.Max(0.01f, GameSimulation.PhotoDelay));
                state = sim.PhotoLeft > 0 ? $"过片中 {sim.PhotoLeft:0.0}秒" : "右扳机拍摄";
            }
            else if (sim.ReloadLeft > 0)
            {
                progress = 1 - Mathf.Clamp01(sim.ReloadLeft / Mathf.Max(0.01f, weapon.ReloadSeconds));
                state = $"装填中 {sim.ReloadLeft:0.0}秒";
            }
            else if (grenade)
                state = sim.Ammo > 0 ? "右扳机投掷 · 无需装填" : "投掷物用尽 · A/X 切换";
            else if (sim.Ammo == 0)
                state = sim.Reserve == 0 ? "弹药用尽 · A/X 切换" : "空弹匣 · 左扳机装填";
            else state = _player.AimBlocked ? "枪口受阻 · 移出掩体" : "左扳机装填 · A/X 切换";
            if (_player.AimBlocked && sim.ReloadLeft <= 0 && (!camera || sim.PhotoLeft <= 0))
                state = camera ? "镜头受阻 · 移出掩体" : grenade ? "投掷受阻 · 移出掩体" : "枪口受阻 · 移出掩体";
            else if (!_player.ReticleVisible && sim.ReloadLeft <= 0)
                state = "准心隐藏 · 右摇杆按下显示";
            SetText(_reloadText, state);
            SetColor(_reloadText, _player.AimBlocked || (!camera && sim.Ammo == 0) ? Danger : Paper);
            SetBar(_reload, progress);
            int remaining = RemainingThreats(sim);
            SetText(_missionText, $"关 {sim.StageIndex + 1:00} · 段 {sim.RouteIndex + 1}/{CampaignRoute.Count} · 余敌 {remaining}");
            SetText(_objectiveText, LiveObjective(sim));
            SetText(_grenadeText, _player.LeftGrenadeHeld
                ? $"手雷 {sim.GrenadeCount:00}\n" + (_player.LeftGrenadeBlocked ? "释放受阻 · 调整左手" : "松手投掷 · 右手可射击")
                : $"手雷 {sim.GrenadeCount:00}\n左握把取雷");
            SetColor(_grenadeText, _player.LeftGrenadeBlocked || sim.GrenadeCount == 0 ? Danger : Paper);
        }

        private void RefreshMenu(GameSimulation sim)
        {
            bool browsing = sim.Phase == GamePhase.Ready || sim.Phase == GamePhase.Paused;
            int selected = Mathf.Clamp(browsing ? _player.SelectedMission : sim.StageIndex, 0, GameSimulation.Stages.Length - 1);
            int unlocked = Mathf.Clamp(sim.UnlockedStage, 0, GameSimulation.Stages.Length - 1);
            StageSpec stage = GameSimulation.Stages[selected];
            SetActive(_missionChoices.gameObject, browsing);
            SetText(_eyebrow, $"第 {stage.Chapter + 1} 章 · {stage.Label}    已解锁 {unlocked + 1}/{GameSimulation.Stages.Length} 关");
            SetText(_missionHeader, $"任务 {selected + 1:00}/{GameSimulation.Stages.Length} · {stage.Name}");
            string safety = _player.SafetyMessage, action = "";
            string footer = "长按 B/Y 1.2秒返回主菜单 · 保留进度";
            Color safetyColor = Danger;
            Vector2 bodySize = new Vector2(856, browsing ? 178 : 264);
            Vector2 bodyPosition = new Vector2(0, browsing ? 97 : 140);
            if (_body.rectTransform.sizeDelta != bodySize) _body.rectTransform.sizeDelta = bodySize;
            if (_body.rectTransform.anchoredPosition != bodyPosition) _body.rectTransform.anchoredPosition = bodyPosition;
            if (browsing)
            {
                for (int i = 0; i < _missionNumbers.Length; i++)
                {
                    bool locked = i > unlocked;
                    SetText(_missionNumbers[i], locked ? $"{i + 1:00} 锁" : $"{i + 1:00}");
                    SetColor(_missionNumbers[i], i == selected ? Ink : locked ? Muted : Paper);
                    SetColor(_missionPlates[i], i == selected ? Gold : Ink);
                }
                SetText(_body, $"{ChapterStories[stage.Chapter]}\n{MissionPreludes[selected]}\n目标：{stage.Objective}");
            }
            var currentBeat = CampaignRoute.Get(sim.StageIndex, sim.RouteIndex);
            string journal = sim.Phase == GamePhase.Ready
                ? $"起点：{CampaignRoute.Get(selected, 0).Place}\n{CampaignRoute.Get(selected, 0).Action}\n{ObjectiveHint(stage.ObjectiveKind)} · 本关 {CampaignRoute.Count} 段"
                : CurrentJournal(sim);
            switch (sim.Phase)
            {
                case GamePhase.Ready:
                    SetText(_title, "血战上海滩 · 华成龙");
                    string saveStatus = !_player.HasCheckpoint ? "选择已解锁任务开始 · 进入关卡时保存检查点"
                        : sim.CompletedCampaign ? "通关记录已保存 · 可重玩已解锁任务"
                        : "存档已就绪 · 恢复到最近保存的任务起点，不是战斗现场";
                    SetText(_stats, $"{saveStatus}\n{CampaignProgress(sim)}");
                    action = _player.HasCheckpoint
                        ? sim.CompletedCampaign
                            ? "未选关时 A/X：查看战役结算\n左摇杆左右选关后 A/X：重玩所选任务"
                            : "未选关时 A/X：恢复存档\n左摇杆左右选关后 A/X：从所选关起点开始"
                        : "左摇杆左右：选择已解锁任务\nA/X：开始所选任务";
                    footer = "右扳机射击 · 左扳机装填 · 左握把取雷/松手投掷\nA/X 或右摇杆上下切装备 · 右摇杆左右调准心\n战斗中按右摇杆：准心开关 · 左摇杆左右转身 · B/Y 暂停/长按菜单";
                    break;
                case GamePhase.Paused:
                    SetText(_title, "暂停 · 行动记录");
                    SetText(_stats, $"当前：第 {sim.StageIndex + 1:00} 关 · {LiveObjective(sim)} · 剩余威胁 {RemainingThreats(sim)}\n{ResultLine(sim)}");
                    action = "B/Y 短按：继续当前战斗\n左摇杆选关 · A/X：从所选任务起点开始";
                    footer = "行程与环境声已暂停 · B/Y 继续\n检查点保存任务起点 · 长按 B/Y 1.2秒回主菜单，保留进度\n按下右摇杆：额外相机 " + (_player.LegacyCameraEnabled ? "开" : "关") + "（非原作）";
                    if (string.IsNullOrEmpty(safety))
                    {
                        safety = "切换任务会放弃本关战斗现场，已解锁任务保留。";
                        safetyColor = Muted;
                    }
                    break;
                case GamePhase.Transition:
                    int next = Mathf.Min(sim.StageIndex + 1, GameSimulation.Stages.Length - 1);
                    var nextStage = GameSimulation.Stages[next];
                    SetText(_title, sim.CurrentStage.Chapter != nextStage.Chapter ? "本章告一段落" : "此路已通");
                    SetText(_body, $"{currentBeat.After}\n\n下一任务：{next + 1:00} · {nextStage.Name}\n{MissionPreludes[next]}");
                    journal = $"下一站：{CampaignRoute.Get(next, 0).Place}\n{CampaignRoute.Get(next, 0).Action}\n进入下一关时保存新的任务起点。";
                    SetText(_stats, $"{CampaignProgress(sim)}\n{ResultLine(sim)}");
                    action = $"前往下一任务 {sim.TransitionLeft:0.0}秒\nB/Y 暂停阅读 · 后续站点保留这段行程";
                    break;
                case GamePhase.Won:
                    SetText(_title, "终章 · 枪声落定");
                    SetText(_body, "司令部扑空，追击并未结束。华成龙转赴私人官邸，突破服部千军的最后护卫。\n\n" +
                        "长谷川清假意求饶，随后突然拔枪。最后的决斗结束，这场上海行动至此落幕。");
                    journal = (sim.CompletedCampaign ? $"四章 · {GameSimulation.Stages.Length} 关行动已完成。\n" : "最终任务已完成；其余任务可在主菜单补完。\n") +
                        "这是一段虚构冒险，不是历史事件的实录。\n文案与音景为本作重新创作，未使用原版台词或录音。";
                    SetText(_stats, $"{CampaignProgress(sim)}\n{ResultLine(sim)}");
                    action = "A/X：开始新战役\n长按 B/Y：返回主菜单，保留进度";
                    footer = "新战役会重新计算进度与成绩；返回主菜单可保留本次记录。\n从求救电报到银行、捐款与营救，再到桥头、俱乐部与最后的追击。";
                    break;
                case GamePhase.Lost:
                    SetText(_title, "任务失败");
                    SetText(_body, $"{(string.IsNullOrEmpty(sim.FailureReason) ? "本次行动未能完成。" : sim.FailureReason)}\n\n{MissionPreludes[sim.StageIndex]}\n从本关起点重试；已解锁任务保留。");
                    SetText(_stats, $"{CampaignProgress(sim)}\n{ResultLine(sim)}");
                    action = "A/X：重试本关\n长按 B/Y：返回主菜单，保留进度";
                    break;
            }
            if (!string.IsNullOrEmpty(_player.SafetyMessage) || _player.SafetyPaused)
                action = sim.Phase == GamePhase.Paused
                    ? "恢复头显与双手柄追踪，先松开所有按键\n就绪后按 B/Y 继续，或 A/X 开始所选任务"
                    : "恢复头显与双手柄追踪，先松开所有按键\n就绪后再按 A/X";
            SetText(_action, action);
            SetText(_safety, safety);
            SetColor(_safety, safetyColor);
            SetText(_footer, footer);
            SetText(_journal, journal);
        }

        private string CurrentJournal(GameSimulation sim)
        {
            var beat = CampaignRoute.Get(sim.StageIndex, sim.RouteIndex);
            if (_routeFinished)
                return $"已通过：{beat.Place}\n{beat.After}\nB/Y 继续行程，或选关后从任务起点开始。";
            string previous = string.IsNullOrEmpty(_consequence) ? "" : "\n" + _consequence;
            return $"进行中：关 {sim.StageIndex + 1:00} · 段 {sim.RouteIndex + 1}/{CampaignRoute.Count} · {beat.Place}\n{beat.Action}{previous}";
        }

        private static string ObjectiveHint(ObjectiveKind kind)
        {
            switch (kind)
            {
                case ObjectiveKind.Defend: return "守住阵地并清除敌人";
                case ObjectiveKind.Rescue: return "保护平民，不要误伤";
                case ObjectiveKind.Demolish: return "摧毁目标并清除敌人";
                default: return "清除本关全部敌人";
            }
        }

        private static string LiveObjective(GameSimulation sim)
        {
            if (CampaignRoute.Has(sim.StageIndex, sim.RouteIndex, RouteFeature.Hostage | RouteFeature.Civilian) &&
                sim.EscortProgress < 1)
                return $"护送 {Mathf.RoundToInt(sim.EscortProgress * 100)}% · 平民生命 {sim.ObjectiveHealth}";
            if (CampaignRoute.Has(sim.StageIndex, sim.RouteIndex, RouteFeature.Supply | RouteFeature.Mount) && !sim.SupplyCollected)
                return CampaignRoute.Has(sim.StageIndex, sim.RouteIndex, RouteFeature.Mount) ? "夺下阵地 · 开箱领取机枪" : "补给：开箱后再射击领取";
            if (sim.ObjectiveComplete)
                return RemainingThreats(sim) > 0 ? "目标完成 · 清除剩余威胁" : "目标完成 · 等待转场";
            int progress = Mathf.RoundToInt(Mathf.Clamp01(sim.ObjectiveProgress) * 100);
            switch (sim.CurrentStage.ObjectiveKind)
            {
                case ObjectiveKind.Defend: return $"守卫 {progress}%";
                case ObjectiveKind.Rescue: return $"护送 {progress}% · 平民生命 {sim.ObjectiveHealth}";
                case ObjectiveKind.Demolish: return $"摧毁 {progress}% · 目标耐久 {sim.ObjectiveHealth}";
                default: return $"清场 {progress}%";
            }
        }

        private static int RemainingThreats(GameSimulation sim)
        {
            int cleared = 0;
            foreach (var enemy in sim.Enemies) if (enemy.Removed) cleared++;
            return Mathf.Max(0, sim.CurrentStage.Count - cleared);
        }

        private static string CampaignProgress(GameSimulation sim)
        {
            var checkpoint = sim.CreateCheckpoint();
            return $"已完成任务清除 {checkpoint.Kills + checkpoint.Captures}/{GameSimulation.TotalEnemies}";
        }

        private static string ResultLine(GameSimulation sim)
        {
            int accuracy = sim.Shots == 0 ? 0 : Mathf.RoundToInt(100f * sim.Hits / sim.Shots);
            string photos = sim.Captures > 0 ? $" · 拍摄 {sim.Captures}" : "";
            return $"分数 {sim.Score} · 击倒 {sim.Kills}{photos} · 命中率 {accuracy}%";
        }

        private void ObserveFeedback()
        {
            var sim = _player.Sim;
            bool newMission = sim.StageIndex != _stage || sim.Elapsed < _elapsed || sim.StageTime < _stageTime;
            bool changedPhase = sim.Phase != _phase;
            ObserveStory(sim, newMission, changedPhase);
            if (sim.Phase == GamePhase.Ready || sim.Phase == GamePhase.Paused)
            {
                _toastUntil = 0;
                if (changedPhase) _audio.Stop();
                if (sim.Phase == GamePhase.Ready) _noticedBoss = null;
            }
            else if (_observed)
            {
                if (newMission)
                {
                    _toastUntil = _warningAt = 0;
                    _noticedBoss = null;
                    _audio.Stop();
                    if (sim.Phase == GamePhase.Playing) Notice(sim.CurrentStage.Name + " · 任务开始", 2);
                }
                else
                {
                    int independentThrows = Mathf.Max(0, sim.GrenadeThrows - _grenadeThrows);
                    if (independentThrows > 0) Play(Sound.Throw);
                    if (sim.Shots - _shots > independentThrows) Play(ShotSound(sim.Equipment));
                    if (sim.Photos > _photos) Play(Sound.Shutter);
                    if (sim.Kills > _kills) Notice("目标已击倒", 1);
                    else if (sim.Hits > _hits) Notice("命中", 0);
                    if (sim.Captures > _captures) Notice("拍摄完成", 1, Sound.Confirm);
                    if (sim.Equipment != _equipment) Notice(sim.CurrentWeapon.Name + " · 已装备", 1, Sound.Confirm);
                    if (sim.Equipment == _equipment)
                    {
                        if (sim.ReloadLeft > 0 && _reloadLeft <= 0) Play(Sound.ReloadStart);
                        if (_reloadLeft > 0 && sim.ReloadLeft <= 0 && sim.Ammo > _ammo)
                            Notice("装填完成", 1, Sound.ReloadEnd);
                    }
                    if (sim.Health < _healthValue)
                        Notice(sim.Health <= 30 ? "生命偏低 · 寻找掩护" : "受到攻击 · 蹲下避弹", 4, Sound.Danger);
                }
                if (changedPhase)
                {
                    if (sim.Phase == GamePhase.Won) _audio.Stop();
                    else if (sim.Phase == GamePhase.Lost) Play(Sound.Defeat);
                    else if (sim.Phase == GamePhase.Playing && _phase == GamePhase.Ready && !newMission)
                        Notice(sim.CurrentStage.Name + " · 任务开始", 2);
                }
                if (sim.Phase == GamePhase.Playing) ObserveBoss(sim);
                if (sim.Phase == GamePhase.Playing && Time.unscaledTime >= _warningAt)
                {
                    foreach (var enemy in sim.Enemies)
                    {
                        if (!enemy.IsPresent || !enemy.HasLineOfSight || enemy.Warning < 0.5f) continue;
                        string warning = enemy.Role == EnemyRole.Grenadier || enemy.Role == EnemyRole.Tank
                            ? "爆炸威胁 · 注意掩护"
                            : enemy.Role == EnemyRole.Ronin || enemy.Role == EnemyRole.Suicide
                                ? "敌人逼近 · 优先阻止" : "敌人瞄准 · 蹲下避弹";
                        Notice(warning, 3, Sound.Danger);
                        _warningAt = Time.unscaledTime + 2.4f;
                        break;
                    }
                }
            }
            _observed = true;
            _shots = sim.Shots; _photos = sim.Photos; _hits = sim.Hits; _kills = sim.Kills;
            _grenadeThrows = sim.GrenadeThrows;
            _captures = sim.Captures; _healthValue = sim.Health; _ammo = sim.Ammo;
            _stage = sim.StageIndex; _stageTime = sim.StageTime; _elapsed = sim.Elapsed;
            _equipment = sim.Equipment; _reloadLeft = sim.ReloadLeft; _phase = sim.Phase;
            _route = sim.RouteIndex; _escort = sim.EscortProgress; _supplyCollected = sim.SupplyCollected;
        }

        private void ObserveStory(GameSimulation sim, bool newMission, bool changedPhase)
        {
            bool enter = sim.Phase == GamePhase.Playing && (!_observed || newMission ||
                sim.RouteIndex != _route || changedPhase && (_phase == GamePhase.Ready ||
                _phase == GamePhase.Lost || _phase == GamePhase.Won));
            if (enter)
            {
                bool fromPreviousMission = _observed && newMission && _routeFinished && sim.StageIndex == _stage + 1;
                _consequence = sim.RouteIndex > 0 ? CampaignRoute.Get(sim.StageIndex, sim.RouteIndex - 1).After :
                    fromPreviousMission ? CampaignRoute.Get(_stage, CampaignRoute.Count - 1).After : "";
                _routeFinished = false;
                var beat = CampaignRoute.Get(sim.StageIndex, sim.RouteIndex);
                string prelude = sim.RouteIndex == 0 ? MissionPreludes[sim.StageIndex] + "\n" : "";
                _storyCopy = (string.IsNullOrEmpty(_consequence) ? "" : _consequence + "\n") +
                    prelude + beat.Place + "：" + beat.Action;
                SetText(_storyHeading, $"华成龙 · {sim.CurrentStage.Label} · {sim.CurrentStage.Name}");
                SetText(_storyBody, _storyCopy);
                _storyLeft = 18f;
                Transform head = _player.HeadCamera;
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
                Vector3 position = head.position + forward * 1.55f - Vector3.Cross(Vector3.up, forward) * 0.78f - Vector3.up * 0.24f;
                _story.transform.SetPositionAndRotation(position, Quaternion.LookRotation(position - head.position, Vector3.up));
                _storyAudio.EnterRoute(sim.StageIndex, sim.RouteIndex, head.position);
                if (!newMission && _observed && sim.RouteIndex == _route + 1 && _escort < 1 &&
                    CampaignRoute.Has(sim.StageIndex, _route, RouteFeature.Hostage))
                    _storyAudio.PlayCue(ShanghaiStoryAudio.Cue.Rescue);
            }
            else if (sim.Phase == GamePhase.Playing && _observed)
            {
                if (sim.Shots > _shots || sim.Photos > _photos || sim.Health < _healthValue) DismissStory();
                if (sim.EscortProgress >= 1 && _escort < 1 &&
                    CampaignRoute.Has(sim.StageIndex, sim.RouteIndex, RouteFeature.Civilian | RouteFeature.Hostage))
                {
                    Notice("平民已撤离", 2);
                    _storyAudio.PlayCue(ShanghaiStoryAudio.Cue.Rescue);
                }
                if (sim.SupplyCollected && !_supplyCollected)
                {
                    Notice("补给已领取 · A/X 查看装备", 2);
                    _storyAudio.PlayCue(ShanghaiStoryAudio.Cue.Supply);
                }
            }
            if ((sim.Phase == GamePhase.Transition || sim.Phase == GamePhase.Won) && !_routeFinished)
            {
                _routeFinished = true;
                int finishedRoute = sim.Phase == GamePhase.Won ? CampaignRoute.Count - 1 : sim.RouteIndex;
                _storyCopy = _consequence = CampaignRoute.Get(sim.StageIndex, finishedRoute).After;
                _storyAudio.PlayCue(sim.Phase == GamePhase.Won ? ShanghaiStoryAudio.Cue.Ending :
                    sim.StageIndex == 0 ? ShanghaiStoryAudio.Cue.Telegraph : ShanghaiStoryAudio.Cue.Complete);
            }
            if (sim.Phase == GamePhase.Ready)
            {
                DismissStory();
                _consequence = "";
                _routeFinished = false;
            }
        }

        public void DismissStory()
        {
            _storyLeft = 0;
            if (_story != null) SetActive(_story.gameObject, false);
        }

        private void TickStory()
        {
            var sim = _player.Sim;
            bool frozen = !_appFocused || _appPaused || _player.SafetyPaused ||
                sim.Phase == GamePhase.Paused || sim.Phase == GamePhase.Ready;
            if (!frozen && sim.Phase == GamePhase.Playing)
                _storyLeft = Mathf.Max(0, _storyLeft - Time.unscaledDeltaTime);
            bool combat = sim.Cooldown > 0 || sim.ReloadLeft > 0 || Time.unscaledTime < _warningAt;
            _storyAudio.Tick(frozen, sim.Phase == GamePhase.Playing || sim.Phase == GamePhase.Transition,
                combat, Time.unscaledDeltaTime);
        }

        private void ObserveBoss(GameSimulation sim)
        {
            foreach (var enemy in sim.Enemies)
            {
                if (!enemy.IsPresent || string.IsNullOrEmpty(enemy.DisplayName)) continue;
                bool important = enemy.Role == EnemyRole.Boss || enemy.Role == EnemyRole.Officer || enemy.IsVehicle ||
                    enemy.Encounter == EnemyEncounter.SwordMaster || enemy.Encounter == EnemyEncounter.Ito;
                if (!important) continue;
                bool recovering = enemy.PhaseLeft > 0;
                if (_noticedBoss != enemy || _bossPhase != enemy.BossPhase || _bossRecovering != recovering)
                {
                    string state = recovering ? "暂不可伤 · 保持警惕" : "重点目标出现";
                    bool duel = enemy.Encounter == EnemyEncounter.Hasegawa && !recovering;
                    if (duel) state = "拔枪窗口 · 立即射击";
                    else if (_noticedBoss == enemy && !recovering) state = "再次交战";
                    Notice(enemy.DisplayName + " · " + state, duel ? 4 : 2, duel ? Sound.Danger : Sound.Stage);
                    _noticedBoss = enemy;
                    _bossPhase = enemy.BossPhase;
                    _bossRecovering = recovering;
                    _warningAt = Mathf.Max(_warningAt, Time.unscaledTime + 1f);
                }
                break;
            }
        }

        private void Notice(string text, int priority, Sound? sound = null)
        {
            if (Time.unscaledTime < _toastUntil && priority < _noticePriority) return;
            _notice = text;
            _noticePriority = priority;
            _toastUntil = Time.unscaledTime + (priority >= 2 ? 2f : 1.1f);
            if (sound.HasValue) Play(sound.Value);
        }

        public void PlayExplosion() => Play(Sound.Explosion, 1.0f);
        public void PlayHeadshot() => Play(Sound.Headshot, 0.92f);
        public void PlayHit() => Play(Sound.Hit, 0.65f);
        public void PlayShell() => Play(Sound.Shell, 0.38f);
        public void NotifyHeadshotKill() => Notice("爆头击倒！", 2);

        private void Play(Sound sound, float scale = -1f)
        {
            if (_audio != null && _sounds != null && _appFocused && !_appPaused && !_player.SafetyPaused)
            {
                float vol = scale >= 0f ? scale : (sound == Sound.Danger || sound == Sound.Explosion ? 1f : 0.85f);
                _audio.PlayOneShot(_sounds[(int)sound], vol);
            }
        }

        private static string AudioResourceName(Sound kind)
        {
            switch (kind)
            {
                case Sound.Shot: return "sfx_shot";
                case Sound.Pistol: return "sfx_pistol";
                case Sound.Rifle: return "sfx_rifle";
                case Sound.Heavy: return "sfx_heavy";
                case Sound.Rocket: return "sfx_rocket";
                case Sound.Throw: return "sfx_throw";
                case Sound.Shutter: return "sfx_shutter";
                case Sound.ReloadStart: return "sfx_reload_start";
                case Sound.ReloadEnd: return "sfx_reload_end";
                case Sound.Confirm: return "sfx_confirm";
                case Sound.Danger: return "sfx_danger";
                case Sound.Stage: return "sfx_stage";
                case Sound.Victory: return "sfx_victory";
                case Sound.Defeat: return "sfx_defeat";
                case Sound.Explosion: return "sfx_explosion";
                case Sound.Headshot: return "sfx_headshot";
                case Sound.Hit: return "sfx_hit";
                case Sound.Shell: return "sfx_shell";
                default: return "sfx_confirm";
            }
        }

        private static Sound ShotSound(EquipmentType equipment)
        {
            switch (equipment)
            {
                case EquipmentType.Pistol: return Sound.Pistol;
                case EquipmentType.Rifle: return Sound.Rifle;
                case EquipmentType.HeavyGun: return Sound.Heavy;
                case EquipmentType.Rocket: return Sound.Rocket;
                case EquipmentType.Grenade: return Sound.Throw;
                default: return Sound.Shot;
            }
        }

        private Canvas CanvasAt(string name, Transform parent, Vector3 position, Vector2 size, float scale)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;
            go.GetComponent<RectTransform>().sizeDelta = size;
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = _player.HeadCamera.GetComponent<Camera>();
            return canvas;
        }

        private Image Panel(Transform parent, string name, Vector2 size, Vector2 position, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.rectTransform.sizeDelta = size;
            image.rectTransform.anchoredPosition = position;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Image Bar(Transform parent, string name, float width, float height, Vector2 left, Color color)
        {
            var bar = Panel(parent, name, new Vector2(width, height), Vector2.zero, color);
            bar.rectTransform.pivot = new Vector2(0, 0.5f);
            bar.rectTransform.anchoredPosition = left;
            return bar;
        }

        private Text Label(Transform parent, string name, Vector2 size, Vector2 position, int fontSize, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.rectTransform.sizeDelta = size;
            text.rectTransform.anchoredPosition = position;
            text.font = UIFont;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target.activeSelf != active) target.SetActive(active);
        }

        private static void SetText(Text target, string value)
        {
            if (target.text != value) target.text = value;
        }

        private static void SetColor(Graphic target, Color color)
        {
            if (target.color != color) target.color = color;
        }

        private static void SetBar(Image target, float fraction)
        {
            // Scaling a fixed quad does not regenerate its vertices.
            Vector3 scale = new Vector3(Mathf.Clamp01(fraction), 1, 1);
            if (target.rectTransform.localScale != scale) target.rectTransform.localScale = scale;
        }

        private static bool Finite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        }

        private static float Pulse(float t, float start, float decay)
        {
            float age = t - start;
            return age < 0 ? 0 : (1 - Mathf.Exp(-age * 1800)) * Mathf.Exp(-age * decay);
        }

        private static AudioClip MakeSound(Sound kind)
        {
            const int rate = 22050;
            bool shot = kind <= Sound.Heavy;
            bool melody = kind == Sound.Stage || kind == Sound.Victory || kind == Sound.Defeat;
            float duration = melody ? 0.72f : kind == Sound.Rocket ? 0.65f : shot ? 0.30f : 0.38f;
            var samples = new float[Mathf.CeilToInt(rate * duration)];
            var random = new System.Random(1937 + (int)kind);
            float low = 0, previous = 0, dc = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)random.NextDouble() * 2 - 1;
                low += 0.18f * (noise - low);
                float sample;
                if (shot)
                {
                    float weight = kind == Sound.Rifle ? 1.18f : kind == Sound.Heavy ? 1.35f : 1f;
                    float frequency = kind == Sound.Pistol ? 155 : kind == Sound.Heavy ? 78 : 110;
                    float body = Mathf.Sin(2 * Mathf.PI * (frequency * t - 100 * t * t));
                    sample = (noise - low) * Pulse(t, 0, 145) * 0.65f +
                        (body * 0.65f + low * 0.8f) * Pulse(t, 0.002f, 32 / weight) +
                        low * (Pulse(t, 0.045f, 48) + Pulse(t, 0.085f, 42) * 0.35f) * 0.35f;
                }
                else if (kind == Sound.Rocket || kind == Sound.Throw)
                    sample = low * Pulse(t, 0, kind == Sound.Rocket ? 7 : 22) * 1.3f;
                else if (kind == Sound.Shutter || kind == Sound.ReloadStart || kind == Sound.ReloadEnd)
                {
                    float delay = kind == Sound.ReloadStart ? 0.18f : kind == Sound.ReloadEnd ? 0.065f : 0.095f;
                    float clicks = Pulse(t, 0, 140) + Pulse(t, delay, 100) * 0.8f;
                    sample = (noise * 0.50f + Mathf.Sin(2 * Mathf.PI * 1250 * t) * 0.16f) * clicks +
                        low * Pulse(t, 0.025f, 24) * 0.28f;
                }
                else if (melody)
                {
                    sample = 0;
                    for (int note = 0; note < 3; note++)
                    {
                        float age = t - note * 0.16f;
                        if (age < 0) continue;
                        float frequency = kind == Sound.Defeat ? 330 - note * 55 : 440 * Mathf.Pow(1.25f, note);
                        sample += Mathf.Sin(2 * Mathf.PI * frequency * age) * Pulse(age, 0, 9) * 0.18f;
                    }
                }
                else
                {
                    float frequency = kind == Sound.Danger ? 310 : 720;
                    sample = Mathf.Sin(2 * Mathf.PI * frequency * t) *
                        (Pulse(t, 0, 28) + Pulse(t, 0.13f, 30) * 0.65f) * 0.30f;
                }
                // Remove DC and fade both endpoints; short mechanical tails avoid a harsh buzz.
                dc = sample - previous + 0.995f * dc;
                previous = sample;
                float fade = Mathf.Clamp01(t / 0.001f) * Mathf.Clamp01((duration - t) / 0.025f);
                samples[i] = Mathf.Clamp(dc * fade, -0.9f, 0.9f);
            }
            var clip = AudioClip.Create("Shanghai Feedback " + kind, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            _player?.CancelPendingThrowForLifecycle();
            if (_menu != null) Destroy(_menu.gameObject);
            if (_wrist != null) Destroy(_wrist.gameObject);
            if (_statusHud != null) Destroy(_statusHud.gameObject);
            if (_grenadeWrist != null) Destroy(_grenadeWrist.gameObject);
            if (_damageVignette != null) Destroy(_damageVignette.gameObject);
            if (_directionalHitHud != null) Destroy(_directionalHitHud.gameObject);
            if (_hitDirCoreSprite != null) Destroy(_hitDirCoreSprite);
            if (_hitDirGlowSprite != null) Destroy(_hitDirGlowSprite);
            if (_hitDirCoreTexture != null) Destroy(_hitDirCoreTexture);
            if (_hitDirGlowTexture != null) Destroy(_hitDirGlowTexture);
            if (_story != null) Destroy(_story.gameObject);
            if (_audio != null) Destroy(_audio);
            _storyAudio?.Dispose();
            if (_storyReel) Destroy(_storyReel);
            if (_sounds == null) return;
            for (int i = 0; i < _sounds.Length; i++)
                if (_sounds[i] != null && (_ownedSounds == null || i >= _ownedSounds.Length || _ownedSounds[i]))
                    Destroy(_sounds[i]);
        }
    }
}
