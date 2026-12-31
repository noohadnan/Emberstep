using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Moves the town's villagers indoors for a night curfew and brings them back out at dawn.
    /// Reads Walkers and StationaryNpcs from TownLife without disabling TownLife itself, spreads
    /// deactivations/reactivations over time, and hides or restores off-screen villagers first.
    /// </summary>
    public class TownCurfew : MonoBehaviour
    {
        public static TownCurfew Instance { get; private set; }

        /// <summary>True when every tracked villager root is currently inactive.</summary>
        public bool StreetsEmpty { get; private set; }

        static readonly RaycastHit[] HitBuffer = new RaycastHit[12];

        readonly List<GameObject> _villagers = new List<GameObject>(512);
        readonly HashSet<GameObject> _seen = new HashSet<GameObject>();
        readonly List<GameObject> _pending = new List<GameObject>(512);

        TownLife _townLife;
        Transform _collidersRoot;
        bool _lookedUpColliders;
        bool _collected;

        bool _transitioning;
        bool _targetActive;
        float _duration;
        float _elapsed;
        int _totalToToggle;
        int _toggled;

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
            CollectVillagers();
            RefreshStreetsEmpty();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Deactivates every villager root over the given duration, unseen people first.</summary>
        public void SendHome(float seconds)
        {
            BeginTransition(false, seconds);
        }

        /// <summary>Reactivates every villager root over the given duration, unseen people first.</summary>
        public void ReturnToStreets(float seconds)
        {
            BeginTransition(true, seconds);
        }

        /// <summary>Immediately sets all villagers hidden (home = true) or visible (home = false).</summary>
        public void SetImmediately(bool home)
        {
            EnsureCollected();
            _transitioning = false;
            _pending.Clear();

            bool active = !home;
            for (int i = 0; i < _villagers.Count; i++)
            {
                GameObject go = _villagers[i];
                if (go != null && go.activeSelf != active)
                {
                    go.SetActive(active);
                }
            }

            StreetsEmpty = home;
        }

        void BeginTransition(bool targetActive, float seconds)
        {
            EnsureCollected();

            if (seconds <= 0f)
            {
                SetImmediately(!targetActive);
                return;
            }

            _pending.Clear();
            for (int i = 0; i < _villagers.Count; i++)
            {
                GameObject go = _villagers[i];
                if (go != null && go.activeSelf != targetActive)
                {
                    _pending.Add(go);
                }
            }

            if (_pending.Count == 0)
            {
                _transitioning = false;
                RefreshStreetsEmpty();
                return;
            }

            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            _pending.Sort((a, b) =>
            {
                float da = (a.transform.position - camPos).sqrMagnitude;
                float db = (b.transform.position - camPos).sqrMagnitude;
                return db.CompareTo(da); // farthest first
            });

            _targetActive = targetActive;
            _duration = seconds;
            _elapsed = 0f;
            _totalToToggle = _pending.Count;
            _toggled = 0;
            _transitioning = true;
            RefreshStreetsEmpty();
        }

        void Update()
        {
            if (!_transitioning) return;

            _elapsed += Time.deltaTime;
            int desired = _elapsed >= _duration
                ? _totalToToggle
                : Mathf.FloorToInt((_elapsed / _duration) * _totalToToggle);
            int budget = desired - _toggled;

            if (budget > 0)
            {
                Camera cam = Camera.main;
                for (int i = 0; i < budget && _pending.Count > 0; i++)
                {
                    int pick = ChooseNextIndex(cam);
                    GameObject go = _pending[pick];
                    _pending.RemoveAt(pick);

                    if (go != null && go.activeSelf != _targetActive)
                    {
                        go.SetActive(_targetActive);
                    }
                    _toggled++;
                }

                RefreshStreetsEmpty();
            }

            if (_pending.Count == 0 || _elapsed >= _duration)
            {
                for (int i = 0; i < _pending.Count; i++)
                {
                    GameObject go = _pending[i];
                    if (go != null && go.activeSelf != _targetActive)
                    {
                        go.SetActive(_targetActive);
                    }
                }
                _pending.Clear();
                _transitioning = false;
                RefreshStreetsEmpty();
            }
        }

        int ChooseNextIndex(Camera cam)
        {
            if (cam == null) return 0;

            Transform collidersRoot = GetCollidersRoot();
            Vector3 camPos = cam.transform.position;
            int occludedFallback = -1;

            // _pending is pre-sorted farthest-first, so the first off-screen hit is also distant.
            for (int i = 0; i < _pending.Count; i++)
            {
                GameObject go = _pending[i];
                if (go == null) return i;

                Vector3 chest = go.transform.position + Vector3.up;
                Vector3 vp = cam.WorldToViewportPoint(chest);
                bool outside = vp.z <= 0.1f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f;
                if (outside) return i;

                if (occludedFallback < 0 && collidersRoot != null && IsOccluded(camPos, chest, collidersRoot))
                {
                    occludedFallback = i;
                }
            }

            return occludedFallback >= 0 ? occludedFallback : 0;
        }

        static bool IsOccluded(Vector3 origin, Vector3 target, Transform collidersRoot)
        {
            Vector3 delta = target - origin;
            float dist = delta.magnitude;
            if (dist <= 0.6f) return false;

            int count = Physics.RaycastNonAlloc(
                origin,
                delta / dist,
                HitBuffer,
                dist - 0.5f,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = HitBuffer[i].collider;
                if (col == null) continue;
                Transform t = col.transform;
                if (t.parent == collidersRoot || t.IsChildOf(collidersRoot))
                {
                    return true;
                }
            }

            return false;
        }

        void EnsureCollected()
        {
            if (!_collected || _villagers.Count == 0) CollectVillagers();
        }

        void CollectVillagers()
        {
            _villagers.Clear();
            _seen.Clear();

            if (_townLife == null) _townLife = FindAnyObjectByType<TownLife>();
            if (_townLife == null)
            {
                _collected = false;
                return;
            }

            TownLife.Walker[] walkers = _townLife.Walkers;
            if (walkers != null)
            {
                for (int i = 0; i < walkers.Length; i++)
                {
                    if (walkers[i] != null && walkers[i].root != null)
                    {
                        AddUnique(walkers[i].root.gameObject);
                    }
                }
            }

            TownLife.StationaryNpc[] stationary = _townLife.StationaryNpcs;
            if (stationary != null)
            {
                for (int i = 0; i < stationary.Length; i++)
                {
                    if (stationary[i] != null && stationary[i].root != null)
                    {
                        AddUnique(stationary[i].root.gameObject);
                    }
                }
            }

            _collected = true;
        }

        void AddUnique(GameObject go)
        {
            if (_seen.Add(go)) _villagers.Add(go);
        }

        void RefreshStreetsEmpty()
        {
            for (int i = 0; i < _villagers.Count; i++)
            {
                GameObject go = _villagers[i];
                if (go != null && go.activeSelf)
                {
                    StreetsEmpty = false;
                    return;
                }
            }
            StreetsEmpty = _villagers.Count > 0;
        }

        Transform GetCollidersRoot()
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
    }
}
