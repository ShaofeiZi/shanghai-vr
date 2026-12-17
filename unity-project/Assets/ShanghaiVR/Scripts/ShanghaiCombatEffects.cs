using UnityEngine;
using UnityEngine.Rendering;

namespace ShanghaiVR
{
    public enum ImpactKind
    {
        Masonry,
        Metal,
        Wood,
        Flesh,
        Headshot
    }

    // All native renderers/materials/lights are allocated once and owned by this bounded zero-GC pool.
    // Includes Battlefield-1 style multi-stage explosions (flash light + billowing fireballs + shockwave
    // ring + rising black smoke plumes + ballistic 3D debris chunks + persistent blast crater),
    // ejecting brass shell casings, and material-aware bullet impacts.
    public sealed class ShanghaiCombatEffects : System.IDisposable
    {
        public const int ProjectileCapacity = 16;
        private const int TraceCapacity = 24;
        private const int ImpactCapacity = 24;
        private const int FlashCapacity = 12;
        private const int ExplosionPuffCapacity = 64;
        private const int DebrisCapacity = 40;
        private const int SparkCapacity = 36;
        private const int ShellCapacity = 24;
        private const int ShockwaveCapacity = 8;
        private const int CraterCapacity = 8;
        private static readonly int TintId = Shader.PropertyToID("_Tint");

        private sealed class TimedVisual
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public LineRenderer Line;
            public float Left;
            public float Duration;
            public Vector3 Scale;
            public bool FadeTint;
        }

