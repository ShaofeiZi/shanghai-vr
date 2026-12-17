using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ShanghaiVR.EditorTools
{
    // Pure-rule checks. Actual ray blocking, skinned proxies and animation sampling remain in ReleaseChecks.
    public static class ShanghaiVRSimulationChecks
    {
        private static int _assertionCount;
        public static void Validate()
        {
            RunChecks();
            Debug.Log("Simulation assertions passed: " + _assertionCount);
            Debug.Log("PICO_SIM_CHECKS_SUCCESS");
        }
        private static void RunChecks()
        {
            _assertionCount = 0;
            var failures = new List<Exception>();
            Action[] checks =
            {
                CheckCampaignData, CheckReadyResetAndGuards, CheckAllSixteenMissions, CheckEveryMissionRetry,
                CheckInventories, CheckIndependentGrenadeRules, CheckRoutesAndPickups, CheckPhotosScoringAndBlasts, CheckPauseAndObjectives, CheckTimeBoundaries,
                CheckTactics, CheckSpecialEncounters, CheckCheckpointBoundaries, CheckGameplayDepthAndStrategies
            };
            foreach (var check in checks)
            {
                try { check(); }
                catch (Exception error) { failures.Add(new InvalidOperationException(check.Method.Name, error)); }
            }
            if (failures.Count > 0) throw new AggregateException("PICO_SIM_CHECKS_FAILURE", failures);
        }

        private static void CheckCampaignData()
        {
            string[] titles = { "牛刀小试", "百万黄金", "投鼠忌器", "围城打援", "血浓于水", "亡羊补牢", "犁庭扫穴", "力挽狂澜",
                "咽喉要道", "耀武扬威", "不动如山", "魅影重重", "风驰电掣", "伊贺上忍", "九死一生", "国士无双" };
            string[] chapters = { "狭路相逢", "同仇敌忾", "群魔乱舞", "独力回天" };
            Require(GameSimulation.Stages.Length == 16, "Four chapters must contain sixteen actual missions.");
            var ids = new HashSet<string>(); var roles = new HashSet<EnemyRole>();
            int total = 0;
            for (int stage = 0; stage < 16; stage++)
            {
                var sim = Mission(stage);
                var spec = sim.CurrentStage;
                Require(spec.Name == titles[stage] && spec.Label == chapters[stage / 4] && spec.Chapter == stage / 4,
                    "Source-backed campaign title/chapter: " + stage);
                Require(spec.RigZ == 6f - stage * 140f && (int)spec.Theme == stage / 4, "World coordinate contract.");
                Require(spec.Count >= 50 && spec.Count <= 300 && spec.Objective.Length > 0 && spec.Briefing.Length > 0, "Mission content.");
                Same(Snapshot(sim), Snapshot(Mission(stage)), "Seeded mission " + stage);
                for (int beat = 0; beat < CampaignRoute.Count; beat++)
                {
                    var cover = GameSimulation.GetCoverPositions(stage, beat);
                    float z = CampaignRoute.Z(stage, beat);
                    Require(cover.Length == 3 && cover[0].Equals(new Vector3(-3.4f, 0f, z - 13f)) &&
                        cover[1].Equals(new Vector3(3.4f, 0f, z - 20f)) &&
                        cover[2].Equals(new Vector3(-3.4f, 0f, z - 28f)), "Route cover positions match world geometry.");
                    Require(z == spec.RigZ - beat * 96f, "Physical stations are separated by 96 metres.");
                    var route = CampaignRoute.Get(stage, beat);
                    Require(route.Place.Length > 0 && route.Action.Length > 0 && route.After.Length > 0, "Authored route story.");
                }
                Require(GameSimulation.GetCoverPositions(stage)[0].Equals(GameSimulation.GetCoverPositions(stage, 0)[0]),
                    "Legacy cover overload remains first station.");
                var waves = new Dictionary<int, int>();
                foreach (var enemy in sim.Enemies)
                {
                    Require(ids.Add(enemy.Id), "Globally unique enemy IDs.");
                    roles.Add(enemy.Role);
                    Require(!enemy.Active && !enemy.Dead && !enemy.Captured && enemy.Hp == enemy.MaxHp && enemy.Hp > 0,
                        "Fresh authored enemy state.");
                    float routeZ = CampaignRoute.Z(stage, enemy.Wave);
                    Require(Mathf.Abs(enemy.Pos.x) <= 4.81f && enemy.Pos.z < routeZ && enemy.Pos.z >= routeZ - 36f,
                        "Spawn geometry contract.");
                    Require(enemy.HasLineOfSight && enemy.Warning == 0f, "Initial readiness.");
                    if (!waves.ContainsKey(enemy.Wave)) waves[enemy.Wave] = 0;
                    waves[enemy.Wave]++;
                }
                Require(waves.Count == 4, "Exactly four physical stations, not three arena waves.");
                foreach (var wave in waves)
                {
                    Require(wave.Value == GameSimulation.GetStationCount(stage, wave.Key), "Authored station size.");
                    var squads = new Dictionary<int,int>();
                    foreach (var e in sim.Enemies.FindAll(e => e.Wave == wave.Key))
                    { if (!squads.ContainsKey(e.Squad)) squads[e.Squad]=0; squads[e.Squad]++; }
                    Require(squads.Count == GameSimulation.GetSquadCount(stage,wave.Key), "Every reinforcement group is present.");
                    foreach (int size in squads.Values) Require(size > 0 && size <= 8, "Bounded reinforcement composition.");
                }
                Require(sim.RouteIndex == 0 && sim.RouteZ == spec.RigZ && sim.RouteTime == 0f, "Mission-start route.");
                Require(spec.ObjectiveKind != ObjectiveKind.Demolish, "No invented demolition objective.");
                total += spec.Count;
            }
            Require(total == GameSimulation.TotalEnemies && ids.Count == total && total > 400, "Full campaign enemy count.");
            Require(roles.Count == Enum.GetValues(typeof(EnemyRole)).Length, "All required enemy roles appear.");
            Require(GameSimulation.Stages[12].MovingEncounter, "Pursuit mission identifies moving encounter.");
            Require(GameSimulation.GetWeapon(EquipmentType.MachineGun).UnlockStage == 6 &&
                GameSimulation.GetWeapon(EquipmentType.Rocket).UnlockStage == 7, "Source-backed weapon progression.");
            Require(new GameSimulation(1937).Enemies[0].FireIn != new GameSimulation(1938).Enemies[0].FireIn,
                "Seed changes deterministic firing variation.");
            var opening = Mission(0);
            var firstGroup = opening.Enemies.FindAll(e => e.Wave == 0 && e.Squad == 0);
            var secondGroup = opening.Enemies.FindAll(e => e.Wave == 0 && e.Squad == 1);
            Require(firstGroup.Count == 6 && secondGroup.Count == 6 && opening.CurrentStage.Count == 56,
                "Opening pacing preserves the authored first location and mission size.");
            Require(firstGroup[0].Role == EnemyRole.Rifleman && firstGroup[1].Role == EnemyRole.Rifleman &&
                secondGroup[1].Role == EnemyRole.Ronin && firstGroup[1].Role != secondGroup[1].Role,
                "Opening groups give a clear first target and different follow-up threats.");
            for (int frame = 0; frame < 20; frame++) opening.Step(.05f);
            Require(opening.Enemies.FindAll(e => e.IsPresent).Count == 1 && opening.SquadIndex == 0,
                "First second introduces one target without releasing the next group.");
        }

        private static void CheckReadyResetAndGuards()
        {
            var sim = new GameSimulation(2026);
            Require(sim.Phase == GamePhase.Ready && sim.UnlockedStage == 0 && !sim.CompletedCampaign, "Ready start.");
            var initial = Snapshot(sim);
            sim.StartMission(-1); sim.StartMission(16); sim.StartMission(1);
            Same(initial, Snapshot(sim), "Invalid/locked mission is rejected atomically");
            sim.StartGame();
            var started = Snapshot(sim);
            sim.StartGame(); Same(started, Snapshot(sim), "Repeated start");
            foreach (GamePhase phase in Enum.GetValues(typeof(GamePhase)))
            {
                sim.Phase = phase; sim.Health = 1; sim.Score = 17; sim.Ammo = 0; sim.Elapsed = 48f;
                sim.Reset();
                Same(initial, Snapshot(sim), "Reset from " + phase);
            }
            foreach (var phase in new[] { GamePhase.Ready, GamePhase.Paused, GamePhase.Transition, GamePhase.Won, GamePhase.Lost })
            {
                sim.Phase = phase;
                var before = Snapshot(sim);
                Blocked(sim);
                Same(before, Snapshot(sim), "Nonplaying actions " + phase);
                if (phase != GamePhase.Transition) Frozen(sim, "Frozen phase " + phase);
            }
            sim.Reset(); sim.StartGame();
            Require(!sim.Equip((EquipmentType)99) && !sim.Equip(EquipmentType.Gun), "Bad/redundant equipment.");
            Require(!sim.ApplyPlayerDamage(0) && !sim.ApplyPlayerDamage(int.MinValue), "Cannot heal with damage.");
            Require(sim.ApplyPlayerDamage(17) && sim.Health == 83, "Damage works.");
            Require(sim.ApplyPlayerDamage(int.MaxValue) && sim.Phase == GamePhase.Lost && sim.Health == 0 &&
                sim.FailureReason.Length > 0, "Loss and reason.");
            sim.RetryMission(); Require(sim.Phase == GamePhase.Playing && sim.Health == 100, "Retry fresh.");
        }

        private static void CheckAllSixteenMissions()
        {
            var sim = new GameSimulation(1937); sim.StartGame();
            int spawns = 0, transitions = 0, stages = 0, routes = 0;
            var weaponsUsed = new HashSet<EquipmentType>();
            for (int stage = 0; stage < 16; stage++)
            {
                Require(sim.StageIndex == stage && sim.Phase == GamePhase.Playing, "Sequential stage entry.");
                var events = CompleteMission(sim, weaponsUsed);
                spawns += Count(events, "spawn");
                transitions += Count(events, "transition");
                routes += Count(events, "route");
                Require(sim.ObjectiveComplete && sim.Enemies.TrueForAll(e => e.Removed), "Enemies AND objective complete.");
                Require(sim.UnlockedStage == Math.Min(15, stage + 1), "Unlocks only following mission.");
                Require(Count(events, stage == 15 ? "won" : "transition") == 1, "One completion event.");
                if (stage < 15)
                {
                    var checkpoint = sim.CreateCheckpoint();
                    Require(checkpoint.StageIndex == stage + 1 && (checkpoint.CompletedStages & (1 << stage)) != 0,
                        "Transition checkpoint starts the next mission.");
                    sim.TogglePause(); Frozen(sim, "Transition pause"); sim.TogglePause();
                    for (int frame = 0; frame < 100 && sim.Phase == GamePhase.Transition; frame++)
                        stages += Count(sim.Step(.05f), "stage");
                    Require(sim.StageTime == 0f && sim.RouteTime == 0f && sim.RouteIndex == 0 &&
                        sim.Health == 100 && sim.Ammo == 10 && sim.Equipment == EquipmentType.Pistol, "Mission start resets runtime state.");
                }
            }
            Require(spawns == GameSimulation.TotalEnemies && stages == 15 && transitions == 15 && routes == 48,
                "Every one of the 64 stations/480 spawns/48 route transitions exercised.");
            Require(weaponsUsed.Count == 7 && !weaponsUsed.Contains(EquipmentType.Camera), "All seven weapons used without the optional camera.");
            Require(sim.CompletedCampaign && sim.Phase == GamePhase.Won && sim.Kills > 0 && sim.Captures == 0,
                "Full default campaign and completion accounting.");
            Frozen(sim, "Won does not repeat completion");
            var checkpointWon = sim.CreateCheckpoint();
            var restored = new GameSimulation();
            Require(restored.RestoreCheckpoint(checkpointWon) && restored.CompletedCampaign && restored.StageIndex == 15,
                "Completed campaign checkpoint restores.");
            int committedKills = restored.Kills, committedScore = restored.Score;
            restored.StartMission(0); CompleteMission(restored);
            Require(restored.Kills == committedKills && restored.Score == committedScore, "Replay cannot duplicate campaign totals.");
        }

        // Physics/cover survival are external. This bot proves rule liveness with real ammo/reload/window rules.
        private static List<SimEvent> CompleteMission(GameSimulation sim, HashSet<EquipmentType> weaponsUsed = null)
        {
            var allEvents = new List<SimEvent>();
            int frame = 0;
            while (sim.Phase == GamePhase.Playing && frame++ < 24000)
            {
                Require(sim.Enemies.FindAll(e => e.IsPresent).Count <= 8, "At most eight concurrent threats.");
                BotFire(sim, weaponsUsed);
                int route = sim.RouteIndex; var enemies = sim.Enemies;
                var events = sim.Step(.05f);
                if (Count(events, "route") > 0)
                {
                    Require(Count(events, "route") == 1 && sim.RouteIndex == route + 1 &&
                        sim.RouteTime == 0f && ReferenceEquals(enemies, sim.Enemies), "Atomic route event without replacing enemies.");
                    Require(!events.Exists(e => e.Kind == "spawn") &&
                        sim.Enemies.TrueForAll(e => e.Wave <= route || !e.Active), "Route event precedes ALL next-station spawns.");
                }
                allEvents.AddRange(events);
            }
            Require(frame < 24000 && (sim.Phase == GamePhase.Transition || sim.Phase == GamePhase.Won),
                "Mission " + sim.StageIndex + " is completable with finite magazines/unlimited pistol reserve.");
            return allEvents;
        }
        private static void BotFire(GameSimulation sim, HashSet<EquipmentType> weaponsUsed = null)
        {
            sim.CollectSupply();
            if (sim.Cooldown > 0f || sim.ReloadLeft > 0f) return;
            var targets = sim.Enemies.FindAll(e => e.Wave == sim.RouteIndex && e.IsPresent && e.PhaseLeft <= 0f &&
                (e.Encounter != EnemyEncounter.SwordMaster && e.Encounter != EnemyEncounter.Hattori &&
                    e.Encounter != EnemyEncounter.Ito || e.Warning >= .55f || e.StaggerLeft > 0f || e.Intent == EnemyIntent.Burst));
            if (targets.Count == 0) return;
            var target = targets.Find(e => e.Encounter == EnemyEncounter.NinjaDecoy) ??
                targets.Find(e => e.IsCaptor || e.Entry == EnemyEntry.Mounted) ??
                targets.Find(e => e.Role == EnemyRole.Suicide) ?? targets[0];
            EquipmentType weapon = target.IsVehicle ? EquipmentType.Rocket :
                sim.Shots % 13 == 0 ? EquipmentType.Grenade :
                sim.IsWeaponAvailable(EquipmentType.HeavyGun) ? EquipmentType.HeavyGun :
                sim.IsWeaponAvailable(EquipmentType.MachineGun) ? EquipmentType.MachineGun :
                target.Role == EnemyRole.Sniper || target.Role == EnemyRole.Boss ? EquipmentType.Rifle : EquipmentType.Gun;
            if (!sim.IsWeaponAvailable(weapon)) weapon = EquipmentType.Pistol;
            sim.Equip(weapon);
            if (sim.Ammo == 0 && !sim.RequestReload()) sim.Equip(EquipmentType.Pistol);
            if (sim.CurrentWeapon.BlastRadius > 0f)
            {
                if (sim.TryShoot(null, false, out _, out _, out _))
                {
                    weaponsUsed?.Add(sim.Equipment);
                    sim.ApplyExplosion(target.Pos + Vector3.up, sim.CurrentWeapon.BlastRadius, sim.CurrentWeapon.Damage,
                        targets.ConvertAll(e => e.Id).ToArray());
                }
            }
            else if (sim.TryShoot(target.Id, true, out _, out _, out _)) weaponsUsed?.Add(sim.Equipment);
        }
        private static void ReachRoute(GameSimulation sim, int route)
        {
            int frames = 0;
            while (sim.RouteIndex < route && sim.Phase == GamePhase.Playing && frames++ < 12000)
            { BotFire(sim); sim.Step(.05f); }
            Require(sim.RouteIndex == route && sim.Phase == GamePhase.Playing, "Reach authored route " + route);
        }

        private static void CheckEveryMissionRetry()
        {
            for (int stage = 0; stage < 16; stage++)
            {
                var sim = Mission(stage);
                var fresh = Snapshot(sim);
                ReachRoute(sim, 2);
                var midRouteCheckpoint = sim.CreateCheckpoint();
                Require(midRouteCheckpoint.Version == 2 && midRouteCheckpoint.StageIndex == stage &&
                    midRouteCheckpoint.Kills == 0 && midRouteCheckpoint.Shots == 0, "Checkpoint omits live route/combat counters.");
                Until(sim, () => sim.Enemies[0].Active);
                sim.TryShoot(null, true, out _, out _, out _);
                sim.ApplyPlayerDamage(87);
                sim.DamageCivilian(20); sim.DamageObjective(30);
                sim.TogglePause(); sim.RetryMission();
                Same(fresh, Snapshot(sim), "Retry restores mission start " + stage);
                sim.ApplyPlayerDamage(100); sim.RetryMission();
                Same(fresh, Snapshot(sim), "Lost retry " + stage);
                var checkpoint = sim.CreateCheckpoint();
                sim.TryShoot(null, false, out _, out _, out _);
                var restored = new GameSimulation();
                Require(restored.RestoreCheckpoint(midRouteCheckpoint) && restored.Phase == GamePhase.Ready, "Mid-route restore enters Ready.");
                restored.StartGame();
                Same(fresh, Snapshot(restored), "Checkpoint is start state " + stage);
                Require(restored.RestoreCheckpoint(checkpoint), "Mission-start checkpoint also restores.");
            }
        }

        private static void CheckInventories()
        {
            var sim = Mission(14);
            ReachRoute(sim, 2);
            var defender = sim.Enemies.Find(e => e.Wave == sim.RouteIndex && e.Entry == EnemyEntry.Mounted);
            defender.Dead = true;
            Require(sim.CollectSupply(), "Take the cleared mounted weapon.");
            sim.LegacyCameraEnabled = true;
            var available = sim.AvailableWeapons;
            Require(available.Length == 8, "Seven weapons plus capture camera.");
            int[] capacities = { 30, 0, 10, 5, 50, 6, 1, 250 };
            foreach (var weapon in available)
            {
                var spec = GameSimulation.GetWeapon(weapon);
                Require(spec.Capacity == capacities[(int)weapon], "Weapon-specific capacity " + weapon);
                if (weapon == EquipmentType.Camera) continue;
                sim.Equip(weapon); Until(sim, () => sim.Cooldown <= 0f);
                sim.Ammo = spec.Capacity;
                sim.Reserve = weapon == EquipmentType.Pistol ? -1 : spec.Capacity * 2;
                int reserve = sim.Reserve, ammo = sim.Ammo;
                Require(sim.TryShoot(null, false, out bool hit, out bool killed, out _) && !hit && !killed &&
                    sim.Ammo == ammo - 1 && sim.Cooldown == spec.FireInterval, "Distinct weapon firing " + weapon);
                float cooldown = sim.Cooldown;
                sim.Equip(EquipmentType.Camera); sim.Equip(weapon);
                Require(sim.Ammo == ammo - 1 && sim.Reserve == reserve && sim.Cooldown == cooldown,
                    "Switch cannot duplicate ammunition or bypass cooldown " + weapon);
                if (weapon == EquipmentType.Grenade) Require(!sim.RequestReload(), "Grenades have no reload.");
                else
                {
                    Require(sim.RequestReload() && sim.ReloadLeft == spec.ReloadSeconds, "Weapon-specific reload.");
                    Require(!sim.TryShoot(null, false, out _, out _, out _) && !sim.RequestReload(), "Reload interlock.");
                    sim.Equip(EquipmentType.Camera); Advance(sim, spec.ReloadSeconds + .1f); sim.Equip(weapon);
                    Require(sim.Ammo == ammo - 1 && sim.Reserve == reserve, "Cancelled reload conserves inventory.");
                    Require(sim.RequestReload(), "Reload after cancellation.");
                    Require(Until(sim, () => sim.ReloadLeft <= 0f, "reloaded") == 1, "Exactly one reload event.");
                    Require(sim.Ammo == ammo && sim.Reserve == (weapon == EquipmentType.Pistol ? -1 : reserve - 1),
                        "Reload transfers exact count.");
                }
            }
            sim.Equip(EquipmentType.Pistol);
            for (int round = 0; round < 35; round++)
            {
                Until(sim, () => sim.Cooldown <= 0f && sim.ReloadLeft <= 0f);
                if (sim.Ammo == 0) { Require(sim.RequestReload(), "Unlimited reserve still explicitly reloads."); Until(sim, () => sim.ReloadLeft == 0f); }
                Require(sim.TryShoot(null, false, out _, out _, out _) && sim.Reserve == -1, "Unlimited pistol reserve sentinel.");
            }
            sim.Equip(EquipmentType.Grenade); sim.Ammo = 0;
            Until(sim, () => sim.Cooldown == 0f);
            Require(!sim.TryShoot(null, false, out _, out _, out bool autoReload) && !autoReload, "No invented grenade supply.");
            sim.Equip(EquipmentType.Rifle); sim.Ammo = 0; sim.Reserve = 2;
            Require(!sim.TryShoot(null, false, out _, out _, out autoReload) && autoReload, "Dry rifle autoreloads.");
            Until(sim, () => sim.ReloadLeft == 0f);
            Require(sim.Ammo == 2 && sim.Reserve == 0, "Partial reserve conservation.");
            sim.Ammo = 4; sim.Reserve = 2; Require(sim.RequestReload(), "Boundary reload fixture.");
            sim.Ammo = 6; Until(sim, () => sim.ReloadLeft == 0f);
            Require(sim.Ammo == 6 && sim.Reserve == 2, "Overfull magazine cannot transfer negative rounds.");
            sim.Reserve = -1; sim.Ammo = 0; Require(!sim.RequestReload(), "Only pistol accepts infinite sentinel.");
            sim.StartMission(0);
            sim.LegacyCameraEnabled = false;
            Require(sim.AvailableWeapons.Length == 1 && sim.Equipment == EquipmentType.Pistol &&
                !sim.IsWeaponAvailable(EquipmentType.HeavyGun) && !sim.Equip(EquipmentType.HeavyGun),
                "Replay ignores global unlocked stage and starts with pistol only.");
            Require(!sim.NextEquipment(1), "One-weapon cycle is a harmless no-op.");
            ReachRoute(sim, 1); sim.CollectSupply();
            var first = sim.Equipment;
            for (int i = 0; i < sim.AvailableWeapons.Length; i++) Require(sim.NextEquipment(1), "Cycle each equipment.");
            Require(sim.Equipment == first && !sim.NextEquipment(0), "Cycle wraps without inventory reset.");
        }

        private static void CheckIndependentGrenadeRules()
        {
            var sim = Mission(2);
            Require(sim.Equipment == EquipmentType.Pistol && sim.GrenadeCount == 6, "Independent grenade fixture owns shared stock.");
            sim.Ammo = 4; sim.Reserve = -1;
            Require(sim.RequestReload(), "Right weapon reload fixture did not start.");
            float reload = sim.ReloadLeft, cooldown = sim.Cooldown;
            int shots = sim.Shots;
            Require(sim.TryThrowGrenadeIndependent() && sim.GrenadeCount == 5 && sim.Shots == shots + 1 &&
                sim.GrenadeThrows == 1 && sim.Equipment == EquipmentType.Pistol && sim.Ammo == 4 && sim.Reserve == -1 &&
                sim.ReloadLeft == reload && sim.Cooldown == cooldown, "Left throw changed right-hand state or shared inventory.");
            Require(sim.Equip(EquipmentType.Grenade) && sim.Ammo == 5, "Shared stock did not follow legacy equipment.");
            Require(!sim.TryThrowGrenadeIndependent(), "Legacy equipped grenade bypassed its firing cadence.");
            Until(sim, () => sim.Cooldown <= 0f);
            Require(sim.TryShoot(null, false, out _, out _, out _) && sim.Ammo == 4 && sim.GrenadeCount == 4,
                "Legacy and independent paths do not share inventory.");
            Require(sim.Equip(EquipmentType.Pistol) && sim.GrenadeCount == 4, "Shared stock was lost on equip.");
            Require(sim.TryThrowGrenadeIndependent() && sim.GrenadeCount == 3, "Second independent throw failed.");
            sim.Equip(EquipmentType.Grenade); sim.Ammo = 0;
            sim.Equip(EquipmentType.Pistol);
            Require(sim.GrenadeCount == 0 && !sim.TryThrowGrenadeIndependent(), "Zero stock invented a grenade.");
            sim.StartMission(2);
            foreach (var phase in new[] { GamePhase.Ready, GamePhase.Paused, GamePhase.Transition, GamePhase.Won, GamePhase.Lost })
            {
                sim.Phase = phase;
                int count = sim.GrenadeCount, beforeShots = sim.Shots;
                Require(!sim.TryThrowGrenadeIndependent() && sim.GrenadeCount == count && sim.Shots == beforeShots,
                    "Nonplaying independent throw was not atomic: " + phase);
            }
        }

        private static void CheckRoutesAndPickups()
        {
            var sim = Mission(0);
            Require(sim.AvailableWeapons.Length == 1 && sim.Equipment == EquipmentType.Pistol &&
                !sim.ToggleEquipment() && !sim.CollectSupply(), "Default is the source pistol, no camera or phantom pickup.");
            Require(sim.Equip(EquipmentType.Camera) && sim.LegacyCameraEnabled && sim.TryTakePhoto(null, out _),
                "Explicit old camera API remains an opt-in compatibility path.");
            sim = Mission(0);
            ReachRoute(sim, 1);
            sim.Health = 50;
            Require(!sim.IsWeaponAvailable(EquipmentType.Gun) && sim.SupplyWeapon == EquipmentType.Gun &&
                sim.CollectSupply() && sim.IsWeaponAvailable(EquipmentType.Gun) && sim.Health == 65, "Physical Thompson pickup.");
            var collected = Snapshot(sim);
            Require(!sim.CollectSupply(), "Pickup grants only once.");
            Same(collected, Snapshot(sim), "Duplicate pickup has zero side effects");
            sim = Mission(1);
            Require(!sim.IsWeaponAvailable(EquipmentType.Rifle) && !sim.IsWeaponAvailable(EquipmentType.Grenade), "First-chapter drops not pregranted.");
            ReachRoute(sim, 3); Require(sim.CollectSupply() && sim.IsWeaponAvailable(EquipmentType.Rifle) &&
                sim.IsWeaponAvailable(EquipmentType.Grenade), "Rifle and grenade pickup.");
            sim = Mission(6);
            Require(!sim.IsWeaponAvailable(EquipmentType.MachineGun), "Light MG not granted on level entry.");
            ReachRoute(sim, 1);
            Require(sim.CollectSupply() && sim.IsWeaponAvailable(EquipmentType.MachineGun), "Light MG obtained at base outer wall.");
            sim = Mission(7);
            ReachRoute(sim, 2);
            Require(!sim.IsWeaponAvailable(EquipmentType.Rocket) && !sim.CollectSupply(), "Church rocket waits for rescue exit.");
            foreach (var e in sim.Enemies) if (e.Wave == 2) e.Dead = true;
            Require(sim.Step(.05f).TrueForAll(e => e.Kind != "route") && sim.EscortProgress < 1f &&
                sim.RouteIndex == 2 && !sim.CollectSupply(), "Cleared threats alone cannot skip hostage exit.");
            sim.TogglePause(); Frozen(sim, "Hostage exit pauses"); sim.TogglePause();
            Until(sim, () => sim.RouteIndex == 3);
            Require(sim.IsWeaponAvailable(EquipmentType.Rocket) && sim.RouteTime == 0f &&
                sim.Enemies.TrueForAll(e => e.Wave != 3 || !e.Active), "Exit then fallback pickup then route, before dual armored spawn.");
            sim = Mission(5); ReachRoute(sim, 1);
            Require(!sim.CollectSupply() && !sim.IsWeaponAvailable(EquipmentType.HeavyGun), "Occupied mount cannot be picked up.");
            var defender = sim.Enemies.Find(e => e.Wave == 1 && e.Entry == EnemyEntry.Mounted);
            Require(defender != null && defender.Role == EnemyRole.MachineGunner, "Enemy competes for gun emplacement.");
            defender.Dead = true;
            Require(sim.CollectSupply() && sim.Equip(EquipmentType.HeavyGun) && sim.Reserve == 0 && sim.Ammo == 250,
                "Mounted gun has finite ammunition.");
            ReachRoute(sim, 2);
            Require(!sim.IsWeaponAvailable(EquipmentType.HeavyGun) && !sim.Equip(EquipmentType.HeavyGun) &&
                sim.Equipment != EquipmentType.HeavyGun, "Mounted weapon is left behind on route advance.");
            sim = Mission(0); ReachRoute(sim, 1);
            foreach (var e in sim.Enemies) if (e.Wave == 1) e.Dead = true;
            sim.Step(.05f);
            Require(sim.RouteIndex == 2 && sim.IsWeaponAvailable(EquipmentType.Gun), "Missed optional item auto-grants on exit.");
            var future = sim.Enemies.Find(e => e.Wave == 3);
            future.Active = true;
            int hp = future.Hp; float age = future.Age;
            sim.TryShoot(future.Id, true, out bool hit, out _, out _);
            sim.ApplyExplosion(future.Pos + Vector3.up, 10000f, 1000, new[] { future.Id });
            sim.NotifyNearMiss(future.Pos + Vector3.up, 10000f);
            sim.Step(.05f);
            Require(!hit && future.Hp == hp && future.Age == age && future.Suppression == 0f,
                "Even stale active flags cannot attack, simulate or blast a future station.");
        }

        private static void CheckPhotosScoringAndBlasts()
        {
            var sim = Mission(0); sim.LegacyCameraEnabled = true;
            var first = sim.Enemies[0]; first.Active = true; first.Hp = 4;
            Require(sim.TryShoot(first.Id, false, out bool hit, out bool killed, out _) && hit && !killed &&
                first.Hp == 2 && sim.Score == 0, "Nonlethal hits cannot farm score.");
            Require(!sim.TryShoot(first.Id, true, out _, out _, out _), "Cooldown blocks immediate repeat.");
            Until(sim, () => sim.Cooldown == 0f);
            Require(sim.TryShoot(first.Id, true, out hit, out killed, out _) && hit && killed &&
                sim.Headshots == 1 && sim.Score == 150 && sim.Combo == 1, "Source-like 150 headshot scoring; combo is informational.");
            sim.Equip(EquipmentType.Camera);
            Require(sim.TryTakePhoto(first.Id, out bool captured) && !captured, "Dead enemy cannot score via photo.");
            var second = sim.Enemies[1]; second.Active = true;
            Require(!sim.TryTakePhoto(second.Id, out _), "Photo cooldown.");
            Until(sim, () => sim.PhotoLeft == 0f);
            int ammo = sim.Ammo;
            Require(sim.TryTakePhoto(second.Id, out captured) && captured && !second.IsPresent && !second.Moving &&
                sim.Captures == 1 && sim.Ammo == ammo, "Capture distinct from kills and ammo.");
            sim.Equip(EquipmentType.Pistol); Until(sim, () => sim.Cooldown == 0f);
            Require(sim.TryShoot(second.Id, true, out hit, out killed, out _) && !hit && !killed, "Captured cannot be hit.");
            Advance(sim, 3.1f); Require(sim.Combo == 0, "Combo expires.");
            sim = Mission(14);
            var a = sim.Enemies[0]; var b = sim.Enemies[1];
            a.Active = b.Active = true; a.Pos = b.Pos = new Vector3(0f, 0f, sim.CurrentStage.RigZ - 12f);
            int hp = b.Hp;
            sim.ApplyExplosion(a.Pos + Vector3.up, 4f, 3, new[] { a.Id, a.Id });
            Require(a.Hp == a.MaxHp - 3 && b.Hp == hp, "Approved blast damages once, never through unapproved wall.");
            hp = a.Hp;
            sim.ApplyExplosion(a.Pos, 4f, 10, null);
            sim.ApplyExplosion(new Vector3(float.NaN, 0f, 0f), 4f, 10, new[] { a.Id });
            sim.ApplyExplosion(a.Pos, float.PositiveInfinity, 10, new[] { a.Id });
            sim.ApplyExplosion(a.Pos, 4f, int.MinValue, new[] { a.Id });
            Require(a.Hp == hp, "Bad explosion fields fail closed.");
            sim.Equip(EquipmentType.Pistol);
            Require(sim.TryShoot(a.Id, true, out hit, out _, out _) && a.Hp == hp - 2, "Vehicle cannot take infantry head multiplier.");
            sim = Mission(0);
            for (int i = 0; i < 6; i++)
            {
                var target = sim.Enemies[i]; target.Active = true; target.Hp = 2;
                Until(sim, () => sim.Cooldown == 0f);
                Require(sim.TryShoot(target.Id, true, out _, out killed, out _) && killed, "Combo kill fixture.");
            }
            Require(sim.Combo == 5 && sim.Headshots == 6 && sim.Hits == 6 && sim.Kills == 6 && sim.Score == 900,
                "Combo cap and exact counters without invented combo bonus.");
            sim = Mission(0); first = sim.Enemies[0]; first.Active = true;
            sim.TryShoot(first.Id, false, out _, out killed, out _);
            Require(killed && sim.Score == 100, "Body kill scores 100.");
        }

        private static void CheckPauseAndObjectives()
        {
            foreach (var stage in new[] { 0, 2, 14 })
            {
                var sim = Mission(stage); Advance(sim, 2f);
                sim.TryShoot(null, false, out _, out _, out _); sim.RequestReload();
                sim.NotifyNearMiss(sim.Enemies[0].Pos, 2f);
                sim.TogglePause(); Frozen(sim, "Battle/objective pause " + stage);
                sim.TogglePause();
                float elapsed = sim.Elapsed, reload = sim.ReloadLeft;
                sim.Step(.05f);
                Require(sim.Elapsed > elapsed && sim.ReloadLeft < reload, "Resume clocks.");
            }
            var rescue = Mission(2);
            ReachRoute(rescue, 1);
            foreach (var e in rescue.Enemies) if (e.Wave == 1) { e.Active = true; e.HasLineOfSight = true; }
            Advance(rescue, 1f);
            Require(rescue.EscortProgress == 0f, "Uncontrolled combat blocks escort movement.");
            int removed = 0;
            foreach (var e in rescue.Enemies)
            {
                if (e.Wave != 1) continue;
                e.HasLineOfSight = false;
                if (!e.IsCaptor && removed++ < GameSimulation.GetStationCount(2,1)/2+1) e.Dead = true;
            }
            Advance(rescue, 1f); Require(rescue.EscortProgress == 0f, "Suppression does not release a living captor's hostage.");
            rescue.Enemies.Find(e => e.Wave == 1 && e.IsCaptor).Dead = true;
            Advance(rescue, 1f); Require(rescue.EscortProgress > 0f && rescue.EscortProgress < 1f, "Captor defeated and controlled combat permits exit.");
            rescue.HitCivilian(100);
            Require(rescue.Phase == GamePhase.Lost && rescue.ObjectiveHealth == 0 && rescue.FailureReason.Length > 0, "Civilian loss.");
            var clear = Mission(14);
            var before = Snapshot(clear);
            clear.DamageObjective(int.MinValue); clear.DamageObjective(int.MaxValue); clear.HitCivilian(100);
            Same(before, Snapshot(clear), "No imaginary relay or civilian outside authored stations");
            CompleteMission(clear);
            Require(clear.ObjectiveComplete && clear.Phase == GamePhase.Transition, "Tank clear alone ends HQ mission.");
            var civilian = Mission(0);
            ReachRoute(civilian,2);
            civilian.HitCivilian(-1); Require(civilian.ObjectiveHealth == 100, "Negative friendly damage ignored.");
            civilian.HitCivilian(int.MaxValue);
            Require(civilian.Phase == GamePhase.Lost && civilian.ObjectiveHealth == 0,
                "Ordinary opening bystander can fail a non-rescue mission.");
            var defend = Mission(0); ReachRoute(defend, 3); CompleteMission(defend);
            Require(defend.ObjectiveComplete && defend.Phase == GamePhase.Transition, "No artificial defend timer after final station.");

            // Round 20: Hostage 1-hit lethal & immediate Lost vs Civilian 100 HP.
            var hostageSim = Mission(2);
            ReachRoute(hostageSim, 1);
            Require(hostageSim.ObjectiveHealth == 2, "Hostage route must start with 2 HP.");
            hostageSim.HitCivilian(2);
            Require(hostageSim.Phase == GamePhase.Lost && hostageSim.ObjectiveHealth == 0 &&
                hostageSim.FailureReason == "人质遇难，任务失败",
                "Single pistol hit on hostage must immediately fail with 人质遇难，任务失败.");
            var civSim = Mission(0);
            ReachRoute(civSim, 2);
            Require(civSim.ObjectiveHealth == 100, "Civilian route must keep 100 HP.");

            // Round 20: Assist weapon unlock persists across natural completion, skip beat/stage, and retry; cleared on Reset/Restore.
            var cheatSim = Mission(0);
            Require(!cheatSim.IsWeaponAvailable(EquipmentType.Rocket) && !cheatSim.IsWeaponAvailable(EquipmentType.MachineGun),
                "Weapons must not be unlocked by default.");
            cheatSim.CheatUnlockAllWeapons();
            Require(cheatSim.IsWeaponAvailable(EquipmentType.Rocket) && cheatSim.IsWeaponAvailable(EquipmentType.MachineGun),
                "CheatUnlockAllWeapons did not unlock weapons.");
            cheatSim.CheatSkipBeat();
            Require(cheatSim.IsWeaponAvailable(EquipmentType.Rocket) && cheatSim.IsWeaponAvailable(EquipmentType.MachineGun),
                "CheatSkipBeat cleared Assist weapon unlock.");
            cheatSim.RetryCurrentBeat();
            Require(cheatSim.IsWeaponAvailable(EquipmentType.Rocket) && cheatSim.IsWeaponAvailable(EquipmentType.MachineGun),
                "RetryCurrentBeat cleared Assist weapon unlock.");
            cheatSim.CheatSkipStage();
            Require(cheatSim.IsWeaponAvailable(EquipmentType.Rocket) && cheatSim.IsWeaponAvailable(EquipmentType.MachineGun),
                "CheatSkipStage cleared Assist weapon unlock.");
            CompleteMission(cheatSim);
            Advance(cheatSim, 4f);
            Require(cheatSim.IsWeaponAvailable(EquipmentType.Rocket) && cheatSim.IsWeaponAvailable(EquipmentType.MachineGun),
                "Natural stage advance cleared Assist weapon unlock.");
            var cp = cheatSim.CreateCheckpoint();
            cheatSim.Reset();
            Require(!cheatSim.IsWeaponAvailable(EquipmentType.Rocket), "Reset must clear Assist weapon unlock.");
            cheatSim.CheatUnlockAllWeapons();
            cheatSim.RestoreCheckpoint(cp);
            Require(!cheatSim.IsWeaponAvailable(EquipmentType.Rocket), "RestoreCheckpoint must clear Assist weapon unlock.");

            // Round 20: Sniper spawn & natural Reposition vary within Deck bounds (3.8m) on elevated routes.
            var sniperSim = Tactical(EnemyRole.Sniper, 1);
            Require(GameSimulation.HasElevatedFire(sniperSim.StageIndex, sniperSim.RouteIndex),
                "Sniper reposition fixture must run on an elevated route.");
            var sniper = sniperSim.Enemies[0];
            var deckStart = new Vector3(4.45f, 3.8f, sniperSim.RouteZ - 18f);
            sniper.Pos = deckStart;
            sniper.CoverPosition = deckStart;
            sniper.Destination = deckStart;
            sniper.Intent = EnemyIntent.Aim;
            sniper.IntentTime = 0f;
            sniper.FireIn = 0f;
            sniper.Suppression = 0f;
            sniperSim.SetEnemyLineOfSight(sniper.Id, false);
            var seenPositions = new HashSet<Vector3>();
            for (int cycle = 0; cycle < 6; cycle++)
            {
                int prevCycle = sniper.AttackCycle;
                int waitSteps = 0;
                while (sniper.AttackCycle == prevCycle && waitSteps++ < 200)
                {
                    sniperSim.SetEnemyLineOfSight(sniper.Id, false);
                    sniperSim.Step(0.05f);
                }
                Require(sniper.AttackCycle == prevCycle + 1,
                    $"Sniper did not trigger natural Reposition within 10s at cycle {cycle} (intent={sniper.Intent}, time={sniper.IntentTime:F2}).");
                int moveSteps = 0;
                while ((sniper.Moving || Vector3.Distance(sniper.Pos, sniper.Destination) > 0.01f) && moveSteps++ < 200)
                {
                    sniperSim.SetEnemyLineOfSight(sniper.Id, false);
                    sniperSim.Step(0.05f);
                }
                Require(Vector3.Distance(sniper.Pos, sniper.Destination) <= 0.01f,
                    $"Sniper did not complete Reposition movement within 10s at cycle {cycle} (pos={sniper.Pos}, dest={sniper.Destination}).");
                float ax = Mathf.Abs(sniper.Pos.x);
                float dz = sniperSim.RouteZ - sniper.Pos.z;
                Require(Mathf.Abs(sniper.Pos.y - 3.8f) < 0.01f && Mathf.Abs(sniper.Destination.y - 3.8f) < 0.01f &&
                    ax >= 4.18f - 0.01f && ax <= 4.76f + 0.01f && dz >= 17.30f - 0.01f && dz <= 18.70f + 0.01f,
                    $"Sniper reposition out of Deck bounds: pos={sniper.Pos}, dest={sniper.Destination}");
                seenPositions.Add(sniper.Pos);
            }
            Require(seenPositions.Count >= 3, "Sniper natural reposition did not vary across attack cycles.");

            var seedA1 = new GameSimulation(1937) { UnlockedStage = 15 }; seedA1.StartMission(14);
            var seedA2 = new GameSimulation(1937) { UnlockedStage = 15 }; seedA2.StartMission(14);
            var seedB = new GameSimulation(1938) { UnlockedStage = 15 }; seedB.StartMission(14);
            var snipersA1 = seedA1.Enemies.FindAll(e => e.Role == EnemyRole.Sniper);
            var snipersA2 = seedA2.Enemies.FindAll(e => e.Role == EnemyRole.Sniper);
            var snipersB = seedB.Enemies.FindAll(e => e.Role == EnemyRole.Sniper);
            Require(snipersA1.Count > 0 && snipersA1.Count == snipersA2.Count && snipersA1.Count == snipersB.Count,
                "Seeded sniper comparison requires matching authored sniper count.");
            bool seedVaried = false;
            int onFootSnipers = 0;
            for (int i = 0; i < snipersA1.Count; i++)
            {
                var sA1 = snipersA1[i];
                var sA2 = snipersA2[i];
                var sB = snipersB[i];
                Require(sA1.Pos.Equals(sA2.Pos) && sA1.Destination.Equals(sA2.Destination),
                    "Same seed must produce identical sniper spawn and destination positions.");
                if (!sA1.Pos.Equals(sB.Pos) || !sA1.Destination.Equals(sB.Destination)) seedVaried = true;
                float routeZ = CampaignRoute.Z(14, sA1.Wave);
                Require(GameSimulation.HasElevatedFire(14, sA1.Wave),
                    $"Authored sniper wave {sA1.Wave} must have elevated deck.");
                float destAx = Mathf.Abs(sA1.Destination.x);
                float destDz = routeZ - sA1.Destination.z;
                bool destOnDeck = Mathf.Abs(sA1.Destination.y - 3.8f) < 0.01f &&
                    destAx >= 4.18f - 0.01f && destAx <= 4.76f + 0.01f &&
                    destDz >= 17.30f - 0.01f && destDz <= 18.70f + 0.01f;
                if (sA1.Entry == EnemyEntry.OnFoot)
                {
                    onFootSnipers++;
                    float posAx = Mathf.Abs(sA1.Pos.x);
                    float posDz = routeZ - sA1.Pos.z;
                    Require(Mathf.Abs(sA1.Pos.y - 3.8f) < 0.01f &&
                        posAx >= 4.18f - 0.01f && posAx <= 4.76f + 0.01f &&
                        posDz >= 17.30f - 0.01f && posDz <= 18.70f + 0.01f && destOnDeck,
                        $"OnFoot sniper spawn/destination out of Deck bounds: pos={sA1.Pos}, dest={sA1.Destination}");
                }
                else if (sA1.Entry == EnemyEntry.Drop)
                {
                    Require(Mathf.Abs(Mathf.Abs(sA1.Pos.x) - 4.6f) < 0.01f &&
                        Mathf.Abs(sA1.Pos.y - 5f) < 0.01f &&
                        Mathf.Abs((routeZ - sA1.Pos.z) - 15f) < 0.01f && destOnDeck,
                        $"Drop sniper entry/destination mismatch: pos={sA1.Pos}, dest={sA1.Destination}");
                }
                else
                {
                    Require(false, $"Unexpected sniper entry {sA1.Entry} at wave {sA1.Wave}: pos={sA1.Pos}, dest={sA1.Destination}");
                }
            }
            Require(onFootSnipers > 0, "Seeded sniper comparison must include OnFoot deck snipers.");
            Require(seedVaried, "Different seeds must vary authored sniper spawn positions.");

            // Round 20: Non-elevated sniper ground invariant across all 16 stages / 64 beats.
            int totalSnipersChecked = 0;
            for (int stage = 0; stage < 16; stage++)
            {
                var allSim = Mission(stage);
                foreach (var e in allSim.Enemies)
                {
                    if (e.Role != EnemyRole.Sniper) continue;
                    totalSnipersChecked++;
                    if (!GameSimulation.HasElevatedFire(stage, e.Wave))
                    {
                        Require(Mathf.Abs(e.Destination.y) < 0.01f && Mathf.Abs(e.CoverPosition.y) < 0.01f,
                            $"Non-elevated sniper has airborne destination/cover at {stage}/{e.Wave}: dest={e.Destination}, cover={e.CoverPosition}");
                        if (e.Entry == EnemyEntry.Boat)
                            Require(Mathf.Abs(e.Pos.y) < 0.01f,
                                $"Boat sniper spawn is not on ground at {stage}/{e.Wave}: pos={e.Pos}");
                    }
                }
            }
            Require(totalSnipersChecked > 0, "Campaign sweep found no authored snipers.");

            // Round 20: Real EnemyEntry.Drop elevated sniper descends from 5m to 3.8m deck, reaches Destination, and stays at 3.8m for 30 frames.
            var dropSim = Mission(14);
            ReachRoute(dropSim, 1);
            var dropSniper = dropSim.Enemies.Find(e => e.Wave == 1 && e.Role == EnemyRole.Sniper && e.Entry == EnemyEntry.Drop);
            Require(dropSniper != null, "No authored EnemyEntry.Drop sniper found at stage 14 beat 1.");
            Require(Mathf.Abs(dropSniper.Pos.y - 5f) < 0.01f && Mathf.Abs(dropSniper.Destination.y - 3.8f) < 0.01f,
                $"Drop sniper initial heights mismatch: pos={dropSniper.Pos}, dest={dropSniper.Destination}");
            foreach (var other in dropSim.Enemies)
                if (other.Wave == 1 && other != dropSniper) other.Dead = true;
            int dropSpawnSteps = 0;
            while (!dropSniper.Active && dropSpawnSteps++ < 400) dropSim.Step(0.05f);
            Require(dropSniper.Active, "Authored Drop sniper did not spawn within 20s.");
            int dropMoveSteps = 0;
            while ((dropSniper.Moving || Vector3.Distance(dropSniper.Pos, dropSniper.Destination) > 0.01f) && dropMoveSteps++ < 400)
            {
                dropSim.Step(0.05f);
                Require(dropSniper.Pos.y >= 3.8f - 0.01f && dropSniper.Pos.y <= 5.01f,
                    $"Drop sniper fell below 3.8m deck during descent/movement: pos={dropSniper.Pos}, dest={dropSniper.Destination}");
            }
            float dropAx = Mathf.Abs(dropSniper.Pos.x);
            float dropDz = dropSim.RouteZ - dropSniper.Pos.z;
            Require(Vector3.Distance(dropSniper.Pos, dropSniper.Destination) <= 0.01f &&
                Mathf.Abs(dropSniper.Pos.y - 3.8f) < 0.01f &&
                dropAx >= 4.18f - 0.01f && dropAx <= 4.76f + 0.01f &&
                dropDz >= 17.30f - 0.01f && dropDz <= 18.70f + 0.01f,
                $"Drop sniper did not land and reach 3.8m Deck destination: pos={dropSniper.Pos}, dest={dropSniper.Destination}");
            for (int holdFrame = 0; holdFrame < 30; holdFrame++)
            {
                dropSim.Step(0.05f);
                Require(Mathf.Abs(dropSniper.Pos.y - 3.8f) < 0.01f,
                    $"Drop sniper fell off 3.8m deck after landing at frame {holdFrame}: pos={dropSniper.Pos}, dest={dropSniper.Destination}");
            }
        }

        private static void CheckTimeBoundaries()
        {
            var sim = Mission(0);
            foreach (var delta in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                var before = Snapshot(sim);
                Require(sim.Step(delta).Count == 0, "Invalid delta emits nothing.");
                Same(before, Snapshot(sim), "Invalid delta freezes state");
            }
            sim.Step(5f);
            Require(sim.StageTime == .05f && sim.Elapsed == .05f, "Frame delta clamp retained.");
            sim.Combo = 3; sim.ComboAt = 0f; sim.Elapsed = 2.95f; sim.Step(.05f);
            Require(sim.Combo == 0 && sim.Elapsed == 3f, "Exact combo deadline.");
            CompleteMission(sim); Require(sim.Phase == GamePhase.Transition, "Boundary transition fixture.");
            foreach (var delta in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                var before = Snapshot(sim); Require(sim.Step(delta).Count == 0, "Invalid transition delta emits nothing.");
                Same(before, Snapshot(sim), "Invalid transition clock");
            }
        }

        private static void CheckTactics()
        {
            var sim = Tactical(EnemyRole.Rifleman); var e = sim.Enemies[0];
            bool ducked = false, peeked = false, fired = false;
            for (int i = 0; i < 600; i++)
            {
                var events = sim.Step(.05f);
                ducked |= e.Crouched;
                peeked |= !e.Crouched && Mathf.Abs(e.Pos.x - e.CoverPosition.x) >= 1.3f;
                foreach (var ev in events)
                    if (ev.Kind == "enemy-fire")
                    { fired = true; Require(!e.Crouched && e.HasLineOfSight, "No hidden fire from crouched cover."); }
                Require(Mathf.Abs(e.Pos.x) <= 4.81f && e.Warning >= 0f && e.Warning <= 1f, "Tactical bounds/warning.");
            }
            Require(ducked && peeked && fired && e.Walked > 2f, "Actual cover/peek/reload locomotion cycle.");
            sim.SetEnemyLineOfSight(e.Id, false);
            Require(Advance(sim, 10f, "enemy-fire") == 0, "LOS readiness never fires blindly.");
            sim.SetEnemyLineOfSight(e.Id, true);
            sim.NotifyNearMiss(e.Pos + Vector3.up, 1f); sim.NotifyNearMiss(e.Pos + Vector3.up, 1f);
            Require(e.Suppression > .65f && Advance(sim, 1f, "enemy-fire") == 0, "Suppression interrupts fire.");
            foreach (var role in new[] { EnemyRole.Grenadier, EnemyRole.Sniper, EnemyRole.MachineGunner, EnemyRole.ArmoredCar,
                EnemyRole.Tank, EnemyRole.Officer, EnemyRole.Boss, EnemyRole.Ronin, EnemyRole.Suicide, EnemyRole.Ninja })
            {
                sim = Tactical(role); e = sim.Enemies[0];
                string expected = role == EnemyRole.Tank || role == EnemyRole.Boss ? "enemy-rocket" :
                    role == EnemyRole.Grenadier || role == EnemyRole.Suicide || role == EnemyRole.Ninja ? "enemy-grenade" :
                    role == EnemyRole.Ronin ? "enemy-melee" : "enemy-fire";
                bool saw = false;
                for (int i = 0; i < 1600 && !saw; i++)
                    foreach (var ev in sim.Step(.05f))
                        if (ev.Kind == expected) { saw = true; Require(ev.Damage > 0 && sim.Health == 100, "Controller alone applies enemy hazard damage."); }
                Require(saw, "Role-specific attack: " + role);
                Require(e.Walked > 0f || role == EnemyRole.Sniper, "Role movement: " + role);
            }
            sim = Tactical(EnemyRole.Officer); e = sim.Enemies[0];
            e.Intent = EnemyIntent.Flank; e.Destination = e.Pos + Vector3.right * 5f; e.Pace = .5f; e.FireIn = 0f;
            bool movingShot = false;
            for (int i = 0; i < 100; i++)
                if (Count(sim.Step(.05f), "enemy-fire") > 0 && e.Moving) movingShot = true;
            Require(movingShot, "Flanking officer fires while relocating.");
            foreach (var role in new[] { EnemyRole.Sniper, EnemyRole.Ronin, EnemyRole.Ninja, EnemyRole.ArmoredCar })
            {
                sim = Tactical(role, 2); e = sim.Enemies[0];
                Advance(sim, 35f);
                Require(e.Pos.z < sim.RouteZ && e.Pos.z > sim.RouteZ - 40f &&
                    e.Destination.z < sim.RouteZ && e.Destination.z > sim.RouteZ - 40f, "AI never repositions to stage-zero station: " + role);
            }
        }

        private static void CheckSpecialEncounters()
        {
            var sim = Mission(3);
            ReachRoute(sim, 3);
            var kameda = sim.Enemies.Find(e => e.Encounter == EnemyEncounter.Kameda);
            Require(kameda != null, "Authored Kameda.");
            kameda.Active = true; sim.Equip(EquipmentType.Pistol);
            int killsBefore = sim.Kills;
            for (int i = 0; i < 40 && kameda.BossPhase == 0; i++)
            { Until(sim, () => sim.Cooldown == 0f && sim.ReloadLeft == 0f); sim.TryShoot(kameda.Id, true, out _, out _, out _); }
            Require(kameda.BossPhase == 1 && !kameda.Dead && sim.Kills == killsBefore && kameda.PhaseLeft > 0f, "False death is not a kill/clear.");
            sim.TogglePause(); Frozen(sim, "Boss recovery pauses"); sim.TogglePause();
            Require(Until(sim, () => kameda.PhaseLeft == 0f, "boss-phase") == 1 && kameda.Hp == kameda.MaxHp,
                "Kameda returns once with second phase.");
            sim = Mission(10);
            var masters = sim.Enemies.FindAll(e => e.Encounter == EnemyEncounter.SwordMaster);
            Require(masters.Count == 3 && masters[1].PredecessorId == masters[0].Id &&
                masters[2].PredecessorId == masters[1].Id, "Three ordered masters, no invented names.");
            sim = Mission(11);
            Require(sim.Enemies.FindAll(e => e.Encounter == EnemyEncounter.BioLeader).Count == 2 &&
                sim.Enemies.Exists(e => e.Encounter == EnemyEncounter.BioSoldier), "Biochemical horde and two leaders.");
            Advance(sim, 30f);
            Require(sim.Enemies.TrueForAll(e => e.Encounter != EnemyEncounter.BioLeader || !e.Active), "Bio leaders wait for outer guards.");
            sim = Mission(13);
            ReachRoute(sim, 3);
            sim.Equip(EquipmentType.Pistol); Advance(sim, 2f);
            var ito = sim.Enemies.Find(e => e.Encounter == EnemyEncounter.Ito);
            Require(ito != null && sim.Enemies.FindAll(e => e.Encounter == EnemyEncounter.NinjaDecoy).Count == 3, "Ninja decoys.");
            ito.Active = true; ito.Warning = 1f; int hp = ito.Hp;
            sim.TryShoot(ito.Id, true, out bool hit, out _, out _);
            Require(!hit && ito.Hp == hp, "Decoys protect the real ninja.");
            foreach (var e in sim.Enemies) if (e.Encounter == EnemyEncounter.NinjaDecoy) e.Dead = true;
            sim.Cooldown = 0f; ito.Warning = 1f;
            Require(sim.TryShoot(ito.Id, true, out hit, out _, out _) && hit && ito.Hp < hp, "Attack window after decoys.");
            sim = Mission(13);
            ReachRoute(sim, 3);
            ito = sim.Enemies.Find(e => e.Encounter == EnemyEncounter.Ito);
            foreach (var e in sim.Enemies) if (e != ito) e.Dead = true;
            ito.Active = true; ito.Intent = EnemyIntent.Cover;
            ito.Pos = ito.CoverPosition; ito.Destination = ito.Pos;
            bool opened = false;
            for (int i = 0; i < 400 && !opened; i++)
            {
                sim.NotifyNearMiss(ito.Pos + Vector3.up, .35f);
                sim.Step(.05f);
                opened = ito.Warning >= .55f;
            }
            Require(opened, "Guarded ninja must still open an attack window under continuous near misses.");
            sim = Mission(7);
            Require(sim.Enemies[sim.Enemies.Count - 1].Role == EnemyRole.ArmoredCar &&
                sim.Enemies[sim.Enemies.Count - 2].Role == EnemyRole.ArmoredCar &&
                sim.CurrentStage.ObjectiveKind == ObjectiveKind.Rescue, "Church rescue and two armored cars.");
            sim = Mission(14); Require(sim.Enemies[sim.Enemies.Count-1].Role == EnemyRole.Tank, "97-type tank finale.");
            sim = Mission(15);
            var hattoris = sim.Enemies.FindAll(e => e.Encounter == EnemyEncounter.Hattori);
            var duel = sim.Enemies.Find(e => e.Encounter == EnemyEncounter.Hasegawa);
            Require(hattoris.Count == 2 && hattoris[0].Wave == 1 && hattoris[1].Wave == 3 &&
                duel != null && duel.MaxHp == 2 && duel.PhaseLeft > 0f, "Hattori spans two real courtyards; final duel is not a bullet sponge.");
            Advance(sim, 20f); Require(!duel.Active, "Duel cannot spawn before all guards and Hattori are defeated.");
            ReachRoute(sim, 2);
            Require(hattoris[0].Retreated && !hattoris[0].Dead && !hattoris[0].Active && !hattoris[1].Active,
                "First Hattori retreats, is not scored as a fake kill and does not spawn final court early.");
            ReachRoute(sim, 3);
            foreach (var e in sim.Enemies) if (e != duel) e.Dead = true;
            duel.Active = true; sim.Equip(EquipmentType.Pistol);
            Until(sim,()=>sim.Cooldown==0f && sim.ReloadLeft==0f);
            duel.PhaseLeft=0; duel.Warning=.49f;
            Require(sim.TryShoot(duel.Id,true,out hit,out _,out _) && !hit && duel.Hp==2,
                "Surrendering general cannot be killed before the visible draw.");
            Until(sim,()=>sim.Cooldown==0f);
            duel.Warning=.5f;
            Require(sim.TryShoot(duel.Id,true,out hit,out bool ended,out _) && hit && ended,
                "The one-second visible draw window permits a normal pistol headshot.");
            for (int stage = 0; stage < 16; stage++)
            {
                sim = Mission(stage);
                for (int beat = 0; beat < 4; beat++)
                {
                    var entries = sim.Enemies.FindAll(e => e.Wave == beat);
                    if (CampaignRoute.Has(stage, beat, RouteFeature.Hostage))
                        Require(entries.Exists(e => e.IsCaptor), "Every hostage station has a distinct captor.");
                    if (CampaignRoute.Has(stage, beat, RouteFeature.Drop))
                        Require(entries.Exists(e => e.Entry == EnemyEntry.Drop && e.Pos.y > 0f), "Drop station has actual elevated entry.");
                    if (CampaignRoute.Has(stage, beat, RouteFeature.Mount))
                        Require(entries.Exists(e => e.Entry == EnemyEntry.Mounted && e.Role == EnemyRole.MachineGunner), "Contested fixed gun station.");
                    if (CampaignRoute.Has(stage, beat, RouteFeature.CarRide))
                        Require(entries.TrueForAll(e => e.Entry == EnemyEntry.Ride), "Pursuit gunfire starts after boarding.");
                    if (CampaignRoute.Has(stage, beat, RouteFeature.Boat))
                        Require(entries.Exists(e => e.Entry == EnemyEntry.Boat && e.SpawnAt > 3f), "Ship arrival delays deployment.");
                    if (CampaignRoute.Has(stage, beat, RouteFeature.Truck) && !CampaignRoute.Has(stage, beat, RouteFeature.CarRide))
                        Require(entries.Exists(e => e.Entry == EnemyEntry.Truck && e.SpawnAt > 3f), "Truck arrival delays deployment.");
                    if (CampaignRoute.Has(stage, beat, RouteFeature.Motorbike) && !CampaignRoute.Has(stage, beat, RouteFeature.CarRide))
                        Require(entries.Exists(e => e.Entry == EnemyEntry.Motorbike && e.Intent == EnemyIntent.Flank &&
                            e.Destination.x * e.Pos.x < 0f), "Motorized arrival crosses the firing lane: " + stage + "/" + beat);
                }
            }
            sim = Mission(0); ReachRoute(sim, 2);
            var drop = sim.Enemies.Find(e => e.Wave == 2 && e.Entry == EnemyEntry.Drop);
            Until(sim, () => drop.Active);
            float height = drop.Pos.y;
            sim.Step(.05f);
            Require(drop.Pos.y < height && drop.Moving && drop.Warning == 0f, "Drop entry descends before attacking.");
            var rooftop = sim.Enemies.Find(e => e.Wave == 2 && e.Role == EnemyRole.Grenadier && e.Pos.y > 0f);
            for (int frame = 0; frame < 1000; frame++)
            {
                sim.Step(.05f);
                Require(Mathf.Abs(rooftop.Pos.x) <= 4.81f && rooftop.Pos.y > 3f, "Rooftop thrower does not peek outside the world wall.");
            }
            sim = Mission(8); ReachRoute(sim, 1);
            var mount = sim.Enemies.Find(e => e.Wave == 1 && e.Entry == EnemyEntry.Mounted);
            Until(sim, () => mount.Active && Vector3.Distance(mount.Pos, mount.CoverPosition) < .1f);
            sim.NotifyNearMiss(mount.Pos + Vector3.up, 1f); sim.NotifyNearMiss(mount.Pos + Vector3.up, 1f);
            Advance(sim, 18f);
            Require(Vector3.Distance(mount.Pos, mount.CoverPosition) < .1f, "Suppressed gunner remains at the fixed emplacement.");
        }

        private static void CheckCheckpointBoundaries()
        {
            var sim = Mission(4);
            var valid = sim.CreateCheckpoint();
            var target = new GameSimulation();
            var before = Snapshot(target);
            Action<CampaignCheckpoint>[] corrupt =
            {
                c => c.Version--, c => c.Version++, c => c.StageIndex = -1, c => c.StageIndex = 16,
                c => c.UnlockedStage = -1, c => c.UnlockedStage = 16,
                c => { c.UnlockedStage = 0; c.StageIndex = 1; },
                c => c.CompletedStages = -1, c => c.CompletedStages = 1 << 16,
                c => c.CompletedCampaign = true, c => c.Elapsed = float.NaN,
                c => c.Elapsed = float.PositiveInfinity, c => c.Elapsed = float.NegativeInfinity,
                c => c.Elapsed = -1f, c => { c.UnlockedStage = 2; c.StageIndex = 2; c.CompletedStages = 1 << 7; },
                c => { c.StageIndex = c.UnlockedStage = 0; c.CompletedStages = 1; }
            };
            Require(!target.RestoreCheckpoint(null), "Null checkpoint rejected.");
            foreach (var mutate in corrupt)
            {
                var bad = valid.Copy(); mutate(bad);
                Require(!target.RestoreCheckpoint(bad), "Malformed checkpoint rejected.");
                Same(before, Snapshot(target), "Bad restore is atomic");
            }
            var bounded = valid.Copy();
            bounded.CompletedStages = 15; bounded.Score = int.MaxValue; bounded.Shots = int.MaxValue;
            bounded.Hits = int.MaxValue; bounded.Kills = int.MaxValue; bounded.Headshots = int.MaxValue;
            bounded.Captures = int.MaxValue; bounded.Photos = int.MinValue; bounded.Elapsed = float.MaxValue;
            Require(target.RestoreCheckpoint(bounded), "Structurally valid oversized counters are clamped.");
            Require(target.Kills <= GameSimulation.TotalEnemies && target.Hits <= target.Shots &&
                target.Headshots <= target.Kills && target.Captures + target.Kills <= GameSimulation.TotalEnemies &&
                target.Photos >= target.Captures && target.Score <= 10000000 && target.Elapsed <= 360000f, "All counter boundaries.");
            bounded.Kills = bounded.Captures = bounded.Headshots = bounded.Score = bounded.Shots = bounded.Hits = bounded.Photos = int.MinValue;
            Require(target.RestoreCheckpoint(bounded) && target.Score == 0 && target.Kills == 0 && target.Shots == 0 &&
                target.Hits == 0 && target.Headshots == 0 && target.Photos == 0 && target.Captures == 0, "Negative counters clamp.");
            valid.Seed = int.MinValue; Require(target.RestoreCheckpoint(valid), "Every signed seed is valid.");
            var copy = target.CreateCheckpoint(); copy.StageIndex = 99;
            Require(target.StageIndex != 99 && target.CreateCheckpoint().StageIndex != 99, "DTO alias cannot mutate simulation.");
            var oldSave = new CampaignCheckpoint
            {
                Version = 2, Seed = 1937, StageIndex = 7, UnlockedStage = 8, CompletedStages = 255,
                Score = 15000, Shots = 300, Hits = 220, Kills = 210, Headshots = 150, Elapsed = 900f
            };
            Require(target.RestoreCheckpoint(oldSave) && target.RouteIndex == 0 && target.RouteTime == 0f &&
                target.Score == 15000 && target.Kills == 210 && target.IsWeaponAvailable(EquipmentType.MachineGun) &&
                !target.IsWeaponAvailable(EquipmentType.Rocket) && !target.IsWeaponAvailable(EquipmentType.HeavyGun),
                "Version-2 save retains committed stats, starts new route zero, never pregrants rescue rocket or mount.");
        }

        private static void CheckGameplayDepthAndStrategies()
        {
            // 1. Stage 1 four-beat arc: intro -> pressure (officer+barrel+supply) -> variation (elevated+drop+civilian) -> climax (truck+officer+blade).
            var arc = Mission(0);
            var beat0 = arc.Enemies.FindAll(e => e.Wave == 0);
            var beat1 = arc.Enemies.FindAll(e => e.Wave == 1);
            var beat2 = arc.Enemies.FindAll(e => e.Wave == 2);
            var beat3 = arc.Enemies.FindAll(e => e.Wave == 3);
            Require(!beat0.Exists(e => e.Role == EnemyRole.Officer || e.Role == EnemyRole.Grenadier),
                "Stage 1 beat 0 stays a clean rifleman/ronin tutorial.");
            Require(beat1.Exists(e => e.Role == EnemyRole.Officer) && beat1.Exists(e => e.Role == EnemyRole.Grenadier),
                "Stage 1 beat 1 introduces officer + grenadier pressure alongside barrel/supply.");
            Require(beat2.Exists(e => e.Role == EnemyRole.Officer) && beat2.Exists(e => e.Entry == EnemyEntry.Drop) &&
                beat2.Exists(e => e.Role == EnemyRole.Grenadier && e.Pos.y > 3f),
                "Stage 1 beat 2 combines elevated grenadier, drop entry, officer and civilian escort.");
            Require(beat3.Exists(e => e.Role == EnemyRole.Officer) && beat3.Exists(e => e.Encounter == EnemyEncounter.BladeOfficer),
                "Stage 1 beat 3 pairs officer pressure with BladeOfficer climax.");

            // 2. Officer command aura accelerates nearby squadmates and drops immediately when suppressed.
            var auraSim = Tactical(EnemyRole.Rifleman);
            var rifle = auraSim.Enemies[0];
            rifle.Intent = EnemyIntent.Cover;
            rifle.FireIn = 4f;
            var officer = new EnemyState
            {
                Id = "14-officer", Active = true, Role = EnemyRole.Officer, Wave = 0, Hp = 6, MaxHp = 6,
                Pos = rifle.Pos + Vector3.right * 4f, CoverPosition = rifle.Pos + Vector3.right * 4f,
                Destination = rifle.Pos + Vector3.right * 4f, Pace = 1.8f, Interval = 3f, Intent = EnemyIntent.Cover, FireIn = 4f
            };
            auraSim.Enemies.Add(officer);
            Advance(auraSim, 1f);
            Require(auraSim.OfficerRallying && rifle.FireIn < 2.85f,
                "Unsuppressed officer must rally nearby rifleman and speed up fire cooldown.");
            auraSim.NotifyNearMiss(officer.Pos + Vector3.up, 1f);
            auraSim.NotifyNearMiss(officer.Pos + Vector3.up, 1f);
            float beforeSuppressed = rifle.FireIn;
            auraSim.Step(.05f);
            Require(!auraSim.OfficerRallying && Mathf.Abs((beforeSuppressed - rifle.FireIn) - .05f) < .002f,
                "Suppressing the officer must immediately cancel the command aura.");

            // 3. Priority-threat tactical interrupt triggers +50 bonus and 6m shockwave suppression.
            var intSim = Mission(0);
            var g = intSim.Enemies[0]; var near = intSim.Enemies[1]; var far = intSim.Enemies[2];
            g.Active = near.Active = far.Active = true;
            g.Role = EnemyRole.Grenadier; g.Hp = 2; g.Warning = .6f;
            near.Role = EnemyRole.Rifleman; near.Pos = g.Pos + Vector3.right * 4f; near.Suppression = 0f;
            far.Role = EnemyRole.Rifleman; far.Pos = g.Pos + Vector3.forward * -10f; far.Suppression = 0f;
            Require(intSim.TryShoot(g.Id, true, out bool hit, out bool killed, out _) && hit && killed,
                "Interrupt shot must kill warning grenadier.");
            Require(intSim.TacticalInterrupts == 1 && intSim.Score == 200 &&
                near.Suppression >= .40f && far.Suppression == 0f,
                "Tactical interrupt must grant +50 score and suppress only nearby squadmates within 6m.");

            // 4. Precision headshot magazine refund (+1 capped at capacity) vs body kill.
            var refSim = Mission(0);
            var t0 = refSim.Enemies[0]; var t1 = refSim.Enemies[1];
            t0.Active = t1.Active = true; t0.Hp = 2; t1.Hp = 2;
            Require(refSim.Ammo == 10 && refSim.TryShoot(t0.Id, true, out _, out killed, out _) && killed &&
                refSim.Ammo == 10 && refSim.PrecisionRefunds == 1,
                "Pistol headshot kill must refund 1 round to active magazine.");
            Until(refSim, () => refSim.Cooldown == 0f);
            Require(refSim.TryShoot(t1.Id, false, out _, out killed, out _) && killed &&
                refSim.Ammo == 9 && refSim.PrecisionRefunds == 1,
                "Body kill must not refund magazine ammunition.");

            // 5. Explosive multi-kill momentum (+5 HP + shockwave suppression).
            var blastSim = Mission(0);
            var b0 = blastSim.Enemies[0]; var b1 = blastSim.Enemies[1]; var b2 = blastSim.Enemies[2];
            b0.Active = b1.Active = b2.Active = true;
            b0.Hp = b1.Hp = 2; b2.Hp = 10; b2.Suppression = 0f;
            b0.Pos = new Vector3(0f, 0f, blastSim.RouteZ - 14f);
            b1.Pos = new Vector3(1.2f, 0f, blastSim.RouteZ - 14f);
            b2.Pos = new Vector3(0f, 0f, blastSim.RouteZ - 19f);
            blastSim.Health = 70;
            Require(blastSim.ApplyExplosion(b0.Pos + Vector3.up, 3.8f, 12, new[] { b0.Id, b1.Id, b2.Id }),
                "Multi-kill blast must register hit.");
            Require(blastSim.MultiKillBlasts == 1 && blastSim.LastBlastKills == 2 && blastSim.Health == 75 &&
                b2.Suppression >= .40f,
                "Multi-kill blast must heal +5 HP and suppress survivors within blast+3.5m.");

            // 6. Anti-farming: miss, dead target, non-lethal headshot, non-priority Rifleman warning, civilian hit, idle wait, single-kill blast.
            var antiSim = Mission(0);
            int ammo0 = antiSim.Ammo, score0 = antiSim.Score, ref0 = antiSim.PrecisionRefunds, int0 = antiSim.TacticalInterrupts;
            bool missFired = antiSim.TryShoot(null, false, out bool missHit, out bool missKilled, out _);
            Debug.Log($"[Round21 AntiFarm] Miss: fired={missFired} hit={missHit} killed={missKilled} ammo={ammo0}->{antiSim.Ammo} ref={ref0}->{antiSim.PrecisionRefunds} int={int0}->{antiSim.TacticalInterrupts} score={score0}->{antiSim.Score}");
            Require(missFired && !missHit && !missKilled && antiSim.Ammo == ammo0 - 1 &&
                antiSim.PrecisionRefunds == ref0 && antiSim.TacticalInterrupts == int0 && antiSim.Score == score0,
                "Missed shot must consume ammo without granting precision refund, tactical interrupt, or score.");
            var deadT = antiSim.Enemies[0]; deadT.Active = true; deadT.Role = EnemyRole.Rifleman; deadT.Hp = 2;
            Until(antiSim, () => antiSim.Cooldown == 0f);
            Require(antiSim.TryShoot(deadT.Id, false, out _, out bool deadKilled, out _) && deadKilled,
                "Setup shot must kill target before dead-target re-shot check.");
            int ammoAfterKill = antiSim.Ammo, scoreAfterKill = antiSim.Score, refundsAfterKill = antiSim.PrecisionRefunds, intAfterKill = antiSim.TacticalInterrupts;
            Until(antiSim, () => antiSim.Cooldown == 0f);
            bool deadFired = antiSim.TryShoot(deadT.Id, true, out bool reHit, out bool reKilled, out _);
            Debug.Log($"[Round21 AntiFarm] DeadTarget: fired={deadFired} hit={reHit} killed={reKilled} ammo={ammoAfterKill}->{antiSim.Ammo} ref={refundsAfterKill}->{antiSim.PrecisionRefunds} int={intAfterKill}->{antiSim.TacticalInterrupts} score={scoreAfterKill}->{antiSim.Score}");
            Require(deadFired && !reHit && !reKilled && antiSim.Ammo == ammoAfterKill - 1 &&
                antiSim.PrecisionRefunds == refundsAfterKill && antiSim.TacticalInterrupts == intAfterKill && antiSim.Score == scoreAfterKill,
                "Re-shooting an already dead enemy must never farm refunds, interrupts, or score.");
            var toughOff = antiSim.Enemies[1]; toughOff.Active = true; toughOff.Role = EnemyRole.Officer; toughOff.Hp = 6; toughOff.MaxHp = 6; toughOff.Warning = 0f;
            Until(antiSim, () => antiSim.Cooldown == 0f);
            Require(antiSim.TryShoot(toughOff.Id, true, out bool nlHit, out bool nlKilled, out _) && nlHit && !nlKilled &&
                antiSim.PrecisionRefunds == refundsAfterKill,
                "Non-lethal headshot must not grant precision magazine refund.");
            var nonPrio = antiSim.Enemies[2]; nonPrio.Active = true; nonPrio.Role = EnemyRole.Rifleman; nonPrio.Hp = 2; nonPrio.Warning = .65f;
            Until(antiSim, () => antiSim.Cooldown == 0f);
            Require(antiSim.TryShoot(nonPrio.Id, false, out _, out bool npKilled, out _) && npKilled &&
                antiSim.TacticalInterrupts == intAfterKill,
                "Non-priority Rifleman warning kill must not trigger priority tactical interrupt.");
            var civSim = Mission(0);
            ReachRoute(civSim, 2); // Stage 0 Beat 2 has RouteFeature.Civilian
            int civRef = civSim.PrecisionRefunds, civInt = civSim.TacticalInterrupts, civMulti = civSim.MultiKillBlasts, civHp = civSim.Health;
            civSim.DamageCivilian(10);
            Require(civSim.PrecisionRefunds == civRef && civSim.TacticalInterrupts == civInt &&
                civSim.MultiKillBlasts == civMulti && civSim.Health <= civHp,
                "Hitting a civilian must never grant tactical rewards or HP.");
            Advance(civSim, 1.5f);
            Require(civSim.PrecisionRefunds == civRef && civSim.TacticalInterrupts == civInt &&
                civSim.MultiKillBlasts == civMulti && civSim.Health <= civHp,
                "Idle waiting must never grant unearned tactical rewards or HP.");
            var singleBlastSim = Mission(0);
            var sb0 = singleBlastSim.Enemies[0]; sb0.Active = true; sb0.Hp = 2;
            sb0.Pos = new Vector3(0f, 0f, singleBlastSim.RouteZ - 14f);
            singleBlastSim.Health = 70;
            Require(singleBlastSim.ApplyExplosion(sb0.Pos + Vector3.up, 6f, 18, new[] { sb0.Id }) &&
                singleBlastSim.LastBlastKills == 1 && singleBlastSim.MultiKillBlasts == 0 && singleBlastSim.Health == 70,
                "Single-kill explosion must not count as multi-kill blast or heal HP.");

            // 7. Pause, RetryCurrentBeat, and CreateCheckpoint/RestoreCheckpoint consistency for Round 21 counters.
            var stateSim = Mission(0);
            ReachRoute(stateSim, 1);
            stateSim.Equip(EquipmentType.Pistol);
            if (stateSim.Ammo == 0) stateSim.RequestReload();
            Until(stateSim, () => stateSim.Cooldown == 0f && stateSim.ReloadLeft == 0f);
            int baseInt = stateSim.TacticalInterrupts, baseRef = stateSim.PrecisionRefunds, baseMulti = stateSim.MultiKillBlasts;
            var s0 = stateSim.Enemies.Find(e => e.Wave == 1 && e.Squad == 0 && e.Active) ?? stateSim.Enemies.Find(e => e.Wave == 1);
            var s1 = stateSim.Enemies.Find(e => e.Wave == 1 && e != s0);
            var s2 = stateSim.Enemies.Find(e => e.Wave == 1 && e != s0 && e != s1);
            s0.Active = s1.Active = s2.Active = true;
            s0.Role = EnemyRole.Grenadier; s0.Hp = 2; s0.Warning = .6f;
            Require(stateSim.TryShoot(s0.Id, true, out _, out bool s0Killed, out _) && s0Killed,
                "Setup shot must earn interrupt + headshot refund.");
            s1.Hp = 2; s2.Hp = 2;
            s1.Pos = new Vector3(-1.9f, 0f, stateSim.RouteZ - 13.6f);
            s2.Pos = new Vector3(-1.2f, 0f, stateSim.RouteZ - 13.6f);
            Require(stateSim.ApplyExplosion(new Vector3(-1.9f, .49f, stateSim.RouteZ - 13.6f), 6f, 18, new[] { s1.Id, s2.Id }),
                "Setup blast must earn multi-kill blast.");
            Debug.Log($"[Round21 State] Beat1 before pause: int={baseInt}->{stateSim.TacticalInterrupts} ref={baseRef}->{stateSim.PrecisionRefunds} multi={baseMulti}->{stateSim.MultiKillBlasts} lastBlast={stateSim.LastBlastKills}");
            Require(stateSim.TacticalInterrupts == baseInt + 1 && stateSim.PrecisionRefunds == baseRef + 1 &&
                stateSim.MultiKillBlasts == baseMulti + 1 && stateSim.LastBlastKills >= 2,
                "Round 21 counters must increment before pause/retry/checkpoint verification.");
            float elapsedBeforePause = stateSim.Elapsed;
            stateSim.TogglePause();
            Require(stateSim.Phase == GamePhase.Paused, "TogglePause must enter Paused phase.");
            stateSim.Step(.5f);
            Require(Mathf.Approximately(stateSim.Elapsed, elapsedBeforePause) &&
                stateSim.TacticalInterrupts == baseInt + 1 && stateSim.PrecisionRefunds == baseRef + 1 &&
                stateSim.MultiKillBlasts == baseMulti + 1,
                "Stepping while paused must freeze elapsed time and Round 21 counters.");
            stateSim.TogglePause();
            Require(stateSim.Phase == GamePhase.Playing &&
                stateSim.TacticalInterrupts == baseInt + 1 && stateSim.PrecisionRefunds == baseRef + 1 &&
                stateSim.MultiKillBlasts == baseMulti + 1,
                "Resuming from pause must preserve Round 21 counters.");
            stateSim.RetryCurrentBeat();
            Require(stateSim.RouteIndex == 1 && stateSim.TacticalInterrupts == baseInt &&
                stateSim.PrecisionRefunds == baseRef && stateSim.MultiKillBlasts == baseMulti &&
                stateSim.LastBlastKills == 0 && !stateSim.OfficerRallying,
                "RetryCurrentBeat must restore Round 21 counters to beat entry snapshot and clear transient blast/rally flags.");
            var cp = stateSim.CreateCheckpoint();
            var restored = new GameSimulation(1937);
            Require(restored.RestoreCheckpoint(cp) && restored.TacticalInterrupts == 0 && restored.PrecisionRefunds == 0 &&
                restored.MultiKillBlasts == 0 && restored.LastBlastKills == 0 && !restored.OfficerRallying,
                "RestoreCheckpoint must initialize clean mission-start Round 21 counters and flags.");

            // 8. Late-stage OfficerSignal fairness on Stage 9 and Stage 13 Beat 0 (suppressed officer blocks early squad release; unsuppressed releases when remaining < MaxConcurrentEnemies).
            foreach (int lateStage in new[] { 9, 13 })
            {
                var lateSim = Mission(lateStage);
                Require(lateSim.SquadCount >= 2 && lateSim.SquadIndex == 0,
                    $"Stage {lateStage} Beat 0 must start with multi-squad reinforcement flow.");
                var sq0 = lateSim.Enemies.FindAll(e => e.Wave == 0 && e.Squad == 0);
                Require(sq0.Count >= 4, $"Stage {lateStage} Beat 0 Squad 0 must have at least 4 enemies.");
                for (int i = 0; i < sq0.Count; i++) sq0[i].Active = true;
                var lateOff = sq0.Find(e => e.Role == EnemyRole.Officer) ?? sq0[0];
                lateOff.Role = EnemyRole.Officer;
                lateOff.Hp = lateOff.MaxHp = 6;
                int kept = 1;
                for (int i = 0; i < sq0.Count; i++)
                {
                    if (sq0[i] == lateOff) continue;
                    if (kept < 4)
                    {
                        if (sq0[i].Role == EnemyRole.Officer) sq0[i].Role = EnemyRole.Rifleman;
                        kept++;
                    }
                    else { sq0[i].Dead = true; sq0[i].Active = false; sq0[i].Hp = 0; sq0[i].Moving = false; sq0[i].Warning = 0f; }
                }
                lateOff.Age = 3.5f;
                lateOff.Suppression = .8f;
                lateSim.Step(.05f);
                Require(lateSim.SquadIndex == 0 && !lateSim.OfficerRallying,
                    $"Stage {lateStage} Beat 0 suppressed officer must block early OfficerSignal squad release at remaining=4.");
                lateOff.Suppression = 0f;
                lateOff.Age = 3.5f;
                lateSim.Step(.05f);
                Require(lateSim.SquadIndex == 1,
                    $"Stage {lateStage} Beat 0 unsuppressed officer at Age>=3s must release Squad 1 early when remaining<MaxConcurrentEnemies.");
            }

            // 9. Non-omniscient manual-style strategy comparison on Stage 0 Beat 1 (same seed 1937, real exposed sight, real misses, real barrel geometry & shot cost).
            var precision = RunBeat1Strategy(0);
            var suppressBlast = RunBeat1Strategy(1);
            var naiveBody = RunBeat1Strategy(2);
            Debug.Log($"[Round21 Strategy] Precision: cleared={precision.Cleared} shots={precision.Shots} refunds={precision.Refunds} interrupts={precision.Interrupts} multiKill={precision.MultiKillBlasts} attacks={precision.EnemyAttacks} dmg={precision.EnemyDamage} elapsed={precision.Elapsed:F2}s barrels={precision.BarrelsUsed} maxCluster={precision.MaxBarrelCluster} supply={precision.SupplyCollected} trace=[{precision.Trace}]");
            Debug.Log($"[Round21 Strategy] SuppressBlast: cleared={suppressBlast.Cleared} shots={suppressBlast.Shots} refunds={suppressBlast.Refunds} interrupts={suppressBlast.Interrupts} multiKill={suppressBlast.MultiKillBlasts} attacks={suppressBlast.EnemyAttacks} dmg={suppressBlast.EnemyDamage} elapsed={suppressBlast.Elapsed:F2}s barrels={suppressBlast.BarrelsUsed} maxCluster={suppressBlast.MaxBarrelCluster} supply={suppressBlast.SupplyCollected} trace=[{suppressBlast.Trace}]");
            Debug.Log($"[Round21 Strategy] NaiveBody: cleared={naiveBody.Cleared} shots={naiveBody.Shots} refunds={naiveBody.Refunds} interrupts={naiveBody.Interrupts} multiKill={naiveBody.MultiKillBlasts} attacks={naiveBody.EnemyAttacks} dmg={naiveBody.EnemyDamage} elapsed={naiveBody.Elapsed:F2}s barrels={naiveBody.BarrelsUsed} maxCluster={naiveBody.MaxBarrelCluster} supply={naiveBody.SupplyCollected} trace=[{naiveBody.Trace}]");
            Require(precision.Cleared && suppressBlast.Cleared && naiveBody.Cleared,
                "All three non-omniscient strategies must be able to clear Stage 0 Beat 1.");
            Require(precision.Refunds > suppressBlast.Refunds && precision.Shots < suppressBlast.Shots,
                "Precision hunter strategy must earn more headshot refunds and spend fewer shots than supply-suppression.");
            Require(suppressBlast.MultiKillBlasts >= 1 && suppressBlast.BarrelsUsed >= 1 && suppressBlast.SupplyCollected && suppressBlast.Shots > precision.Shots,
                "Supply-suppression + barrel strategy must leverage real barrel multi-kill blast and higher fire volume.");
            Require(naiveBody.EnemyAttacks >= 1 && precision.EnemyAttacks < naiveBody.EnemyAttacks && suppressBlast.EnemyAttacks < naiveBody.EnemyAttacks,
                "Both intentional tactical strategies must take strictly fewer enemy attacks than naive body-spam.");
        }

        private struct StrategyOutcome
        {
            public bool Cleared, SupplyCollected;
            public int Shots, Refunds, Interrupts, MultiKillBlasts, EnemyAttacks, EnemyDamage, BarrelsUsed, MaxBarrelCluster;
            public float Elapsed;
            public string Trace;
        }

        // Realistic non-omniscient VR player models: exposed line-of-sight only (!Crouched && HasLineOfSight), 0.55s acquisition delay, real missed shots, real reloads, real barrel geometry/HP/shot cost.
        private static StrategyOutcome RunBeat1Strategy(int mode)
        {
            var sim = Mission(0);
            ReachRoute(sim, 1);
            sim.Equip(EquipmentType.Pistol);
            if (sim.Ammo == 0) sim.RequestReload();
            Until(sim, () => sim.Cooldown == 0f && sim.ReloadLeft == 0f);
            int shotsBefore = sim.Shots, refundsBefore = sim.PrecisionRefunds;
            int interruptsBefore = sim.TacticalInterrupts, multiBefore = sim.MultiKillBlasts;
            float elapsedBefore = sim.Elapsed;
            int enemyAttacks = 0, enemyDamage = 0, fireCount = 0, hitCount = 0, barrelsUsed = 0, maxBarrelCluster = 0;
            bool collectedSupply = false;
            // Exact Stage 0 Beat 1 oil barrel centers and HP from ShanghaiRouteEncounter.cs (RouteFeature.Barrel: 2 barrels, 2 HP each, blast radius 6m / damage 18).
            var barrelCenters = new[]
            {
                new Vector3(-1.9f, .49f, sim.RouteZ - 13.6f),
                new Vector3(2.1f, .49f, sim.RouteZ - 20.7f)
            };
            var barrelHp = new[] { 2, 2 };
            var trace = new List<string>();
            float nextActionAt = 0f;
            for (int frame = 0; frame < 6000 && sim.RouteIndex == 1 && sim.Phase == GamePhase.Playing; frame++)
            {
                if (mode == 1 && !collectedSupply && !sim.SupplyCollected && sim.RouteTime >= 1.2f)
                {
                    if (sim.CollectSupply())
                    {
                        collectedSupply = true;
                        sim.Equip(EquipmentType.Gun);
                        if (trace.Count < 12) trace.Add($"t={sim.RouteTime:F1}s:supply+SMG");
                    }
                }
                var presentVisible = sim.Enemies.FindAll(e => e.Wave == 1 && e.IsPresent && e.Age >= .55f);
                for (int b = 0; b < barrelCenters.Length; b++)
                {
                    if (barrelHp[b] <= 0) continue;
                    int nearB = 0;
                    for (int i = 0; i < presentVisible.Count; i++)
                        if (Vector3.Distance(barrelCenters[b], presentVisible[i].Pos + Vector3.up * .9f) <= 6f) nearB++;
                    if (nearB > maxBarrelCluster) maxBarrelCluster = nearB;
                }
                if (sim.Elapsed >= nextActionAt && sim.Cooldown <= 0f && sim.ReloadLeft <= 0f)
                {
                    bool acted = false;
                    if (mode == 1 && presentVisible.Count >= 2)
                    {
                        // Check the 2 real intact barrels using only visible enemy positions within real 6m barrel blast radius.
                        int bestBarrel = -1, bestCount = 0;
                        for (int b = 0; b < barrelCenters.Length; b++)
                        {
                            if (barrelHp[b] <= 0) continue;
                            int inRange = 0;
                            for (int i = 0; i < presentVisible.Count; i++)
                            {
                                if (Vector3.Distance(barrelCenters[b], presentVisible[i].Pos + Vector3.up * .9f) <= 6f) inRange++;
                            }
                            if (inRange >= 2 && inRange > bestCount) { bestBarrel = b; bestCount = inRange; }
                        }
                        if (bestBarrel >= 0)
                        {
                            if (sim.Ammo == 0) sim.RequestReload();
                            else
                            {
                                // Real shot cost against barrel prop collider (TryShoot(null, false, ...)).
                                sim.TryShoot(null, false, out _, out _, out _);
                                barrelHp[bestBarrel]--;
                                if (barrelHp[bestBarrel] <= 0)
                                {
                                    barrelsUsed++;
                                    var blastIds = new List<string>();
                                    for (int i = 0; i < sim.Enemies.Count; i++)
                                    {
                                        var e = sim.Enemies[i];
                                        if (e.Active && Vector3.Distance(barrelCenters[bestBarrel], e.Pos + Vector3.up * .9f) <= 6f)
                                            blastIds.Add(e.Id);
                                    }
                                    sim.ApplyExplosion(barrelCenters[bestBarrel], 6f, 18, blastIds.ToArray());
                                    if (trace.Count < 12) trace.Add($"t={sim.RouteTime:F1}s:barrel{bestBarrel}(vis={bestCount},kills={sim.LastBlastKills})");
                                }
                                nextActionAt = sim.Elapsed + .18f;
                                acted = true;
                            }
                        }
                    }
                    // Shooting direct gunfire requires an unoccluded, exposed target (!Crouched && HasLineOfSight).
                    var exposed = presentVisible.FindAll(e => e.HasLineOfSight && !e.Crouched);
                    if (!acted && exposed.Count > 0 && sim.Elapsed >= nextActionAt)
                    {
                        EnemyState pick = exposed[0];
                        if (mode == 0)
                        {
                            pick = exposed.Find(e => e.Warning >= .45f && (e.Role == EnemyRole.Grenadier || e.Role == EnemyRole.Ronin || e.Role == EnemyRole.Officer)) ??
                                exposed.Find(e => e.Role == EnemyRole.Officer) ??
                                exposed.Find(e => e.Role == EnemyRole.Ronin) ??
                                exposed.Find(e => e.Role == EnemyRole.Grenadier) ?? exposed[0];
                        }
                        else if (mode == 1)
                        {
                            // When an intact barrel already has 1 visible enemy inside its 6m blast zone, prefer suppressing outside threats first instead of killing the lone enemy by the barrel.
                            var outside = exposed.FindAll(e =>
                            {
                                for (int b = 0; b < barrelCenters.Length; b++)
                                    if (barrelHp[b] > 0 && Vector3.Distance(barrelCenters[b], e.Pos + Vector3.up * .9f) <= 6f) return false;
                                return true;
                            });
                            var pool = outside.Count > 0 ? outside : exposed;
                            pick = pool.Find(e => e.Role == EnemyRole.Officer && e.Suppression < .45f) ??
                                pool.Find(e => e.Warning >= .45f) ?? pool[0];
                        }
                        if (sim.Ammo == 0) sim.RequestReload();
                        else
                        {
                            fireCount++;
                            // Realistic per-strategy direct-hit accuracy; misses still consume real ammo/cooldown via TryShoot(null, false, ...).
                            bool onTarget = mode == 0 ? (fireCount % 4 != 0) : mode == 1 ? (fireCount % 2 != 0) : (fireCount % 9 < 5);
                            if (onTarget)
                            {
                                hitCount++;
                                bool headshot = mode == 0 ? (hitCount % 5 != 0) : mode == 1 ? (hitCount % 4 == 0) : false;
                                sim.TryShoot(pick.Id, headshot, out _, out bool killed, out _);
                                if (mode == 1) sim.NotifyNearMiss(pick.Pos + Vector3.up, 2.2f);
                                if (killed && trace.Count < 12) trace.Add($"t={sim.RouteTime:F1}s:{pick.Role}{(headshot ? "(HS)" : "")}");
                            }
                            else
                            {
                                sim.TryShoot(null, false, out _, out _, out _);
                                if (mode == 1) sim.NotifyNearMiss(pick.Pos + Vector3.up, 2.2f);
                            }
                            nextActionAt = sim.Elapsed + (mode == 0 ? .78f : mode == 1 ? .26f : .85f);
                        }
                    }
                }
                var events = sim.Step(.05f);
                for (int i = 0; i < events.Count; i++)
                {
                    string k = events[i].Kind;
                    if (k == "enemy-fire" || k == "enemy-grenade" || k == "enemy-melee" || k == "enemy-rocket")
                    {
                        enemyAttacks++;
                        enemyDamage += events[i].Damage;
                    }
                }
            }
            return new StrategyOutcome
            {
                Cleared = sim.RouteIndex > 1,
                SupplyCollected = collectedSupply,
                Shots = sim.Shots - shotsBefore,
                Refunds = sim.PrecisionRefunds - refundsBefore,
                Interrupts = sim.TacticalInterrupts - interruptsBefore,
                MultiKillBlasts = sim.MultiKillBlasts - multiBefore,
                EnemyAttacks = enemyAttacks,
                EnemyDamage = enemyDamage,
                BarrelsUsed = barrelsUsed,
                MaxBarrelCluster = maxBarrelCluster,
                Elapsed = sim.Elapsed - elapsedBefore,
                Trace = string.Join(";", trace)
            };
        }

        private static GameSimulation Mission(int stage)
        {
            var sim = new GameSimulation(1937) { UnlockedStage = 15 };
            sim.StartMission(stage); return sim;
        }
        private static GameSimulation Tactical(EnemyRole role, int route = 0)
        {
            var sim = Mission(14);
            ReachRoute(sim, route);
            var cover = GameSimulation.GetCoverPositions(14, route)[0];
            var e = new EnemyState
            {
                Id = "14-tactic", Active = true, Role = role, Wave = route, Hp = 40, MaxHp = 40, Dir = 1, CoverIndex = 0,
                Pos = cover, CoverPosition = cover, Destination = cover, Pace = 2f, Interval = 3f,
                Intent = role == EnemyRole.Sniper ? EnemyIntent.Aim : EnemyIntent.Cover
            };
            if (e.IsVehicle) { e.Pos += Vector3.forward * -6f; e.Intent = EnemyIntent.Advance; }
            sim.Enemies = new List<EnemyState> { e, new EnemyState { Id = "future", Wave = 100, SpawnAt = 1000f, Hp = 1 } };
            return sim;
        }
        private static void Blocked(GameSimulation sim)
        {
            Require(!sim.TryShoot("0-0", true, out bool hit, out bool killed, out bool reload) && !hit && !killed && !reload, "Nonplaying shot.");
            Require(!sim.TryTakePhoto("0-0", out bool captured) && !captured, "Nonplaying photo.");
            Require(!sim.ToggleEquipment() && !sim.NextEquipment(1) && !sim.RequestReload() && !sim.ApplyPlayerDamage(8), "Nonplaying actions.");
            Require(!sim.CollectSupply() && !sim.TryThrowGrenadeIndependent(), "Nonplaying pickup/throw.");
            sim.DamageCivilian(100); sim.HitCivilian(100); sim.DamageObjective(100);
            sim.NotifyNearMiss(Vector3.zero, 10000f); sim.ApplyExplosion(Vector3.zero, 10000f, 100, new[] { "0-0" });
            sim.SetEnemyLineOfSight(sim.Enemies[0].Id, false);
        }
        private static void Frozen(GameSimulation sim, string context)
        {
            var before = Snapshot(sim); Blocked(sim);
            for (int i = 0; i < 30; i++) Require(sim.Step(.05f).Count == 0, context + " events");
            Same(before, Snapshot(sim), context);
        }
        private static int Until(GameSimulation sim, Func<bool> condition, string kind = null)
        {
            int events = 0, frames = 0;
            while (!condition() && frames++ < 600) events += Count(sim.Step(.05f), kind);
            Require(condition(), "Bounded wait exceeded 30 simulated seconds.");
            return events;
        }
        private static int Advance(GameSimulation sim, float seconds, string kind = null)
        {
            int count = 0;
            for (int frame = 0; frame < (int)Math.Ceiling(seconds / .05f); frame++) count += Count(sim.Step(.05f), kind);
            return count;
        }
        private static int Count(List<SimEvent> events, string kind) => events.FindAll(e => e.Kind == kind).Count;
        private static List<object> Snapshot(object value)
        {
            var values = new List<object>(); AppendSnapshot(value, values); return values;
        }
        private static void AppendSnapshot(object value, List<object> values)
        {
            if (value == null) { values.Add(null); return; }
            var type = value.GetType();
            if (type.IsValueType || value is string) { values.Add(value); return; }
            if (value is IEnumerable enumerable)
            {
                int count = 0;
                foreach (var element in enumerable) { count++; AppendSnapshot(element, values); }
                values.Add(count); return;
            }
            // Deep-copy arrays/DTOs as values, so pause tests detect mutations instead of comparing aliases.
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                AppendSnapshot(field.GetValue(value), values);
        }
        private static void Same(List<object> a, List<object> b, string context)
        {
            Require(a.Count == b.Count, context + ": field count");
            for (int i = 0; i < a.Count; i++) Require(Equals(a[i], b[i]), context + ": field " + i);
        }
        private static void Require(bool condition, string message)
        {
            _assertionCount++;
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
