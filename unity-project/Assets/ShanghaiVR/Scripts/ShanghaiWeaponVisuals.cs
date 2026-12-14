using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    // Procedural weapons use metres and +Z. Imported GLBs keep their own -Z correction.
    public sealed class ShanghaiWeaponVisuals : System.IDisposable
    {
        private sealed class Weapon
        {
            public Transform Root;
            public Transform Muzzle;
        }

        private readonly Dictionary<EquipmentType, Weapon> _weapons = new Dictionary<EquipmentType, Weapon>();
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<GameObject> _owned = new List<GameObject>();
        private readonly Material _steel;
        private readonly Material _wood;
        private readonly Material _black;
        private readonly Material _brass;
        private readonly Material _olive;
        private readonly Material _sight;
        private readonly Transform _parent;
        private readonly Mesh _rounded;
        private Transform _tripod;
        private Transform _leftGrenade;
        private Vector3 _mountPosition;
        private EquipmentType _equipment;

        public Transform ActiveTransform => _weapons.TryGetValue(_equipment, out var w) ? w.Root : null;
        public Transform ActiveMuzzle => _weapons.TryGetValue(_equipment, out var w) ? w.Muzzle : null;
        public Transform LeftGrenadeTransform => _leftGrenade;
        public Transform LeftGrenadeRelease { get; private set; }

        public ShanghaiWeaponVisuals(Transform parent, GameObject smg, Transform muzzle,
            GameObject camera, Transform lens, Transform leftParent = null)
        {
            _parent = parent;
            _rounded = RoundedBlock();
            _steel = SourceMaterial(smg, "GunSteel") ?? Material("Blued steel", new Color(0.11f, 0.14f, 0.16f), 0.8f);
            _wood = SourceMaterial(smg, "WalnutWood") ?? Material("Oiled walnut", new Color(0.26f, 0.105f, 0.045f), 0.05f);
            _black = Material("Bore and rubber", new Color(0.025f, 0.03f, 0.035f), 0.15f, .22f);
            _brass = SourceMaterial(smg, "AgedBrass") ?? Material("Cartridge brass", new Color(0.67f, 0.44f, 0.13f), 0.7f, .48f);
            _olive = Material("Grenade enamel", new Color(0.19f, 0.23f, 0.12f), 0.25f, .30f);
            _sight = Material("Sight ivory", new Color(0.84f, 0.82f, 0.6f), 0f);
            if (smg != null)
            {
                _weapons.Add(EquipmentType.Gun, new Weapon { Root = smg.transform, Muzzle = muzzle });
                var sights = NewRoot("Thompson iron sights", smg.transform);
                sights.localRotation = Quaternion.Euler(0f, 180f, 0f);
                IronSights(sights, 0.10f, 0.12f, 0.56f);
            }
            if (camera != null)
                _weapons.Add(EquipmentType.Camera, new Weapon { Root = camera.transform, Muzzle = lens });
            BuildPistol();
            BuildRifle();
            BuildMachineGun();
            BuildGrenade();
            BuildRocket();
            BuildHeavyGun();
            BuildLeftGrenade(leftParent, smg);
            var hand = smg ? smg.transform.Find("RightHand_GunPose") : null;
            if (hand)
            {
                foreach (var pair in _weapons)
                {
                    if (pair.Key == EquipmentType.Camera || pair.Key == EquipmentType.Gun) continue;
                    var grip = Object.Instantiate(hand.gameObject, pair.Value.Root, false).transform;
                    grip.name = "Hua Chenglong - right hand";
                    grip.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    grip.localPosition = pair.Key == EquipmentType.HeavyGun ? new Vector3(.095f, .035f, -.15f) :
                        pair.Key == EquipmentType.Grenade ? new Vector3(0, .073f, .018f) : new Vector3(0f, -.012f, 0f);
                }
            }
        }

        private static Material SourceMaterial(GameObject source, string suffix)
        {
            if (!source) return null;
            foreach (var renderer in source.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material && material.name.EndsWith("_" + suffix, System.StringComparison.Ordinal))
                        return material;
            return null;
        }

        private Material Material(string name, Color color, float metallic, float smoothness = .38f)
        {
            var material = CombatGeometry.MakeMaterial(name, color, false);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            _materials.Add(material);
            return material;
        }

        private Transform NewRoot(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            _owned.Add(go);
            return go.transform;
        }

        private Transform Begin(EquipmentType kind, string name, Vector3 muzzle)
        {
            var root = NewRoot(name, _parent);
            var point = new GameObject("MuzzlePoint").transform;
            point.SetParent(root, false);
            point.localPosition = muzzle;
            _weapons.Add(kind, new Weapon { Root = root, Muzzle = point });
            root.gameObject.SetActive(false);
            return root;
        }

        private void Box(Transform root, string name, Vector3 position, Vector3 size, Material material,
            float pitch = 0f)
        {
            var t = CombatGeometry.Primitive(root, name, PrimitiveType.Cube, position, size, material);
            if (Mathf.Min(size.x, Mathf.Min(size.y, size.z)) >= .022f)
                t.GetComponent<MeshFilter>().sharedMesh = _rounded;
            t.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        // Shared chamfered silhouette; the flat centre retains the existing PBR atlas UVs.
        private static Mesh RoundedBlock()
        {
            var vertices = new List<Vector3>(); var normals = new List<Vector3>();
            var uvs = new List<Vector2>(); var indices = new List<int>();
            float[] grid = { -.5f, -.42f, .42f, .5f };
            foreach (var face in new[] { Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                Vector3 u = Mathf.Abs(face.y) > .5f ? Vector3.right : Vector3.Cross(Vector3.up, face);
                Vector3 v = Vector3.Cross(face, u);
                int first = vertices.Count;
                foreach (float y in grid) foreach (float x in grid)
                {
                    Vector3 outer = face * .5f + u * x + v * y;
                    var core = new Vector3(Mathf.Clamp(outer.x,-.42f,.42f), Mathf.Clamp(outer.y,-.42f,.42f), Mathf.Clamp(outer.z,-.42f,.42f));
                    var n = (outer-core).normalized;
                    vertices.Add(core + n * .08f); normals.Add(n); uvs.Add(new Vector2(x+.5f, y+.5f));
                }
                for (int y=0; y<3; y++) for (int x=0; x<3; x++)
                {
                    int a=first+y*4+x;
                    indices.Add(a); indices.Add(a+1); indices.Add(a+5);
                    indices.Add(a); indices.Add(a+5); indices.Add(a+4);
                }
            }
            var mesh = new Mesh { name = "Shared worn equipment edge" };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uvs); mesh.SetTriangles(indices,0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }

        private void Tube(Transform root, string name, Vector3 position, float radius, float length,
            Material material)
        {
            var t = CombatGeometry.Primitive(root, name, PrimitiveType.Cylinder, position,
                new Vector3(radius * 2f, length * 0.5f, radius * 2f), material);
            t.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private void Bore(Transform root, Vector3 muzzle, float radius)
        {
            Tube(root, "Dark recessed muzzle", muzzle - Vector3.forward * 0.001f, radius, 0.002f, _black);
        }

        private void IronSights(Transform root, float height, float rear, float front)
        {
            // Two separated rear ears leave a genuinely open notch, not a solid plate.
            Box(root, "Rear sight left", new Vector3(-0.012f, height, rear), new Vector3(0.009f, 0.024f, 0.018f), _steel);
            Box(root, "Rear sight right", new Vector3(0.012f, height, rear), new Vector3(0.009f, 0.024f, 0.018f), _steel);
            Box(root, "Front sight post", new Vector3(0f, height, front), new Vector3(0.007f, 0.024f, 0.013f), _steel);
            Box(root, "Front sight bead", new Vector3(0f, height + 0.006f, front - 0.007f),
                new Vector3(0.004f, 0.005f, 0.002f), _sight);
        }

        private void TriggerGuard(Transform root, float z)
        {
            Box(root, "Trigger", new Vector3(0f, -0.025f, z), new Vector3(0.007f, 0.035f, 0.012f), _steel, -15f);
            Box(root, "Guard front", new Vector3(0f, -0.034f, z + 0.033f), new Vector3(0.012f, 0.058f, 0.009f), _steel);
            Box(root, "Guard base", new Vector3(0f, -0.06f, z + 0.009f), new Vector3(0.012f, 0.009f, 0.055f), _steel);
        }

        private void BuildPistol()
        {
            // High-detail sculpted Mauser C96 Broomhandle pistol (0.31m) for close-up VR inspection.
            var p = Begin(EquipmentType.Pistol, "Mauser C96 pistol - 0.31m", new Vector3(0f, 0.052f, 0.275f));
            // Stepped machined receiver + recessed frame side reliefs
            Box(p, "Receiver", new Vector3(0f, 0.022f, 0.036f), new Vector3(0.033f, 0.054f, 0.146f), _steel);
            Box(p, "Receiver upper shroud", new Vector3(0f, 0.052f, 0.068f), new Vector3(0.036f, 0.028f, 0.156f), _steel);
            foreach (int side in new[] { -1, 1 })
                Box(p, "Milled frame recess", new Vector3(side * 0.017f, 0.022f, 0.030f), new Vector3(0.002f, 0.030f, 0.092f), _black);
            // Tapered octagonal breech + stepped cylindrical Mauser C96 barrel + crown bushing
            Tube(p, "Breech chamber", new Vector3(0f, 0.052f, 0.155f), 0.0155f, 0.048f, _steel);
            Tube(p, "Long pistol barrel", new Vector3(0f, 0.052f, 0.222f), 0.0112f, 0.106f, _steel);
            Tube(p, "Barrel bushing", new Vector3(0f, 0.052f, 0.264f), 0.0132f, 0.020f, _steel);
            // Beveled 10-round integral box magazine ahead of trigger guard
            Box(p, "Integral magazine", new Vector3(0f, -0.022f, 0.104f), new Vector3(0.031f, 0.078f, 0.054f), _steel);
            Box(p, "Magazine floorplate", new Vector3(0f, -0.062f, 0.104f), new Vector3(0.034f, 0.009f, 0.058f), _black);
            foreach (int side in new[] { -1, 1 })
                Box(p, "Magazine flute", new Vector3(side * 0.016f, -0.022f, 0.104f), new Vector3(0.002f, 0.054f, 0.030f), _black);
            // Contoured sculpted walnut Broomhandle grip + carved horizontal grooves + lanyard ring
            var grip = new GameObject("Broomhandle walnut grip");
            grip.transform.SetParent(p, false);
            grip.AddComponent<MeshFilter>().sharedMesh = BuildBroomhandleMesh();
            grip.AddComponent<MeshRenderer>().sharedMaterial = _wood;
            for (int i = 0; i < 8; i++)
                Box(p, "Grip rib", new Vector3(0f, -0.030f - i * 0.012f, -0.012f - i * 0.004f),
                    new Vector3(0.033f, 0.003f, 0.039f), _black, -22f);
            foreach (int side in new[] { -1, 1 })
                CombatGeometry.Primitive(p, "Slotted grip screw", PrimitiveType.Sphere,
                    new Vector3(side * 0.0185f, -0.054f, -0.016f), new Vector3(0.0035f, 0.0085f, 0.0085f), _brass);
            Box(p, "Pommel steel cap", new Vector3(0f, -0.130f, -0.044f), new Vector3(0.030f, 0.012f, 0.036f), _steel, -22f);
            CombatGeometry.Primitive(p, "Lanyard ring", PrimitiveType.Cylinder,
                new Vector3(0f, -0.144f, -0.049f), new Vector3(0.018f, 0.0035f, 0.018f), _steel).localRotation = Quaternion.Euler(0f, 0f, 90f);
            // Bolt assembly, stripper clip guide, dual cocking ears, ring hammer & safety lever
            Box(p, "Recessed bolt", new Vector3(0f, 0.056f, 0.034f), new Vector3(0.022f, 0.018f, 0.104f), _black);
            Box(p, "Ejection port shadow", new Vector3(0f, 0.066f, 0.072f), new Vector3(0.018f, 0.004f, 0.048f), _black);
            Box(p, "Extractor", new Vector3(0.015f, 0.063f, 0.058f), new Vector3(0.004f, 0.006f, 0.056f), _steel);
            foreach (int side in new[] { -1, 1 })
                Box(p, "Bolt cocking ear", new Vector3(side * 0.019f, 0.055f, -0.022f), new Vector3(0.009f, 0.018f, 0.020f), _steel);
            // Ring-hammer + serrated spur
            CombatGeometry.Primitive(p, "Ring hammer", PrimitiveType.Cylinder,
                new Vector3(0f, 0.052f, -0.048f), new Vector3(0.022f, 0.007f, 0.022f), _steel).localRotation = Quaternion.Euler(0f, 0f, 90f);
            Box(p, "Safety lever", new Vector3(-0.021f, 0.040f, -0.034f), new Vector3(0.018f, 0.007f, 0.014f), _steel);
            // Graduated Mauser tangent rear sight ramp + clean open sight notch + blade front sight
            Box(p, "Tangent sight ramp", new Vector3(0f, 0.070f, 0.095f), new Vector3(0.018f, 0.014f, 0.048f), _steel, -10f);
            Box(p, "Tangent slider", new Vector3(0f, 0.076f, 0.088f), new Vector3(0.022f, 0.008f, 0.012f), _brass);
            TriggerGuard(p, 0.038f);
            IronSights(p, 0.074f, 0.068f, 0.258f);
            Bore(p, new Vector3(0f, 0.052f, 0.275f), 0.0075f);
        }

        private static Mesh BuildBroomhandleMesh()
        {
            // Smooth 16-segment curved teardrop loft matching the authentic Mauser C96 broomhandle grip.
            var centers = new[]
            {
                new Vector3(0f, -0.012f, -0.002f),
                new Vector3(0f, -0.040f, -0.011f),
                new Vector3(0f, -0.072f, -0.022f),
                new Vector3(0f, -0.104f, -0.034f),
                new Vector3(0f, -0.128f, -0.043f),
            };
            var radii = new[]
            {
                new Vector2(0.0165f, 0.022f),
                new Vector2(0.0175f, 0.023f),
                new Vector2(0.0170f, 0.022f),
                new Vector2(0.0155f, 0.020f),
                new Vector2(0.0145f, 0.018f),
            };
            const int segs = 16;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int r = 0; r < centers.Length; r++)
            {
                for (int s = 0; s <= segs; s++)
                {
                    float a = s * Mathf.PI * 2f / segs;
                    float x = Mathf.Cos(a) * radii[r].x;
                    float z = Mathf.Sin(a) * radii[r].y;
                    verts.Add(centers[r] + new Vector3(x, z * 0.28f, z * 0.96f));
                    uvs.Add(new Vector2(s / (float)segs, r / (float)(centers.Length - 1)));
                }
            }
            for (int r = 0; r < centers.Length - 1; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int a = r * (segs + 1) + s, b = a + 1, c = a + segs + 1, d = c + 1;
                    tris.AddRange(new[] { a, b, c, b, d, c });
                }
            }
            var mesh = new Mesh { name = "MauserC96_Broomhandle" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private void BuildRifle()
        {
            var p = Begin(EquipmentType.Rifle, "Bolt action rifle - 1.10m", new Vector3(0f, 0.045f, 0.77f));
            Box(p, "Full length walnut stock", new Vector3(0f, 0.0f, 0.2f), new Vector3(0.054f, 0.059f, 0.76f), _wood);
            Box(p, "Shoulder butt", new Vector3(0f, -0.032f, -0.22f), new Vector3(0.048f, 0.113f, 0.22f), _wood, -6f);
            Box(p, "Butt plate", new Vector3(0f, -0.043f, -0.331f), new Vector3(0.05f, 0.114f, 0.009f), _steel);
            Tube(p, "Rifle barrel", new Vector3(0f, 0.045f, 0.39f), 0.013f, 0.76f, _steel);
            Tube(p, "Bolt action", new Vector3(0f, 0.047f, 0.02f), 0.024f, 0.18f, _steel);
            Box(p, "Bolt lever", new Vector3(0.037f, 0.04f, -0.018f), new Vector3(0.064f, 0.012f, 0.013f), _steel);
            CombatGeometry.Primitive(p, "Bolt knob", PrimitiveType.Sphere, new Vector3(0.071f, 0.04f, -0.018f), Vector3.one * 0.025f, _steel);
            for (int i = 0; i < 2; i++)
                Box(p, "Barrel band", new Vector3(0f, 0.008f, 0.36f + i * 0.18f), new Vector3(0.058f, 0.076f, 0.018f), _steel);
            TriggerGuard(p, -0.036f);
            IronSights(p, 0.09f, 0.08f, 0.71f);
            Bore(p, new Vector3(0f, 0.045f, 0.77f), 0.007f);
        }

        private void BuildMachineGun()
        {
            var p = Begin(EquipmentType.MachineGun, "ZB-26 light machine gun - 1.13m", new Vector3(0f, 0.055f, 0.83f));
            Box(p, "ZB receiver", new Vector3(0f, 0.026f, 0.12f), new Vector3(0.074f, 0.093f, 0.39f), _steel);
            Box(p, "Shoulder stock", new Vector3(0f, -0.019f, -0.2f), new Vector3(0.051f, 0.11f, 0.24f), _wood);
            Box(p, "Pistol grip", new Vector3(0f, -0.09f, -0.01f), new Vector3(0.047f, 0.123f, 0.058f), _wood, -18f);
            Box(p, "Straight top box magazine", new Vector3(0f, 0.187f, 0.13f), new Vector3(0.032f, 0.23f, 0.085f), _steel);
            Box(p, "Magazine top lip", new Vector3(0f, 0.304f, 0.13f), new Vector3(0.037f, 0.008f, 0.091f), _black);
            Tube(p, "Gas cylinder", new Vector3(0f, 0.006f, 0.48f), 0.017f, 0.4f, _steel);
            Tube(p, "Long heavy barrel", new Vector3(0f, 0.055f, 0.55f), 0.022f, 0.56f, _steel);
            for (int i = 0; i < 10; i++)
                Tube(p, "Barrel cooling fin", new Vector3(0f, 0.055f, 0.35f + i * 0.029f), 0.028f, 0.009f, _steel);
            Box(p, "Carry handle", new Vector3(0.065f, 0.14f, 0.27f), new Vector3(0.025f, 0.025f, 0.17f), _wood, -15f);
            Bipod(p, 0.65f, 0.28f);
            var sightRoot = new GameObject("Offset ZB sights").transform;
            sightRoot.SetParent(p, false);
            sightRoot.localPosition = new Vector3(-0.05f, 0f, 0f);
            IronSights(sightRoot, 0.106f, 0f, 0.77f);
            TriggerGuard(p, 0.055f);
            Bore(p, new Vector3(0f, 0.055f, 0.83f), 0.013f);
        }

        private void Bipod(Transform root, float z, float length)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var leg = CombatGeometry.Primitive(root, "Bipod leg", PrimitiveType.Cube,
                    new Vector3(side * 0.07f, -length * 0.43f, z),
                    new Vector3(0.015f, length, 0.018f), _steel);
                leg.localRotation = Quaternion.Euler(0f, 0f, side * 25f);
            }
        }

        private void BuildGrenade()
        {
            var p = Begin(EquipmentType.Grenade, "Stick grenade - 0.35m", new Vector3(0f, 0.03f, 0.27f));
            GrenadeGeometry(p);
        }

        private void GrenadeGeometry(Transform p)
        {
            Tube(p, "Wood handle", new Vector3(0f, 0.03f, 0.025f), 0.021f, 0.26f, _wood);
            Tube(p, "Explosive head", new Vector3(0f, 0.03f, 0.207f), 0.043f, 0.105f, _olive);
            Tube(p, "Screw cap", new Vector3(0f, 0.03f, -0.105f), 0.024f, 0.021f, _steel);
            Tube(p, "Head rim", new Vector3(0f, 0.03f, 0.256f), 0.046f, 0.013f, _steel);
            Box(p, "Safety clip", new Vector3(0.04f, 0.03f, 0.19f), new Vector3(0.008f, 0.035f, 0.08f), _steel);
            for (int i = 0; i < 3; i++)
                Tube(p, "Pressed head band", new Vector3(0f, .03f, .172f + i * .033f), .044f, .0035f, _steel);
        }

        private void BuildLeftGrenade(Transform leftParent, GameObject handSource)
        {
            if (leftParent == null) return;
            _leftGrenade = NewRoot("Left hand independent grenade", leftParent);
            GrenadeGeometry(_leftGrenade);
            LeftGrenadeRelease = new GameObject("LeftGrenadeRelease").transform;
            LeftGrenadeRelease.SetParent(_leftGrenade, false);
            LeftGrenadeRelease.localPosition = new Vector3(0f, .03f, .18f);
            var hand = handSource ? handSource.transform.Find("RightHand_GunPose") : null;
            if (hand != null)
            {
                var mirror = NewRoot("Left hand mirrored mesh", _leftGrenade);
                mirror.localScale = new Vector3(-1f, 1f, 1f);
                var leftHand = Object.Instantiate(hand.gameObject, mirror, false).transform;
                leftHand.name = "Hua Chenglong - left grenade hand";
                leftHand.localRotation = Quaternion.Euler(0f, 180f, 0f);
                leftHand.localPosition = new Vector3(0f, -.025f, -.01f);
            }
            _leftGrenade.gameObject.SetActive(false);
        }

        private void BuildRocket()
        {
            var p = Begin(EquipmentType.Rocket, "Shoulder rocket launcher - 1.30m", new Vector3(0f, 0.07f, 0.86f));
            Tube(p, "Launcher tube", new Vector3(0f, 0.07f, 0.21f), 0.053f, 1.3f, _olive);
            Tube(p, "Rear reinforcement", new Vector3(0f, 0.07f, -0.395f), 0.068f, 0.08f, _steel);
            Tube(p, "Muzzle reinforcement", new Vector3(0f, 0.07f, 0.83f), 0.061f, 0.06f, _steel);
            Box(p, "Trigger grip", new Vector3(0f, -0.065f, 0f), new Vector3(0.042f, 0.15f, 0.065f), _wood, -12f);
            Box(p, "Forward grip", new Vector3(0f, -0.06f, 0.35f), new Vector3(0.04f, 0.15f, 0.058f), _wood);
            Box(p, "Shoulder pad", new Vector3(0f, -0.004f, -0.245f), new Vector3(0.075f, 0.055f, 0.19f), _black);
            IronSights(p, 0.15f, 0.05f, 0.67f);
            Bore(p, new Vector3(0f, 0.07f, 0.861f), 0.047f);
        }

        private void BuildHeavyGun()
        {
            var p = Begin(EquipmentType.HeavyGun, "Tripod water cooled heavy gun - 1.05m", new Vector3(0f, 0.06f, 0.85f));
            Box(p, "Heavy receiver", new Vector3(0f, 0.01f, 0.05f), new Vector3(0.14f, 0.16f, 0.38f), _steel);
            Tube(p, "Water jacket", new Vector3(0f, 0.06f, 0.5f), 0.065f, 0.55f, _steel);
            Tube(p, "Heavy barrel", new Vector3(0f, 0.06f, 0.785f), 0.025f, 0.13f, _steel);
            Tube(p, "Jacket collar", new Vector3(0f, 0.06f, 0.235f), 0.072f, 0.025f, _black);
            Box(p, "Ammunition box", new Vector3(-0.2f, -0.028f, 0.09f), new Vector3(0.16f, 0.22f, 0.25f), _olive);
            for (int i = 0; i < 7; i++)
                Tube(p, "Feed belt cartridge", new Vector3(-0.09f - i * 0.019f, 0.07f, 0.08f), 0.006f, 0.075f, _brass);
            for (int side = -1; side <= 1; side += 2)
                Box(p, "Spade grip", new Vector3(side * 0.095f, 0f, -0.155f), new Vector3(0.032f, 0.13f, 0.04f), _wood);
            IronSights(p, 0.145f, -0.03f, 0.72f);
            Bore(p, new Vector3(0f, 0.06f, 0.85f), 0.016f);
            _tripod = NewRoot("Heavy gun fixed tripod", null);
            Tube(_tripod, "Pivot", Vector3.zero, 0.05f, 0.16f, _steel);
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.PI * 2f / 3f;
                Vector3 foot = new Vector3(Mathf.Sin(angle) * 0.52f, -1.24f, Mathf.Cos(angle) * 0.52f);
                var leg = CombatGeometry.Primitive(_tripod, "Tripod leg", PrimitiveType.Cube, foot * 0.5f,
                    new Vector3(0.038f, 0.038f, foot.magnitude), _steel);
                leg.localRotation = Quaternion.LookRotation(foot);
            }
            _tripod.gameObject.SetActive(false);
        }

        public void MoveMount(float rigZ)
        {
            _mountPosition = new Vector3(0f, 1.3f, rigZ - 0.65f);
            _tripod.position = _mountPosition;
        }

        public void SetEquipment(EquipmentType equipment, bool visible)
        {
            _equipment = equipment;
            foreach (var pair in _weapons)
            {
                bool active = visible && pair.Key == equipment;
                if (pair.Value.Root.gameObject.activeSelf != active) pair.Value.Root.gameObject.SetActive(active);
            }
            _tripod.gameObject.SetActive(visible && equipment == EquipmentType.HeavyGun);
        }

        public void ApplyPose(Pose aim)
        {
            if (_equipment == EquipmentType.Gun || _equipment == EquipmentType.Camera) return;
            if (!_weapons.TryGetValue(_equipment, out var weapon)) return;
            weapon.Root.SetPositionAndRotation(_equipment == EquipmentType.HeavyGun ? _mountPosition : aim.position, aim.rotation);
        }

        public void ApplyLeftGrenadePose(Pose pose, bool visible)
        {
            if (_leftGrenade == null) return;
            if (visible) _leftGrenade.SetPositionAndRotation(pose.position, pose.rotation);
            if (_leftGrenade.gameObject.activeSelf != visible) _leftGrenade.gameObject.SetActive(visible);
        }

        public void Dispose()
        {
            foreach (var go in _owned)
                if (go != null) Object.Destroy(go);
            foreach (var material in _materials)
                if (material != null) Object.Destroy(material);
            if (_rounded) Object.Destroy(_rounded);
            _owned.Clear();
            _materials.Clear();
        }
    }

    internal static class CombatGeometry
    {
        public static Material MakeMaterial(string name, Color color, bool luminous)
        {
            var shader = Shader.Find(luminous ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (luminous && material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color);
            }
            return material;
        }

        public static Material MakeOverlayMaterial(string name, Color color)
        {
            // Resources.Load keeps this runtime-only shader in Android builds. The pass is stereo-aware,
            // ZTest Always / ZWrite Off; visibility is separately constrained by the observer-to-contact query.
            var shader = Resources.Load<Shader>("ShanghaiVR/StereoOverlayUnlit");
            if (shader == null) throw new System.InvalidOperationException("Stereo reticle shader is missing.");
            var material = new Material(shader) { name = name, renderQueue = 4000 };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            return material;
        }

        public static Transform Primitive(Transform parent, string name, PrimitiveType type,
            Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = 2; // Ignore Raycast: purely visual, including the frame before Destroy completes.
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            var collider = go.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = !name.Contains("effect");
            return go.transform;
        }
    }
}
