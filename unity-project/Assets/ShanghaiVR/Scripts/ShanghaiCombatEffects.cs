using UnityEngine;

namespace ShanghaiVR
{
    // All native renderers/materials are allocated once and owned by this bounded pool.
    public sealed class ShanghaiCombatEffects : System.IDisposable
    {
        public const int ProjectileCapacity = 16;
        private const int TraceCapacity = 24;
        private const int ImpactCapacity = 24;
        private const int FlashCapacity = 12;
        private sealed class TimedVisual
        {
            public Transform Transform;
            public LineRenderer Line;
            public float Left;
            public float Duration;
            public Vector3 Scale;
        }

        private readonly GameObject _root = new GameObject("Shanghai bounded combat effects");
        private readonly TimedVisual[] _traces = new TimedVisual[TraceCapacity];
        private readonly TimedVisual[] _impacts = new TimedVisual[ImpactCapacity];
        private readonly TimedVisual[] _flashes = new TimedVisual[FlashCapacity];
        private readonly Transform[] _projectiles = new Transform[ProjectileCapacity];
        private readonly Transform[] _stars = new Transform[ProjectileCapacity];
        private readonly LineRenderer[] _warnings = new LineRenderer[ProjectileCapacity];
        private readonly LineRenderer[] _landingRings = new LineRenderer[ProjectileCapacity];
        private readonly Material _amber;
        private readonly Material _red;
        private readonly Material _white;
        private readonly Material _mark;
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
        private readonly LineRenderer _aimArc;
        private readonly LineRenderer _leftAimArc;
        private readonly LineRenderer _leftLanding;
        private float _hitLeft;
        private Vector3 _hitPoint;
        private Vector3 _hitNormal;
        private int _traceCursor;
        private int _impactCursor;
        private int _flashCursor;

