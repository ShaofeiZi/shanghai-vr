using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ShanghaiVR
{
    /// <summary>Weapon-space status and controller-operated campaign menus.</summary>
    public class ShanghaiVRHud : MonoBehaviour
    {
        private const float TextRefreshSeconds = 0.1f;
        private const float WeaponUIScale = 0.00048f;
        private const float StatusUIScale = 0.00066f;
        private const float HealthBarWidth = 176f;
        private const float ReloadBarWidth = 224f;
        private static readonly Color PlaqueSolidInk = new Color(0.052f, 0.058f, 0.066f, 0.96f);
        private const float DamageFlashSeconds = 0.45f;
        private const float DamageFlashPeak = 0.55f;
        private const float DirectionalHitSeconds = 0.72f;
        private const float DirectionalHitPeak = 0.85f;
        private const float MenuFadeInSeconds = 0.22f;
        private const float MenuFadeOutSeconds = 0.18f;
        private const float ActiveAlphaFloor = 0.04f;
        private const float SelectPulseSeconds = 0.18f;
        private const float SelectPeakScale = 1.035f;
        private const float StoryDelaySeconds = 0.08f;
        private const float StoryFadeInSeconds = 0.24f;
        private const float StoryFadeOutSeconds = 0.22f;
        private const float NoticeFadeOutSeconds = 0.22f;
        private const float SettlementDuration = 0.78f;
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
        private static readonly Color GoldHighlight = new Color(0.95f, 0.78f, 0.44f, 1f);
        private static readonly Color Muted = new Color(0.62f, 0.67f, 0.68f);
        private static readonly Color Danger = new Color(0.95f, 0.36f, 0.22f);
        private static readonly Color Track = new Color(0.16f, 0.19f, 0.21f, 0.85f);
        private static readonly Color DamageCrimson = new Color(0.76f, 0.018f, 0.035f, 0f);
        private static readonly Color DirectionalHitCrimson = new Color(0.94f, 0.025f, 0.055f, 0f);
        private VRPlayerController _player;
        // Keep the legacy field for scene checks; it now denotes the compact sight-side ammo display.
        private Canvas _menu, _wrist, _statusHud, _feedback, _story;
        private CanvasGroup _menuGroup, _storyGroup, _feedbackGroup;
        private Material _menuMaterial;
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
        private Transform _cheatRoot;
        private Text _cheatHeader;
        private Text[] _cheatLabels;
        private readonly string[] _cheatItems = new string[6];
        private Image[] _cheatPlates;
        private Image _actionPlate;
        private Image _health, _reload, _weaponFrame;
        private GameObject _menuQuitHoldRoot, _statusQuitHoldRoot;
        private Image _menuQuitHoldBar, _statusQuitHoldBar;
        private MenuPage _lastMenuPage = MenuPage.Home;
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
        private int _grenadeThrows, _squadIndex, _interrupts, _multiKillBlasts, _precisionRefunds, _carBlastEvents, _carBlastPendingCount;
        private int _noticePriority;
        private string _notice = "";
        private string _consequence = "", _storyCopy = "";
        private int _route;
        private float _storyLeft, _escort;
        private bool _supplyCollected, _routeFinished, _officerRallyNoticed, _officerRallying, _officerRallyBrokenNoticed, _twoHandNoticed, _carBlastPendingToast, _stage7EscortBrokenNoticed, _stage7EscortPendingToast, _appFocused = true, _appPaused;
        private EquipmentType _equipment;
        private GamePhase _phase = GamePhase.Ready;
        private GamePhase _menuAnimPhase = (GamePhase)(-1);
        private bool _menuTargetVisible;
        private float _menuAlpha;
        private int _menuTransitionCount;
        private int _lastSelectedMission = -1, _lastCheatCursor = -1;
        private float _missionPulseLeft, _cheatPulseLeft;
        private float _storyAge, _storyFadeOutLeft, _storyFadeOutStartAlpha;
        private bool _storyDismissing;
        private float _settlementElapsed;
        private bool _settlementActive;
        private int _settleTargetScore, _settleTargetKills, _settleTargetCaptures, _settleTargetAccuracy, _settleTargetRefunds, _settleTargetInterrupts, _settleTargetMultiKills;
        private string _settleStatsPrefix = "";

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
        public float MenuAlpha => _menu != null && _menu.gameObject.activeSelf && _menuGroup != null ? _menuGroup.alpha : 0f;
        public bool MenuCanvasActive => _menu != null && _menu.gameObject.activeSelf;
        public int MenuTransitionCount => _menuTransitionCount;
        public float StoryAlpha => _story != null && _story.gameObject.activeSelf && _storyGroup != null ? _storyGroup.alpha : 0f;
        public float SettlementProgress => !_settlementActive ? 1f : Mathf.Clamp01(_settlementElapsed / SettlementDuration);
        public string VisibleStatsText => _stats != null ? _stats.text : "";
        public float SelectedPlateScale { get; private set; } = 1f;

        private void Start() => InitializeUI();

        private void OnEnable() => Application.onBeforeRender += BeforeRenderPose;

        private void OnDisable()
        {
            Application.onBeforeRender -= BeforeRenderPose;
            _player?.CancelPendingThrowForLifecycle();
            if (_audio != null) _audio.Stop();
            _storyAudio?.SetPaused(true);
            _storyReel?.HideImmediate();
            ResetPresentationState(true);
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
            _storyReel?.HideImmediate();
            if (_damageVignette != null) SetActive(_damageVignette.gameObject, false);
            _hitDirLeft = 0f;
            SetDirectionalHitAlpha(0f);
            ResetPresentationState(false);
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
            _menuGroup = _menu.gameObject.AddComponent<CanvasGroup>();
            _menuGroup.interactable = false;
            _menuGroup.blocksRaycasts = false;
            _menuGroup.alpha = ActiveAlphaFloor;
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
            _cheatRoot = new GameObject("Menu Options Panel", typeof(RectTransform)).transform;
            _cheatRoot.SetParent(_menu.transform, false);
            _cheatHeader = Label(_cheatRoot, "Menu Options Header", new Vector2(856, 28), new Vector2(0, 244), 20, Gold);
            _cheatPlates = new Image[6];
            _cheatLabels = new Text[6];
            for (int i = 0; i < 6; i++)
            {
                Vector2 pos = new Vector2(0, 186 - i * 68);
                _cheatPlates[i] = Panel(_cheatRoot, "Menu Option Plate " + i, new Vector2(780, 54), pos, Track);
                _cheatLabels[i] = Label(_cheatRoot, "Menu Option Label " + i, new Vector2(752, 50), pos, 24, Paper);
            }
            SetActive(_cheatRoot.gameObject, false);
            _stats = Label(_menu.transform, "Results and Checkpoint", new Vector2(856, 64), new Vector2(0, -210), 20, Muted);
            _safety = Label(_menu.transform, "Safety", new Vector2(856, 44), new Vector2(0, -234), 20, Danger);
            _actionPlate = Panel(_menu.transform, "Action Plate", new Vector2(856, 76), new Vector2(0, -280),
                new Color(0.21f, 0.17f, 0.10f));
            _action = Label(_menu.transform, "Controller Shortcut", new Vector2(840, 74), new Vector2(0, -280), 24, Gold);
            _footer = Label(_menu.transform, "Controls", new Vector2(856, 90), new Vector2(0, -366), 19, Muted);
            _menuQuitHoldRoot = new GameObject("Menu Quit Hold Progress", typeof(RectTransform));
            _menuQuitHoldRoot.transform.SetParent(_menu.transform, false);
            var menuHoldRect = (RectTransform)_menuQuitHoldRoot.transform;
            menuHoldRect.sizeDelta = new Vector2(856f, 8f);
            menuHoldRect.anchoredPosition = new Vector2(0f, -431f);
            Panel(_menuQuitHoldRoot.transform, "Menu Quit Hold Track", new Vector2(856f, 8f), Vector2.zero, Track);
            _menuQuitHoldBar = Bar(_menuQuitHoldRoot.transform, "Menu Quit Hold Bar", 856f, 8f, new Vector2(-428f, 0f), Gold);
            SetBar(_menuQuitHoldBar, 0f);
            SetActive(_menuQuitHoldRoot, false);
            if (_menuMaterial == null && Graphic.defaultGraphicMaterial != null)
            {
                _menuMaterial = new Material(Graphic.defaultGraphicMaterial)
                {
                    name = "ShanghaiVR Menu Overlay Material",
                    renderQueue = 3900
                };
                _menuMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            }
            if (_menuMaterial != null)
            {
                var menuGraphics = _menu.GetComponentsInChildren<Graphic>(true);
                for (int i = 0; i < menuGraphics.Length; i++)
                    menuGraphics[i].material = _menuMaterial;
            }
        }

        private void BuildStoryDisplay()
        {
            // World-locked at arrival: the player can turn to read without chasing a head-locked card.
            _story = CanvasAt("Route Story", null, Vector3.zero, new Vector2(640, 320), 0.0011f);
            _storyGroup = _story.gameObject.AddComponent<CanvasGroup>();
            _storyGroup.interactable = false;
            _storyGroup.blocksRaycasts = false;
            _storyGroup.alpha = 0f;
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
            // 1. Unified single compact weapon status plaque (ammo + health) with closed brass outer frame
            // and near-opaque dark slate interior for crisp contrast (no brass bleed-through).
            const float w = 248f, h = 170f;
            _wrist = CanvasAt("Weapon HUD", transform, Vector3.zero, new Vector2(w, h), WeaponUIScale);
            _weaponFrame = Panel(_wrist.transform, "Weapon Frame", new Vector2(w, h), Vector2.zero, AgedBrass);
            Panel(_wrist.transform, "Weapon Background", new Vector2(w - 5f, h - 5f), Vector2.zero, PlaqueSolidInk);
            _weaponTitle = Label(_wrist.transform, "Equipment", new Vector2(234f, 24f), new Vector2(0f, 64f), 15, Gold);
            _ammoText = Label(_wrist.transform, "Ammo", new Vector2(108f, 56f), new Vector2(-60f, 23f), 42, Paper);
            _reserveText = Label(_wrist.transform, "Reserve", new Vector2(114f, 24f), new Vector2(58f, 36f), 16, Paper);
            _capacityText = Label(_wrist.transform, "Capacity", new Vector2(114f, 22f), new Vector2(58f, 11f), 14, Muted);
            Panel(_wrist.transform, "Reload Track", new Vector2(ReloadBarWidth, 5f), new Vector2(0f, -10f), Track);
            _reload = Bar(_wrist.transform, "Reload Progress", ReloadBarWidth, 5f, new Vector2(-ReloadBarWidth * 0.5f, -10f), AgedBrass);
            const float gunHealthWidth = 112f;
            _healthText = Label(_wrist.transform, "Health Value", new Vector2(106f, 26f), new Vector2(-61f, -32f), 18, Paper);
            Panel(_wrist.transform, "Health Track", new Vector2(gunHealthWidth, 12f), new Vector2(56f, -32f), Track);
            _health = Bar(_wrist.transform, "Health", gunHealthWidth, 12f, new Vector2(56f - gunHealthWidth * 0.5f, -32f), Gold);
            _reloadText = Label(_wrist.transform, "Reload State", new Vector2(234f, 24f), new Vector2(0f, -64f), 14, Paper);

            // 2. Compact viewport status HUD (upper-right above weapon silhouette).
            const float sw = 304f, sh = 78f;
            // Brought closer and enlarged so its text is readable on a headset (about 1 degree per glyph).
            _statusHud = CanvasAt("Viewport Status HUD", _player.HeadCamera,
                new Vector3(0.22f, 0.16f, 0.58f), new Vector2(sw, sh), StatusUIScale);
            _statusHud.transform.localRotation = Quaternion.Euler(-10f, 18f, 0f);
            Panel(_statusHud.transform, "Status Background", new Vector2(sw, sh), Vector2.zero, PlaqueInk);
            Panel(_statusHud.transform, "Status Top Rule", new Vector2(sw - 12f, 2f), new Vector2(0, sh * 0.5f - 2f), AgedBrass);
            Panel(_statusHud.transform, "Status Bottom Rule", new Vector2(sw - 12f, 1.5f), new Vector2(0, -sh * 0.5f + 2f), AgedBrass);
            Panel(_statusHud.transform, "Status Left Rule", new Vector2(1.5f, sh - 8f), new Vector2(-sw * 0.5f + 2f, 0), AgedBrass);
            Panel(_statusHud.transform, "Status Right Rule", new Vector2(1.5f, sh - 8f), new Vector2(sw * 0.5f - 2f, 0), AgedBrass);
            _missionText = Label(_statusHud.transform, "Remaining Threats", new Vector2(284, 24), new Vector2(0, 14), 17, Paper);
            _objectiveText = Label(_statusHud.transform, "Objective Progress", new Vector2(284, 24), new Vector2(0, -16), 16, Muted);
            _statusQuitHoldRoot = new GameObject("Status Quit Hold Progress", typeof(RectTransform));
            _statusQuitHoldRoot.transform.SetParent(_wrist.transform, false);
            _statusQuitHoldRoot.transform.localPosition = new Vector3(0f, -116f, 0f);
            _statusQuitHoldRoot.transform.localScale = new Vector3(1.25f, 1.25f, 1f);
            ((RectTransform)_statusQuitHoldRoot.transform).sizeDelta = new Vector2(sw, 34f);
            Panel(_statusQuitHoldRoot.transform, "Status Quit Hold Background", new Vector2(sw, 34f), Vector2.zero, PlaqueInk);
            Panel(_statusQuitHoldRoot.transform, "Status Quit Hold Top Rule", new Vector2(sw - 12f, 1.5f), new Vector2(0f, 15.5f), AgedBrass);
            Panel(_statusQuitHoldRoot.transform, "Status Quit Hold Bottom Rule", new Vector2(sw - 12f, 1.5f), new Vector2(0f, -15.5f), AgedBrass);
            Text statusHoldLabel = Label(_statusQuitHoldRoot.transform, "Status Quit Hold Label", new Vector2(284f, 20f), new Vector2(0f, 4f), 16, Paper);
            SetText(statusHoldLabel, "长按 B/Y 返回主菜单");
            Panel(_statusQuitHoldRoot.transform, "Status Quit Hold Track", new Vector2(276f, 6f), new Vector2(0f, -8f), Track);
            _statusQuitHoldBar = Bar(_statusQuitHoldRoot.transform, "Status Quit Hold Bar", 276f, 6f, new Vector2(-138f, -8f), Gold);
            SetBar(_statusQuitHoldBar, 0f);
            SetActive(_statusQuitHoldRoot, false);

            // Notices stack cleanly right below the upper-right status panel.
            _feedback = CanvasAt("Weapon Feedback", _statusHud.transform, new Vector3(0, -68, 0),
                new Vector2(sw, 44), 1f);
            Panel(_feedback.transform, "Notice Background", new Vector2(sw, 44), Vector2.zero, PlaqueInk);
            Panel(_feedback.transform, "Notice Rule", new Vector2(sw - 12f, 1.5f), new Vector2(0, 20f), AgedBrass);
            _toast = Label(_feedback.transform, "Notice", new Vector2(288, 40), Vector2.zero, 17, Gold);
            _feedbackGroup = _feedback.gameObject.AddComponent<CanvasGroup>();
            _feedbackGroup.interactable = false;
            _feedbackGroup.blocksRaycasts = false;
            _feedbackGroup.alpha = 0f;
            SetActive(_feedback.gameObject, false);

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
            float unscaled = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f);
            UpdateDamageVignette();
            UpdateDirectionalHit(unscaled);
            ObserveFeedback();
            TickStory();
            if (_appFocused && !_appPaused) _storyReel?.Tick(_player, UIFont, unscaled);
            else _storyReel?.HideImmediate();
            UpdateWeaponPose(true);
            UpdateVisibility();
            UpdatePresentation(unscaled);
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
            Vector3 position = left.position + left.up * 0.115f - left.right * 0.095f - left.forward * 0.02f;
            if (head != null && _wrist != null && _wrist.gameObject.activeInHierarchy)
            {
                Vector3 wLocal = head.InverseTransformPoint(_wrist.transform.position);
                Vector3 gLocal = head.InverseTransformPoint(position);
                if (wLocal.z > 0.10f && gLocal.z > 0.10f)
                {
                    float wx = wLocal.x / wLocal.z, wy = wLocal.y / wLocal.z;
                    float gx = gLocal.x / gLocal.z, gy = gLocal.y / gLocal.z;
                    float minDx = 0.066f / wLocal.z + 0.044f / gLocal.z + 0.018f;
                    float minDy = 0.046f / wLocal.z + 0.018f / gLocal.z + 0.018f;
                    if (Mathf.Abs(gx - wx) < minDx && Mathf.Abs(gy - wy) < minDy)
                    {
                        if (gy >= wy)
                        {
                            float targetGy = wy + minDy;
                            position += head.up * ((targetGy - gy) * gLocal.z);
                        }
                        else
                        {
                            float targetGx = wx - minDx;
                            position += head.right * ((targetGx - gx) * gLocal.z);
                        }
                    }
                }
            }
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
            Vector3 downLeft = (-head.right * 0.55f - head.up * 0.84f).normalized;
            // Nudge radially outward/downward only by the minimum needed to clear gaze & aim rays,
            // keeping the weapon plaque tightly attached to the gun instead of jumping across the view.
            for (int iter = 0; iter < 4; iter++)
            {
                Vector3 delta = position - head.position;
                float gazeDepth = Vector3.Dot(delta, head.forward), aimDepth = Vector3.Dot(delta, direction);
                float margin = 0.205f + Mathf.Max(0f, Mathf.Max(gazeDepth, aimDepth)) * 0.03f;
                Vector3 gazePerp = delta - head.forward * gazeDepth;
                Vector3 aimPerp = delta - direction * aimDepth;
                float gDist = gazePerp.magnitude, aDist = aimPerp.magnitude;
                bool gazeClear = gazeDepth <= 0f || gDist >= margin;
                bool aimClear = aimDepth <= 0f || aDist >= margin;
                if (gazeClear && aimClear) break;
                if (!gazeClear)
                {
                    Vector3 escG = gDist > 0.02f ? gazePerp / gDist : downLeft;
                    position += escG * (margin + 0.006f - gDist);
                    delta = position - head.position;
                    aimDepth = Vector3.Dot(delta, direction);
                    aimPerp = delta - direction * aimDepth;
                    aDist = aimPerp.magnitude;
                    margin = 0.205f + Mathf.Max(0f, Mathf.Max(Vector3.Dot(delta, head.forward), aimDepth)) * 0.03f;
                    aimClear = aimDepth <= 0f || aDist >= margin;
                }
                if (!aimClear)
                {
                    Vector3 escA = aDist > 0.02f ? aimPerp / aDist : Vector3.ProjectOnPlane(downLeft, direction);
                    if (escA.sqrMagnitude < 0.0001f) escA = Vector3.ProjectOnPlane(-head.up, direction);
                    position += escA.normalized * (margin + 0.006f - aDist);
                }
                Vector3 delta2 = position - head.position;
                float gd2 = Vector3.Dot(delta2, head.forward), ad2 = Vector3.Dot(delta2, direction);
                float m2 = 0.205f + Mathf.Max(0f, Mathf.Max(gd2, ad2)) * 0.03f;
                bool gc2 = gd2 <= 0f || (delta2 - head.forward * gd2).sqrMagnitude >= m2 * m2;
                bool ac2 = ad2 <= 0f || (delta2 - direction * ad2).sqrMagnitude >= m2 * m2;
                if (!gc2 || !ac2)
                    position += (Vector3.Dot(delta2, head.up) <= 0.02f ? -head.up : head.up) * 0.08f;
            }
            return position;
        }

        private static Vector3 WeaponOffset(EquipmentType equipment)
        {
            // Positioned at the clear lower-left of the weapon so ammo & health stay weapon-mounted
            // while avoiding right-hand sleeve/receiver occlusion even after ClearSightlines adjustment.
            switch (equipment)
            {
                case EquipmentType.Rifle: return new Vector3(-0.178f, -0.035f, 0.075f);
                case EquipmentType.MachineGun: return new Vector3(-0.185f, -0.085f, 0.08f);
                case EquipmentType.Rocket: return new Vector3(-0.195f, -0.080f, 0.08f);
                case EquipmentType.HeavyGun: return new Vector3(-0.305f, 0.115f, 0.02f);
                case EquipmentType.Camera: return new Vector3(-0.175f, -0.055f, 0.065f);
                case EquipmentType.Pistol:
                case EquipmentType.Grenade: return new Vector3(-0.175f, -0.085f, 0.06f);
                default: return new Vector3(-0.180f, -0.085f, 0.07f);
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
            SyncMenuTransition(sim);
            bool playing = sim.Phase == GamePhase.Playing;
            bool menuActive = _menuTargetVisible || _menuAlpha > ActiveAlphaFloor;
            SetActive(_menu.gameObject, menuActive);
            if (!menuActive && _menuGroup != null) _menuGroup.alpha = 0f;
            SetActive(_wrist.gameObject, playing && _weaponParent != null && _weaponParent.gameObject.activeInHierarchy);
            SetActive(_statusHud.gameObject, playing);
            bool allowFeedback = playing && !_player.SafetyPaused && _appFocused && !_appPaused;
            if (!allowFeedback)
            {
                _toastUntil = 0f;
                _notice = "";
                _noticePriority = 0;
                if (_feedbackGroup != null) _feedbackGroup.alpha = 0f;
                SetActive(_feedback.gameObject, false);
            }
            else
            {
                float remaining = _toastUntil - Time.unscaledTime;
                if (remaining > 0f)
                {
                    SetActive(_feedback.gameObject, true);
                    if (_feedbackGroup != null)
                    {
                        _feedbackGroup.alpha = remaining < NoticeFadeOutSeconds
                            ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(remaining / NoticeFadeOutSeconds))
                            : 1f;
                    }
                }
                else
                {
                    if (_feedbackGroup != null) _feedbackGroup.alpha = 0f;
                    SetActive(_feedback.gameObject, false);
                }
            }
            SetActive(_grenadeWrist.gameObject, playing && _player.LeftController != null &&
                sim.Equipment != EquipmentType.Grenade &&
                sim.IsWeaponAvailable(EquipmentType.Grenade));
            bool storySafe = playing && !_player.SafetyPaused && _appFocused && !_appPaused &&
                (_storyLeft > 0f || (_storyDismissing && _storyFadeOutLeft > 0f));
            if (storySafe)
            {
                Vector3 fromHead = _story.transform.position - _player.HeadCamera.position;
                Vector3 aim = _player.AimPoint - _player.HeadCamera.position;
                // Hide only while the gun points through the card; looking at it remains possible.
                storySafe = aim.sqrMagnitude < 0.0001f || Vector3.Dot(fromHead, aim) <= 0 ||
                    Vector3.Cross(fromHead, aim.normalized).sqrMagnitude > 0.19f;
            }
            bool showStory = storySafe && (_storyDismissing || _storyAge >= StoryDelaySeconds);
            SetActive(_story.gameObject, showStory);
            if (!showStory && _storyGroup != null) _storyGroup.alpha = 0f;
            UpdateDamageVignette();
            UpdateDirectionalHit(0f);
            UpdateSecondaryQuitProgress();
        }

        private void UpdateSecondaryQuitProgress()
        {
            bool allowHud = isActiveAndEnabled && _appFocused && !_appPaused &&
                _player != null && _player.Sim != null && !_player.SafetyPaused;
            float progress = allowHud ? _player.SecondaryQuitProgress : 0f;
            GamePhase phase = _player != null && _player.Sim != null ? _player.Sim.Phase : GamePhase.Ready;
            bool showPlaying = allowHud && progress > 0f && phase == GamePhase.Playing;
            bool showMenu = allowHud && progress > 0f && phase != GamePhase.Playing && phase != GamePhase.Ready &&
                _menu != null && _menu.gameObject.activeSelf;
            if (_statusQuitHoldRoot != null) SetActive(_statusQuitHoldRoot, showPlaying);
            if (_statusQuitHoldBar != null) SetBar(_statusQuitHoldBar, showPlaying ? progress : 0f);
            if (_menuQuitHoldRoot != null) SetActive(_menuQuitHoldRoot, showMenu);
            if (_menuQuitHoldBar != null) SetBar(_menuQuitHoldBar, showMenu ? progress : 0f);
        }

        private void ResetSecondaryQuitProgress()
        {
            if (_statusQuitHoldBar != null) SetBar(_statusQuitHoldBar, 0f);
            if (_statusQuitHoldRoot != null) SetActive(_statusQuitHoldRoot, false);
            if (_menuQuitHoldBar != null) SetBar(_menuQuitHoldBar, 0f);
            if (_menuQuitHoldRoot != null) SetActive(_menuQuitHoldRoot, false);
        }

        private void ResetPresentationState(bool hideMenu)
        {
            _settlementActive = false;
            _settlementElapsed = SettlementDuration;
            _missionPulseLeft = 0f;
            _cheatPulseLeft = 0f;
            SelectedPlateScale = 1f;
            ResetPlateScales();
            RestoreMenuTextAlphas();
            _storyDismissing = false;
            _storyFadeOutLeft = 0f;
            _storyFadeOutStartAlpha = 0f;
            if (_storyGroup != null) _storyGroup.alpha = 0f;
            ResetSecondaryQuitProgress();
            _toastUntil = 0f;
            _notice = "";
            _noticePriority = 0;
            if (_feedbackGroup != null) _feedbackGroup.alpha = 0f;
            if (_feedback != null) SetActive(_feedback.gameObject, false);
            if (hideMenu || (_player != null && _player.Sim != null && _player.Sim.Phase == GamePhase.Playing))
            {
                _menuTargetVisible = false;
                _menuAlpha = 0f;
                if (_menuGroup != null) _menuGroup.alpha = 0f;
                if (_menu != null) SetActive(_menu.gameObject, false);
                if (hideMenu) _menuAnimPhase = (GamePhase)(-1);
            }
        }

        private void SyncMenuTransition(GameSimulation sim)
        {
            if (_menuAnimPhase == sim.Phase) return;
            _menuAnimPhase = sim.Phase;
            bool showMenu = sim.Phase != GamePhase.Playing;
            _menuTargetVisible = showMenu;
            if (showMenu)
            {
                _menuTransitionCount++;
                _menuAlpha = ActiveAlphaFloor;
                if (_menuGroup != null) _menuGroup.alpha = _menuAlpha;
                _lastMenuPage = _player.CurrentMenuPage;
                _lastSelectedMission = Mathf.Clamp(_player.SelectedMission, 0, GameSimulation.Stages.Length - 1);
                _lastCheatCursor = Mathf.Clamp(_player.MenuCursor, 0, 5);
                _missionPulseLeft = 0f;
                _cheatPulseLeft = 0f;
                SelectedPlateScale = 1f;
                ResetPlateScales();
                bool isSettlement = sim.Phase == GamePhase.Won || sim.Phase == GamePhase.Lost || sim.Phase == GamePhase.Transition;
                _settlementActive = isSettlement;
                _settlementElapsed = isSettlement ? 0f : SettlementDuration;
                if (isSettlement)
                {
                    _settleTargetScore = sim.Score;
                    _settleTargetKills = sim.Kills;
                    _settleTargetCaptures = sim.Captures;
                    _settleTargetAccuracy = sim.Shots == 0 ? 0 : Mathf.RoundToInt(100f * sim.Hits / sim.Shots);
                    _settleTargetRefunds = sim.PrecisionRefunds;
                    _settleTargetInterrupts = sim.TacticalInterrupts;
                    _settleTargetMultiKills = sim.MultiKillBlasts;
                    _settleStatsPrefix = CampaignProgress(sim);
                }
                else RestoreMenuTextAlphas();
            }
            else
            {
                _settlementActive = false;
                _settlementElapsed = SettlementDuration;
                _missionPulseLeft = 0f;
                _cheatPulseLeft = 0f;
                SelectedPlateScale = 1f;
                ResetPlateScales();
                RestoreMenuTextAlphas();
                if (_menu == null || !_menu.gameObject.activeSelf) _menuAlpha = 0f;
            }
        }

        private void UpdatePresentation(float delta)
        {
            var sim = _player.Sim;
            if (_menuGroup != null)
            {
                if (_menuTargetVisible)
                {
                    _menuAlpha = Mathf.Min(1f, _menuAlpha + delta / MenuFadeInSeconds);
                    _menuGroup.alpha = Mathf.SmoothStep(ActiveAlphaFloor, 1f, Mathf.Clamp01((_menuAlpha - ActiveAlphaFloor) / (1f - ActiveAlphaFloor)));
                }
                else if (_menuAlpha > 0f)
                {
                    _menuAlpha = Mathf.Max(0f, _menuAlpha - delta / MenuFadeOutSeconds);
                    if (_menuAlpha <= ActiveAlphaFloor)
                    {
                        _menuAlpha = 0f;
                        _menuGroup.alpha = 0f;
                        SetActive(_menu.gameObject, false);
                    }
                    else
                    {
                        _menuGroup.alpha = Mathf.SmoothStep(ActiveAlphaFloor, 1f, Mathf.Clamp01((_menuAlpha - ActiveAlphaFloor) / (1f - ActiveAlphaFloor)));
                    }
                }
            }
            ApplySelectionFeedback(sim, delta);
            if (_settlementActive)
            {
                _settlementElapsed = Mathf.Min(SettlementDuration, _settlementElapsed + delta);
                ApplySettlementVisuals(sim);
            }
            UpdateStoryPresentation(sim, delta);
        }

        private void ApplySelectionFeedback(GameSimulation sim, float delta)
        {
            bool browsing = sim.Phase == GamePhase.Ready || sim.Phase == GamePhase.Paused;
            if (!browsing)
            {
                SelectedPlateScale = 1f;
                return;
            }
            if (_lastMenuPage != _player.CurrentMenuPage)
            {
                _lastMenuPage = _player.CurrentMenuPage;
                _lastCheatCursor = Mathf.Clamp(_player.MenuCursor, 0, _cheatPlates.Length - 1);
                _cheatPulseLeft = 0f;
                if (_menuTargetVisible && _menuAlpha > 0.45f) _menuAlpha = 0.45f;
            }
            int selectedMission = Mathf.Clamp(_player.SelectedMission, 0, GameSimulation.Stages.Length - 1);
            if (_lastSelectedMission != selectedMission)
            {
                _lastSelectedMission = selectedMission;
                _missionPulseLeft = SelectPulseSeconds;
            }
            _missionPulseLeft = Mathf.Max(0f, _missionPulseLeft - delta);
            float missionPulse = _missionPulseLeft > 0f ? Mathf.Sin((1f - _missionPulseLeft / SelectPulseSeconds) * Mathf.PI) : 0f;
            float missionScale = 1f + (SelectPeakScale - 1f) * missionPulse;
            for (int i = 0; i < _missionPlates.Length; i++)
            {
                bool sel = i == selectedMission;
                Vector3 targetScale = sel ? new Vector3(missionScale, missionScale, 1f) : Vector3.one;
                if (_missionPlates[i].rectTransform.localScale != targetScale)
                    _missionPlates[i].rectTransform.localScale = targetScale;
                if (_missionNumbers[i].rectTransform.localScale != targetScale)
                    _missionNumbers[i].rectTransform.localScale = targetScale;
                if (sel) SetColor(_missionPlates[i], Color.Lerp(Gold, GoldHighlight, missionPulse));
            }
            int cursor = Mathf.Clamp(_player.MenuCursor, 0, _cheatPlates.Length - 1);
            if (_lastCheatCursor != cursor)
            {
                _lastCheatCursor = cursor;
                _cheatPulseLeft = SelectPulseSeconds;
            }
            _cheatPulseLeft = Mathf.Max(0f, _cheatPulseLeft - delta);
            float cheatPulse = _cheatPulseLeft > 0f ? Mathf.Sin((1f - _cheatPulseLeft / SelectPulseSeconds) * Mathf.PI) : 0f;
            float cheatScale = 1f + (SelectPeakScale - 1f) * cheatPulse;
            for (int i = 0; i < _cheatPlates.Length; i++)
            {
                bool sel = i == cursor && _cheatPlates[i].gameObject.activeSelf;
                Vector3 targetScale = sel ? new Vector3(cheatScale, cheatScale, 1f) : Vector3.one;
                if (_cheatPlates[i].rectTransform.localScale != targetScale)
                    _cheatPlates[i].rectTransform.localScale = targetScale;
                if (_cheatLabels[i].rectTransform.localScale != targetScale)
                    _cheatLabels[i].rectTransform.localScale = targetScale;
                if (sel) SetColor(_cheatPlates[i], Color.Lerp(Gold, GoldHighlight, cheatPulse));
            }
            SelectedPlateScale = Mathf.Max(missionScale, cheatScale);
        }

        private void ResetPlateScales()
        {
            if (_missionPlates != null)
            {
                for (int i = 0; i < _missionPlates.Length; i++)
                {
                    if (_missionPlates[i] != null) _missionPlates[i].rectTransform.localScale = Vector3.one;
                    if (_missionNumbers != null && i < _missionNumbers.Length && _missionNumbers[i] != null)
                        _missionNumbers[i].rectTransform.localScale = Vector3.one;
                }
            }
            if (_cheatPlates != null)
            {
                for (int i = 0; i < _cheatPlates.Length; i++)
                {
                    if (_cheatPlates[i] != null) _cheatPlates[i].rectTransform.localScale = Vector3.one;
                    if (_cheatLabels != null && i < _cheatLabels.Length && _cheatLabels[i] != null)
                        _cheatLabels[i].rectTransform.localScale = Vector3.one;
                }
            }
        }

        private void RestoreMenuTextAlphas()
        {
            ApplyTextAlpha(_body, Paper, 1f);
            ApplyTextAlpha(_journal, Gold, 1f);
            ApplyTextAlpha(_stats, Muted, 1f);
            ApplyTextAlpha(_action, Gold, 1f);
            ApplyTextAlpha(_footer, Muted, 1f);
        }

        private void ApplySettlementVisuals(GameSimulation sim)
        {
            float t = _settlementElapsed;
            float bodyAlpha = Mathf.SmoothStep(ActiveAlphaFloor, 1f, Mathf.Clamp01((t - 0.12f) / 0.26f));
            float statsAlpha = Mathf.SmoothStep(ActiveAlphaFloor, 1f, Mathf.Clamp01((t - 0.26f) / 0.28f));
            float actionAlpha = Mathf.SmoothStep(ActiveAlphaFloor, 1f, Mathf.Clamp01((t - 0.48f) / 0.30f));
            ApplyTextAlpha(_body, Paper, bodyAlpha);
            ApplyTextAlpha(_journal, Gold, bodyAlpha);
            ApplyTextAlpha(_stats, Muted, statsAlpha);
            ApplyTextAlpha(_action, Gold, actionAlpha);
            ApplyTextAlpha(_footer, Muted, actionAlpha);
            float rollU = Mathf.Clamp01((t - 0.26f) / 0.38f);
            float eased = 1f - (1f - rollU) * (1f - rollU);
            int shownScore = Mathf.RoundToInt(_settleTargetScore * eased);
            int shownKills = Mathf.RoundToInt(_settleTargetKills * eased);
            int shownCaptures = Mathf.RoundToInt(_settleTargetCaptures * eased);
            int shownAccuracy = Mathf.RoundToInt(_settleTargetAccuracy * eased);
            int shownRefunds = Mathf.RoundToInt(_settleTargetRefunds * eased);
            int shownInterrupts = Mathf.RoundToInt(_settleTargetInterrupts * eased);
            int shownMulti = Mathf.RoundToInt(_settleTargetMultiKills * eased);
            string photos = _settleTargetCaptures > 0 ? $" · 拍摄 {shownCaptures}" : "";
            string badges = sim.ReplayBadges();
            string badgeSuffix = string.IsNullOrEmpty(badges) ? "" : $" · [{badges}]";
            string goalHint = sim.ReplayBadgeGoalHint();
            string goalSuffix = string.IsNullOrEmpty(goalHint) ? "" : $" · {goalHint}";
            string line = $"分数 {shownScore} · 击倒 {shownKills}{photos} · 命中率 {shownAccuracy}%\n回弹 {shownRefunds} · 打断 {shownInterrupts} · 多杀 {shownMulti}{badgeSuffix}{goalSuffix}";
            SetText(_stats, $"{_settleStatsPrefix}\n{line}");
        }

        private static void ApplyTextAlpha(Text text, Color baseColor, float alpha)
        {
            if (text == null) return;
            baseColor.a = alpha;
            SetColor(text, baseColor);
        }

        private void UpdateStoryPresentation(GameSimulation sim, float delta)
        {
            if (_story == null || _storyGroup == null) return;
            if (sim.Phase != GamePhase.Playing || _player.SafetyPaused || !_appFocused || _appPaused)
            {
                _storyDismissing = false;
                _storyFadeOutLeft = 0f;
                _storyFadeOutStartAlpha = 0f;
                _storyGroup.alpha = 0f;
                SetActive(_story.gameObject, false);
                return;
            }
            if (_storyDismissing)
            {
                _storyFadeOutLeft = Mathf.Max(0f, _storyFadeOutLeft - delta);
                if (_storyFadeOutLeft <= 0f || _storyFadeOutStartAlpha <= ActiveAlphaFloor + 0.001f)
                {
                    _storyDismissing = false;
                    _storyFadeOutLeft = 0f;
                    _storyFadeOutStartAlpha = 0f;
                    _storyGroup.alpha = 0f;
                    SetActive(_story.gameObject, false);
                    return;
                }
                if (_story.gameObject.activeSelf)
                    _storyGroup.alpha = Mathf.SmoothStep(ActiveAlphaFloor, _storyFadeOutStartAlpha, Mathf.Clamp01(_storyFadeOutLeft / StoryFadeOutSeconds));
                return;
            }
            if (_storyLeft <= 0f)
            {
                _storyGroup.alpha = 0f;
                SetActive(_story.gameObject, false);
                return;
            }
            _storyAge += delta;
            if (!_story.gameObject.activeSelf)
            {
                _storyGroup.alpha = 0f;
                return;
            }
            float inAlpha = Mathf.SmoothStep(ActiveAlphaFloor, 1f, Mathf.Clamp01((_storyAge - StoryDelaySeconds) / StoryFadeInSeconds));
            float outAlpha = _storyLeft < StoryFadeOutSeconds
                ? Mathf.SmoothStep(ActiveAlphaFloor, 1f, Mathf.Clamp01(_storyLeft / StoryFadeOutSeconds))
                : 1f;
            _storyGroup.alpha = Mathf.Min(inAlpha, outAlpha);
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
            string stabTag = _player.IsTwoHandStabilized ? " 【稳瞄】" : "";
            SetText(_weaponTitle, $"{(camera ? "相机（额外玩法）" : weapon.Name)} {slot + 1}/{available.Length}{stabTag}");
            bool grenade = sim.Equipment == EquipmentType.Grenade;
            int ammoSize = camera ? 30 : 42;
            if (_ammoText.fontSize != ammoSize) _ammoText.fontSize = ammoSize;
            SetText(_ammoText, camera ? (sim.PhotoLeft > 0 ? "过片" : "就绪") : sim.Ammo.ToString("00"));
            SetColor(_ammoText, !camera && sim.Ammo == 0 ? Danger : Paper);
            SetText(_reserveText, camera ? $"拍摄 {sim.Captures}" : sim.CheatNoReload ? "免换弹" : sim.Reserve < 0 ? "备用 无限" : $"备用 {sim.Reserve}");
            SetText(_capacityText, camera ? "无需弹药" : grenade ? "投掷物" : $"容量 {weapon.Capacity}");
            bool lowHealth = !sim.CheatGodMode && sim.Health <= 30;
            SetText(_healthText, sim.CheatGodMode ? $"锁血 {sim.Health}" : $"生命 {sim.Health}");
            SetColor(_healthText, lowHealth ? Danger : Paper);
            SetBar(_health, sim.Health / 100f);
            SetColor(_health, sim.CheatGodMode ? Paper : lowHealth ? Danger : Gold);
            if (_weaponFrame != null) SetColor(_weaponFrame, lowHealth ? Danger : AgedBrass);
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
            else if (!_player.ReticleVisible && (camera ? sim.PhotoLeft <= 0 : sim.ReloadLeft <= 0 && sim.Ammo > 0))
                state = "准心隐藏 · 右摇杆按下显示";
            SetText(_reloadText, state);
            SetColor(_reloadText, _player.AimBlocked || (!camera && sim.Ammo == 0) ? Danger : Paper);
            SetBar(_reload, progress);
            SetColor(_reload, sim.ReloadLeft > 0 || (camera && sim.PhotoLeft > 0) ? Gold : AgedBrass);
            int remaining = RemainingRouteThreats(sim);
            SetText(_missionText, $"关 {sim.StageIndex + 1:00} · 段 {sim.RouteIndex + 1}/{CampaignRoute.Count} · 本段余敌 {remaining}");
            SetText(_objectiveText, LiveObjective(sim));
            string grenadeHeader = sim.CheatNoReload ? "手雷 无限" : $"手雷 {sim.GrenadeCount:00}";
            string grenadeHint = _player.LeftGrenadeHeld
                ? (_player.LeftGrenadeBlocked ? "释放受阻 · 调整左手" : "松手投掷 · 右手可射击")
                : (sim.CheatNoReload || sim.GrenadeCount > 0 ? "握把取雷 · 举手弹雷" : "已用尽 · 举手弹雷");
            SetText(_grenadeText, grenadeHeader + "\n" + grenadeHint);
            SetColor(_grenadeText, _player.LeftGrenadeBlocked || (!sim.CheatNoReload && sim.GrenadeCount == 0) ? Danger : Paper);
        }

        private void RefreshMenu(GameSimulation sim)
        {
            bool browsing = sim.Phase == GamePhase.Ready || sim.Phase == GamePhase.Paused;
            int selected = Mathf.Clamp(browsing ? _player.SelectedMission : sim.StageIndex, 0, GameSimulation.Stages.Length - 1);
            int unlocked = Mathf.Clamp(sim.UnlockedStage, 0, GameSimulation.Stages.Length - 1);
            StageSpec stage = GameSimulation.Stages[selected];
            StageSpec activeStage = GameSimulation.Stages[Mathf.Clamp(sim.StageIndex, 0, GameSimulation.Stages.Length - 1)];
            MenuPage page = browsing ? _player.CurrentMenuPage : MenuPage.Home;
            string safety = _player.SafetyMessage, action = "";
            string footer = "长按 B/Y 1.2秒返回主菜单 · 保留进度";
            Color safetyColor = Danger;
            var currentBeat = CampaignRoute.Get(sim.StageIndex, sim.RouteIndex);
            string journal = CurrentJournal(sim);

            if (browsing)
            {
                SetText(_eyebrow, $"第 {activeStage.Chapter + 1} 章 · {activeStage.Label}    已解锁 {unlocked + 1}/{GameSimulation.Stages.Length} 关");
                bool showMissions = page == MenuPage.Missions;
                bool showBody = page == MenuPage.Missions || page == MenuPage.Controls || page == MenuPage.ConfirmNewCampaign || page == MenuPage.ConfirmSwitchMission;
                SetActive(_missionChoices.gameObject, showMissions);
                SetActive(_cheatRoot.gameObject, true);
                SetActive(_body.gameObject, showBody);
                SetActive(_journal.gameObject, false);
                bool hasSafety = !string.IsNullOrEmpty(_player.SafetyMessage) || _player.SafetyPaused;
                SetActive(_actionPlate.gameObject, hasSafety);
                SetActive(_action.gameObject, hasSafety);
                _stats.fontSize = 20;
                SetRect(_stats.rectTransform, new Vector2(856, 64), new Vector2(0, hasSafety ? -176 : -210));
                SetRect(_safety.rectTransform, new Vector2(856, 44), new Vector2(0, -234));
                SetRect(_actionPlate.rectTransform, new Vector2(856, 68), new Vector2(0, -296));
                SetRect(_action.rectTransform, new Vector2(840, 66), new Vector2(0, -296));
                SetRect(_footer.rectTransform, new Vector2(856, hasSafety ? 84 : 90), new Vector2(0, hasSafety ? -380 : -366));

                string diffLabel = _player.Difficulty == GameDifficulty.Casual ? "休闲" : _player.Difficulty == GameDifficulty.Veteran ? "老兵" : "标准";
                string volLabel = _player.MasterVolume <= 0.01f ? "静音" : Mathf.RoundToInt(_player.MasterVolume * 100f) + "%";
                string reticleSizeLabel = Mathf.RoundToInt(_player.ReticleScale * 100f) + "%";
                int optionCount = 0;
                bool heroFirst = false;
                float startY = 186f, rowStep = 68f, rowHeight = 54f;
                int rowFont = 24;
                SetActive(_cheatHeader.gameObject, false);

                switch (page)
                {
                    case MenuPage.Home:
                        heroFirst = true;
                        optionCount = 5;
                        if (sim.Phase == GamePhase.Ready)
                        {
                            SetText(_title, "血战上海滩 · 华成龙");
                            string primaryLabel = !_player.HasCheckpoint ? "开始行动"
                                : _player.HasCompletedCampaignCheckpoint ? "查看战役结算" : "继续战役";
                            SetText(_missionHeader, _player.HasCheckpoint
                                ? $"当前档案：第 {sim.StageIndex + 1:00} 关 · {activeStage.Name}"
                                : "1937 上海 · 十六关抗敌行动");
                            _cheatItems[0] = primaryLabel;
                            _cheatItems[1] = "任务选择";
                            _cheatItems[2] = "设置";
                            _cheatItems[3] = "新战役";
                            _cheatItems[4] = "操作指南";
                            string saveStatus = !_player.HasCheckpoint ? "首次行动将从第 01 关开始并自动保存检查点"
                                : _player.HasCompletedCampaignCheckpoint ? "战役已通关 · 可查看结算或重玩任意关卡"
                                : "继续战役将恢复至最近保存的任务起点";
                            SetText(_stats, $"{saveStatus}\n{CampaignProgress(sim)}");
                            footer = "右摇杆上下选择 · A/X 或右扳机确认\n左摇杆左右快捷选关 · 按右摇杆切换额外相机（" + (_player.LegacyCameraEnabled ? "开" : "关") + "）";
                        }
                        else
                        {
                            SetText(_title, "暂停 · 行动中断");
                            SetText(_missionHeader, $"第 {sim.StageIndex + 1:00} 关 第 {sim.RouteIndex + 1}/{CampaignRoute.Count} 段 · {activeStage.Name}");
                            _cheatItems[0] = "继续行动";
                            _cheatItems[1] = "任务选择";
                            _cheatItems[2] = "设置";
                            _cheatItems[3] = "辅助玩法";
                            _cheatItems[4] = "操作指南";
                            SetText(_stats, $"{LiveObjective(sim)} · 余敌 {RemainingThreats(sim)}\n{ResultLine(sim)}");
                            footer = "B/Y 短按立即继续 · 右摇杆上下选择 · A/X 或右扳机确认\n长按 B/Y 1.2秒返回主菜单 · 返回后从已保存任务起点续玩";
                        }
                        break;
                    case MenuPage.Missions:
                        SetText(_title, "任务选择");
                        SetText(_missionHeader, $"任务 {selected + 1:00}/{GameSimulation.Stages.Length} · {stage.Name}（第 {stage.Chapter + 1} 章）");
                        for (int i = 0; i < _missionNumbers.Length; i++)
                        {
                            bool locked = i > unlocked;
                            SetText(_missionNumbers[i], locked ? $"{i + 1:00} 锁" : $"{i + 1:00}");
                            SetColor(_missionNumbers[i], i == selected ? Ink : locked ? Muted : Paper);
                            SetColor(_missionPlates[i], i == selected ? Gold : Ink);
                        }
                        SetBodyLayout(new Vector2(856, 134), new Vector2(0, 96), 22);
                        SetText(_body, $"{MissionPreludes[selected]}\n目标：{stage.Objective} · 本关 {CampaignRoute.Count} 段");
                        optionCount = 2;
                        startY = -36f; rowStep = 72f; rowHeight = 56f; rowFont = 24;
                        _cheatItems[0] = $"开始第 {selected + 1:00} 关 · {stage.Name}";
                        _cheatItems[1] = "返回";
                        SetText(_stats, $"起点：{CampaignRoute.Get(selected, 0).Place} · {ObjectiveHint(stage.ObjectiveKind)}\n{CampaignProgress(sim)}");
                        footer = sim.Phase == GamePhase.Ready
                            ? "左摇杆左右选关 · 右摇杆上下选按钮 · A/X 或右扳机确认 · B/Y 返回首页"
                            : "左摇杆左右选关 · A/X 或右扳机确认 · B/Y 短按立即继续战斗";
                        break;
                    case MenuPage.Settings:
                        SetText(_title, "设置");
                        SetText(_missionHeader, "实时保存，不影响战役存档与成绩");
                        optionCount = 5;
                        startY = 186f; rowStep = 70f; rowHeight = 54f; rowFont = 23;
                        _cheatItems[0] = "游戏难度：" + diffLabel;
                        _cheatItems[1] = "主音量：" + volLabel;
                        _cheatItems[2] = "白色准心：" + (_player.ReticleVisible ? "已开启" : "关闭");
                        _cheatItems[3] = "准心大小：" + reticleSizeLabel + "（右摇杆左右也可调）";
                        _cheatItems[4] = "返回";
                        SetText(_stats, "当前额外相机：" + (_player.LegacyCameraEnabled ? "开" : "关") + "（按右摇杆切换）");
                        footer = sim.Phase == GamePhase.Ready
                            ? "右摇杆上下选择 · A/X 或右扳机切换 · B/Y 返回首页"
                            : "右摇杆上下选择 · A/X 或右扳机切换 · B/Y 短按立即继续战斗";
                        break;
                    case MenuPage.Assist:
                        SetText(_title, "辅助玩法");
                        SetText(_missionHeader, "仅影响当前游玩，可随时开关");
                        optionCount = 6;
                        startY = 194f; rowStep = 60f; rowHeight = 48f; rowFont = 21;
                        _cheatItems[0] = "锁血无敌：" + (sim.CheatGodMode ? "【已开启】" : "关");
                        _cheatItems[1] = "无限子弹 / 免换弹（含左手无限手雷）：" + (sim.CheatNoReload ? "【已开启】" : "关");
                        _cheatItems[2] = "解锁全武器并补满弹药生命";
                        _cheatItems[3] = $"跳到下一小关（当前 第 {sim.RouteIndex + 1}/{CampaignRoute.Count} 段）";
                        _cheatItems[4] = $"跳到下一大关（当前 第 {sim.StageIndex + 1}/{GameSimulation.Stages.Length} 关）";
                        _cheatItems[5] = "返回";
                        SetText(_stats, $"当前：第 {sim.StageIndex + 1:00} 关 第 {sim.RouteIndex + 1}/{CampaignRoute.Count} 段 · 余敌 {RemainingThreats(sim)}");
                        footer = "右摇杆上下选择 · A/X 或右扳机开关/执行 · B/Y 短按立即继续战斗";
                        break;
                    case MenuPage.Controls:
                        SetText(_title, "操作指南");
                        SetText(_missionHeader, "PICO 4 Ultra 双手柄核心操作");
                        SetBodyLayout(new Vector2(840, 316), new Vector2(0, 86), 24);
                        _body.alignment = TextAnchor.MiddleLeft;
                        _body.lineSpacing = 1.22f;
                        SetText(_body, "射击装填：右扳机射击 · 左扳机装填弹药\n" +
                            "战斗换枪：A/X 或右摇杆上下切换 · 右握把 98K 开镜\n" +
                            "左手手雷：左握把取雷松手投 · 举左手盾反\n" +
                            "视角转身：左摇杆左右战斗转身 · 右摇杆左右调准心\n" +
                            "菜单操作：右摇杆上下选择 · A/X 或右扳机确认 · 左摇杆选关\n" +
                            "暂停返回：B/Y 短按暂停/继续/返回 · 长按 1.2 秒回主菜单");
                        optionCount = 1;
                        startY = -118f; rowStep = 64f; rowHeight = 56f; rowFont = 24;
                        _cheatItems[0] = "返回";
                        SetText(_stats, "菜单按住摇杆可切旧版相机 · 战斗按下右摇杆开关准心\n战术：左手靠护木稳枪 · 爆头回弹+1 · 打断警告+50分 · 压制军官");
                        footer = sim.Phase == GamePhase.Ready
                            ? "A/X 或右扳机返回 · B/Y 返回首页"
                            : "A/X 或右扳机返回 · B/Y 短按立即继续战斗";
                        break;
                    case MenuPage.ConfirmNewCampaign:
                        SetText(_title, "确认开始新战役");
                        SetText(_missionHeader, "此操作会重新计算战役进度与成绩");
                        SetBodyLayout(new Vector2(820, 166), new Vector2(0, 128), 25);
                        SetText(_body, "将从第 01 关重新开始行动，并重新计算本次战役的进度与成绩。\n选择「取消」可保留当前存档与通关记录。");
                        optionCount = 2;
                        startY = -12f; rowStep = 78f; rowHeight = 60f; rowFont = 25;
                        _cheatItems[0] = "取消 · 保留当前进度";
                        _cheatItems[1] = "确认开始新战役";
                        SetText(_stats, CampaignProgress(sim));
                        footer = "右摇杆上下选择 · A/X 或右扳机确认 · B/Y 取消并返回首页";
                        break;
                    case MenuPage.ConfirmSwitchMission:
                    {
                        bool sameStage = selected == sim.StageIndex;
                        SetText(_title, sameStage ? "确认重开本关" : "确认切换任务");
                        SetText(_missionHeader, sameStage
                            ? $"重新开始第 {selected + 1:00} 关 · {stage.Name}（第 1/{CampaignRoute.Count} 段）"
                            : $"切至第 {selected + 1:00} 关 · {stage.Name}（当前 第 {sim.StageIndex + 1:00} 关 第 {sim.RouteIndex + 1}/{CampaignRoute.Count} 段）");
                        SetBodyLayout(new Vector2(820, 166), new Vector2(0, 128), 24);
                        SetText(_body, "将放弃本关未结算成绩与段内进度，从目标关第 1 段重新开始。\n已完成关卡与解锁记录保留；选择「取消」可" +
                            (sameStage ? "继续当前进度。" : "返回任务选择。"));
                        optionCount = 2;
                        startY = -12f; rowStep = 78f; rowHeight = 60f; rowFont = 25;
                        _cheatItems[0] = "取消 · 返回任务选择";
                        _cheatItems[1] = sameStage ? $"确认重开第 {selected + 1:00} 关" : $"确认切换至第 {selected + 1:00} 关";
                        SetText(_stats, $"{LiveObjective(sim)} · 余敌 {RemainingThreats(sim)}\n{CampaignProgress(sim)}");
                        footer = "右摇杆上下选择 · A/X 或右扳机确认 · B/Y 短按立即继续当前战斗";
                        break;
                    }
                }

                int cursor = Mathf.Clamp(_player.MenuCursor, 0, Mathf.Max(0, optionCount - 1));
                for (int i = 0; i < _cheatPlates.Length; i++)
                {
                    bool active = i < optionCount;
                    SetActive(_cheatPlates[i].gameObject, active);
                    SetActive(_cheatLabels[i].gameObject, active);
                    if (!active) continue;
                    bool isHero = heroFirst && i == 0;
                    float h = isHero ? 74f : rowHeight;
                    float y = heroFirst ? (i == 0 ? 186f : 92f - (i - 1) * 68f) : startY - i * rowStep;
                    Vector2 plateSize = new Vector2(780f, h);
                    Vector2 labelSize = new Vector2(752f, h - 4f);
                    Vector2 pos = new Vector2(0f, y);
                    if (_cheatPlates[i].rectTransform.sizeDelta != plateSize) _cheatPlates[i].rectTransform.sizeDelta = plateSize;
                    if (_cheatPlates[i].rectTransform.anchoredPosition != pos) _cheatPlates[i].rectTransform.anchoredPosition = pos;
                    if (_cheatLabels[i].rectTransform.sizeDelta != labelSize) _cheatLabels[i].rectTransform.sizeDelta = labelSize;
                    if (_cheatLabels[i].rectTransform.anchoredPosition != pos) _cheatLabels[i].rectTransform.anchoredPosition = pos;
                    int fontSize = isHero ? 30 : rowFont;
                    if (_cheatLabels[i].fontSize != fontSize) _cheatLabels[i].fontSize = fontSize;
                    bool sel = i == cursor;
                    SetText(_cheatLabels[i], (sel ? "▶ " : "  ") + _cheatItems[i]);
                    SetColor(_cheatLabels[i], sel ? Ink : Paper);
                    SetColor(_cheatPlates[i], sel ? Gold : isHero ? new Color(0.24f, 0.20f, 0.13f, 0.94f) : Track);
                }
            }
            else
            {
                SetActive(_missionChoices.gameObject, false);
                SetActive(_cheatRoot.gameObject, false);
                SetActive(_body.gameObject, true);
                SetActive(_journal.gameObject, true);
                SetActive(_actionPlate.gameObject, true);
                SetActive(_action.gameObject, true);
                SetText(_eyebrow, $"第 {stage.Chapter + 1} 章 · {stage.Label}    已解锁 {unlocked + 1}/{GameSimulation.Stages.Length} 关");
                SetText(_missionHeader, $"任务 {selected + 1:00}/{GameSimulation.Stages.Length} · {stage.Name}");
                SetBodyLayout(new Vector2(856, 264), new Vector2(0, 140), 24);
                _stats.fontSize = 18;
                SetRect(_stats.rectTransform, new Vector2(880, 78), new Vector2(0, -140));
                SetRect(_safety.rectTransform, new Vector2(856, 58), new Vector2(0, -205));
                SetRect(_actionPlate.rectTransform, new Vector2(856, 76), new Vector2(0, -280));
                SetRect(_action.rectTransform, new Vector2(840, 74), new Vector2(0, -280));
                SetRect(_footer.rectTransform, new Vector2(856, 90), new Vector2(0, -378));
                switch (sim.Phase)
                {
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
                        action = "A/X：开始新战役（进入确认）\n长按 B/Y：返回主菜单，保留进度";
                        footer = "新战役会重新计算进度与成绩；返回主菜单可保留本次记录。\n从求救电报到银行、捐款与营救，再到桥头、俱乐部与最后的追击。";
                        break;
                    case GamePhase.Lost:
                        SetText(_title, "任务失败");
                        SetText(_body, $"{(string.IsNullOrEmpty(sim.FailureReason) ? "本次行动未能完成。" : sim.FailureReason)}\n\n{MissionPreludes[sim.StageIndex]}\n立即重试将从当前第 {sim.RouteIndex + 1}/{CampaignRoute.Count} 段重新开始；武器与本关进度保留。");
                        journal = $"失败位置：第 {sim.StageIndex + 1:00} 关 第 {sim.RouteIndex + 1}/{CampaignRoute.Count} 段 · {currentBeat.Place}\n存档起点：第 {sim.StageIndex + 1:00} 关第 1 段（已完成关与解锁进度已保存）";
                        SetText(_stats, $"{CampaignProgress(sim)}\n{ResultLine(sim)}");
                        action = $"A/X：立即重试当前第 {sim.RouteIndex + 1}/{CampaignRoute.Count} 段\n长按 B/Y 1.2秒：返回主菜单（下次继续从第 1 段开始）";
                        footer = "本关未保存段中检查点：立即按 A/X 可续试当前段；返回主菜单则保留本关起点与已完成记录。";
                        break;
                }
            }
            if (!string.IsNullOrEmpty(safety) || _player.SafetyPaused)
            {
                bool recoveredWaitingRelease = _player.SafetyPaused &&
                    (string.IsNullOrEmpty(safety) || safety.StartsWith("追踪已恢复"));
                if (recoveredWaitingRelease)
                {
                    safetyColor = Gold;
                    action = sim.Phase == GamePhase.Paused
                        ? "追踪已恢复，请先松开所有按键\n就绪后按 B/Y 继续，或确认选项"
                        : "追踪已恢复，请先松开所有按键\n就绪后再按 A/X 或右扳机";
                }
                else
                {
                    action = sim.Phase == GamePhase.Paused
                        ? "恢复头显与双手柄追踪，先松开所有按键\n就绪后按 B/Y 继续，或确认选项"
                        : "恢复头显与双手柄追踪，先松开所有按键\n就绪后再按 A/X 或右扳机";
                }
            }
            SetText(_action, action);
            SetText(_safety, safety);
            SetColor(_safety, safetyColor);
            SetText(_footer, footer);
            SetText(_journal, journal);
            if (_settlementActive)
            {
                _settleTargetScore = sim.Score;
                _settleTargetKills = sim.Kills;
                _settleTargetCaptures = sim.Captures;
                _settleTargetAccuracy = sim.Shots == 0 ? 0 : Mathf.RoundToInt(100f * sim.Hits / sim.Shots);
                _settleTargetRefunds = sim.PrecisionRefunds;
                _settleTargetInterrupts = sim.TacticalInterrupts;
                _settleTargetMultiKills = sim.MultiKillBlasts;
                _settleStatsPrefix = CampaignProgress(sim);
                ApplySettlementVisuals(sim);
            }
            else
            {
                RestoreMenuTextAlphas();
                ApplySelectionFeedback(sim, 0f);
            }
        }

        private void SetBodyLayout(Vector2 size, Vector2 position, int fontSize)
        {
            SetRect(_body.rectTransform, size, position);
            if (_body.fontSize != fontSize) _body.fontSize = fontSize;
            _body.alignment = TextAnchor.MiddleCenter;
            _body.lineSpacing = 1f;
        }

        private static void SetRect(RectTransform rect, Vector2 size, Vector2 position)
        {
            if (rect.sizeDelta != size) rect.sizeDelta = size;
            if (rect.anchoredPosition != position) rect.anchoredPosition = position;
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
                case ObjectiveKind.Defend: return "清除来犯敌军并守住阵地";
                case ObjectiveKind.Rescue: return "保护平民与人质，不要误伤";
                default: return "清除本关全部敌人";
            }
        }

        private static string LiveObjective(GameSimulation sim)
        {
            if (CampaignRoute.Has(sim.StageIndex, sim.RouteIndex, RouteFeature.Hostage | RouteFeature.Civilian) &&
                sim.EscortProgress < 1)
                return $"护送 {Mathf.RoundToInt(sim.EscortProgress * 100)}% · 平民生命 {sim.ObjectiveHealth}";
            if (sim.ObjectiveComplete)
                return RemainingThreats(sim) > 0 ? "目标完成 · 清除剩余威胁" : "目标完成 · 等待转场";
            int total = GameSimulation.GetStationCount(sim.StageIndex, sim.RouteIndex);
            int cleared = total - RemainingRouteThreats(sim);
            if (CampaignRoute.Has(sim.StageIndex, sim.RouteIndex, RouteFeature.Supply | RouteFeature.Mount) && !sim.SupplyCollected)
            {
                return CampaignRoute.Has(sim.StageIndex, sim.RouteIndex, RouteFeature.Mount)
                    ? $"夺下阵地 {cleared}/{total} · 增援 {sim.SquadIndex + 1}/{sim.SquadCount}"
                    : $"本段 {cleared}/{total} · 增援 {sim.SquadIndex + 1}/{sim.SquadCount} · 可取补给";
            }
            switch (sim.CurrentStage.ObjectiveKind)
            {
                case ObjectiveKind.Defend: return $"守住本段 {cleared}/{total} · 增援 {sim.SquadIndex + 1}/{sim.SquadCount}";
                case ObjectiveKind.Rescue: return $"压制守军 {cleared}/{total} · 平民生命 {sim.ObjectiveHealth}";
                case ObjectiveKind.Demolish: return $"摧毁目标 · 耐久 {sim.ObjectiveHealth}";
                default: return $"本段清场 {cleared}/{total} · 增援 {sim.SquadIndex + 1}/{sim.SquadCount}";
            }
        }

        private static int RemainingRouteThreats(GameSimulation sim)
        {
            int remaining = 0;
            foreach (var enemy in sim.Enemies)
                if (enemy.Wave == sim.RouteIndex && !enemy.Removed) remaining++;
            return remaining;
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
            string badges = sim.ReplayBadges();
            string badgeSuffix = string.IsNullOrEmpty(badges) ? "" : $" · [{badges}]";
            string goalHint = sim.ReplayBadgeGoalHint();
            string goalSuffix = string.IsNullOrEmpty(goalHint) ? "" : $" · {goalHint}";
            return $"分数 {sim.Score} · 击倒 {sim.Kills}{photos} · 命中率 {accuracy}%\n回弹 {sim.PrecisionRefunds} · 打断 {sim.TacticalInterrupts} · 多杀 {sim.MultiKillBlasts}{badgeSuffix}{goalSuffix}";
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
                    _officerRallyNoticed = false;
                    _officerRallying = false;
                    _officerRallyBrokenNoticed = false;
                    _twoHandNoticed = false;
                    _carBlastPendingToast = false;
                    _stage7EscortBrokenNoticed = false;
                    _stage7EscortPendingToast = false;
                    _audio.Stop();
                    if (sim.Phase == GamePhase.Playing) Notice(sim.CurrentStage.Name + " · 任务开始", 2);
                }
                else
                {
                    if (sim.RouteIndex != _route) { _officerRallyNoticed = false; _officerRallying = false; _officerRallyBrokenNoticed = false; _carBlastPendingToast = false; _stage7EscortBrokenNoticed = false; _stage7EscortPendingToast = false; }
                    int independentThrows = Mathf.Max(0, sim.GrenadeThrows - _grenadeThrows);
                    if (independentThrows > 0) Play(Sound.Throw);
                    if (sim.Shots - _shots > independentThrows) Play(ShotSound(sim.Equipment));
                    if (sim.Photos > _photos) Play(Sound.Shutter);
                    if (sim.MultiKillBlasts > _multiKillBlasts)
                    {
                        string heal = sim.LastBlastHeal > 0 ? $"+{sim.LastBlastHeal} HP · " : "";
                        Notice($"爆炸多杀 ×{sim.LastBlastKills}！{heal}震慑敌军", 2, Sound.Confirm);
                    }
                    else if (sim.CarBlastEvents > _carBlastEvents)
                    {
                        _carBlastPendingToast = true;
                        _carBlastPendingCount = sim.LastCarBlastSuppressed;
                    }
                    else if (sim.TacticalInterrupts > _interrupts)
                    {
                        bool withRefund = sim.PrecisionRefunds > _precisionRefunds;
                        Notice(withRefund ? "精准打断 +50分 · 回弹 +1" : "精准打断 +50分！压制周围敌军", 2, Sound.Headshot);
                    }
                    else if (sim.Kills > _kills)
                    {
                        if (sim.PrecisionRefunds > _precisionRefunds)
                            Notice(sim.Combo >= 2 ? $"爆头回弹 +1 · 连续击倒 {sim.Combo}" : $"爆头回弹 +1 · 本段还剩 {RemainingRouteThreats(sim)}", 2);
                        else
                            Notice(sim.Combo >= 2 ? $"连续击倒 {sim.Combo} · 本段还剩 {RemainingRouteThreats(sim)}"
                                : $"目标已击倒 · 本段还剩 {RemainingRouteThreats(sim)}", 1);
                    }
                    else if (sim.Hits > _hits) Notice("命中", 0);
                    if (sim.Captures > _captures) Notice("拍摄完成", 1, Sound.Confirm);
                    if (sim.Equipment != _equipment) Notice(sim.CurrentWeapon.Name + " · 已装备", 1, Sound.Confirm);
                    if (sim.Equipment == _equipment)
                    {
                        if (sim.ReloadLeft > 0 && _reloadLeft <= 0) Play(Sound.ReloadStart);
                        if (_reloadLeft > 0 && sim.ReloadLeft <= 0 && sim.Ammo > _ammo)
                            Notice("装填完成", 1, Sound.ReloadEnd);
                    }
                    if (sim.RouteIndex == _route && sim.SquadIndex > _squadIndex && sim.Phase == GamePhase.Playing)
                        Notice($"第 {sim.SquadIndex + 1}/{sim.SquadCount} 批增援到达", 2, Sound.Stage);
                    if (sim.Phase == GamePhase.Playing && sim.Stage7EscortSuppressed && !_stage7EscortBrokenNoticed)
                        _stage7EscortPendingToast = true;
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
                // Batch 5: emit retryable / one-shot non-critical notices AFTER Priority 3/4 warnings
                // so a same-frame danger alert cannot overwrite them in 0 frames after marking consumed.
                if (!newMission && sim.Phase == GamePhase.Playing)
                {
                    if (sim.OfficerRallying && !_officerRallyNoticed)
                    {
                        if (Notice("敌军官指挥中 · 优先击倒或压制", 2, Sound.Stage))
                        {
                            _officerRallyNoticed = true;
                            _officerRallying = true;
                        }
                    }
                    else if (_officerRallyNoticed && _officerRallying && !sim.OfficerRallying && !_officerRallyBrokenNoticed)
                    {
                        if (Notice("敌军官指挥已瓦解 · 敌军放缓", 2, Sound.Confirm))
                        {
                            _officerRallyBrokenNoticed = true;
                            _officerRallying = false;
                        }
                    }
                    if (_carBlastPendingToast)
                    {
                        if (Notice($"路障引爆！震慑 {_carBlastPendingCount} 名敌军", 2, Sound.Confirm))
                            _carBlastPendingToast = false;
                    }
                    if (_stage7EscortPendingToast && !_stage7EscortBrokenNoticed)
                    {
                        if (Notice("护卫已压制 · 装甲车射速放缓", 2, Sound.Confirm))
                        {
                            _stage7EscortPendingToast = false;
                            _stage7EscortBrokenNoticed = true;
                        }
                    }
                    if (_player.TwoHandStabilized && !_twoHandNoticed)
                    {
                        if (Notice("双手稳枪已就绪 · 准心更稳", 1, Sound.Confirm))
                            _twoHandNoticed = true;
                    }
                }
            }
            _observed = true;
            _shots = sim.Shots; _photos = sim.Photos; _hits = sim.Hits; _kills = sim.Kills;
            _grenadeThrows = sim.GrenadeThrows;
            _squadIndex = sim.SquadIndex;
            _interrupts = sim.TacticalInterrupts;
            _multiKillBlasts = sim.MultiKillBlasts;
            _precisionRefunds = sim.PrecisionRefunds;
            _carBlastEvents = sim.CarBlastEvents;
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
                _storyAge = 0f;
                _storyDismissing = false;
                _storyFadeOutLeft = 0f;
                _storyFadeOutStartAlpha = 0f;
                Transform head = _player.HeadCamera;
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
                Vector3 position = head.position + forward * 1.55f - Vector3.Cross(Vector3.up, forward) * 0.74f + Vector3.up * 0.20f;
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
            _storyLeft = 0f;
            bool smoothDismiss = isActiveAndEnabled && _story != null && _story.gameObject.activeSelf &&
                _player != null && _player.Sim != null && _player.Sim.Phase == GamePhase.Playing &&
                !_player.SafetyPaused && _appFocused && !_appPaused;
            if (smoothDismiss)
            {
                if (!_storyDismissing)
                {
                    float currentAlpha = _storyGroup != null ? Mathf.Clamp01(_storyGroup.alpha) : 0f;
                    if (currentAlpha <= ActiveAlphaFloor + 0.001f)
                    {
                        _storyDismissing = false;
                        _storyFadeOutLeft = 0f;
                        _storyFadeOutStartAlpha = 0f;
                        if (_storyGroup != null) _storyGroup.alpha = 0f;
                        SetActive(_story.gameObject, false);
                        return;
                    }
                    _storyDismissing = true;
                    _storyFadeOutStartAlpha = currentAlpha;
                    _storyFadeOutLeft = StoryFadeOutSeconds;
                }
                return;
            }
            _storyDismissing = false;
            _storyFadeOutLeft = 0f;
            _storyFadeOutStartAlpha = 0f;
            if (_storyGroup != null) _storyGroup.alpha = 0f;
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

        private bool Notice(string text, int priority, Sound? sound = null)
        {
            if (Time.unscaledTime < _toastUntil && priority < _noticePriority) return false;
            _notice = text;
            _noticePriority = priority;
            _toastUntil = Time.unscaledTime + (priority >= 2 ? 2f : 1.1f);
            if (sound.HasValue) Play(sound.Value);
            if (_toast != null)
            {
                SetText(_toast, _notice);
                SetColor(_toast, _noticePriority >= 3 ? Danger : Gold);
            }
            if (_feedbackGroup != null) _feedbackGroup.alpha = 1f;
            if (_feedback != null) SetActive(_feedback.gameObject, true);
            return true;
        }

        public void PlayExplosion() => Play(Sound.Explosion, 1.0f);
        public void PlayHeadshot() => Play(Sound.Headshot, 0.92f);
        public void PlayHit() => Play(Sound.Hit, 0.65f);
        public void PlayShell() => Play(Sound.Shell, 0.38f);
        public void PlayMenuMove() => Play(Sound.Shell, 0.24f);
        public void PlayConfirm() => Play(Sound.Confirm, 0.85f);
        public void PlayMenuBack() => Play(Sound.Shutter, 0.36f);
        public void NotifyHeadshotKill() => Notice("爆头击倒！", 2);
        public void NotifyParry() => Notice("左手盾反！手榴弹已弹回", 3, Sound.Headshot);
        public void NotifyNoGrenade() => Notice("当前无手雷 · 第2关第4段补给解锁或暂停作弊解锁", 2);
        public void NotifyGrenadeBlocked() => Notice("手雷被挡住 · 把左手抬到掩体上方再松手", 2, Sound.Headshot);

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
            if (_menuMaterial != null)
            {
                Destroy(_menuMaterial);
                _menuMaterial = null;
            }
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
