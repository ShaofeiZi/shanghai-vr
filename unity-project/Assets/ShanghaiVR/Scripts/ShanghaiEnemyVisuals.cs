using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    // Runtime cast variants keep the imported rig, PBR maps and animation paths.
    internal sealed class ShanghaiEnemyVisuals
    {
        // Coordinator supplies the inactive glTFast template with bound ExtVeh PBR maps.
        public static GameObject VehiclesKitTemplate = null;
        // Headsets showed riflemen with empty hands and a floating muzzle flash: the imported Enemy_Arisaka clone
        // did not draw there. Every kit clone is logged once, and riflemen get a procedural rifle on headsets.
        private static readonly HashSet<string> LoggedKits = new HashSet<string>();
        internal static bool PreferProceduralRifle => Application.isMobilePlatform;
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> CastMeshes = new Dictionary<string, Mesh>();
        private static readonly Dictionary<string, Mesh> DetailMeshes = new Dictionary<string, Mesh>();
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
        private Quaternion _hipsRotation;
        private bool _poseApplied;
        public bool PoseApplied => _poseApplied;
        private struct BootSkinVertex
        {
            public Vector3 Pos;
            public byte B0, B1, B2, B3;
            public float W0, W1, W2, W3;
        }
        private Transform[] _bootBones;
        private Matrix4x4[] _bootBindposes;
        private Vector4[] _bootRowY;
        private BootSkinVertex[] _bootVerts;
        private float _crouch, _recoil, _landing, _entryPose, _draw, _warningLevel, _lifePhase;
        private bool _surrender, _falling, _moving, _pistolDrawn, _charging;
        private float _peekDir, _hitKick, _hitSway, _hitSide, _fireKick;
        private float _turretYaw, _turretYawVelocity, _vehicleRecoilLeft, _warningPhase, _rallyPhase;
        private bool _rallyActive;
        private Transform _chassis, _turret, _barrel, _warning, _rallyCue, _wreck;
        private Renderer _warningRenderer, _rallyRenderer;
        private readonly MaterialPropertyBlock _warningBlock = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock _rallyBlock = new MaterialPropertyBlock();
        private readonly Transform _warningView;
        private Vector3 _warningTarget;
        private static readonly int WarningTint = Shader.PropertyToID("_Tint");
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        private readonly List<GameObject> _ownedImported = new List<GameObject>();
        private Transform _duelPistol;
        private Vector3 _barrelRest;
        private readonly List<Transform> _wheels = new List<Transform>();
        public Transform Muzzle { get; private set; }
        public bool Vehicle => _role == EnemyRole.Tank || _role == EnemyRole.ArmoredCar;
        public Vector3 BodyScale => _encounter == EnemyEncounter.BladeOfficer ? new Vector3(1.06f, 1.04f, 1.06f)
            : _encounter == EnemyEncounter.BioLeader ? new Vector3(1.08f, 1.06f, 1.08f) : Vector3.one;
        private bool Swordsman => _role == EnemyRole.Ronin || _encounter == EnemyEncounter.SwordMaster;
        private bool Ninja => _role == EnemyRole.Ninja || _encounter == EnemyEncounter.Hattori;
        private bool Bio => _encounter == EnemyEncounter.BioSoldier || _encounter == EnemyEncounter.BioLeader;
        private bool BladeUser => Swordsman || Ninja || _encounter == EnemyEncounter.BladeOfficer;

        public ShanghaiEnemyVisuals(Transform root, EnemyState state)
        {
            _root = root; _role = state != null ? state.Role : EnemyRole.Rifleman;
            var view = Camera.main;
            _warningView = view != null ? view.transform : null;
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
            else { BuildInfantry(); CacheBootSkinSamples(); }
        }

        private static Material Surface(string name, Color color, float metal = 0f)
        {
            if (Materials.TryGetValue(name, out var found) && found != null) return found;
            var shader = CombatGeometry.ResolveShader(false);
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
            : Swordsman ? new Color(.64f, .70f, .76f)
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
                            float avgY = (vertices[a].y + vertices[b].y + vertices[c].y) / 3f;
                            float avgZ = (vertices[a].z + vertices[b].z + vertices[c].z) / 3f;
                            bool isUniform = sub < materials.Length && Named(materials[sub], "UniformCloth");
                            bool isLeather = sub < materials.Length && Named(materials[sub], "LeatherGear");
                            bool isBrass = sub < materials.Length && Named(materials[sub], "UniformBrass");
                            bool hat = sub < materials.Length && (Named(materials[sub], "HelmetMetal") ||
                                vertices[a].y > 1.60f && vertices[b].y > 1.60f && vertices[c].y > 1.60f &&
                                (isUniform || isLeather || isBrass));
                            // Strip military Y-straps, ammo pouches, waist belt, canteen (keep boots y < 0.36m),
                            // military haversack backpack & rolled blanket (z < -0.1135m, y > 1.05m), and belt buckle.
                            bool militaryRig = (isLeather && avgY > .36f)
                                || (isUniform && avgY > 1.05f && avgZ < -.1135f)
                                || isBrass;
                            if (hat || militaryRig) continue;
                            bool lower = sub == uniform && avgY < .96f;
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

        // Clone one named kit node, never the seven-model container. Visual-only
        // colliders are disabled immediately; gameplay proxies remain untouched.
        internal static bool TryInstantiateKit(string name, Transform parent, out Transform visual)
        {
            visual = null;
            if (VehiclesKitTemplate == null || parent == null) return false;
            var source = Find(VehiclesKitTemplate.transform, name);
            if (source == null || source.GetComponentInChildren<Renderer>(true) == null) return false;
            var go = Object.Instantiate(source.gameObject, parent, false);
            go.name = name;
            visual = go.transform;
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = false;
                t.gameObject.layer = parent.gameObject.layer;
            }
            foreach (var collider in go.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                Object.Destroy(collider);
            }
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true)) renderer.enabled = true;
            go.SetActive(true);
            if (LoggedKits.Add(name))
            {
                var filter = go.GetComponentInChildren<MeshFilter>(true);
                var renderer = go.GetComponentInChildren<MeshRenderer>(true);
                Debug.Log("[ShanghaiVR Kit] " + name + ": mesh=" +
                    (filter != null && filter.sharedMesh != null ? filter.sharedMesh.name + "/" + filter.sharedMesh.vertexCount : "null") +
                    ", renderer=" + (renderer != null && renderer.enabled ? "on" : "off") +
                    ", shader=" + (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null
                        ? renderer.sharedMaterial.shader.name : "none") +
                    ", scale=" + visual.lossyScale + ", platform=" + Application.platform);
            }
            return true;
        }

        private bool BuildImportedVehicle()
        {
            bool tank = _role == EnemyRole.Tank;
            if (!TryInstantiateKit(tank ? "Vehicle_Tank" : "Vehicle_ArmoredCar", _root, out var visual)) return false;
            foreach (var renderer in _root.GetComponentsInChildren<Renderer>(true))
                if (!renderer.transform.IsChildOf(visual)) renderer.enabled = false;
            _chassis = Anchor("VehicleChassis", _root, Vector3.zero);
            _ownedImported.Add(_chassis.gameObject);
            visual.SetParent(_chassis, false);
            _turret = Find(visual, "VehicleTurret");
            _barrel = Find(visual, "VehicleBarrel");
            // These registration points match external_vehicles_meta.json in
            // Unity metres. The kit has real separate gun/turret geometry.
            Vector3 turretPivot = tank ? new Vector3(.1349441f, 1.4879669f, .2287715f)
                : new Vector3(-.0513437f, 1.2773355f, .1772694f);
            Vector3 barrelPivot = tank ? new Vector3(.0536804f, 1.7191392f, 1.0038316f)
                : new Vector3(-.0513437f, 1.4728963f, 1.0451434f);
            Vector3 muzzle = tank ? new Vector3(.0536804f, 1.7191392f, 1.6983104f)
                : new Vector3(-.0513437f, 1.4728963f, 2.1f);
            if (_turret == null) _turret = Anchor("ImportedTurretAim", visual, turretPivot);
            if (_barrel == null) _barrel = Anchor("ImportedRecoilAssembly", _turret, barrelPivot - turretPivot);
            _barrelRest = _barrel.localPosition;
            Muzzle = Anchor("VehicleMuzzlePoint", _barrel, muzzle - barrelPivot);
            BuildWarning(_turret, muzzle - turretPivot + new Vector3(-.12f, .10f, -.06f));
            _wreck = Part("BurningEngine", _chassis, new Vector3(0f, 1.25f, -1.15f), Vector3.one * .1f,
                Surface("Ember", new Color(.9f, .19f, .025f)), PrimitiveType.Sphere);
            _wreck.gameObject.SetActive(false);
            return true;
        }

        private void BuildVehicle()
        {
            if (BuildImportedVehicle()) return;
            // Reuse the imported cast's scanned ORM/normal maps; no runtime asset or GLB is added.
            var metalSource = FindImportedMaterial("HelmetMetal");
            var gunSource = FindImportedMaterial("EnemyGunSteel") ?? metalSource;
            var leatherSource = FindImportedMaterial("LeatherGear");
            var woodSource = FindImportedMaterial("EnemyGunWood");
            // The imported soldier is never scaled into armor: hide it and use a separate chassis.
            foreach (var renderer in _root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            var body = Anchor("VehicleChassis", _root, Vector3.zero);
            _chassis = body;
            bool tank = _role == EnemyRole.Tank;
            // Authentic 1937-1940 IJA weathered 3-tone khaki-olive / earth-brown / ochre disruptive armor palette
            var armor = Scanned(metalSource, tank ? "ChiHaScannedArmor" : "ArmoredCarScannedArmor",
                tank ? new Color(.31f, .33f, .22f) : new Color(.29f, .31f, .28f), .28f, .82f);
            var camoBrown = Scanned(metalSource, "VehicleCamoBrown", new Color(.29f, .21f, .14f), .20f, .86f);
            var camoOchre = Scanned(metalSource, "VehicleCamoOchre", new Color(.44f, .37f, .22f), .18f, .84f);
            var steel = Scanned(gunSource, "VehicleMachinedSteel", new Color(.42f, .44f, .43f), .78f, .48f);
            var trackSteel = Scanned(metalSource, "VehicleTrackSteel", new Color(.21f, .23f, .21f), .68f, .80f);
            var mud = Scanned(leatherSource, "VehicleCakedMud", new Color(.27f, .22f, .15f), 0f, .96f);
            var wood = Scanned(woodSource, "VehicleToolWood", new Color(.42f, .29f, .16f), 0f, .78f);
            var hull = Anchor("SlopedHullDetails", body, Vector3.zero);
            MeshPart("ArmoredHull", hull, Vector3.zero, Vector3.one, armor, VehicleHullMesh(tank));

            // Layered front armor: sloped glacis, disruptive camo plates, bow ball-mount MG, driver hatch & periscope
            var glacis = Anchor("SlopedGlacisAssembly", hull, new Vector3(0f, 1.03f, 1.47f));
            glacis.localRotation = Quaternion.Euler(-25f, 0f, 0f);
            Part("SlopedFrontPlate", glacis, Vector3.zero, new Vector3(1.98f, .12f, .95f), armor);
            Part("GlacisCamoPatch", glacis, new Vector3(.44f, .062f, -.04f), new Vector3(.88f, .018f, .72f), camoBrown);
            Part("DriverHatch", glacis, new Vector3(-.40f, .079f, .015f), new Vector3(.56f, .045f, .43f), trackSteel);
            Part("DriverHatchRim", glacis, new Vector3(-.40f, .105f, .015f), new Vector3(.49f, .018f, .36f), steel);
            Part("DriverPeriscope", glacis, new Vector3(-.40f, .17f, .07f), new Vector3(.22f, .11f, .10f), trackSteel);
            Part("PeriscopeGlass", glacis, new Vector3(-.40f, .17f, .124f), new Vector3(.15f, .052f, .012f),
                Surface("OpticsGlass", new Color(.10f, .18f, .20f), .45f));
            if (tank)
            {
                // Iconic Type 97 Chi-Ha right-glacis 7.7mm hull machine-gun ball mount
                Part("BowMgMount", glacis, new Vector3(.48f, .10f, .12f), new Vector3(.26f, .20f, .22f), trackSteel, PrimitiveType.Sphere);
                TubeZ(glacis, "BowMgBarrel", new Vector3(.48f, .10f, .42f), .055f, .46f, steel, 10);
            }
            for (int bolt = 0; bolt < 6; bolt++)
                CylinderPart("GlacisBolt", glacis, new Vector3(-.82f + bolt * .328f, .073f, -.34f),
                    new Vector3(.042f, .010f, .042f), steel, 6);

            Part("RearEngineDeck", hull, new Vector3(0f, 1.22f, -1.17f), new Vector3(1.84f, .12f, 1.12f), trackSteel);
            for (int i = 0; i < 7; i++)
            {
                Part("EngineLouvre", hull, new Vector3(0f, 1.3f, -1.65f + i * .14f),
                    new Vector3(1.35f, .045f, .055f), Rubber);
                Part("LouvreLip", hull, new Vector3(0f, 1.323f, -1.625f + i * .14f),
                    new Vector3(1.38f, .018f, .025f), steel);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                // Overlapping bolted side armor plates with authentic disruptive IJA camouflage breakup
                for (int panel = 0; panel < 4; panel++)
                {
                    float z = -1.28f + panel * .84f;
                    var panelMat = (panel + (side > 0 ? 1 : 0)) % 3 == 0 ? camoBrown :
                        (panel + (side > 0 ? 1 : 0)) % 3 == 1 ? armor : camoOchre;
                    Part("SideArmorPanel", hull, new Vector3(side * 1.035f, .83f, z),
                        new Vector3(.045f, .43f, .78f), panelMat);
                    Part("PanelSeam", hull, new Vector3(side * 1.061f, .83f, z + .385f),
                        new Vector3(.012f, .39f, .018f), trackSteel);
                }
                Part("Fender", hull, new Vector3(side * 1.13f, 1.02f, 0f), new Vector3(.52f, .1f, 3.95f), armor);
                Part("FenderStowageBox", hull, new Vector3(side * 1.16f, 1.19f, -.55f),
                    new Vector3(.34f, .26f, .88f), side > 0 ? camoBrown : trackSteel);
                Part("FenderStowageLatch", hull, new Vector3(side * 1.34f, 1.20f, -.55f),
                    new Vector3(.02f, .10f, .08f), steel);
                Part("FenderRolledEdge", hull, new Vector3(side * 1.37f, .985f, 0f),
                    new Vector3(.035f, .10f, 3.91f), trackSteel);
                for (int bolt = 0; bolt < 8; bolt++)
                {
                    CylinderPart("HullRivet", hull, new Vector3(side * 1.066f, 1.02f, -1.55f + bolt * .44f),
                        new Vector3(.05f, .013f, .05f), steel, 6).localRotation = Quaternion.Euler(0f, 0f, 90f);
                    CylinderPart("LowerHullRivet", hull, new Vector3(side * 1.065f, .64f, -1.55f + bolt * .44f),
                        new Vector3(.042f, .012f, .042f), trackSteel, 6).localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
                Part("HeadlampHousing", hull, new Vector3(side * .79f, 1.1f, 1.87f), new Vector3(.23f, .23f, .14f), trackSteel);
                Part("HeadlampVisor", hull, new Vector3(side * .79f, 1.22f, 1.91f), new Vector3(.27f, .035f, .18f), armor);
                Part("HeadlampGlass", hull, new Vector3(side * .79f, 1.1f, 1.95f), new Vector3(.16f, .16f, .025f),
                    Surface("LampGlass", new Color(.75f, .68f, .42f), .25f));
                for (int clump = 0; clump < 5; clump++)
                {
                    var dirt = Part("LowerHullMud", hull, new Vector3(side * 1.07f, .50f + (clump % 2) * .09f, -1.40f + clump * .68f),
                        new Vector3(.025f, .12f + (clump % 3) * .035f, .29f), mud);
                    dirt.localRotation = Quaternion.Euler(0f, 0f, side * (8f + clump * 3f));
                }

                if (tank)
                {
                    var track = Anchor("ContinuousTrackAssembly", body, new Vector3(side * 1.16f, .44f, 0f));
                    MeshPart("ContinuousTrack", track, Vector3.zero, Vector3.one, trackSteel, TrackBeltMesh());
                    const int shoes = 36;
                    float perimeter = TrackPerimeter();
                    for (int shoe = 0; shoe < shoes; shoe++)
                    {
                        TrackSample(shoe * perimeter / shoes, out Vector3 point, out Vector3 normal, out Vector3 tangent);
                        var link = Part("TrackShoe", track, point + normal * .025f, new Vector3(.46f, .05f, .20f), trackSteel);
                        link.localRotation = Quaternion.LookRotation(tangent, normal);
                        var tooth = Part("TrackGuideTooth", track, point - normal * .055f, new Vector3(.075f, .075f, .10f), steel);
                        tooth.localRotation = link.localRotation;
                        if (shoe % 3 == 0)
                        {
                            var pin = CylinderPart("TrackHingePin", track, point + normal * .048f,
                                new Vector3(.038f, .225f, .038f), steel, 6);
                            pin.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        }
                    }
                    for (int roller = 0; roller < 3; roller++)
                        CylinderPart("ReturnRoller", track, new Vector3(0f, .28f, -.90f + roller * .90f),
                            new Vector3(.19f, .10f, .19f), trackSteel, 12).localRotation = Quaternion.Euler(0f, 0f, 90f);
                    for (int patch = 0; patch < 4; patch++)
                    {
                        var dirt = Part("TrackMud", track, new Vector3(side * .20f, -.37f + (patch % 2) * .73f, -1.10f + patch * .70f),
                            new Vector3(.08f, .045f, .31f), mud);
                        dirt.localRotation = Quaternion.Euler(0f, patch * 9f, 0f);
                    }
                    CollapseVisuals(track, side < 0 ? "Left continuous track" : "Right continuous track");
                    for (int wheel = 0; wheel < 6; wheel++)
                        BuildRoadWheel(body, side, -1.35f + wheel * .54f, .265f, true, steel, trackSteel);
                    BuildRoadWheel(body, side, -1.58f, .33f, true, steel, trackSteel, .44f);
                    BuildRoadWheel(body, side, 1.58f, .34f, true, steel, trackSteel, .44f);
                }
                else
                {
                    for (int wheel = 0; wheel < 3; wheel++)
                    {
                        float z = -1.36f + wheel * 1.36f;
                        BuildRoadWheel(body, side, z, .44f, false, steel, trackSteel);
                        Part("WheelMudguard", hull, new Vector3(side * 1.14f, .94f, z), new Vector3(.48f, .07f, .92f), armor);
                    }
                }
            }

            // Tow fittings, pioneer tools, exhaust and stowage occupy the existing hull envelope.
            Part("FrontTowBar", hull, new Vector3(0f, .48f, 1.88f), new Vector3(1.82f, .10f, .12f), trackSteel);
            for (int side = -1; side <= 1; side += 2)
            {
                CylinderPart("ExhaustOutlet", hull, new Vector3(side * .61f, .72f, -1.87f),
                    new Vector3(.13f, .10f, .13f), trackSteel, 12).localRotation = Quaternion.Euler(90f, 0f, 0f);
                CylinderPart("ExhaustBore", hull, new Vector3(side * .61f, .72f, -1.955f),
                    new Vector3(.09f, .012f, .09f), Rubber, 12).localRotation = Quaternion.Euler(90f, 0f, 0f);
                CylinderPart("ExhaustMuffler", hull, new Vector3(side * .82f, 1.18f, -1.43f),
                    new Vector3(.16f, .27f, .16f), trackSteel, 12);
                for (int band = 0; band < 3; band++)
                    CylinderPart("MufflerBand", hull, new Vector3(side * .82f, .99f + band * .18f, -1.43f),
                        new Vector3(.18f, .018f, .18f), steel, 12);
            }
            RodBetween(hull, "PioneerPryBar", new Vector3(-.66f, 1.32f, -.98f), new Vector3(.56f, 1.32f, -.58f), .035f, steel);
            RodBetween(hull, "ShovelHandle", new Vector3(-.63f, 1.34f, -1.52f), new Vector3(.43f, 1.34f, -1.13f), .045f, wood);
            Part("ShovelBlade", hull, new Vector3(.53f, 1.34f, -1.10f), new Vector3(.25f, .025f, .29f), trackSteel)
                .localRotation = Quaternion.Euler(0f, -68f, 0f);
            Part("ToolStrap", hull, new Vector3(-.15f, 1.37f, -1.30f), new Vector3(.07f, .025f, .40f), Leather)
                .localRotation = Quaternion.Euler(0f, -70f, 0f);
            if (!tank)
            {
                var spare = CylinderPart("RearSpareTyre", hull, new Vector3(0f, .87f, -1.84f),
                    new Vector3(.65f, .10f, .65f), Rubber, 16);
                spare.localRotation = Quaternion.Euler(90f, 0f, 0f);
                CylinderPart("SpareWheelHub", hull, new Vector3(0f, .87f, -1.95f),
                    new Vector3(.29f, .025f, .29f), steel, 12).localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            else
            {
                for (int link = 0; link < 5; link++)
                    Part("SpareTrackLink", hull, new Vector3(-.52f + link * .26f, .79f, 1.86f),
                        new Vector3(.22f, .07f, .12f), trackSteel);
            }
            CollapseVisuals(hull, tank ? "Chi-Ha hull and fittings" : "Armored car hull and fittings");

            _turret = Anchor("RotatingTurret", body, new Vector3(0f, 1.5f, .08f));
            var turretDetail = Anchor("TurretStaticDetails", _turret, Vector3.zero);
            MeshPart("TurretArmor", turretDetail, Vector3.zero, Vector3.one, armor, VehicleTurretMesh(tank));
            CylinderPart("CommanderCupola", turretDetail, new Vector3(0f, .31f, -.13f),
                new Vector3(tank ? .58f : .52f, .08f, tank ? .58f : .52f), trackSteel, 12);
            CylinderPart("CommanderHatch", turretDetail, new Vector3(0f, .40f, -.13f),
                new Vector3(.65f, .06f, .65f), steel, 12);
            Part("HatchHinge", turretDetail, new Vector3(0f, .44f, -.37f), new Vector3(.24f, .025f, .06f), trackSteel);
            RodBetween(turretDetail, "HatchHandle", new Vector3(-.10f, .445f, -.08f), new Vector3(.10f, .445f, -.08f), .025f, trackSteel);
            Part("ViewSlit", turretDetail, new Vector3(.4f, .04f, .736f), new Vector3(.36f, .07f, .035f), Rubber);
            Part("ViewSlitVisor", turretDetail, new Vector3(.4f, .105f, .75f), new Vector3(.43f, .055f, .10f), trackSteel);
            Part("TurretPeriscope", turretDetail, new Vector3(-.30f, .34f, .20f), new Vector3(.15f, .12f, .15f), trackSteel);
            for (int side = -1; side <= 1; side += 2)
            {
                Part("TurretCheekPlate", turretDetail, new Vector3(side * (tank ? .72f : .61f), -.05f, .17f),
                    new Vector3(.055f, .36f, .50f), side > 0 ? camoBrown : camoOchre).localRotation = Quaternion.Euler(0f, side * 8f, 0f);
                for (int rivet = 0; rivet < 4; rivet++)
                    CylinderPart("TurretRivet", turretDetail, new Vector3(side * (tank ? .77f : .65f), -.19f + rivet * .12f, -.22f),
                        new Vector3(.042f, .010f, .042f), steel, 6).localRotation = Quaternion.Euler(0f, 0f, 90f);
                RodBetween(turretDetail, "TurretLiftingEye", new Vector3(side * .48f, .20f, -.54f),
                    new Vector3(side * .48f, .30f, -.54f), .025f, trackSteel);
            }
            if (tank)
            {
                // Iconic Type 97 Chi-Ha horseshoe radio handrail antenna wrapping the turret crown
                const int railSegs = 10;
                Vector3 prevRail = Vector3.zero;
                for (int r = 0; r <= railSegs; r++)
                {
                    float a = Mathf.Lerp(-Mathf.PI * 0.72f, Mathf.PI * 0.72f, r / (float)railSegs);
                    Vector3 pt = new Vector3(Mathf.Sin(a) * .92f, .38f, -Mathf.Cos(a) * .88f - .04f);
                    if (r > 0) RodBetween(turretDetail, "ChiHaRadioRail", prevRail, pt, .028f, trackSteel);
                    if (r % 2 == 0)
                    {
                        Vector3 basePt = new Vector3(Mathf.Sin(a) * .72f, .22f, -Mathf.Cos(a) * .68f - .04f);
                        RodBetween(turretDetail, "RadioRailBracket", basePt, pt, .024f, steel);
                    }
                    prevRail = pt;
                }
            }
            CollapseVisuals(turretDetail, tank ? "Chi-Ha faceted turret" : "Armored car octagonal turret");

            _barrel = Anchor("RecoilAssembly", _turret, new Vector3(0f, -.04f, .67f));
            _barrelRest = _barrel.localPosition;
            var barrelDetail = Anchor("GunStaticDetails", _barrel, Vector3.zero);
            Part("ArmoredMantletShield", barrelDetail, new Vector3(0f, 0f, .04f),
                new Vector3(tank ? .64f : .36f, tank ? .34f : .22f, .16f), camoBrown);
            TubeZ(barrelDetail, "GunMantlet", new Vector3(0f, 0f, .08f), tank ? .26f : .16f, tank ? .32f : .20f, trackSteel, 16);
            TubeZ(barrelDetail, tank ? "TankCannon" : "VehicleMachineGun",
                new Vector3(0f, 0f, tank ? 1.02f : .65f), tank ? .18f : .10f, tank ? 2.04f : 1.30f, steel, 16);
            TubeZ(barrelDetail, "BarrelReinforcement", new Vector3(0f, 0f, tank ? .36f : .20f),
                tank ? .26f : .15f, tank ? .58f : .24f, trackSteel, 16);
            if (tank)
            {
                // Under-barrel hydraulic recoil recuperator + soot-darkened muzzle ring
                TubeZ(barrelDetail, "RecoilRecuperator", new Vector3(0f, -.14f, .44f), .12f, .72f, trackSteel, 12);
                TubeZ(barrelDetail, "CannonMuzzleCollar", new Vector3(0f, 0f, 1.96f), .225f, .18f, trackSteel, 16);
                Part("CannonSight", barrelDetail, new Vector3(.15f, .14f, .26f), new Vector3(.045f, .16f, .12f), steel);
            }
            else
            {
                TubeZ(barrelDetail, "MachineGunCoolingJacket", new Vector3(0f, 0f, .47f), .145f, .67f, trackSteel, 12);
                for (int ring = 0; ring < 7; ring++)
                    TubeZ(barrelDetail, "CoolingRing", new Vector3(0f, 0f, .20f + ring * .095f), .165f, .025f, steel, 12);
                Part("MachineGunFrontSight", barrelDetail, new Vector3(0f, .095f, 1.16f), new Vector3(.025f, .10f, .025f), steel);
            }
            CollapseVisuals(barrelDetail, tank ? "57mm cannon" : "Turret machine gun");
            Muzzle = Anchor("VehicleMuzzlePoint", _barrel, new Vector3(0f, 0f, tank ? 2.08f : 1.34f));
            Part("MuzzleBore", Muzzle, Vector3.zero, new Vector3(tank ? .17f : .08f, tank ? .17f : .08f, .035f), Rubber);
            BuildWarning(_turret, new Vector3(-.45f, .08f, .78f));
            _wreck = Part("BurningEngine", body, new Vector3(0f, 1.45f, -1f), Vector3.one * .1f,
                Surface("Ember", new Color(.9f, .19f, .025f)), PrimitiveType.Sphere);
            _wreck.gameObject.SetActive(false);
        }

        private Material FindImportedMaterial(string suffix)
        {
            foreach (var renderer in _root.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (Named(material, suffix)) return material;
            return null;
        }

        private static Material Scanned(Material source, string name, Color color, float metallic, float roughness)
        {
            var material = CastSurface(source, name, color);
            if (material.HasProperty("metallicFactor")) material.SetFloat("metallicFactor", metallic);
            if (material.HasProperty("roughnessFactor")) material.SetFloat("roughnessFactor", roughness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 1f - roughness);
            return material;
        }

        private Transform MeshPart(string name, Transform parent, Vector3 position, Vector3 scale, Material material, Mesh mesh)
        {
            var go = new GameObject(name);
            go.layer = _root.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        private Transform CylinderPart(string name, Transform parent, Vector3 position, Vector3 scale,
            Material material, int segments = 12)
        {
            return MeshPart(name, parent, position, scale, material, CylinderMesh(segments));
        }

        private Transform TubeZ(Transform parent, string name, Vector3 position, float diameter, float length,
            Material material, int segments = 12)
        {
            var tube = CylinderPart(name, parent, position, new Vector3(diameter, length * .5f, diameter), material, segments);
            tube.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return tube;
        }

        private Transform RodBetween(Transform parent, string name, Vector3 from, Vector3 to, float diameter, Material material)
        {
            Vector3 delta = to - from;
            var rod = CylinderPart(name, parent, (from + to) * .5f,
                new Vector3(diameter, Mathf.Max(.001f, delta.magnitude) * .5f, diameter), material, 8);
            if (delta.sqrMagnitude > .000001f) rod.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
            return rod;
        }

        // Merge only decorative descendants. Animated anchors are always their parents, never collapsed.
        private void CollapseVisuals(Transform root, string name)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var order = new List<Material>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || renderer.sharedMaterials.Length != 1 || renderer.sharedMaterial == null) continue;
                Material material = renderer.sharedMaterial;
                if (!groups.TryGetValue(material, out var instances))
                {
                    instances = new List<CombineInstance>(); groups.Add(material, instances); order.Add(material);
                }
                instances.Add(new CombineInstance
                {
                    mesh = filter.sharedMesh,
                    transform = root.worldToLocalMatrix * filter.transform.localToWorldMatrix,
                    subMeshIndex = 0
                });
            }
            var oldChildren = new List<GameObject>();
            foreach (Transform child in root) oldChildren.Add(child.gameObject);
            foreach (var child in oldChildren)
            {
                child.SetActive(false);
                Object.Destroy(child);
            }
            foreach (var material in order)
            {
                var mesh = new Mesh { name = name + " - " + material.name };
                _ownedMeshes.Add(mesh);
                mesh.CombineMeshes(groups[material].ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject(name + " / " + material.name);
                go.layer = root.gameObject.layer;
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.receiveShadows = true;
            }
        }

        private static Mesh CachedDetail(string key, System.Func<Mesh> build)
        {
            if (DetailMeshes.TryGetValue(key, out var mesh) && mesh != null) return mesh;
            mesh = build(); DetailMeshes[key] = mesh; return mesh;
        }

        private static Mesh CylinderMesh(int segments)
        {
            return CachedDetail("Cylinder_" + segments, () =>
            {
                var vertices = new List<Vector3>(); var normals = new List<Vector3>();
                var uvs = new List<Vector2>(); var triangles = new List<int>();
                for (int i = 0; i < segments; i++)
                {
                    float a = i * Mathf.PI * 2f / segments, b = (i + 1) * Mathf.PI * 2f / segments;
                    var lowA = new Vector3(Mathf.Cos(a) * .5f, -1f, Mathf.Sin(a) * .5f);
                    var lowB = new Vector3(Mathf.Cos(b) * .5f, -1f, Mathf.Sin(b) * .5f);
                    var highA = lowA + Vector3.up * 2f; var highB = lowB + Vector3.up * 2f;
                    float middle = (a + b) * .5f;
                    AddQuad(vertices, normals, uvs, triangles, lowA, highA, highB, lowB,
                        new Vector3(Mathf.Cos(middle), 0f, Mathf.Sin(middle)));
                    AddTriangle(vertices, normals, uvs, triangles, Vector3.up, highB, highA, Vector3.up);
                    AddTriangle(vertices, normals, uvs, triangles, Vector3.down, lowA, lowB, Vector3.down);
                }
                return FinishDetail("Faceted cylinder " + segments, vertices, normals, uvs, triangles);
            });
        }

        private static Mesh VehicleHullMesh(bool tank)
        {
            return CachedDetail(tank ? "ChiHaSlopedHull" : "ArmoredCarSlopedHull", () =>
            {
                float top = tank ? .74f : .80f;
                var rear = new[]
                {
                    new Vector3(-.86f, .41f, -1.62f), new Vector3(.86f, .41f, -1.62f),
                    new Vector3(1.025f, .65f, -1.85f), new Vector3(1.025f, .91f, -1.85f),
                    new Vector3(top, 1.19f, -1.55f), new Vector3(-top, 1.19f, -1.55f),
                    new Vector3(-1.025f, .91f, -1.85f), new Vector3(-1.025f, .65f, -1.85f)
                };
                var front = new[]
                {
                    new Vector3(-.86f, .41f, 1.55f), new Vector3(.86f, .41f, 1.55f),
                    new Vector3(1.025f, .65f, 1.85f), new Vector3(1.025f, .91f, 1.85f),
                    new Vector3(top, 1.19f, 1.33f), new Vector3(-top, 1.19f, 1.33f),
                    new Vector3(-1.025f, .91f, 1.85f), new Vector3(-1.025f, .65f, 1.85f)
                };
                return LoftMesh(tank ? "Type 97 riveted sloped hull" : "Six wheel armored car sloped hull", rear, front, new Vector3(0f, .8f, 0f));
            });
        }

        private static Mesh VehicleTurretMesh(bool tank)
        {
            return CachedDetail(tank ? "ChiHaFacetedTurret" : "ArmoredCarFacetedTurret", () =>
            {
                float width = tank ? 1f : .84f;
                var lower = new[]
                {
                    new Vector3(-.48f * width, -.325f, -.725f), new Vector3(.48f * width, -.325f, -.725f),
                    new Vector3(.775f * width, -.325f, -.38f), new Vector3(.775f * width, -.325f, .32f),
                    new Vector3(.46f * width, -.325f, .725f), new Vector3(-.46f * width, -.325f, .725f),
                    new Vector3(-.775f * width, -.325f, .32f), new Vector3(-.775f * width, -.325f, -.38f)
                };
                var upper = new[]
                {
                    new Vector3(-.40f * width, .325f, -.61f), new Vector3(.40f * width, .325f, -.61f),
                    new Vector3(.64f * width, .325f, -.34f), new Vector3(.64f * width, .325f, .26f),
                    new Vector3(.37f * width, .325f, .61f), new Vector3(-.37f * width, .325f, .61f),
                    new Vector3(-.64f * width, .325f, .26f), new Vector3(-.64f * width, .325f, -.34f)
                };
                return LoftMesh(tank ? "Type 97 octagonal turret" : "Armored car sloped turret", lower, upper, Vector3.zero);
            });
        }

        private static Mesh LoftMesh(string name, Vector3[] rear, Vector3[] front, Vector3 center)
        {
            var vertices = new List<Vector3>(); var normals = new List<Vector3>();
            var uvs = new List<Vector2>(); var triangles = new List<int>();
            Vector3 rearCenter = Average(rear), frontCenter = Average(front);
            for (int i = 0; i < rear.Length; i++)
            {
                int next = (i + 1) % rear.Length;
                Vector3 faceCenter = (rear[i] + rear[next] + front[next] + front[i]) * .25f;
                AddQuad(vertices, normals, uvs, triangles, rear[i], rear[next], front[next], front[i], faceCenter - center);
                AddTriangle(vertices, normals, uvs, triangles, rearCenter, rear[next], rear[i], rearCenter - center);
                AddTriangle(vertices, normals, uvs, triangles, frontCenter, front[i], front[next], frontCenter - center);
            }
            return FinishDetail(name, vertices, normals, uvs, triangles);
        }

        private static Vector3 Average(Vector3[] points)
        {
            Vector3 sum = Vector3.zero;
            foreach (var point in points) sum += point;
            return sum / points.Length;
        }

        private static float TrackPerimeter() => 6.2f + Mathf.PI * .75f;

        private static void TrackSample(float distance, out Vector3 point, out Vector3 normal, out Vector3 tangent)
        {
            const float straight = 3.1f, radius = .375f, centerZ = 1.55f;
            float arc = Mathf.PI * radius;
            distance = Mathf.Repeat(distance, TrackPerimeter());
            if (distance < straight)
            {
                point = new Vector3(0f, radius, -centerZ + distance); normal = Vector3.up; tangent = Vector3.forward;
            }
            else if ((distance -= straight) < arc)
            {
                float a = distance / radius;
                point = new Vector3(0f, Mathf.Cos(a) * radius, centerZ + Mathf.Sin(a) * radius);
                normal = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                tangent = new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a));
            }
            else if ((distance -= arc) < straight)
            {
                point = new Vector3(0f, -radius, centerZ - distance); normal = Vector3.down; tangent = Vector3.back;
            }
            else
            {
                float a = (distance - straight) / radius;
                point = new Vector3(0f, -Mathf.Cos(a) * radius, -centerZ - Mathf.Sin(a) * radius);
                normal = new Vector3(0f, -Mathf.Cos(a), -Mathf.Sin(a));
                tangent = new Vector3(0f, Mathf.Sin(a), -Mathf.Cos(a));
            }
        }

        private static Mesh TrackBeltMesh()
        {
            return CachedDetail("ContinuousTrackBelt", () =>
            {
                const int count = 36; const float halfWidth = .21f;
                var outerL = new Vector3[count]; var outerR = new Vector3[count];
                var innerL = new Vector3[count]; var innerR = new Vector3[count]; var normalsOut = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    TrackSample(i * TrackPerimeter() / count, out Vector3 point, out Vector3 normal, out _);
                    Vector3 inner = point - normal * .055f;
                    outerL[i] = point + Vector3.left * halfWidth; outerR[i] = point + Vector3.right * halfWidth;
                    innerL[i] = inner + Vector3.left * halfWidth; innerR[i] = inner + Vector3.right * halfWidth;
                    normalsOut[i] = normal;
                }
                var vertices = new List<Vector3>(); var normals = new List<Vector3>();
                var uvs = new List<Vector2>(); var triangles = new List<int>();
                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    Vector3 outward = (normalsOut[i] + normalsOut[next]).normalized;
                    AddQuad(vertices, normals, uvs, triangles, outerL[i], outerL[next], outerR[next], outerR[i], outward);
                    AddQuad(vertices, normals, uvs, triangles, innerL[i], innerR[i], innerR[next], innerL[next], -outward);
                    AddQuad(vertices, normals, uvs, triangles, outerL[i], innerL[i], innerL[next], outerL[next], Vector3.left);
                    AddQuad(vertices, normals, uvs, triangles, outerR[i], outerR[next], innerR[next], innerR[i], Vector3.right);
                }
                return FinishDetail("Closed continuous track belt", vertices, normals, uvs, triangles);
            });
        }

        private void BuildRoadWheel(Transform body, int side, float z, float radius, bool tank,
            Material steel, Material darkSteel, float height = -1f)
        {
            float centerY = height >= 0f ? height : tank ? .39f : .46f;
            float width = tank ? .14f : .17f;
            float wheelPlane = tank && radius > .30f ? 1.08f : 1.22f;
            var wheel = Anchor("RoadWheel", body, new Vector3(side * wheelPlane, centerY, z));
            wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
            var details = Anchor("WheelDetails", wheel, Vector3.zero);
            var wheelMetal = tank ? darkSteel : steel;
            CylinderPart(tank ? "RubberRoadWheelRim" : "TyreCarcass", details, Vector3.zero,
                new Vector3(radius * 2f, width * .5f, radius * 2f), Rubber, 16);
            CylinderPart("PressedWheelDisc", details, Vector3.zero,
                new Vector3(radius * 1.40f, (width + .022f) * .5f, radius * 1.40f), wheelMetal, 16);
            float outer = -side * (width * .5f + .019f);
            CylinderPart("WheelHub", details, new Vector3(0f, outer, 0f),
                new Vector3(radius * .44f, .032f, radius * .44f), wheelMetal, 12);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f;
                var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                CylinderPart("WheelLighteningHole", details, radial * (radius * .43f) + Vector3.up * outer,
                    new Vector3(radius * .14f, .003f, radius * .14f), Rubber, 8);
                if (!tank)
                {
                    var spoke = Part("WheelSpoke", details, radial * (radius * .35f) + Vector3.up * outer,
                        new Vector3(radius * .52f, .018f, .035f), wheelMetal);
                    spoke.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                }
            }
            if (!tank)
            {
                for (int tread = 0; tread < 12; tread++)
                {
                    float a = tread * Mathf.PI * 2f / 12f;
                    var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var block = Part("TyreTread", details, radial * (radius - .004f),
                        new Vector3(.035f, width * .94f, .11f), Rubber);
                    block.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                }
            }
            else if (radius > .30f && z > 0f)
            {
                for (int tooth = 0; tooth < 12; tooth++)
                {
                    float a = tooth * Mathf.PI * 2f / 12f;
                    var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var block = Part("DriveSprocketTooth", details, radial * (radius + .018f),
                        new Vector3(.065f, width * .85f, .075f), wheelMetal);
                    block.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                }
            }
            CollapseVisuals(details, tank ? "Chi-Ha road wheel" : "Armored car tyre and hub");
            _wheels.Add(wheel);
        }

        private static void AddQuad(List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(normal, outward) < 0f)
            {
                var swap = b; b = d; d = swap; normal = -normal;
            }
            int index = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            for (int i = 0; i < 4; i++) normals.Add(normal);
            uvs.Add(new Vector2(a.x + a.z * .23f, a.y + a.z * .41f));
            uvs.Add(new Vector2(b.x + b.z * .23f, b.y + b.z * .41f));
            uvs.Add(new Vector2(c.x + c.z * .23f, c.y + c.z * .41f));
            uvs.Add(new Vector2(d.x + d.z * .23f, d.y + d.z * .41f));
            triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
            triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 3);
        }

        private static void AddTriangle(List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(normal, outward) < 0f) { var swap = b; b = c; c = swap; normal = -normal; }
            int index = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            normals.Add(normal); normals.Add(normal); normals.Add(normal);
            uvs.Add(new Vector2(a.x + a.z * .23f, a.y + a.z * .41f));
            uvs.Add(new Vector2(b.x + b.z * .23f, b.y + b.z * .41f));
            uvs.Add(new Vector2(c.x + c.z * .23f, c.y + c.z * .41f));
            triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
        }

        private static Mesh FinishDetail(string name, List<Vector3> vertices, List<Vector3> normals,
            List<Vector2> uvs, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private bool BuildWeapon(Transform mount, bool blade, bool secondary = false)
        {
            if (!TryInstantiateKit(blade ? "Enemy_Katana" : "Enemy_Arisaka", mount, out var visual)) return false;
            _ownedImported.Add(visual.gameObject);
            // Keep the existing WeaponMount/palm registration and its mocap
            // hierarchy; hide old meshes only AFTER a usable clone exists.
            if (!secondary)
            {
                if (blade)
                {
                    // Seat the imported hilt in the right palm, using the procedural katana registration, instead of
                    // leaving the blade crossing the forearm at the old mount.
                    var palm = Find(_root, "Hand_R");
                    if (palm != null)
                    {
                        visual.SetParent(palm, false);
                        visual.localPosition = new Vector3(.03f, -.02f, .02f);
                        visual.localRotation = Quaternion.Euler(-16f, -10f, 0f);
                    }
                }
                foreach (var renderer in mount.GetComponentsInChildren<Renderer>(true))
                    if (!renderer.transform.IsChildOf(visual)) renderer.enabled = false;
            }
            if (secondary)
            {
                visual.localPosition = new Vector3(-.03f, -.02f, .02f);
                visual.localRotation = Quaternion.Euler(-14f, 10f, 0f);
                visual.localScale = Vector3.one * .64f;
            }
            else
            {
                Vector3 tip = blade ? new Vector3(0f, .0858601f, .9196060f)
                    : new Vector3(.0011357f, .0556966f, .8026253f);
                Muzzle = Anchor("ImportedWeaponMuzzle", visual, tip);
            }
            return true;
        }

        // Guaranteed visible infantry rifle for headsets, built from the same primitives as the rest of the
        // enemy body. It keeps the imported clone for its muzzle anchor but hides that clone's meshes.
        private void BuildProceduralRifle(Transform mount)
        {
            foreach (var renderer in mount.GetComponentsInChildren<Renderer>(true))
                if (renderer.transform.IsChildOf(mount.Find("Enemy_Arisaka"))) renderer.enabled = false;
            var wood = Scanned(FindImportedMaterial("EnemyGunWood") ?? FindImportedMaterial("UniformCloth"),
                "ProceduralRifleWood", new Color(.42f, .29f, .16f), 0f, .78f);
            var steel = Scanned(FindImportedMaterial("EnemyGunSteel") ?? FindImportedMaterial("HelmetMetal"),
                "ProceduralRifleSteel", new Color(.30f, .32f, .33f), .72f, .38f);
            var rifle = Anchor("ProceduralArisaka", mount, Vector3.zero);
            Part("RifleButt", rifle, new Vector3(0f, -.028f, -.235f), new Vector3(.046f, .105f, .25f), wood)
                .localRotation = Quaternion.Euler(-4f, 0f, 0f);
            Part("RifleForeEnd", rifle, new Vector3(0f, .004f, .26f), new Vector3(.052f, .058f, .47f), wood);
            Part("RifleReceiver", rifle, new Vector3(0f, .042f, .015f), new Vector3(.04f, .05f, .21f), steel);
            TubeZ(rifle, "RifleBarrel", new Vector3(0f, .052f, .615f), .017f, .39f, steel);
            Part("RifleFrontSight", rifle, new Vector3(0f, .074f, .74f), new Vector3(.006f, .03f, .008f), steel);
            Part("RifleBolt", rifle, new Vector3(.03f, .04f, .01f), new Vector3(.032f, .012f, .012f), steel);
            CollapseVisuals(rifle, "Procedural Arisaka");
        }

        private void BuildInfantry()
        {
            var chest = Find(_root, "Chest") ?? _root;
            var head = Find(_root, "Head") ?? _root;
            var hand = Find(_root, "Hand_R") ?? chest;
            var weapon = Find(_root, "WeaponMount");
            Muzzle = Find(_root, "MuzzlePoint");
            DressImportedBody(out var cloth, out var skin);
            bool dedicatedSculpt = cloth == null;
            var eliteSteel = Scanned(FindImportedMaterial("EnemyGunSteel") ?? FindImportedMaterial("HelmetMetal"),
                "EliteMachinedSteel", new Color(.62f, .66f, .65f), .84f, .40f);
            var eliteBrass = Scanned(FindImportedMaterial("UniformBrass"), "EliteAgedBrass", new Color(.68f, .49f, .19f), .76f, .46f);
            var eliteLeather = Scanned(FindImportedMaterial("LeatherGear"), "EliteLeatherGear", new Color(.30f, .21f, .14f), 0f, .72f);
            var polishedBlade = Scanned(FindImportedMaterial("EnemyGunSteel"), "PolishedBlade", new Color(.84f, .88f, .92f), .94f, .18f);

            if (!dedicatedSculpt)
            {
                var coat = BladeUser ? CastSurface(cloth, Ninja ? "NinjaCoat" + _encounter :
                    Swordsman ? "SwordsmanCoat" : "OfficerCoat" + _encounter, CoatColor) : Cloth;
                if (Swordsman && _encounter == EnemyEncounter.SwordMaster)
                    BuildSwordMasterLayers(chest, head, coat, cloth, eliteBrass);
                if (Bio) BuildBioEquipment(chest, head, cloth, skin, eliteSteel, eliteBrass);
                if (!BladeUser && !Bio && (_role == EnemyRole.Officer || _role == EnemyRole.Boss))
                    BuildOfficerDetails(chest, head, cloth, eliteBrass, eliteLeather);
                if (Ninja) BuildNinjaLayers(chest, head, coat, cloth, eliteSteel, eliteBrass);
            }

            bool externalRifle = !BladeUser && !Bio && _role != EnemyRole.Suicide &&
                _encounter != EnemyEncounter.Hasegawa && BuildWeapon(weapon ?? hand, false);
            if (externalRifle && PreferProceduralRifle) BuildProceduralRifle(weapon ?? hand);
            // Sleek receiver-mounted optical scope for Snipers (seated directly on top of Arisaka receiver).
            if (_role == EnemyRole.Sniper && weapon != null)
            {
                float scopeY = externalRifle ? .112f : .058f;
                CylinderPart("OpticalScope", weapon, new Vector3(0f, scopeY, .14f),
                    new Vector3(.026f, .11f, .026f), eliteSteel, 12).localRotation = Quaternion.Euler(90f, 0f, 0f);
                Part("ScopeMountFront", weapon, new Vector3(0f, scopeY - .016f, .20f), new Vector3(.018f, .024f, .014f), eliteSteel);
                Part("ScopeMountRear", weapon, new Vector3(0f, scopeY - .016f, .08f), new Vector3(.018f, .024f, .014f), eliteSteel);
                CylinderPart("ScopeLens", weapon, new Vector3(0f, scopeY, .252f),
                    new Vector3(.022f, .005f, .022f), Surface("ScopeGlass", new Color(.14f, .26f, .30f), .65f), 12)
                    .localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            if (BladeUser || Bio || _role == EnemyRole.Suicide)
            {
                if (weapon != null) foreach (var renderer in weapon.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                bool externalBlade = false;
                if (BladeUser)
                {
                    externalBlade = BuildWeapon(weapon ?? hand, true);
                    if (!externalBlade) BuildBladeWeapon(hand, false, polishedBlade, eliteLeather, eliteBrass);
                    if (_encounter == EnemyEncounter.SwordMaster)
                    {
                        var offhand = Find(_root, "Hand_L") ?? chest;
                        if (!BuildWeapon(offhand, true, true)) BuildBladeWeapon(offhand, true, polishedBlade, eliteLeather, eliteBrass);
                    }
                }
                if (!externalBlade) Muzzle = Anchor("RoleAttackOrigin", hand, new Vector3(0f, 0f, .18f));
            }
            if (_encounter == EnemyEncounter.Hasegawa && weapon != null)
            {
                foreach (var renderer in weapon.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                BuildDuelPistol(hand, eliteSteel, eliteLeather, eliteBrass);
            }
            // Scope optics and muzzle telegraphs stay on the original weapon hierarchy.
            bool scope = _role == EnemyRole.Sniper && weapon != null;
            Transform glintParent = scope ? weapon : !BladeUser && Muzzle != null ? Muzzle : hand;
            BuildWarning(glintParent, scope ? new Vector3(0f, externalRifle ? .112f : .058f, .265f) : new Vector3(0f, 0f, .018f));
            if (_role == EnemyRole.Officer) BuildOfficerRallyCue(head, new Vector3(0f, 0.36f, 0f));
        }

        private void BuildSwordMasterLayers(Transform chest, Transform head, Material coat, Material cloth, Material brass)
        {
            var trim = CastSurface(cloth, "SwordMasterIndigoTrim", new Color(.17f, .21f, .25f));
            var mask = Anchor("SwordMasterMaskLayers", head, Vector3.zero);
            Part("DuelistFaceWrap", mask, new Vector3(0f, -.045f, .135f), new Vector3(.225f, .105f, .045f), coat);
            Part("DuelistBrowBand", mask, new Vector3(0f, .09f, .105f), new Vector3(.235f, .035f, .065f), trim);
            for (int side = -1; side <= 1; side += 2)
                Part("FaceWrapFold", mask, new Vector3(side * .065f, -.045f, .162f), new Vector3(.018f, .09f, .012f), trim)
                    .localRotation = Quaternion.Euler(0f, 0f, side * 12f);
            CollapseVisuals(mask, "Sword master wrapped menpo");

            var layers = Anchor("SwordMasterDoubleLayerDress", chest, Vector3.zero);
            for (int side = -1; side <= 1; side += 2)
            {
                Part("IndigoLapelBinding", layers, new Vector3(side * .12f, -.17f, .174f), new Vector3(.055f, .43f, .026f), trim)
                    .localRotation = Quaternion.Euler(0f, 0f, side * 18f);
                Part("LayeredShoulderCloth", layers, new Vector3(side * .245f, .065f, 0f), new Vector3(.17f, .045f, .23f), coat);
                Part("ShoulderBinding", layers, new Vector3(side * .245f, .091f, .025f), new Vector3(.12f, .012f, .18f), trim);
            }
            Part("InnerCollar", layers, new Vector3(0f, .015f, .145f), new Vector3(.18f, .08f, .035f), coat);
            Part("CollarClasp", layers, new Vector3(0f, -.015f, .175f), new Vector3(.035f, .035f, .018f), brass);
            CollapseVisuals(layers, "Sword master layered lapels");

            var skirt = Anchor("SwordMasterPleatedHakama", _hips ?? chest, Vector3.zero);
            Part("SecondObiLayer", skirt, new Vector3(0f, .005f, 0f), new Vector3(.415f, .045f, .305f), trim);
            for (int pleat = 0; pleat < 5; pleat++)
                Part("HakamaPleatEdge", skirt, new Vector3(-.16f + pleat * .08f, -.24f, .167f),
                    new Vector3(.018f, .37f, .022f), trim);
            Part("ObiKnot", skirt, new Vector3(0f, .025f, -.17f), new Vector3(.14f, .09f, .08f), coat);
            CollapseVisuals(skirt, "Sword master obi and pleats");
        }

        private void BuildBioEquipment(Transform chest, Transform head, Material cloth, Material skin,
            Material steel, Material brass)
        {
            bool leader = _encounter == EnemyEncounter.BioLeader;
            var canister = Scanned(FindImportedMaterial("HelmetMetal"), leader ? "BioLeaderCanister" : "BioCanister",
                leader ? new Color(.43f, .37f, .20f) : new Color(.37f, .43f, .29f), .45f, .72f);
            var glass = Scanned(null, "RespiratorOpticalGlass", new Color(.13f, .24f, .21f), .38f, .16f);
            var webbing = CastSurface(cloth, "BioRubberizedWebbing", new Color(.24f, .25f, .17f));
            var mask = Anchor("RespiratorAssembly", head, Vector3.zero);
            Part("MaskFaceSeal", mask, new Vector3(0f, -.015f, .125f), new Vector3(.245f, .22f, .09f), Rubber, PrimitiveType.Sphere);
            Part("RespiratorMask", mask, new Vector3(0f, -.015f, .15f), new Vector3(.22f, .20f, .10f), Rubber, PrimitiveType.Sphere);
            Part("RespiratorSnout", mask, new Vector3(0f, -.065f, .205f), new Vector3(.12f, .105f, .095f), Rubber, PrimitiveType.Sphere);
            Part("BareScalp", mask, new Vector3(0f, .15f, .015f), new Vector3(.19f, .13f, .19f),
                CastSurface(skin, "BioScalp", new Color(.67f, .57f, .43f)), PrimitiveType.Sphere);
            for (int side = -1; side <= 1; side += 2)
            {
                CylinderPart("RespiratorEyeRim", mask, new Vector3(side * .062f, .045f, .195f),
                    new Vector3(.092f, .014f, .092f), steel, 16).localRotation = Quaternion.Euler(90f, 0f, 0f);
                CylinderPart("RespiratorEye", mask, new Vector3(side * .062f, .045f, .211f),
                    new Vector3(.068f, .010f, .068f), glass, 16).localRotation = Quaternion.Euler(90f, 0f, 0f);
                CylinderPart("RespiratorFilter", mask, new Vector3(side * .09f, -.07f, .16f),
                    new Vector3(.095f, .10f, .095f), Rubber, 12);
                CylinderPart("FilterInletCap", mask, new Vector3(side * .09f, -.17f, .16f),
                    new Vector3(.105f, .015f, .105f), steel, 12);
                for (int grille = 0; grille < 3; grille++)
                    Part("FilterGrille", mask, new Vector3(side * .09f, -.11f + grille * .035f, .211f),
                        new Vector3(.074f, .009f, .012f), steel);
                Part("MaskHarnessSide", mask, new Vector3(side * .12f, .025f, .005f), new Vector3(.025f, .035f, .25f), webbing)
                    .localRotation = Quaternion.Euler(0f, side * 10f, 0f);
            }
            Part("MaskHarnessRear", mask, new Vector3(0f, .025f, -.13f), new Vector3(.24f, .035f, .025f), webbing);
            if (leader) Part("LeaderMaskBadge", mask, new Vector3(0f, .105f, .14f), new Vector3(.055f, .04f, .02f), brass);
            var hose = new[]
            {
                new Vector3(0f, -.11f, .22f), new Vector3(.015f, -.15f, .25f),
                new Vector3(.035f, -.20f, .25f), new Vector3(.04f, -.25f, .225f), new Vector3(.02f, -.30f, .19f)
            };
            for (int i = 0; i < hose.Length - 1; i++)
                RodBetween(mask, "CorrugatedBreathingHose", hose[i], hose[i + 1], i % 2 == 0 ? .043f : .034f, Rubber);
            CollapseVisuals(mask, leader ? "Bio leader gas mask" : "Bio soldier gas mask");

            var pack = Anchor("ChemicalBackpackAssembly", chest, Vector3.zero);
            Part("ChemicalBackpack", pack, new Vector3(0f, -.11f, -.20f), new Vector3(.34f, .40f, .13f), webbing);
            Part("BackpackSteelFrame", pack, new Vector3(0f, -.11f, -.275f), new Vector3(.37f, .43f, .025f), steel);
            for (int side = -1; side <= 1; side += 2)
            {
                CylinderPart("ChemicalCanister", pack, new Vector3(side * .105f, -.11f, -.31f),
                    new Vector3(.16f, .23f, .16f), canister, 16);
                CylinderPart("CanisterTopCap", pack, new Vector3(side * .105f, .135f, -.31f),
                    new Vector3(.105f, .025f, .105f), steel, 12);
                for (int band = 0; band < 3; band++)
                    CylinderPart("CanisterBand", pack, new Vector3(side * .105f, -.29f + band * .18f, -.31f),
                        new Vector3(.174f, .012f, .174f), steel, 12);
                RodBetween(pack, "BackpackFrameRail", new Vector3(side * .18f, -.35f, -.27f),
                    new Vector3(side * .18f, .14f, -.27f), .025f, steel);
                Part("ShoulderWebbing", pack, new Vector3(side * .14f, -.10f, .145f), new Vector3(.05f, .45f, .035f), webbing)
                    .localRotation = Quaternion.Euler(0f, 0f, side * 8f);
                Part("WaistWebbing", pack, new Vector3(side * .20f, -.30f, .035f), new Vector3(.045f, .10f, .27f), webbing);
            }
            Part("RubberizedChestLayer", pack, new Vector3(0f, -.17f, .16f), new Vector3(.35f, .34f, .045f), webbing);
            Part("ChestLayerBinding", pack, new Vector3(0f, -.025f, .19f), new Vector3(.34f, .035f, .025f), Rubber);
            for (int pouch = 0; pouch < 3; pouch++)
                Part("ReagentPouch", pack, new Vector3(-.12f + pouch * .12f, -.29f, .20f),
                    new Vector3(.10f, .13f, .065f), webbing);
            if (leader)
            {
                Part("LeaderChestArmor", pack, new Vector3(0f, -.12f, .205f), new Vector3(.27f, .22f, .035f), canister);
                Part("LeaderRankPlate", pack, new Vector3(0f, -.055f, .227f), new Vector3(.13f, .035f, .012f), brass);
                RodBetween(pack, "CanisterCrossFeed", new Vector3(-.105f, .15f, -.31f),
                    new Vector3(.105f, .15f, -.31f), .035f, Rubber);
            }
            CollapseVisuals(pack, leader ? "Bio leader layered pack" : "Bio soldier layered pack");
        }

        private void BuildNinjaLayers(Transform chest, Transform head, Material coat, Material cloth,
            Material steel, Material brass)
        {
            bool hattori = _encounter == EnemyEncounter.Hattori;
            var dark = CastSurface(cloth, hattori ? "HattoriBlackLamellae" : "NinjaDarkLayers", new Color(.075f, .09f, .11f));
            var hood = Anchor("NinjaMaskAssembly", head, Vector3.zero);
            Part("ClothHood", hood, new Vector3(0f, .14f, -.015f), new Vector3(.25f, .19f, .245f), coat, PrimitiveType.Sphere);
            Part("FaceWrap", hood, new Vector3(0f, -.015f, .12f), new Vector3(.22f, .12f, .05f), coat);
            Part("ForeheadWrap", hood, new Vector3(0f, .10f, .10f), new Vector3(.235f, .05f, .07f), coat);
            Part("EyeSlitShadow", hood, new Vector3(0f, .035f, .149f), new Vector3(.17f, .028f, .014f), Rubber);
            Part("LowerMaskFold", hood, new Vector3(0f, -.065f, .151f), new Vector3(.18f, .025f, .018f), dark);
            for (int side = -1; side <= 1; side += 2)
                Part("HoodSideSeam", hood, new Vector3(side * .115f, .045f, .015f), new Vector3(.015f, .19f, .19f), dark);
            if (hattori)
            {
                Part("HattoriForeheadPlate", hood, new Vector3(0f, .105f, .145f), new Vector3(.16f, .055f, .016f), steel);
                Part("HattoriCrest", hood, new Vector3(0f, .15f, .155f), new Vector3(.045f, .07f, .014f), brass)
                    .localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            CollapseVisuals(hood, hattori ? "Hattori red mask and crest" : "Iga ninja wrapped hood");

            var torso = Anchor("NinjaLayeredClothing", chest, Vector3.zero);
            Part("NinjaVestLayer", torso, new Vector3(0f, -.16f, .145f), new Vector3(.35f, .38f, .05f), dark);
            for (int side = -1; side <= 1; side += 2)
            {
                Part("NinjaCrossLapel", torso, new Vector3(side * .095f, -.15f, .18f), new Vector3(.065f, .42f, .026f), coat)
                    .localRotation = Quaternion.Euler(0f, 0f, side * 18f);
                Part("NinjaShoulderLayer", torso, new Vector3(side * .25f, .07f, 0f), new Vector3(.17f, .055f, .23f), hattori ? dark : coat);
                RodBetween(torso, "ShoulderCording", new Vector3(side * .18f, .10f, .12f),
                    new Vector3(side * .29f, .07f, -.10f), .018f, hattori ? brass : coat);
            }
            for (int row = 0; row < (hattori ? 4 : 2); row++)
                Part("ChestLamella", torso, new Vector3(0f, -.07f - row * .065f, .205f),
                    new Vector3(hattori ? .31f : .25f, .04f, .025f), hattori ? dark : coat);
            Part("ThrowingStarHorizontal", torso, new Vector3(.17f, -.25f, .205f), new Vector3(.11f, .018f, .012f), steel)
                .localRotation = Quaternion.Euler(0f, 0f, 45f);
            Part("ThrowingStarVertical", torso, new Vector3(.17f, -.25f, .212f), new Vector3(.018f, .11f, .012f), steel)
                .localRotation = Quaternion.Euler(0f, 0f, 45f);
            CollapseVisuals(torso, hattori ? "Hattori layered lamellae" : "Ninja layered vest");

            var belt = Anchor("NinjaSashAndTools", _hips ?? chest, Vector3.zero);
            Part("NinjaSash", belt, new Vector3(0f, .04f, 0f), new Vector3(.39f, .07f, .28f), coat);
            Part("NinjaBeltCord", belt, new Vector3(0f, .015f, .155f), new Vector3(.40f, .022f, .022f), dark);
            Part("SashKnot", belt, new Vector3(0f, .03f, -.17f), new Vector3(.12f, .09f, .07f), dark);
            for (int side = -1; side <= 1; side += 2)
                Part("LayeredSashEnd", belt, new Vector3(side * .10f, -.16f, -.16f), new Vector3(.08f, .32f, .035f), coat)
                    .localRotation = Quaternion.Euler(8f, 0f, side * 8f);
            Part("BeltKunaiGrip", belt, new Vector3(.22f, -.035f, .02f), new Vector3(.028f, .028f, .16f), Rubber);
            Part("BeltKunaiBlade", belt, new Vector3(.22f, -.035f, .16f), new Vector3(.016f, .045f, .15f), steel);
            CollapseVisuals(belt, "Ninja sash and belt tools");

            for (int side = -1; side <= 1; side += 2)
            {
                var arm = Find(_root, side < 0 ? "ForeArm_L" : "ForeArm_R");
                if (arm == null) continue;
                var wraps = Anchor("ForearmWrapAssembly", arm, Vector3.zero);
                Part("ForearmGuard", wraps, Vector3.zero, new Vector3(.115f, .19f, .11f), dark);
                for (int wrap = 0; wrap < 3; wrap++)
                    Part("ForearmWrap", wraps, new Vector3(0f, -.065f + wrap * .065f, 0f),
                        new Vector3(.125f, .022f, .12f), coat);
                CollapseVisuals(wraps, "Wrapped forearm guard");
            }
        }

        private void BuildBladeWeapon(Transform hand, bool secondary, Material blade, Material leather, Material brass)
        {
            // Mount hilt cleanly in palm center (works across ronin.glb, boss-samurai.glb, and ninja.glb)
            var assembly = Anchor(secondary ? "WakizashiAssembly" : "KatanaAssembly", hand,
                new Vector3(secondary ? -.03f : .03f, -.02f, .02f));
            assembly.localRotation = Quaternion.Euler(secondary ? -14f : -16f, secondary ? 10f : -10f, 0f);
            float gripLength = secondary ? .18f : .26f, guardZ = secondary ? .10f : .15f;
            Part(secondary ? "ShortSwordPommel" : "SwordPommel", assembly, new Vector3(0f, 0f, secondary ? -.10f : -.12f),
                secondary ? new Vector3(.03f, .032f, .03f) : new Vector3(.036f, .038f, .036f), brass);
            Part(secondary ? "ShortSwordGrip" : "SwordGrip", assembly, new Vector3(0f, 0f, .01f),
                secondary ? new Vector3(.03f, .038f, gripLength) : new Vector3(.032f, .042f, gripLength), leather);
            int wraps = secondary ? 5 : 6;
            for (int i = 0; i < wraps; i++)
                Part("TsukaWrap", assembly, new Vector3(0f, 0f, (secondary ? -.06f : -.085f) + i * (secondary ? .03f : .038f)),
                    secondary ? new Vector3(.034f, .042f, .008f) : new Vector3(.036f, .046f, .009f), Rubber);
            CylinderPart("SwordGuard", assembly, new Vector3(0f, 0f, guardZ),
                secondary ? new Vector3(.085f, .006f, .095f) : new Vector3(.105f, .008f, .125f), brass, 12)
                .localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part("BladeCollar", assembly, new Vector3(0f, 0f, guardZ + .025f), new Vector3(.026f, .046f, .036f), brass);
            float start = secondary ? .10f : .155f, length = secondary ? .50f : .84f;
            float curve = secondary ? .028f : Ninja ? .022f : .052f;
            MeshPart(secondary ? "ShortSwordBlade" : "CurvedKatanaBlade", assembly, Vector3.zero, Vector3.one,
                blade, CurvedBladeMesh(secondary, start, length, secondary ? .030f : .040f, secondary ? .011f : .013f, curve));
            CollapseVisuals(assembly, secondary ? "Beveled wakizashi" : "Curved beveled gunto");
        }

        private static Mesh CurvedBladeMesh(bool secondary, float start, float length, float width, float thickness, float curve)
        {
            string key = "Blade_" + secondary + "_" + start + "_" + length + "_" + width + "_" + thickness + "_" + curve;
            return CachedDetail(key, () =>
            {
                const int segments = 8;
                var rings = new Vector3[segments + 1][];
                for (int ring = 0; ring <= segments; ring++)
                {
                    float t = ring / (float)segments;
                    float taper = ring == segments ? .025f : 1f - .30f * Mathf.Pow(t, 4f);
                    float y = curve * t * t, z = start + length * t;
                    rings[ring] = new[]
                    {
                        new Vector3(-thickness * .5f * taper, y, z),
                        new Vector3(0f, y + width * .5f * taper, z),
                        new Vector3(thickness * .5f * taper, y, z),
                        new Vector3(0f, y - width * .5f * taper, z)
                    };
                }
                var vertices = new List<Vector3>(); var normals = new List<Vector3>();
                var uvs = new List<Vector2>(); var triangles = new List<int>();
                for (int ring = 0; ring < segments; ring++)
                    for (int side = 0; side < 4; side++)
                    {
                        int next = (side + 1) % 4;
                        Vector3 mid = (rings[ring][side] + rings[ring][next] + rings[ring + 1][side] + rings[ring + 1][next]) * .25f;
                        Vector3 center = new Vector3(0f, curve * Mathf.Pow((ring + .5f) / segments, 2f), start + length * (ring + .5f) / segments);
                        AddQuad(vertices, normals, uvs, triangles, rings[ring][side], rings[ring + 1][side],
                            rings[ring + 1][next], rings[ring][next], mid - center);
                    }
                Vector3 startCenter = new Vector3(0f, 0f, start), tipCenter = new Vector3(0f, curve, start + length);
                for (int side = 0; side < 4; side++)
                {
                    int next = (side + 1) % 4;
                    AddTriangle(vertices, normals, uvs, triangles, startCenter, rings[0][next], rings[0][side], Vector3.back);
                    AddTriangle(vertices, normals, uvs, triangles, tipCenter, rings[segments][side], rings[segments][next], Vector3.forward);
                }
                return FinishDetail(secondary ? "Wakizashi diamond section" : "Curved katana diamond section", vertices, normals, uvs, triangles);
            });
        }

        private void BuildOfficerDetails(Transform chest, Transform head, Material cloth, Material brass, Material leather)
        {
            bool hasegawa = _encounter == EnemyEncounter.Hasegawa;
            var dark = CastSurface(cloth, "OfficerDarkTrim", new Color(.20f, .22f, .17f));
            var cap = Anchor("OfficerCapDetails", head, Vector3.zero);
            CylinderPart("OfficerCapBand", cap, new Vector3(0f, .105f, .005f), new Vector3(.245f, .018f, .225f), dark, 16);
            Part("OfficerCapBrim", cap, new Vector3(0f, .07f, .12f), new Vector3(.215f, .018f, .12f), Rubber);
            Part("OfficerCapBadge", cap, new Vector3(0f, .145f, .127f), new Vector3(.045f, .055f, .018f), brass, PrimitiveType.Sphere);
            CollapseVisuals(cap, "Officer cap band and badge");

            var uniform = Anchor("OfficerUniformDetails", chest, Vector3.zero);
            for (int side = -1; side <= 1; side += 2)
            {
                Part("OfficerCollarTab", uniform, new Vector3(side * .085f, .025f, .17f), new Vector3(.055f, .07f, .018f), dark);
                Part("CollarRankMark", uniform, new Vector3(side * .085f, .025f, .182f), new Vector3(.036f, .012f, .008f), brass);
            }
            int buttons = hasegawa ? 4 : 2;
            for (int i = 0; i < buttons; i++)
                CylinderPart("UniformButton", uniform, new Vector3(0f, -.055f - i * .055f, .205f),
                    new Vector3(.022f, .004f, .022f), brass, 8).localRotation = Quaternion.Euler(90f, 0f, 0f);
            if (hasegawa)
            {
                Part("OfficerCrossStrap", uniform, new Vector3(-.025f, -.15f, .19f), new Vector3(.055f, .53f, .026f), leather)
                    .localRotation = Quaternion.Euler(0f, 0f, -25f);
                for (int ribbon = 0; ribbon < 3; ribbon++)
                    Part("MedalRibbon", uniform, new Vector3(.075f + ribbon * .035f, -.055f, .213f),
                        new Vector3(.028f, .045f, .012f), ribbon == 1 ? dark : Surface("RibbonRed", new Color(.42f, .07f, .045f)));
            }
            CollapseVisuals(uniform, hasegawa ? "Hasegawa dress uniform" : "Officer collar and buttons");

            var belt = Anchor("OfficerBeltDetails", _hips ?? chest, Vector3.zero);
            Part("OfficerBeltBuckle", belt, new Vector3(0f, .04f, .158f), new Vector3(.075f, .055f, .025f), brass);
            if (hasegawa)
            {
                Part("OfficerHolster", belt, new Vector3(.22f, -.13f, .025f), new Vector3(.09f, .24f, .10f), leather)
                    .localRotation = Quaternion.Euler(0f, 0f, -8f);
                Part("HolsterFlap", belt, new Vector3(.22f, -.025f, .085f), new Vector3(.10f, .07f, .025f), dark);
            }
            CollapseVisuals(belt, "Officer belt and holster");
        }

        private void BuildDuelPistol(Transform hand, Material steel, Material leather, Material brass)
        {
            _duelPistol = Anchor("DuelPistol", hand, Vector3.zero);
            var details = Anchor("DuelPistolMachinedDetails", _duelPistol, Vector3.zero);
            Part("PistolReceiver", details, new Vector3(0f, .025f, .09f), new Vector3(.055f, .05f, .18f), steel);
            Part("PistolSlide", details, new Vector3(0f, .055f, .095f), new Vector3(.052f, .025f, .17f), steel);
            Part("PistolGrip", details, new Vector3(0f, -.055f, .02f), new Vector3(.04f, .12f, .055f), leather)
                .localRotation = Quaternion.Euler(-16f, 0f, 0f);
            TubeZ(details, "PistolBarrel", new Vector3(0f, .025f, .145f), .025f, .11f, steel, 12);
            Part("EjectionPort", details, new Vector3(.029f, .047f, .085f), new Vector3(.008f, .022f, .055f), Rubber);
            Part("PistolHammer", details, new Vector3(0f, .055f, -.005f), new Vector3(.025f, .045f, .025f), steel)
                .localRotation = Quaternion.Euler(-20f, 0f, 0f);
            Part("RearSight", details, new Vector3(0f, .077f, .025f), new Vector3(.035f, .018f, .018f), steel);
            Part("FrontSight", details, new Vector3(0f, .075f, .175f), new Vector3(.012f, .020f, .015f), steel);
            RodBetween(details, "TriggerGuardFront", new Vector3(0f, -.015f, .09f), new Vector3(0f, -.065f, .08f), .007f, steel);
            RodBetween(details, "TriggerGuardBase", new Vector3(0f, -.065f, .08f), new Vector3(0f, -.07f, .035f), .007f, steel);
            RodBetween(details, "Trigger", new Vector3(0f, -.015f, .055f), new Vector3(0f, -.05f, .06f), .006f, brass);
            for (int side = -1; side <= 1; side += 2)
                CylinderPart("GripScrew", details, new Vector3(side * .023f, -.055f, .025f),
                    new Vector3(.012f, .002f, .012f), brass, 8).localRotation = Quaternion.Euler(0f, 0f, 90f);
            CollapseVisuals(details, "Hasegawa machined duel pistol");
            Muzzle = Anchor("DuelMuzzle", _duelPistol, new Vector3(0f, .025f, .20f));
            Part("DuelMuzzleBore", Muzzle, Vector3.zero, new Vector3(.025f, .025f, .008f), Rubber);
            _duelPistol.gameObject.SetActive(false);
        }

        private void BuildWarning(Transform parent, Vector3 position)
        {
            const string key = "TacticalWarningStar";
            if (!Materials.TryGetValue(key, out var material) || material == null)
            {
                // Existing stereo/instancing shader: depth-tested, so the cue never sees through cover.
                var shader = Resources.Load<Shader>("ShanghaiVR/WarAtmosphereUnlit") ?? CombatGeometry.ResolveShader(true);
                material = new Material(shader) { name = "Enemy_TacticalWarningStar", enableInstancing = true };
                material.SetColor("_BaseColor", new Color(1f, .88f, .65f, 1f));
                if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", 5f);
                if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", 1f);
                if (material.HasProperty("_FogStrength")) material.SetFloat("_FogStrength", .12f);
                if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
                Materials[key] = material;
            }
            var mesh = CachedDetail(key, () =>
            {
                // Eight needle rays with a warm-white center; no texture/bloom dependency.
                const int rays = 16;
                var vertices = new Vector3[rays + 1];
                var colors = new Color[rays + 1];
                var triangles = new int[rays * 3];
                colors[0] = new Color(1.4f, 1.35f, 1.2f, 1f);
                for (int i = 0; i < rays; i++)
                {
                    float angle = i * Mathf.PI * 2f / rays;
                    float radius = (i & 1) != 0 ? .15f : (i & 3) == 0 ? 1f : .55f;
                    vertices[i + 1] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
                    colors[i + 1] = (i & 1) != 0 ? new Color(1f, .84f, .48f, 1f) : new Color(1f, .58f, .16f, .45f);
                    triangles[i * 3] = 0;
                    triangles[i * 3 + 1] = i + 1;
                    triangles[i * 3 + 2] = (i + 1) % rays + 1;
                }
                var star = new Mesh { name = "Enemy eight-ray warning glint" };
                star.vertices = vertices; star.colors = colors; star.triangles = triangles;
                star.uv = new Vector2[vertices.Length];
                star.RecalculateBounds();
                return star;
            });
            _warning = MeshPart("ThreatCue", parent, position, Vector3.one * .045f, material, mesh);
            _warningRenderer = _warning.GetComponent<Renderer>();
            _warningRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _warningRenderer.receiveShadows = false;
            _warning.gameObject.SetActive(false);
        }

        public void SetWarning(float warning)
        {
            _warningLevel = Mathf.Clamp01(warning);
            if (_warning == null) return;
            bool visible = _warningLevel > .001f && !_surrender;
            if (_warning.gameObject.activeSelf != visible) _warning.gameObject.SetActive(visible);
            if (!visible) return;
            // Soft 1.5 Hz pulse, never an on/off strobe; warning strength remains monotonic.
            float pulse = .92f + .08f * Mathf.Sin(_warningPhase);
            float radius = Mathf.Lerp(.025f, Vehicle ? .19f : .14f, Mathf.Sqrt(_warningLevel)) * pulse;
            _warning.localScale = Vector3.one * radius;
            float energy = Mathf.Lerp(.40f, 1.6f, _warningLevel) * pulse;
            _warningBlock.SetColor(WarningTint, new Color(energy, energy, energy, 1f));
            _warningRenderer.SetPropertyBlock(_warningBlock);
        }

        private void BuildOfficerRallyCue(Transform parent, Vector3 position)
        {
            const string key = "OfficerRallyDiamond";
            if (!Materials.TryGetValue(key, out var material) || material == null)
            {
                var shader = Resources.Load<Shader>("ShanghaiVR/WarAtmosphereUnlit") ?? CombatGeometry.ResolveShader(true);
                material = new Material(shader) { name = "Enemy_OfficerRallyDiamond", enableInstancing = true };
                material.SetColor("_BaseColor", new Color(1f, .76f, .22f, 1f));
                if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", 5f);
                if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", 1f);
                if (material.HasProperty("_FogStrength")) material.SetFloat("_FogStrength", .14f);
                if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
                Materials[key] = material;
            }
            var mesh = CachedDetail(key, () =>
            {
                var vertices = new[]
                {
                    Vector3.zero,
                    new Vector3(0f, 1f, 0f),
                    new Vector3(0.68f, 0f, 0f),
                    new Vector3(0f, -1f, 0f),
                    new Vector3(-0.68f, 0f, 0f),
                };
                var colors = new[]
                {
                    new Color(1.25f, 1.0f, 0.45f, 1f),
                    new Color(1f, 0.72f, 0.16f, 0.9f),
                    new Color(1f, 0.56f, 0.12f, 0.85f),
                    new Color(1f, 0.72f, 0.16f, 0.9f),
                    new Color(1f, 0.56f, 0.12f, 0.85f),
                };
                var triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 1 };
                var diamond = new Mesh { name = "Officer rally diamond cue" };
                diamond.vertices = vertices; diamond.colors = colors; diamond.triangles = triangles;
                diamond.uv = new Vector2[vertices.Length];
                diamond.RecalculateBounds();
                return diamond;
            });
            _rallyCue = MeshPart("OfficerRallyCue", parent, position, Vector3.one * .085f, material, mesh);
            _rallyRenderer = _rallyCue.GetComponent<Renderer>();
            _rallyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _rallyRenderer.receiveShadows = false;
            _rallyCue.gameObject.SetActive(false);
        }

        private void SetOfficerRallyCue(bool active)
        {
            _rallyActive = active;
            if (_rallyCue == null) return;
            if (_rallyCue.gameObject.activeSelf != active) _rallyCue.gameObject.SetActive(active);
            if (!active) return;
            float pulse = 0.90f + 0.10f * Mathf.Sin(_rallyPhase);
            _rallyCue.localScale = Vector3.one * (0.09f * pulse);
            float energy = 0.85f + 0.35f * (0.5f + 0.5f * Mathf.Sin(_rallyPhase));
            _rallyBlock.SetColor(WarningTint, new Color(energy, energy * 0.86f, energy * 0.42f, 1f));
            _rallyRenderer.SetPropertyBlock(_rallyBlock);
        }

        private void FaceOfficerRallyCue()
        {
            if (_rallyCue == null || !_rallyCue.gameObject.activeSelf) return;
            Vector3 eye = _warningView != null ? _warningView.position : _warningTarget;
            Vector3 towardCue = eye - _rallyCue.position;
            float distSq = towardCue.sqrMagnitude;
            if (distSq > .0001f)
            {
                float dist = Mathf.Sqrt(distSq);
                _rallyCue.rotation = Quaternion.LookRotation(towardCue);
                // 8m 内保持原尺寸 1.0x；8m~17.6m 温和线性放大至上限 2.2x，保留离头 0.36m 与深度测试。
                float distScale = Mathf.Clamp(dist / 8f, 1.0f, 2.2f);
                float pulse = 0.90f + 0.10f * Mathf.Sin(_rallyPhase);
                _rallyCue.localScale = Vector3.one * (0.09f * pulse * distScale);
            }
        }

        private void FaceWarning()
        {
            Vector3 eye = _warningView != null ? _warningView.position : _warningTarget;
            if (_warning != null && _warning.gameObject.activeSelf)
            {
                Vector3 towardView = eye - _warning.position;
                if (towardView.sqrMagnitude > .0001f) _warning.rotation = Quaternion.LookRotation(towardView);
            }
            FaceOfficerRallyCue();
        }

        public void SetCombatPresentation(float crouch, float peek, float hitKick, float hitSway, float hitSide, float fireKick)
        {
            _crouch = crouch; _peekDir = peek;
            _hitKick = hitKick; _hitSway = hitSway; _hitSide = hitSide; _fireKick = fireKick;
        }

        public void Fire()
        {
            _recoil = 1f;
            if (Vehicle) _vehicleRecoilLeft = .65f;
        }

        public void Tick(EnemyState state, float dt)
        {
            RestorePose();
            dt = Mathf.Max(0f, dt);
            _recoil = Mathf.Max(0f, _recoil - dt * (BladeUser ? 3.2f : 5f));
            _vehicleRecoilLeft = Mathf.Max(0f, _vehicleRecoilLeft - dt);
            _surrender = state.Encounter == EnemyEncounter.Hasegawa && state.PhaseLeft > 0f;
            _moving = state.Moving;
            _charging = state.Intent == EnemyIntent.Charge;
            _lifePhase += dt * (state.Moving ? 4.2f : 2.1f);
            _warningPhase = Mathf.Repeat(_warningPhase + dt * 9f, Mathf.PI * 2f);
            _rallyPhase = Mathf.Repeat(_rallyPhase + dt * 5.2f, Mathf.PI * 2f);
            _warningTarget = new Vector3(0f, 1.65f, CampaignRoute.Z(_stage, state.Wave));
            if (_entry == EnemyEntry.Drop)
            {
                float dropFloor = state.CoverPosition.y > 0f && GameSimulation.HasElevatedFire(_stage, state.Wave)
                    ? state.CoverPosition.y : 0f;
                bool falling = state.Pos.y > dropFloor + .04f;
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
            SetWarning(state.IsPresent ? state.Warning : 0f);
            SetOfficerRallyCue(state.IsPresent && state.Role == EnemyRole.Officer && state.Suppression < 0.45f && !_surrender);
            if (!Vehicle) return;
            if (_turret != null)
            {
                // Spring-smoothed traverse in chassis space avoids fighting hull recoil.
                var aim = _warningTarget - _turret.position;
                aim.y = 0f;
                var localAim = _root.InverseTransformDirection(aim);
                if (localAim.sqrMagnitude > .001f && dt > 0f)
                    _turretYaw = Mathf.SmoothDampAngle(_turretYaw, Mathf.Atan2(localAim.x, localAim.z) * Mathf.Rad2Deg,
                        ref _turretYawVelocity, .22f, _role == EnemyRole.Tank ? 75f : 110f, dt);
                _turret.localRotation = Quaternion.Euler(0f, _turretYaw, 0f);
            }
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
            if (Vehicle)
            {
                if (_chassis != null) { _chassis.localPosition = Vector3.zero; _chassis.localRotation = Quaternion.identity; }
                if (_barrel != null) _barrel.localPosition = _barrelRest;
                _poseApplied = false;
                return;
            }
            if (_hips != null) { _hips.localPosition = _hipsPosition; _hips.localRotation = _hipsRotation; }
            for (int i = 0; i < _poseBones.Length; i++)
                if (_poseBones[i] != null) _poseBones[i].localRotation = _poseRotations[i];
            _poseApplied = false;
        }
        public void ApplyPose() => ApplyPose(false, false);
        public void ApplyPhysicsPose(bool crouched) => ApplyPose(true, crouched);

        private void ApplyPose(bool physicsPose, bool crouched)
        {
            if (_poseApplied) return;
            if (Vehicle)
            {
                if (!physicsPose && _vehicleRecoilLeft > 0f)
                {
                    float age = .65f - _vehicleRecoilLeft;
                    float kick = Mathf.Exp(-age * 11f) * Mathf.Clamp01(_vehicleRecoilLeft / .08f);
                    float rock = Mathf.Sin(age * 15f) * Mathf.Exp(-age * 6f) * Mathf.Clamp01(_vehicleRecoilLeft / .08f);
                    if (_barrel != null) _barrel.localPosition = _barrelRest - Vector3.forward * (kick * (_role == EnemyRole.Tank ? .30f : .11f));
                    if (_chassis != null)
                    {
                        float weight = _role == EnemyRole.Tank ? 1f : .65f;
                        // Resolve the cannon impulse along turret traverse, not always hull-forward.
                        float yaw = _turretYaw * Mathf.Deg2Rad;
                        _chassis.localRotation = Quaternion.Euler(-rock * 2.8f * weight * Mathf.Cos(yaw), 0f,
                            rock * 2.8f * weight * Mathf.Sin(yaw));
                        _chassis.localPosition = Vector3.down * (.018f * Mathf.Abs(rock) * weight);
                    }
                }
                _poseApplied = true;
                if (!physicsPose) FaceWarning();
                return;
            }
            bool riding = _entry == EnemyEntry.Motorbike || _entry == EnemyEntry.Ride || _entry == EnemyEntry.Mounted;
            if (_hips == null) { if (!physicsPose) FaceWarning(); return; }
            // Apply procedural combat life, crouching, peeking, and true katana slashing after legacy clips.
            _hipsPosition = _hips.localPosition;
            _hipsRotation = _hips.localRotation;
            float entryBend = Mathf.Max(_landing * .45f, _entryPose * .28f);
            float crouchAmount = physicsPose ? (crouched ? 1f : 0f) : _crouch;
            float bend = Mathf.Max(crouchAmount, riding ? .40f : entryBend);
            float breathe = Mathf.Sin(_lifePhase) * 0.014f;
            _hips.localPosition = _hipsPosition - Vector3.up * (.34f * bend + breathe);
            if (!physicsPose)
                _hips.localPosition += new Vector3(_peekDir * .045f + _hitSide * _hitSway * .045f,
                    -Mathf.Abs(_hitSway) * .022f, -_hitKick * .035f - _fireKick * .012f);
            for (int i = 0; i < _poseBones.Length; i++)
            {
                if (_poseBones[i] == null) continue;
                _poseRotations[i] = _poseBones[i].localRotation;
                if (i < 4)
                    _poseBones[i].localRotation *= Quaternion.Euler((i < 2 ? -42f : 78f) * bend + (_falling ? 20f : 0f), 0f, 0f);
                else if (i < 8 && _encounter == EnemyEncounter.Hasegawa)
                {
                    bool upper = i % 2 == 0;
                    float angle = _surrender ? upper ? -150f : -12f : i < 6 ? Mathf.Lerp(-8f, upper ? -82f : -22f, _draw) : -4f;
                    _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(angle, 0f, upper ? i < 6 ? -12f : 12f : 0f);
                }
                else if ((i < 8 || i == 11) && BladeUser)
                {
                    // Override rifle-hold clip pose relative to _restRotations so katana/blade users
                    // maintain samurai guard, windup, and diagonal cleave across approach, windup, and slash.
                    float windup = Mathf.SmoothStep(0f, 1f, _warningLevel);
                    float slash = Mathf.Sin(_recoil * Mathf.PI);
                    if (Ninja)
                    {
                        // ninja.glb binds in horizontal T-pose along +/-X; drop arms via Z-roll and bring forward via Y-yaw.
                        if (i == 4) // UpperArm_R
                        {
                            float pitch = Mathf.Lerp(Mathf.Lerp(-12f, -30f, windup), 18f, slash);
                            float yaw = Mathf.Lerp(Mathf.Lerp(-36f, -18f, windup), -68f, slash);
                            float roll = Mathf.Lerp(Mathf.Lerp(-48f, -22f, windup), -58f, slash);
                            _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, yaw, roll);
                        }
                        else if (i == 5) // ForeArm_R
                        {
                            float yaw = Mathf.Lerp(Mathf.Lerp(-52f, -68f, windup), -22f, slash);
                            _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(0f, yaw, Mathf.Lerp(-14f, 10f, slash));
                        }
                        else if (i == 6) // UpperArm_L
                        {
                            float pitch = Mathf.Lerp(-10f, 12f, slash);
                            float yaw = Mathf.Lerp(Mathf.Lerp(32f, 42f, windup), 20f, slash);
                            float roll = Mathf.Lerp(Mathf.Lerp(52f, 44f, windup), 60f, slash);
                            _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, yaw, roll);
                        }
                        else if (i == 7) // ForeArm_L
                        {
                            float yaw = Mathf.Lerp(Mathf.Lerp(56f, 68f, windup), 38f, slash);
                            _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(0f, yaw, 12f);
                        }
                        else if (i == 11) // Hand_R
                        {
                            _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(Mathf.Lerp(-16f, 24f, slash), Mathf.Lerp(-12f, -26f, slash), -10f);
                        }
                    }
                    else if (i == 4) // UpperArm_R
                    {
                        float pitch = Mathf.Lerp(Mathf.Lerp(-46f, -108f, windup), 24f, slash);
                        float yaw = Mathf.Lerp(Mathf.Lerp(-16f, -10f, windup), -42f, slash);
                        float roll = Mathf.Lerp(18f, -22f, slash);
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, yaw, roll);
                    }
                    else if (i == 5) // ForeArm_R
                    {
                        float pitch = Mathf.Lerp(Mathf.Lerp(-68f, -86f, windup), -14f, slash);
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, 0f, Mathf.Lerp(-12f, 14f, slash));
                    }
                    else if (i == 6) // UpperArm_L
                    {
                        float pitch = Mathf.Lerp(Mathf.Lerp(-28f, -52f, windup), 18f, slash);
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, Mathf.Lerp(18f, 34f, slash), Mathf.Lerp(-18f, -30f, slash));
                    }
                    else if (i == 7) // ForeArm_L
                    {
                        float pitch = Mathf.Lerp(Mathf.Lerp(-54f, -70f, windup), -28f, slash);
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, 0f, 14f);
                    }
                    else if (i == 11) // Hand_R
                    {
                        float pitch = Mathf.Lerp(Mathf.Lerp(-18f, -32f, windup), 32f, slash);
                        _poseBones[i].localRotation = _restRotations[i] * Quaternion.Euler(pitch, Mathf.Lerp(-6f, -18f, slash), 0f);
                    }
                }
                else if (i < 8 && Bio)
                    _poseBones[i].localRotation *= Quaternion.Euler(i % 2 == 0 ? 8f : -6f, 0f, 0f);
                else if (i < 8 && (_falling || entryBend > 0f))
                    _poseBones[i].localRotation *= Quaternion.Euler(-35f * Mathf.Max(entryBend, _falling ? 1f : 0f), 0f, 0f);
                else if (i == 8) // Spine: dynamic tactical forward charge lean, cover peek lean, and slash torso twist
                {
                    float forwardLean = Bio ? 12f : _falling ? 12f : entryBend * 20f;
                    if (BladeUser && (_charging || _moving)) forwardLean += 12f;
                    float slashTwist = BladeUser ? Mathf.Lerp(-18f * _warningLevel, 34f, Mathf.Sin(_recoil * Mathf.PI)) : 0f;
                    float peekRoll = physicsPose ? 0f : -_peekDir * 4.5f;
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
            if (!_falling && !riding)
            {
                float lowestY = ComputeBootLowestY();
                if (lowestY == float.MaxValue && bend > 0.001f)
                {
                    if (_shinL != null) lowestY = Mathf.Min(lowestY, LowestHierarchyY(_shinL));
                    if (_shinR != null) lowestY = Mathf.Min(lowestY, LowestHierarchyY(_shinR));
                }
                float groundY = _root.position.y;
                if (lowestY < groundY) _hips.position += Vector3.up * (groundY - lowestY);
                else if (!_moving && !BladeUser && !Bio && lowestY - groundY <= 0.12f)
                    _hips.position -= Vector3.up * (lowestY - groundY);
            }
            // Additive offsets are applied after all sparse Legacy curves and role poses.
            // The physics branch never receives these cosmetic impulses.
            if (!physicsPose)
            {
                AddBoneKick(8, -_hitKick * 5f - _fireKick * 1.2f, _hitSide * _hitKick * 4f, _hitSide * _hitSway * 3f);
                AddBoneKick(9, -_hitKick * 9f - _fireKick * 2.5f, _hitSide * _hitKick * 8f, -_hitSide * _hitKick * 4f);
                AddBoneKick(10, _hitKick * 4f, -_hitSide * _hitKick * 3f, 0f);
                AddBoneKick(4, -_fireKick * 6f - _hitKick * (_hitSide > 0f ? 12f : 3f), 0f, -_hitKick * 3f);
                AddBoneKick(6, -_fireKick * 3f - _hitKick * (_hitSide < 0f ? 12f : 3f), 0f, _hitKick * 3f);
                AddBoneKick(5, -_fireKick * 3f, 0f, 0f);
                FaceWarning();
            }
            else FaceOfficerRallyCue();
            _poseApplied = true;
        }

        private void AddBoneKick(int index, float pitch, float yaw, float roll)
        {
            if (_poseBones[index] != null) _poseBones[index].localRotation *= Quaternion.Euler(pitch, yaw, roll);
        }

        public void ApplyDeathPose(float t, bool hasClip, float side, float crouch, float groundY)
        {
            if (_poseApplied || Vehicle || _hips == null) return;
            _hipsPosition = _hips.localPosition;
            _hipsRotation = _hips.localRotation;
            for (int i = 0; i < _poseBones.Length; i++)
                if (_poseBones[i] != null) _poseRotations[i] = _poseBones[i].localRotation;
            float drop = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - .12f) / .66f));
            float stumble = Mathf.Sin(Mathf.Clamp01(t / .68f) * Mathf.PI) * (1f - drop);
            float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - .72f) / .28f));
            float bounce = Mathf.Sin(settle * Mathf.PI) * .022f;
            _hips.localPosition -= Vector3.up * (.53f * crouch * (1f - drop));
            if (hasClip)
            {
                // The authored hips translation/rotation supplies the actual collapse.
                _hips.localPosition += new Vector3(side * .025f * stumble, bounce, -.035f * stumble);
                _hips.localRotation *= Quaternion.Euler(-3f * stumble, 0f, side * 4f * stumble);
            }
            else
            {
                // Articulated fallback: knees give way, then the upper body drops sideways.
                _hips.localPosition = new Vector3(_hipsPosition.x + side * .20f * drop,
                    Mathf.Lerp(_hipsPosition.y - .53f * crouch, .18f, drop) + bounce,
                    _hipsPosition.z - .42f * drop);
                _hips.localRotation *= Quaternion.Euler(-78f * drop, side * 9f * drop, side * 18f * drop);
                AddBoneKick(0, -24f * drop, 0f, 0f); AddBoneKick(1, -38f * drop, 0f, 0f);
                AddBoneKick(2, 48f * drop, 0f, 0f); AddBoneKick(3, 62f * drop, 0f, 0f);
            }
            AddBoneKick(9, -6f * stumble, side * 7f * stumble, side * 4f * (1f - settle));
            AddBoneKick(4, 9f * drop, 0f, -10f * drop);
            AddBoneKick(6, 13f * drop, 0f, 14f * drop);
            // Gentle vertical contact correction only: do not rotate/re-flatten a prone clip.
            float contactY = _hips.position.y;
            if (_poseBones[9] != null) contactY = Mathf.Min(contactY, _poseBones[9].position.y);
            if (_poseBones[10] != null) contactY = Mathf.Min(contactY, _poseBones[10].position.y);
            _hips.position += Vector3.up * (Mathf.Clamp(groundY + .12f - contactY, -.07f, .18f) * settle);
            _poseApplied = true;
        }

        public void Terminal(float t)
        {
            SetOfficerRallyCue(false);
            RestorePose();
            if (_warning != null) _warning.gameObject.SetActive(false);
            if (_wreck != null)
            {
                _wreck.gameObject.SetActive(true);
                _wreck.localScale = Vector3.one * Mathf.Lerp(.2f, .8f, t);
            }
            if (Vehicle && _turret != null) _turret.localRotation = Quaternion.Euler(t * 12f, _turretYaw, t * 9f);
        }
        public void Reset()
        {
            RestorePose(); _crouch = _recoil = 0f;
            _surrender = _falling = _moving = _pistolDrawn = _charging = false;
            _landing = _entryPose = _draw = _peekDir = 0f;
            _hitKick = _hitSway = _hitSide = _fireKick = 0f;
            _turretYaw = _turretYawVelocity = _vehicleRecoilLeft = _warningPhase = _rallyPhase = 0f;
            SetWarning(0f);
            SetOfficerRallyCue(false);
            if (_chassis != null) { _chassis.localPosition = Vector3.zero; _chassis.localRotation = Quaternion.identity; }
            if (_turret != null) _turret.localRotation = Quaternion.identity;
            if (_barrel != null) _barrel.localPosition = _barrelRest;
            if (_duelPistol != null) _duelPistol.gameObject.SetActive(false);
            if (_hips != null) { _hips.localPosition = _hipsRest; _hips.localRotation = _hipsRestRotation; }
            for (int i = 0; i < _poseBones.Length; i++)
                if (_poseBones[i] != null) _poseBones[i].localRotation = _restRotations[i];
            if (_wreck != null) _wreck.gameObject.SetActive(false);
        }
        public void Dispose()
        {
            // Per-instance combined geometry is not an imported/shared asset. Shared cast,
            // detail meshes and materials remain cached for other live actors.
            foreach (var mesh in _ownedMeshes) if (mesh != null) Object.Destroy(mesh);
            _ownedMeshes.Clear();
            foreach (var instance in _ownedImported)
                if (instance != null) { instance.SetActive(false); Object.Destroy(instance); }
            _ownedImported.Clear();
        }

        private void CacheBootSkinSamples()
        {
            if (_root == null) return;
            SkinnedMeshRenderer bodySmr = null;
            var smrs = _root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                var s = smrs[i];
                if (s != null && s.sharedMesh != null && s.bones != null && s.bones.Length > 0 &&
                    s.sharedMesh.boneWeights != null && s.sharedMesh.boneWeights.Length == s.sharedMesh.vertexCount &&
                    s.sharedMesh.bindposes != null && s.sharedMesh.bindposes.Length == s.bones.Length)
                {
                    bodySmr = s;
                    break;
                }
            }
            if (bodySmr == null) return;
            Mesh mesh = bodySmr.sharedMesh;
            Vector3[] verts = mesh.vertices;
            BoneWeight[] weights = mesh.boneWeights;
            Matrix4x4[] bindposes = mesh.bindposes;
            Transform[] bones = bodySmr.bones;
            int boneCount = bones.Length;
            var rowY = new Vector4[boneCount];
            for (int b = 0; b < boneCount; b++)
                rowY[b] = bones[b] != null ? ComputeSkinRowY(bones[b].localToWorldMatrix, bindposes[b]) : Vector4.zero;
            float rootY = _root.position.y;
            float minRelY = float.MaxValue;
            var relYs = new float[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i];
                BoneWeight bw = weights[i];
                float wy = EvalWeightY(rowY, bw, p);
                float rel = wy - rootY;
                relYs[i] = rel;
                if (rel < minRelY) minRelY = rel;
            }
            float cutoff = Mathf.Max(0.22f, minRelY + 0.18f);
            var remap = new Dictionary<int, byte>();
            var bootBoneList = new List<Transform>();
            var bootBindList = new List<Matrix4x4>();
            var bootVertList = new List<BootSkinVertex>();
            byte MapBone(int srcIndex)
            {
                if (remap.TryGetValue(srcIndex, out byte mapped)) return mapped;
                byte next = (byte)bootBoneList.Count;
                remap[srcIndex] = next;
                bootBoneList.Add(bones[srcIndex]);
                bootBindList.Add(bindposes[srcIndex]);
                return next;
            }
            for (int i = 0; i < verts.Length; i++)
            {
                if (relYs[i] > cutoff) continue;
                BoneWeight bw = weights[i];
                float wSum = bw.weight0 + bw.weight1 + bw.weight2 + bw.weight3;
                if (wSum <= 0.0001f) continue;
                float inv = 1f / wSum;
                var bv = new BootSkinVertex { Pos = verts[i] };
                if (bw.weight0 > 0f && bw.boneIndex0 < boneCount && bones[bw.boneIndex0] != null) { bv.B0 = MapBone(bw.boneIndex0); bv.W0 = bw.weight0 * inv; }
                if (bw.weight1 > 0f && bw.boneIndex1 < boneCount && bones[bw.boneIndex1] != null) { bv.B1 = MapBone(bw.boneIndex1); bv.W1 = bw.weight1 * inv; }
                if (bw.weight2 > 0f && bw.boneIndex2 < boneCount && bones[bw.boneIndex2] != null) { bv.B2 = MapBone(bw.boneIndex2); bv.W2 = bw.weight2 * inv; }
                if (bw.weight3 > 0f && bw.boneIndex3 < boneCount && bones[bw.boneIndex3] != null) { bv.B3 = MapBone(bw.boneIndex3); bv.W3 = bw.weight3 * inv; }
                if (bv.W0 + bv.W1 + bv.W2 + bv.W3 > 0.0001f) bootVertList.Add(bv);
            }
            if (bootVertList.Count == 0) return;
            _bootBones = bootBoneList.ToArray();
            _bootBindposes = bootBindList.ToArray();
            _bootRowY = new Vector4[_bootBones.Length];
            _bootVerts = bootVertList.ToArray();
        }

        private static Vector4 ComputeSkinRowY(Matrix4x4 localToWorld, Matrix4x4 bindpose)
        {
            return new Vector4(
                localToWorld.m10 * bindpose.m00 + localToWorld.m11 * bindpose.m10 + localToWorld.m12 * bindpose.m20 + localToWorld.m13 * bindpose.m30,
                localToWorld.m10 * bindpose.m01 + localToWorld.m11 * bindpose.m11 + localToWorld.m12 * bindpose.m21 + localToWorld.m13 * bindpose.m31,
                localToWorld.m10 * bindpose.m02 + localToWorld.m11 * bindpose.m12 + localToWorld.m12 * bindpose.m22 + localToWorld.m13 * bindpose.m32,
                localToWorld.m10 * bindpose.m03 + localToWorld.m11 * bindpose.m13 + localToWorld.m12 * bindpose.m23 + localToWorld.m13 * bindpose.m33);
        }

        private static float EvalWeightY(Vector4[] rowY, BoneWeight bw, Vector3 p)
        {
            float y = 0f, wSum = 0f;
            if (bw.weight0 > 0f && bw.boneIndex0 < rowY.Length) { Vector4 r = rowY[bw.boneIndex0]; y += bw.weight0 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); wSum += bw.weight0; }
            if (bw.weight1 > 0f && bw.boneIndex1 < rowY.Length) { Vector4 r = rowY[bw.boneIndex1]; y += bw.weight1 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); wSum += bw.weight1; }
            if (bw.weight2 > 0f && bw.boneIndex2 < rowY.Length) { Vector4 r = rowY[bw.boneIndex2]; y += bw.weight2 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); wSum += bw.weight2; }
            if (bw.weight3 > 0f && bw.boneIndex3 < rowY.Length) { Vector4 r = rowY[bw.boneIndex3]; y += bw.weight3 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); wSum += bw.weight3; }
            return wSum > 0.0001f ? y / wSum : float.MaxValue;
        }

        private float ComputeBootLowestY()
        {
            if (_bootVerts == null || _bootBones == null) return float.MaxValue;
            for (int b = 0; b < _bootBones.Length; b++)
            {
                Transform bone = _bootBones[b];
                if (bone == null) return float.MaxValue;
                _bootRowY[b] = ComputeSkinRowY(bone.localToWorldMatrix, _bootBindposes[b]);
            }
            float minY = float.MaxValue;
            for (int i = 0; i < _bootVerts.Length; i++)
            {
                BootSkinVertex v = _bootVerts[i];
                Vector3 p = v.Pos;
                float y = 0f;
                if (v.W0 > 0f) { Vector4 r = _bootRowY[v.B0]; y += v.W0 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); }
                if (v.W1 > 0f) { Vector4 r = _bootRowY[v.B1]; y += v.W1 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); }
                if (v.W2 > 0f) { Vector4 r = _bootRowY[v.B2]; y += v.W2 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); }
                if (v.W3 > 0f) { Vector4 r = _bootRowY[v.B3]; y += v.W3 * (r.x * p.x + r.y * p.y + r.z * p.z + r.w); }
                if (y < minY) minY = y;
            }
            return minY;
        }

        private static float LowestHierarchyY(Transform t)
        {
            float y = t.position.y;
            for (int i = 0; i < t.childCount; i++) y = Mathf.Min(y, LowestHierarchyY(t.GetChild(i)));
            return y;
        }

        private static Transform Find(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent) { var found = Find(child, name); if (found != null) return found; }
            return null;
        }
    }
}
