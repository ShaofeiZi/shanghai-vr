using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    // Weapon-kit nodes use controller-local metres and +Z, without the SMG's legacy yaw correction.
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
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private sealed class BorrowedHandPose
        {
            public Transform Pose;
            public Transform Parent;
            public string Name;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public bool Active;
        }

        private readonly List<BorrowedHandPose> _borrowedHandPoses = new List<BorrowedHandPose>();
        private bool _disposed;
        private readonly Material _steel;
        private readonly Material _bluedSteel;
        private readonly Material _wood;
        private readonly Material _beechWood;
        private readonly Material _black;
        private readonly Material _brass;
        private readonly Material _olive;
        private readonly Material _sight;
        private readonly Material _lens;
        private readonly Material _canvas;
        private readonly Transform _parent;
        private readonly GameObject _weaponsKit;
        private readonly Mesh _rounded;
        private Transform _tripod;
        private Transform _pistolBolt;
        private Transform _pistolHammer;
        private Transform _leftGrenade;
        private Transform _leftIdleHand;
        private Camera _scopeCamera;
        private Transform _scopePip;
        // Head transform that carries the enlarged scope picture while the scope is open.
        public Transform ScopeHead { get; set; }
        private RenderTexture _scopeRT;
        private MeshRenderer _scopeOcularRenderer;
        private Material _scopeLiveMat;
        private Material _scopeGlassMat;
        private Transform _scopeOcular;
        private Transform _scopeReticle;
        private bool _weaponsVisible;
        private bool _leftGrenadeVisible;
        private Vector3 _mountPosition;
        private EquipmentType _equipment;

        public Transform ActiveTransform => _weapons.TryGetValue(_equipment, out var w) ? w.Root : null;
        public Transform ActiveMuzzle => _weapons.TryGetValue(_equipment, out var w) ? w.Muzzle : null;
        public Transform LeftGrenadeTransform => _leftGrenade;
        public Transform LeftGrenadeRelease { get; private set; }
        public Vector3 ScopeOcularPosition => _scopeOcular != null ? _scopeOcular.position : Vector3.zero;

        public ShanghaiWeaponVisuals(Transform parent, GameObject smg, Transform muzzle,
            GameObject camera, Transform lens, Transform leftParent = null, GameObject weaponsKit = null)
        {
            _parent = parent;
            _weaponsKit = weaponsKit;
            _rounded = RoundedBlock();
            _steel = SourceMaterial(smg, "GunSteel") ?? Material("Blued steel", new Color(0.11f, 0.14f, 0.16f), 0.8f);
            _bluedSteel = Material("Deep blued ordnance steel", new Color(0.13f, 0.15f, 0.18f), 0.84f, .52f);
            _wood = SourceMaterial(smg, "WalnutWood") ?? Material("Oiled walnut", new Color(0.26f, 0.105f, 0.045f), 0.05f);
            _beechWood = Material("Turned beechwood", new Color(0.46f, 0.31f, 0.17f), 0.02f, .26f);
            _black = Material("Bore and rubber", new Color(0.025f, 0.03f, 0.035f), 0.15f, .22f);
            _brass = SourceMaterial(smg, "AgedBrass") ?? Material("Cartridge brass", new Color(0.67f, 0.44f, 0.13f), 0.7f, .48f);
            _olive = Material("Grenade enamel", new Color(0.20f, 0.24f, 0.14f), 0.30f, .34f);
            _sight = Material("Sight ivory", new Color(0.84f, 0.82f, 0.6f), 0f);
            // Opaque coated glass avoids an extra transparent pass in stereo while retaining sharp PBR reflections.
            _lens = Material("Coated optical glass", new Color(0.035f, 0.12f, 0.15f), 0.42f, .94f);
            _canvas = Material("Waxed canvas webbing", new Color(0.24f, 0.215f, 0.13f), 0f, .18f);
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
                SetLayerRecursive(hand, 2);
                foreach (var pair in _weapons)
                {
                    if (pair.Key == EquipmentType.Camera || pair.Key == EquipmentType.Gun) continue;
                    var grip = Object.Instantiate(hand.gameObject, pair.Value.Root, false).transform;
                    grip.name = "Hua Chenglong - right hand";
                    grip.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    grip.localPosition = RightHandGripOffset(pair.Key);
                    SetLayerRecursive(grip, 2);
                }
            }
        }

        private static void SetLayerRecursive(Transform root, int layer)
        {
            if (root == null) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        private static Vector3 RightHandGripOffset(EquipmentType equipment)
        {
            switch (equipment)
            {
                case EquipmentType.Pistol: return new Vector3(-0.009f, 0.014f, -0.014f);
                case EquipmentType.Rifle: return new Vector3(-0.006f, 0.016f, -0.018f);
                case EquipmentType.MachineGun: return new Vector3(-0.008f, 0.012f, -0.006f);
                case EquipmentType.Rocket: return new Vector3(-0.007f, 0.026f, 0.005f);
                case EquipmentType.HeavyGun: return new Vector3(0.056f, 0.082f, -0.135f);
                case EquipmentType.Grenade: return new Vector3(-0.006f, 0.056f, 0.012f);
                default: return new Vector3(0f, -0.012f, 0f);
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

        private bool TryCloneWeapon(Transform root, string suffix)
        {
            if (_weaponsKit == null) return false;
            var source = _weaponsKit.transform.Find("Weapon_" + suffix);
            if (source == null) return false;
            // Begin/NewRoot owns the parent and Dispose destroys its entire cloned hierarchy.
            // Meshes/materials remain shared imported assets, never owned runtime resources.
            var clone = Object.Instantiate(source.gameObject, root, false);
            clone.name = source.name;
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;
            foreach (var child in clone.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = 2;
            foreach (var renderer in clone.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
            foreach (var collider in clone.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            clone.SetActive(true); // The source kit may be an inactive template.
            return true;
        }

        private void AttachKar98kScope(Transform root)
        {
            var scope = NewRoot("ZF39 4x optical scope", root);
            const float y = 0.095f;
            Box(scope, "Scope rear claw mount", new Vector3(0f, 0.068f, 0.062f), new Vector3(0.014f, 0.042f, 0.018f), _bluedSteel);
            Box(scope, "Scope front claw mount", new Vector3(0f, 0.068f, 0.176f), new Vector3(0.014f, 0.042f, 0.018f), _bluedSteel);
            Ring(scope, "Scope rear ring", new Vector3(0f, y, 0.062f), 0.0155f, 0.0125f, 0.014f, _bluedSteel, 16);
            Ring(scope, "Scope front ring", new Vector3(0f, y, 0.176f), 0.0155f, 0.0125f, 0.014f, _bluedSteel, 16);

            Loft(scope, "ZF39 scope tube", new[]
            {
                new Vector3(0f, y, -0.024f),
                new Vector3(0f, y, 0.022f),
                new Vector3(0f, y, 0.044f),
                new Vector3(0f, y, 0.195f),
                new Vector3(0f, y, 0.228f),
                new Vector3(0f, y, 0.278f)
            }, new[]
            {
                new Vector2(0.0185f, 0.0185f),
                new Vector2(0.0185f, 0.0185f),
                new Vector2(0.0130f, 0.0130f),
                new Vector2(0.0130f, 0.0130f),
                new Vector2(0.0205f, 0.0205f),
                new Vector2(0.0205f, 0.0205f)
            }, _bluedSteel, 18);

            Box(scope, "Elevation turret", new Vector3(0f, y + 0.018f, 0.118f), new Vector3(0.012f, 0.016f, 0.012f), _brass);
            Box(scope, "Windage turret", new Vector3(0.017f, y, 0.118f), new Vector3(0.014f, 0.011f, 0.011f), _brass);

            _scopeGlassMat = Material("ZF39 ocular lens", new Color(0.10f, 0.16f, 0.20f, 1f), 0.15f, 0.92f);
            // Eyepiece hood ring frames the lens cleanly while the circular ocular disc & reticle sit strictly inside the 0.030m bezel bore.
            Ring(scope, "Ocular eyepiece bezel", new Vector3(0f, y, -0.026f), 0.0190f, 0.0150f, 0.006f, _bluedSteel, 18);
            // Circular disc facing -Z (toward the player's eye) so the live scope feed never spills outside the circular eyepiece bezel.
            var ocularMesh = CreateCircularDiscMesh("ZF39 ocular lens disc", 0.5f, 28);
            var ocular = MeshPart(scope, "Ocular lens", ocularMesh, _scopeGlassMat);
            ocular.localPosition = new Vector3(0f, y, -0.0252f);
            ocular.localRotation = Quaternion.identity;
            ocular.localScale = new Vector3(0.0296f, 0.0296f, 1f);
            _scopeOcular = ocular;
            _scopeOcularRenderer = ocular.GetComponent<MeshRenderer>();
            Box(scope, "Objective lens", new Vector3(0f, y, 0.2792f), new Vector3(0.032f, 0.032f, 0.002f), _scopeGlassMat);
            _scopeReticle = NewRoot("ZF39 Reticle", scope);
            _scopeReticle.localPosition = new Vector3(0f, y, -0.0260f);
            Box(_scopeReticle, "Reticle vertical post", new Vector3(0f, -0.0055f, 0f), new Vector3(0.0014f, 0.012f, 0.0008f), _black);
            Box(_scopeReticle, "Reticle horizontal bar", Vector3.zero, new Vector3(0.022f, 0.0011f, 0.0008f), _black);

            _scopeRT = new RenderTexture(256, 256, 16)
            {
                name = "Kar98k_ScopeRT",
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false,
            };
            var unlit = CombatGeometry.ResolveShader(true);
            _scopeLiveMat = new Material(unlit) { name = "ZF39 live scope feed" };
            if (_scopeLiveMat.HasProperty("_BaseMap")) _scopeLiveMat.SetTexture("_BaseMap", _scopeRT);
            if (_scopeLiveMat.HasProperty("_MainTex")) _scopeLiveMat.SetTexture("_MainTex", _scopeRT);
            if (_scopeLiveMat.HasProperty("_BaseColor")) _scopeLiveMat.SetColor("_BaseColor", Color.white);
            _materials.Add(_scopeLiveMat);

            var camGo = new GameObject("ZF39 Scope Camera") { layer = 2 };
            camGo.transform.SetParent(scope, false);
            camGo.transform.localPosition = new Vector3(0f, y, 0.285f);
            camGo.transform.localRotation = Quaternion.identity;
            _scopeCamera = camGo.AddComponent<Camera>();
            _scopeCamera.fieldOfView = 16f;
            _scopeCamera.nearClipPlane = 0.05f;
            _scopeCamera.farClipPlane = 160f;
            _scopeCamera.cullingMask = ~(1 << 2);
            _scopeCamera.targetTexture = _scopeRT;
            _scopeCamera.stereoTargetEye = StereoTargetEyeMask.None;
            _scopeCamera.depth = -10f;
            _scopeCamera.allowHDR = false;
            _scopeCamera.allowMSAA = false;
            var scopeCameraData = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            scopeCameraData.allowXRRendering = false;
            scopeCameraData.renderPostProcessing = false;
            scopeCameraData.requiresDepthTexture = false;
            scopeCameraData.requiresColorTexture = false;
            scopeCameraData.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
            _scopeCamera.enabled = false;

            // The 6cm ocular covers only a few degrees at normal holding distance on a headset, which made the open
            // scope look smaller than the naked eye. While the scope is open the same live feed is also shown on a
            // disc carried in front of the eyes, where the 6.5-degree picture reads as a real magnified view.
            _scopePip = new GameObject("ZF39 Scope Picture-in-Picture").transform;
            var pipFrame = MeshPart(_scopePip, "Picture bezel", CreateCircularDiscMesh("ZF39 PIP bezel", 0.5f, 40), _black);
            pipFrame.localPosition = new Vector3(0f, 0f, 0.0015f);
            pipFrame.localScale = new Vector3(0.142f, 0.142f, 1f);
            var pipPicture = MeshPart(_scopePip, "Picture", CreateCircularDiscMesh("ZF39 PIP picture", 0.5f, 40), _scopeLiveMat);
            pipPicture.localScale = new Vector3(0.134f, 0.134f, 1f);
            Box(_scopePip, "PIP reticle vertical", new Vector3(0f, 0f, -0.0015f), new Vector3(0.0012f, 0.134f, 0.0004f), _black);
            Box(_scopePip, "PIP reticle horizontal", new Vector3(0f, 0f, -0.0015f), new Vector3(0.134f, 0.0012f, 0.0004f), _black);
            foreach (var pipRenderer in _scopePip.GetComponentsInChildren<MeshRenderer>(true))
            {
                pipRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pipRenderer.receiveShadows = false;
            }
            _scopePip.gameObject.SetActive(false);
        }

        private static Mesh CreateCircularDiscMesh(string name, float radius, int segments)
        {
            var vertices = new Vector3[segments + 1];
            var normals = new Vector3[segments + 1];
            var uvs = new Vector2[segments + 1];
            var triangles = new int[segments * 3];
            vertices[0] = Vector3.zero;
            normals[0] = Vector3.back;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float x = Mathf.Cos(angle) * radius;
                float y = Mathf.Sin(angle) * radius;
                vertices[i + 1] = new Vector3(x, y, 0f);
                normals[i + 1] = Vector3.back;
                uvs[i + 1] = new Vector2(0.5f + x / (2f * radius), 0.5f + y / (2f * radius));
                int next = i + 1 < segments ? i + 2 : 1;
                // Unity left-handed winding facing -Z (matches PrimitiveType.Quad):
                // Cross(v[next] - v[0], v[i+1] - v[0]) = (0, 0, -sin(dTheta)) -> Vector3.back (-Z).
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = next;
                triangles[i * 3 + 2] = i + 1;
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public void SetScopeActive(bool active, bool ads = false)
        {
            bool enable = active && _weaponsVisible && _equipment == EquipmentType.Rifle && _scopeCamera != null;
            if (_scopeCamera != null)
            {
                if (_scopeCamera.enabled != enable) _scopeCamera.enabled = enable;
                float targetFov = enable && ads ? 6.5f : 16f;
                if (!Mathf.Approximately(_scopeCamera.fieldOfView, targetFov))
                    _scopeCamera.fieldOfView = targetFov;
            }
            if (_scopePip != null)
            {
                Transform head = ScopeHead;
                bool showPicture = enable && ads && head != null;
                if (_scopePip.gameObject.activeSelf != showPicture) _scopePip.gameObject.SetActive(showPicture);
                if (showPicture)
                {
                    _scopePip.SetPositionAndRotation(head.position + head.forward * 0.28f, head.rotation);
                }
            }
            if (_scopeOcular != null)
            {
                // Keep ocular display strictly confined within the 0.030m circular eyepiece bezel during ADS.
                var targetScale = new Vector3(0.0296f, 0.0296f, 1f);
                if (_scopeOcular.localScale != targetScale) _scopeOcular.localScale = targetScale;
                var targetPos = new Vector3(0f, 0.095f, -0.0252f);
                if (_scopeOcular.localPosition != targetPos) _scopeOcular.localPosition = targetPos;
            }
            if (_scopeReticle != null)
            {
                var reticlePos = new Vector3(0f, 0.095f, -0.0260f);
                if (_scopeReticle.localPosition != reticlePos) _scopeReticle.localPosition = reticlePos;
                if (_scopeReticle.localScale != Vector3.one) _scopeReticle.localScale = Vector3.one;
            }
            if (_scopeOcularRenderer != null)
            {
                var targetMat = enable && _scopeLiveMat != null ? _scopeLiveMat : _scopeGlassMat;
                if (_scopeOcularRenderer.sharedMaterial != targetMat) _scopeOcularRenderer.sharedMaterial = targetMat;
            }
        }

        public void AlignScopeCamera(Vector3 aimPoint)
        {
            if (_scopeCamera == null || !_scopeCamera.enabled) return;
            Vector3 dir = aimPoint - _scopeCamera.transform.position;
            if (dir.sqrMagnitude <= 0.0001f) return;
            Vector3 up = _scopeCamera.transform.parent != null ? _scopeCamera.transform.parent.up : Vector3.up;
            _scopeCamera.transform.rotation = Quaternion.LookRotation(dir.normalized, up);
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

        private static Transform Rod(Transform root, string name, Vector3 start, Vector3 end,
            float radius, Material material)
        {
            Vector3 delta = end - start;
            var t = CombatGeometry.Primitive(root, name, PrimitiveType.Cylinder, (start + end) * 0.5f,
                new Vector3(radius * 2f, delta.magnitude * 0.5f, radius * 2f), material);
            t.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
            return t;
        }

        private Transform MeshPart(Transform root, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name) { layer = 2 };
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            _meshes.Add(mesh);
            return go.transform;
        }

        // Smooth, capped elliptical loft. Rings run along +Z; sixteen radial segments are enough
        // for close-up stocks and jacket ribs without importing high-density primitive spheres.
        private Transform Loft(Transform root, string name, Vector3[] centers, Vector2[] radii,
            Material material, int segments = 16)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int ring = 0; ring < centers.Length; ring++)
            {
                for (int s = 0; s <= segments; s++)
                {
                    float angle = s * Mathf.PI * 2f / segments;
                    vertices.Add(centers[ring] + new Vector3(Mathf.Cos(angle) * radii[ring].x,
                        Mathf.Sin(angle) * radii[ring].y, 0f));
                    uvs.Add(new Vector2(s / (float)segments, ring / (float)(centers.Length - 1)));
                }
            }
            for (int ring = 0; ring < centers.Length - 1; ring++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int a = ring * (segments + 1) + s;
                    int b = a + 1;
                    int c = a + segments + 1;
                    int d = c + 1;
                    triangles.AddRange(new[] { a, b, c, b, d, c });
                }
            }
            for (int end = 0; end < 2; end++)
            {
                int ring = end == 0 ? 0 : centers.Length - 1;
                int center = vertices.Count;
                vertices.Add(centers[ring]);
                uvs.Add(new Vector2(.5f, .5f));
                for (int s = 0; s <= segments; s++)
                {
                    float angle = s * Mathf.PI * 2f / segments;
                    Vector3 offset = new Vector3(Mathf.Cos(angle) * radii[ring].x,
                        Mathf.Sin(angle) * radii[ring].y, 0f);
                    vertices.Add(centers[ring] + offset);
                    uvs.Add(new Vector2(offset.x / (radii[ring].x * 2f) + .5f,
                        offset.y / (radii[ring].y * 2f) + .5f));
                }
                for (int s = 0; s < segments; s++)
                {
                    if (end == 0) triangles.AddRange(new[] { center, center + s + 2, center + s + 1 });
                    else triangles.AddRange(new[] { center, center + s + 1, center + s + 2 });
                }
            }
            var mesh = new Mesh { name = name + " mesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return MeshPart(root, name, mesh, material);
        }

        // A genuinely open, thin-walled tube with separate inner/outer surfaces and annular lips.
        // Independent lip vertices keep the machined ends crisp while the barrel remains smooth.
        private Transform HollowTube(Transform root, string name, Vector3 center,
            float backRadius, float frontRadius, float backInner, float frontInner,
            float length, Material material, int segments = 20)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float back = center.z - length * .5f;
            float front = center.z + length * .5f;

            System.Action<bool> addWall = inner =>
            {
                int first = vertices.Count;
                for (int end = 0; end < 2; end++)
                {
                    float radius = inner ? (end == 0 ? backInner : frontInner) :
                        (end == 0 ? backRadius : frontRadius);
                    float z = end == 0 ? back : front;
                    for (int s = 0; s <= segments; s++)
                    {
                        float angle = s * Mathf.PI * 2f / segments;
                        vertices.Add(new Vector3(center.x + Mathf.Cos(angle) * radius,
                            center.y + Mathf.Sin(angle) * radius, z));
                        uvs.Add(new Vector2(s / (float)segments, end));
                    }
                }
                for (int s = 0; s < segments; s++)
                {
                    int a = first + s, b = a + 1, c = a + segments + 1, d = c + 1;
                    if (inner) triangles.AddRange(new[] { a, c, b, b, c, d });
                    else triangles.AddRange(new[] { a, b, c, b, d, c });
                }
            };
            addWall(false);
            addWall(true);

            for (int end = 0; end < 2; end++)
            {
                int first = vertices.Count;
                float outer = end == 0 ? backRadius : frontRadius;
                float inner = end == 0 ? backInner : frontInner;
                float z = end == 0 ? back : front;
                for (int s = 0; s <= segments; s++)
                {
                    float angle = s * Mathf.PI * 2f / segments;
                    float cosine = Mathf.Cos(angle), sine = Mathf.Sin(angle);
                    vertices.Add(new Vector3(center.x + cosine * outer, center.y + sine * outer, z));
                    vertices.Add(new Vector3(center.x + cosine * inner, center.y + sine * inner, z));
                    uvs.Add(new Vector2(cosine * .5f + .5f, sine * .5f + .5f));
                    uvs.Add(new Vector2(cosine * inner / outer * .5f + .5f,
                        sine * inner / outer * .5f + .5f));
                }
                for (int s = 0; s < segments; s++)
                {
                    int a = first + s * 2, b = a + 1, c = a + 2, d = a + 3;
                    if (end == 0) triangles.AddRange(new[] { a, b, d, a, d, c });
                    else triangles.AddRange(new[] { a, c, d, a, d, b });
                }
            }
            var mesh = new Mesh { name = name + " mesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return MeshPart(root, name, mesh, material);
        }

        private Transform Ring(Transform root, string name, Vector3 center, float outer,
            float inner, float length, Material material, int segments = 16)
        {
            return HollowTube(root, name, center, outer, outer, inner, inner, length, material, segments);
        }

        private static void Quad(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
            triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }

        private Transform CurvedShield(Transform root, Vector3 center)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            const int segments = 8;
            const float width = .13f, height = .18f, depth = .003f;
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments - .5f;
                float t1 = (i + 1) / (float)segments - .5f;
                float z0 = .018f * (1f - 4f * t0 * t0);
                float z1 = .018f * (1f - 4f * t1 * t1);
                Vector3 a = center + new Vector3(width * t0, -height * .5f, z0 + depth);
                Vector3 b = center + new Vector3(width * t1, -height * .5f, z1 + depth);
                Vector3 c = center + new Vector3(width * t1, height * .5f, z1 + depth);
                Vector3 d = center + new Vector3(width * t0, height * .5f, z0 + depth);
                Quad(vertices, uvs, triangles, a, b, c, d);
                Vector3 backA = a + Vector3.back * depth * 2f;
                Vector3 backB = b + Vector3.back * depth * 2f;
                Vector3 backC = c + Vector3.back * depth * 2f;
                Vector3 backD = d + Vector3.back * depth * 2f;
                Quad(vertices, uvs, triangles, backD, backC, backB, backA);
                Quad(vertices, uvs, triangles, d, c, backC, backD);
                Quad(vertices, uvs, triangles, b, a, backA, backB);
            }
            var mesh = new Mesh { name = "Curved launcher shield mesh" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return MeshPart(root, "Curved armoured splash shield", mesh, _steel);
        }

        private Transform CanvasBelt(Transform root, Vector3[] centers, float width)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            const float thickness = .003f;
            for (int i = 0; i < centers.Length - 1; i++)
            {
                Vector3 a = centers[i] + new Vector3(0f, thickness, width * .5f);
                Vector3 b = centers[i + 1] + new Vector3(0f, thickness, width * .5f);
                Vector3 c = centers[i + 1] + new Vector3(0f, thickness, -width * .5f);
                Vector3 d = centers[i] + new Vector3(0f, thickness, -width * .5f);
                Quad(vertices, uvs, triangles, a, b, c, d);
                Quad(vertices, uvs, triangles, d - Vector3.up * thickness * 2f,
                    c - Vector3.up * thickness * 2f, b - Vector3.up * thickness * 2f,
                    a - Vector3.up * thickness * 2f);
                Quad(vertices, uvs, triangles, a - Vector3.up * thickness * 2f,
                    b - Vector3.up * thickness * 2f, b, a);
                Quad(vertices, uvs, triangles, d, c, c - Vector3.up * thickness * 2f,
                    d - Vector3.up * thickness * 2f);
                if (i == 0)
                    Quad(vertices, uvs, triangles, a - Vector3.up * thickness * 2f, a, d,
                        d - Vector3.up * thickness * 2f);
                if (i == centers.Length - 2)
                    Quad(vertices, uvs, triangles, b - Vector3.up * thickness * 2f,
                        c - Vector3.up * thickness * 2f, c, b);
            }
            var mesh = new Mesh { name = "Sagging canvas belt mesh" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return MeshPart(root, "Continuous stitched canvas feed belt", mesh, _canvas);
        }

        private void Bore(Transform root, Vector3 muzzle, float radius)
        {
            Tube(root, "Dark recessed muzzle", muzzle - Vector3.forward * 0.001f, radius, 0.002f, _black);
        }

        private void IronSights(Transform root, float height, float rear, float front)
        {
            // Slim machined rear notch ears + tapered front post and fine ivory bead.
            Box(root, "Rear sight left", new Vector3(-0.0095f, height, rear), new Vector3(0.0055f, 0.015f, 0.013f), _bluedSteel);
            Box(root, "Rear sight right", new Vector3(0.0095f, height, rear), new Vector3(0.0055f, 0.015f, 0.013f), _bluedSteel);
            Box(root, "Front sight post", new Vector3(0f, height - 0.001f, front), new Vector3(0.0045f, 0.016f, 0.011f), _bluedSteel);
            Box(root, "Front sight bead", new Vector3(0f, height + 0.0055f, front - 0.005f),
                new Vector3(0.0032f, 0.0038f, 0.002f), _sight);
        }

        private void TriggerGuard(Transform root, float z)
        {
            Box(root, "Trigger", new Vector3(0f, -0.024f, z), new Vector3(0.0055f, 0.032f, 0.010f), _steel, -18f);
            Box(root, "Guard front", new Vector3(0f, -0.033f, z + 0.030f), new Vector3(0.0095f, 0.052f, 0.0075f), _bluedSteel);
            Box(root, "Guard base", new Vector3(0f, -0.056f, z + 0.008f), new Vector3(0.0095f, 0.0075f, 0.050f), _bluedSteel);
        }

        private void BuildPistol()
        {
            // Authentic sculpted Mauser C96 Broomhandle pistol (0.31m) with smooth lofted barrel,
            // deep gun-blued receiver, brushed bolt, hollow ring hammer, and low-profile tangent sights.
            var p = Begin(EquipmentType.Pistol, "Mauser C96 pistol - 0.31m", new Vector3(0f, 0.052f, 0.275f));
            if (TryCloneWeapon(p, "Pistol")) return;

            // Slim machined lower frame + deep blued upper barrel-extension receiver + chamfered side lightening cuts
            Box(p, "Lower lock frame", new Vector3(0f, 0.016f, 0.028f), new Vector3(0.026f, 0.044f, 0.132f), _bluedSteel);
            Box(p, "Upper barrel extension", new Vector3(0f, 0.048f, 0.052f), new Vector3(0.029f, 0.025f, 0.168f), _bluedSteel);
            Box(p, "Receiver top bevel", new Vector3(0f, 0.061f, 0.048f), new Vector3(0.023f, 0.006f, 0.158f), _bluedSteel);
            foreach (int side in new[] { -1, 1 })
            {
                Box(p, "Milled frame panel", new Vector3(side * 0.0138f, 0.017f, 0.024f), new Vector3(0.0022f, 0.024f, 0.088f), _black);
                Box(p, "Upper guide rib", new Vector3(side * 0.0152f, 0.048f, 0.042f), new Vector3(0.0025f, 0.008f, 0.132f), _steel);
            }

            // Smooth continuous lofted Mauser C96 barrel: octagonal-feel breech stepping cleanly into tapered round barrel
            Loft(p, "Tapered Mauser C96 barrel", new[]
            {
                new Vector3(0f, 0.052f, 0.128f),
                new Vector3(0f, 0.052f, 0.158f),
                new Vector3(0f, 0.052f, 0.170f),
                new Vector3(0f, 0.052f, 0.238f),
                new Vector3(0f, 0.052f, 0.268f),
                new Vector3(0f, 0.052f, 0.275f),
            }, new[]
            {
                new Vector2(0.0145f, 0.0145f),
                new Vector2(0.0142f, 0.0142f),
                new Vector2(0.0112f, 0.0112f),
                new Vector2(0.0094f, 0.0094f),
                new Vector2(0.0090f, 0.0090f),
                new Vector2(0.0085f, 0.0085f),
            }, _bluedSteel, 16);
            Ring(p, "Muzzle crown", new Vector3(0f, 0.052f, 0.273f), 0.0094f, 0.0055f, 0.006f, _steel, 16);
            // Sculpted front sight ramp + crisp triangular blade + tiny ivory bead
            Box(p, "Front sight ramp", new Vector3(0f, 0.062f, 0.256f), new Vector3(0.0065f, 0.008f, 0.022f), _bluedSteel, 18f);
            Box(p, "Front sight blade", new Vector3(0f, 0.069f, 0.260f), new Vector3(0.0028f, 0.0095f, 0.008f), _bluedSteel);
            Box(p, "Front sight ivory bead", new Vector3(0f, 0.073f, 0.256f), new Vector3(0.0024f, 0.0026f, 0.002f), _sight);

            // Distinctive beveled 10-round integral box magazine ahead of trigger guard
            Box(p, "Integral box magazine", new Vector3(0f, -0.020f, 0.098f), new Vector3(0.026f, 0.072f, 0.048f), _bluedSteel);
            Box(p, "Magazine front bevel", new Vector3(0f, -0.018f, 0.123f), new Vector3(0.021f, 0.064f, 0.008f), _bluedSteel, 6f);
            Box(p, "Magazine floorplate", new Vector3(0f, -0.058f, 0.098f), new Vector3(0.029f, 0.0075f, 0.052f), _steel);
            foreach (int side in new[] { -1, 1 })
                Box(p, "Magazine lightening flute", new Vector3(side * 0.0135f, -0.020f, 0.098f), new Vector3(0.0018f, 0.048f, 0.026f), _black);

            // Contoured sculpted walnut Broomhandle grip + horizontal grooves + steel backstrap + open lanyard ring
            MeshPart(p, "Broomhandle walnut grip", BuildBroomhandleMesh(), _wood);
            Box(p, "Grip steel backstrap", new Vector3(0f, -0.066f, -0.042f), new Vector3(0.014f, 0.118f, 0.008f), _bluedSteel, -20f);
            for (int i = 0; i < 9; i++)
                Box(p, "Grip rib", new Vector3(0f, -0.026f - i * 0.0112f, -0.010f - i * 0.0038f),
                    new Vector3(0.032f, 0.0024f, 0.036f), _black, -22f);
            foreach (int side in new[] { -1, 1 })
                CombatGeometry.Primitive(p, "Slotted grip escutcheon", PrimitiveType.Sphere,
                    new Vector3(side * 0.0175f, -0.054f, -0.016f), new Vector3(0.0032f, 0.0080f, 0.0080f), _brass);
            Box(p, "Pommel steel cap", new Vector3(0f, -0.128f, -0.044f), new Vector3(0.027f, 0.011f, 0.034f), _bluedSteel, -22f);
            var lanyard = Ring(p, "Open lanyard ring", Vector3.zero, 0.0085f, 0.0055f, 0.0032f, _steel, 14);
            lanyard.localPosition = new Vector3(0f, -0.136f, -0.047f);
            lanyard.localRotation = Quaternion.Euler(0f, 90f, 0f);

            // Exposed brushed cylindrical bolt, recessed ejection port, extractor, compact cocking ears & hollow ring hammer
            Box(p, "Ejection port opening", new Vector3(0f, 0.062f, 0.068f), new Vector3(0.016f, 0.0045f, 0.052f), _black);
            _pistolBolt = NewRoot("Mauser C96 bolt kick", p);
            Tube(_pistolBolt, "Brushed steel bolt body", new Vector3(0f, 0.052f, 0.038f), 0.0088f, 0.106f, _steel);
            Box(_pistolBolt, "Top extractor bar", new Vector3(0.0105f, 0.060f, 0.056f), new Vector3(0.0035f, 0.0045f, 0.054f), _steel);
            foreach (int side in new[] { -1, 1 })
                Box(_pistolBolt, "Serrated bolt ear", new Vector3(side * 0.0155f, 0.052f, -0.022f), new Vector3(0.0055f, 0.012f, 0.014f), _steel);
            _pistolHammer = NewRoot("Mauser C96 hammer kick", p);
            var hammer = Ring(_pistolHammer, "Hollow ring hammer", Vector3.zero, 0.0095f, 0.0050f, 0.0055f, _steel, 16);
            hammer.localPosition = new Vector3(0f, 0.047f, -0.043f);
            hammer.localRotation = Quaternion.Euler(0f, 90f, 0f);
            Box(_pistolHammer, "Hammer neck", new Vector3(0f, 0.038f, -0.038f), new Vector3(0.006f, 0.014f, 0.012f), _bluedSteel, 24f);
            Box(p, "Thumb safety lever", new Vector3(-0.017f, 0.036f, -0.034f), new Vector3(0.012f, 0.0055f, 0.012f), _steel);

            // Authentic low-profile Mauser C96 graduated tangent rear sight (sleek, never bulky!)
            Box(p, "Tangent sight base", new Vector3(0f, 0.066f, 0.106f), new Vector3(0.015f, 0.007f, 0.044f), _bluedSteel, -7f);
            Box(p, "Tangent brass slider", new Vector3(0f, 0.070f, 0.098f), new Vector3(0.0185f, 0.0055f, 0.009f), _brass);
            Box(p, "Rear tangent notch left", new Vector3(-0.0055f, 0.0725f, 0.088f), new Vector3(0.0042f, 0.0075f, 0.006f), _bluedSteel);
            Box(p, "Rear tangent notch right", new Vector3(0.0055f, 0.0725f, 0.088f), new Vector3(0.0042f, 0.0075f, 0.006f), _bluedSteel);

            TriggerGuard(p, 0.038f);
            Bore(p, new Vector3(0f, 0.052f, 0.275f), 0.0065f);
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
            var p = Begin(EquipmentType.Rifle, "Mauser scoped bolt action rifle - 1.10m", new Vector3(0f, 0.045f, 0.77f));
            if (TryCloneWeapon(p, "Rifle"))
            {
                AttachKar98kScope(p);
                return;
            }
            // Continuous walnut butt, wrist and fore-end: no intersecting rectangular stock blocks.
            Loft(p, "Sculpted oil-finished walnut stock", new[]
            {
                new Vector3(0f, -.038f, -.328f), new Vector3(0f, -.033f, -.295f),
                new Vector3(0f, -.021f, -.205f), new Vector3(0f, -.009f, -.112f),
                new Vector3(0f, .001f, -.030f), new Vector3(0f, .004f, .060f),
                new Vector3(0f, .002f, .200f), new Vector3(0f, .003f, .380f),
                new Vector3(0f, .006f, .535f), new Vector3(0f, .007f, .580f)
            }, new[]
            {
                new Vector2(.027f, .058f), new Vector2(.028f, .057f),
                new Vector2(.026f, .052f), new Vector2(.021f, .039f),
                new Vector2(.018f, .028f), new Vector2(.023f, .031f),
                new Vector2(.026f, .029f), new Vector2(.024f, .027f),
                new Vector2(.020f, .023f), new Vector2(.018f, .020f)
            }, _wood);
            Loft(p, "Curved walnut upper handguard", new[]
            {
                new Vector3(0f, .033f, .115f), new Vector3(0f, .034f, .180f),
                new Vector3(0f, .034f, .340f), new Vector3(0f, .035f, .490f),
                new Vector3(0f, .034f, .525f)
            }, new[]
            {
                new Vector2(.021f, .012f), new Vector2(.024f, .015f),
                new Vector2(.023f, .015f), new Vector2(.020f, .013f), new Vector2(.018f, .011f)
            }, _wood, 14);
            Box(p, "Forged curved butt plate", new Vector3(0f, -.039f, -.333f),
                new Vector3(.056f, .117f, .009f), _steel, -5f);
            Box(p, "Receiver lower flat", new Vector3(0f, .014f, .015f), new Vector3(.050f, .047f, .180f), _steel);
            Tube(p, "Stepped chamber and barrel reinforce", new Vector3(0f, .045f, .180f), .014f, .260f, _steel);
            Tube(p, "Tapered free-floating rifle barrel", new Vector3(0f, .045f, .480f), .0105f, .540f, _steel);
            Tube(p, "Cylindrical Mauser receiver", new Vector3(0f, .047f, .020f), .024f, .180f, _steel);
            Ring(p, "Muzzle crown", new Vector3(0f, .045f, .764f), .013f, .007f, .012f, _steel);
            Box(p, "Ejection port recess", new Vector3(.023f, .052f, .030f), new Vector3(.003f, .019f, .058f), _black);
            Box(p, "Visible machined bolt through port", new Vector3(.025f, .052f, .027f),
                new Vector3(.003f, .011f, .043f), _steel);
            Box(p, "Extractor claw", new Vector3(.018f, .063f, .053f), new Vector3(.005f, .005f, .061f), _black);
            Rod(p, "Swept bolt handle", new Vector3(.018f, .047f, -.018f),
                new Vector3(.052f, .027f, -.031f), .0055f, _steel);
            Rod(p, "Bolt handle neck", new Vector3(.052f, .027f, -.031f),
                new Vector3(.068f, .027f, -.031f), .0055f, _steel);
            CombatGeometry.Primitive(p, "Rounded bolt knob", PrimitiveType.Sphere,
                new Vector3(.071f, .027f, -.031f), Vector3.one * .021f, _steel);
            Box(p, "Rear receiver bridge", new Vector3(0f, .045f, -.071f), new Vector3(.047f, .045f, .020f), _steel);
            for (int i = 0; i < 2; i++)
            {
                float z = .360f + i * .180f;
                Box(p, "Rounded barrel band", new Vector3(0f, .010f, z), new Vector3(.058f, .078f, .016f), _steel);
                Rod(p, "Barrel band screw", new Vector3(.028f, .008f, z),
                    new Vector3(.032f, .008f, z), .0035f, _brass);
            }
            Rod(p, "Stock cross bolt", new Vector3(-.027f, -.008f, -.155f),
                new Vector3(.027f, -.008f, -.155f), .0035f, _steel);
            Rod(p, "Rear sling swivel", new Vector3(-.014f, -.080f, -.250f),
                new Vector3(.014f, -.080f, -.250f), .003f, _steel);
            Rod(p, "Front sling swivel", new Vector3(-.014f, -.031f, .470f),
                new Vector3(.014f, -.031f, .470f), .003f, _steel);
            TriggerGuard(p, -.036f);

            // Two-ring Mauser scope with open ocular/objective housings, convex coated lenses and mounts.
            HollowTube(p, "Optical scope main tube", new Vector3(0f, .151f, .150f),
                .018f, .018f, .014f, .014f, .235f, _steel);
            HollowTube(p, "Objective bell", new Vector3(0f, .151f, .305f),
                .018f, .030f, .014f, .024f, .110f, _steel);
            HollowTube(p, "Ocular bell", new Vector3(0f, .151f, .005f),
                .024f, .018f, .019f, .014f, .080f, _steel);
            Ring(p, "Objective retaining ring", new Vector3(0f, .151f, .360f), .0305f, .024f, .006f, _black);
            Ring(p, "Ocular retaining ring", new Vector3(0f, .151f, -.035f), .0245f, .019f, .006f, _black);
            CombatGeometry.Primitive(p, "Convex objective lens", PrimitiveType.Sphere,
                new Vector3(0f, .151f, .362f), new Vector3(.046f, .046f, .006f), _lens);
            CombatGeometry.Primitive(p, "Convex ocular lens", PrimitiveType.Sphere,
                new Vector3(0f, .151f, -.037f), new Vector3(.036f, .036f, .006f), _lens);
            for (int i = 0; i < 2; i++)
            {
                float z = .080f + i * .150f;
                Ring(p, "Scope mounting ring", new Vector3(0f, .151f, z), .022f, .0182f, .012f, _steel);
                Box(p, "Scope mount foot", new Vector3(0f, .065f, z), new Vector3(.044f, .012f, .040f), _steel);
                Box(p, "Scope mount riser", new Vector3(0f, .101f, z), new Vector3(.026f, .068f, .026f), _steel);
                Rod(p, "Scope ring clamp screw", new Vector3(.020f, .151f, z),
                    new Vector3(.026f, .151f, z), .003f, _brass);
            }
            CombatGeometry.Primitive(p, "Elevation turret", PrimitiveType.Cylinder,
                new Vector3(0f, .176f, .150f), new Vector3(.027f, .011f, .027f), _steel);
            CombatGeometry.Primitive(p, "Elevation turret cap", PrimitiveType.Cylinder,
                new Vector3(0f, .187f, .150f), new Vector3(.029f, .002f, .029f), _black);
            Rod(p, "Windage turret", new Vector3(-.014f, .151f, .150f),
                new Vector3(-.036f, .151f, .150f), .012f, _steel);
            Box(p, "Range drum index", new Vector3(0f, .190f, .150f), new Vector3(.003f, .002f, .014f), _sight);
            Box(p, "Rear sight dovetail", new Vector3(0f, .076f, .080f), new Vector3(.032f, .012f, .030f), _steel);
            Box(p, "Front sight dovetail base", new Vector3(0f, .065f, .710f), new Vector3(.024f, .024f, .045f), _steel);
            IronSights(p, .088f, .080f, .710f);
            Bore(p, new Vector3(0f, .045f, .758f), .007f);
        }

        private void BuildMachineGun()
        {
            var p = Begin(EquipmentType.MachineGun, "ZB-26 light machine gun - 1.13m", new Vector3(0f, 0.055f, 0.83f));
            if (TryCloneWeapon(p, "MachineGun")) return;
            Loft(p, "ZB curved walnut shoulder stock", new[]
            {
                new Vector3(0f, -.029f, -.324f), new Vector3(0f, -.026f, -.295f),
                new Vector3(0f, -.018f, -.235f), new Vector3(0f, -.009f, -.155f),
                new Vector3(0f, -.002f, -.090f), new Vector3(0f, .002f, -.070f)
            }, new[]
            {
                new Vector2(.026f, .055f), new Vector2(.027f, .055f),
                new Vector2(.026f, .049f), new Vector2(.023f, .039f),
                new Vector2(.024f, .034f), new Vector2(.025f, .033f)
            }, _wood);
            Box(p, "ZB steel butt plate", new Vector3(0f, -.029f, -.329f), new Vector3(.055f, .112f, .009f), _steel, -4f);
            Box(p, "ZB machined receiver", new Vector3(0f, .026f, .120f), new Vector3(.074f, .093f, .390f), _bluedSteel);
            Box(p, "Stepped receiver top cover", new Vector3(0f, .078f, .120f), new Vector3(.066f, .022f, .370f), _steel);
            Box(p, "Lower receiver rail", new Vector3(0f, -.025f, .090f), new Vector3(.060f, .022f, .280f), _black);
            Box(p, "ZB ejection port", new Vector3(.038f, .042f, .115f), new Vector3(.003f, .026f, .083f), _black);
            Box(p, "ZB visible bolt", new Vector3(.040f, .043f, .110f), new Vector3(.003f, .015f, .061f), _steel);
            Rod(p, "ZB charging handle", new Vector3(-.035f, .030f, .025f),
                new Vector3(-.067f, .030f, .025f), .005f, _steel);
            CombatGeometry.Primitive(p, "Charging handle knob", PrimitiveType.Sphere,
                new Vector3(-.070f, .030f, .025f), Vector3.one * .016f, _black);
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < 3; i++)
                    Rod(p, "Receiver flush rivet", new Vector3(side * .036f, .055f, -.015f + i * .105f),
                        new Vector3(side * .039f, .055f, -.015f + i * .105f), .003f, _brass);

            Box(p, "ZB curved pistol grip core", new Vector3(0f, -.090f, -.010f),
                new Vector3(.047f, .123f, .058f), _wood, -18f);
            for (int i = 0; i < 5; i++)
                Box(p, "Grip cut checkering", new Vector3(0f, -.057f - i * .017f, .015f - i * .005f),
                    new Vector3(.049f, .003f, .032f), _black, -18f);
            TriggerGuard(p, .055f);

            // Distinctive vertical 20-round top magazine with folded lips and stamped reinforcing ribs.
            Box(p, "ZB magazine feed socket", new Vector3(0f, .093f, .130f), new Vector3(.051f, .026f, .103f), _black);
            Box(p, "Bevelled straight top magazine", new Vector3(0f, .187f, .130f), new Vector3(.032f, .230f, .085f), _bluedSteel);
            Box(p, "Magazine top feed lips", new Vector3(0f, .304f, .130f), new Vector3(.037f, .008f, .091f), _black);
            Box(p, "Magazine floor seam", new Vector3(0f, .074f, .130f), new Vector3(.036f, .007f, .089f), _steel);
            foreach (int side in new[] { -1, 1 })
            {
                for (int i = 0; i < 3; i++)
                    Box(p, "Magazine stamped side flute", new Vector3(side * .017f, .184f, .103f + i * .027f),
                        new Vector3(.003f, .178f, .006f), _black);
                Box(p, "Magazine folded edge", new Vector3(side * .018f, .187f, .173f),
                    new Vector3(.003f, .213f, .003f), _steel);
            }

            Tube(p, "ZB gas cylinder", new Vector3(0f, .006f, .480f), .017f, .400f, _steel);
            Tube(p, "ZB long heavy barrel", new Vector3(0f, .055f, .545f), .022f, .530f, _steel);
            var finCenters = new List<Vector3>();
            var finRadii = new List<Vector2>();
            finCenters.Add(new Vector3(0f, .055f, .300f)); finRadii.Add(Vector2.one * .022f);
            for (int i = 0; i < 10; i++)
            {
                float z = .330f + i * .030f;
                finCenters.Add(new Vector3(0f, .055f, z - .004f)); finRadii.Add(Vector2.one * .0225f);
                finCenters.Add(new Vector3(0f, .055f, z)); finRadii.Add(Vector2.one * .028f);
                finCenters.Add(new Vector3(0f, .055f, z + .004f)); finRadii.Add(Vector2.one * .0225f);
            }
            finCenters.Add(new Vector3(0f, .055f, .628f)); finRadii.Add(Vector2.one * .022f);
            Loft(p, "Ten smoothly machined barrel cooling fins", finCenters.ToArray(), finRadii.ToArray(), _steel, 14);
            Tube(p, "Gas regulator", new Vector3(0f, .006f, .660f), .023f, .042f, _steel);
            Box(p, "Gas regulator index", new Vector3(0f, -.014f, .660f), new Vector3(.018f, .008f, .025f), _brass);
            Ring(p, "ZB muzzle crown", new Vector3(0f, .055f, .823f), .024f, .013f, .014f, _steel);

            // Open carry handle: two steel arms and a rounded walnut grip, rather than a solid plank.
            Rod(p, "Carry handle transverse pivot", new Vector3(.035f, .092f, .235f),
                new Vector3(.067f, .092f, .235f), .012f, _steel);
            Rod(p, "Carry handle rear arm", new Vector3(.057f, .096f, .235f),
                new Vector3(.075f, .158f, .245f), .005f, _steel);
            Rod(p, "Carry handle front arm", new Vector3(.057f, .096f, .355f),
                new Vector3(.075f, .158f, .345f), .005f, _steel);
            Rod(p, "Carry handle front mount", new Vector3(.039f, .091f, .355f),
                new Vector3(.058f, .099f, .355f), .009f, _steel);
            Ring(p, "Carry handle front barrel band", new Vector3(0f, .055f, .355f), .026f, .022f, .018f, _steel);
            Rod(p, "Carry handle front band lug", new Vector3(.020f, .074f, .355f),
                new Vector3(.052f, .095f, .355f), .007f, _steel);
            Rod(p, "Rounded carry handle walnut grip", new Vector3(.075f, .158f, .245f),
                new Vector3(.075f, .158f, .345f), .012f, _wood);
            Bipod(p, .65f, .28f);
            var sightRoot = new GameObject("Offset ZB sights").transform;
            sightRoot.SetParent(p, false);
            sightRoot.localPosition = new Vector3(-.05f, 0f, 0f);
            Rod(p, "Offset rear sight bracket", new Vector3(-.035f, .078f, 0f),
                new Vector3(-.050f, .096f, 0f), .005f, _steel);
            Rod(p, "Offset front sight bracket", new Vector3(-.020f, .060f, .745f),
                new Vector3(-.050f, .079f, .745f), .005f, _steel);
            IronSights(sightRoot, .106f, 0f, .77f);
            Box(sightRoot, "ZB front sight protective base", new Vector3(0f, .077f, .745f),
                new Vector3(.037f, .012f, .052f), _steel);
            Box(sightRoot, "ZB front sight riser", new Vector3(0f, .088f, .770f),
                new Vector3(.010f, .018f, .012f), _steel);
            Bore(p, new Vector3(0f, .055f, .817f), .013f);
        }

        private void Bipod(Transform root, float z, float length)
        {
            Tube(root, "Bipod barrel clamp", new Vector3(0f, .055f, z), .030f, .028f, _steel);
            Rod(root, "Bipod cross pivot", new Vector3(-.041f, -.012f, z),
                new Vector3(.041f, -.012f, z), .009f, _steel);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 upper = new Vector3(side * .026f, -.015f, z);
                Vector3 foot = new Vector3(side * .140f, -length, z + .035f);
                Rod(root, "Adjustable tubular bipod leg", upper, foot, .0075f, _steel);
                Rod(root, "Bipod leg sliding sleeve", upper, Vector3.Lerp(upper, foot, .42f), .010f, _steel);
                Box(root, "Bipod articulated foot", foot, new Vector3(.036f, .012f, .046f), _steel);
                Rod(root, "Bipod pivot screw", new Vector3(side * .037f, -.012f, z),
                    new Vector3(side * .044f, -.012f, z), .004f, _brass);
            }
        }

        private void BuildGrenade()
        {
            var p = Begin(EquipmentType.Grenade, "Stick grenade - 0.35m", new Vector3(0f, 0.03f, 0.27f));
            BuildGrenadeBody(p);
        }

        private void BuildGrenadeBody(Transform parent)
        {
            // Tilt only the mesh: release/muzzle anchors retain their controller-local trajectory contract.
            var body = NewRoot("GrenadeBody", parent);
            body.localRotation = Quaternion.Euler(-65f, 0f, 0f);
            // Seat the authored handle centre (y = .03) inside the yaw-corrected pistol fist.
            body.localPosition = new Vector3(0f, .027f, .038f) -
                body.localRotation * new Vector3(0f, .03f, 0f);
            if (!TryCloneWeapon(body, "Grenade")) GrenadeGeometry(body);
        }

        private void GrenadeGeometry(Transform p)
        {
            // Authentic M24 Stielhandgranate / 民国木柄手榴弹: contoured lathed beechwood handle,
            // knurled steel screw-off base cap with porcelain pull bead, threaded steel collar,
            // rolled-seam pressed olive warhead can, stencil band, and bent steel belt clip.
            Loft(p, "Lathed beechwood handle", new[]
            {
                new Vector3(0f, 0.03f, -0.096f),
                new Vector3(0f, 0.03f, -0.072f),
                new Vector3(0f, 0.03f, -0.020f),
                new Vector3(0f, 0.03f, 0.045f),
                new Vector3(0f, 0.03f, 0.108f),
                new Vector3(0f, 0.03f, 0.148f),
            }, new[]
            {
                new Vector2(0.0195f, 0.0195f),
                new Vector2(0.0205f, 0.0205f),
                new Vector2(0.0185f, 0.0185f),
                new Vector2(0.0155f, 0.0155f),
                new Vector2(0.0165f, 0.0165f),
                new Vector2(0.0190f, 0.0190f),
            }, _beechWood, 18);

            // Knurled steel screw-off bottom cap + exposed braided pull cord & white porcelain bead
            Loft(p, "Knurled steel base cap", new[]
            {
                new Vector3(0f, 0.03f, -0.118f),
                new Vector3(0f, 0.03f, -0.114f),
                new Vector3(0f, 0.03f, -0.095f),
                new Vector3(0f, 0.03f, -0.092f),
            }, new[]
            {
                new Vector2(0.0185f, 0.0185f),
                new Vector2(0.0225f, 0.0225f),
                new Vector2(0.0225f, 0.0225f),
                new Vector2(0.0205f, 0.0205f),
            }, _bluedSteel, 18);
            Ring(p, "Base cap knurl ring", new Vector3(0f, 0.03f, -0.105f), 0.0235f, 0.0218f, 0.010f, _steel, 18);
            Rod(p, "Igniter pull cord", new Vector3(0f, 0.03f, -0.117f), new Vector3(0f, 0.012f, -0.136f), 0.0022f, _canvas);
            CombatGeometry.Primitive(p, "Porcelain pull bead", PrimitiveType.Sphere,
                new Vector3(0f, 0.008f, -0.141f), Vector3.one * 0.015f, _sight);

            // Threaded fuse collar joining handle to charge can
            Loft(p, "Threaded fuse collar", new[]
            {
                new Vector3(0f, 0.03f, 0.142f),
                new Vector3(0f, 0.03f, 0.154f),
                new Vector3(0f, 0.03f, 0.162f),
            }, new[]
            {
                new Vector2(0.021f, 0.021f),
                new Vector2(0.025f, 0.025f),
                new Vector2(0.036f, 0.036f),
            }, _bluedSteel, 18);

            // Rolled-seam pressed sheet-steel olive warhead canister
            Loft(p, "Pressed olive charge can", new[]
            {
                new Vector3(0f, 0.03f, 0.158f),
                new Vector3(0f, 0.03f, 0.163f),
                new Vector3(0f, 0.03f, 0.168f),
                new Vector3(0f, 0.03f, 0.252f),
                new Vector3(0f, 0.03f, 0.257f),
                new Vector3(0f, 0.03f, 0.262f),
            }, new[]
            {
                new Vector2(0.039f, 0.039f),
                new Vector2(0.0445f, 0.0445f),
                new Vector2(0.0422f, 0.0422f),
                new Vector2(0.0422f, 0.0422f),
                new Vector2(0.0448f, 0.0448f),
                new Vector2(0.039f, 0.039f),
            }, _olive, 20);
            Ring(p, "Ordnance stencil band", new Vector3(0f, 0.03f, 0.214f), 0.0432f, 0.0418f, 0.011f, _brass, 20);
            Ring(p, "Top lid recess lip", new Vector3(0f, 0.03f, 0.261f), 0.039f, 0.026f, 0.004f, _bluedSteel, 20);
            Tube(p, "Top primer plug", new Vector3(0f, 0.03f, 0.262f), 0.012f, 0.005f, _steel);

            // Stamped steel belt carrying clip along canister side
            Box(p, "Belt clip spine", new Vector3(0.045f, 0.03f, 0.205f), new Vector3(0.004f, 0.014f, 0.074f), _bluedSteel);
            Box(p, "Belt clip mount", new Vector3(0.041f, 0.03f, 0.236f), new Vector3(0.009f, 0.014f, 0.012f), _bluedSteel);
            Box(p, "Belt clip flare", new Vector3(0.048f, 0.03f, 0.168f), new Vector3(0.004f, 0.014f, 0.012f), _bluedSteel, -18f);
        }

        // Borrow scene templates, not imported meshes/materials. Returning them before Destroy
        // permits rebuilding the visual helper without duplicating hands or losing native poses.
        private void UseNativeHandPose(Transform pose, Transform parent, string displayName)
        {
            _borrowedHandPoses.Add(new BorrowedHandPose
            {
                Pose = pose, Parent = pose.parent, Name = pose.name, Position = pose.localPosition,
                Rotation = pose.localRotation, Scale = pose.localScale, Active = pose.gameObject.activeSelf
            });
            pose.gameObject.SetActive(false);
            pose.SetParent(parent, false);
            if (!string.IsNullOrEmpty(displayName)) pose.name = displayName;
            pose.localPosition = Vector3.zero;
            pose.localRotation = Quaternion.Euler(0f, 180f, 0f);
            pose.localScale = Vector3.one;
            pose.gameObject.SetActive(true);
        }

        private void BuildLeftGrenade(Transform leftParent, GameObject handSource)
        {
            if (leftParent == null) return;
            // Prefer explicitly placed LeftController templates. The authored GLB also carries
            // sub-pixel templates under the right pose, included by the builder's existing PlaceNode.
            var nativeGrenade = leftParent.Find("LeftHand_GrenadePose");
            var nativeIdle = leftParent.Find("LeftHand_IdlePose");
            var hand = handSource ? handSource.transform.Find("RightHand_GunPose") : null;
            if (hand != null)
            {
                if (nativeGrenade == null) nativeGrenade = hand.Find("LeftHand_GrenadePose");
                if (nativeIdle == null) nativeIdle = hand.Find("LeftHand_IdlePose");
            }

            _leftGrenade = NewRoot("Left hand independent grenade", leftParent);
            _leftGrenade.gameObject.SetActive(false);
            BuildGrenadeBody(_leftGrenade);
            LeftGrenadeRelease = new GameObject("LeftGrenadeRelease").transform;
            LeftGrenadeRelease.SetParent(_leftGrenade, false);
            LeftGrenadeRelease.localPosition = new Vector3(0f, .03f, .18f);
            if (nativeGrenade != null)
                UseNativeHandPose(nativeGrenade, _leftGrenade, "Hua Chenglong - left grenade hand");
            else if (hand != null)
            {
                var mirror = NewRoot("Left hand mirrored mesh", _leftGrenade);
                mirror.localScale = new Vector3(-1f, 1f, 1f);
                var leftHand = Object.Instantiate(hand.gameObject, mirror, false).transform;
                leftHand.name = "Hua Chenglong - left grenade hand";
                leftHand.localRotation = Quaternion.Euler(0f, 180f, 0f);
                leftHand.localPosition = new Vector3(0f, .073f, .018f);
            }

            if (nativeIdle != null || hand != null)
            {
                _leftIdleHand = NewRoot("Left hand tactical idle", leftParent);
                _leftIdleHand.gameObject.SetActive(false);
                if (nativeIdle != null)
                    UseNativeHandPose(nativeIdle, _leftIdleHand, "Hua Chenglong - left hand");
                else
                {
                    var idleMirror = NewRoot("Left idle hand mirrored mesh", _leftIdleHand);
                    idleMirror.localScale = new Vector3(-1f, 1f, 1f);
                    var idleHand = Object.Instantiate(hand.gameObject, idleMirror, false).transform;
                    idleHand.name = "Hua Chenglong - left hand";
                    idleHand.localRotation = Quaternion.Euler(-8f, 164f, 18f);
                    idleHand.localPosition = new Vector3(.025f, -.095f, .018f);
                }
            }
            SetLayerRecursive(_leftGrenade, 2);
            SetLayerRecursive(_leftIdleHand, 2);
        }

        private void BuildRocket()
        {
            var p = Begin(EquipmentType.Rocket, "Shoulder rocket launcher - 1.30m", new Vector3(0f, 0.07f, 0.86f));
            if (TryCloneWeapon(p, "Rocket")) return;
            // Open 24-sided tube: both the muzzle and rear vent have real inner walls and annular lips.
            HollowTube(p, "Thin-walled olive launcher tube", new Vector3(0f, .07f, .21f),
                .053f, .053f, .045f, .045f, 1.30f, _olive, 24);
            HollowTube(p, "Flared rear venturi", new Vector3(0f, .07f, -.40f),
                .068f, .053f, .057f, .045f, .080f, _steel, 20);
            Ring(p, "Rear vent rolled lip", new Vector3(0f, .07f, -.439f), .069f, .057f, .008f, _steel, 20);
            HollowTube(p, "Reinforced muzzle collar", new Vector3(0f, .07f, .830f),
                .061f, .061f, .051f, .051f, .060f, _steel, 24);
            Ring(p, "Muzzle rolled rim", new Vector3(0f, .07f, .858f), .062f, .052f, .006f, _steel, 24);
            Ring(p, "Rear tube coupling", new Vector3(0f, .07f, -.120f), .056f, .0525f, .018f, _steel);
            Ring(p, "Forward tube coupling", new Vector3(0f, .07f, .420f), .056f, .0525f, .018f, _steel);
            Box(p, "Longitudinal tube seam", new Vector3(0f, .124f, .205f), new Vector3(.012f, .004f, 1.080f), _steel);
            Bore(p, new Vector3(0f, .07f, .790f), .045f);
            Bore(p, new Vector3(0f, .07f, -.340f), .044f);

            Box(p, "Rocket trigger grip", new Vector3(0f, -.065f, 0f), new Vector3(.042f, .150f, .065f), _wood, -12f);
            Box(p, "Trigger grip steel tang", new Vector3(0f, -.004f, -.003f), new Vector3(.047f, .027f, .070f), _steel);
            Rod(p, "Rocket trigger blade", new Vector3(0f, -.022f, .036f),
                new Vector3(0f, -.053f, .043f), .004f, _steel);
            Box(p, "Forward grip", new Vector3(0f, -.060f, .350f), new Vector3(.040f, .150f, .058f), _wood);
            Box(p, "Forward grip clamp", new Vector3(0f, .003f, .350f), new Vector3(.048f, .026f, .071f), _steel);
            for (int i = 0; i < 4; i++)
                Box(p, "Forward grip groove", new Vector3(0f, -.030f - i * .024f, .380f),
                    new Vector3(.042f, .004f, .003f), _black);
            Box(p, "Rubber shoulder pad", new Vector3(0f, -.004f, -.245f), new Vector3(.075f, .055f, .190f), _black);
            foreach (int side in new[] { -1, 1 })
                Rod(p, "Shoulder rest support", new Vector3(side * .032f, .005f, -.315f),
                    new Vector3(side * .032f, .048f, -.155f), .005f, _steel);

            // Offset to the right and below the sight line; the sheet is curved, thickened and visual-only.
            CurvedShield(p, new Vector3(.094f, .075f, .180f));
            Rod(p, "Shield lower standoff", new Vector3(.045f, .030f, .180f),
                new Vector3(.061f, .030f, .180f), .005f, _steel);
            Rod(p, "Shield upper standoff", new Vector3(.045f, .120f, .180f),
                new Vector3(.061f, .120f, .180f), .005f, _steel);
            foreach (int side in new[] { -1, 1 })
                Rod(p, "Shield edge bolt", new Vector3(.094f + side * .052f, .125f, .173f),
                    new Vector3(.094f + side * .052f, .125f, .180f), .003f, _brass);

            var sightRoot = NewRoot("Offset bazooka ladder and aperture sights", p);
            sightRoot.localPosition = new Vector3(-.068f, 0f, 0f);
            Rod(p, "Rear sight offset bracket", new Vector3(-.044f, .075f, .050f),
                new Vector3(-.068f, .103f, .050f), .006f, _steel);
            Rod(p, "Front sight offset bracket", new Vector3(-.044f, .075f, .670f),
                new Vector3(-.068f, .108f, .670f), .006f, _steel);
            Box(sightRoot, "Rear sight mounting shoe", new Vector3(0f, .101f, .050f), new Vector3(.034f, .018f, .060f), _steel);
            Box(sightRoot, "Folding rear sight leaf", new Vector3(0f, .128f, .050f), new Vector3(.022f, .055f, .009f), _steel, -8f);
            IronSights(sightRoot, .150f, .050f, .670f);
            Box(sightRoot, "Front sight mounting shoe", new Vector3(0f, .106f, .670f), new Vector3(.034f, .018f, .060f), _steel);
            Box(sightRoot, "Front sight riser", new Vector3(0f, .127f, .670f), new Vector3(.010f, .032f, .012f), _steel);
            Ring(sightRoot, "Rear peep aperture", new Vector3(0f, .163f, .050f), .013f, .0065f, .006f, _steel);
            Rod(sightRoot, "Sight elevation screw", new Vector3(-.022f, .114f, .050f),
                new Vector3(-.022f, .150f, .050f), .003f, _brass);
            for (int i = 0; i < 4; i++)
                Box(sightRoot, "Painted range graduation", new Vector3(.012f, .119f + i * .010f, .044f),
                    new Vector3(.006f, .0015f, .0015f), _sight);
            Box(p, "Electrical trigger junction", new Vector3(-.041f, .040f, -.030f), new Vector3(.018f, .034f, .060f), _black);
            Rod(p, "Trigger wire rear run", new Vector3(-.040f, .036f, -.210f),
                new Vector3(-.040f, .036f, -.055f), .0025f, _black);
            Rod(p, "Trigger wire forward run", new Vector3(-.040f, .036f, -.005f),
                new Vector3(-.040f, .036f, .320f), .0025f, _black);
        }

        private void BuildHeavyGun()
        {
            var p = Begin(EquipmentType.HeavyGun, "Maxim Type 24 tripod water cooled heavy gun - 1.05m", new Vector3(0f, 0.06f, 0.85f));
            if (!TryCloneWeapon(p, "HeavyGun"))
            {
                Box(p, "Maxim machined receiver", new Vector3(0f, .010f, .050f), new Vector3(.140f, .160f, .380f), _steel);
                Box(p, "Rounded receiver top cover", new Vector3(0f, .098f, .045f), new Vector3(.132f, .032f, .345f), _steel);
                Box(p, "Receiver rear backplate", new Vector3(0f, .005f, -.147f), new Vector3(.154f, .142f, .022f), _steel);
                foreach (int side in new[] { -1, 1 })
                {
                    Box(p, "Receiver removable side plate", new Vector3(side * .072f, .014f, .045f),
                        new Vector3(.005f, .116f, .280f), _black);
                    for (int i = 0; i < 3; i++)
                        Rod(p, "Receiver side plate rivet", new Vector3(side * .074f, .053f, -.060f + i * .100f),
                            new Vector3(side * .078f, .053f, -.060f + i * .100f), .0035f, _brass);
                }
                Box(p, "Left cartridge feed block", new Vector3(-.083f, .064f, .080f), new Vector3(.035f, .072f, .112f), _steel);
                Box(p, "Feed block cover", new Vector3(-.091f, .104f, .080f), new Vector3(.055f, .012f, .120f), _black);
                Box(p, "Top cover latch", new Vector3(0f, .120f, -.090f), new Vector3(.042f, .015f, .030f), _brass);
                Rod(p, "Maxim charging handle", new Vector3(.071f, .015f, -.040f),
                    new Vector3(.112f, .015f, -.040f), .006f, _steel);
                Rod(p, "Charging handle rotating grip", new Vector3(.112f, .015f, -.063f),
                    new Vector3(.112f, .015f, -.018f), .009f, _black);

                // One lofted mesh forms the jacket and nine cooling ribs, avoiding nine extra draw calls.
                var jacketCenters = new List<Vector3> { new Vector3(0f, .060f, .225f) };
                var jacketRadii = new List<Vector2> { Vector2.one * .065f };
                for (int i = 0; i < 9; i++)
                {
                    float z = .290f + i * .052f;
                    jacketCenters.Add(new Vector3(0f, .060f, z - .005f)); jacketRadii.Add(Vector2.one * .065f);
                    jacketCenters.Add(new Vector3(0f, .060f, z)); jacketRadii.Add(Vector2.one * .069f);
                    jacketCenters.Add(new Vector3(0f, .060f, z + .005f)); jacketRadii.Add(Vector2.one * .065f);
                }
                jacketCenters.Add(new Vector3(0f, .060f, .775f)); jacketRadii.Add(Vector2.one * .065f);
                Loft(p, "Water jacket with nine raised cooling ribs", jacketCenters.ToArray(), jacketRadii.ToArray(), _steel, 16);
                Tube(p, "Rear jacket collar", new Vector3(0f, .060f, .235f), .072f, .025f, _black);
                Tube(p, "Front jacket gland", new Vector3(0f, .060f, .762f), .072f, .025f, _steel);
                Tube(p, "Maxim exposed heavy barrel", new Vector3(0f, .060f, .775f), .025f, .110f, _steel);
                Ring(p, "Maxim muzzle crown", new Vector3(0f, .060f, .842f), .028f, .016f, .016f, _steel);
                Box(p, "Water jacket longitudinal seam", new Vector3(0f, .126f, .505f), new Vector3(.012f, .004f, .460f), _black);
                CombatGeometry.Primitive(p, "Water filler neck", PrimitiveType.Cylinder,
                    new Vector3(0f, .134f, .310f), new Vector3(.035f, .012f, .035f), _steel);
                CombatGeometry.Primitive(p, "Water filler cap", PrimitiveType.Cylinder,
                    new Vector3(0f, .146f, .310f), new Vector3(.038f, .002f, .038f), _brass);
                Rod(p, "Steam outlet", new Vector3(.050f, .103f, .270f),
                    new Vector3(.083f, .140f, .240f), .007f, _brass);
                Rod(p, "Steam hose upper bend", new Vector3(.083f, .140f, .240f),
                    new Vector3(.108f, .170f, .190f), .008f, _black);
                Rod(p, "Steam hose return", new Vector3(.108f, .170f, .190f),
                    new Vector3(.110f, .155f, .100f), .008f, _black);
                Box(p, "Maxim rear sight dovetail", new Vector3(0f, .127f, -.030f), new Vector3(.032f, .026f, .034f), _steel);
                IronSights(p, .145f, -.030f, .720f);
                Bore(p, new Vector3(0f, .060f, .836f), .016f);

                Box(p, "Maxim ammunition box", new Vector3(-.200f, -.028f, .090f), new Vector3(.160f, .220f, .250f), _olive);
                Box(p, "Ammunition box hinged lid", new Vector3(-.200f, .087f, .090f), new Vector3(.166f, .012f, .256f), _steel);
                Box(p, "Ammunition box lid seam", new Vector3(-.200f, .079f, .090f), new Vector3(.164f, .004f, .254f), _black);
                Box(p, "Ammunition box latch", new Vector3(-.200f, .018f, .219f), new Vector3(.028f, .065f, .009f), _steel);
                Rod(p, "Ammunition box carry handle", new Vector3(-.289f, .010f, .050f),
                    new Vector3(-.289f, .010f, .130f), .006f, _black);
                foreach (float z in new[] { .050f, .130f })
                    Rod(p, "Ammunition box handle mount", new Vector3(-.278f, .010f, z),
                        new Vector3(-.290f, .010f, z), .005f, _steel);

                // A continuous sagged fabric ribbon links visible brass cartridges into a real canvas belt.
                var beltCenters = new Vector3[13];
                for (int i = 0; i < beltCenters.Length; i++)
                {
                    float t = i / (float)(beltCenters.Length - 1);
                    beltCenters[i] = new Vector3(-.207f + i * .011f, .079f - Mathf.Sin(t * Mathf.PI) * .018f, .080f);
                }
                CanvasBelt(p, beltCenters, .067f);
                for (int i = 0; i < beltCenters.Length; i++)
                {
                    Vector3 center = beltCenters[i] + Vector3.up * .008f;
                    Tube(p, "Canvas belt brass cartridge", center, .006f, .075f, _brass);
                    if (i % 2 == 0)
                        Box(p, "Stitched canvas cartridge loop", center, new Vector3(.003f, .015f, .068f), _canvas);
                }

                foreach (int side in new[] { -1, 1 })
                {
                    Rod(p, "Spade grip steel mount", new Vector3(side * .055f, -.005f, -.145f),
                        new Vector3(side * .095f, -.005f, -.170f), .008f, _steel);
                    Rod(p, "Rounded walnut spade grip", new Vector3(side * .095f, -.060f, -.170f),
                        new Vector3(side * .095f, .060f, -.170f), .017f, _wood);
                    foreach (float y in new[] { -.062f, .062f })
                        CombatGeometry.Primitive(p, "Spade grip steel ferrule", PrimitiveType.Cylinder,
                            new Vector3(side * .095f, y, -.170f), new Vector3(.036f, .003f, .036f), _steel);
                    Box(p, "Spade trigger thumb paddle", new Vector3(side * .073f, .041f, -.184f),
                        new Vector3(.036f, .018f, .012f), _black);
                }
                Rod(p, "Spade grip trigger bar", new Vector3(-.095f, .020f, -.174f),
                    new Vector3(.095f, .020f, -.174f), .004f, _steel);

            }

            _tripod = NewRoot("Heavy gun fixed tripod", null);
            Rod(_tripod, "Vertical pintle", new Vector3(0f, -.130f, 0f),
                new Vector3(0f, .035f, 0f), .034f, _steel);
            Tube(_tripod, "Traverse pivot", Vector3.zero, .050f, .160f, _steel);
            Rod(_tripod, "Elevation screw", new Vector3(0f, -.250f, -.040f),
                new Vector3(0f, -.035f, -.040f), .011f, _black);
            Ring(_tripod, "Elevation handwheel", new Vector3(0f, -.160f, -.065f), .050f, .039f, .012f, _steel);
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.PI * 2f / 3f;
                Vector3 foot = new Vector3(Mathf.Sin(angle) * .52f, -1.24f, Mathf.Cos(angle) * .52f);
                Rod(_tripod, "Tubular tripod leg", Vector3.zero, foot, .019f, _steel);
                Rod(_tripod, "Tripod upper reinforcing sleeve", Vector3.zero,
                    Vector3.Lerp(Vector3.zero, foot, .30f), .024f, _steel);
                Rod(_tripod, "Tripod spreader brace", new Vector3(0f, -.480f, 0f),
                    Vector3.Lerp(Vector3.zero, foot, .52f), .008f, _steel);
                Box(_tripod, "Tripod foot plate", foot + Vector3.down * .010f, new Vector3(.090f, .024f, .075f), _steel);
                Rod(_tripod, "Tripod ground spike", foot + Vector3.down * .012f,
                    foot + Vector3.down * .042f, .009f, _black);
            }
            _tripod.gameObject.SetActive(false);
        }

        public void MoveMount(float rigZ)
        {
            _mountPosition = new Vector3(0f, 1.3f, rigZ - 0.65f);
            _tripod.position = _mountPosition;
        }

        // Absolute visual offsets: no accumulation, hierarchy lookup, or managed allocations per shot.
        // Leaving this optional helper uncalled preserves the original closed-bolt geometry.
        public void SetBoltKick(float amount01)
        {
            float kick = float.IsNaN(amount01) ? 0f : Mathf.Clamp01(amount01);
            if (_pistolBolt != null) _pistolBolt.localPosition = Vector3.back * (.014f * kick);
            if (_pistolHammer != null) _pistolHammer.localPosition = Vector3.back * (.006f * kick);
        }

        public void SetEquipment(EquipmentType equipment, bool visible)
        {
            _equipment = equipment;
            _weaponsVisible = visible;
            foreach (var pair in _weapons)
            {
                bool active = visible && pair.Key == equipment;
                if (pair.Value.Root.gameObject.activeSelf != active) pair.Value.Root.gameObject.SetActive(active);
            }
            _tripod.gameObject.SetActive(visible && equipment == EquipmentType.HeavyGun);
            if (_leftIdleHand != null)
            {
                bool showIdle = visible && !_leftGrenadeVisible;
                if (_leftIdleHand.gameObject.activeSelf != showIdle) _leftIdleHand.gameObject.SetActive(showIdle);
            }
            if (!visible || equipment != EquipmentType.Rifle) SetScopeActive(false);
        }

        public void ApplyPose(Pose aim)
        {
            if (_equipment == EquipmentType.Gun || _equipment == EquipmentType.Camera) return;
            if (!_weapons.TryGetValue(_equipment, out var weapon)) return;
            weapon.Root.SetPositionAndRotation(_equipment == EquipmentType.HeavyGun ? _mountPosition : aim.position, aim.rotation);
        }

        public void ApplyLeftGrenadePose(Pose pose, bool visible)
        {
            _leftGrenadeVisible = visible;
            if (_leftGrenade != null)
            {
                if (visible) _leftGrenade.SetPositionAndRotation(pose.position, pose.rotation);
                if (_leftGrenade.gameObject.activeSelf != visible) _leftGrenade.gameObject.SetActive(visible);
            }
            if (_leftIdleHand != null)
            {
                bool showIdle = _weaponsVisible && !visible;
                if (_leftIdleHand.gameObject.activeSelf != showIdle) _leftIdleHand.gameObject.SetActive(showIdle);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var borrowed in _borrowedHandPoses)
            {
                if (borrowed.Pose == null) continue;
                borrowed.Pose.gameObject.SetActive(false);
                if (borrowed.Parent == null) continue;
                borrowed.Pose.SetParent(borrowed.Parent, false);
                if (!string.IsNullOrEmpty(borrowed.Name)) borrowed.Pose.name = borrowed.Name;
                borrowed.Pose.localPosition = borrowed.Position;
                borrowed.Pose.localRotation = borrowed.Rotation;
                borrowed.Pose.localScale = borrowed.Scale;
                borrowed.Pose.gameObject.SetActive(borrowed.Active);
            }
            _borrowedHandPoses.Clear();
            _leftGrenade = null;
            _leftIdleHand = null;
            LeftGrenadeRelease = null;
            foreach (var go in _owned)
                if (go != null)
                {
                    go.SetActive(false); // Destroy is deferred; a same-frame rebuild must not double-render.
                    Object.Destroy(go);
                }
            foreach (var material in _materials)
                if (material != null) Object.Destroy(material);
            foreach (var mesh in _meshes)
                if (mesh != null) Object.Destroy(mesh);
            if (_scopeCamera != null) { _scopeCamera.enabled = false; _scopeCamera.targetTexture = null; }
            if (_scopePip != null) { _scopePip.gameObject.SetActive(false); Object.Destroy(_scopePip.gameObject); _scopePip = null; }
            if (_scopeRT != null) { _scopeRT.Release(); Object.Destroy(_scopeRT); _scopeRT = null; }
            if (_rounded) Object.Destroy(_rounded);
            _owned.Clear();
            _materials.Clear();
            _meshes.Clear();
        }
    }

    internal static class CombatGeometry
    {
        public static Shader ResolveShader(bool unlit)
        {
            var primary = Resources.Load<Material>(unlit ? "ShanghaiVR/RuntimeUrpUnlit" : "ShanghaiVR/RuntimeUrpLit")?.shader;
            if (primary != null) return primary;
            var found = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (found != null) return found;
            var alternate = Resources.Load<Material>(unlit ? "ShanghaiVR/RuntimeUrpLit" : "ShanghaiVR/RuntimeUrpUnlit")?.shader;
            if (alternate != null) return alternate;
            found = Shader.Find("Universal Render Pipeline/Lit");
            if (found != null) return found;
            found = Shader.Find("Standard");
            if (found != null) return found;
            var atmosphere = Resources.Load<Shader>("ShanghaiVR/WarAtmosphereUnlit");
            if (atmosphere != null) return atmosphere;
            var overlay = Resources.Load<Shader>("ShanghaiVR/StereoOverlayUnlit");
            if (overlay != null) return overlay;
            return Shader.Find("Sprites/Default");
        }

        public static Material MakeMaterial(string name, Color color, bool luminous)
        {
            var shader = ResolveShader(luminous);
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
