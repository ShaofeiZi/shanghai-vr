using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    /// <summary>
    /// Runtime physics-backed 2D A* navigation grid + physical cover detector + local crowd separation.
    /// Rebuilt once per route beat from live scene colliders so infantry navigate cleanly around
    /// cars, sandbags, crates, pillars, and walls without requiring baked NavMesh assets.
    /// </summary>
    public sealed class ShanghaiNavGrid
    {
        private const float CellSize = 0.5f;
        private const float MinX = -5.5f;
        private const float MaxX = 5.5f;
        private const float BackSpan = 36.5f;
        private const float FrontMargin = 0.5f;
        private const float RepathInterval = 0.45f;
        private const float GoalMoveThresholdSq = 0.64f;
        private const float SeparationRadius = 1.05f;
        private const float AgentRadius = 0.20f;
        private const float ProbeHeight = 0.92f;

        private readonly int _cols;
        private readonly int _rows;
        private readonly int _cellCount;
        private float _originZ;
        private float _routeZ;
        private bool _built;

        private readonly bool[] _rawBlocked;
        private readonly bool[] _walkable;
        private readonly float[] _gScore;
        private readonly float[] _fScore;
        private readonly int[] _cameFrom;
        private readonly int[] _closedStamp;
        private readonly int[] _openStamp;
        private readonly int[] _heap;
        private readonly int[] _heapIndex;
        private int _heapSize;
        private int _stamp;

        private readonly Collider[] _overlapBuf = new Collider[16];
        private readonly Collider[] _initialOverlapBuf = new Collider[16];
        private readonly Collider[] _stepOverlapBuf = new Collider[16];
        private readonly RaycastHit[] _sweepBuf = new RaycastHit[16];
        private readonly RaycastHit[] _rayBuf = new RaycastHit[16];
        private readonly List<Vector3> _coverSpots = new List<Vector3>(12);
        private readonly List<int> _rawPath = new List<int>(128);
        private readonly Dictionary<string, AgentPath> _agents = new Dictionary<string, AgentPath>(32);

        private sealed class AgentPath
        {
            public readonly List<Vector3> Waypoints = new List<Vector3>(16);
            public int Index;
            public Vector3 Goal;
            public float NextRepathAt;
        }

        public int CoverCount => _coverSpots.Count;
        public bool IsBuilt => _built;

        public ShanghaiNavGrid()
        {
            _cols = Mathf.CeilToInt((MaxX - MinX) / CellSize);
            _rows = Mathf.CeilToInt((BackSpan + FrontMargin) / CellSize);
            _cellCount = _cols * _rows;
            _rawBlocked = new bool[_cellCount];
            _walkable = new bool[_cellCount];
            _gScore = new float[_cellCount];
            _fScore = new float[_cellCount];
            _cameFrom = new int[_cellCount];
            _closedStamp = new int[_cellCount];
            _openStamp = new int[_cellCount];
            _heap = new int[_cellCount];
            _heapIndex = new int[_cellCount];
        }

        public void Rebuild(float routeZ)
        {
            _routeZ = routeZ;
            _originZ = routeZ - BackSpan;
            _agents.Clear();
            _coverSpots.Clear();
            Array.Clear(_rawBlocked, 0, _cellCount);
            Array.Clear(_walkable, 0, _cellCount);

            int layerMask = ~(1 << 2); // Ignore Raycast (weapons, VFX, purely visual props)
            Vector3 halfExtents = new Vector3(CellSize * 0.44f, 0.72f, CellSize * 0.44f);

            for (int r = 0; r < _rows; r++)
            {
                float wz = _originZ + (r + 0.5f) * CellSize;
                for (int c = 0; c < _cols; c++)
                {
                    float wx = MinX + (c + 0.5f) * CellSize;
                    int idx = r * _cols + c;
                    bool blocked = false;
                    int hits = Physics.OverlapBoxNonAlloc(new Vector3(wx, ProbeHeight, wz), halfExtents, _overlapBuf,
                        Quaternion.identity, layerMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < hits; i++)
                    {
                        if (!IsObstacleCollider(_overlapBuf[i])) continue;
                        blocked = true;
                        break;
                    }
                    _rawBlocked[idx] = blocked;
                }
            }

            // Inflate obstacles by 4-neighbor clearance (1 cell = 0.5m) so soldiers don't clip shoulders.
            for (int r = 0; r < _rows; r++)
            {
                for (int c = 0; c < _cols; c++)
                {
                    int idx = r * _cols + c;
                    if (_rawBlocked[idx]) { _walkable[idx] = false; continue; }
                    bool nearWall = (c > 0 && _rawBlocked[idx - 1]) ||
                                    (c + 1 < _cols && _rawBlocked[idx + 1]) ||
                                    (r > 0 && _rawBlocked[idx - _cols]) ||
                                    (r + 1 < _rows && _rawBlocked[idx + _cols]);
                    // Keep narrow doorways passable if only one side is adjacent to an obstacle.
                    if (!nearWall) { _walkable[idx] = true; continue; }
                    int blockedSides = 0;
                    if (c > 0 && _rawBlocked[idx - 1]) blockedSides++;
                    if (c + 1 < _cols && _rawBlocked[idx + 1]) blockedSides++;
                    if (r > 0 && _rawBlocked[idx - _cols]) blockedSides++;
                    if (r + 1 < _rows && _rawBlocked[idx + _cols]) blockedSides++;
                    _walkable[idx] = blockedSides <= 1;
                }
            }

            DetectPhysicalCoverSpots();
            _built = true;
        }

        private void DetectPhysicalCoverSpots()
        {
            // A physical cover spot is a walkable cell in engagement range (routeZ - 29 to routeZ - 7)
            // that has a real obstacle directly between it and the player (+Z direction) and open space to peek left/right.
            int minRow = Mathf.Clamp(WorldToRow(_routeZ - 29f), 2, _rows - 4);
            int maxRow = Mathf.Clamp(WorldToRow(_routeZ - 7f), minRow, _rows - 4);
            for (int r = minRow; r <= maxRow; r++)
            {
                for (int c = 2; c < _cols - 2; c++)
                {
                    int idx = r * _cols + c;
                    if (!_walkable[idx]) continue;
                    bool coverAhead = _rawBlocked[(r + 1) * _cols + c] || _rawBlocked[(r + 2) * _cols + c];
                    if (!coverAhead) continue;
                    bool canPeek = (_walkable[idx - 2] && !_rawBlocked[(r + 1) * _cols + (c - 2)]) ||
                                   (_walkable[idx + 2] && !_rawBlocked[(r + 1) * _cols + (c + 2)]);
                    if (!canPeek) continue;

                    Vector3 candidate = CellCenter(c, r);
                    if (Mathf.Abs(candidate.x) > 4.4f) continue;
                    bool tooClose = false;
                    for (int i = 0; i < _coverSpots.Count; i++)
                    {
                        if ((_coverSpots[i] - candidate).sqrMagnitude < 2.4f * 2.4f) { tooClose = true; break; }
                    }
                    if (!tooClose)
                    {
                        _coverSpots.Add(candidate);
                        if (_coverSpots.Count >= 10) return;
                    }
                }
            }
        }

        public Vector3 ResolveCover(int preferredIndex, Vector3 fallback)
        {
            if (!_built) return fallback;
            if (_coverSpots.Count > 0)
            {
                // Pick a real physical cover spot closest to the fallback lane or indexed deterministically.
                int best = Mathf.Abs(preferredIndex) % _coverSpots.Count;
                float bestDist = float.MaxValue;
                for (int i = 0; i < _coverSpots.Count; i++)
                {
                    float d = (_coverSpots[i] - fallback).sqrMagnitude;
                    if (d < bestDist && (i % 3 == Mathf.Abs(preferredIndex) % 3 || _coverSpots.Count < 3))
                    {
                        bestDist = d;
                        best = i;
                    }
                }
                if (bestDist < 12f * 12f) return _coverSpots[best];
                return _coverSpots[Mathf.Abs(preferredIndex) % _coverSpots.Count];
            }
            return SnapToWalkable(fallback);
        }

        public Vector3 StepAgent(EnemyState enemy, Vector3 destination, float maxStep, List<EnemyState> allEnemies, float now)
        {
            if (!_built || enemy == null || maxStep <= 0.0001f)
                return Vector3.MoveTowards(enemy != null ? enemy.Pos : destination, destination, maxStep);

            Vector3 pos = enemy.Pos;
            Vector3 flatGoal = new Vector3(Mathf.Clamp(destination.x, MinX + 0.5f, MaxX - 0.5f), pos.y,
                Mathf.Clamp(destination.z, _originZ + 0.5f, _routeZ - 1.0f));

            if (!_agents.TryGetValue(enemy.Id, out var agent))
            {
                agent = new AgentPath();
                _agents[enemy.Id] = agent;
            }

            bool needRepath = agent.Waypoints.Count == 0 ||
                              agent.Index >= agent.Waypoints.Count ||
                              (agent.Goal - flatGoal).sqrMagnitude > GoalMoveThresholdSq ||
                              now >= agent.NextRepathAt;
            if (needRepath)
            {
                agent.Goal = flatGoal;
                agent.NextRepathAt = now + RepathInterval + ((enemy.CoverIndex + enemy.Squad) % 3) * 0.08f;
                ComputePath(pos, flatGoal, agent.Waypoints);
                agent.Index = 0;
            }

            Vector3 target = flatGoal;
            while (agent.Index < agent.Waypoints.Count)
            {
                Vector3 wp = agent.Waypoints[agent.Index];
                wp.y = pos.y;
                float sqrDist = (wp - pos).sqrMagnitude;
                if (sqrDist < 0.05f * 0.05f)
                {
                    agent.Index++;
                    continue;
                }
                if (sqrDist < 0.14f * 0.14f)
                {
                    bool canAdvanceEarly = agent.Index + 1 >= agent.Waypoints.Count ||
                                           IsSegmentPhysicallyClear(pos, agent.Waypoints[agent.Index + 1]);
                    if (canAdvanceEarly)
                    {
                        agent.Index++;
                        continue;
                    }
                }
                target = wp;
                break;
            }

            Vector3 toTarget = target - pos;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (dist <= 0.001f) return pos;
            Vector3 desiredDir = toTarget / dist;

            // Local crowd separation so soldiers fan out naturally instead of stacking.
            Vector3 sep = Vector3.zero;
            if (allEnemies != null)
            {
                float rSq = SeparationRadius * SeparationRadius;
                for (int i = 0; i < allEnemies.Count; i++)
                {
                    var other = allEnemies[i];
                    if (other == enemy || !other.IsPresent || other.Wave != enemy.Wave || other.IsVehicle) continue;
                    Vector3 diff = pos - other.Pos;
                    diff.y = 0f;
                    float dSq = diff.sqrMagnitude;
                    if (dSq > 0.0001f && dSq < rSq)
                    {
                        float d = Mathf.Sqrt(dSq);
                        sep += (diff / d) * ((SeparationRadius - d) / SeparationRadius);
                    }
                }
            }

            Vector3 moveDir = desiredDir;
            if (sep.sqrMagnitude > 0.001f)
            {
                Vector3 blended = desiredDir + sep * 0.55f;
                if (blended.sqrMagnitude > 0.001f) moveDir = blended.normalized;
            }

            float step = Mathf.Min(maxStep, dist);
            Vector3 next = pos + moveDir * step;
            next.y = pos.y;
            if (IsStepValid(pos, next)) return next;

            Vector3 direct = pos + desiredDir * step;
            direct.y = pos.y;
            if (IsStepValid(pos, direct)) return direct;

            // Try axis-aligned slides clamped to maxStep so wall-hugging agents slide cleanly instead of stalling or teleporting.
            bool xFirst = Mathf.Abs(desiredDir.x) >= Mathf.Abs(desiredDir.z);
            for (int axis = 0; axis < 2; axis++)
            {
                bool tryX = (axis == 0) ? xFirst : !xFirst;
                Vector3 slide = pos;
                if (tryX)
                {
                    if (Mathf.Abs(desiredDir.x) <= 0.05f) continue;
                    slide.x += Mathf.Sign(desiredDir.x) * Mathf.Min(step, Mathf.Abs(toTarget.x));
                }
                else
                {
                    if (Mathf.Abs(desiredDir.z) <= 0.05f) continue;
                    slide.z += Mathf.Sign(desiredDir.z) * Mathf.Min(step, Mathf.Abs(toTarget.z));
                }
                if ((slide - pos).sqrMagnitude > 0.0001f && IsStepValid(pos, slide)) return slide;
            }

            Vector3 halfDirect = pos + desiredDir * (step * 0.5f);
            halfDirect.y = pos.y;
            if (IsStepValid(pos, halfDirect)) return halfDirect;

            if ((!IsWorldWalkable(pos) || !IsPointPhysicallyClear(pos)) &&
                TryComputeSameSideEscapeStep(pos, maxStep, out Vector3 escaped))
            {
                agent.NextRepathAt = now;
                return escaped;
            }
            agent.NextRepathAt = now;
            return pos;
        }

        public Vector3 SnapToWalkable(Vector3 worldPos)
        {
            if (!_built) return worldPos;
            int sc = WorldToCol(worldPos.x);
            int sr = WorldToRow(worldPos.z);
            int startIdx = sr * _cols + sc;
            if (_walkable[startIdx]) return new Vector3(worldPos.x, worldPos.y, worldPos.z);

            for (int radius = 1; radius <= 6; radius++)
            {
                int bestIdx = -1;
                float bestDist = float.MaxValue;
                for (int dr = -radius; dr <= radius; dr++)
                {
                    int r = sr + dr;
                    if (r < 0 || r >= _rows) continue;
                    for (int dc = -radius; dc <= radius; dc++)
                    {
                        if (Mathf.Abs(dr) != radius && Mathf.Abs(dc) != radius) continue;
                        int c = sc + dc;
                        if (c < 0 || c >= _cols) continue;
                        int idx = r * _cols + c;
                        if (!_walkable[idx]) continue;
                        Vector3 center = CellCenter(c, r);
                        float d = (center.x - worldPos.x) * (center.x - worldPos.x) +
                                  (center.z - worldPos.z) * (center.z - worldPos.z);
                        if (d < bestDist) { bestDist = d; bestIdx = idx; }
                    }
                }
                if (bestIdx >= 0)
                {
                    Vector3 p = CellCenter(bestIdx % _cols, bestIdx / _cols);
                    return new Vector3(p.x, worldPos.y, p.z);
                }
            }
            return worldPos;
        }

        private void ComputePath(Vector3 startWorld, Vector3 goalWorld, List<Vector3> outPath)
        {
            outPath.Clear();
            Vector3 sPos = SnapToWalkable(startWorld);
            Vector3 gPos = SnapToWalkable(goalWorld);
            int sc = WorldToCol(sPos.x), sr = WorldToRow(sPos.z);
            int gc = WorldToCol(gPos.x), gr = WorldToRow(gPos.z);
            int startIdx = sr * _cols + sc;
            int goalIdx = gr * _cols + gc;

            if ((startIdx == goalIdx || HasGridLineOfSight(sc, sr, gc, gr)) && IsSegmentPhysicallyClear(startWorld, gPos))
            {
                outPath.Add(gPos);
                return;
            }

            _stamp++;
            if (_stamp == int.MaxValue)
            {
                Array.Clear(_closedStamp, 0, _cellCount);
                Array.Clear(_openStamp, 0, _cellCount);
                _stamp = 1;
            }
            _heapSize = 0;

            _gScore[startIdx] = 0f;
            _fScore[startIdx] = Heuristic(sc, sr, gc, gr);
            _cameFrom[startIdx] = -1;
            _openStamp[startIdx] = _stamp;
            HeapPush(startIdx);

            int bestReached = startIdx;
            float bestH = _fScore[startIdx];
            bool found = false;

            while (_heapSize > 0)
            {
                int current = HeapPop();
                if (current == goalIdx) { found = true; break; }
                _closedStamp[current] = _stamp;

                int cc = current % _cols;
                int cr = current / _cols;
                float ch = Heuristic(cc, cr, gc, gr);
                if (ch < bestH) { bestH = ch; bestReached = current; }

                for (int dr = -1; dr <= 1; dr++)
                {
                    int nr = cr + dr;
                    if (nr < 0 || nr >= _rows) continue;
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        if (dr == 0 && dc == 0) continue;
                        int nc = cc + dc;
                        if (nc < 0 || nc >= _cols) continue;
                        int next = nr * _cols + nc;
                        if (!_walkable[next] || _closedStamp[next] == _stamp) continue;
                        // Prevent diagonal corner cutting through obstacle corners.
                        if (dr != 0 && dc != 0 && (!_walkable[cr * _cols + nc] || !_walkable[nr * _cols + cc]))
                            continue;

                        float stepCost = (dr != 0 && dc != 0) ? 1.4142135f : 1f;
                        float tentativeG = _gScore[current] + stepCost;
                        if (_openStamp[next] != _stamp || tentativeG < _gScore[next])
                        {
                            _cameFrom[next] = current;
                            _gScore[next] = tentativeG;
                            _fScore[next] = tentativeG + Heuristic(nc, nr, gc, gr);
                            if (_openStamp[next] != _stamp)
                            {
                                _openStamp[next] = _stamp;
                                HeapPush(next);
                            }
                            else HeapDecreaseKey(next);
                        }
                    }
                }
            }

            int endNode = found ? goalIdx : bestReached;
            _rawPath.Clear();
            int cursor = endNode;
            int guard = _cellCount;
            while (cursor >= 0 && cursor != startIdx && guard-- > 0)
            {
                _rawPath.Add(cursor);
                cursor = _cameFrom[cursor];
            }
            _rawPath.Reverse();

            if (_rawPath.Count == 0)
            {
                outPath.Add(found && IsSegmentPhysicallyClear(startWorld, gPos) ? gPos : sPos);
                return;
            }

            // String-pull smoothing: skip intermediate grid steps whenever direct line-of-sight is walkable and clear.
            int anchorC = sc, anchorR = sr;
            int lastVisible = 0;
            for (int i = 0; i < _rawPath.Count; i++)
            {
                int nc = _rawPath[i] % _cols;
                int nr = _rawPath[i] / _cols;
                if (HasGridLineOfSight(anchorC, anchorR, nc, nr))
                {
                    lastVisible = i;
                }
                else
                {
                    int commit = _rawPath[lastVisible];
                    anchorC = commit % _cols;
                    anchorR = commit / _cols;
                    outPath.Add(CellCenter(anchorC, anchorR));
                    lastVisible = i;
                }
            }
            Vector3 finalWp = found ? gPos : CellCenter(endNode % _cols, endNode / _cols);
            if (found && !IsSegmentPhysicallyClear(CellCenter(anchorC, anchorR), finalWp))
                outPath.Add(CellCenter(endNode % _cols, endNode / _cols));
            outPath.Add(finalWp);
            if (outPath.Count > 0 && !IsSegmentPhysicallyClear(startWorld, outPath[0]))
            {
                Vector3 startCenter = CellCenter(sc, sr);
                startCenter.y = startWorld.y;
                if ((startCenter - startWorld).sqrMagnitude > 0.0025f)
                    outPath.Insert(0, startCenter);
            }
        }

        private bool HasGridLineOfSight(int x0, int y0, int x1, int y1)
        {
            int dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;
            int x = x0, y = y0;
            while (true)
            {
                if (!_walkable[y * _cols + x]) return false;
                if (x == x1 && y == y1) break;
                int prevX = x, prevY = y;
                int e2 = err * 2;
                bool stepX = e2 > -dy;
                bool stepY = e2 < dx;
                if (stepX) { err -= dy; x += sx; }
                if (stepY) { err += dx; y += sy; }
                if (stepX && stepY)
                {
                    if (!_walkable[prevY * _cols + x] || !_walkable[y * _cols + prevX])
                        return false;
                }
            }
            return IsSegmentPhysicallyClear(CellCenter(x0, y0), CellCenter(x1, y1));
        }

        private bool IsStepValid(Vector3 from, Vector3 to) => IsWorldWalkable(to) && IsSegmentPhysicallyClear(from, to);

        private bool IsSegmentPhysicallyClear(Vector3 from, Vector3 to)
        {
            Vector3 p0 = new Vector3(from.x, ProbeHeight, from.z);
            Vector3 p1 = new Vector3(to.x, ProbeHeight, to.z);
            Vector3 delta = p1 - p0;
            float dist = delta.magnitude;
            if (dist <= 0.0005f) return true;
            int hits = Physics.SphereCastNonAlloc(p0, AgentRadius, delta / dist, _sweepBuf, dist,
                ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                if (IsObstacleCollider(_sweepBuf[i].collider)) return false;
            }
            return true;
        }

        private bool IsPointPhysicallyClear(Vector3 p)
        {
            Vector3 probe = new Vector3(p.x, ProbeHeight, p.z);
            int hits = Physics.OverlapSphereNonAlloc(probe, AgentRadius, _overlapBuf,
                ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                if (IsObstacleCollider(_overlapBuf[i])) return false;
            }
            return true;
        }

        private bool IsRayPhysicallyClear(Vector3 from, Vector3 to)
        {
            Vector3 p0 = new Vector3(from.x, ProbeHeight, from.z);
            Vector3 p1 = new Vector3(to.x, ProbeHeight, to.z);
            Vector3 delta = p1 - p0;
            float dist = delta.magnitude;
            if (dist <= 0.0005f) return true;
            int hits = Physics.RaycastNonAlloc(p0, delta / dist, _rayBuf, dist,
                ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                if (IsObstacleCollider(_rayBuf[i].collider)) return false;
            }
            return true;
        }

        private int CollectInitialObstacleOverlaps(Vector3 p)
        {
            Vector3 probe = new Vector3(p.x, ProbeHeight, p.z);
            int hits = Physics.OverlapSphereNonAlloc(probe, AgentRadius, _overlapBuf,
                ~(1 << 2), QueryTriggerInteraction.Ignore);
            int count = 0;
            for (int i = 0; i < hits && count < _initialOverlapBuf.Length; i++)
            {
                Collider col = _overlapBuf[i];
                if (!IsObstacleCollider(col)) continue;
                bool dup = false;
                for (int j = 0; j < count; j++)
                {
                    if (_initialOverlapBuf[j] == col) { dup = true; break; }
                }
                if (!dup) _initialOverlapBuf[count++] = col;
            }
            return count;
        }

        private bool IsInInitialOverlaps(Collider col, int initialCount)
        {
            for (int i = 0; i < initialCount; i++)
            {
                if (_initialOverlapBuf[i] == col) return true;
            }
            return false;
        }

        private static float ClearanceFromCollider(Collider col, Vector3 p)
        {
            Vector3 probe = new Vector3(p.x, ProbeHeight, p.z);
            Vector3 closest = (col is MeshCollider mc && !mc.convex)
                ? col.bounds.ClosestPoint(probe)
                : col.ClosestPoint(probe);
            return Vector3.Distance(probe, closest);
        }

        // Strict 0.20m swept-sphere escape validator:
        // - Center ray must be obstacle-free.
        // - Every obstacle overlapping `to` within AgentRadius must already overlap `from`
        //   AND have strictly increasing outward clearance from that specific collider.
        // - Every obstacle hit by Physics.SphereCastNonAlloc(from, AgentRadius, dir, dist) must be
        //   a zero-distance hit (<= 0.0001f) on a collider already overlapping `from` AND with strictly
        //   increasing outward clearance from that specific collider; any positive-distance hit or
        //   hit on any other/new obstacle is rejected.
        private bool IsEscapeStepPhysicallySafe(Vector3 from, Vector3 to, int initialCount)
        {
            Vector3 p0 = new Vector3(from.x, ProbeHeight, from.z);
            Vector3 p1 = new Vector3(to.x, ProbeHeight, to.z);
            Vector3 delta = p1 - p0;
            float dist = delta.magnitude;
            if (dist <= 0.0005f) return false;
            if (!IsRayPhysicallyClear(from, to)) return false;

            int endHits = Physics.OverlapSphereNonAlloc(p1, AgentRadius, _stepOverlapBuf,
                ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < endHits; i++)
            {
                Collider col = _stepOverlapBuf[i];
                if (!IsObstacleCollider(col)) continue;
                if (!IsInInitialOverlaps(col, initialCount)) return false;
                if (ClearanceFromCollider(col, to) <= ClearanceFromCollider(col, from) + 0.0005f)
                    return false;
            }

            int sweepHits = Physics.SphereCastNonAlloc(p0, AgentRadius, delta / dist, _sweepBuf, dist,
                ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < sweepHits; i++)
            {
                RaycastHit hit = _sweepBuf[i];
                if (!IsObstacleCollider(hit.collider)) continue;
                if (hit.distance > 0.0001f) return false;
                if (!IsInInitialOverlaps(hit.collider, initialCount)) return false;
                if (ClearanceFromCollider(hit.collider, to) <= ClearanceFromCollider(hit.collider, from) + 0.0005f)
                    return false;
            }
            return true;
        }

        private bool TryComputeSameSideEscapeStep(Vector3 pos, float maxStep, out Vector3 escaped)
        {
            escaped = pos;
            int sc = WorldToCol(pos.x);
            int sr = WorldToRow(pos.z);
            int initialCount = CollectInitialObstacleOverlaps(pos);

            for (int radius = 0; radius <= 3; radius++)
            {
                bool found = false;
                float bestDistSq = float.MaxValue;
                Vector3 bestStep = pos;

                for (int dr = -radius; dr <= radius; dr++)
                {
                    int r = sr + dr;
                    if (r < 0 || r >= _rows) continue;
                    for (int dc = -radius; dc <= radius; dc++)
                    {
                        if (radius > 0 && Mathf.Abs(dr) != radius && Mathf.Abs(dc) != radius) continue;
                        int c = sc + dc;
                        if (c < 0 || c >= _cols) continue;
                        int idx = r * _cols + c;
                        if (!_walkable[idx]) continue;

                        Vector3 cand = CellCenter(c, r);
                        cand.y = pos.y;
                        float dSq = (cand.x - pos.x) * (cand.x - pos.x) + (cand.z - pos.z) * (cand.z - pos.z);
                        if (dSq <= 0.0001f || dSq >= bestDistSq) continue;
                        if (!IsPointPhysicallyClear(cand)) continue;
                        if (!IsEscapeStepPhysicallySafe(pos, cand, initialCount)) continue;

                        Vector3 stepPos = Vector3.MoveTowards(pos, cand, maxStep);
                        stepPos.y = pos.y;
                        if (!IsEscapeStepPhysicallySafe(pos, stepPos, initialCount)) continue;

                        bestDistSq = dSq;
                        bestStep = stepPos;
                        found = true;
                    }
                }

                if (found)
                {
                    escaped = bestStep;
                    return true;
                }
            }
            return false;
        }

        private static bool IsObstacleCollider(Collider col)
        {
            if (col == null || !col.enabled) return false;
            if (col.GetComponent<EnemyHitProxy>() != null) return false;
            if (col.GetComponentInParent<EnemyController>() != null) return false;
            if (col.GetComponentInParent<VRPlayerController>() != null) return false;
            var b = col.bounds;
            return b.max.y > 0.25f && b.min.y < 1.85f;
        }

        private bool IsWorldWalkable(Vector3 p)
        {
            int c = WorldToCol(p.x), r = WorldToRow(p.z);
            return _walkable[r * _cols + c];
        }

        private int WorldToCol(float x) => Mathf.Clamp(Mathf.FloorToInt((x - MinX) / CellSize), 0, _cols - 1);
        private int WorldToRow(float z) => Mathf.Clamp(Mathf.FloorToInt((z - _originZ) / CellSize), 0, _rows - 1);
        private Vector3 CellCenter(int c, int r) => new Vector3(MinX + (c + 0.5f) * CellSize, 0f, _originZ + (r + 0.5f) * CellSize);

        private static float Heuristic(int c0, int r0, int c1, int r1)
        {
            int dx = Mathf.Abs(c1 - c0), dy = Mathf.Abs(r1 - r0);
            return (dx + dy) + (1.4142135f - 2f) * Mathf.Min(dx, dy);
        }

        private void HeapPush(int node)
        {
            int i = _heapSize++;
            _heap[i] = node;
            _heapIndex[node] = i;
            SiftUp(i);
        }

        private int HeapPop()
        {
            int root = _heap[0];
            _heapSize--;
            if (_heapSize > 0)
            {
                int last = _heap[_heapSize];
                _heap[0] = last;
                _heapIndex[last] = 0;
                SiftDown(0);
            }
            return root;
        }

        private void HeapDecreaseKey(int node) => SiftUp(_heapIndex[node]);

        private void SiftUp(int i)
        {
            int node = _heap[i];
            float f = _fScore[node];
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                int pNode = _heap[parent];
                if (_fScore[pNode] <= f) break;
                _heap[i] = pNode;
                _heapIndex[pNode] = i;
                i = parent;
            }
            _heap[i] = node;
            _heapIndex[node] = i;
        }

        private void SiftDown(int i)
        {
            int node = _heap[i];
            float f = _fScore[node];
            while (true)
            {
                int left = (i << 1) + 1;
                if (left >= _heapSize) break;
                int smallest = left;
                int right = left + 1;
                if (right < _heapSize && _fScore[_heap[right]] < _fScore[_heap[left]]) smallest = right;
                int sNode = _heap[smallest];
                if (_fScore[sNode] >= f) break;
                _heap[i] = sNode;
                _heapIndex[sNode] = i;
                i = smallest;
            }
            _heap[i] = node;
            _heapIndex[node] = i;
        }
    }
}
