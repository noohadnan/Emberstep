using System.Diagnostics;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Shared flow field over the castle town grid so many demons can follow one moving goal cheaply.
    /// Reads the rotated BoxColliders under Arena_CircularCourtyard/Environment/Colliders, allows for
    /// a 0.45 m walker radius, never cuts diagonally between blocked cells, and spreads recalculation
    /// across frames with zero runtime heap allocation.
    /// </summary>
    public class TownPaths : MonoBehaviour
    {
        public static TownPaths Instance { get; private set; }

        /// <summary>True once the first flow field has finished building and answers can be served.</summary>
        public bool Ready { get; private set; }

        const float GridHalfExtent = 96f;
        const float CellSize = 0.75f;
        const float InvCellSize = 1f / CellSize;
        const int GridSize = 256; // 256 * 0.75 m = 192 m (-96 m to +96 m)
        const int CellCount = GridSize * GridSize;
        const float WalkerRadius = 0.45f;
        const float MinObstacleTopY = 0.05f;
        const float MaxObstacleBottomY = 1.9f;
        const int CardinalCost = 100;
        const int DiagonalCost = 141; // floor(100 * sqrt(2))
        const float CostToMetres = CellSize / CardinalCost;
        const int MaxSnapRadius = 24;
        const double FrameBudgetMs = 0.45;
        const int MinPopsPerFrame = 128;
        const int CheckClockMask = 63; // check elapsed time every 64 pops

        static readonly int[] NeighborDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] NeighborDz = { 0, 0, 1, -1, 1, -1, 1, -1 };
        static readonly int[] NeighborCost =
        {
            CardinalCost, CardinalCost, CardinalCost, CardinalCost,
            DiagonalCost, DiagonalCost, DiagonalCost, DiagonalCost
        };

        bool[] _blocked;

        // Double-buffered flow field: queries read _pub*, incremental Dijkstra writes _work*.
        int[] _pubCost;
        int[] _pubNext;
        int[] _pubStamp;
        int _pubGen;
        int _pubGoalCell = -1;
        Vector3 _pubGoalPos;

        int[] _workCost;
        int[] _workNext;
        int[] _workStamp;
        int _workGen;
        int _workGoalCell = -1;
        Vector3 _workGoalPos;
        bool _building;
        int _workPops;

        bool _hasQueuedGoal;
        int _queuedGoalCell = -1;
        Vector3 _queuedGoalPos;

        // Indexed binary min-heap for zero-alloc decrease-key Dijkstra.
        int[] _heapCell;
        int[] _heapPos;
        int[] _heapStamp;
        int _heapCount;

        long _budgetTicks;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            _blocked = new bool[CellCount];
            _pubCost = new int[CellCount];
            _pubNext = new int[CellCount];
            _pubStamp = new int[CellCount];
            _workCost = new int[CellCount];
            _workNext = new int[CellCount];
            _workStamp = new int[CellCount];
            _heapCell = new int[CellCount];
            _heapPos = new int[CellCount];
            _heapStamp = new int[CellCount];

            _budgetTicks = (long)(Stopwatch.Frequency * (FrameBudgetMs / 1000.0));
            if (_budgetTicks < 1) _budgetTicks = 1;

            BakeObstacles();
            StartBuildForPosition(Vector3.zero);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (!_building) return;

            long start = Stopwatch.GetTimestamp();
            int pops = 0;

            while (_heapCount > 0)
            {
                int curr = HeapPop();
                int currCost = _workCost[curr];
                int cx = curr & (GridSize - 1);
                int cz = curr >> 8;

                for (int i = 0; i < 8; i++)
                {
                    int dx = NeighborDx[i];
                    int dz = NeighborDz[i];
                    int nx = cx + dx;
                    int nz = cz + dz;
                    if ((uint)nx >= GridSize || (uint)nz >= GridSize) continue;

                    int nextIdx = (nz << 8) | nx;
                    if (_blocked[nextIdx]) continue;

                    // Prevent cutting diagonally between blocked orthogonal cells.
                    if (i >= 4)
                    {
                        if (_blocked[(cz << 8) | nx] || _blocked[(nz << 8) | cx]) continue;
                    }

                    int newCost = currCost + NeighborCost[i];
                    bool seen = _workStamp[nextIdx] == _workGen;
                    if (!seen || newCost < _workCost[nextIdx])
                    {
                        _workCost[nextIdx] = newCost;
                        _workNext[nextIdx] = curr;
                        _workStamp[nextIdx] = _workGen;
                        if (seen && _heapStamp[nextIdx] == _workGen)
                        {
                            HeapSiftUp(_heapPos[nextIdx]);
                        }
                        else
                        {
                            HeapPush(nextIdx);
                        }
                    }
                }

                pops++;
                _workPops++;
                if (pops >= MinPopsPerFrame && (pops & CheckClockMask) == 0)
                {
                    if (Stopwatch.GetTimestamp() - start >= _budgetTicks) break;
                }
            }

            if (_heapCount == 0)
            {
                PublishWorkingField();
                if (_hasQueuedGoal)
                {
                    int nextGoal = _queuedGoalCell;
                    Vector3 nextPos = _queuedGoalPos;
                    _hasQueuedGoal = false;
                    if (nextGoal != _pubGoalCell && nextGoal >= 0)
                    {
                        StartBuildForCell(nextGoal, nextPos);
                    }
                }
            }
        }

        /// <summary>Sets the shared target position for the flow field. Safe to call every frame.</summary>
        public void SetGoal(Vector3 position)
        {
            position.y = 0f;
            int cell = SnapToOpenCell(position, false);
            if (cell < 0) return;

            Vector3 clampedPos = _blocked[WorldToCellUnchecked(position.x, position.z)]
                ? CellCenter(cell)
                : position;

            // Before the first build has popped anything, retarget it right away.
            if (!Ready && _building && _workPops == 0)
            {
                StartBuildForCell(cell, clampedPos);
                return;
            }

            if (!_building)
            {
                if (cell == _pubGoalCell)
                {
                    _pubGoalPos = clampedPos;
                    return;
                }
                StartBuildForCell(cell, clampedPos);
                return;
            }

            // While a build is running, update the published sub-cell goal or queue the newest cell
            // so a constantly moving hero never starves field completion.
            if (cell == _workGoalCell)
            {
                _workGoalPos = clampedPos;
                _hasQueuedGoal = false;
                if (cell == _pubGoalCell) _pubGoalPos = clampedPos;
                return;
            }

            _hasQueuedGoal = true;
            _queuedGoalCell = cell;
            _queuedGoalPos = clampedPos;
        }

        /// <summary>Returns a flat unit vector steering toward the goal, or Vector3.zero if no route exists.</summary>
        public Vector3 DirectionFrom(Vector3 position)
        {
            if (!Ready) return Vector3.zero;

            int rawCell = WorldToCellIfInside(position.x, position.z);
            if (rawCell < 0 || _blocked[rawCell])
            {
                int openCell = SnapToOpenCell(position, true);
                if (openCell < 0 || _pubStamp[openCell] != _pubGen) return Vector3.zero;
                return FlatUnit(CellCenter(openCell) - position);
            }

            if (_pubStamp[rawCell] != _pubGen) return Vector3.zero;

            if (rawCell == _pubGoalCell)
            {
                Vector3 toGoal = _pubGoalPos - position;
                toGoal.y = 0f;
                if (toGoal.sqrMagnitude < 0.0001f) return Vector3.zero;
                return toGoal.normalized;
            }

            int nextCell = _pubNext[rawCell];
            if (nextCell < 0) return Vector3.zero;

            return FlatUnit(CellCenter(nextCell) - position);
        }

        /// <summary>Returns estimated route distance in metres to the goal, or positive infinity if unreachable.</summary>
        public float DistanceFrom(Vector3 position)
        {
            if (!Ready) return float.PositiveInfinity;

            int cell = WorldToCellIfInside(position.x, position.z);
            if (cell < 0 || _blocked[cell])
            {
                cell = SnapToOpenCell(position, true);
                if (cell < 0) return float.PositiveInfinity;
            }

            if (_pubStamp[cell] != _pubGen) return float.PositiveInfinity;

            if (cell == _pubGoalCell)
            {
                float dx = _pubGoalPos.x - position.x;
                float dz = _pubGoalPos.z - position.z;
                return Mathf.Sqrt(dx * dx + dz * dz);
            }

            return _pubCost[cell] * CostToMetres;
        }

        /// <summary>True if the given world point lies inside the town bounds and outside inflated obstacles.</summary>
        public bool IsWalkable(Vector3 position)
        {
            int cell = WorldToCellIfInside(position.x, position.z);
            return cell >= 0 && !_blocked[cell];
        }

        void BakeObstacles()
        {
            float maxRadiusSq = GridHalfExtent * GridHalfExtent;
            for (int gz = 0; gz < GridSize; gz++)
            {
                float cz = -GridHalfExtent + (gz + 0.5f) * CellSize;
                int row = gz << 8;
                for (int gx = 0; gx < GridSize; gx++)
                {
                    float cx = -GridHalfExtent + (gx + 0.5f) * CellSize;
                    if (cx * cx + cz * cz > maxRadiusSq)
                    {
                        _blocked[row | gx] = true;
                    }
                }
            }

            Transform collidersRoot = FindCollidersRoot();
            if (collidersRoot == null)
            {
                UnityEngine.Debug.LogWarning("[TownPaths] Could not find Arena_CircularCourtyard/Environment/Colliders.");
                return;
            }

            BoxCollider[] boxes = collidersRoot.GetComponentsInChildren<BoxCollider>(false);
            float rSq = WalkerRadius * WalkerRadius;

            for (int i = 0; i < boxes.Length; i++)
            {
                BoxCollider box = boxes[i];
                if (box == null || !box.enabled || box.isTrigger) continue;

                Transform t = box.transform;
                Vector3 center = t.TransformPoint(box.center);
                Vector3 scale = t.lossyScale;
                float halfX = Mathf.Abs(box.size.x * scale.x) * 0.5f;
                float halfY = Mathf.Abs(box.size.y * scale.y) * 0.5f;
                float halfZ = Mathf.Abs(box.size.z * scale.z) * 0.5f;

                if (center.y + halfY < MinObstacleTopY || center.y - halfY > MaxObstacleBottomY) continue;

                Vector3 right = t.right;
                Vector3 forward = t.forward;
                float rx = right.x, rz = right.z;
                float rLen = Mathf.Sqrt(rx * rx + rz * rz);
                if (rLen > 0.0001f) { rx /= rLen; rz /= rLen; }
                else { rx = 1f; rz = 0f; }

                float fx = forward.x, fz = forward.z;
                float fLen = Mathf.Sqrt(fx * fx + fz * fz);
                if (fLen > 0.0001f) { fx /= fLen; fz /= fLen; }
                else { fx = -rz; fz = rx; }

                float padX = Mathf.Abs(rx) * halfX + Mathf.Abs(fx) * halfZ + WalkerRadius;
                float padZ = Mathf.Abs(rz) * halfX + Mathf.Abs(fz) * halfZ + WalkerRadius;

                int x0 = Mathf.Clamp(Mathf.FloorToInt((center.x - padX + GridHalfExtent) * InvCellSize), 0, GridSize - 1);
                int x1 = Mathf.Clamp(Mathf.FloorToInt((center.x + padX + GridHalfExtent) * InvCellSize), 0, GridSize - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((center.z - padZ + GridHalfExtent) * InvCellSize), 0, GridSize - 1);
                int z1 = Mathf.Clamp(Mathf.FloorToInt((center.z + padZ + GridHalfExtent) * InvCellSize), 0, GridSize - 1);

                for (int gz = z0; gz <= z1; gz++)
                {
                    float dz = (-GridHalfExtent + (gz + 0.5f) * CellSize) - center.z;
                    int row = gz << 8;
                    for (int gx = x0; gx <= x1; gx++)
                    {
                        int idx = row | gx;
                        if (_blocked[idx]) continue;

                        float dx = (-GridHalfExtent + (gx + 0.5f) * CellSize) - center.x;
                        float lx = dx * rx + dz * rz;
                        float lz = dx * fx + dz * fz;

                        float ox = Mathf.Abs(lx) - halfX;
                        if (ox < 0f) ox = 0f;
                        float oz = Mathf.Abs(lz) - halfZ;
                        if (oz < 0f) oz = 0f;

                        if (ox * ox + oz * oz <= rSq)
                        {
                            _blocked[idx] = true;
                        }
                    }
                }
            }
        }

        static Transform FindCollidersRoot()
        {
            GameObject direct = GameObject.Find("Arena_CircularCourtyard/Environment/Colliders");
            if (direct != null) return direct.transform;

            GameObject arena = GameObject.Find("Arena_CircularCourtyard");
            if (arena == null) return null;
            return arena.transform.Find("Environment/Colliders");
        }

        void StartBuildForPosition(Vector3 position)
        {
            int cell = SnapToOpenCell(position, false);
            if (cell < 0) return;
            Vector3 goalPos = _blocked[WorldToCellUnchecked(position.x, position.z)] ? CellCenter(cell) : new Vector3(position.x, 0f, position.z);
            StartBuildForCell(cell, goalPos);
        }

        void StartBuildForCell(int goalCell, Vector3 goalPos)
        {
            _workGen++;
            if (_workGen <= 0 || _workGen == _pubGen) _workGen = _pubGen + 1;
            if (_workGen <= 0)
            {
                System.Array.Clear(_workStamp, 0, CellCount);
                System.Array.Clear(_heapStamp, 0, CellCount);
                _workGen = 1;
                if (_pubGen == 1) _workGen = 2;
            }

            _workGoalCell = goalCell;
            _workGoalPos = goalPos;
            _workPops = 0;
            _heapCount = 0;

            _workCost[goalCell] = 0;
            _workNext[goalCell] = -1;
            _workStamp[goalCell] = _workGen;
            HeapPush(goalCell);
            _building = true;
        }

        void PublishWorkingField()
        {
            int[] tmpCost = _pubCost; _pubCost = _workCost; _workCost = tmpCost;
            int[] tmpNext = _pubNext; _pubNext = _workNext; _workNext = tmpNext;
            int[] tmpStamp = _pubStamp; _pubStamp = _workStamp; _workStamp = tmpStamp;

            _pubGen = _workGen;
            _pubGoalCell = _workGoalCell;
            _pubGoalPos = _workGoalPos;
            _building = false;
            Ready = true;
        }

        void HeapPush(int cell)
        {
            int pos = _heapCount++;
            _heapCell[pos] = cell;
            _heapPos[cell] = pos;
            _heapStamp[cell] = _workGen;
            HeapSiftUp(pos);
        }

        int HeapPop()
        {
            int root = _heapCell[0];
            _heapStamp[root] = 0;
            int lastIdx = --_heapCount;
            if (lastIdx > 0)
            {
                int moved = _heapCell[lastIdx];
                _heapCell[0] = moved;
                _heapPos[moved] = 0;
                HeapSiftDown(0);
            }
            return root;
        }

        void HeapSiftUp(int pos)
        {
            int cell = _heapCell[pos];
            int cost = _workCost[cell];
            while (pos > 0)
            {
                int parentPos = (pos - 1) >> 1;
                int parentCell = _heapCell[parentPos];
                if (_workCost[parentCell] <= cost) break;
                _heapCell[pos] = parentCell;
                _heapPos[parentCell] = pos;
                pos = parentPos;
            }
            _heapCell[pos] = cell;
            _heapPos[cell] = pos;
        }

        void HeapSiftDown(int pos)
        {
            int count = _heapCount;
            int cell = _heapCell[pos];
            int cost = _workCost[cell];

            while (true)
            {
                int left = (pos << 1) + 1;
                if (left >= count) break;

                int smallest = left;
                int smallestCell = _heapCell[left];
                int smallestCost = _workCost[smallestCell];

                int right = left + 1;
                if (right < count)
                {
                    int rightCell = _heapCell[right];
                    int rightCost = _workCost[rightCell];
                    if (rightCost < smallestCost)
                    {
                        smallest = right;
                        smallestCell = rightCell;
                        smallestCost = rightCost;
                    }
                }

                if (cost <= smallestCost) break;
                _heapCell[pos] = smallestCell;
                _heapPos[smallestCell] = pos;
                pos = smallest;
            }

            _heapCell[pos] = cell;
            _heapPos[cell] = pos;
        }

        int SnapToOpenCell(Vector3 position, bool requirePublishedReachable)
        {
            int gx = Mathf.Clamp(Mathf.FloorToInt((position.x + GridHalfExtent) * InvCellSize), 0, GridSize - 1);
            int gz = Mathf.Clamp(Mathf.FloorToInt((position.z + GridHalfExtent) * InvCellSize), 0, GridSize - 1);
            int direct = (gz << 8) | gx;
            if (!_blocked[direct] && (!requirePublishedReachable || _pubStamp[direct] == _pubGen))
            {
                return direct;
            }

            int found = FindNearestInRings(gx, gz, requirePublishedReachable);
            if (found >= 0) return found;
            return requirePublishedReachable ? FindNearestInRings(gx, gz, false) : -1;
        }

        int FindNearestInRings(int gx, int gz, bool requirePublishedReachable)
        {
            int bestCell = -1;
            int bestDistSq = int.MaxValue;

            for (int r = 1; r <= MaxSnapRadius; r++)
            {
                int xMin = gx - r;
                int xMax = gx + r;
                int zMin = gz - r;
                int zMax = gz + r;

                for (int x = xMin; x <= xMax; x++)
                {
                    if ((uint)x < GridSize)
                    {
                        CheckCandidate(x, zMin, gx, gz, requirePublishedReachable, ref bestCell, ref bestDistSq);
                        CheckCandidate(x, zMax, gx, gz, requirePublishedReachable, ref bestCell, ref bestDistSq);
                    }
                }
                for (int z = zMin + 1; z < zMax; z++)
                {
                    if ((uint)z < GridSize)
                    {
                        CheckCandidate(xMin, z, gx, gz, requirePublishedReachable, ref bestCell, ref bestDistSq);
                        CheckCandidate(xMax, z, gx, gz, requirePublishedReachable, ref bestCell, ref bestDistSq);
                    }
                }

                // Stop once a closer cell cannot exist in any outer ring.
                if (bestCell >= 0 && bestDistSq <= r * r) break;
            }

            return bestCell;
        }

        void CheckCandidate(int x, int z, int gx, int gz, bool requirePublishedReachable, ref int bestCell, ref int bestDistSq)
        {
            if ((uint)x >= GridSize || (uint)z >= GridSize) return;
            int idx = (z << 8) | x;
            if (_blocked[idx]) return;
            if (requirePublishedReachable && _pubStamp[idx] != _pubGen) return;

            int dx = x - gx;
            int dz = z - gz;
            int distSq = dx * dx + dz * dz;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestCell = idx;
            }
        }

        static int WorldToCellIfInside(float x, float z)
        {
            int gx = Mathf.FloorToInt((x + GridHalfExtent) * InvCellSize);
            int gz = Mathf.FloorToInt((z + GridHalfExtent) * InvCellSize);
            if ((uint)gx >= GridSize || (uint)gz >= GridSize) return -1;
            return (gz << 8) | gx;
        }

        static int WorldToCellUnchecked(float x, float z)
        {
            int gx = Mathf.Clamp(Mathf.FloorToInt((x + GridHalfExtent) * InvCellSize), 0, GridSize - 1);
            int gz = Mathf.Clamp(Mathf.FloorToInt((z + GridHalfExtent) * InvCellSize), 0, GridSize - 1);
            return (gz << 8) | gx;
        }

        static Vector3 CellCenter(int cell)
        {
            int gx = cell & (GridSize - 1);
            int gz = cell >> 8;
            return new Vector3(
                -GridHalfExtent + (gx + 0.5f) * CellSize,
                0f,
                -GridHalfExtent + (gz + 0.5f) * CellSize);
        }

        static Vector3 FlatUnit(Vector3 delta)
        {
            delta.y = 0f;
            float sq = delta.sqrMagnitude;
            if (sq < 0.000001f) return Vector3.zero;
            return delta / Mathf.Sqrt(sq);
        }
    }
}
