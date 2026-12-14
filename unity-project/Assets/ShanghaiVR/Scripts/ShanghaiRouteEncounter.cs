using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShanghaiVR
{
    // Bounded station pool. Simulation owns progression, this owns physical interactive objects.
    public sealed class ShanghaiRouteEncounter : MonoBehaviour
    {
        public int StageIndex { get; private set; } = -1;
        public int RouteIndex { get; private set; } = -1;
        public bool Transitioning => _blinkLeft > 0f;
        public IReadOnlyList<RouteProp> Props => _props;
        public float RideDistance { get; private set; }
        public bool CanInteract => _player != null && _player.Sim != null && !_player.SafetyPaused &&
            _player.Sim.Phase == GamePhase.Playing && !Transitioning &&
            _player.Sim.StageIndex == StageIndex && _player.Sim.RouteIndex == RouteIndex;

        private VRPlayerController _player;
        private readonly List<RouteProp> _props = new List<RouteProp>(9);
        private readonly List<Material> _ownedMaterials = new List<Material>(10);
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>(48);
        private readonly List<Transform> _rideMarkers = new List<Transform>(12);
        private Material _metal, _paint, _wood, _rubber, _cream, _skin, _cloth, _red, _glass;
        private RouteProp _barrelA, _barrelB, _supply, _civilian, _truck, _motorbike, _boat, _car;
        private Transform _supplyLid, _pickup, _pickupSmg, _pickupRifle, _pickupRocket, _pickupLmg;
        private Transform _leftLeg, _rightLeg, _leftArm, _rightArm, _tailgate, _rideRoot, _blink;
        private Material _blinkMaterial;
        private float _blinkLeft, _lastEscort;
        private bool _riding;
        private const float BlinkDuration = .18f;

        public void Initialize(VRPlayerController player, ShanghaiCampaignWorld world)
        {
            _player = player;
            _metal = Surface("Route worn steel", new Color(.15f, .18f, .18f), .65f);
            _paint = Surface("Route vehicle enamel", new Color(.24f, .28f, .19f), .35f);
            _wood = Surface("Route timber", new Color(.30f, .17f, .085f), 0f);
            _rubber = Surface("Route rubber", new Color(.035f, .039f, .038f), 0f);
            _cream = Surface("Route linen", new Color(.81f, .76f, .59f), 0f);
            _skin = Surface("Route skin", new Color(.63f, .43f, .30f), 0f);
            _cloth = Surface("Route civilian blue cloth", new Color(.16f, .23f, .29f), 0f);
            _red = Surface("Route red enamel", new Color(.53f, .09f, .045f), .2f);
            _glass = Surface("Route window glass", new Color(.26f, .37f, .40f), .55f);
            _barrelA = BuildBarrel("Explosive oil drum A");
            _barrelB = BuildBarrel("Explosive oil drum B");
            _supply = BuildSupply();
            _civilian = BuildCivilian();
            _truck = BuildTruck();
            _motorbike = BuildMotorbike();
            _boat = BuildBoat();
            _car = BuildCar(world);
            BuildRide();
            BuildBlink();
            foreach (var prop in _props)
            {
                CombineStaticParts(prop.Intact);
                if (prop.Remains != null) CombineStaticParts(prop.Remains);
                prop.gameObject.SetActive(false);
            }
            _rideRoot.gameObject.SetActive(false);
        }

        public void Enter(GameSimulation sim, bool blink)
        {
            // SetActive is synchronous: no stale ray blockers during a same-frame station warp.
            foreach (var prop in _props) prop.gameObject.SetActive(false);
            StageIndex = sim.StageIndex;
            RouteIndex = sim.RouteIndex;
            transform.position = new Vector3(0f, 0f, sim.RouteZ);
            _lastEscort = sim.EscortProgress;
            RideDistance = 0f;
            var features = CampaignRoute.Get(StageIndex, RouteIndex).Features;
            _riding = (features & RouteFeature.CarRide) != 0;
            if ((features & RouteFeature.Barrel) != 0)
            {
                _barrelA.ResetProp(new Vector3(-1.9f, 0f, -13.6f), RouteFeature.Barrel);
                _barrelB.ResetProp(new Vector3(2.1f, 0f, -20.7f), RouteFeature.Barrel);
            }
            if ((features & (RouteFeature.Supply | RouteFeature.Mount)) != 0)
            {
                _supply.ResetProp(new Vector3(2.3f, 0f, -1.4f),
                    (features & RouteFeature.Mount) != 0 ? RouteFeature.Supply | RouteFeature.Mount : RouteFeature.Supply);
                _supplyLid.localRotation = Quaternion.identity;
                _pickup.gameObject.SetActive(false);
                _pickupSmg.gameObject.SetActive(sim.SupplyWeapon == EquipmentType.Gun);
                _pickupRifle.gameObject.SetActive(sim.SupplyWeapon == EquipmentType.Rifle);
                _pickupRocket.gameObject.SetActive(sim.SupplyWeapon == EquipmentType.Rocket);
                _pickupLmg.gameObject.SetActive(sim.SupplyWeapon == EquipmentType.MachineGun);
            }
            if ((features & (RouteFeature.Civilian | RouteFeature.Hostage)) != 0)
            {
                bool hostage = (features & RouteFeature.Hostage) != 0;
                _civilian.ResetProp(new Vector3(hostage ? .9f : -4.2f, 0f, hostage ? -9f : -7f),
                    hostage ? RouteFeature.Hostage : RouteFeature.Civilian);
                _civilian.Start = _civilian.transform.localPosition;
                _civilian.Exit = new Vector3(6.2f, 0f, -3.8f);
                PoseCivilian(0f, hostage);
            }
            if ((features & RouteFeature.Truck) != 0)
                PrepareTransport(_truck, RouteFeature.Truck, new Vector3(0f, 0f, -32f),
                    ArrivalTime(sim, EnemyEntry.Truck, 3.4f));
            if ((features & RouteFeature.Motorbike) != 0)
            {
                Vector3 stop = new Vector3(3.3f, 0f, -12f);
                foreach (var enemy in sim.Enemies)
                    if (enemy.Wave == RouteIndex && enemy.Entry == EnemyEntry.Motorbike)
                    {
                        stop = enemy.Pos - transform.position;
                        stop.z -= 1.8f;
                        break;
                    }
                PrepareTransport(_motorbike, RouteFeature.Motorbike, stop,
                    ArrivalTime(sim, EnemyEntry.Motorbike, 2.25f));
            }
            if ((features & RouteFeature.Boat) != 0)
                PrepareTransport(_boat, RouteFeature.Boat, new Vector3(6.4f, 0f, -26f),
                    ArrivalTime(sim, EnemyEntry.Boat, 3.9f));
            if ((features & RouteFeature.CarBlast) != 0)
                _car.ResetProp(new Vector3(.8f, 0f, -15f), RouteFeature.CarBlast);
            _rideRoot.gameObject.SetActive(_riding);
            if (_riding) UpdateRide(0f);
            _blinkLeft = blink && sim.Phase == GamePhase.Playing ? BlinkDuration : 0f;
            PaintBlink();
        }

        private float ArrivalTime(GameSimulation sim, EnemyEntry entry, float fallback)
        {
            foreach (var enemy in sim.Enemies)
                if (enemy.Wave == RouteIndex && enemy.Entry == entry)
                    return Mathf.Max(.6f, enemy.SpawnAt - .2f);
            return fallback;
        }

        private void PrepareTransport(RouteProp prop, RouteFeature kind, Vector3 stop, float arrival)
        {
            prop.ResetProp(stop - Vector3.forward * 21f, kind);
            prop.Start = prop.transform.localPosition;
            prop.Stop = stop;
            prop.Exit = stop + new Vector3(kind == RouteFeature.Boat ? 15f : 0f, 0f, 30f);
            prop.ArriveAt = Mathf.Max(.6f, arrival);
            prop.LeaveAt = prop.ArriveAt + (kind == RouteFeature.Motorbike ? 3f : 9f);
            prop.Moving = true;
            if (prop == _truck) _tailgate.localRotation = Quaternion.identity;
        }

        // Called explicitly by the player. No autonomous Update can mutate a paused simulation.
        public void Tick(float dt)
        {
            var sim = _player.Sim;
            if (_player.SafetyPaused || sim.Phase != GamePhase.Playing)
            {
                _blinkLeft = 0f;
                PaintBlink();
                return;
            }
            dt = Mathf.Clamp(dt, 0f, .05f);
            _blinkLeft = Mathf.Max(0f, _blinkLeft - dt);
            PaintBlink();
            if (!CanInteract) return;
            TickTransport(_truck, sim.RouteTime);
            TickTransport(_motorbike, sim.RouteTime);
            TickTransport(_boat, sim.RouteTime);
            if (_civilian.gameObject.activeSelf && !_civilian.Consumed)
            {
                float progress = Mathf.Clamp01(sim.EscortProgress);
                _civilian.transform.localPosition = Vector3.Lerp(_civilian.Start, _civilian.Exit, progress);
                bool walking = progress > _lastEscort;
                PoseCivilian(walking ? Mathf.Sin(sim.RouteTime * 9f) * 24f : 0f,
                    _civilian.Kind == RouteFeature.Hostage && progress <= 0f);
                if (walking) _civilian.transform.rotation = Quaternion.LookRotation(_civilian.Exit - _civilian.Start);
                _lastEscort = progress;
                if (progress >= 1f) _civilian.gameObject.SetActive(false);
            }
            if (_supply.gameObject.activeSelf && !_supply.Consumed)
            {
                if (sim.SupplyCollected) _supply.Consume();
                else if (_supply.Opened && HandNearPickup()) Collect();
            }
            if (_riding) UpdateRide(sim.RouteTime);
        }

        public void AbortBlink()
        {
            _blinkLeft = 0f;
            PaintBlink();
        }

        private void TickTransport(RouteProp prop, float time)
        {
            if (!prop.gameObject.activeSelf || prop.Consumed || !prop.Moving) return;
            if (time < prop.ArriveAt)
                prop.transform.localPosition = Vector3.Lerp(prop.Start, prop.Stop,
                    Mathf.SmoothStep(0f, 1f, time / prop.ArriveAt));
            else if (time < prop.LeaveAt)
            {
                prop.transform.localPosition = prop.Stop;
                if (prop == _truck) _tailgate.localRotation = Quaternion.Euler(-95f, 0f, 0f);
            }
            else
            {
                float exit = (time - prop.LeaveAt) / 5f;
                prop.transform.localPosition = Vector3.Lerp(prop.Stop, prop.Exit, Mathf.Clamp01(exit));
                if (exit >= 1f) prop.gameObject.SetActive(false);
            }
        }

        private void UpdateRide(float time)
        {
            RideDistance = time * 5.5f;
            for (int i = 0; i < _rideMarkers.Count; i++)
            {
                var marker = _rideMarkers[i];
                float z = -42f + Mathf.Repeat(i / 2 * 9f + RideDistance, 54f);
                marker.localPosition = new Vector3((i % 2 == 0 ? -1f : 1f) * 5.4f, 0f, z);
            }
            // Passing barrels are finite targets. They never recycle or reward twice.
            MovePassingBarrel(_barrelA, time, -24f);
            MovePassingBarrel(_barrelB, time, -43f);
        }

        private static void MovePassingBarrel(RouteProp prop, float time, float start)
        {
            if (!prop.gameObject.activeSelf || prop.Consumed) return;
            var pos = prop.transform.localPosition;
            pos.z = start + time * 2.8f;
            prop.transform.localPosition = pos;
            if (pos.z > 8f) prop.gameObject.SetActive(false);
        }

        public bool Hit(RouteProp prop, int damage)
        {
            if (!CanInteract || prop == null || !prop.gameObject.activeInHierarchy ||
                !prop.transform.IsChildOf(transform) || prop.Consumed || damage <= 0) return false;
            if ((prop.Kind & (RouteFeature.Civilian | RouteFeature.Hostage)) != 0)
            {
                _player.Sim.HitCivilian(damage);
                if (_player.Sim.ObjectiveHealth <= 0) prop.Consume();
                return true;
            }
            if ((prop.Kind & RouteFeature.Supply) != 0)
            {
                if (!prop.Opened)
                {
                    prop.Opened = true;
                    _supplyLid.localRotation = Quaternion.Euler(-110f, 0f, 0f);
                    _pickup.gameObject.SetActive(true);
                }
                else Collect();
                return true;
            }
            prop.Health = Mathf.Max(0, prop.Health - damage);
            if (prop.Health > 0) return true;
            // Consume before the blast callback so chain reactions cannot re-enter this object.
            Vector3 center = prop.transform.position + Vector3.up * .85f;
            prop.Consume();
            _player.ExplodeRouteProp(center, prop.Kind == RouteFeature.Barrel ? 6f : 7f,
                prop.Kind == RouteFeature.Barrel ? 18 : 24);
            return true;
        }

        private bool HandNearPickup()
        {
            Vector3 point = _pickup.position;
            return _player.LeftController != null && (_player.LeftController.position - point).sqrMagnitude < .36f ||
                _player.RightController != null && (_player.RightController.position - point).sqrMagnitude < .36f;
        }

        private void Collect()
        {
            if (!_player.Sim.CollectSupply()) return;
            _supply.Consume();
        }

        private RouteProp NewProp(string name, RouteFeature kind, Vector3 center, Vector3 size, int health)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var prop = go.AddComponent<RouteProp>();
            prop.Kind = kind;
            prop.MaximumHealth = health;
            var collider = go.AddComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
            prop.HitCollider = collider;
            prop.Intact = Node(go.transform, "Intact");
            prop.Remains = Node(go.transform, "Spent remains");
            Part(prop.Remains, "Spent base", PrimitiveType.Cube, new Vector3(0f, .08f, 0f),
                new Vector3(size.x, .12f, size.z), _rubber);
            _props.Add(prop);
            return prop;
        }

        private RouteProp BuildBarrel(string name)
        {
            var p = NewProp(name, RouteFeature.Barrel, new Vector3(0f, .49f, 0f), new Vector3(.65f, 1f, .65f), 2);
            Part(p.Intact, "Oil drum", PrimitiveType.Cylinder, new Vector3(0f, .48f, 0f), new Vector3(.62f, .48f, .62f), _red);
            for (int i = 0; i < 3; i++)
                Part(p.Intact, "Drum steel hoop", PrimitiveType.Cylinder, new Vector3(0f, .10f + i * .38f, 0f),
                    new Vector3(.66f, .025f, .66f), _metal);
            Part(p.Intact, "Filler cap", PrimitiveType.Cylinder, new Vector3(.16f, .97f, 0f), new Vector3(.095f, .012f, .095f), _metal);
            return p;
        }

        private RouteProp BuildSupply()
        {
            var p = NewProp("Breakable supply crate and pickup", RouteFeature.Supply, new Vector3(0f, .55f, 0f),
                new Vector3(.9f, 1.1f, .6f), 1);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(p.Intact, "Crate side slats", new Vector3(side * .40f, .34f, 0f), new Vector3(.07f, .6f, .58f), _wood);
                Box(p.Intact, "Crate end slats", new Vector3(0f, .34f, side * .27f), new Vector3(.82f, .6f, .055f), _wood);
                Box(p.Intact, "Steel binding", new Vector3(side * .26f, .35f, -.304f), new Vector3(.045f, .64f, .025f), _metal);
            }
            Box(p.Intact, "Medical cloth", new Vector3(0f, .42f, -.315f), new Vector3(.25f, .24f, .015f), _cream);
            Box(p.Intact, "Medical cross horizontal", new Vector3(0f, .42f, -.33f), new Vector3(.17f, .055f, .01f), _red);
            Box(p.Intact, "Medical cross vertical", new Vector3(0f, .42f, -.33f), new Vector3(.055f, .17f, .01f), _red);
            _supplyLid = Node(p.Intact, "Animated crate lid");
            _supplyLid.localPosition = new Vector3(0f, .67f, .26f);
            Box(_supplyLid, "Lid", new Vector3(0f, 0f, -.27f), new Vector3(.9f, .07f, .6f), _wood);
            _pickup = Node(p.Intact, "Exposed pickup");
            _pickup.localPosition = new Vector3(0f, .88f, 0f);
            Box(_pickup, "Bandage packet", new Vector3(.24f, 0f, 0f), new Vector3(.18f, .13f, .22f), _cream);
            for (int i = 0; i < 4; i++)
                Part(_pickup, "Ammunition", PrimitiveType.Cylinder, new Vector3(-.15f + i * .06f, -.11f, 0f),
                    new Vector3(.03f, .1f, .03f), _metal);
            _pickupSmg = Node(_pickup, "Thompson pickup");
            if (!CloneMeshes(_player.SmgModel != null ? _player.SmgModel.transform : null, _pickupSmg))
                Box(_pickupSmg, "Receiver", Vector3.zero, new Vector3(.09f, .09f, .45f), _metal);
            _pickupSmg.localRotation = Quaternion.Euler(0f, 90f, 0f);
            _pickupRifle = PickupLongGun("Rifle pickup", false);
            _pickupLmg = PickupLongGun("ZB26 pickup", true);
            _pickupRocket = Node(_pickup, "Bazooka pickup");
            Part(_pickupRocket, "Launcher", PrimitiveType.Cylinder, Vector3.zero, new Vector3(.10f, .64f, .10f), _paint)
                .localRotation = Quaternion.Euler(0f, 0f, 90f);
            Box(_pickupRocket, "Launcher grip", new Vector3(.14f, -.10f, 0f), new Vector3(.07f, .14f, .05f), _wood);
            return p;
        }

        private Transform PickupLongGun(string name, bool lmg)
        {
            var root = Node(_pickup, name);
            Box(root, "Walnut stock", new Vector3(-.31f, 0f, 0f), new Vector3(.30f, .085f, .045f), _wood);
            Box(root, "Receiver", Vector3.zero, new Vector3(.34f, .08f, .06f), _metal);
            Part(root, "Barrel", PrimitiveType.Cylinder, new Vector3(.36f, .025f, 0f),
                new Vector3(.028f, .24f, .028f), _metal).localRotation = Quaternion.Euler(0f, 0f, 90f);
            if (lmg) Box(root, "Top magazine", new Vector3(.08f, .12f, 0f), new Vector3(.08f, .22f, .035f), _metal);
            return root;
        }

        private RouteProp BuildCivilian()
        {
            var p = NewProp("Unarmed civilian and hostage", RouteFeature.Civilian, new Vector3(0f, .91f, 0f),
                new Vector3(.53f, 1.72f, .43f), 1);
            Part(p.Intact, "Blue civilian jacket", PrimitiveType.Capsule, new Vector3(0f, 1.14f, 0f),
                new Vector3(.47f, .34f, .30f), _cloth);
            Part(p.Intact, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.65f, 0f), new Vector3(.24f, .30f, .23f), _skin);
            Part(p.Intact, "Hair", PrimitiveType.Sphere, new Vector3(0f, 1.76f, -.025f), new Vector3(.25f, .15f, .24f), _rubber);
            Box(p.Intact, "Jacket front", new Vector3(0f, 1.15f, .155f), new Vector3(.027f, .48f, .015f), _cream);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(p.Intact, "Eye", PrimitiveType.Sphere, new Vector3(side * .049f, 1.68f, .105f),
                    new Vector3(.018f, .02f, .014f), _rubber);
                var leg = Node(p.Intact, side < 0 ? "Left leg" : "Right leg");
                leg.localPosition = new Vector3(side * .12f, .85f, 0f);
                Part(leg, "Trouser", PrimitiveType.Capsule, new Vector3(0f, -.37f, 0f), new Vector3(.19f, .39f, .19f), _cloth);
                Part(leg, "Shoe", PrimitiveType.Capsule, new Vector3(0f, -.78f, .04f), new Vector3(.18f, .08f, .30f), _rubber);
                var arm = Node(p.Intact, side < 0 ? "Left arm" : "Right arm");
                arm.localPosition = new Vector3(side * .29f, 1.36f, 0f);
                Part(arm, "Sleeve", PrimitiveType.Capsule, new Vector3(0f, -.22f, 0f), new Vector3(.15f, .26f, .15f), _cloth);
                Part(arm, "Empty hand", PrimitiveType.Sphere, new Vector3(0f, -.49f, 0f), new Vector3(.12f, .17f, .10f), _skin);
                if (side < 0) { _leftLeg = leg; _leftArm = arm; }
                else { _rightLeg = leg; _rightArm = arm; }
                CombineStaticParts(leg);
                CombineStaticParts(arm);
            }
            return p;
        }

        private void PoseCivilian(float stride, bool handsUp)
        {
            _leftLeg.localRotation = Quaternion.Euler(stride, 0f, 0f);
            _rightLeg.localRotation = Quaternion.Euler(-stride, 0f, 0f);
            _leftArm.localRotation = Quaternion.Euler(-stride, 0f, handsUp ? -125f : -12f);
            _rightArm.localRotation = Quaternion.Euler(stride, 0f, handsUp ? 125f : 12f);
        }

        private RouteProp BuildTruck()
        {
            var p = NewProp("Arriving troop truck", RouteFeature.Truck, new Vector3(0f, 1.05f, 0f),
                new Vector3(2.2f, 2.1f, 5.4f), 10);
            Box(p.Intact, "Chassis", new Vector3(0f, .58f, 0f), new Vector3(1.85f, .28f, 5.3f), _metal);
            Box(p.Intact, "Engine bonnet", new Vector3(0f, 1.15f, 1.8f), new Vector3(1.7f, .66f, 1.3f), _paint);
            Box(p.Intact, "Cab", new Vector3(0f, 1.45f, .63f), new Vector3(1.9f, 1.36f, 1.2f), _paint);
            Box(p.Intact, "Windshield", new Vector3(0f, 1.81f, 1.245f), new Vector3(1.62f, .49f, .025f), _glass);
            Box(p.Intact, "Cargo floor", new Vector3(0f, .97f, -1.3f), new Vector3(1.98f, .12f, 2.65f), _wood);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int slat = 0; slat < 3; slat++)
                    Box(p.Intact, "Cargo side board", new Vector3(side, 1.16f + slat * .22f, -1.3f),
                        new Vector3(.10f, .17f, 2.65f), _wood);
                for (int axle = -1; axle <= 1; axle += 2) Wheel(p.Intact, side * 1.02f, axle * 1.75f, .49f);
                Part(p.Intact, "Headlight", PrimitiveType.Sphere, new Vector3(side * .64f, 1.07f, 2.48f),
                    new Vector3(.25f, .25f, .07f), _cream);
            }
            _tailgate = Node(p.Intact, "Animated unloading gate");
            _tailgate.localPosition = new Vector3(0f, 1f, -2.63f);
            Box(_tailgate, "Tailgate", new Vector3(0f, .35f, 0f), new Vector3(2.08f, .7f, .10f), _wood);
            return p;
        }

        private RouteProp BuildMotorbike()
        {
            var p = NewProp("Arriving sidecar motorcycle", RouteFeature.Motorbike, new Vector3(0f, .65f, 0f),
                new Vector3(1.5f, 1.3f, 2.35f), 5);
            Wheel(p.Intact, -.3f, -.78f, .36f);
            Wheel(p.Intact, -.3f, .78f, .36f);
            Wheel(p.Intact, .78f, -.22f, .36f);
            Box(p.Intact, "Frame", new Vector3(-.3f, .55f, 0f), new Vector3(.15f, .16f, 1.65f), _metal);
            Part(p.Intact, "Fuel tank", PrimitiveType.Capsule, new Vector3(-.3f, .91f, .25f),
                new Vector3(.41f, .19f, .61f), _paint);
            Box(p.Intact, "Saddle", new Vector3(-.3f, .83f, -.35f), new Vector3(.36f, .11f, .54f), _rubber);
            Box(p.Intact, "Handlebar", new Vector3(-.3f, 1.16f, .54f), new Vector3(.73f, .045f, .055f), _metal);
            Part(p.Intact, "Sidecar hull", PrimitiveType.Capsule, new Vector3(.45f, .51f, -.02f),
                new Vector3(.65f, .30f, 1.57f), _paint);
            Part(p.Intact, "Headlamp", PrimitiveType.Sphere, new Vector3(-.3f, 1f, .88f),
                new Vector3(.24f, .24f, .10f), _cream);
            return p;
        }

        private RouteProp BuildBoat()
        {
            var p = NewProp("Arriving river transport", RouteFeature.Boat, new Vector3(0f, .8f, 0f),
                new Vector3(2.6f, 1.6f, 6f), 12);
            Part(p.Intact, "Rounded displacement hull", PrimitiveType.Capsule, new Vector3(0f, .24f, 0f),
                new Vector3(2.5f, .5f, 5.9f), _wood);
            Box(p.Intact, "Deck", new Vector3(0f, .55f, 0f), new Vector3(2.2f, .14f, 4.4f), _wood);
            Box(p.Intact, "Wheelhouse", new Vector3(0f, 1.14f, -1.1f), new Vector3(1.45f, 1.1f, 1.2f), _paint);
            Box(p.Intact, "Wheelhouse window", new Vector3(0f, 1.35f, -.49f), new Vector3(1.18f, .43f, .025f), _glass);
            for (int side = -1; side <= 1; side += 2)
                Box(p.Intact, "Gunwale", new Vector3(side * 1.2f, .85f, 0f), new Vector3(.1f, .25f, 4.7f), _wood);
            Part(p.Intact, "Funnel", PrimitiveType.Cylinder, new Vector3(0f, 1.58f, -1.8f),
                new Vector3(.3f, .68f, .3f), _metal);
            return p;
        }

        private RouteProp BuildCar(ShanghaiCampaignWorld world)
        {
            var p = NewProp("Explosive 1930s roadblock car", RouteFeature.CarBlast, new Vector3(0f, .82f, 0f),
                new Vector3(1.8f, 1.6f, 4.1f), 5);
            Transform source = null;
            if (world != null)
                foreach (var t in world.GetComponentsInChildren<Transform>(true))
                    if (t.name == "car-1930") { source = t; break; }
            if (CloneMeshes(source, p.Intact)) return p;
            Box(p.Intact, "Car body", new Vector3(0f, .7f, 0f), new Vector3(1.7f, .58f, 4f), _paint);
            Box(p.Intact, "Cabin", new Vector3(0f, 1.25f, -.2f), new Vector3(1.5f, .6f, 1.85f), _paint);
            Box(p.Intact, "Windshield", new Vector3(0f, 1.32f, .735f), new Vector3(1.35f, .4f, .025f), _glass);
            for (int side = -1; side <= 1; side += 2)
                for (int axle = -1; axle <= 1; axle += 2) Wheel(p.Intact, side * .86f, axle * 1.3f, .38f);
            return p;
        }

        private void BuildRide()
        {
            _rideRoot = Node(transform, "Chase roadside motion pool");
            for (int i = 0; i < 12; i++)
            {
                var root = Node(_rideRoot, "Passing roadside post " + i);
                Part(root, "Bollard", PrimitiveType.Cylinder, new Vector3(0f, .55f, 0f), new Vector3(.28f, .55f, .28f), _metal);
                Part(root, "Bollard cap", PrimitiveType.Sphere, new Vector3(0f, 1.1f, 0f), Vector3.one * .30f, _cream);
                Box(root, "Curb", new Vector3(0f, .1f, 0f), new Vector3(.5f, .2f, 4f), _cream);
                CombineStaticParts(root);
                _rideMarkers.Add(root);
            }
        }

        private void BuildBlink()
        {
            if (_player.HeadCamera == null) return;
            _blinkMaterial = Surface("Comfort route blink", Color.black, 0f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null) _blinkMaterial.shader = shader;
            _blinkMaterial.SetFloat("_Surface", 1f);
            _blinkMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _blinkMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _blinkMaterial.SetFloat("_ZWrite", 0f);
            _blinkMaterial.SetFloat("_Cull", (float)CullMode.Off);
            _blinkMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _blinkMaterial.renderQueue = 4999;
            _blink = Part(_player.HeadCamera, "Comfort blink", PrimitiveType.Sphere,
                Vector3.zero, Vector3.one * .5f, _blinkMaterial);
            _blink.gameObject.SetActive(false);
        }

        private void PaintBlink()
        {
            if (_blink == null) return;
            bool visible = _blinkLeft > 0f;
            _blink.gameObject.SetActive(visible);
            if (visible) _blinkMaterial.SetColor("_BaseColor", new Color(0f, 0f, 0f, _blinkLeft / BlinkDuration));
        }

        private Material Surface(string name, Color color, float metallic)
        {
            var mat = CombatGeometry.MakeMaterial(name, color, false);
            mat.enableInstancing = true;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", metallic > 0f ? .32f : .16f);
            _ownedMaterials.Add(mat);
            return mat;
        }

        private static Transform Node(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static Transform Part(Transform parent, string name, PrimitiveType type,
            Vector3 position, Vector3 scale, Material material) =>
            CombatGeometry.Primitive(parent, name, type, position, scale, material);

        private void Box(Transform parent, string name, Vector3 position, Vector3 size, Material material) =>
            Part(parent, name, PrimitiveType.Cube, position, size, material);

        private void Wheel(Transform parent, float x, float z, float radius)
        {
            Part(parent, "Tyre", PrimitiveType.Cylinder, new Vector3(x, radius, z),
                new Vector3(radius * 2f, .13f, radius * 2f), _rubber).localRotation = Quaternion.Euler(0f, 0f, 90f);
            Part(parent, "Wheel hub", PrimitiveType.Cylinder, new Vector3(x, radius, z),
                new Vector3(radius, .145f, radius), _metal).localRotation = Quaternion.Euler(0f, 0f, 90f);
        }

        private static bool CloneMeshes(Transform source, Transform destination)
        {
            if (source == null) return false;
            bool found = false;
            foreach (var filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (filter.sharedMesh == null || renderer == null) continue;
                var copy = Node(destination, filter.name);
                copy.gameObject.layer = 2;
                copy.localPosition = source.InverseTransformPoint(filter.transform.position);
                copy.localRotation = Quaternion.Inverse(source.rotation) * filter.transform.rotation;
                Vector3 scale = source.lossyScale;
                Vector3 childScale = filter.transform.lossyScale;
                copy.localScale = new Vector3(childScale.x / scale.x, childScale.y / scale.y, childScale.z / scale.z);
                copy.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var target = copy.gameObject.AddComponent<MeshRenderer>();
                target.sharedMaterials = renderer.sharedMaterials;
                target.shadowCastingMode = ShadowCastingMode.Off;
                found = true;
            }
            return found;
        }

        // Only direct primitive children are combined, preserving animated limbs/lids and imported meshes.
        private void CombineStaticParts(Transform root)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var originals = new List<GameObject>();
            foreach (Transform child in root)
            {
                if (!child.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable ||
                    !child.TryGetComponent<MeshRenderer>(out var renderer) || renderer.sharedMaterials.Length != 1) continue;
                Material mat = renderer.sharedMaterial;
                if (!groups.TryGetValue(mat, out var group)) groups.Add(mat, group = new List<CombineInstance>());
                group.Add(new CombineInstance { mesh = filter.sharedMesh,
                    transform = root.worldToLocalMatrix * child.localToWorldMatrix });
                originals.Add(child.gameObject);
            }
            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = root.name + " combined " + pair.Key.name };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                _ownedMeshes.Add(mesh);
                var t = Node(root, mesh.name);
                t.gameObject.layer = 2;
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = t.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = pair.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (var go in originals) { go.SetActive(false); Destroy(go); }
        }

        private void OnDestroy()
        {
            if (_blink != null) Destroy(_blink.gameObject);
            foreach (var mesh in _ownedMeshes) if (mesh != null) Destroy(mesh);
            foreach (var material in _ownedMaterials) if (material != null) Destroy(material);
        }
    }
}