        public ShanghaiCombatEffects()
        {
            _amber = CombatGeometry.MakeMaterial("effect amber", new Color(1f, 0.67f, 0.14f), true);
            _red = CombatGeometry.MakeMaterial("effect hostile", new Color(1f, 0.18f, 0.05f), true);
            _white = CombatGeometry.MakeMaterial("effect flash", new Color(1f, 0.91f, 0.62f), true);
            _mark = CombatGeometry.MakeMaterial("effect bullet mark", new Color(0.075f, 0.065f, 0.05f), false);
            _reticleMaterial = CombatGeometry.MakeOverlayMaterial("effect reticle white", new Color(1f, 1f, 1f));
            _reticleBlockedMaterial = CombatGeometry.MakeOverlayMaterial("effect hostile", new Color(1f, .18f, .05f));
            _reticleOutlineMaterial = CombatGeometry.MakeOverlayMaterial("effect reticle dark outline", new Color(.012f, .016f, .02f));
            _reticleHitMaterial = CombatGeometry.MakeOverlayMaterial("effect confirmed hit", new Color(1f, .76f, .20f));
            // Overlay has no depth writes, so order the larger outline behind the white cross and hit ticks.
            _reticleOutlineMaterial.renderQueue = 4000;
            _reticleMaterial.renderQueue = _reticleBlockedMaterial.renderQueue = 4001;
            _reticleHitMaterial.renderQueue = 4002;
            for (int i = 0; i < TraceCapacity; i++)
            {
                var line = MakeLine("Shot tracer", _amber, 0.014f);
                _traces[i] = new TimedVisual { Transform = line.transform, Line = line };
            }
            for (int i = 0; i < ImpactCapacity; i++)
                _impacts[i] = MakeSolid("Impact spark and mark", PrimitiveType.Sphere, _white);
            for (int i = 0; i < FlashCapacity; i++)
                _flashes[i] = MakeSolid("Muzzle flash", PrimitiveType.Sphere, _white);
            for (int i = 0; i < ProjectileCapacity; i++)
            {
                _projectiles[i] = MakeSolid("Interceptable projectile", PrimitiveType.Sphere, _red).Transform;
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
            _reticle.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _reticle.receiveShadows = false; reticle.SetActive(false);
            var outline = new GameObject("Reticle contrast outline");
            outline.layer = 2; outline.transform.SetParent(_root.transform, false);
            _reticleOutlineMesh = CreateReticle(true, false); outline.AddComponent<MeshFilter>().sharedMesh = _reticleOutlineMesh;
            _reticleOutline = outline.AddComponent<MeshRenderer>(); _reticleOutline.sharedMaterial = _reticleOutlineMaterial;
            _reticleOutline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _reticleOutline.receiveShadows = false; outline.SetActive(false);
            var hit = new GameObject("Confirmed hit marker");
            hit.layer = 2; hit.transform.SetParent(_root.transform, false);
            _hitMarkerMesh = CreateReticle(false, true); hit.AddComponent<MeshFilter>().sharedMesh = _hitMarkerMesh;
            _hitMarker = hit.AddComponent<MeshRenderer>(); _hitMarker.sharedMaterial = _reticleHitMaterial;
            _hitMarker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _hitMarker.receiveShadows = false; hit.SetActive(false);
            _aimArc = MakeLine("Grenade aim trajectory", _amber, 0.009f);
            _leftAimArc = MakeLine("Left grenade trajectory", _amber, 0.012f);
            _leftLanding = MakeLine("Left grenade landing marker", _amber, 0.015f);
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

        private TimedVisual MakeSolid(string name, PrimitiveType type, Material material)
        {
            var t = CombatGeometry.Primitive(_root.transform, name + " effect", type, Vector3.zero, Vector3.one, material);
            t.gameObject.SetActive(false);
            return new TimedVisual { Transform = t };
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
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            go.SetActive(false);
            return line;
        }

        public void Tick(float dt)
        {
            TickPool(_traces, dt, false);
            TickPool(_flashes, dt, true);
            TickPool(_impacts, dt, true);
            _hitLeft = Mathf.Max(0f, _hitLeft - dt);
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

        public void Flash(Vector3 point, Vector3 direction, bool heavy = false)
        {
            var item = _flashes[_flashCursor++ % FlashCapacity];
            item.Transform.SetPositionAndRotation(point + direction * 0.025f, Quaternion.LookRotation(direction));
            Show(item, new Vector3(0.045f, 0.045f, heavy ? 0.20f : 0.10f), 0.055f);
        }

        public void Impact(Vector3 point, Vector3 normal, bool explosion = false)
        {
            if (normal.sqrMagnitude < 0.001f) normal = Vector3.up;
            var item = _impacts[_impactCursor++ % ImpactCapacity];
            item.Transform.GetComponent<Renderer>().sharedMaterial = _white;
            item.Transform.SetPositionAndRotation(point + normal * 0.012f, Quaternion.LookRotation(normal));
            Show(item, explosion ? Vector3.one * 0.65f : new Vector3(0.08f, 0.08f, 0.045f), explosion ? 0.22f : 0.09f);
            if (explosion) return;
            var mark = _impacts[_impactCursor++ % ImpactCapacity];
            mark.Transform.GetComponent<Renderer>().sharedMaterial = _mark;
            mark.Transform.SetPositionAndRotation(point + normal * 0.003f, Quaternion.LookRotation(normal));
            Show(mark, new Vector3(0.027f, 0.027f, 0.003f), 2.2f);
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
            // Lift off the surface along its normal, but keep the face camera-aligned at grazing angles.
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
            var t = _projectiles[index];
            t.gameObject.SetActive(!shuriken);
            var star = _stars[index];
            star.gameObject.SetActive(shuriken);
            if (shuriken)
            {
                star.position = point;
                if (velocity.sqrMagnitude > 0.001f)
                    star.rotation = Quaternion.LookRotation(velocity) * Quaternion.Euler(0f, 0f, Time.time * 720f);
                return;
            }
            t.position = point;
            if (velocity.sqrMagnitude > 0.001f) t.rotation = Quaternion.LookRotation(velocity);
            t.localScale = rocket ? new Vector3(0.095f, 0.095f, 0.36f) : Vector3.one * 0.13f;
            t.GetComponent<Renderer>().sharedMaterial = hostile ? _red : _amber;
        }

        public void Warning(int index, Vector3[] path, int count, Vector3 landing, Vector3 normal, float radius)
        {
            var line = _warnings[index];
            line.gameObject.SetActive(true);
            line.positionCount = count;
            for (int i = 0; i < count; i++) line.SetPosition(i, path[i]);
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
            _stars[index].gameObject.SetActive(false);
            _warnings[index].gameObject.SetActive(false);
            _landingRings[index].gameObject.SetActive(false);
        }

        public void Clear(bool projectiles)
        {
            if (!_root) return; // Scene teardown may destroy the pool before the player's OnDisable.
            ClearPool(_traces);
            ClearPool(_flashes);
            ClearPool(_impacts);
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
            Object.Destroy(_mark);
            Object.Destroy(_reticleMaterial);
            Object.Destroy(_reticleBlockedMaterial);
            Object.Destroy(_reticleOutlineMaterial);
            Object.Destroy(_reticleHitMaterial);
            Object.Destroy(_reticleMesh);
            Object.Destroy(_reticleOutlineMesh);
            Object.Destroy(_hitMarkerMesh);
        }
    }
}
