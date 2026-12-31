using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Chooses valid, reachable spawn points around the hero within a distance ring.
    /// Prefers spots hidden from the camera (outside its view or behind a building), falls back to
    /// visible spots in the farther half of the range, and avoids picking the same spot twice in a row.
    /// </summary>
    public static class SpawnPicker
    {
        const int MaxSamples = 128;
        const int RecentCapacity = 8;
        const float EyeHeight = 1.45f;

        static readonly Vector3[] Recent = new Vector3[RecentCapacity];
        static readonly RaycastHit[] HitBuffer = new RaycastHit[16];
        static int _recentCount;
        static int _recentHead;
        static uint _rngState = 0x6D2B79F5u;
        static Transform _collidersRoot;
        static bool _lookedUpColliders;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _recentCount = 0;
            _recentHead = 0;
            _rngState = 0x6D2B79F5u;
            _collidersRoot = null;
            _lookedUpColliders = false;
        }

        /// <summary>
        /// Tries to find an open, routable ground point whose flat distance from the hero lies within
        /// [minDistance, maxDistance]. Returns false if nothing suitable is found within the search limit.
        /// </summary>
        public static bool TryPick(Vector3 hero, Camera camera, float minDistance, float maxDistance, out Vector3 point)
        {
            point = Vector3.zero;

            TownPaths paths = TownPaths.Instance;
            if (paths == null || !paths.Ready) return false;
            if (maxDistance <= 0f || maxDistance < minDistance) return false;

            minDistance = Mathf.Max(0f, minDistance);
            float minSq = minDistance * minDistance;
            float maxSq = maxDistance * maxDistance;
            float farHalfSq = (minDistance + maxDistance) * 0.5f;
            farHalfSq *= farHalfSq;

            float avoidLastDist = Mathf.Clamp((maxDistance - minDistance) * 0.25f, 2.5f, 6.0f);
            float avoidLastSq = avoidLastDist * avoidLastDist;
            const float avoidOlderSq = 2.0f * 2.0f;

            float baseAngle = NextFloat() * (Mathf.PI * 2f);
            float goldenStep = 2.39996323f; // golden angle for even angular coverage

            bool hasUnseenNear = false;
            Vector3 unseenNear = Vector3.zero;
            float unseenNearLastSq = -1f;

            bool hasVisibleFarFresh = false;
            Vector3 visibleFarFresh = Vector3.zero;

            bool hasVisibleFarAny = false;
            Vector3 visibleFarAny = Vector3.zero;
            float visibleFarAnyLastSq = -1f;

            for (int i = 0; i < MaxSamples; i++)
            {
                float angle = baseAngle + i * goldenStep + (NextFloat() - 0.5f) * 0.28f;
                float rSq = Mathf.Lerp(minSq, maxSq, NextFloat());
                float r = Mathf.Sqrt(rSq);

                Vector3 cand = new Vector3(
                    hero.x + Mathf.Cos(angle) * r,
                    0f,
                    hero.z + Mathf.Sin(angle) * r);

                if (!paths.IsWalkable(cand)) continue;
                float routeDist = paths.DistanceFrom(cand);
                if (float.IsInfinity(routeDist) || float.IsNaN(routeDist)) continue;
                if (paths.DirectionFrom(cand).sqrMagnitude < 0.01f && routeDist > 1.5f) continue;

                float dx = cand.x - hero.x;
                float dz = cand.z - hero.z;
                float straightSq = dx * dx + dz * dz;
                if (straightSq < minSq - 0.001f || straightSq > maxSq + 0.001f) continue;

                bool visible = IsVisibleToCamera(cand, camera);
                bool fresh = IsFarFromRecent(cand, avoidLastSq, avoidOlderSq, out float lastSq);

                if (!visible)
                {
                    if (fresh)
                    {
                        RecordPick(cand);
                        point = cand;
                        return true;
                    }

                    if (!hasUnseenNear || lastSq > unseenNearLastSq)
                    {
                        hasUnseenNear = true;
                        unseenNear = cand;
                        unseenNearLastSq = lastSq;
                    }
                    continue;
                }

                // Visible fallback is restricted to the farther half of the distance range.
                if (straightSq >= farHalfSq)
                {
                    if (fresh && !hasVisibleFarFresh)
                    {
                        hasVisibleFarFresh = true;
                        visibleFarFresh = cand;
                    }
                    if (!hasVisibleFarAny || lastSq > visibleFarAnyLastSq)
                    {
                        hasVisibleFarAny = true;
                        visibleFarAny = cand;
                        visibleFarAnyLastSq = lastSq;
                    }
                }
            }

            if (hasUnseenNear) point = unseenNear;
            else if (hasVisibleFarFresh) point = visibleFarFresh;
            else if (hasVisibleFarAny) point = visibleFarAny;
            else return false;

            RecordPick(point);
            return true;
        }

        static bool IsVisibleToCamera(Vector3 groundPoint, Camera camera)
        {
            if (camera == null) return false;

            Vector3 target = new Vector3(groundPoint.x, groundPoint.y + EyeHeight, groundPoint.z);
            Vector3 vp = camera.WorldToViewportPoint(target);
            if (vp.z <= 0.1f || vp.x < -0.04f || vp.x > 1.04f || vp.y < -0.04f || vp.y > 1.04f)
            {
                return false;
            }

            Transform collidersRoot = GetCollidersRoot();
            if (collidersRoot == null) return true;

            Vector3 origin = camera.transform.position;
            Vector3 delta = target - origin;
            float dist = delta.magnitude;
            if (dist <= 0.5f) return true;

            int count = Physics.RaycastNonAlloc(
                origin,
                delta / dist,
                HitBuffer,
                dist - 0.45f,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = HitBuffer[i].collider;
                if (col == null) continue;
                Transform t = col.transform;
                if (t.parent == collidersRoot || t.IsChildOf(collidersRoot))
                {
                    return false;
                }
            }

            return true;
        }

        static Transform GetCollidersRoot()
        {
            if (_collidersRoot != null) return _collidersRoot;
            if (_lookedUpColliders) return null;

            _lookedUpColliders = true;
            GameObject direct = GameObject.Find("Arena_CircularCourtyard/Environment/Colliders");
            if (direct != null)
            {
                _collidersRoot = direct.transform;
                return _collidersRoot;
            }

            GameObject arena = GameObject.Find("Arena_CircularCourtyard");
            if (arena != null) _collidersRoot = arena.transform.Find("Environment/Colliders");
            return _collidersRoot;
        }

        static bool IsFarFromRecent(Vector3 cand, float avoidLastSq, float avoidOlderSq, out float lastSq)
        {
            if (_recentCount == 0)
            {
                lastSq = float.PositiveInfinity;
                return true;
            }

            int lastIdx = (_recentHead - 1 + RecentCapacity) % RecentCapacity;
            Vector3 last = Recent[lastIdx];
            float ldx = cand.x - last.x;
            float ldz = cand.z - last.z;
            lastSq = ldx * ldx + ldz * ldz;
            if (lastSq < avoidLastSq) return false;

            for (int i = 1; i < _recentCount; i++)
            {
                int idx = (_recentHead - 1 - i + RecentCapacity) % RecentCapacity;
                Vector3 prev = Recent[idx];
                float dx = cand.x - prev.x;
                float dz = cand.z - prev.z;
                if (dx * dx + dz * dz < avoidOlderSq) return false;
            }

            return true;
        }

        static void RecordPick(Vector3 point)
        {
            Recent[_recentHead] = point;
            _recentHead = (_recentHead + 1) % RecentCapacity;
            if (_recentCount < RecentCapacity) _recentCount++;
        }

        static float NextFloat()
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }
    }
}
