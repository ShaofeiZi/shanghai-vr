using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    public enum GamePhase { Ready, Playing, Paused, Transition, Won, Lost }
    public enum GameDifficulty { Casual = 0, Standard = 1, Veteran = 2 }
    public enum EquipmentType { Gun, Camera, Pistol, Rifle, MachineGun, Grenade, Rocket, HeavyGun }
    public enum EnemyRole { Rifleman, Grenadier, Ronin, Suicide, Sniper, MachineGunner, ArmoredCar, Tank, Ninja, Officer, Boss }
    public enum EnemyIntent { Advance, Cover, Aim, Burst, Flank, Charge, Stagger, Reload }
    public enum StageTheme { Bund, Alleys, Warehouse, Headquarters }
    public enum ObjectiveKind { Clear, Defend, Rescue, Demolish }
    public enum EnemyEncounter { None, BladeOfficer, Kameda, SwordMaster, BioSoldier, BioLeader, NinjaDecoy, Ito, Hattori, Hasegawa, PursuitOfficer }
    public enum EnemyEntry { OnFoot, Truck, Motorbike, Boat, Drop, Mounted, Ride }
    public enum ReinforcementGate { Clear, Pressure, OfficerSignal, RescueExit }

    [Serializable]
    public struct StageSpec
    {
        public string Name, Label, Objective, Briefing, BossName;
        public int Count, Chapter;
        public float RigZ, HoldSeconds;
        public StageTheme Theme;
        public ObjectiveKind ObjectiveKind;
        public bool MovingEncounter;
    }

    [Serializable]
    public struct WeaponSpec
    {
        public string Name;
        public int Capacity, Damage, UnlockStage;
        public float FireInterval, ReloadSeconds, BlastRadius;
        public bool Automatic;
    }

    // A checkpoint is a mission START, never a snapshot of moving enemies or ammunition.
    // Statistics belong only to completed missions; replaying a completed mission cannot farm them.
    [Serializable]
    public class CampaignCheckpoint
    {
        public int Version, Seed, StageIndex, UnlockedStage, CompletedStages;
        public bool CompletedCampaign;
        public int Score, Shots, Hits, Kills, Headshots, Photos, Captures;
        public float Elapsed;

        public CampaignCheckpoint Copy() => (CampaignCheckpoint)MemberwiseClone();
    }

    [Serializable]
    public class EnemyState
    {
        public string Id;
        public Vector3 Pos;
        public int Dir;
        public float Limit, Pace, Walked;
        public int Hp;
        public bool Officer;
        public float SpawnAt;
        public bool Active, Dead, Captured, Moving;
        public float Age, DeathAge, FireIn, Interval;
        public EnemyRole Role;
        public EnemyIntent Intent;
        public bool Crouched;
        public Vector3 Facing = Vector3.forward;
        public float Suppression;
        public bool HasLineOfSight = true;
        public int MaxHp;
        public float Warning;
        public int Wave, Squad, CoverIndex, BurstLeft, AttackCycle;
        public Vector3 CoverPosition, Destination;
        public float IntentTime, StaggerLeft;
        public EnemyEncounter Encounter;
        public EnemyEntry Entry;
        public bool IsCaptor, Retreated;
        public string DisplayName, PredecessorId;
        public int BossPhase;
        public float PhaseLeft;
        public bool Removed => Dead || Captured || Retreated;
        public bool IsPresent => Active && !Removed;
        public bool IsVehicle => Role == EnemyRole.ArmoredCar || Role == EnemyRole.Tank;
    }

    public struct SimEvent
    {
        public string Kind;
        public string EnemyId;
        public int Damage;
    }

    public class GameSimulation
    {
        public const int MagazineSize = 30;
        public const float PhotoDelay = 1.4f;
        public const int CheckpointVersion = 2;
        public const int MaxConcurrentEnemies = 8;
        private const int FullCampaignMask = (1 << 16) - 1;

        // Per-location compositions calibrated against same-mission changes in the PC
        // recording's skull counter (not its cross-mission absolute value). These are
        // authored VR counts, not data extracted from the original executable.
        private static readonly int[,] StationSizes = {
            {12,14,14,16}, {22,34,30,34}, {26,30,32,40}, {50,66,60,76},
            {24,29,31,36}, {32,44,42,54}, {42,51,46,61}, {50,54,58,78},
            {44,58,50,60}, {40,46,46,52}, {29,31,35,37}, {34,44,48,58},
            {13,14,14,19}, {40,46,44,58}, {49,60,62,81}, {36,44,44,52}
        };
        public string ReplayBadges()
        {
            string b = "";
            if ((Shots > 0 && Hits * 100 >= Shots * 65) || PrecisionRefunds >= 3) b += "神准 ";
            if (TacticalInterrupts >= 2 || MultiKillBlasts >= 1) b += "破局 ";
            if (Health >= 75) b += "稳守";
            return b.Trim();
        }
        public string ReplayBadgeGoalHint()
        {
            bool sharp = (Shots > 0 && Hits * 100 >= Shots * 65) || PrecisionRefunds >= 3;
            if (!sharp) return $"下次目标:命中65%或回弹{PrecisionRefunds}/3";
            bool breaker = TacticalInterrupts >= 2 || MultiKillBlasts >= 1;
            if (!breaker) return $"下次目标:打断{TacticalInterrupts}/2或多杀1次";
            if (Health < 75) return $"下次目标:通关生命≥75(当前{Health})";
            return "";
        }
        public static int GetStationCount(int stage,int beat) => StationSizes[stage,beat];
        public static int GetSquadCount(int stage,int beat) => (GetStationCount(stage,beat)+7)/8;
        private static int RescueExitSquad(int stage,int beat)
        {
            int groups=GetSquadCount(stage,beat);
            return CampaignRoute.Has(stage,beat,RouteFeature.Hostage) && (stage == 6 || stage == 5) ? groups-1 : groups;
        }
        private static ReinforcementGate GetSquadGate(int stage,int beat,int squad)
        {
            if (squad==RescueExitSquad(stage,beat)) return ReinforcementGate.RescueExit;
            if ((stage==1 || stage==4 || stage==9 || stage==13) && squad%3==1) return ReinforcementGate.OfficerSignal;
            if (squad+1==GetSquadCount(stage,beat)) return ReinforcementGate.Clear;
            return (squad+beat)%3==0 ? ReinforcementGate.Clear : ReinforcementGate.Pressure;
        }
        public static readonly StageSpec[] Stages =
        {
            Stage(0, "牛刀小试", ObjectiveKind.Defend, 24, "保护大北电报公司通信", "拦截投弹，阻止浪人冲近，最后击退持刀军官。", "持刀军官"),
            Stage(1, "百万黄金", ObjectiveKind.Clear, 24, "阻止汇丰银行黄金被夺", "清除银行外围守军；军官会在掩体间短暂露头。", "银行前军官"),
            Stage(2, "投鼠忌器", ObjectiveKind.Rescue, 28, "救出银行金库人质", "控制两侧与高处火力，勿误伤人质。清场和救援都完成后才能推进。", "金库挟持者"),
            Stage(3, "围城打援", ObjectiveKind.Defend, 32, "伏击码头运金增援", "龟田首次倒下是假死，等待再现后才能结束伏击。", "龟田大佐"),
            Stage(4, "血浓于水", ObjectiveKind.Defend, 28, "保护中国银行侨胞捐款", "捣毁附近据点，优先阻止携带炸药的敢死队接近。", "据点军官"),
            Stage(5, "亡羊补牢", ObjectiveKind.Rescue, 28, "救出跑马场筹款侨胞", "识别人质，压制重机枪与装甲车。救援终战没有独立首领。"),
            Stage(6, "犁庭扫穴", ObjectiveKind.Rescue, 32, "救出秘密基地被押侨胞", "使用新获得的轻机枪，击退追兵，掩护分批撤离。"),
            Stage(7, "力挽狂澜", ObjectiveKind.Rescue, 32, "救出联合教堂筹款负责人", "先救人，再以火箭筒击败末段两辆装甲车。", "双装甲车"),
            Stage(8, "咽喉要道", ObjectiveKind.Defend, 28, "夺取并守住白渡桥", "使用固定重机枪压制桥头，处理爆破兵和最后的装甲目标。", "桥头装甲目标"),
            Stage(9, "耀武扬威", ObjectiveKind.Clear, 32, "突入日军使馆区", "地面浪人与高处投弹手配合，末段强化装甲车拦路。", "强化装甲车"),
            Stage(10, "不动如山", ObjectiveKind.Clear, 32, "清剿神道盟浪人据点", "三名新阴流高手依次出战，进攻时才会露出破绽。", "三名新阴流高手"),
            Stage(11, "魅影重重", ObjectiveKind.Clear, 32, "调查军官俱乐部实验", "耐打的生化兵缓慢接近，清除外围后面对双头目。", "生化部队双头目"),
            Stage(12, "风驰电掣", ObjectiveKind.Clear, 32, "乘车追击长谷川清", "舒适改编：视点不被强制转动，追车火力从两侧连续移动出现。"),
            Stage(13, "伊贺上忍", ObjectiveKind.Clear, 32, "阻击摩托化增援", "先击破忍者分身，再抓住本体进攻窗口；暗器可拦截。", "伊藤鬼佐"),
            Stage(14, "九死一生", ObjectiveKind.Clear, 32, "突入司令部，击毁97式坦克", "沿池边、高台与长廊夺取机枪阵地，突破广场坦克防线。", "97式坦克"),
            Stage(15, "国士无双", ObjectiveKind.Clear, 32, "追入官邸，阻断敌军指挥", "服部千军会再度迎战；最后不要被长谷川清的假意求饶欺骗。", "服部千军 / 长谷川清"),
        };

        private static StageSpec Stage(int index, string name, ObjectiveKind objective, int count,
            string goal, string briefing, string boss = "")
        {
            string[] chapters = { "狭路相逢", "同仇敌忾", "群魔乱舞", "独力回天" };
            return new StageSpec
            {
                Name = name, Label = chapters[index / 4], Chapter = index / 4,
                Count = StationSizes[index,0]+StationSizes[index,1]+StationSizes[index,2]+StationSizes[index,3],
                RigZ = 6f - index * 140f, Theme = (StageTheme)(index / 4),
                ObjectiveKind = objective, Objective = goal, Briefing = briefing, BossName = boss,
                HoldSeconds = objective == ObjectiveKind.Defend ? 75f + index * 3f : 35f,
                MovingEncounter = index == 12
            };
        }

        private static readonly WeaponSpec[] Weapons =
        {
            Weapon("汤姆森冲锋枪", 30, 2, .13f, 1.25f, true, 0),
            Weapon("折叠捕获相机", 0, 0, PhotoDelay, 0f, false, 0),
            Weapon("毛瑟半自动手枪", 10, 2, .3f, 1.1f, false, 0),
            Weapon("毛瑟狙击步枪", 5, 4, .85f, 1.8f, false, 1),
            Weapon("捷克ZB-26轻机枪", 50, 2, .11f, 2.4f, true, 6),
            Weapon("手榴弹", 6, 12, .9f, 0f, false, 1, 3.8f),
            Weapon("巴祖卡火箭筒", 1, 40, 1.1f, 2.8f, false, 7, 4.5f),
            Weapon("马克沁二四式重机枪", 250, 4, .075f, 3.4f, true, 5)
        };
        private static WeaponSpec Weapon(string name, int capacity, int damage, float interval,
            float reload, bool automatic, int unlock, float blast = 0f) => new WeaponSpec
        {
            Name = name, Capacity = capacity, Damage = damage, FireInterval = interval,
            ReloadSeconds = reload, Automatic = automatic, UnlockStage = unlock, BlastRadius = blast
        };
        public static WeaponSpec GetWeapon(EquipmentType equipment) =>
            (int)equipment >= 0 && (int)equipment < Weapons.Length ? Weapons[(int)equipment] : default(WeaponSpec);
        public WeaponSpec CurrentWeapon => GetWeapon(Equipment);
        // The left hand reads the same grenade slot without switching or reloading the right-hand weapon.
        public int GrenadeCount => Equipment == EquipmentType.Grenade ? Ammo : _ammo[(int)EquipmentType.Grenade];
        public int GrenadeThrows { get; private set; }
        public StageSpec CurrentStage => Stages[Mathf.Clamp(StageIndex, 0, Stages.Length - 1)];
        public static int TotalEnemies
        {
            get { int total = 0; foreach (var stage in Stages) total += stage.Count; return total; }
        }
        public EquipmentType[] AvailableWeapons
        {
            get
            {
                var items = new List<EquipmentType>(8);
                foreach (EquipmentType weapon in Enum.GetValues(typeof(EquipmentType)))
                    if (IsWeaponAvailable(weapon)) items.Add(weapon);
                return items.ToArray();
            }
        }
        public int UnlockedStage
        {
            get => _unlockedStage;
            set => _unlockedStage = Mathf.Clamp(value, 0, Stages.Length - 1);
        }
        public bool CompletedCampaign => _campaign.CompletedStages == FullCampaignMask;
        public float ObjectiveProgress { get; private set; }
        public bool ObjectiveComplete => ObjectiveProgress >= 1f;
        public int ObjectiveHealth { get; private set; }
        public string FailureReason { get; private set; } = "";
        public int RouteIndex => _wave;
        public float RouteZ => CampaignRoute.Z(StageIndex, RouteIndex);
        public float RouteTime => _waveTime;
        public int SquadIndex { get; private set; }
        public float SquadTime { get; private set; }
        public int SquadCount => GetSquadCount(StageIndex, RouteIndex);
        public float EscortProgress { get; private set; }
        public bool SupplyCollected { get; private set; }
        public int TacticalInterrupts { get; private set; }
        public int PrecisionRefunds { get; private set; }
        public int MultiKillBlasts { get; private set; }
        public int LastBlastKills { get; private set; }
        public int LastBlastHeal { get; private set; }
        public int CarBlastEvents { get; private set; }
        public int LastCarBlastSuppressed { get; private set; }
        public bool OfficerRallying { get; private set; }
        public bool Stage7EscortSuppressed { get; private set; }
        public bool LegacyCameraEnabled { get; set; }
        public EquipmentType SupplyWeapon
        {
            get
            {
                if (HasRoute(RouteFeature.Mount)) return EquipmentType.HeavyGun;
                if (StageIndex == 0) return EquipmentType.Gun;
                if (StageIndex == 1) return EquipmentType.Rifle;
                if (StageIndex == 6 && RouteIndex == 1) return EquipmentType.MachineGun;
                if (StageIndex == 7 && RouteIndex >= 2 || StageIndex >= 8) return EquipmentType.Rocket;
                return IsWeaponAvailable(EquipmentType.MachineGun) ? EquipmentType.MachineGun : EquipmentType.Gun;
            }
        }

        public int Seed = 1937;
        public GamePhase Phase = GamePhase.Ready;
        public int StageIndex;
        public float StageTime, Elapsed;
        public int Health = 100, Ammo = 10, Reserve = -1;
        public EquipmentType Equipment = EquipmentType.Pistol;
        public int Photos, Captures;
        public float PhotoLeft;
        public int Score, Shots, Hits, Kills, Headshots, Combo;
        public float ComboAt = -10f, Cooldown, ReloadLeft, TransitionLeft;
        public bool CheatGodMode;
        public bool CheatNoReload;
        public GameDifficulty Difficulty = GameDifficulty.Standard;
        public Func<EnemyState, Vector3, float, Vector3> PathStepper;
        public Func<int, Vector3, Vector3> CoverResolver;
        public List<EnemyState> Enemies = new List<EnemyState>();

        private GamePhase _phaseBeforePause = GamePhase.Playing;
        private bool _cheatAllWeaponsUnlocked;
        private readonly int[] _ammo = new int[8], _reserve = new int[8];
        private readonly bool[] _owned = new bool[8];
        private int _unlockedStage, _wave;
        private float _waveTime;
        private float _spawnCooldown;
        private CampaignCheckpoint _campaign;
        private int _beatScore, _beatShots, _beatHits, _beatKills, _beatHeadshots, _beatPhotos, _beatCaptures, _beatGrenadeThrows;
        private int _beatInterrupts, _beatRefunds, _beatMultiKillBlasts;
        private float _beatElapsed, _beatStageTime;
        private readonly int[] _beatAmmo = new int[8], _beatReserve = new int[8];
        private readonly bool[] _beatOwned = new bool[8];

        public GameSimulation(int seed = 1937) { Seed = seed; Reset(); }

        public void Reset()
        {
            _campaign = new CampaignCheckpoint { Version = CheckpointVersion, Seed = Seed };
            UnlockedStage = 0;
            _cheatAllWeaponsUnlocked = false;
            LoadMission(0);
            Phase = GamePhase.Ready;
        }

        public void StartGame() { if (Phase == GamePhase.Ready) StartMission(StageIndex); }
        public void StartMission(int stage)
        {
            if (stage < 0 || stage >= Stages.Length || stage > UnlockedStage) return;
            LoadMission(stage);
        }
        public void RetryMission() => StartMission(StageIndex);

        public void RetryCurrentBeat()
        {
            StageIndex = Mathf.Clamp(StageIndex, 0, Stages.Length - 1);
            _wave = Mathf.Clamp(_wave, 0, CampaignRoute.Count - 1);
            Score = _beatScore; Shots = _beatShots; Hits = _beatHits;
            Kills = _beatKills; Headshots = _beatHeadshots;
            Photos = _beatPhotos; Captures = _beatCaptures;
            GrenadeThrows = _beatGrenadeThrows;
            TacticalInterrupts = _beatInterrupts;
            PrecisionRefunds = _beatRefunds;
            MultiKillBlasts = _beatMultiKillBlasts;
            LastBlastKills = 0;
            LastBlastHeal = 0;
            LastCarBlastSuppressed = 0;
            OfficerRallying = false;
            Stage7EscortSuppressed = false;
            Elapsed = _beatElapsed; StageTime = _beatStageTime;
            _waveTime = 0f;
            SquadIndex = 0;
            SquadTime = _spawnCooldown = 0f;
            EscortProgress = 0f;
            SupplyCollected = false;
            Health = 100;
            ObjectiveHealth = CurrentStage.ObjectiveKind == ObjectiveKind.Demolish ? 120 : HasRoute(RouteFeature.Hostage) ? 2 : 100;
            ObjectiveProgress = _wave / (float)CampaignRoute.Count;
            FailureReason = "";
            Combo = 0;
            ComboAt = -10f;
            Cooldown = ReloadLeft = PhotoLeft = TransitionLeft = 0f;
            _phaseBeforePause = GamePhase.Playing;
            var fresh = MakeEnemies(StageIndex, Seed);
            if (Enemies == null || Enemies.Count != fresh.Count)
            {
                Enemies = fresh;
                foreach (var e in Enemies)
                    if (e.Wave < _wave) { e.Dead = true; e.Active = false; }
            }
            else
            {
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i].Wave == _wave) Enemies[i] = fresh[i];
            }
            Array.Copy(_beatOwned, _owned, _owned.Length);
            Array.Copy(_beatAmmo, _ammo, _ammo.Length);
            Array.Copy(_beatReserve, _reserve, _reserve.Length);
            if (_cheatAllWeaponsUnlocked) CheatUnlockAllWeapons();
            if (!IsWeaponAvailable(Equipment)) Equipment = EquipmentType.Pistol;
            Ammo = _ammo[(int)Equipment];
            Reserve = _reserve[(int)Equipment];
            Phase = GamePhase.Playing;
        }

        private void CaptureBeatSnapshot()
        {
            _ammo[(int)Equipment] = Ammo;
            _reserve[(int)Equipment] = Reserve;
            _beatScore = Score; _beatShots = Shots; _beatHits = Hits;
            _beatKills = Kills; _beatHeadshots = Headshots;
            _beatPhotos = Photos; _beatCaptures = Captures;
            _beatGrenadeThrows = GrenadeThrows;
            _beatInterrupts = TacticalInterrupts;
            _beatRefunds = PrecisionRefunds;
            _beatMultiKillBlasts = MultiKillBlasts;
            _beatElapsed = Elapsed; _beatStageTime = StageTime;
            Array.Copy(_ammo, _beatAmmo, _ammo.Length);
            Array.Copy(_reserve, _beatReserve, _reserve.Length);
            Array.Copy(_owned, _beatOwned, _owned.Length);
        }

        public void CheatUnlockAllWeapons()
        {
            _cheatAllWeaponsUnlocked = true;
            GrantWeapon(EquipmentType.Pistol);
            GrantWeapon(EquipmentType.Gun);
            GrantWeapon(EquipmentType.Rifle);
            GrantWeapon(EquipmentType.MachineGun);
            GrantWeapon(EquipmentType.Grenade);
            GrantWeapon(EquipmentType.Rocket);
            for (int i = 0; i < Weapons.Length; i++)
            {
                if (!_owned[i]) continue;
                _ammo[i] = Weapons[i].Capacity;
                if (i == (int)EquipmentType.Pistol) _reserve[i] = -1;
                else if (i == (int)EquipmentType.Rocket) _reserve[i] = 12;
                else if (i == (int)EquipmentType.Grenade) _reserve[i] = 0;
                else if (i != (int)EquipmentType.HeavyGun) _reserve[i] = Weapons[i].Capacity * 6;
            }
            Ammo = _ammo[(int)Equipment];
            Reserve = _reserve[(int)Equipment];
            Health = 100;
            ReloadLeft = 0f;
        }

        public void CheatGrantGrenades()
        {
            GrantWeapon(EquipmentType.Grenade);
            int idx = (int)EquipmentType.Grenade;
            _ammo[idx] = Weapons[idx].Capacity;
            if (Equipment == EquipmentType.Grenade) Ammo = _ammo[idx];
        }

        public bool CheatSkipBeat()
        {
            if (Phase != GamePhase.Playing && Phase != GamePhase.Paused && Phase != GamePhase.Lost) return false;
            foreach (var e in Enemies)
                if (e.Wave == _wave && !e.Removed) { e.Dead = true; e.Active = false; e.Moving = false; e.Warning = 0f; }
            if (_wave < CampaignRoute.Count - 1)
            {
                if (Equipment == EquipmentType.HeavyGun) Equip(EquipmentType.Pistol);
                _owned[(int)EquipmentType.HeavyGun] = false;
                _ammo[(int)EquipmentType.HeavyGun] = _reserve[(int)EquipmentType.HeavyGun] = 0;
                _wave++;
                _waveTime = 0f;
                SquadIndex = 0;
                SquadTime = _spawnCooldown = 0f;
                EscortProgress = 0f;
                ObjectiveHealth = HasRoute(RouteFeature.Hostage) ? 2 : 100;
                SupplyCollected = false;
                ObjectiveProgress = _wave / (float)CampaignRoute.Count;
                Health = 100;
                Phase = GamePhase.Playing;
                if (_cheatAllWeaponsUnlocked) CheatUnlockAllWeapons();
                CaptureBeatSnapshot();
                return true;
            }
            return CheatSkipStage();
        }

        public bool CheatSkipStage()
        {
            int next = Mathf.Min(Stages.Length - 1, StageIndex + 1);
            if (next == StageIndex) return false;
            UnlockedStage = Mathf.Max(UnlockedStage, next);
            LoadMission(next);
            return true;
        }

        private void LoadMission(int stage)
        {
            StageIndex = stage;
            _campaign.StageIndex = stage;
            _campaign.UnlockedStage = UnlockedStage;
            _campaign.CompletedCampaign = CompletedCampaign;
            _campaign.Seed = Seed;
            RestoreCampaignStats();
            StageTime = _waveTime = 0f; _wave = 0;
            SquadIndex = 0; SquadTime = _spawnCooldown = 0f;
            EscortProgress = 0f; SupplyCollected = false;
            Health = 100;
            ObjectiveHealth = CurrentStage.ObjectiveKind == ObjectiveKind.Demolish ? 120 : HasRoute(RouteFeature.Hostage) ? 2 : 100;
            ObjectiveProgress = 0f;
            FailureReason = "";
            Combo = 0; ComboAt = -10f;
            Cooldown = ReloadLeft = PhotoLeft = TransitionLeft = 0f;
            GrenadeThrows = 0;
            TacticalInterrupts = PrecisionRefunds = MultiKillBlasts = LastBlastKills = LastBlastHeal = CarBlastEvents = LastCarBlastSuppressed = 0;
            LastCarBlastSuppressed = 0;
            OfficerRallying = false;
            Stage7EscortSuppressed = false;
            _phaseBeforePause = GamePhase.Playing;
            Array.Clear(_ammo, 0, _ammo.Length); Array.Clear(_reserve, 0, _reserve.Length);
            Array.Clear(_owned, 0, _owned.Length);
            Equipment = EquipmentType.Pistol; Ammo = 0; Reserve = -1;
            GrantWeapon(EquipmentType.Pistol);
            // Mission-start checkpoints include only weapons acquired in earlier authored missions.
            if (stage > 0) GrantWeapon(EquipmentType.Gun);
            if (stage > 1) { GrantWeapon(EquipmentType.Rifle); GrantWeapon(EquipmentType.Grenade); }
            if (stage > 6) GrantWeapon(EquipmentType.MachineGun);
            if (stage > 7) GrantWeapon(EquipmentType.Rocket);
            if (_cheatAllWeaponsUnlocked) CheatUnlockAllWeapons();
            Enemies = MakeEnemies(stage, Seed);
            Phase = GamePhase.Playing;
            CaptureBeatSnapshot();
        }

        private void RestoreCampaignStats()
        {
            Score = _campaign.Score; Shots = _campaign.Shots; Hits = _campaign.Hits;
            Kills = _campaign.Kills; Headshots = _campaign.Headshots;
            Photos = _campaign.Photos; Captures = _campaign.Captures; Elapsed = _campaign.Elapsed;
        }

        public bool IsWeaponAvailable(EquipmentType weapon)
        {
            int index = (int)weapon;
            if (index < 0 || index >= Weapons.Length) return false;
            if (weapon == EquipmentType.Camera) return LegacyCameraEnabled;
            return _owned[index] && (weapon != EquipmentType.HeavyGun || HasRoute(RouteFeature.Mount));
        }
        private bool HasRoute(RouteFeature feature) => CampaignRoute.Has(StageIndex, RouteIndex, feature);
        private void GrantWeapon(EquipmentType weapon)
        {
            int index = (int)weapon;
            if (_owned[index]) return;
            _owned[index] = true; _ammo[index] = Weapons[index].Capacity;
            _reserve[index] = weapon == EquipmentType.Pistol ? -1 : weapon == EquipmentType.Grenade ||
                weapon == EquipmentType.HeavyGun ? 0 : weapon == EquipmentType.Rocket ? 5 : Weapons[index].Capacity * 3;
            if (Equipment == weapon) { Ammo = _ammo[index]; Reserve = _reserve[index]; }
        }
        public bool CollectSupply()
        {
            if (Phase != GamePhase.Playing || SupplyCollected || !HasRoute(RouteFeature.Supply | RouteFeature.Mount)) return false;
            if (HasRoute(RouteFeature.Mount) && Enemies.Exists(e => e.Wave == RouteIndex &&
                e.Entry == EnemyEntry.Mounted && !e.Removed)) return false;
            if (StageIndex == 7 && RouteIndex == 2 && EscortProgress < 1f) return false;
            var weapon = SupplyWeapon;
            bool owned = IsWeaponAvailable(weapon);
            GrantWeapon(weapon);
            if (owned && weapon != EquipmentType.HeavyGun)
            {
                int index = (int)weapon;
                if (Equipment == weapon) { _ammo[index] = Ammo; _reserve[index] = Reserve; }
                _reserve[index] = Mathf.Min(Weapons[index].Capacity * 6, _reserve[index] +
                    (weapon == EquipmentType.Rocket ? 2 : Weapons[index].Capacity));
                if (Equipment == weapon) Reserve = _reserve[index];
            }
            if (StageIndex == 1 && RouteIndex == 3) GrantWeapon(EquipmentType.Grenade);
            if (HasRoute(RouteFeature.Supply))
            {
                Health = Mathf.Min(100, Health + 15);
                if (_owned[(int)EquipmentType.Grenade])
                {
                    int index = (int)EquipmentType.Grenade;
                    _ammo[index] = Mathf.Min(Weapons[index].Capacity,
                        (Equipment == EquipmentType.Grenade ? Ammo : _ammo[index]) + 2);
                    if (Equipment == EquipmentType.Grenade) Ammo = _ammo[index];
                }
                if (_owned[(int)EquipmentType.Rifle])
                {
                    int rIdx = (int)EquipmentType.Rifle;
                    if (Equipment == EquipmentType.Rifle) _reserve[rIdx] = Reserve;
                    _reserve[rIdx] = Mathf.Min(Weapons[rIdx].Capacity * 6, _reserve[rIdx] + Weapons[rIdx].Capacity);
                    if (Equipment == EquipmentType.Rifle) Reserve = _reserve[rIdx];
                }
            }
            SupplyCollected = true;
            return true;
        }

        public bool Equip(EquipmentType target)
        {
            if (Phase != GamePhase.Playing || Equipment == target) return false;
            // Explicit legacy API opt-in; ordinary equipment cycling never introduces the camera.
            if (target == EquipmentType.Camera) LegacyCameraEnabled = true;
            if (!IsWeaponAvailable(target)) return false;
            _ammo[(int)Equipment] = Ammo; _reserve[(int)Equipment] = Reserve;
            Equipment = target; Ammo = _ammo[(int)target]; Reserve = _reserve[(int)target];
            ReloadLeft = 0f;
            return true;
        }
        public bool NextEquipment(int direction)
        {
            if (direction == 0 || Phase != GamePhase.Playing) return false;
            var available = AvailableWeapons;
            int current = Array.IndexOf(available, Equipment);
            return Equip(available[(current + (direction > 0 ? 1 : available.Length - 1)) % available.Length]);
        }
        public bool ToggleEquipment() => LegacyCameraEnabled &&
            Equip(Equipment == EquipmentType.Camera ? EquipmentType.Pistol : EquipmentType.Camera);

        public bool TryThrowGrenadeIndependent()
        {
            int index = (int)EquipmentType.Grenade;
            // When grenades are already in the right hand, the legacy trigger owns their cadence.
            if (Phase != GamePhase.Playing || Equipment == EquipmentType.Grenade ||
                !IsWeaponAvailable(EquipmentType.Grenade) || (!CheatNoReload && GrenadeCount <= 0)) return false;
            if (!CheatNoReload) _ammo[index] = Mathf.Max(0, _ammo[index] - 1);
            else _ammo[index] = Mathf.Max(1, Weapons[index].Capacity);
            Shots++; GrenadeThrows++;
            // Deliberately leave Equipment, Ammo, Reserve, Cooldown and ReloadLeft untouched.
            return true;
        }

        public void TogglePause()
        {
            if (Phase == GamePhase.Playing || Phase == GamePhase.Transition)
            { _phaseBeforePause = Phase; Phase = GamePhase.Paused; }
            else if (Phase == GamePhase.Paused) Phase = _phaseBeforePause;
        }

        public bool RequestReload()
        {
            if (Phase != GamePhase.Playing || Equipment == EquipmentType.Camera || Equipment == EquipmentType.Grenade ||
                ReloadLeft > 0f || Ammo >= CurrentWeapon.Capacity ||
                (Equipment != EquipmentType.Pistol && Reserve <= 0)) return false;
            ReloadLeft = CurrentWeapon.ReloadSeconds;
            return true;
        }

        public bool ApplyPlayerDamage(int amount)
        {
            if (Phase != GamePhase.Playing || amount <= 0) return false;
            if (CheatGodMode) return false;
            if (Difficulty == GameDifficulty.Casual && amount < int.MaxValue / 2)
                amount = Mathf.Max(1, Mathf.RoundToInt(amount * 0.72f));
            else if (Difficulty == GameDifficulty.Veteran && amount < int.MaxValue / 2)
                amount = Mathf.RoundToInt(amount * 1.25f);
            Health = Mathf.Max(0, Health - amount);
            if (Health == 0) Lose("生命值耗尽");
            return true;
        }
        public void DamageObjective(int damage)
        {
            if (Phase != GamePhase.Playing || CurrentStage.ObjectiveKind != ObjectiveKind.Demolish || damage <= 0) return;
            ObjectiveHealth = Mathf.Max(0, ObjectiveHealth - damage);
            ObjectiveProgress = 1f - ObjectiveHealth / 120f;
        }
        public void DamageCivilian(int damage) => HitCivilian(damage);
        public void HitCivilian(int damage)
        {
            if (Phase != GamePhase.Playing || !HasRoute(RouteFeature.Civilian | RouteFeature.Hostage) ||
                EscortProgress >= 1f || damage <= 0) return;
            ObjectiveHealth = Mathf.Max(0, ObjectiveHealth - damage);
            if (ObjectiveHealth == 0) Lose(HasRoute(RouteFeature.Hostage) ? "人质遇难，任务失败" : "误伤平民，任务失败");
        }
        private void Lose(string reason) { FailureReason = reason; Phase = GamePhase.Lost; }

        public bool TryTakePhoto(string hitEnemyId, out bool captured)
        {
            captured = false;
            if (Phase != GamePhase.Playing || Equipment != EquipmentType.Camera || !LegacyCameraEnabled || PhotoLeft > 0f) return false;
            Photos++; PhotoLeft = PhotoDelay;
            var enemy = Target(hitEnemyId);
            if (enemy != null && !enemy.IsVehicle && enemy.Role != EnemyRole.Boss && enemy.Encounter == EnemyEncounter.None)
            {
                enemy.Captured = true; enemy.Moving = false; enemy.Warning = 0f;
                Captures++; Score += 120; captured = true;
            }
            return true;
        }

        public bool TryShoot(string hitEnemyId, bool headshot, out bool hit, out bool killed, out bool autoReload)
        {
            hit = killed = autoReload = false;
            if (Phase != GamePhase.Playing || Equipment == EquipmentType.Camera || !IsWeaponAvailable(Equipment) ||
                Cooldown > 0f || ReloadLeft > 0f) return false;
            if (CheatNoReload)
            {
                if (Ammo <= 0) Ammo = Mathf.Max(1, CurrentWeapon.Capacity);
            }
            else
            {
                if (Ammo <= 0) { autoReload = RequestReload(); return false; }
                Ammo--;
            }
            Shots++; Cooldown = CurrentWeapon.FireInterval;
            var enemy = Target(hitEnemyId);
            if (enemy != null)
            {
                hit = CanHurt(enemy);
                if (!hit) return true;
                Hits++;
                bool critical = headshot && !enemy.IsVehicle;
                killed = Hurt(enemy, CurrentWeapon.Damage * (critical ? 2 : 1), critical);
                if (killed && critical && CurrentWeapon.BlastRadius == 0f && !CheatNoReload && Ammo < CurrentWeapon.Capacity)
                {
                    Ammo++;
                    PrecisionRefunds++;
                }
            }
            return true;
        }
        private EnemyState Target(string id) => string.IsNullOrEmpty(id) ? null :
            Enemies.Find(e => e.Id == id && e.Wave == RouteIndex && e.IsPresent);
        private static bool IsPriorityThreat(EnemyState enemy) =>
            enemy.Role == EnemyRole.Grenadier || enemy.Role == EnemyRole.Sniper ||
            enemy.Role == EnemyRole.Ronin || enemy.Role == EnemyRole.Suicide ||
            enemy.Role == EnemyRole.Officer || enemy.Role == EnemyRole.Boss ||
            enemy.Role == EnemyRole.Ninja;
        private void ApplyInterruptShockwave(EnemyState source)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                var other = Enemies[i];
                if (other == source || other.Wave != RouteIndex || !other.IsPresent || other.IsVehicle) continue;
                if ((other.Pos - source.Pos).sqrMagnitude <= 36f)
                {
                    other.Suppression = Mathf.Clamp01(other.Suppression + .42f);
                    if (other.Role == EnemyRole.Ronin) other.StaggerLeft = Mathf.Max(other.StaggerLeft, .45f);
                }
            }
        }
        private bool Hurt(EnemyState enemy, int damage, bool headshot)
        {
            if (!CanHurt(enemy)) return false;
            bool interrupted = enemy.Warning >= .45f && IsPriorityThreat(enemy);
            if (interrupted)
            {
                enemy.Warning = 0f;
                enemy.IntentTime = 0f;
                TacticalInterrupts++;
                Score += 50;
                ApplyInterruptShockwave(enemy);
            }
            enemy.Hp = Mathf.Max(0, enemy.Hp - damage);
            if (enemy.Hp > 0)
            {
                enemy.Suppression = Mathf.Min(1f, enemy.Suppression + .38f);
                if (!enemy.IsVehicle)
                {
                    bool bio = enemy.Encounter == EnemyEncounter.BioSoldier || enemy.Encounter == EnemyEncounter.BioLeader;
                    bool duelBreak = interrupted && (enemy.Encounter == EnemyEncounter.SwordMaster || enemy.Encounter == EnemyEncounter.BioLeader);
                    enemy.StaggerLeft = duelBreak ? .75f : bio && headshot ? .65f : .3f;
                    if (bio && headshot) enemy.Suppression = Mathf.Min(1f, enemy.Suppression + .25f);
                }
                return false;
            }
            if (enemy.Encounter == EnemyEncounter.Hattori && enemy.Wave == 1)
            {
                enemy.Retreated = true; enemy.Active = false; enemy.Moving = false; enemy.Warning = 0f;
                return false;
            }
            if (enemy.Encounter == EnemyEncounter.Kameda && enemy.BossPhase == 0)
            {
                enemy.Hp = 1; enemy.BossPhase = 1; enemy.PhaseLeft = 2.4f;
                enemy.Moving = false; enemy.Warning = 0f; enemy.Crouched = false;
                return false;
            }
            enemy.Dead = true; enemy.Moving = false; enemy.Warning = 0f;
            Kills++;
            Combo = Elapsed - ComboAt < 3f ? Mathf.Min(5, Combo + 1) : 1;
            ComboAt = Elapsed;
            if (Combo >= 3 && Health > 0 && Health < 100) Health = Mathf.Min(100, Health + 3);
            if (headshot) Headshots++;
            Score += headshot ? 150 : 100;
            return true;
        }
        private bool CanHurt(EnemyState enemy)
        {
            if (enemy.PhaseLeft > 0f) return false;
            if (enemy.Encounter == EnemyEncounter.Hasegawa) return enemy.Warning >= .5f;
            bool window = enemy.Encounter == EnemyEncounter.SwordMaster || enemy.Encounter == EnemyEncounter.Ito ||
                enemy.Encounter == EnemyEncounter.Hattori;
            if (enemy.Encounter == EnemyEncounter.Ito && Enemies.Exists(e => e.Wave == RouteIndex &&
                e.Encounter == EnemyEncounter.NinjaDecoy && !e.Removed))
                return false;
            return !window || enemy.Warning >= .55f || enemy.Intent == EnemyIntent.Burst || enemy.StaggerLeft > 0f;
        }
        public bool ApplyExplosion(Vector3 center, float radius, int damage, string[] visibleEnemyIds, bool carBlastSource = false)
        {
            if (Phase != GamePhase.Playing || !Finite(center) || !Finite(radius) || radius <= 0f ||
                damage <= 0 || visibleEnemyIds == null) return false;
            bool hit = false;
            int blastKills = 0;
            // Iterate actual enemies once, so duplicate approval IDs cannot multiply blast damage.
            foreach (var enemy in Enemies)
            {
                if (enemy.Wave != RouteIndex || !enemy.IsPresent || !CanHurt(enemy) || Array.IndexOf(visibleEnemyIds, enemy.Id) < 0) continue;
                float distance = Vector3.Distance(center, enemy.Pos + Vector3.up * (enemy.IsVehicle ? 1f : .9f));
                if (distance > radius) continue;
                int dealt = Mathf.Max(1, (int)(Mathf.Min(damage, 10000) * Mathf.Lerp(1f, .45f, distance / radius)));
                if (Hurt(enemy, dealt, false)) blastKills++;
                hit = true;
            }
            LastCarBlastSuppressed = 0;
            if (carBlastSource && HasRoute(RouteFeature.CarBlast))
            {
                float carShock = radius + 4f;
                int suppressed = 0;
                for (int i = 0; i < Enemies.Count; i++)
                {
                    var other = Enemies[i];
                    if (other.Wave != RouteIndex || !other.IsPresent || other.IsVehicle) continue;
                    if (Vector3.Distance(center, other.Pos + Vector3.up * .9f) <= carShock)
                    {
                        other.Suppression = Mathf.Clamp01(other.Suppression + .35f);
                        suppressed++;
                    }
                }
                LastCarBlastSuppressed = suppressed;
                if (suppressed > 0) CarBlastEvents++;
            }
            LastBlastKills = blastKills;
            LastBlastHeal = 0;
            if (blastKills >= 2)
            {
                MultiKillBlasts++;
                int prevHealth = Health;
                if (Health > 0 && Health < 100) Health = Mathf.Min(100, Health + 5);
                LastBlastHeal = Health - prevHealth;
                float shockRadius = radius + 3.5f;
                for (int i = 0; i < Enemies.Count; i++)
                {
                    var other = Enemies[i];
                    if (other.Wave != RouteIndex || !other.IsPresent || other.IsVehicle) continue;
                    if (Vector3.Distance(center, other.Pos + Vector3.up * .9f) <= shockRadius)
                        other.Suppression = Mathf.Clamp01(other.Suppression + .45f);
                }
            }
            if (hit && Hits < Shots) Hits++;
            // Feedback uses this per-blast result, not the global capped hit statistic.
            return hit;
        }
        public void NotifyNearMiss(Vector3 point, float radius)
        {
            if (Phase != GamePhase.Playing || !Finite(point) || !Finite(radius) || radius <= 0f) return;
            foreach (var enemy in Enemies)
                if (enemy.Wave == RouteIndex && enemy.IsPresent && !enemy.IsVehicle && CanHurt(enemy) &&
                    Vector3.Distance(point, enemy.Pos + Vector3.up) <= radius)
                    enemy.Suppression = Mathf.Clamp01(enemy.Suppression + .48f);
        }
        public void SetEnemyLineOfSight(string id, bool visible)
        {
            var enemy = Target(id);
            if (enemy != null && Phase == GamePhase.Playing) enemy.HasLineOfSight = visible;
        }

        public List<SimEvent> Step(float delta) => Step(delta, new List<SimEvent>());

        // Callers retaining events keep Step(delta)'s independent list. The player reuses its frame buffer.
        public List<SimEvent> Step(float delta, List<SimEvent> events)
        {
            if (events == null) throw new ArgumentNullException(nameof(events));
            events.Clear();
            if (!Finite(delta) || delta <= 0f) return events;
            float dt = Mathf.Min(delta, .05f);
            if (Phase == GamePhase.Transition)
            {
                TransitionLeft = Mathf.Max(0f, TransitionLeft - dt);
                if (TransitionLeft <= 0f)
                { LoadMission(StageIndex + 1); events.Add(new SimEvent { Kind = "stage" }); }
                return events;
            }
            if (Phase != GamePhase.Playing) return events;
            StageTime += dt; Elapsed += dt; _waveTime += dt; SquadTime += dt;
            _spawnCooldown = Mathf.Max(0f, _spawnCooldown - dt);
            Cooldown = Mathf.Max(0f, Cooldown - dt); PhotoLeft = Mathf.Max(0f, PhotoLeft - dt);
            if (Elapsed - ComboAt >= 3f) Combo = 0;
            if (ReloadLeft > 0f)
            {
                ReloadLeft = Mathf.Max(0f, ReloadLeft - dt);
                if (ReloadLeft <= 0f)
                {
                    int missing = Mathf.Max(0, CurrentWeapon.Capacity - Ammo);
                    int amount = Equipment == EquipmentType.Pistol ? missing : Mathf.Min(missing, Mathf.Max(0, Reserve));
                    Ammo += amount;
                    if (Equipment == EquipmentType.Pistol) Reserve = -1;
                    else Reserve -= amount;
                    events.Add(new SimEvent { Kind = "reloaded" });
                }
            }
            int uncontrolled = 0, present = 0;
            bool officerRallying = false;
            bool stage7EscortActive = false;
            bool stage7CarPresent = false;
            bool stage7HadEscort = false;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (!e.IsPresent) continue;
                present++;
                if (e.Wave == RouteIndex && e.Role == EnemyRole.Officer && e.Suppression < .45f) officerRallying = true;
                if (StageIndex == 7 && RouteIndex == 3 && e.Wave == RouteIndex)
                {
                    if (e.Role == EnemyRole.ArmoredCar) stage7CarPresent = true;
                    if (e.Role == EnemyRole.Grenadier || e.Role == EnemyRole.MachineGunner)
                    {
                        stage7HadEscort = true;
                        if (e.Suppression < .45f) stage7EscortActive = true;
                    }
                }
            }
            OfficerRallying = officerRallying;
            Stage7EscortSuppressed = stage7CarPresent && stage7HadEscort && !stage7EscortActive;
            foreach (var enemy in Enemies)
            {
                if (enemy.Wave != RouteIndex) continue;
                if (enemy.Removed) { enemy.DeathAge += dt; continue; }
                if (!enemy.Active && enemy.Squad == SquadIndex && SquadTime >= enemy.SpawnAt &&
                    present < MaxConcurrentEnemies && _spawnCooldown <= 0f)
                {
                    bool predecessorCleared = string.IsNullOrEmpty(enemy.PredecessorId) ||
                        Enemies.Exists(e => e.Id == enemy.PredecessorId && e.Removed);
                    if (enemy.Encounter == EnemyEncounter.Hasegawa)
                        predecessorCleared = Enemies.TrueForAll(e => e == enemy || e.Removed);
                    if (enemy.Encounter == EnemyEncounter.BioLeader)
                        predecessorCleared = Enemies.TrueForAll(e => e.Wave != RouteIndex ||
                            e.Encounter == EnemyEncounter.BioLeader || e.Removed);
                    if (predecessorCleared)
                    {
                        enemy.Active = true; present++; _spawnCooldown = .2f;
                        if (CoverResolver != null && !enemy.IsVehicle && enemy.CoverPosition.y <= 0.1f &&
                            enemy.Entry == EnemyEntry.OnFoot && enemy.Encounter != EnemyEncounter.Hasegawa)
                        {
                            enemy.CoverPosition = CoverResolver(enemy.CoverIndex, enemy.CoverPosition);
                            if (enemy.Intent == EnemyIntent.Advance || enemy.Intent == EnemyIntent.Cover)
                                enemy.Destination = enemy.CoverPosition;
                        }
                        events.Add(new SimEvent { Kind = "spawn", EnemyId = enemy.Id });
                    }
                }
                if (!enemy.Active) continue;
                bool rallied = (officerRallying && !enemy.IsVehicle && HasNearbyRallyingOfficer(enemy)) ||
                    (StageIndex == 7 && RouteIndex == 3 && enemy.Role == EnemyRole.ArmoredCar && stage7EscortActive);
                StepEnemy(enemy, dt, events, rallied);
                if (!enemy.IsPresent) present--;
                if (enemy.IsPresent && enemy.Suppression < .45f && enemy.HasLineOfSight) uncontrolled++;
            }
            int removed = 0, groupSize = 0, guards = 0, guardsRemoved = 0;
            bool captorCleared = true, waveClear = true;
            int rescueExit = RescueExitSquad(StageIndex, RouteIndex);
            foreach (var enemy in Enemies)
            {
                if (enemy.Wave != RouteIndex) continue;
                groupSize++;
                if (enemy.Removed) removed++;
                else { waveClear = false; if (enemy.IsCaptor) captorCleared = false; }
                if (enemy.Squad < rescueExit)
                { guards++; if (enemy.Removed) guardsRemoved++; }
            }
            bool hostage = HasRoute(RouteFeature.Hostage);
            if (HasRoute(RouteFeature.Hostage | RouteFeature.Civilian) && captorCleared &&
                (guardsRemoved == guards || guardsRemoved >= (guards + 1) / 2 && uncontrolled <= 2))
            {
                float escortRate = 1f;
                if (hostage && !OfficerRallying && !Enemies.Exists(e => e.Wave == RouteIndex && e.IsPresent && e.Role == EnemyRole.MachineGunner && e.Suppression < .45f))
                    escortRate = 1.35f;
                EscortProgress = Mathf.Min(1f, EscortProgress + dt * escortRate / (hostage ? 4f : 2.5f));
            }
            float progress = groupSize == 0 ? 1f : removed / (float)groupSize;
            if (hostage) progress = Mathf.Min(progress, EscortProgress);
            ObjectiveProgress = (RouteIndex + progress) / CampaignRoute.Count;
            if (waveClear && (!hostage || EscortProgress >= 1f))
            {
                // Optional items cannot strand a route if their physical pickup is inaccessible.
                CollectSupply();
                if (RouteIndex < CampaignRoute.Count - 1)
                {
                    if (Equipment == EquipmentType.HeavyGun) Equip(EquipmentType.Pistol);
                    _owned[(int)EquipmentType.HeavyGun] = false;
                    _ammo[(int)EquipmentType.HeavyGun] = _reserve[(int)EquipmentType.HeavyGun] = 0;
                    _wave++; _waveTime = 0f; SquadIndex = 0; SquadTime = _spawnCooldown = 0f;
                    EscortProgress = 0f; ObjectiveHealth = HasRoute(RouteFeature.Hostage) ? 2 : 100; SupplyCollected = false;
                    CaptureBeatSnapshot();
                    events.Add(new SimEvent { Kind = "route" });
                }
                else { ObjectiveProgress = 1f; FinishMission(events); }
            }
            else if (SquadIndex + 1 < SquadCount && CanReleaseSquad())
            {
                SquadIndex++; SquadTime = 0f;
                events.Add(new SimEvent { Kind = "squad" });
            }
            return events;
        }
        private bool CanReleaseSquad()
        {
            int remaining = 0;
            bool officerSignalled = false;
            foreach (var enemy in Enemies)
            {
                if (enemy.Wave != RouteIndex || enemy.Squad > SquadIndex || enemy.Removed) continue;
                // Every member of an opened squad must enter before another squad can open.
                if (!enemy.Active) return false;
                remaining++;
                if (enemy.Squad == SquadIndex && enemy.Role == EnemyRole.Officer &&
                    enemy.Age >= 3f && enemy.Suppression < .45f) officerSignalled = true;
            }
            switch (GetSquadGate(StageIndex, RouteIndex, SquadIndex + 1))
            {
                case ReinforcementGate.Pressure: return remaining <= 2;
                case ReinforcementGate.OfficerSignal:
                    return remaining == 0 || officerSignalled && remaining < MaxConcurrentEnemies;
                case ReinforcementGate.RescueExit: return EscortProgress >= 1f && remaining <= 2;
                default: return remaining == 0;
            }
        }
        private void FinishMission(List<SimEvent> events)
        {
            if ((_campaign.CompletedStages & (1 << StageIndex)) == 0)
            {
                _campaign.Score = Score; _campaign.Shots = Shots; _campaign.Hits = Hits;
                _campaign.Kills = Kills; _campaign.Headshots = Headshots;
                _campaign.Photos = Photos; _campaign.Captures = Captures; _campaign.Elapsed = Elapsed;
                _campaign.CompletedStages |= 1 << StageIndex;
            }
            else RestoreCampaignStats();
            UnlockedStage = Mathf.Max(UnlockedStage, Mathf.Min(Stages.Length - 1, StageIndex + 1));
            _campaign.UnlockedStage = UnlockedStage;
            _campaign.CompletedCampaign = CompletedCampaign;
            bool last = StageIndex == Stages.Length - 1;
            Phase = last ? GamePhase.Won : GamePhase.Transition;
            TransitionLeft = last ? 0f : 2.2f;
            events.Add(new SimEvent { Kind = last ? "won" : "transition" });
        }

        public CampaignCheckpoint CreateCheckpoint()
        {
            var checkpoint = _campaign.Copy();
            checkpoint.Version = CheckpointVersion; checkpoint.Seed = Seed;
            bool transition = Phase == GamePhase.Transition || Phase == GamePhase.Paused && _phaseBeforePause == GamePhase.Transition;
            checkpoint.StageIndex = transition ? Mathf.Min(Stages.Length - 1, StageIndex + 1) : StageIndex;
            checkpoint.UnlockedStage = UnlockedStage; checkpoint.CompletedCampaign = CompletedCampaign;
            return checkpoint;
        }
        public bool RestoreCheckpoint(CampaignCheckpoint checkpoint)
        {
            // Reject structural corruption atomically. Repair bounded counters only after validation.
            if (checkpoint == null || checkpoint.Version != CheckpointVersion ||
                checkpoint.StageIndex < 0 || checkpoint.StageIndex >= Stages.Length ||
                checkpoint.UnlockedStage < 0 || checkpoint.UnlockedStage >= Stages.Length ||
                checkpoint.StageIndex > checkpoint.UnlockedStage ||
                checkpoint.CompletedStages < 0 || (checkpoint.CompletedStages & ~FullCampaignMask) != 0 ||
                checkpoint.CompletedCampaign != (checkpoint.CompletedStages == FullCampaignMask) ||
                !Finite(checkpoint.Elapsed) || checkpoint.Elapsed < 0f) return false;
            int allowedMask = checkpoint.UnlockedStage == Stages.Length - 1 ? FullCampaignMask : (1 << checkpoint.UnlockedStage) - 1;
            if ((checkpoint.CompletedStages & ~allowedMask) != 0) return false;
            var valid = checkpoint.Copy();
            int completedEnemies = 0;
            for (int stage = 0; stage < Stages.Length; stage++)
                if ((valid.CompletedStages & (1 << stage)) != 0) completedEnemies += Stages[stage].Count;
            valid.Kills = Mathf.Clamp(valid.Kills, 0, completedEnemies);
            valid.Captures = Mathf.Clamp(valid.Captures, 0, completedEnemies - valid.Kills);
            valid.Shots = Mathf.Clamp(valid.Shots, 0, completedEnemies * 2000);
            valid.Hits = Mathf.Clamp(valid.Hits, 0, valid.Shots);
            valid.Headshots = Mathf.Clamp(valid.Headshots, 0, Mathf.Min(valid.Kills, valid.Hits));
            valid.Photos = Mathf.Clamp(valid.Photos, valid.Captures, completedEnemies * 1000);
            valid.Score = Mathf.Clamp(valid.Score, 0, completedEnemies * 2000);
            valid.Elapsed = Mathf.Min(valid.Elapsed, 360000f);
            _campaign = valid; Seed = valid.Seed; UnlockedStage = valid.UnlockedStage;
            _cheatAllWeaponsUnlocked = false;
            LoadMission(valid.StageIndex);
            Phase = GamePhase.Ready;
            return true;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        public static Vector3[] GetCoverPositions(int stage) => GetCoverPositions(stage, 0);
        public static Vector3[] GetCoverPositions(int stage, int beat)
        {
            float z = CampaignRoute.Z(Mathf.Clamp(stage, 0, Stages.Length - 1), Mathf.Clamp(beat, 0, CampaignRoute.Count - 1));
            return new[] { new Vector3(-3.4f, 0f, z - 13f), new Vector3(3.4f, 0f, z - 20f), new Vector3(-3.4f, 0f, z - 28f) };
        }

        private bool HasNearbyRallyingOfficer(EnemyState target)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                var o = Enemies[i];
                if (o == target || o.Wave != RouteIndex || !o.IsPresent || o.Role != EnemyRole.Officer || o.Suppression >= .45f) continue;
                if ((o.Pos - target.Pos).sqrMagnitude <= 196f) return true;
            }
            return false;
        }
        private void StepEnemy(EnemyState e, float dt, List<SimEvent> events, bool rallied)
        {
            e.Age += dt; e.IntentTime += dt; e.Moving = false; e.Warning = 0f;
            e.Suppression = Mathf.Max(0f, e.Suppression - dt * .18f);
            e.FireIn = Mathf.Max(0f, e.FireIn - dt * (rallied ? 1.25f : 1f));
            Vector3 player = new Vector3(0f, e.Pos.y, RouteZ);
            e.Facing = (player - e.Pos).normalized;
            float dropFloor = e.CoverPosition.y > 0f && HasElevatedFire(StageIndex, RouteIndex) ? e.CoverPosition.y : 0f;
            if (e.Entry == EnemyEntry.Drop && e.Pos.y > dropFloor + 0.001f)
            {
                e.Crouched = false;
                Move(e, new Vector3(e.Pos.x, dropFloor, e.Pos.z), dt, 3f);
                e.IntentTime = 0f; e.FireIn = Mathf.Max(e.FireIn, .8f);
                return;
            }
            if (e.PhaseLeft > 0f)
            {
                e.PhaseLeft = Mathf.Max(0f, e.PhaseLeft - dt);
                if (e.PhaseLeft <= 0f)
                {
                    if (e.Encounter != EnemyEncounter.Hasegawa) e.Hp = e.MaxHp;
                    e.StaggerLeft = 0f; e.Suppression = 0f; e.FireIn = 1.5f;
                    SetIntent(e, EnemyIntent.Aim);
                    events.Add(new SimEvent { Kind = "boss-phase", EnemyId = e.Id });
                }
                return;
            }
            if (e.Encounter == EnemyEncounter.Hasegawa)
            {
                e.Crouched = false; e.Warning = Mathf.Clamp01(e.IntentTime / 2f);
                if (e.HasLineOfSight && e.IntentTime >= 2f && e.FireIn <= 0f)
                { Emit(events, e, "enemy-fire", 40); e.FireIn = 2f; e.IntentTime = 0f; }
                return;
            }
            if (e.StaggerLeft > 0f)
            {
                e.StaggerLeft = Mathf.Max(0f, e.StaggerLeft - dt);
                e.Intent = EnemyIntent.Stagger;
                if (e.StaggerLeft == 0f) SetIntent(e, EnemyIntent.Cover);
                return;
            }
            bool melee = e.Role == EnemyRole.Ronin || e.Role == EnemyRole.Suicide ||
                e.Encounter == EnemyEncounter.BladeOfficer || e.Encounter == EnemyEncounter.SwordMaster ||
                e.Encounter == EnemyEncounter.Hattori;
            if (e.Role == EnemyRole.Ninja && Vector3.Distance(e.Pos, player) < 9f) melee = true;
            if (melee)
            {
                e.Crouched = false;
                float range = e.Role == EnemyRole.Suicide ? 3.6f : 2.7f;
                float distance = Vector3.Distance(e.Pos, player);
                if (distance > range)
                {
                    SetIntentIfChanged(e, EnemyIntent.Charge);
                    // First approach down a side lane, then turn inward ahead of the player's barricade.
                    Vector3 approach = new Vector3(e.Dir * 4.7f, 0f, RouteZ - 4f);
                    if (e.Pos.z >= RouteZ - 4.2f) approach = new Vector3(e.Dir * 1.6f, 0f, RouteZ - 1.4f);
                    Move(e, approach, dt, e.Suppression > .65f ? .45f : 1f);
                    e.IntentTime = 0f;
                }
                else
                {
                    e.Warning = Mathf.Clamp01(e.IntentTime / .9f);
                    if (e.HasLineOfSight && e.IntentTime >= .9f && e.FireIn <= 0f)
                    {
                        Emit(events, e, e.Role == EnemyRole.Suicide ? "enemy-grenade" : "enemy-melee",
                            e.Role == EnemyRole.Suicide ? 32 : e.Role == EnemyRole.Ninja ? 14 : 16);
                        e.FireIn = e.Interval; e.IntentTime = 0f;
                        if (e.Role == EnemyRole.Suicide) { e.Dead = true; e.Moving = false; }
                    }
                }
                return;
            }
            if (e.Suppression >= .65f && !e.IsVehicle && e.Intent != EnemyIntent.Cover)
            {
                SetIntent(e, EnemyIntent.Cover);
                e.FireIn = Mathf.Max(e.FireIn, 1.2f);
            }
            switch (e.Intent)
            {
                case EnemyIntent.Advance:
                    e.Crouched = false;
                    Move(e, e.Destination, dt);
                    if (Vector3.Distance(e.Pos, e.Destination) < .08f)
                        SetIntent(e, e.IsVehicle || e.Entry == EnemyEntry.Mounted ? EnemyIntent.Aim : EnemyIntent.Cover);
                    break;
                case EnemyIntent.Cover:
                    e.Crouched = !e.IsVehicle;
                    Move(e, e.CoverPosition, dt);
                    if (e.IntentTime > CoverPeekDelay(e) * (rallied ? .75f : 1f) && e.Suppression < .45f &&
                        Vector3.Distance(e.Pos, e.CoverPosition) < .1f)
                    {
                        // Choose peek side that stays safely inside +/-4.80m corridor walls.
                        int peekSign = e.CoverPosition.x > 2.2f ? -1 : e.CoverPosition.x < -2.2f ? 1 : (e.Dir == 0 ? 1 : e.Dir);
                        e.Destination = e.Role == EnemyRole.Sniper || e.CoverPosition.y > 0f ||
                            e.Entry == EnemyEntry.Mounted ? e.CoverPosition :
                            e.CoverPosition + Vector3.right * (peekSign * CoverPeekOffset(e));
                        SetIntent(e, EnemyIntent.Aim);
                    }
                    break;
                case EnemyIntent.Flank:
                    e.Crouched = false;
                    Move(e, e.Destination, dt, e.Role == EnemyRole.Ninja ? 1.7f : 1f);
                    // Officers, ninjas and armored cars can attack while relocating, with visible warning.
                    e.Warning = Mathf.Clamp01(e.IntentTime / 1.5f);
                    if (e.HasLineOfSight && e.FireIn <= 0f && e.IntentTime > 1.5f &&
                        (e.Role == EnemyRole.Officer || e.Role == EnemyRole.Ninja || e.Role == EnemyRole.ArmoredCar ||
                            e.Encounter == EnemyEncounter.PursuitOfficer || e.Entry == EnemyEntry.Motorbike))
                    { Attack(e, events); e.FireIn = e.Interval; e.IntentTime = 0f; }
                    if (Vector3.Distance(e.Pos, e.Destination) < .1f)
                    { e.CoverPosition = e.Pos; SetIntent(e, EnemyIntent.Aim); }
                    break;
                case EnemyIntent.Reload:
                    e.Crouched = !e.IsVehicle && e.Role != EnemyRole.Sniper;
                    if (e.IntentTime > ReloadPause(e)) Reposition(e);
                    break;
                case EnemyIntent.Burst:
                    e.Crouched = false; e.Warning = 1f;
                    if (!e.HasLineOfSight) { SetIntent(e, EnemyIntent.Reload); break; }
                    if (e.FireIn <= 0f)
                    {
                        Attack(e, events); e.BurstLeft--; e.FireIn = .3f;
                        if (e.BurstLeft <= 0) { e.FireIn = e.Interval; SetIntent(e, EnemyIntent.Reload); }
                    }
                    break;
                default:
                    e.Crouched = false;
                    Move(e, e.Destination, dt);
                    if (e.Moving) { e.IntentTime = 0f; break; }
                    float windup = e.Role == EnemyRole.Sniper || e.Role == EnemyRole.Tank ? 1.8f : 1.05f;
                    e.Warning = Mathf.Clamp01(e.IntentTime / windup);
                    if (!e.HasLineOfSight)
                    {
                        e.Warning = 0f;
                        if (e.IntentTime > BlindAimPatience(e)) Reposition(e);
                        break;
                    }
                    if (e.IntentTime >= windup && e.FireIn <= 0f)
                    {
                        e.BurstLeft = e.Role == EnemyRole.MachineGunner || e.Role == EnemyRole.ArmoredCar ? 3 : 1;
                        SetIntent(e, EnemyIntent.Burst);
                    }
                    break;
            }
        }
        // Deterministic per-cycle tactical rhythm: neighbouring soldiers duck, peek and relocate
        // on mixed cadences instead of a locked robotic unison. Derived purely from existing
        // enemy state (never a runtime RNG), so seeded runs stay bit-identical and no wave,
        // route, damage or bounds rule changes.
        private static int TacticalRhythm(EnemyState e) => (e.AttackCycle * 2 + e.CoverIndex + e.Squad) % 3;
        private static float CoverPeekDelay(EnemyState e) => 1.05f + e.CoverIndex * .25f + TacticalRhythm(e) * .4f;
        private static float CoverPeekOffset(EnemyState e) => 1.35f + TacticalRhythm(e) * .15f;
        private static float ReloadPause(EnemyState e) =>
            (e.Role == EnemyRole.MachineGunner ? 2.4f : 1.4f) + TacticalRhythm(e) * .35f;
        private static float BlindAimPatience(EnemyState e) => 1.9f + TacticalRhythm(e) * .3f;

        private static void SetIntent(EnemyState e, EnemyIntent intent) { e.Intent = intent; e.IntentTime = 0f; }
        private static void SetIntentIfChanged(EnemyState e, EnemyIntent intent) { if (e.Intent != intent) SetIntent(e, intent); }
        private void Move(EnemyState e, Vector3 destination, float dt, float speed = 1f)
        {
            Vector3 before = e.Pos;
            bool useNav = PathStepper != null && !e.IsVehicle && e.Pos.y <= 0.1f &&
                (e.Entry == EnemyEntry.OnFoot || e.Entry == EnemyEntry.Truck || e.Entry == EnemyEntry.Boat);
            e.Pos = useNav ? PathStepper(e, destination, e.Pace * speed * dt)
                           : Vector3.MoveTowards(e.Pos, destination, e.Pace * speed * dt);
            float moved = Vector3.Distance(before, e.Pos);
            e.Moving = moved > .001f; e.Walked += moved;
            if (e.Moving && e.Intent != EnemyIntent.Aim && e.Intent != EnemyIntent.Burst && e.Intent != EnemyIntent.Flank)
                e.Facing = (e.Pos - before).normalized;
        }
        private void Reposition(EnemyState e)
        {
            e.AttackCycle++;
            if (e.Entry == EnemyEntry.Mounted) { SetIntent(e, EnemyIntent.Aim); return; }
            if (e.Role == EnemyRole.Sniper || e.CoverPosition.y > 0f)
            {
                int slot = (e.AttackCycle + e.CoverIndex) % 5;
                float xMag = 4.20f + slot * 0.14f;
                float zOff = -18.65f + ((e.AttackCycle * 2 + e.CoverIndex) % 4) * 0.42f;
                e.Destination = new Vector3(e.Dir * xMag, 3.8f, RouteZ + zOff);
                e.CoverPosition = e.Destination;
                SetIntent(e, EnemyIntent.Aim);
                return;
            }
            if (e.Encounter != EnemyEncounter.PursuitOfficer &&
                (e.Role == EnemyRole.Rifleman || e.Role == EnemyRole.Grenadier || e.Role == EnemyRole.MachineGunner))
            {
                // Dynamically sprint across the alley to a real physical cover barricade.
                var covers = GetCoverPositions(StageIndex, RouteIndex);
                e.CoverIndex = (e.CoverIndex + 1 + (e.AttackCycle % 2)) % covers.Length;
                Vector3 fallbackCover = covers[e.CoverIndex];
                e.CoverPosition = CoverResolver != null ? CoverResolver(e.CoverIndex, fallbackCover) : fallbackCover;
                e.Destination = e.CoverPosition;
                e.Dir = -e.Dir;
                SetIntent(e, EnemyIntent.Advance);
                return;
            }
            e.Dir = -e.Dir;
            e.Destination = new Vector3(e.Dir * (e.IsVehicle ? 1.7f : 4.65f), 0f,
                RouteZ - (e.Role == EnemyRole.Ninja ? Mathf.Max(5f, 15f - e.AttackCycle * 3f) : 10f + e.CoverIndex * 4f));
            SetIntent(e, EnemyIntent.Flank);
        }
        private static void Attack(EnemyState e, List<SimEvent> events)
        {
            string kind = "enemy-fire";
            int damage = 6;
            switch (e.Role)
            {
                case EnemyRole.Grenadier: kind = "enemy-grenade"; damage = 18; break;
                case EnemyRole.Ninja: kind = "enemy-grenade"; damage = 12; break;
                case EnemyRole.Tank: kind = "enemy-rocket"; damage = 28; break;
                case EnemyRole.Sniper: damage = 20; break;
                case EnemyRole.MachineGunner: damage = 3; break;
                case EnemyRole.ArmoredCar: damage = 5; break;
                case EnemyRole.Officer: damage = 8; break;
                case EnemyRole.Boss:
                    kind = e.AttackCycle % 3 == 0 ? "enemy-rocket" : e.AttackCycle % 3 == 1 ? "enemy-fire" : "enemy-grenade";
                    damage = kind == "enemy-fire" ? 10 : 24; break;
            }
            if (e.Encounter == EnemyEncounter.BioSoldier || e.Encounter == EnemyEncounter.BioLeader)
            { kind = "enemy-grenade"; damage = e.Encounter == EnemyEncounter.BioLeader ? 22 : 14; }
            if (e.Encounter == EnemyEncounter.NinjaDecoy) damage = 4;
            Emit(events, e, kind, damage);
        }
        private static void Emit(List<SimEvent> events, EnemyState e, string kind, int damage) =>
            events.Add(new SimEvent { Kind = kind, EnemyId = e.Id, Damage = damage });

        private const EnemyRole R = EnemyRole.Rifleman, G = EnemyRole.Grenadier, K = EnemyRole.Ronin,
            S = EnemyRole.Suicide, N = EnemyRole.Sniper, M = EnemyRole.MachineGunner,
            A = EnemyRole.ArmoredCar, T = EnemyRole.Tank, J = EnemyRole.Ninja, O = EnemyRole.Officer, B = EnemyRole.Boss;

        private static readonly EnemyRole[][] OpeningRosters =
        {
            new[] { R, R, R, K, R, R },
            new[] { R, K, R, R, K, R }
        };

        // Four independently authored encounter groups per mission, in CampaignRoute order.
        // Counts/positions/timings are VR adaptations, not claimed original spawn data.
        private static readonly EnemyRole[][] RouteRosters =
        {
            new[] { R, R, K, R, R, K }, new[] { R, K, G, R, O, K },
            new[] { R, G, K, R, G, O }, new[] { R, K, R, G, O, B },
            new[] { K, R, K, R, G, R }, new[] { K, K, K, R, G, K },
            new[] { R, G, K, R, N, O }, new[] { R, R, G, K, R, O },
            new[] { R, K, R, R, G, K, R }, new[] { R, R, K, N, G, R, O },
            new[] { N, G, K, R, K, R, R }, new[] { R, M, R, K, G, R, O },
            new[] { O, R, K, G, R, K, M, R }, new[] { R, G, K, N, R, G, M, R },
            new[] { K, K, R, K, G, K, K, O }, new[] { M, R, G, K, M, R, K, B },
            new[] { O, R, R, G, S, R, K }, new[] { R, G, K, S, R, G, N },
            new[] { S, R, G, S, K, R, M }, new[] { R, R, G, K, S, R, O },
            new[] { N, R, G, R, K, M, A }, new[] { M, R, R, K, G, O, R },
            new[] { R, O, K, R, G, K, R }, new[] { R, G, R, N, K, R, O },
            new[] { O, R, S, G, R, M, K, S }, new[] { N, G, S, R, G, M, K, R },
            new[] { R, M, G, S, K, R, R, O }, new[] { R, S, G, M, R, K, S, O },
            new[] { S, R, G, S, K, R, M, R }, new[] { R, K, N, R, G, R, K, R },
            new[] { R, M, K, R, G, S, R, O }, new[] { R, G, M, R, S, R, A, A },
            new[] { R, G, M, R, K, G, R }, new[] { M, R, S, R, G, K, O },
            new[] { R, G, S, K, R, M, S }, new[] { M, R, G, S, K, R, A },
            new[] { O, R, G, R, S, K, M, R }, new[] { R, K, S, G, R, K, O, R },
            new[] { R, G, S, K, G, N, K, S }, new[] { R, M, G, K, S, R, O, A },
            new[] { R, K, K, K, G, K, S, K }, new[] { K, R, K, G, S, K, R, K },
            new[] { K, K, S, G, K, R, K, K }, new[] { K, K, R, K, G, K, K, K },
            new[] { O, R, K, R, G, M, K, R }, new[] { R, G, O, K, R, M, R, A },
            new[] { R, G, R, K, R, R, R, R }, new[] { R, R, K, R, R, R, B, B },
            new[] { R, G, K, R, M, R, O, R }, new[] { O, R, O, R, R, O, R, R },
            new[] { O, R, R, O, G, R, O, R }, new[] { O, R, O, R, M, O, R, O },
            new[] { R, O, R, G, N, R, J, R }, new[] { M, R, J, O, R, G, J, R },
            new[] { J, R, G, J, N, R, J, O }, new[] { M, R, G, J, J, J, J, J },
            new[] { A, R, O, G, R, M, S, R }, new[] { N, G, S, R, N, M, G, O },
            new[] { M, R, G, O, S, R, M, N }, new[] { M, R, G, S, O, R, M, T },
            new[] { O, R, S, M, R, G, S, O }, new[] { J, N, J, R, J, J, O, B },
            new[] { J, R, G, S, M, J, O, J }, new[] { J, R, J, N, O, J, B, B }
        };
        public static bool HasElevatedFire(int stage, int beat)
        {
            if (CampaignRoute.Has(stage, beat, RouteFeature.Boat) ||
                stage == 12 && beat > 0) return false;
            foreach (var role in RouteRosters[stage * CampaignRoute.Count + beat])
                if (role == EnemyRole.Sniper || role == EnemyRole.Grenadier &&
                    CampaignRoute.Has(stage, beat, RouteFeature.Drop)) return true;
            return false;
        }

        private static List<EnemyState> MakeEnemies(int stage, int seed)
        {
            var rng = new System.Random(unchecked(seed + stage * 137));
            var spec = Stages[stage];
            var list = new List<EnemyState>(spec.Count);
            for (int wave=0; wave<CampaignRoute.Count; wave++)
            {
                float z = CampaignRoute.Z(stage, wave);
                var covers = GetCoverPositions(stage, wave);
                int waveSize=GetStationCount(stage,wave), squads=GetSquadCount(stage,wave);
                var cast=RouteRosters[stage*CampaignRoute.Count+wave];
                for (int siteSlot=0; siteSlot<waveSize; siteSlot++)
                {
                int i=list.Count, squad=siteSlot*squads/waveSize;
                int first=(squad*waveSize+squads-1)/squads;
                int slot=siteSlot-first, cover=(siteSlot + squad + rng.Next(3)) % 3;
                int template=(slot + squad*3)%cast.Length;
                EnemyRole role=cast[template];
                // Reserve unique named duels, tanks and scripted convoys for their actual cue.
                if (role==B || role==T || role==A) role = squad%2==0 ? R : M;
                if (squad==0 && slot==0) role=cast[0];
                if (stage==5 && wave==0 && siteSlot==waveSize/2 ||
                    stage==11 && wave==1 && siteSlot==waveSize/2) role=A;
                if (stage==0 && wave==0 && siteSlot<2) role=R;
                if (stage == 0 && wave == 0) role = OpeningRosters[squad][slot];
                // Special encounter identities and gates are authored per mission, not scaled patrol copies.
                EnemyEncounter encounter = EnemyEncounter.None;
                string display = "", predecessor = null;
                if (i == spec.Count - 1)
                {
                    if (stage == 0) { role = EnemyRole.Boss; encounter = EnemyEncounter.BladeOfficer; display = "持刀军官"; }
                    if (stage == 1 || stage == 2 || stage == 4) { role = EnemyRole.Officer; display = spec.BossName; }
                    if (stage == 3) { role = EnemyRole.Boss; encounter = EnemyEncounter.Kameda; display = "龟田大佐"; }
                    if (stage == 8 || stage == 9) { role = EnemyRole.ArmoredCar; display = spec.BossName; }
                    if (stage == 13) { role = EnemyRole.Ninja; encounter = EnemyEncounter.Ito; display = "伊藤鬼佐"; }
                    if (stage == 14) { role = EnemyRole.Tank; display = "97式坦克"; }
                    if (stage == 15) { role = EnemyRole.Boss; encounter = EnemyEncounter.Hasegawa; display = "长谷川清"; }
                }
                if (stage == 7 && i >= spec.Count - 2) { role = EnemyRole.ArmoredCar; display = "教堂装甲车"; }
                if (stage == 10 && i >= spec.Count - 3)
                {
                    role = EnemyRole.Ronin; encounter = EnemyEncounter.SwordMaster;
                    display = "新阴流高手" + (i - spec.Count + 4);
                    if (i > spec.Count - 3) predecessor = stage + "-" + (i - 1);
                }
                if (stage == 11 && (wave == 2 && squad+1 == squads && slot >= 3 ||
                    wave == 3 && (siteSlot%3!=1 || i >= spec.Count-2)))
                {
                    role = i >= spec.Count - 2 ? EnemyRole.Boss : EnemyRole.Rifleman;
                    encounter = i >= spec.Count - 2 ? EnemyEncounter.BioLeader : EnemyEncounter.BioSoldier;
                    display = encounter == EnemyEncounter.BioLeader ? "生化头目" : "生化兵";
                }
                if (stage == 12 && wave > 0) encounter = EnemyEncounter.PursuitOfficer;
                if (stage == 13 && i >= spec.Count - 4 && i < spec.Count - 1)
                { role = EnemyRole.Ninja; encounter = EnemyEncounter.NinjaDecoy; display = "忍者分身"; }
                if (stage == 15 && (wave == 1 && siteSlot == waveSize - 1 || i == spec.Count - 2))
                { role = EnemyRole.Boss; encounter = EnemyEncounter.Hattori; display = "服部千军"; }
                bool vehicle = role == EnemyRole.Tank || role == EnemyRole.ArmoredCar;
                bool sniper = role == EnemyRole.Sniper;
                int hp = role == EnemyRole.Tank ? 48 : role == EnemyRole.ArmoredCar ? 26 : role == EnemyRole.Boss ? 24 + stage :
                    role == EnemyRole.Officer ? 6 : role == EnemyRole.MachineGunner ? 5 : role == EnemyRole.Ninja ? 4 : 2;
                if (encounter == EnemyEncounter.SwordMaster) hp = 10;
                if (encounter == EnemyEncounter.BioSoldier) hp = 10;
                if (encounter == EnemyEncounter.BioLeader) hp = 24;
                if (encounter == EnemyEncounter.NinjaDecoy) hp = 1;
                if (encounter == EnemyEncounter.Ito) hp = 18;
                if (encounter == EnemyEncounter.Hasegawa) hp = 2;
                int dir = rng.Next(2) == 0 ? -1 : 1;
                bool highGunner = role == EnemyRole.Grenadier && CampaignRoute.Has(stage, wave, RouteFeature.Drop);
                Vector3 position;
                if (sniper || highGunner)
                {
                    float xMag = 4.18f + (float)rng.NextDouble() * 0.58f;
                    float zOff = -18.70f + (float)rng.NextDouble() * 1.40f;
                    position = new Vector3(dir * xMag, 3.8f, z + zOff);
                }
                else if (vehicle)
                {
                    position = new Vector3(dir * 1.6f, 0f, z - 32f - slot % 3 * 1.5f);
                }
                else
                {
                    // Dynamic multi-zone urban entry: side doorway flankers, mid-alley runners, and far alley reinforcements.
                    int entryPattern = (siteSlot + squad + rng.Next(3)) % 3;
                    if (entryPattern == 0)
                        position = new Vector3(dir * (4.1f + (float)rng.NextDouble() * 0.55f), 0f, z - (16.5f + (float)rng.NextDouble() * 10.5f));
                    else if (entryPattern == 1)
                        position = new Vector3((float)(rng.NextDouble() * 7.6 - 3.8), 0f, z - (24.0f + (float)rng.NextDouble() * 6.5f));
                    else
                        position = new Vector3((float)(rng.NextDouble() * 7.2 - 3.6), 0f, z - (30.5f + (float)rng.NextDouble() * 4.5f));
                }
                Vector3 destination = sniper || highGunner ? position : vehicle ? new Vector3(dir * 1.6f, 0f, z - 19f) : covers[cover];
                var entry = EnemyEntry.OnFoot;
                float spawnAt = (squad == 0 ? 1.4f : .38f) + slot * (.55f + (float)rng.NextDouble() * .32f);
                if (stage == 0 && wave == 0)
                    spawnAt = squad == 0 ? .7f + slot * .95f : .4f + slot * .55f;
                if (CampaignRoute.Has(stage, wave, RouteFeature.Truck) && !vehicle && !sniper && !highGunner)
                { entry = EnemyEntry.Truck; position = new Vector3(dir * 2.2f, 0f, z - 30f); spawnAt += 2f; }
                if (CampaignRoute.Has(stage, wave, RouteFeature.Boat))
                { entry = EnemyEntry.Boat; position = new Vector3(dir * 4.6f, 0f, z - 25f); spawnAt += 2.5f; }
                if (CampaignRoute.Has(stage, wave, RouteFeature.Motorbike) && slot == 1)
                {
                    entry = EnemyEntry.Motorbike;
                    position = new Vector3(dir * 4.7f, 0f, z - 12f);
                    destination = new Vector3(-dir * 4.7f, 0f, z - 12f);
                }
                if (CampaignRoute.Has(stage, wave, RouteFeature.Drop) && slot == 2 && !vehicle)
                { entry = EnemyEntry.Drop; position = new Vector3(dir * 4.6f, 5f, z - 15f); }
                if (CampaignRoute.Has(stage, wave, RouteFeature.Mount) && siteSlot == 0)
                { entry = EnemyEntry.Mounted; destination = new Vector3(0f, 0f, z - 10f); }
                if (encounter == EnemyEncounter.Hasegawa) position = destination = new Vector3(0f, 0f, z - 7f);
                if (encounter == EnemyEncounter.PursuitOfficer)
                {
                    entry = EnemyEntry.Ride;
                    position = new Vector3(dir * 4.7f, 0f, z - 10f - slot);
                    destination = new Vector3(-dir * 4.7f, 0f, position.z);
                }
                list.Add(new EnemyState
                {
                    Id = stage + "-" + i, Role = role, Hp = hp, MaxHp = hp, Officer = role == EnemyRole.Officer || role == EnemyRole.Boss,
                    Encounter = encounter, DisplayName = display, PredecessorId = predecessor, Entry = entry,
                    IsCaptor = CampaignRoute.Has(stage, wave, RouteFeature.Hostage) &&
                        siteSlot == (RescueExitSquad(stage,wave)*waveSize+squads-1)/squads-1,
                    PhaseLeft = encounter == EnemyEncounter.Hasegawa ? 2.2f : 0f,
                    Pos = position, Dir = dir, Limit = 4.8f, Pace = entry == EnemyEntry.Motorbike ? 4f :
                        entry == EnemyEntry.Ride ? 3f : vehicle ? 1.3f : role == EnemyRole.Ninja ? 3.3f :
                        encounter == EnemyEncounter.BioSoldier || encounter == EnemyEncounter.BioLeader ? .8f :
                        encounter == EnemyEncounter.SwordMaster ? (display.EndsWith("1") ? 3.2f : display.EndsWith("2") ? 2.4f : 2.9f) :
                        role == EnemyRole.Ronin || role == EnemyRole.Suicide || encounter == EnemyEncounter.Hattori ||
                        encounter == EnemyEncounter.BladeOfficer ? 2.8f : 1.8f + slot % 3 * .15f,
                    Wave = wave, Squad = squad, SpawnAt = spawnAt, CoverIndex = cover,
                    CoverPosition = destination, Destination = destination,
                    Intent = entry == EnemyEntry.Motorbike || entry == EnemyEntry.Ride ? EnemyIntent.Flank :
                        sniper || highGunner ? EnemyIntent.Aim : role == EnemyRole.Ninja ? EnemyIntent.Flank : EnemyIntent.Advance,
                    FireIn = 2.5f + (float)rng.NextDouble() * 1.8f,
                    Interval = encounter == EnemyEncounter.SwordMaster
                        ? (display.EndsWith("1") ? 2.4f : display.EndsWith("2") ? 3.8f : 2.9f)
                        : (role == EnemyRole.Sniper || role == EnemyRole.Tank ? 5f : 3.2f) + (float)rng.NextDouble(),
                });
                }
            }
            return list;
        }
    }
}
