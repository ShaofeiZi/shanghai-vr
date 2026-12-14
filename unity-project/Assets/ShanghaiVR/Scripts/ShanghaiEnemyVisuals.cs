using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    // Runtime cast variants keep the imported rig, PBR maps and animation paths.
    internal sealed class ShanghaiEnemyVisuals
    {
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> CastMeshes = new Dictionary<string, Mesh>();
        private readonly Transform _root;
        private readonly EnemyRole _role;
        private readonly EnemyEncounter _encounter;
        private readonly EnemyEntry _entry;
        private readonly int _stage;
        private readonly int _variant;
        private readonly Transform _hips, _thighL, _thighR, _shinL, _shinR;
        private readonly Transform[] _poseBones;
        private readonly Quaternion[] _poseRotations;
        private readonly Quaternion[] _restRotations;
        private readonly Vector3 _hipsRest;
        private readonly Quaternion _hipsRestRotation;
        private Vector3 _hipsPosition;
        private bool _poseApplied;
        public bool PoseApplied => _poseApplied;
        private float _crouch, _recoil, _landing, _entryPose, _draw, _warningLevel, _lifePhase;
        private bool _surrender, _falling, _moving, _pistolDrawn, _charging;
        private float _peekDir;
        private Transform _turret, _barrel, _warning, _wreck;
        private Transform _duelPistol;
        private Vector3 _barrelRest;
        private readonly List<Transform> _wheels = new List<Transform>();
        public Transform Muzzle { get; private set; }
        public bool Vehicle => _role == EnemyRole.Tank || _role == EnemyRole.ArmoredCar;
        public Vector3 BodyScale => _encounter == EnemyEncounter.BladeOfficer ? new Vector3(1.36f, .98f, 1.24f)
            : _encounter == EnemyEncounter.BioLeader ? new Vector3(1.14f, 1.04f, 1.12f) : Vector3.one;
        private bool Swordsman => _role == EnemyRole.Ronin || _encounter == EnemyEncounter.SwordMaster;
        private bool Ninja => _role == EnemyRole.Ninja || _encounter == EnemyEncounter.Hattori;
        private bool Bio => _encounter == EnemyEncounter.BioSoldier || _encounter == EnemyEncounter.BioLeader;
        private bool BladeUser => Swordsman || Ninja || _encounter == EnemyEncounter.BladeOfficer;

        public ShanghaiEnemyVisuals(Transform root, EnemyState state)
        {
            _root = root; _role = state != null ? state.Role : EnemyRole.Rifleman;
            _encounter = state != null ? state.Encounter : EnemyEncounter.None;
            _entry = state != null ? state.Entry : EnemyEntry.OnFoot;
            _stage = Mathf.Clamp(ParseStage(state != null ? state.Id : null), 0, GameSimulation.Stages.Length - 1);
            string id = state != null ? state.Id : "";
            int separator = id == null ? -1 : id.LastIndexOf('-');
            if (separator >= 0 && int.TryParse(id.Substring(separator + 1), out int slot)) _variant = slot % 3;
            _surrender = _encounter == EnemyEncounter.Hasegawa && state.PhaseLeft > 0f;
            _hips = Find(root, "Hips");
            _thighL = Find(root, "Thigh_L"); _thighR = Find(root, "Thigh_R");
            _shinL = Find(root, "Shin_L"); _shinR = Find(root, "Shin_R");
            _hipsRest = _hips != null ? _hips.localPosition : Vector3.zero;
            _hipsRestRotation = _hips != null ? _hips.localRotation : Quaternion.identity;
            _poseBones = new[] { _thighL, _thighR, _shinL, _shinR, Find(root, "UpperArm_R"),
                Find(root, "ForeArm_R"), Find(root, "UpperArm_L"), Find(root, "ForeArm_L"),
                Find(root, "Spine"), Find(root, "Chest"), Find(root, "Head"), Find(root, "Hand_R") };
            _lifePhase = (_stage * 1.7f + _variant * 2.3f + (id != null ? id.GetHashCode() & 31 : 0) * 0.41f);
            _poseRotations = new Quaternion[_poseBones.Length];
            _restRotations = new Quaternion[_poseBones.Length];
            for (int i = 0; i < _poseBones.Length; i++)
                if (_poseBones[i] != null) _restRotations[i] = _poseBones[i].localRotation;
            if (Vehicle) BuildVehicle();
            else BuildInfantry();
        }

        private static Material Surface(string name, Color color, float metal = 0f)
        {
            if (Materials.TryGetValue(name, out var found) && found != null) return found;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = "Enemy_" + name, enableInstancing = true };
            material.SetColor("_BaseColor", color); material.SetColor("_Color", color);
            material.SetFloat("_Metallic", metal); material.SetFloat("_Smoothness", metal > 0f ? .3f : .17f);
            Materials[name] = material;
            return material;
        }
        private static Material Steel => Surface("WornSteel", new Color(.20f, .23f, .20f), .7f);
        private static Material Armor => Surface("ArmorPaint", new Color(.26f, .29f, .19f), .45f);
        private static Material Rubber => Surface("Rubber", new Color(.045f, .05f, .046f));
        private static Material Leather => Surface("Leather", new Color(.17f, .09f, .045f));
        private static Material Brass => Surface("Brass", new Color(.55f, .4f, .14f), .7f);
        private static Material Cloth => Surface("Canvas", new Color(.37f, .33f, .21f));
        private static Material Blade => Surface("Blade", new Color(.62f, .66f, .69f), .85f);

        private static bool Named(Material material, string name)
        {
            if (material == null) return false;
            return material.name.Replace(" (Instance)", "").EndsWith(name, System.StringComparison.OrdinalIgnoreCase);
        }

        private static int ColorProperty(Material material)
        {
            // Imported glTF shaders do not use URP Lit's _BaseColor.
            if (material.HasProperty("baseColorFactor")) return Shader.PropertyToID("baseColorFactor");
            if (material.HasProperty("_BaseColor")) return Shader.PropertyToID("_BaseColor");
            return material.HasProperty("_Color") ? Shader.PropertyToID("_Color") : -1;
        }

        private static Material CastSurface(Material source, string name, Color color)
        {
            if (source == null) return Surface(name, color);
            string key = source.GetInstanceID() + "_" + name;
            if (Materials.TryGetValue(key, out var found) && found != null) return found;
            var material = new Material(source) { name = "Cast_" + name, enableInstancing = true };
            int property = ColorProperty(material);
            if (property != -1) material.SetColor(property, DyeFactor(source, color));
            Materials[key] = material;
            return material;
        }

        private static Color DyeFactor(Material source, Color color)
        {
            if (!Named(source, "UniformCloth")) return color;
            // Neutralize the source khaki before dyeing; retain its weave, wear and ORM.
            var texture = source.HasProperty("baseColorTexture") ? source.GetTexture("baseColorTexture") : null;
            bool officer = source.name.IndexOf("officer", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                texture != null && texture.name.IndexOf("officer", System.StringComparison.OrdinalIgnoreCase) >= 0;
            return officer ? new Color(color.r / .22f, color.g / .24f, color.b / .21f, color.a)
                : new Color(color.r / .36f, color.g / .38f, color.b / .28f, color.a);
        }

        private Color CoatColor => _encounter == EnemyEncounter.Hattori ? new Color(.88f, .12f, .095f)
            : Ninja ? new Color(.17f, .28f, .44f)
            : Swordsman ? new Color(.79f, .86f, .90f)
            : _encounter == EnemyEncounter.Hasegawa ? new Color(.74f, .68f, .51f)
            : _encounter == EnemyEncounter.Kameda ? new Color(.46f, .50f, .54f)
            : _encounter == EnemyEncounter.BladeOfficer ? new Color(.73f, .65f, .42f)
            : new Color(.83f, .79f, .64f);

        private void DressImportedBody(out Material cloth, out Material skin)
        {
            cloth = skin = null;
            bool replaceHeadgear = Swordsman || Ninja || Bio;
            bool dye = replaceHeadgear || _encounter == EnemyEncounter.BladeOfficer ||
                _encounter == EnemyEncounter.Kameda || _encounter == EnemyEncounter.Hasegawa;
            var weapon = Find(_root, "WeaponMount");
            foreach (var renderer in _root.GetComponentsInChildren<Renderer>(true))
            {
                if (weapon != null && renderer.transform.IsChildOf(weapon)) continue;
                var materials = renderer.sharedMaterials;
                int uniform = -1;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (Named(materials[i], "FaceSkin")) skin = materials[i];
                    if (!Named(materials[i], "UniformCloth")) continue;
                    cloth = materials[i]; uniform = i;
                    if (!dye) continue;
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block, i);
                    int property = ColorProperty(materials[i]);
                    if (property != -1) block.SetColor(property, DyeFactor(materials[i], CoatColor));
                    renderer.SetPropertyBlock(block, i);
                }
                var skinned = renderer as SkinnedMeshRenderer;
                if (!replaceHeadgear || skinned == null || skinned.sharedMesh == null || !skinned.sharedMesh.isReadable) continue;
                var source = skinned.sharedMesh;
                string key = source.GetInstanceID() + (Bio ? "_Bio" : "_Blade");
                if (!CastMeshes.TryGetValue(key, out var mesh) || mesh == null)
                {
                    mesh = Object.Instantiate(source);
                    mesh.name = source.name + (Bio ? "_BioCast" : "_BladeCast");
                    var vertices = source.vertices;
                    var trousers = new List<int>();
                    for (int sub = 0; sub < source.subMeshCount; sub++)
                    {
                        var retained = new List<int>();
                        int[] triangles = source.GetTriangles(sub);
                        for (int n = 0; n < triangles.Length; n += 3)
                        {
                            int a = triangles[n], b = triangles[n + 1], c = triangles[n + 2];
                            bool hat = sub < materials.Length && (Named(materials[sub], "HelmetMetal") ||
                                vertices[a].y > 1.60f && vertices[b].y > 1.60f && vertices[c].y > 1.60f &&
                                (Named(materials[sub], "UniformCloth") || Named(materials[sub], "LeatherGear") || Named(materials[sub], "UniformBrass")));
                            if (hat || Bio && sub < materials.Length && Named(materials[sub], "UniformBrass")) continue;
                            bool lower = sub == uniform && (vertices[a].y + vertices[b].y + vertices[c].y) / 3f < .96f;
                            var target = lower ? trousers : retained;
                            target.Add(a); target.Add(b); target.Add(c);
                        }
                        mesh.SetTriangles(retained, sub, false);
                    }
                    if (uniform >= 0)
                    {
                        mesh.subMeshCount = source.subMeshCount + 1;
                        mesh.SetTriangles(trousers, source.subMeshCount, false);
                    }
                    CastMeshes[key] = mesh;
                }
                skinned.sharedMesh = mesh;
                if (uniform >= 0)
                {
                    // Two clothing regions reuse the cloth's base/normal/ORM textures.
                    var dressed = new Material[materials.Length + 1];
                    System.Array.Copy(materials, dressed, materials.Length);
                    Color pants = Bio ? new Color(.63f, .50f, .23f)
                        : _encounter == EnemyEncounter.Hattori ? new Color(.57f, .07f, .055f)
                        : Ninja ? CoatColor : new Color(.16f, .20f, .23f);
                    dressed[materials.Length] = CastSurface(materials[uniform], Bio ? "BioTrousers" :
                        Ninja ? _encounter == EnemyEncounter.Hattori ? "HattoriTrousers" : "NinjaTrousers" : "Hakama", pants);
                    if (Bio)
                    {
                        var flesh = System.Array.Find(materials, m => Named(m, "FaceSkin"));
                        Color exposed = _encounter == EnemyEncounter.BioLeader ? new Color(.55f, .31f, .25f) : new Color(.47f, .28f, .23f);
                        dressed[uniform] = CastSurface(flesh, _encounter == EnemyEncounter.BioLeader ? "BioLeaderSkin" : "BioSkin", exposed);
                        renderer.SetPropertyBlock(null, uniform);
                    }
                    renderer.sharedMaterials = dressed;
                }
            }
        }

        private Transform Part(string name, Transform parent, Vector3 position, Vector3 scale,
            Material material, PrimitiveType shape = PrimitiveType.Cube)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name; go.layer = _root.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position; go.transform.localScale = scale;
            var collider = go.GetComponent<Collider>();
            if (collider != null) { collider.enabled = false; Object.Destroy(collider); }
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go.transform;
        }
        private static Transform Anchor(string name, Transform parent, Vector3 position)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false); t.localPosition = position; return t;
        }

        private void BuildVehicle()
        {
            // The imported soldier is never scaled into armor: hide it and use a separate chassis.
            foreach (var renderer in _root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            var body = Anchor("VehicleChassis", _root, Vector3.zero);
            bool tank = _role == EnemyRole.Tank;
            Part("ArmoredHull", body, new Vector3(0f, .8f, 0f), new Vector3(2.05f, .78f, 3.7f), Armor);
            var glacis = Part("SlopedFrontPlate", body, new Vector3(0f, 1.03f, 1.47f), new Vector3(1.98f, .12f, .95f), Armor);
            glacis.localRotation = Quaternion.Euler(-25f, 0f, 0f);
            Part("RearEngineDeck", body, new Vector3(0f, 1.22f, -1.17f), new Vector3(1.84f, .12f, 1.12f), Steel);
            for (int i = 0; i < 7; i++)
                Part("EngineLouvre", body, new Vector3(0f, 1.3f, -1.65f + i * .14f), new Vector3(1.35f, .045f, .055f), Rubber);
            for (int side = -1; side <= 1; side += 2)
            {
                if (tank)
                {
                    Part("ContinuousTrack", body, new Vector3(side * 1.16f, .44f, 0f), new Vector3(.42f, .82f, 3.9f), Rubber);
                    for (int tread = 0; tread < 16; tread++)
                        Part("TrackShoe", body, new Vector3(side * 1.17f, .86f, -1.82f + tread * .24f),
                            new Vector3(.46f, .055f, .10f), Steel);
                }
                for (int wheel = 0; wheel < (tank ? 5 : 3); wheel++)
                {
                    float z = tank ? -1.48f + wheel * .74f : -1.36f + wheel * 1.36f;
                    var w = Part("RoadWheel", body, new Vector3(side * 1.22f, .46f, z),
                        new Vector3(tank ? .62f : .88f, .17f, tank ? .62f : .88f), tank ? Steel : Rubber, PrimitiveType.Cylinder);
                    w.localRotation = Quaternion.Euler(0f, 0f, 90f); _wheels.Add(w);
                    var hub = Part("WheelHub", body, new Vector3(side * 1.41f, .46f, z), new Vector3(.25f, .06f, .25f), Steel, PrimitiveType.Cylinder);
                    hub.localRotation = w.localRotation;
                }
                Part("Fender", body, new Vector3(side * 1.13f, 1.02f, 0f), new Vector3(.52f, .1f, 3.95f), Armor);
                for (int bolt = 0; bolt < 8; bolt++)
                    Part("HullRivet", body, new Vector3(side * 1.035f, 1.02f, -1.55f + bolt * .44f),
                        new Vector3(.04f, .065f, .065f), Steel, PrimitiveType.Sphere);
                Part("HeadlampHousing", body, new Vector3(side * .79f, 1.1f, 1.87f), new Vector3(.23f, .23f, .14f), Steel);
                Part("HeadlampGlass", body, new Vector3(side * .79f, 1.1f, 1.95f), new Vector3(.16f, .16f, .025f),
                    Surface("LampGlass", new Color(.75f, .68f, .42f), .25f));
            }
            _turret = Anchor("RotatingTurret", body, new Vector3(0f, 1.5f, .08f));
            Part("TurretArmor", _turret, Vector3.zero, new Vector3(tank ? 1.55f : 1.3f, .65f, 1.45f), Armor);
            Part("CommanderHatch", _turret, new Vector3(0f, .4f, -.13f), new Vector3(.68f, .12f, .65f), Steel);
            Part("ViewSlit", _turret, new Vector3(.4f, .04f, .736f), new Vector3(.36f, .07f, .035f), Rubber);
            _barrel = Anchor("RecoilAssembly", _turret, new Vector3(0f, -.04f, .67f));
            _barrelRest = _barrel.localPosition;
            var barrel = Part(tank ? "TankCannon" : "VehicleMachineGun", _barrel,
                new Vector3(0f, 0f, tank ? 1.02f : .65f), new Vector3(tank ? .2f : .1f, tank ? 1.02f : .65f, tank ? .2f : .1f),
                Steel, PrimitiveType.Cylinder);
            barrel.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Muzzle = Anchor("VehicleMuzzlePoint", _barrel, new Vector3(0f, 0f, tank ? 2.08f : 1.34f));
            Part("MuzzleBore", Muzzle, Vector3.zero, new Vector3(tank ? .17f : .08f, tank ? .17f : .08f, .035f), Rubber);
            _warning = Part("AttackWarningLamp", _turret, new Vector3(-.45f, .08f, .746f),
                new Vector3(.12f, .10f, .035f), Surface("Warning", new Color(1f, .38f, .06f)));
            _wreck = Part("BurningEngine", body, new Vector3(0f, 1.45f, -1f), Vector3.one * .1f,
                Surface("Ember", new Color(.9f, .19f, .025f)), PrimitiveType.Sphere);
            _wreck.gameObject.SetActive(false);
        }

        private void BuildInfantry()
        {
            var chest = Find(_root, "Chest") ?? _root;
            var head = Find(_root, "Head") ?? _root;
            var hand = Find(_root, "Hand_R") ?? chest;
            var weapon = Find(_root, "WeaponMount");
            Muzzle = Find(_root, "MuzzlePoint");
            DressImportedBody(out var cloth, out var skin);
            var coat = BladeUser ? CastSurface(cloth, Ninja ? "NinjaCoat" + _encounter :
                Swordsman ? "SwordsmanCoat" : "OfficerCoat" + _encounter, CoatColor) : Cloth;
            // Standard infantry collar, belt, pouches & face features are now sculpted into soldier.glb/officer.glb.
            // Original footage: pale crossed jackets / dark hakama for traditional swordsmen.
            if (Swordsman)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Part("CrossedJacket", chest, new Vector3(side * .09f, -.19f, .14f), new Vector3(.18f, .45f, .045f), coat)
                        .localRotation = Quaternion.Euler(0f, 0f, side * 18f);
                    Part("HakamaFold", _hips ?? chest, new Vector3(side * .105f, -.22f, .02f),
                        new Vector3(.23f, .45f, .28f), CastSurface(cloth, "Hakama", new Color(.16f, .20f, .23f)));
                }
                Part("Obi", _hips ?? chest, new Vector3(0f, .04f, 0f), new Vector3(.40f, .075f, .29f), Rubber);
                Part("HairCrown", head, new Vector3(0f, .14f, .01f), new Vector3(.235f, .11f, .23f), Rubber, PrimitiveType.Sphere);
                Part("Topknot", head, new Vector3(0f, .215f, -.025f), new Vector3(.07f, .11f, .10f), Rubber, PrimitiveType.Capsule);
            }
            if (_encounter == EnemyEncounter.BladeOfficer)
            {
                // Authentic officer brass epaulettes & sash instead of primitive belly sphere.
                Part("OfficerShoulder_L", chest, new Vector3(-.25f, .09f, 0f), new Vector3(.12f, .035f, .21f), Brass);
                Part("OfficerShoulder_R", chest, new Vector3(.25f, .09f, 0f), new Vector3(.12f, .035f, .21f), Brass);
                Part("OfficerSash", _hips ?? chest, new Vector3(0f, .045f, 0f), new Vector3(.41f, .07f, .30f), Leather);
            }
            if (Bio)
            {
                Part("RespiratorMask", head, new Vector3(0f, -.015f, .14f), new Vector3(.22f, .20f, .10f), Rubber);
                Part("BareScalp", head, new Vector3(0f, .15f, .015f), new Vector3(.19f, .13f, .19f),
                    CastSurface(skin, "BioScalp", new Color(.67f, .57f, .43f)), PrimitiveType.Sphere);
                for (int side = -1; side <= 1; side += 2)
                {
                    Part("RespiratorEye", head, new Vector3(side * .062f, .045f, .195f), new Vector3(.075f, .065f, .025f), Steel, PrimitiveType.Sphere);
                    Part("RespiratorFilter", head, new Vector3(side * .09f, -.07f, .16f), new Vector3(.095f, .10f, .095f), Rubber, PrimitiveType.Cylinder);
                    Part("ChemicalCanister", chest, new Vector3(side * .105f, -.11f, -.22f), new Vector3(.16f, .23f, .16f), Armor, PrimitiveType.Cylinder);
                }
            }
            if (_role == EnemyRole.Grenadier || _role == EnemyRole.Suicide)
                for (int i = -1; i <= 1; i++)
                {
                    Part("GrenadeBody", chest, new Vector3(i * .13f, -.11f, .23f), new Vector3(.075f, .115f, .075f), Steel, PrimitiveType.Cylinder);
                    Part("GrenadeHandle", chest, new Vector3(i * .13f, .02f, .23f), new Vector3(.035f, .11f, .035f), Leather);
                }
            if (!BladeUser && !Bio && (_role == EnemyRole.Officer || _role == EnemyRole.Boss))
            {
                Part("OfficerShoulder_L", chest, new Vector3(-.25f, .08f, 0f), new Vector3(.13f, .045f, .23f), Brass);
                Part("OfficerShoulder_R", chest, new Vector3(.25f, .08f, 0f), new Vector3(.13f, .045f, .23f), Brass);
                Part("Medals", chest, new Vector3(.13f, -.09f, .2f), new Vector3(.09f, .065f, .02f), Brass);
            }
            if (_role == EnemyRole.Sniper && weapon != null)
            {
                Part("RifleExtension", weapon, new Vector3(0f, 0f, .56f), new Vector3(.045f, .045f, .5f), Steel);
                Part("OpticalScope", weapon, new Vector3(0f, .13f, .18f), new Vector3(.065f, .075f, .28f), Steel);
                Part("ScopeLens", weapon, new Vector3(0f, .13f, .325f), new Vector3(.05f, .055f, .012f),
                    Surface("ScopeGlass", new Color(.13f, .23f, .27f), .65f));
            }
            if (_role == EnemyRole.MachineGunner && weapon != null)
            {
                Part("BoxMagazine", weapon, new Vector3(.08f, -.13f, .12f), new Vector3(.20f, .23f, .16f), Steel);
                for (int i = 0; i < 6; i++)
                    Part("CartridgeBelt", chest, new Vector3(.12f + i * .014f, -.22f + i * .05f, .23f),
                        new Vector3(.08f, .028f, .025f), Brass);
            }
            if (BladeUser || Bio || _role == EnemyRole.Suicide)
            {
                if (weapon != null) foreach (var renderer in weapon.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                if (Ninja)
                {
                    Part("ClothHood", head, new Vector3(0f, .14f, -.015f), new Vector3(.25f, .19f, .245f), coat, PrimitiveType.Sphere);
                    Part("FaceWrap", head, new Vector3(0f, -.015f, .12f), new Vector3(.22f, .12f, .05f), coat);
                    Part("ForeheadWrap", head, new Vector3(0f, .10f, .10f), new Vector3(.235f, .05f, .07f), coat);
                    Part("NinjaSash", _hips ?? chest, new Vector3(0f, .04f, 0f), new Vector3(.39f, .07f, .28f), coat);
                }
                if (BladeUser)
                {
                    // Curved 1930s Gunto / Katana held naturally upward along forearm, NEVER pointed forward like a gun!
                    var katana = Anchor("KatanaAssembly", hand, new Vector3(0f, -0.02f, 0.02f));
                    katana.localRotation = Quaternion.Euler(-58f, 0f, 0f);
                    Part("SwordPommel", katana, new Vector3(0f, 0f, -.11f), new Vector3(.036f, .036f, .035f), Brass);
                    Part("SwordGrip", katana, new Vector3(0f, 0f, .01f), new Vector3(.032f, .042f, .24f), Leather);
                    Part("SwordGuard", katana, new Vector3(0f, 0f, .145f), new Vector3(.085f, .095f, .014f), Brass);
                    // Segmented gently curved katana blade with razor spine and tapered kissaki tip
                    Part("SwordBladeBase", katana, new Vector3(0f, 0.006f, .36f), new Vector3(.011f, .034f, .42f), Blade)
                        .localRotation = Quaternion.Euler(-2.5f, 0f, 0f);
                    Part("SwordBladeTip", katana, new Vector3(0f, 0.028f, .73f), new Vector3(.009f, .026f, .36f), Blade)
                        .localRotation = Quaternion.Euler(-6.5f, 0f, 0f);
                    if (_encounter == EnemyEncounter.SwordMaster)
                    {
                        var left = Find(_root, "Hand_L") ?? chest;
                        var wakizashi = Anchor("WakizashiAssembly", left, new Vector3(0f, -0.02f, 0.02f));
                        wakizashi.localRotation = Quaternion.Euler(-55f, 0f, 0f);
                        Part("ShortSwordGrip", wakizashi, new Vector3(0f, 0f, .01f), new Vector3(.03f, .038f, .18f), Leather);
                        Part("ShortSwordBlade", wakizashi, new Vector3(0f, 0.01f, .34f), new Vector3(.01f, .026f, .48f), Blade)
                            .localRotation = Quaternion.Euler(-4f, 0f, 0f);
                    }
                }
                Muzzle = Anchor("RoleAttackOrigin", hand, new Vector3(0f, 0f, .18f));
            }
            if (_encounter == EnemyEncounter.Hasegawa && weapon != null)
            {
                foreach (var renderer in weapon.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                _duelPistol = Anchor("DuelPistol", hand, Vector3.zero);
                Part("PistolReceiver", _duelPistol, new Vector3(0f, .025f, .09f), new Vector3(.055f, .05f, .18f), Steel);
                Part("PistolGrip", _duelPistol, new Vector3(0f, -.055f, .02f), new Vector3(.04f, .12f, .055f), Leather)
                    .localRotation = Quaternion.Euler(-16f, 0f, 0f);
                Muzzle = Anchor("DuelMuzzle", _duelPistol, new Vector3(0f, .025f, .20f));
                _duelPistol.gameObject.SetActive(false);
            }
            // Subtle diegetic optical/muzzle threat glint near the weapon instead of a glowing chest orb.
            Transform glintParent = !BladeUser && Muzzle != null ? Muzzle : hand;
            _warning = Part("ThreatCue", glintParent, Vector3.zero,
                Vector3.one * .045f, Surface("Warning", new Color(1f, .78f, .35f), 0.2f), PrimitiveType.Sphere);
        }

        public void Fire() { _recoil = 1f; }
        public void Tick(EnemyState state, float dt)
        {
            RestorePose();
            _crouch = Mathf.MoveTowards(_crouch, state.Crouched ? 1f : 0f, dt * 6f);
            _recoil = Mathf.Max(0f, _recoil - dt * (BladeUser ? 3.2f : 5f));
            _surrender = state.Encounter == EnemyEncounter.Hasegawa && state.PhaseLeft > 0f;
            _moving = state.Moving;
            _charging = state.Intent == EnemyIntent.Charge;
            _warningLevel = state.Warning;
            _peekDir = Mathf.MoveTowards(_peekDir,
                !state.Crouched && !state.Moving && !BladeUser ? Mathf.Clamp(state.Dir, -1f, 1f) : 0f, dt * 4f);
            _lifePhase += dt * (state.Moving ? 4.2f : 2.1f);
            if (_entry == EnemyEntry.Drop)
            {
                bool falling = state.Pos.y > .04f;
                if (_falling && !falling) _landing = 1f;
                else _landing = Mathf.Max(0f, _landing - dt * 3.5f);
                _falling = falling;
            }
            _entryPose = _entry == EnemyEntry.Truck || _entry == EnemyEntry.Boat
                ? Mathf.Clamp01(1f - state.Age / .45f) : 0f;
            if (_duelPistol != null)
            {
                // Simulation owns the surrender/duel clock; never show a gun during the plea.
                if (!_surrender && (state.IntentTime >= 1f || _recoil > 0f)) _pistolDrawn = true;
                _duelPistol.gameObject.SetActive(_pistolDrawn && !_surrender);
                _draw = Mathf.MoveTowards(_draw, _pistolDrawn && !_surrender ? 1f : 0f, dt * 7f);
            }
            if (_warning != null) _warning.gameObject.SetActive(state.Warning > .35f && state.IsPresent);
            if (!Vehicle) return;
            if (_turret != null)
            {
                // Turret tracks the player independently from the moving chassis.
                var aim = new Vector3(0f, _turret.position.y, CampaignRoute.Z(_stage, state.Wave)) - _turret.position;
                if (aim.sqrMagnitude > .001f) _turret.rotation = Quaternion.Slerp(_turret.rotation, Quaternion.LookRotation(aim), dt * 4f);
            }
            if (_barrel != null) _barrel.localPosition = _barrelRest - Vector3.forward * (_recoil * .16f);
            if (state.Moving) foreach (var wheel in _wheels) wheel.Rotate(Vector3.up, dt * state.Pace * 130f, Space.Self);
        }
        private static int ParseStage(string id)
        {
            int separator = id == null ? -1 : id.IndexOf('-');
            return separator > 0 && int.TryParse(id.Substring(0, separator), out int stage) ? stage : 0;
        }

        public void RestorePose()
        {
            if (!_poseApplied) return;
            if (_hips != null) _hips.localPosition = _hipsPosition;
            for (int i = 0; i < _poseBones.Length; i++)
                if (_poseBones[i] != null) _poseBones[i].localRotation = _poseRotations[i];
            _poseApplied = false;
        }
        public void ApplyPose()
        {
            bool riding = _entry == EnemyEntry.Motorbike || _entry == EnemyEntry.Ride || _entry == EnemyEntry.Mounted;
            if (_poseApplied || Vehicle || _hips == null) return;
            // Apply procedural combat life, crouching, peeking, and true katana slashing after legacy clips.
            _hipsPosition = _hips.localPosition;
            float entryBend = Mathf.Max(_landing * .45f, _entryPose * .28f);
            float bend = Mathf.Max(_crouch, riding ? .40f : entryBend);
            float breathe = Mathf.Sin(_lifePhase) * 0.014f;
            _hips.localPosition = _hipsPosition - Vector3.up * (.53f * bend + breathe);
            for (int i = 0; i < _poseBones.Length; i++)
            {
                if (_poseBones[i] == null) continue;
                _poseRotations[i] = _poseBones[i].localRotation;
                if (i < 4)
                    _poseBones[i].localRotation *= Quaternion.Euler((i < 2 ? -58f : 108f) * bend + (_falling ? 20f : 0f), 0f, 0f);
                else if (i < 8 && _encounter == EnemyEncounter.Hasegawa)
                {
                    bool upper = i % 2 == 0;
                    float angle = _surrender ? upper ? -150f : -12f : i < 6 ? Mathf.Lerp(-8f, upper ? -82f : -22f, _draw) : -4f;
                    _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(angle, 0f, upper ? i < 6 ? -12f : 12f : 0f);
                }
                else if ((i < 8 || i == 11) && BladeUser)
                {
                    // Full dramatic samurai/officer katana charge, overhead cleave windup, and 150-degree slash!
                    float windup = Mathf.SmoothStep(0f, 1f, _warningLevel);
                    float slash = Mathf.Sin(_recoil * Mathf.PI);
                    if (i == 4) // UpperArm_R: swept back when running, raised overhead on windup, slashed down on strike
                    {
                        float pitch = _moving ? -28f + Mathf.Sin(_lifePhase * 1.4f) * 14f : Mathf.Lerp(-55f, -148f, windup);
                        pitch = Mathf.Lerp(pitch, 32f, slash);
                        float roll = Mathf.Lerp(-26f, 22f, slash);
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, 0f, roll);
                    }
                    else if (i == 5) // ForeArm_R
                    {
                        float bendElb = Mathf.Lerp(_moving ? -42f : -58f, -12f, slash);
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(bendElb, 0f, 0f);
                    }
                    else if (i == 11) // Hand_R: override legacy rifle wrist twist so blade never aims like a gun!
                    {
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(Mathf.Lerp(10f, 45f, slash), 0f, -15f);
                    }
                    else if (i == 6 || i == 7) // Left arm counter-balance / off-hand guard
                    {
                        float lPitch = i == 6 ? (_moving ? -45f - Mathf.Sin(_lifePhase * 1.4f) * 16f : -65f) : -58f;
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(lPitch, 0f, i == 6 ? 18f : 0f);
                    }
                }
                else if (i < 8 && Bio)
                    _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(i % 2 == 0 ? 12f : -8f, 0f, i < 6 ? -12f : 12f);
                else if (i < 8 && (_falling || entryBend > 0f))
                    _poseBones[i].localRotation *= Quaternion.Euler(-35f * Mathf.Max(entryBend, _falling ? 1f : 0f), 0f, 0f);
                else if (i == 8) // Spine: dynamic tactical forward charge lean, cover peek lean, and slash torso twist
                {
                    float forwardLean = Bio ? 30f : _falling ? 12f : entryBend * 20f;
                    if (BladeUser && (_charging || _moving)) forwardLean += 20f;
                    float slashTwist = BladeUser ? Mathf.Lerp(-18f * _warningLevel, 34f, Mathf.Sin(_recoil * Mathf.PI)) : 0f;
                    float peekRoll = _peekDir * 7.5f;
                    _poseBones[i].localRotation *= Quaternion.Euler(forwardLean + Mathf.Sin(_lifePhase) * 2.5f, slashTwist, peekRoll);
                }
                else if (i == 9) // Chest subtle breathing expansion
                    _poseBones[i].localRotation *= Quaternion.Euler(Mathf.Cos(_lifePhase) * 2.2f, 0f, 0f);
                else if (i == 10) // Head alert micro-scanning
                {
                    float headPitch = Bio ? -20f : BladeUser && _moving ? -16f : 0f;
                    float headYaw = !_moving && !BladeUser ? Mathf.Sin(_lifePhase * 0.7f) * 6f : 0f;
                    _poseBones[i].localRotation *= Quaternion.Euler(headPitch, headYaw, 0f);
                }
            }
            _poseApplied = true;
        }
        public void Terminal(float t)
        {
            RestorePose();
            if (_warning != null) _warning.gameObject.SetActive(false);
            if (_wreck != null)
            {
                _wreck.gameObject.SetActive(true);
                _wreck.localScale = Vector3.one * Mathf.Lerp(.2f, .8f, t);
            }
            if (Vehicle && _turret != null) _turret.localRotation = Quaternion.Euler(t * 12f, 0f, t * 9f);
        }
        public void Reset()
        {
            RestorePose(); _crouch = _recoil = 0f;
            _surrender = _falling = _moving = _pistolDrawn = false;
            _landing = _entryPose = _draw = 0f;
            if (_duelPistol != null) _duelPistol.gameObject.SetActive(false);
            if (_hips != null) { _hips.localPosition = _hipsRest; _hips.localRotation = _hipsRestRotation; }
            for (int i = 0; i < _poseBones.Length; i++)
                if (_poseBones[i] != null) _poseBones[i].localRotation = _restRotations[i];
            if (_wreck != null) _wreck.gameObject.SetActive(false);
        }
        private static Transform Find(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent) { var found = Find(child, name); if (found != null) return found; }
            return null;
        }
    }
}
