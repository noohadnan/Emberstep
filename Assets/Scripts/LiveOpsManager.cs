using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Leaderboards;
using Unity.Services.RemoteConfig;
using UnityEngine;

namespace Emberstep
{
    [Serializable]
    public class SandboxSaveData
    {
        public int bestDamage;
        public int bestCombo;
        public int totalHits;
    }

    /// <summary>
    /// Live floor: Cloud Save progression (PlayerSave), Remote Config kill switch (liveops_enabled),
    /// and Leaderboards rank support. Gracefully degrades when unprovisioned or offline.
    /// </summary>
    public class LiveOpsManager : MonoBehaviour
    {
        public static LiveOpsManager Instance { get; private set; }

        const string KillSwitchKey = "liveops_enabled";
        const string LeaderboardId = "sandbox_high_damage";

        public bool IsIdentityReady { get; private set; }
        public bool IsLiveOpsEnabled { get; private set; } = true;
        public string PlayerRankDisplay { get; private set; } = "Rank: unavailable";
        public SandboxSaveData CachedSave { get; private set; } = new SandboxSaveData();

        struct UserAttributes { }
        struct AppAttributes { }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        async void Start()
        {
            if (GameLoop.Instance != null)
                GameLoop.Instance.StateChanged += OnStateChanged;

            await InitializeLiveFloorAsync();
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null)
                GameLoop.Instance.StateChanged -= OnStateChanged;
            if (Instance == this) Instance = null;
        }

        async void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && IsIdentityReady)
                await RefreshKillSwitchAsync();
        }

        async void OnApplicationQuit()
        {
            if (IsIdentityReady && IsLiveOpsEnabled)
                await SaveProgressAsync();
        }

        async void OnStateChanged(RunState state)
        {
            if (state == RunState.Running)
                await RefreshKillSwitchAsync();
            else if (state == RunState.Paused || state == RunState.Won || state == RunState.Lost)
                await SyncSandboxProgressAsync();
        }

        public async Task InitializeLiveFloorAsync()
        {
            bool signedIn = await PlayerAuthentication.SignedIn;
            IsIdentityReady = signedIn
                && UnityServices.State == ServicesInitializationState.Initialized
                && AuthenticationService.Instance.IsSignedIn
                && !string.IsNullOrEmpty(AuthenticationService.Instance.PlayerId);

            if (!IsIdentityReady) return;

            await RefreshKillSwitchAsync();
            if (!IsLiveOpsEnabled) return;

            var loaded = await PlayerSave.LoadAsync<SandboxSaveData>(null);
            if (loaded != null)
            {
                CachedSave = loaded;
                GameLoop.Instance?.SetBestScoreFromCloud(loaded.bestDamage);
            }
        }

        public async Task RefreshKillSwitchAsync()
        {
            if (!IsIdentityReady) return;
            try
            {
                await RemoteConfigService.Instance.FetchConfigsAsync(new UserAttributes(), new AppAttributes());
                IsLiveOpsEnabled = RemoteConfigService.Instance.appConfig.GetBool(KillSwitchKey, true);
            }
            catch
            {
                IsLiveOpsEnabled = true;
            }
        }

        async Task SyncSandboxProgressAsync()
        {
            if (!IsIdentityReady || !IsLiveOpsEnabled || GameLoop.Instance == null || GameLoop.Instance.Siege) return;
            CachedSave.totalHits += GameLoop.Instance.TotalHits;
            if (GameLoop.Instance.TotalDamage > CachedSave.bestDamage) CachedSave.bestDamage = GameLoop.Instance.TotalDamage;
            if (GameLoop.Instance.BestCombo > CachedSave.bestCombo) CachedSave.bestCombo = GameLoop.Instance.BestCombo;
            await SaveProgressAsync();
        }

        public async Task<bool> SaveProgressAsync()
        {
            if (!IsIdentityReady || !IsLiveOpsEnabled) return false;
            return await PlayerSave.SaveAsync(CachedSave);
        }

        public async Task SubmitScoreAsync(int score)
        {
            if (!IsIdentityReady || !IsLiveOpsEnabled) return;
            try
            {
                await LeaderboardsService.Instance.AddPlayerScoreAsync(LeaderboardId, score);
                var entry = await LeaderboardsService.Instance.GetPlayerScoreAsync(LeaderboardId);
                PlayerRankDisplay = entry != null ? $"Rank #{entry.Rank + 1}" : "Rank: unavailable";
            }
            catch
            {
                PlayerRankDisplay = "Rank: unavailable";
            }
        }
    }
}