        private sealed class AnimatedPuff
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public float Left;
            public float Duration;
            public float Delay;
            public Vector3 Velocity;
            public float Gravity;
            public float Drag;
            public Vector3 StartScale;
            public Vector3 EndScale;
            public Color StartColor;
            public Color MidColor;
            public Color EndColor;
            public float Roll;
            public float RollSpeed;
            public bool Billboard;
        }

        private sealed class DebrisChunk
        {
            public Transform Transform;
            public float Left;
            public float Duration;
            public Vector3 Velocity;
            public Vector3 AngularVelocity;
            public float FloorY;
            public Vector3 BaseScale;
            public bool Streak;
        }

        private readonly GameObject _root = new GameObject("Shanghai bounded combat effects");
        private readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        private readonly TimedVisual[] _traces = new TimedVisual[TraceCapacity];
        private readonly TimedVisual[] _impacts = new TimedVisual[ImpactCapacity];
        private readonly TimedVisual[] _flashes = new TimedVisual[FlashCapacity];
        private readonly AnimatedPuff[] _puffs = new AnimatedPuff[ExplosionPuffCapacity];
        private readonly AnimatedPuff[] _shockwaves = new AnimatedPuff[ShockwaveCapacity];
        private readonly TimedVisual[] _craters = new TimedVisual[CraterCapacity];
        private readonly DebrisChunk[] _debris = new DebrisChunk[DebrisCapacity];
        private readonly DebrisChunk[] _sparks = new DebrisChunk[SparkCapacity];
        private readonly DebrisChunk[] _shells = new DebrisChunk[ShellCapacity];
        private readonly Transform[] _projectiles = new Transform[ProjectileCapacity];
        private readonly Transform[] _rockets = new Transform[ProjectileCapacity];
        private readonly Transform[] _stars = new Transform[ProjectileCapacity];
        private readonly LineRenderer[] _warnings = new LineRenderer[ProjectileCapacity];
        private readonly LineRenderer[] _landingRings = new LineRenderer[ProjectileCapacity];
        private readonly Light _blastLight;
        private float _blastLightLeft;
        private float _blastLightDuration;
        private float _blastLightPeak = 22f;

        private readonly Material _amber;
        private readonly Material _red;
        private readonly Material _white;
        private readonly Material _silver;
        private readonly Material _debrisMat;
        private readonly Material _grenadeMetalMat;
        private readonly Material _grenadeWoodMat;
        private readonly Material _sparkMat;
        private readonly Material _brassShellMat;
        private readonly Material _mark;
        private readonly Material _fireballMat;
        private readonly Material _fireCoreMat;
        private readonly Material _blastSmokeMat;
        private readonly Material _dustPuffMat;
        private readonly Material _shockwaveMat;
        private readonly Material _craterMat;
        private readonly Material _reticleMaterial;
        private readonly Material _reticleBlockedMaterial;
        private readonly Material _reticleOutlineMaterial;
        private readonly Material _reticleHitMaterial;

        private readonly MeshRenderer _reticle;
        private readonly MeshRenderer _reticleOutline;
        private readonly MeshRenderer _hitMarker;
        private readonly Mesh _reticleMesh;
        private readonly Mesh _reticleOutlineMesh;
        private readonly Mesh _hitMarkerMesh;
        private readonly Mesh _flashMesh;
        private readonly Mesh _crossQuadMesh;
        private readonly Mesh _flatQuadMesh;
        private readonly Mesh _ringMesh;
        private readonly LineRenderer _aimArc;
        private readonly LineRenderer _leftAimArc;
        private readonly LineRenderer _leftLanding;

        private float _hitLeft;
        private Vector3 _hitPoint;
        private Vector3 _hitNormal;
        private int _traceCursor;
        private int _impactCursor;
        private int _flashCursor;
        private int _puffCursor;
        private int _debrisCursor;
        private int _sparkCursor;
        private int _shellCursor;
        private int _shockwaveCursor;
        private int _craterCursor;
        private float _trailClock;

        public ShanghaiCombatEffects()
        {
            _amber = CombatGeometry.MakeMaterial("effect amber", new Color(1f, 0.62f, 0.14f), true);
            _red = CombatGeometry.MakeMaterial("effect hostile", new Color(1f, 0.16f, 0.04f), true);
            _white = CombatGeometry.MakeMaterial("effect flash", new Color(1f, 0.80f, 0.34f), true);
            _silver = CombatGeometry.MakeMaterial("effect blade slash", new Color(0.92f, 0.96f, 1.0f), true);
            _debrisMat = CombatGeometry.MakeMaterial("effect charred debris", new Color(0.16f, 0.14f, 0.12f), false);
            _grenadeMetalMat = CombatGeometry.MakeMaterial("effect grenade steel", new Color(0.24f, 0.27f, 0.22f), false);
            _grenadeWoodMat = CombatGeometry.MakeMaterial("effect grenade wood", new Color(0.46f, 0.30f, 0.16f), false);
            _sparkMat = CombatGeometry.MakeMaterial("effect shrapnel spark", new Color(1.0f, 0.78f, 0.26f), true);
            _brassShellMat = CombatGeometry.MakeMaterial("effect brass casing", new Color(0.86f, 0.66f, 0.24f), false);
            if (_brassShellMat.HasProperty("_Metallic")) _brassShellMat.SetFloat("_Metallic", 0.85f);
            if (_brassShellMat.HasProperty("_Smoothness")) _brassShellMat.SetFloat("_Smoothness", 0.68f);
            _mark = CombatGeometry.MakeMaterial("effect bullet mark", new Color(0.035f, 0.03f, 0.025f), false);

            var smokeTex = Resources.Load<Texture2D>("ShanghaiVR/VFX/smoke-plume");
            var emberTex = Resources.Load<Texture2D>("ShanghaiVR/VFX/ember-glow");
            var scorchTex = Resources.Load<Texture2D>("ShanghaiVR/VFX/scorch-mark");
            // Neutral white base colors: actual per-puff thermal colors & smooth alpha fade are driven via _Tint MPB!
            _fireCoreMat = MakeAtmoMaterial("effect fire core", emberTex, Color.white, true, 0.04f, 3075);
            _fireballMat = MakeAtmoMaterial("effect fireball", smokeTex, Color.white, true, 0.08f, 3068);
            _blastSmokeMat = MakeAtmoMaterial("effect blast smoke", smokeTex, Color.white, false, 0.35f, 3055);
            _dustPuffMat = MakeAtmoMaterial("effect dust puff", smokeTex, Color.white, false, 0.42f, 3050);
            _shockwaveMat = MakeAtmoMaterial("effect shockwave", emberTex, Color.white, true, 0.12f, 3062);
            _craterMat = MakeAtmoMaterial("effect blast crater", scorchTex, new Color(0.05f, 0.045f, 0.04f, 0.90f), false, 0.38f, 2970);

            _reticleMaterial = CombatGeometry.MakeOverlayMaterial("effect reticle white", new Color(1f, 1f, 1f));
            _reticleBlockedMaterial = CombatGeometry.MakeOverlayMaterial("effect hostile", new Color(1f, .18f, .05f));
            _reticleOutlineMaterial = CombatGeometry.MakeOverlayMaterial("effect reticle dark outline", new Color(.012f, .016f, .02f));
            _reticleHitMaterial = CombatGeometry.MakeOverlayMaterial("effect confirmed hit", new Color(1f, .76f, .20f));
            _reticleOutlineMaterial.renderQueue = 4000;
            _reticleMaterial.renderQueue = _reticleBlockedMaterial.renderQueue = 4001;
            _reticleHitMaterial.renderQueue = 4002;

            _flashMesh = CreateStarFlashMesh();
            _crossQuadMesh = CreateCrossQuadMesh();
            _flatQuadMesh = CreateFlatQuadMesh();
            _ringMesh = CreateShockwaveRingMesh();

            var lightGo = new GameObject("Explosion dynamic flash light");
            lightGo.transform.SetParent(_root.transform, false);
            _blastLight = lightGo.AddComponent<Light>();
            _blastLight.type = LightType.Point;
            _blastLight.color = new Color(1.0f, 0.52f, 0.14f);
            _blastLight.range = 18f;
            _blastLight.intensity = 0f;
            _blastLight.shadows = LightShadows.None;
            _blastLight.bounceIntensity = 0f;
            lightGo.SetActive(false);

            for (int i = 0; i < TraceCapacity; i++)
            {
                var line = MakeLine("Shot tracer", _amber, 0.011f);
                _traces[i] = new TimedVisual { Transform = line.transform, Line = line };
            }
            for (int i = 0; i < ImpactCapacity; i++)
                _impacts[i] = MakeSolid("Impact spark and mark", PrimitiveType.Sphere, _white);
            for (int i = 0; i < FlashCapacity; i++)
                _flashes[i] = MakeCustom("Muzzle flash", _flashMesh, _white);
            for (int i = 0; i < ExplosionPuffCapacity; i++)
                _puffs[i] = MakePuff("Blast plume " + i, _flatQuadMesh, _blastSmokeMat);
            for (int i = 0; i < ShockwaveCapacity; i++)
                _shockwaves[i] = MakePuff("Blast shockwave " + i, _ringMesh, _shockwaveMat);
            for (int i = 0; i < CraterCapacity; i++)
            {
                _craters[i] = MakeCustom("Blast scorch crater " + i, _flatQuadMesh, _craterMat);
                _craters[i].FadeTint = true;
            }
            for (int i = 0; i < DebrisCapacity; i++)
            {
                var t = CombatGeometry.Primitive(_root.transform, "Blast debris " + i, PrimitiveType.Cube, Vector3.zero, Vector3.one * 0.08f, _debrisMat);
                t.gameObject.SetActive(false);
                _debris[i] = new DebrisChunk { Transform = t, BaseScale = Vector3.one * 0.08f };
            }
            for (int i = 0; i < SparkCapacity; i++)
            {
                var t = CombatGeometry.Primitive(_root.transform, "Blast shrapnel spark " + i, PrimitiveType.Cube, Vector3.zero, new Vector3(0.022f, 0.022f, 0.38f), _sparkMat);
                t.gameObject.SetActive(false);
                _sparks[i] = new DebrisChunk { Transform = t, BaseScale = new Vector3(0.022f, 0.022f, 0.38f), Streak = true };
            }
            for (int i = 0; i < ShellCapacity; i++)
            {
                var t = CombatGeometry.Primitive(_root.transform, "Spent brass shell " + i, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.009f, 0.011f, 0.009f), _brassShellMat);
                t.gameObject.SetActive(false);
                _shells[i] = new DebrisChunk { Transform = t, BaseScale = new Vector3(0.009f, 0.011f, 0.009f) };
            }

            for (int i = 0; i < ProjectileCapacity; i++)
            {
                // Real 3D M24 Stick Grenade instead of a glowing red sphere!
                var gren = new GameObject("Interceptable stick grenade " + i).transform;
                gren.SetParent(_root.transform, false);
                CombatGeometry.Primitive(gren, "Wood handle", PrimitiveType.Cylinder, new Vector3(0f, -0.095f, 0f),
                    new Vector3(0.036f, 0.11f, 0.036f), _grenadeWoodMat);
                CombatGeometry.Primitive(gren, "Steel canister", PrimitiveType.Cylinder, new Vector3(0f, 0.065f, 0f),
                    new Vector3(0.072f, 0.062f, 0.072f), _grenadeMetalMat);
                CombatGeometry.Primitive(gren, "Fuse cap", PrimitiveType.Cylinder, new Vector3(0f, -0.205f, 0f),
                    new Vector3(0.042f, 0.015f, 0.042f), _amber);
                gren.gameObject.SetActive(false);
                _projectiles[i] = gren;

                // Dedicated finned rocket shell for bazooka projectiles
                var rkt = new GameObject("Interceptable rocket " + i).transform;
                rkt.SetParent(_root.transform, false);
                CombatGeometry.Primitive(rkt, "Rocket body", PrimitiveType.Cylinder, Vector3.zero,
                    new Vector3(0.075f, 0.18f, 0.075f), _grenadeMetalMat).localRotation = Quaternion.Euler(90f, 0f, 0f);
                CombatGeometry.Primitive(rkt, "Rocket warhead", PrimitiveType.Sphere, new Vector3(0f, 0f, 0.18f),
                    new Vector3(0.080f, 0.080f, 0.12f), _grenadeMetalMat);
                CombatGeometry.Primitive(rkt, "Rocket flare", PrimitiveType.Sphere, new Vector3(0f, 0f, -0.20f),
                    new Vector3(0.09f, 0.09f, 0.14f), _amber);
                rkt.gameObject.SetActive(false);
                _rockets[i] = rkt;

                var star = new GameObject("Interceptable throwing star").transform;
                star.SetParent(_root.transform, false);
                CombatGeometry.Primitive(star, "Star blade horizontal", PrimitiveType.Cube, Vector3.zero,
                    new Vector3(0.21f, 0.024f, 0.012f), _red);
                CombatGeometry.Primitive(star, "Star blade vertical", PrimitiveType.Cube, Vector3.zero,
                    new Vector3(0.024f, 0.21f, 0.012f), _red);
                _stars[i] = star;
                star.gameObject.SetActive(false);
                _warnings[i] = MakeLine("Incoming ballistic warning", _red, 0.013f);
                _landingRings[i] = MakeLine("Incoming blast zone", _red, 0.028f);
            }

            var reticle = new GameObject("White cross reticle - outlined");
            reticle.layer = 2; reticle.transform.SetParent(_root.transform, false);
            _reticleMesh = CreateReticle(false, false); reticle.AddComponent<MeshFilter>().sharedMesh = _reticleMesh;
            _reticle = reticle.AddComponent<MeshRenderer>(); _reticle.sharedMaterial = _reticleMaterial;
            _reticle.shadowCastingMode = ShadowCastingMode.Off; _reticle.receiveShadows = false; reticle.SetActive(false);

            var outline = new GameObject("Reticle contrast outline");
            outline.layer = 2; outline.transform.SetParent(_root.transform, false);
            _reticleOutlineMesh = CreateReticle(true, false); outline.AddComponent<MeshFilter>().sharedMesh = _reticleOutlineMesh;
            _reticleOutline = outline.AddComponent<MeshRenderer>(); _reticleOutline.sharedMaterial = _reticleOutlineMaterial;
            _reticleOutline.shadowCastingMode = ShadowCastingMode.Off; _reticleOutline.receiveShadows = false; outline.SetActive(false);

            var hit = new GameObject("Confirmed hit marker");
            hit.layer = 2; hit.transform.SetParent(_root.transform, false);
            _hitMarkerMesh = CreateReticle(false, true); hit.AddComponent<MeshFilter>().sharedMesh = _hitMarkerMesh;
            _hitMarker = hit.AddComponent<MeshRenderer>(); _hitMarker.sharedMaterial = _reticleHitMaterial;
            _hitMarker.shadowCastingMode = ShadowCastingMode.Off; _hitMarker.receiveShadows = false; hit.SetActive(false);

            _aimArc = MakeLine("Grenade aim trajectory", _amber, 0.009f);
            _leftAimArc = MakeLine("Left grenade trajectory", _amber, 0.012f);
            _leftLanding = MakeLine("Left grenade landing marker", _amber, 0.015f);
        }

        private static Material MakeAtmoMaterial(string name, Texture2D tex, Color color, bool additive, float fogStrength, int queue)
        {
            var shader = Resources.Load<Shader>("ShanghaiVR/WarAtmosphereUnlit");
            if (shader == null) return CombatGeometry.MakeMaterial(name, color, additive);
            var mat = new Material(shader) { name = name, enableInstancing = true, renderQueue = queue };
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            mat.SetFloat("_FogStrength", fogStrength);
            return mat;
        }

        private AnimatedPuff MakePuff(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.layer = 2;
            go.transform.SetParent(_root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            return new AnimatedPuff { Transform = go.transform, Renderer = r };
        }

        private static Mesh CreateCrossQuadMesh()
        {
            var verts = new System.Collections.Generic.List<Vector3>(12);
            var uvs = new System.Collections.Generic.List<Vector2>(12);
            var cols = new System.Collections.Generic.List<Color>(12);
            var tris = new System.Collections.Generic.List<int>(18);
            foreach (float yaw in new[] { 0f, 60f, 120f })
            {
                Quaternion q = Quaternion.Euler(0f, yaw, 0f);
                int k = verts.Count;
                verts.Add(q * new Vector3(-0.5f, -0.5f, 0f));
                verts.Add(q * new Vector3(0.5f, -0.5f, 0f));
                verts.Add(q * new Vector3(0.5f, 0.5f, 0f));
                verts.Add(q * new Vector3(-0.5f, 0.5f, 0f));
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                cols.Add(Color.white); cols.Add(Color.white); cols.Add(Color.white); cols.Add(Color.white);
                tris.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
            }
            var mesh = new Mesh { name = "Explosion cross plume" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateFlatQuadMesh()
        {
            var mesh = new Mesh { name = "Flat decal quad" };
            mesh.SetVertices(new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) });
            mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) });
            mesh.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateShockwaveRingMesh()
        {
            const int segs = 24;
            var verts = new Vector3[segs * 2];
            var uvs = new Vector2[segs * 2];
            var cols = new Color[segs * 2];
            var tris = new int[segs * 6];
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts[i * 2] = new Vector3(c * 0.65f, s * 0.65f, 0f);
                verts[i * 2 + 1] = new Vector3(c, s, 0f);
                uvs[i * 2] = new Vector2(0.5f, 0.5f);
                uvs[i * 2 + 1] = new Vector2(0.5f, 0.5f);
                cols[i * 2] = new Color(1f, 1f, 1f, 0.1f);
                cols[i * 2 + 1] = new Color(1f, 1f, 1f, 0.85f);
                int next = (i + 1) % segs;
                int ti = i * 6;
                tris[ti] = i * 2; tris[ti + 1] = next * 2; tris[ti + 2] = i * 2 + 1;
                tris[ti + 3] = next * 2; tris[ti + 4] = next * 2 + 1; tris[ti + 5] = i * 2 + 1;
            }
            var mesh = new Mesh { name = "Shockwave ring" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateReticle(bool outline, bool hitMarker)
        {
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            float inner = outline ? .12f : .18f;
            float outer = outline ? .89f : .82f;
            float width = outline ? .16f : .085f;
            if (hitMarker)
            {
                inner = .43f; outer = .91f; width = .09f;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 direction = Quaternion.Euler(0f, 0f, 45f + i * 90f) * Vector3.up;
                    AddBar(vertices, triangles, direction * inner, direction * outer, width);
                }
            }
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 direction = Quaternion.Euler(0f, 0f, i * 90f) * Vector3.up;
                    AddBar(vertices, triangles, direction * inner, direction * outer, width);
                }
                AddDisc(vertices, triangles, outline ? .11f : .065f);
            }
            var mesh = new Mesh { name = hitMarker ? "Confirmed hit ticks" : outline ? "Crosshair outline" : "White crosshair" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        private static void AddBar(System.Collections.Generic.List<Vector3> vertices,
            System.Collections.Generic.List<int> triangles, Vector3 from, Vector3 to, float width)
        {
            Vector3 direction = (to - from).normalized;
            Vector3 side = new Vector3(-direction.y, direction.x, 0f) * width * .5f;
            int k = vertices.Count;
            vertices.Add(from - side); vertices.Add(from + side); vertices.Add(to + side); vertices.Add(to - side);
            triangles.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3, k + 2, k + 1, k, k + 3, k + 2, k });
        }

        private static void AddDisc(System.Collections.Generic.List<Vector3> vertices,
            System.Collections.Generic.List<int> triangles, float radius)
        {
            const int sections = 16;
            int centre = vertices.Count; vertices.Add(Vector3.zero);
            for (int i = 0; i < sections; i++)
            {
                float angle = i * Mathf.PI * 2f / sections;
                vertices.Add(new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
            for (int i = 0; i < sections; i++)
            {
                int next = centre + 1 + (i + 1) % sections, current = centre + 1 + i;
                triangles.AddRange(new[] { centre, current, next, centre, next, current });
            }
        }

        private Camera _cachedCamera;

        private TimedVisual MakeSolid(string name, PrimitiveType type, Material material)
        {
            var t = CombatGeometry.Primitive(_root.transform, name + " effect", type, Vector3.zero, Vector3.one, material);
            t.gameObject.SetActive(false);
            return new TimedVisual { Transform = t, Renderer = t.GetComponent<MeshRenderer>() };
        }

        private TimedVisual MakeCustom(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name + " effect");
            go.layer = 2;
            go.transform.SetParent(_root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(false);
            return new TimedVisual { Transform = go.transform, Renderer = renderer };
        }

        private static Mesh CreateStarFlashMesh()
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            foreach (float roll in new[] { 0f, 60f, 120f })
            {
                Quaternion q = Quaternion.Euler(0f, 0f, roll);
                int k = verts.Count;
                verts.Add(q * new Vector3(0f, 0f, -0.05f));
                verts.Add(q * new Vector3(0.34f, 0f, 0.22f));
                verts.Add(q * new Vector3(0f, 0f, 0.85f));
                verts.Add(q * new Vector3(-0.34f, 0f, 0.22f));
                tris.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3, k + 2, k + 1, k, k + 3, k + 2, k });
            }
            var mesh = new Mesh { name = "Star muzzle flash" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private LineRenderer MakeLine(string name, Material material, float width)
        {
            var go = new GameObject(name);
            go.layer = 2;
            go.transform.SetParent(_root.transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.startWidth = line.endWidth = width;
            line.positionCount = 2;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            go.SetActive(false);
            return line;
        }

        public void Tick(float dt)
        {
            _trailClock += dt;
            TickPool(_traces, dt, false);
            TickPool(_flashes, dt, true);
            TickPool(_impacts, dt, true);
            TickPool(_craters, dt, false);
            if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled) _cachedCamera = Camera.main;
            Camera cam = _cachedCamera;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            bool hasCam = cam != null;
            TickPuffs(_puffs, dt, camPos, hasCam);
            TickPuffs(_shockwaves, dt, camPos, false);
            TickDebris(_debris, dt);
            TickDebris(_sparks, dt);
            TickDebris(_shells, dt);
            if (_blastLightLeft > 0f)
            {
                _blastLightLeft = Mathf.Max(0f, _blastLightLeft - dt);
                float t = _blastLightLeft / Mathf.Max(0.01f, _blastLightDuration);
                _blastLight.intensity = _blastLightPeak * t * t;
                if (_blastLightLeft <= 0f) _blastLight.gameObject.SetActive(false);
            }
            _hitLeft = Mathf.Max(0f, _hitLeft - dt);
        }

        private void TickPuffs(AnimatedPuff[] pool, float dt, Vector3 camPos, bool allowBillboard)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                var p = pool[i];
                if (p.Left <= 0f) continue;
                if (p.Delay > 0f)
                {
                    p.Delay -= dt;
                    if (p.Delay <= 0f) p.Transform.gameObject.SetActive(true);
                    continue;
                }
                p.Left = Mathf.Max(0f, p.Left - dt);
                if (p.Left <= 0f) { p.Transform.gameObject.SetActive(false); continue; }
                float progress = 1f - p.Left / Mathf.Max(0.01f, p.Duration);
                float ease = 1f - Mathf.Pow(1f - progress, 2.3f);
                p.Velocity.y -= p.Gravity * dt;
                p.Transform.position += p.Velocity * dt;
                p.Velocity *= Mathf.Max(0f, 1f - dt * p.Drag);
                p.Transform.localScale = Vector3.Lerp(p.StartScale, p.EndScale, ease);
                p.Roll += p.RollSpeed * dt;
                if (p.Billboard && allowBillboard)
                {
                    Vector3 toCam = camPos - p.Transform.position;
                    if (toCam.sqrMagnitude > 0.0001f)
                        p.Transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, p.Roll);
                }
                else if (Mathf.Abs(p.RollSpeed) > 0.01f)
                {
                    p.Transform.Rotate(0f, 0f, p.RollSpeed * dt, Space.Self);
                }

                // Smooth 3-stop thermal color ramp + fade-in + cubic fade-out via zero-GC MaterialPropertyBlock!
                Color c = progress < 0.35f
                    ? Color.Lerp(p.StartColor, p.MidColor, progress / 0.35f)
                    : Color.Lerp(p.MidColor, p.EndColor, (progress - 0.35f) / 0.65f);
                float fadeIn = Mathf.Clamp01(progress / 0.07f);
                float fadeOut = Mathf.Pow(1f - progress, 1.55f);
                c.a *= fadeIn * fadeOut;
                _mpb.SetColor(TintId, c);
                p.Renderer.SetPropertyBlock(_mpb);
            }
        }

        private static void TickDebris(DebrisChunk[] pool, float dt)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                var d = pool[i];
                if (d.Left <= 0f) continue;
                d.Left = Mathf.Max(0f, d.Left - dt);
                if (d.Left <= 0f) { d.Transform.gameObject.SetActive(false); continue; }
                d.Velocity.y -= (d.Streak ? 13.5f : 11.8f) * dt;
                Vector3 next = d.Transform.position + d.Velocity * dt;
                if (next.y < d.FloorY)
                {
                    next.y = d.FloorY;
                    d.Velocity.y = -d.Velocity.y * (d.Streak ? 0.42f : 0.32f);
                    d.Velocity.x *= 0.68f; d.Velocity.z *= 0.68f;
                }
                d.Transform.position = next;
                float t = d.Left / Mathf.Max(0.01f, d.Duration);
                if (d.Streak)
                {
                    if (d.Velocity.sqrMagnitude > 0.05f)
                        d.Transform.rotation = Quaternion.LookRotation(d.Velocity.normalized);
                    float speedStretch = Mathf.Clamp(d.Velocity.magnitude * 0.055f, 0.08f, 0.72f);
                    d.Transform.localScale = new Vector3(d.BaseScale.x * t, d.BaseScale.y * t, speedStretch * Mathf.Sqrt(t));
                }
                else
                {
                    d.Transform.Rotate(d.AngularVelocity * dt, Space.Self);
                    if (t < 0.25f) d.Transform.localScale = d.BaseScale * (t / 0.25f);
                }
            }
        }

        public void ConfirmHit(Vector3 point, Vector3 normal)
        {
            _hitLeft = .16f;
            _hitPoint = point;
            _hitNormal = normal.sqrMagnitude > .001f ? normal.normalized : Vector3.up;
        }

        private void TickPool(TimedVisual[] pool, float dt, bool shrink)
        {
            foreach (var item in pool)
            {
                if (item.Left <= 0f) continue;
                item.Left = Mathf.Max(0f, item.Left - dt);
                if (item.Left <= 0f) item.Transform.gameObject.SetActive(false);
                else if (shrink) item.Transform.localScale = item.Scale * Mathf.Lerp(0.35f, 1f, item.Left / item.Duration);
                else if (item.FadeTint && item.Renderer != null)
                {
                    float alpha = item.Left < 2.2f ? Mathf.Clamp01(item.Left / 2.2f) : 1f;
                    _mpb.SetColor(TintId, new Color(1f, 1f, 1f, alpha));
                    item.Renderer.SetPropertyBlock(_mpb);
                }
            }
        }

        public void Tracer(Vector3 from, Vector3 to, bool hostile = false)
        {
            if ((to - from).sqrMagnitude < 0.0001f) return;
            var item = _traces[_traceCursor++ % TraceCapacity];
            item.Line.sharedMaterial = hostile ? _red : _amber;
            item.Line.SetPosition(0, from);
            item.Line.SetPosition(1, to);
            Show(item, Vector3.one, 0.075f);
        }

        public void Slash(Vector3 origin, Vector3 direction)
        {
            Vector3 fwd = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            var arc = _traces[_traceCursor++ % TraceCapacity];
            arc.Line.sharedMaterial = _silver;
            arc.Line.SetPosition(0, origin + right * 0.55f + Vector3.up * 0.45f);
            arc.Line.SetPosition(1, origin - right * 0.55f - Vector3.up * 0.25f + fwd * 0.45f);
            Show(arc, Vector3.one, 0.14f);
        }

        public void Flash(Vector3 point, Vector3 direction, bool heavy = false)
        {
            var item = _flashes[_flashCursor++ % FlashCapacity];
            float spin = (_flashCursor * 47f) % 360f;
            item.Transform.SetPositionAndRotation(point + direction * 0.02f,
                Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, spin));
            Show(item, new Vector3(heavy ? 0.16f : 0.11f, heavy ? 0.16f : 0.11f, heavy ? 0.34f : 0.21f), 0.055f);

            // One small warm-grey curl rises clear of the sightline, reusing the existing puff pool.
            SpawnPuff(point + direction * 0.035f, Quaternion.LookRotation(direction),
                direction * 0.35f + Vector3.up * 0.55f,
                Vector3.one * 0.055f, Vector3.one * (heavy ? 0.42f : 0.26f), 0.45f, _dustPuffMat,
                new Color(0.68f, 0.65f, 0.60f, 0.34f), new Color(0.60f, 0.58f, 0.54f, 0.14f),
                new Color(0.55f, 0.53f, 0.50f, 0f), 24f);
        }

        private void SpawnPuff(Vector3 pos, Quaternion rot, Vector3 vel, Vector3 startScale, Vector3 endScale,
            float duration, Material mat, Color startColor, Color midColor, Color endColor,
            float rollSpeed = 35f, float gravity = 0f, float drag = 1.6f, bool billboard = true, float delay = 0f)
        {
            var p = _puffs[_puffCursor++ % ExplosionPuffCapacity];
            p.Renderer.sharedMaterial = mat;
            p.Transform.SetPositionAndRotation(pos, rot);
            p.Transform.localScale = startScale;
            p.Velocity = vel;
            p.Gravity = gravity;
            p.Drag = drag;
            p.StartScale = startScale;
            p.EndScale = endScale;
            p.StartColor = startColor;
            p.MidColor = midColor;
            p.EndColor = endColor;
            p.Left = p.Duration = duration;
            p.Delay = delay;
            p.Roll = (_puffCursor * 53f) % 360f;
            p.RollSpeed = rollSpeed;
            p.Billboard = billboard;
            _mpb.SetColor(TintId, startColor);
            p.Renderer.SetPropertyBlock(_mpb);
            p.Transform.gameObject.SetActive(delay <= 0f);
        }

        public void EjectShell(Vector3 origin, Vector3 right, Vector3 up, Vector3 forward, bool rifle = false)
        {
            var sh = _shells[_shellCursor++ % ShellCapacity];
            float jitter = ((_shellCursor * 37) % 11 - 5) * 0.06f;
            sh.Transform.position = origin + right * 0.028f + up * 0.024f - forward * 0.06f;
            sh.Transform.rotation = Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward : Vector3.forward, up);
            sh.BaseScale = rifle ? new Vector3(0.011f, 0.018f, 0.011f) : new Vector3(0.0085f, 0.011f, 0.0085f);
            sh.Transform.localScale = sh.BaseScale;
            sh.Velocity = right * (1.55f + jitter) + up * (1.25f + Mathf.Abs(jitter) * 0.8f) - forward * (0.28f - jitter * 0.4f);
            sh.AngularVelocity = new Vector3(540f + (_shellCursor % 4) * 110f, 380f, 720f);
            float floorY = Mathf.Max(0.015f, origin.y - 1.32f);
            if (Physics.Raycast(sh.Transform.position, Vector3.down, out RaycastHit floorHit, 3.0f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                floorY = floorHit.point.y + 0.012f;
            sh.FloorY = floorY;
            sh.Left = sh.Duration = 1.65f;
            sh.Transform.gameObject.SetActive(true);
        }

        public void Impact(Vector3 point, Vector3 normal, bool explosion = false, ImpactKind kind = ImpactKind.Masonry)
        {
            if (normal.sqrMagnitude < 0.001f) normal = Vector3.up;
            normal.Normalize();
            if (explosion)
            {
                // Stage 1: Blinding warm dynamic blast flash light illuminating wet cobbles & brick facades
                _blastLight.transform.position = point + normal * 0.75f;
                _blastLightPeak = 24f;
                _blastLight.intensity = _blastLightPeak;
                _blastLightLeft = _blastLightDuration = 0.44f;
                _blastLight.gameObject.SetActive(true);

                // Stage 2: Incandescent white-gold core flash + 7 large volumetric billowing fireball lobes
                SpawnPuff(point + normal * 0.35f, Quaternion.identity, Vector3.up * 1.4f,
                    Vector3.one * 0.95f, Vector3.one * 3.45f, 0.28f, _fireCoreMat,
                    new Color(1.0f, 0.99f, 0.88f, 1.0f), new Color(1.0f, 0.78f, 0.28f, 0.98f), new Color(0.98f, 0.34f, 0.05f, 0.0f),
                    90f, 0f, 1.6f, true);
                for (int i = 0; i < 7; i++)
                {
                    float ang = i * 0.8976f + (_puffCursor * 0.43f);
                    float rOff = 0.28f + (i % 3) * 0.26f;
                    Vector3 off = new Vector3(Mathf.Cos(ang) * rOff, 0.30f + (i % 3) * 0.35f, Mathf.Sin(ang) * rOff);
                    SpawnPuff(point + off, Quaternion.identity,
                        new Vector3(Mathf.Cos(ang) * (1.4f + (i % 2) * 1.1f), 2.8f + (i % 3) * 1.4f, Mathf.Sin(ang) * (1.4f + (i % 2) * 1.1f)),
                        Vector3.one * (0.95f + (i % 2) * 0.30f), Vector3.one * (3.65f + (i % 3) * 0.78f),
                        0.56f + (i % 3) * 0.15f, _fireballMat,
                        new Color(1.0f, 0.92f, 0.52f, 0.98f), new Color(1.0f, 0.46f, 0.08f, 0.92f), new Color(0.50f, 0.12f, 0.03f, 0.0f),
                        (i % 2 == 0 ? 55f : -55f), -0.4f, 2.0f, true);
                }

                // Stage 3: Tall Battlefield-1 vertical dirt & masonry blast fountain shooting 6-8m straight up
                for (int f = 0; f < 5; f++)
                {
                    float ang = f * 1.2566f + 0.35f;
                    SpawnPuff(point + new Vector3(Mathf.Cos(ang) * 0.25f, 0.25f, Mathf.Sin(ang) * 0.25f),
                        Quaternion.identity,
                        new Vector3(Mathf.Cos(ang) * 1.45f, 7.2f + f * 1.35f, Mathf.Sin(ang) * 1.45f),
                        Vector3.one * 0.78f, Vector3.one * (3.2f + f * 0.42f), 1.15f + f * 0.20f, _dustPuffMat,
                        new Color(0.40f, 0.35f, 0.28f, 0.90f), new Color(0.28f, 0.25f, 0.22f, 0.75f), new Color(0.22f, 0.21f, 0.20f, 0.0f),
                        (f % 2 == 0 ? 40f : -40f), 8.2f, 0.80f, true);
                }

                // Stage 4: Soft ground concussion pressure ring fading smoothly to zero
                var ring = _shockwaves[_shockwaveCursor++ % ShockwaveCapacity];
                ring.Renderer.sharedMaterial = _shockwaveMat;
                ring.Transform.SetPositionAndRotation(point + normal * 0.05f, Quaternion.LookRotation(normal));
                ring.StartScale = Vector3.one * 0.55f;
                ring.EndScale = Vector3.one * 5.2f;
                ring.Velocity = Vector3.zero;
                ring.Gravity = 0f;
                ring.Drag = 0f;
                ring.StartColor = new Color(1.0f, 0.80f, 0.45f, 0.48f);
                ring.MidColor = new Color(0.85f, 0.58f, 0.32f, 0.24f);
                ring.EndColor = new Color(0.55f, 0.45f, 0.35f, 0.0f);
                ring.Left = ring.Duration = 0.36f;
                ring.Delay = 0f;
                ring.Roll = 0f;
                ring.RollSpeed = 0f;
                ring.Billboard = false;
                ring.Transform.localScale = ring.StartScale;
                _mpb.SetColor(TintId, ring.StartColor);
                ring.Renderer.SetPropertyBlock(_mpb);
                ring.Transform.gameObject.SetActive(true);

                // Stage 5: 6 layered thick dark wartime mushroom smoke plumes billowing & dissolving smoothly over 3.2s
                for (int s = 0; s < 6; s++)
                {
                    float ang = s * 1.0472f + 0.5f;
                    Vector3 off = new Vector3(Mathf.Cos(ang) * (0.28f + s * 0.08f), 0.40f + s * 0.38f, Mathf.Sin(ang) * (0.28f + s * 0.08f));
                    SpawnPuff(point + off, Quaternion.identity,
                        new Vector3(Mathf.Cos(ang) * 0.55f + 0.18f, 1.85f + s * 0.55f, Mathf.Sin(ang) * 0.55f),
                        Vector3.one * (1.15f + s * 0.18f), Vector3.one * (4.2f + s * 0.65f), 2.2f + s * 0.32f, _blastSmokeMat,
                        new Color(0.34f, 0.25f, 0.19f, 0.86f), new Color(0.14f, 0.14f, 0.15f, 0.72f), new Color(0.22f, 0.23f, 0.24f, 0.0f),
                        (s % 2 == 0 ? 22f : -22f), -0.15f, 1.15f, true, s * 0.03f);
                }

                // Stage 6: 16 high-speed incandescent fragmentation spark streaks + 16 ballistic 3D charred debris chunks
                for (int k = 0; k < 16; k++)
                {
                    var sp = _sparks[_sparkCursor++ % SparkCapacity];
                    float az = k * 0.3927f + (_sparkCursor % 5) * 0.17f;
                    float spd = 6.5f + (k % 5) * 2.4f;
                    sp.Transform.position = point + Vector3.up * 0.28f;
                    sp.Velocity = new Vector3(Mathf.Cos(az) * spd, 3.8f + (k % 4) * 2.2f, Mathf.Sin(az) * spd);
                    sp.Transform.rotation = Quaternion.LookRotation(sp.Velocity.normalized);
                    sp.FloorY = Mathf.Max(0.03f, point.y);
                    sp.Left = sp.Duration = 0.42f + (k % 4) * 0.14f;
                    sp.Transform.gameObject.SetActive(true);
                }
                for (int d = 0; d < 16; d++)
                {
                    var chunk = _debris[_debrisCursor++ % DebrisCapacity];
                    float az = d * 0.3927f + (_debrisCursor % 7) * 0.19f;
                    float spd = 2.6f + (d % 5) * 1.45f;
                    chunk.Transform.position = point + Vector3.up * 0.25f;
                    chunk.BaseScale = new Vector3(0.06f + (d % 3) * 0.045f, 0.04f + (d % 2) * 0.035f, 0.08f + (d % 4) * 0.03f);
                    chunk.Transform.localScale = chunk.BaseScale;
                    chunk.Velocity = new Vector3(Mathf.Cos(az) * spd, 4.4f + (d % 4) * 1.55f, Mathf.Sin(az) * spd);
                    chunk.AngularVelocity = new Vector3(260f + d * 42f, 190f + d * 35f, 220f);
                    chunk.FloorY = Mathf.Max(0.03f, point.y);
                    chunk.Left = chunk.Duration = 1.65f + (d % 3) * 0.42f;
                    chunk.Transform.gameObject.SetActive(true);
                }

                // Stage 7: Persistent scorched blast crater decal fading smoothly over final 2.2s
                var crater = _craters[_craterCursor++ % CraterCapacity];
                crater.Transform.SetPositionAndRotation(point + normal * 0.015f, Quaternion.LookRotation(normal));
                if (crater.Renderer != null)
                {
                    _mpb.SetColor(TintId, Color.white);
                    crater.Renderer.SetPropertyBlock(_mpb);
                }
                Show(crater, new Vector3(2.8f, 2.8f, 1f), 9.5f);
                return;
            }

            // Material-aware bullet hit: sparks on steel/helmets, stone chips on masonry, wood splinters, or flesh mist
            if (kind == ImpactKind.Headshot || kind == ImpactKind.Metal)
            {
                bool head = kind == ImpactKind.Headshot;
                var item = _impacts[_impactCursor++ % ImpactCapacity];
                if (item.Renderer != null) item.Renderer.sharedMaterial = head ? _amber : _white;
                item.Transform.SetPositionAndRotation(point + normal * 0.012f, Quaternion.LookRotation(normal));
                Show(item, head ? new Vector3(0.14f, 0.14f, 0.09f) : new Vector3(0.095f, 0.095f, 0.06f), head ? 0.12f : 0.08f);

                int sparkCount = head ? 5 : 4;
                for (int k = 0; k < sparkCount; k++)
                {
                    var sp = _sparks[_sparkCursor++ % SparkCapacity];
                    float az = k * 1.25f + (_sparkCursor % 5) * 0.41f;
                    Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                    Vector3 bitangent = Vector3.Cross(normal, tangent).normalized;
                    Vector3 dir = (normal * 0.85f + tangent * Mathf.Cos(az) * 0.72f + bitangent * Mathf.Sin(az) * 0.72f).normalized;
                    sp.Transform.position = point + normal * 0.02f;
                    sp.Velocity = dir * (4.2f + (k % 3) * 1.4f) + Vector3.up * 1.2f;
                    sp.Transform.rotation = Quaternion.LookRotation(sp.Velocity.normalized);
                    sp.FloorY = Mathf.Max(0.02f, point.y - 1.4f);
                    sp.Left = sp.Duration = head ? 0.30f : 0.22f;
                    sp.Transform.gameObject.SetActive(true);
                }
                if (head)
                {
                    SpawnPuff(point + normal * 0.06f, Quaternion.identity, normal * 0.5f + Vector3.up * 0.45f,
                        Vector3.one * 0.16f, Vector3.one * 0.48f, 0.32f, _dustPuffMat,
                        new Color(0.55f, 0.14f, 0.10f, 0.62f), new Color(0.38f, 0.12f, 0.10f, 0.32f), new Color(0.25f, 0.10f, 0.09f, 0.0f),
                        45f, 0.6f, 2.2f, true);
                }
                else
                {
                    var mark = _impacts[_impactCursor++ % ImpactCapacity];
                    if (mark.Renderer != null) mark.Renderer.sharedMaterial = _mark;
                    mark.Transform.SetPositionAndRotation(point + normal * 0.003f, Quaternion.LookRotation(normal));
                    Show(mark, new Vector3(0.036f, 0.036f, 0.004f), 3.4f);
                }
                return;
            }

            if (kind == ImpactKind.Flesh)
            {
                SpawnPuff(point + normal * 0.05f, Quaternion.identity, normal * 0.65f + Vector3.up * 0.25f,
                    Vector3.one * 0.14f, Vector3.one * 0.44f, 0.34f, _dustPuffMat,
                    new Color(0.46f, 0.14f, 0.11f, 0.56f), new Color(0.36f, 0.16f, 0.13f, 0.28f), new Color(0.26f, 0.18f, 0.16f, 0.0f),
                    40f, 0.8f, 2.4f, true);
                return;
            }

            bool wood = kind == ImpactKind.Wood;
            var hitFlash = _impacts[_impactCursor++ % ImpactCapacity];
            if (hitFlash.Renderer != null) hitFlash.Renderer.sharedMaterial = _white;
            hitFlash.Transform.SetPositionAndRotation(point + normal * 0.012f, Quaternion.LookRotation(normal));
            Show(hitFlash, new Vector3(0.085f, 0.085f, 0.05f), 0.075f);

            SpawnPuff(point + normal * 0.08f, Quaternion.identity, normal * 0.85f + Vector3.up * 0.5f,
                Vector3.one * 0.14f, Vector3.one * 0.52f, 0.42f, _dustPuffMat,
                wood ? new Color(0.56f, 0.42f, 0.26f, 0.56f) : new Color(0.68f, 0.64f, 0.56f, 0.58f),
                wood ? new Color(0.44f, 0.33f, 0.22f, 0.32f) : new Color(0.55f, 0.52f, 0.47f, 0.35f),
                new Color(0.45f, 0.42f, 0.38f, 0.0f),
                35f, 0.4f, 2.0f, true);

            // 3 tiny ballistic chips/splinters flying outward from brick or crate impact
            for (int c = 0; c < 3; c++)
            {
                var chip = _debris[_debrisCursor++ % DebrisCapacity];
                float az = c * 2.1f + (_debrisCursor % 7) * 0.35f;
                Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 bitangent = Vector3.Cross(normal, tangent).normalized;
                chip.Transform.position = point + normal * 0.03f;
                chip.BaseScale = wood ? new Vector3(0.018f, 0.012f, 0.072f) : new Vector3(0.028f, 0.022f, 0.032f);
                chip.Transform.localScale = chip.BaseScale;
                chip.Velocity = (normal * 0.9f + tangent * Mathf.Cos(az) * 0.55f + bitangent * Mathf.Sin(az) * 0.55f) * (2.6f + c * 0.7f) + Vector3.up * 1.4f;
                chip.AngularVelocity = new Vector3(420f + c * 90f, 310f, 280f);
                chip.FloorY = Mathf.Max(0.02f, point.y - 1.5f);
                chip.Left = chip.Duration = 0.75f + c * 0.18f;
                chip.Transform.gameObject.SetActive(true);
            }

            var pock = _impacts[_impactCursor++ % ImpactCapacity];
            if (pock.Renderer != null) pock.Renderer.sharedMaterial = _mark;
            pock.Transform.SetPositionAndRotation(point + normal * 0.003f, Quaternion.LookRotation(normal));
            Show(pock, new Vector3(0.036f, 0.036f, 0.004f), 3.4f);
        }

        private static void Show(TimedVisual item, Vector3 scale, float duration)
        {
            item.Left = item.Duration = duration;
            item.Scale = scale;
            item.Transform.localScale = scale;
            item.Transform.gameObject.SetActive(true);
        }

        public bool TryGetHitPoint(out Vector3 point)
        {
            point = _hitPoint;
            return _hitLeft > 0f;
        }

        public void Aim(Vector3 point, Vector3 normal, Vector3 head, bool blocked, bool visible,
            Vector3[] arc, int arcCount, float sizeScale = 1f, bool hitVisible = false)
        {
            if (!_root) return;
            _reticle.gameObject.SetActive(visible);
            _reticleOutline.gameObject.SetActive(visible);
            _hitMarker.gameObject.SetActive(hitVisible && _hitLeft > 0f);
            _aimArc.gameObject.SetActive(visible && arcCount > 2);
            if (!visible && !hitVisible) return;
            float distance = Vector3.Distance(point, head);
            float radius = Mathf.Clamp(distance * .016f * Mathf.Clamp(sizeScale, .7f, 1.6f), .005f, .85f);
            Vector3 toHead = head - point;
            if (toHead.sqrMagnitude < .000001f) toHead = normal;
            toHead.Normalize();
            if (toHead.sqrMagnitude < .001f) toHead = Vector3.back;
            normal = normal.sqrMagnitude > .001f ? normal.normalized : toHead;
            Vector3 up = Mathf.Abs(Vector3.Dot(toHead, Vector3.up)) > .96f ? Vector3.forward : Vector3.up;
            var basis = Quaternion.LookRotation(toHead, up);
            Vector3 position = point + normal * Mathf.Clamp(radius * .10f, .004f, .018f) + toHead * .003f;
            _reticle.transform.SetPositionAndRotation(position, basis);
            _reticle.transform.localScale = Vector3.one * radius;
            _reticle.sharedMaterial = blocked ? _reticleBlockedMaterial : _reticleMaterial;
            _reticleOutline.transform.SetPositionAndRotation(position - toHead * .0005f, basis);
            _reticleOutline.transform.localScale = Vector3.one * radius;
            if (_hitLeft > 0f)
            {
                Vector3 hitToHead = head - _hitPoint;
                float hitDistance = Mathf.Max(.05f, hitToHead.magnitude);
                hitToHead = hitToHead.sqrMagnitude < .000001f ? Vector3.back : hitToHead / hitDistance;
                Vector3 hitUp = Mathf.Abs(Vector3.Dot(hitToHead, Vector3.up)) > .96f ? Vector3.forward : Vector3.up;
                var hitBasis = Quaternion.LookRotation(hitToHead, hitUp);
                float hitRadius = Mathf.Clamp(hitDistance * .016f * Mathf.Clamp(sizeScale, .7f, 1.6f), .005f, .85f);
                Vector3 hitPosition = _hitPoint + _hitNormal * Mathf.Clamp(hitRadius * .10f, .004f, .018f) + hitToHead * .003f;
                _hitMarker.transform.SetPositionAndRotation(hitPosition, hitBasis);
                _hitMarker.transform.localScale = Vector3.one * hitRadius * 1.12f;
            }
            if (arcCount > 2)
            {
                _aimArc.positionCount = arcCount;
                for (int i = 0; i < arcCount; i++) _aimArc.SetPosition(i, arc[i]);
            }
        }

        public void LeftGrenadeAim(Vector3[] arc, int arcCount, Vector3 landing, Vector3 normal,
            bool visible, bool blocked)
        {
            if (!_root) return;
            _leftAimArc.gameObject.SetActive(visible && arcCount > 1);
            _leftLanding.gameObject.SetActive(visible && arcCount > 0);
            if (!visible || arcCount <= 0) return;
            var material = blocked ? _red : _amber;
            _leftAimArc.sharedMaterial = material;
            _leftLanding.sharedMaterial = material;
            if (arcCount > 1)
            {
                _leftAimArc.positionCount = arcCount;
                for (int i = 0; i < arcCount; i++) _leftAimArc.SetPosition(i, arc[i]);
            }
            if (normal.sqrMagnitude < .001f) normal = Vector3.up;
            Ring(_leftLanding, landing + normal.normalized * .018f, Quaternion.LookRotation(normal.normalized), .24f);
        }

        public void Projectile(int index, Vector3 point, Vector3 velocity, bool rocket, bool hostile, bool shuriken = false)
        {
            var gren = _projectiles[index];
            var rkt = _rockets[index];
            var star = _stars[index];
            gren.gameObject.SetActive(!shuriken && !rocket);
            rkt.gameObject.SetActive(!shuriken && rocket);
            star.gameObject.SetActive(shuriken);
            if (shuriken)
            {
                star.position = point;
                if (velocity.sqrMagnitude > 0.001f)
                    star.rotation = Quaternion.LookRotation(velocity) * Quaternion.Euler(0f, 0f, Time.time * 720f);
                return;
            }
            if (rocket)
            {
                rkt.position = point;
                if (velocity.sqrMagnitude > 0.001f) rkt.rotation = Quaternion.LookRotation(velocity);
                if (Mathf.FloorToInt((_trailClock + index * 0.17f) * 28f) != Mathf.FloorToInt((_trailClock - 0.016f + index * 0.17f) * 28f))
                    SpawnPuff(point - velocity.normalized * 0.22f, Quaternion.identity, Vector3.up * 0.4f,
                        Vector3.one * 0.16f, Vector3.one * 0.72f, 0.48f, _dustPuffMat,
                        new Color(0.85f, 0.78f, 0.68f, 0.55f), new Color(0.55f, 0.54f, 0.52f, 0.30f), new Color(0.4f, 0.4f, 0.4f, 0.0f),
                        40f, 0f, 1.5f, true);
                return;
            }
            gren.position = point;
            // Realistic end-over-end stick grenade tumble in flight + subtle burning fuse smoke wisp
            Vector3 fwd = velocity.sqrMagnitude > 0.001f ? velocity.normalized : Vector3.forward;
            gren.rotation = Quaternion.LookRotation(fwd) * Quaternion.Euler(Time.time * 540f + index * 97f, 0f, 22f);
            if (Mathf.FloorToInt((_trailClock + index * 0.13f) * 18f) != Mathf.FloorToInt((_trailClock - 0.016f + index * 0.13f) * 18f))
                SpawnPuff(point, Quaternion.identity, Vector3.up * 0.35f,
                    Vector3.one * 0.09f, Vector3.one * 0.36f, 0.35f, _dustPuffMat,
                    hostile ? new Color(1.0f, 0.45f, 0.20f, 0.50f) : new Color(0.75f, 0.72f, 0.66f, 0.42f),
                    new Color(0.45f, 0.44f, 0.42f, 0.22f), new Color(0.35f, 0.35f, 0.35f, 0.0f),
                    30f, 0f, 1.8f, true);
        }

        private readonly System.Collections.Generic.List<Vector3> _warningBestChain = new System.Collections.Generic.List<Vector3>(32);
        private readonly System.Collections.Generic.List<Vector3> _warningCurrentChain = new System.Collections.Generic.List<Vector3>(32);

        private static void AppendWarningPoint(System.Collections.Generic.List<Vector3> chain, Vector3 pt, ref float chainLen)
        {
            if (chain.Count == 0)
            {
                chain.Add(pt);
                return;
            }
            float segLen = Vector3.Distance(chain[chain.Count - 1], pt);
            if (segLen > 1e-4f)
            {
                chain.Add(pt);
                chainLen += segLen;
            }
        }

        private void CommitWarningChain(ref float bestLen, ref float currentLen)
        {
            // Keep a single continuous outer arc: pick the longest valid arc (tie-breaking toward landing side).
            if (_warningCurrentChain.Count >= 2 && currentLen >= bestLen && currentLen > 1e-4f)
            {
                _warningBestChain.Clear();
                for (int i = 0; i < _warningCurrentChain.Count; i++)
                    _warningBestChain.Add(_warningCurrentChain[i]);
                bestLen = currentLen;
            }
            _warningCurrentChain.Clear();
            currentLen = 0f;
        }

        public void Warning(int index, Vector3[] path, int count, Vector3 landing, Vector3 normal, float radius)
        {
            const float MinEyeDistance = 1.35f;
            var line = _warnings[index];
            if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled) _cachedCamera = Camera.main;
            Camera cam = _cachedCamera;
            _warningBestChain.Clear();
            _warningCurrentChain.Clear();
            if (cam == null || count < 2)
            {
                for (int i = 0; i < count; i++) _warningBestChain.Add(path[i]);
            }
            else
            {
                Vector3 camPos = cam.transform.position;
                float rSq = MinEyeDistance * MinEyeDistance;
                float bestLen = 0f;
                float currentLen = 0f;

                for (int i = 0; i < count - 1; i++)
                {
                    Vector3 a = path[i];
                    Vector3 b = path[i + 1];
                    Vector3 d = b - a;
                    float qa = Vector3.Dot(d, d);
                    if (qa <= 1e-10f) continue;

                    Vector3 m = a - camPos;
                    float qb = 2f * Vector3.Dot(m, d);
                    float qc = Vector3.Dot(m, m) - rSq;
                    float disc = qb * qb - 4f * qa * qc;

                    if (disc <= 0f)
                    {
                        // Entire segment lies outside (or tangent to) the near-eye safety sphere.
                        AppendWarningPoint(_warningCurrentChain, a, ref currentLen);
                        AppendWarningPoint(_warningCurrentChain, b, ref currentLen);
                        continue;
                    }

                    float sqrtDisc = Mathf.Sqrt(disc);
                    float inv2a = 0.5f / qa;
                    float t0 = (-qb - sqrtDisc) * inv2a;
                    float t1 = (-qb + sqrtDisc) * inv2a;

                    // Open interval (t0, t1) is strictly inside the sphere; outside sub-intervals are [0, min(1, t0)] and [max(0, t1), 1].
                    if (t1 <= 0f || t0 >= 1f)
                    {
                        // Intersection occurs outside [0, 1]; entire segment [0, 1] is outside the sphere.
                        AppendWarningPoint(_warningCurrentChain, a, ref currentLen);
                        AppendWarningPoint(_warningCurrentChain, b, ref currentLen);
                    }
                    else
                    {
                        if (t0 > 0f)
                        {
                            // Segment starts outside and enters the sphere at t0.
                            AppendWarningPoint(_warningCurrentChain, a, ref currentLen);
                            AppendWarningPoint(_warningCurrentChain, a + d * t0, ref currentLen);
                        }
                        // Never bridge across the interior interval (max(0,t0), min(1,t1)).
                        CommitWarningChain(ref bestLen, ref currentLen);

                        if (t1 < 1f)
                        {
                            // Segment exits the sphere at t1 and ends outside at b; start a new continuous chain.
                            AppendWarningPoint(_warningCurrentChain, a + d * t1, ref currentLen);
                            AppendWarningPoint(_warningCurrentChain, b, ref currentLen);
                        }
                    }
                }
                CommitWarningChain(ref bestLen, ref currentLen);
            }
            if (_warningBestChain.Count >= 2)
            {
                line.gameObject.SetActive(true);
                line.positionCount = _warningBestChain.Count;
                for (int i = 0; i < _warningBestChain.Count; i++) line.SetPosition(i, _warningBestChain[i]);
            }
            else
            {
                line.gameObject.SetActive(false);
            }
            var ring = _landingRings[index];
            ring.gameObject.SetActive(true);
            Ring(ring, landing + normal * 0.025f, Quaternion.LookRotation(normal), radius);
        }

        private static void Ring(LineRenderer line, Vector3 point, Quaternion rotation, float radius)
        {
            line.positionCount = 25;
            for (int i = 0; i < 25; i++)
            {
                float angle = i * Mathf.PI * 2f / 24f;
                line.SetPosition(i, point + rotation * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
        }

        public void HideProjectile(int index)
        {
            _projectiles[index].gameObject.SetActive(false);
            _rockets[index].gameObject.SetActive(false);
            _stars[index].gameObject.SetActive(false);
            _warnings[index].gameObject.SetActive(false);
            _landingRings[index].gameObject.SetActive(false);
        }

        public void Clear(bool projectiles)
        {
            if (!_root) return;
            ClearPool(_traces);
            ClearPool(_flashes);
            ClearPool(_impacts);
            ClearPool(_craters);
            foreach (var p in _puffs) { p.Left = 0f; p.Delay = 0f; p.Transform.gameObject.SetActive(false); }
            foreach (var s in _shockwaves) { s.Left = 0f; s.Delay = 0f; s.Transform.gameObject.SetActive(false); }
            foreach (var d in _debris) { d.Left = 0f; d.Transform.gameObject.SetActive(false); }
            foreach (var sp in _sparks) { sp.Left = 0f; sp.Transform.gameObject.SetActive(false); }
            foreach (var sh in _shells) { sh.Left = 0f; sh.Transform.gameObject.SetActive(false); }
            _blastLightLeft = 0f;
            if (_blastLight != null) _blastLight.gameObject.SetActive(false);
            _reticle.gameObject.SetActive(false);
            _reticleOutline.gameObject.SetActive(false);
            _hitMarker.gameObject.SetActive(false);
            _hitLeft = 0f;
            _hitPoint = _hitNormal = Vector3.zero;
            _aimArc.gameObject.SetActive(false);
            _leftAimArc.gameObject.SetActive(false);
            _leftLanding.gameObject.SetActive(false);
            if (projectiles)
                for (int i = 0; i < ProjectileCapacity; i++) HideProjectile(i);
        }

        private static void ClearPool(TimedVisual[] pool)
        {
            foreach (var item in pool)
            {
                item.Left = 0f;
                item.Transform.gameObject.SetActive(false);
            }
        }

        public void Dispose()
        {
            Object.Destroy(_root);
            Object.Destroy(_amber);
            Object.Destroy(_red);
            Object.Destroy(_white);
            Object.Destroy(_silver);
            Object.Destroy(_debrisMat);
            Object.Destroy(_grenadeMetalMat);
            Object.Destroy(_grenadeWoodMat);
            Object.Destroy(_sparkMat);
            Object.Destroy(_brassShellMat);
            Object.Destroy(_mark);
            Object.Destroy(_fireballMat);
            Object.Destroy(_fireCoreMat);
            Object.Destroy(_blastSmokeMat);
            Object.Destroy(_dustPuffMat);
            Object.Destroy(_shockwaveMat);
            Object.Destroy(_craterMat);
            Object.Destroy(_reticleMaterial);
            Object.Destroy(_reticleBlockedMaterial);
            Object.Destroy(_reticleOutlineMaterial);
            Object.Destroy(_reticleHitMaterial);
            Object.Destroy(_reticleMesh);
            Object.Destroy(_reticleOutlineMesh);
            Object.Destroy(_hitMarkerMesh);
            Object.Destroy(_flashMesh);
            Object.Destroy(_crossQuadMesh);
            Object.Destroy(_flatQuadMesh);
            Object.Destroy(_ringMesh);
        }
    }
}
