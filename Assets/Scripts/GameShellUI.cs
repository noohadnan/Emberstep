using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.UI;

namespace Emberstep
{
    /// <summary>
    /// Complete palette-styled uGUI shell: Title screen over live courtyard backdrop,
    /// Sandbox HUD (combo, damage, controls guide, Pause & Reset buttons, optional mobile touch controls),
    /// Pause & Settings overlay (Music/SFX sliders), and smooth 0.3s unscaled fade transitions.
    /// </summary>
    public class GameShellUI : MonoBehaviour
    {
        public static GameShellUI Instance { get; private set; }

        [Header("Mobile Touch Controls Switch")]
        public bool ShowTouchControls;

        GameObject _titlePanel;
        GameObject _hudPanel;
        GameObject _pausePanel;
        GameObject _touchRoot;
        Image _fadeOverlay;

        TextMeshProUGUI _titlePrompt;
        TextMeshProUGUI _comboText;
        TextMeshProUGUI _damageText;
        TextMeshProUGUI _lastHitText;
        Image _comboBarFill;
        Button _pauseButton;
        SafeAreaFitter _safeAreaFitter;

        Image _healthFill, _guardFill, _emberFill, _foeHealthFill, _foeGuardFill;
        TextMeshProUGUI _nature, _support, _strikeHint;
        static readonly string[] Elements = { "FIRE", "WATER", "EARTH", "LIGHTNING" };
        static readonly string[] Supports = { "PYRE COIL", "RIPTIDE", "RAMPART", "DISCHARGE" };
        static readonly string[] Ultimates = { "SUNFALL", "TIDAL BREAK", "RIFT CRUSH", "STORMSTEP" };
        static readonly Color[] Accents = { Palette.UiFire, Palette.UiWater, Palette.UiEarth, Palette.UiLightning };
        static readonly string TownDamageHex = ColorUtility.ToHtmlStringRGB(Palette.UiTownDamage);
        TextMeshProUGUI _vault, _legend, _flaskText, _artText, _foeName, _callout;
        GameObject _foeBar;
        readonly Image[] _weaponSlots = new Image[Armory.All.Length];
        SpriteRenderer _lockMark;
        float _calloutUntil;
        Color _calloutColor;

        GameObject _compassBar;
        TextMeshProUGUI _compassText;
        CanvasGroup _districtToastGroup, _hudVisibility;
        TextMeshProUGUI _districtToastTitle;
        TextMeshProUGUI _districtToastSub;
        string _currentDistrict = "";
        float _districtToastAge = 99f;

        public string CurrentDistrictName => _currentDistrict;
        public string CompassDisplayText => _compassText != null ? _compassText.text : "";

        float _displayedBarFill;
        float _targetBarFill;
        Coroutine _fadeRoutine;

        public Button PauseButton => _pauseButton;
        public SafeAreaFitter SafeAreaFitter => _safeAreaFitter;
        public Image ComboBarFill => _comboBarFill;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ShowTouchControls = Application.isMobilePlatform;
            BuildUiHierarchy();
        }

        void Start()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.StateChanged += OnStateChanged;
                GameLoop.Instance.ScoreChanged += OnScoreChanged;
                GameLoop.Instance.DummyHit += OnDummyHit;
                GameLoop.Instance.Moment += OnMoment;
                ApplyStateImmediate(GameLoop.Instance.State);
            }
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.StateChanged -= OnStateChanged;
                GameLoop.Instance.ScoreChanged -= OnScoreChanged;
                GameLoop.Instance.DummyHit -= OnDummyHit;
                GameLoop.Instance.Moment -= OnMoment;
            }
            if (Instance == this) Instance = null;
        }

        sealed class TownBar
        {
            public TownImpact Target;
            public RectTransform Panel;
            public TextMeshProUGUI Label;
            public Image Fill;
            public float Until;
        }

        // Screen-space bars stay legible when the player's weapon crosses the camera.
        readonly TownBar[] _townBars = new TownBar[12];

        internal void ShowTownHit(TownImpact target, int damage)
        {
            if (_hudPanel == null) return;
            int slot = 0;
            for (int i=0;i<_townBars.Length;i++)
            {
                var bar = _townBars[i];
                if (bar == null) break;
                if (bar.Target == target) { slot = i; break; }
                if (bar.Until < _townBars[slot].Until) slot = i;
            }
            if (_townBars[slot]?.Target != target && _townBars[slot]?.Until > Time.time)
            {
                int empty = System.Array.IndexOf(_townBars,null);
                if (empty >= 0) slot = empty;
            }
            var item = _townBars[slot];
            if (item == null)
            {
                item = _townBars[slot] = new TownBar();
                item.Panel = (RectTransform)CreatePanel("Town health", _hudPanel.transform,
                    Vector2.zero, Vector2.zero, new Vector2(148, 42), Palette.UiPanelElevated);
                item.Label = CreateText("Loss", item.Panel, "", 19, FontStyles.Bold, Palette.SpriteNeutral, TextAlignmentOptions.Center);
                Place(item.Label.rectTransform, new Vector2(0, 5), new Vector2(146, 28));
                item.Fill = CreateBar("Health", item.Panel, new Vector2(0, -11), new Vector2(139, 10), Palette.UiTownHealth);
            }
            item.Target = target;
            item.Label.text = target.Down
                ? $"<color=#{TownDamageHex}>-{damage}   DOWN</color>"
                : $"<color=#{TownDamageHex}>-{damage}</color>    {target.Health} / {target.Maximum}";
            item.Fill.fillAmount = target.Health / (float)target.Maximum;
            item.Until = Time.time + (target.Down ? .95f : 3.6f);
        }

        void LateUpdate()
        {
            if (_townBars[0] == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var bar in _townBars)
            {
                if (bar == null) break;
                var target = bar.Target;
                if (target == null || Time.time >= bar.Until || target.Health >= target.Maximum)
                {
                    bar.Panel.gameObject.SetActive(false);
                    bar.Until = 0;
                    continue;
                }
                Vector3 world = target.Body.position + Vector3.up * (target.Body.lossyScale.y*1.99f - target.FallWeight);
                Vector3 vp = cam.WorldToViewportPoint(world);
                bool visible = vp.z > 0 && vp.z < 19 && vp.x > 0 && vp.x < 1 && vp.y > 0 && vp.y < 1;
                bar.Panel.gameObject.SetActive(visible);
                if (visible) bar.Panel.anchorMin = bar.Panel.anchorMax = new Vector2(vp.x,vp.y);
            }
        }

        void Update()
        {
            if (_titlePanel != null && _titlePanel.activeSelf && _titlePrompt != null)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 3.8f);
                _titlePrompt.color = Palette.WithAlpha(Palette.UiTextPrimary, pulse);
            }

            if (_touchRoot != null && _touchRoot.activeSelf != ShowTouchControls)
                _touchRoot.SetActive(ShowTouchControls);

            if (_comboBarFill != null)
            {
                _displayedBarFill = Mathf.Lerp(_displayedBarFill, _targetBarFill, Time.unscaledDeltaTime * 9f);
                _comboBarFill.fillAmount = _displayedBarFill;
            }
            RefreshVitals();
        }

        void RefreshVitals()
        {
            var hero = PlayerController3D.Hero;
            bool live = hero != null && _hudPanel != null && _hudPanel.activeSelf;
            Transform mark = live ? hero.LockTarget : null;
            if (_lockMark != null)
            {
                _lockMark.enabled = mark != null && !hero.Channeling && hero.CurrentMove?.Sunfall != true;
                var cam = Camera.main;
                if (mark != null && cam != null)
                {
                    _lockMark.transform.position = Vector3.MoveTowards(mark.position + Vector3.up * 1.25f, cam.transform.position, 0.8f);
                    _lockMark.transform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, 45f);
                }
            }
            if (_strikeHint != null) _strikeHint.gameObject.SetActive(live && (hero.PromptDrop || hero.CurrentMove?.Sunfall == true || hero.Flashing || hero.CanChain));
            if (!live) return;

            bool cinematic = hero.Channeling || hero.CurrentMove?.Sunfall == true;
            _hudVisibility.alpha = Mathf.MoveTowards(_hudVisibility.alpha, cinematic ? 0f : 1f, Time.unscaledDeltaTime * 6f);
            _hudVisibility.blocksRaycasts = _hudVisibility.alpha > 0.5f;
            Slide(_healthFill, hero.HealthFraction);
            Slide(_guardFill, hero.GuardFraction);
            Slide(_emberFill, hero.EmberFraction);
            _emberFill.color = hero.EmberFraction >= hero.ArtCostFraction ? Palette.SlashHeavyCore : Palette.RoofGoldDark;
            _flaskText.text = $"FLASKS  {hero.Flasks}";
            _artText.text = hero.Weapon.ArtName;
            int element = (int)hero.Nature;
            Color accent = Accents[element];
            _nature.text = "V   " + Elements[element];
            _nature.color = accent;
            _support.text = hero.WallRaised ? "E   PUSH WALL" : hero.CanFreeze ? $"E   FREEZE   {hero.BindLeft:F1}s" : "E   " + Supports[element] +
                (hero.SupportWait > 0f ? $"   {Mathf.CeilToInt(hero.SupportWait)}s" : "");
            _support.color = hero.WallRaised ? Palette.UiEarth : hero.CanFreeze ? accent : hero.SupportWait > 0f ? Palette.UiTextSecondary : accent;
            _vault.text = "R   " + (hero.Nature == Element.Fire && hero.Kindled != null ? "SUNFALL +" : Ultimates[element]) + (hero.CanChain || hero.Flashing ? $"   {hero.Flashes}/8"
                : hero.VaultWait > 0f ? $"   {Mathf.CeilToInt(hero.VaultWait)}s" : "");
            _vault.color = hero.VaultWait > 0f && !hero.CanChain ? Palette.UiTextSecondary : accent;
            if (_strikeHint.gameObject.activeSelf)
            {
                _strikeHint.color = accent;
                _strikeHint.text = hero.PromptDrop ? (hero.Quake ? "R  /  ATTACK     CRUSH" : "R  /  ATTACK     BREAK WAVE")
                    : hero.Flashing ? $"STORMSTEP    {hero.Flashes}/8     /     LMB OR J   CUT"
                    : hero.CanChain ? $"R   DASH AGAIN    {hero.Flashes}/8     /     {hero.ChainTime:F1}s"
                    : hero.Combo.CanStrike || (cinematic && !hero.Combo.Active && hero.Phase != StrikePhase.Recover)
                        ? $"TAP R  /  ATTACK     FOLLOW-UP CUT{(hero.Combo.Active && hero.Combo.Queued > 0 ? $"    +{hero.Combo.Queued}" : "")}"
                    : hero.Combo.Active && hero.Combo.Queued > 0 ? $"FOLLOW-UPS QUEUED    {hero.Combo.Queued}"
                    : hero.Combo.Active && hero.Combo.ExtraCount > 0 ? $"EXTRA CUTS    {hero.Combo.ExtraCount}" : "";
            }
            _legend.text = GameLoop.Instance.Duelist is Duelist3D incoming && incoming.CanCounter
                ? "SWIPE WITH LEFT MOUSE TO PARRY    /    RMB GUARD    /    SHIFT DODGE"
                : !hero.Steering
                ? "WASD MOVE   /   SPACE JUMP   /   J OR TAP LMB LIGHT   /   DRAG LMB STEER   /   K HEAVY   /   L OR RMB GUARD   /   SHIFT DODGE   /   TAB LOCK   /   F ART   /   H HEAL   /   1-4 OR Q WEAPON"
                : hero.Weapon.Dual
                    ? hero.Blade.Crossed
                        ? "CROSS CUT   /   DRAG LEFT TO CROSS, RIGHT TO OPEN   /   RMB SINGLE   /   SWIPE ON THE PALE GLINT TO PARRY   /   SHIFT DODGE"
                        : "SINGLE CUT   /   SWIPE TO LEAD WITH ONE HAND   /   RMB CROSS CUT   /   SWIPE ON THE PALE GLINT TO PARRY   /   SHIFT DODGE"
                    : "DRAG TO CUT   /   SWIPE ON THE PALE GLINT TO PARRY   /   SHIFT DODGE RED ATTACKS   /   RELEASE TO LOOK";
            for (int i = 0; i < _weaponSlots.Length; i++)
                _weaponSlots[i].color = Armory.All[i] == hero.Weapon ? Palette.RoofRedDark : Palette.WithAlpha(Palette.UiPanelElevated, 0.80f);

            var foe = GameLoop.Instance != null ? GameLoop.Instance.Duelist as Duelist3D : null;
            if (_foeBar.activeSelf != (foe != null)) _foeBar.SetActive(foe != null);
            if (foe != null)
            {
                _foeName.text = foe.Stunned ? foe.Title + "    /    STUNNED"
                    : hero.Frozen && hero.Snared == foe.transform ? foe.Title + "    /    FROZEN"
                    : foe.Slowed ? foe.Title + "    /    SLOWED" : foe.Title;
                if (hero.Fire.IsBurning(foe)) _foeName.text += "    /    BURNING";
                Slide(_foeHealthFill, foe.HealthFraction);
                Slide(_foeGuardFill, foe.GuardFraction);
                _foeGuardFill.color = foe.GuardBroken ? Palette.SlashHeavyEdge : Palette.UiAccent;
            }
            float left = _calloutUntil - Time.unscaledTime;
            _callout.color = Palette.WithAlpha(_calloutColor, Mathf.Clamp01(left * 3f));
            _callout.rectTransform.localScale = Vector3.one * (1f + 0.25f * Mathf.Clamp01((left - 0.75f) * 6f));
            RefreshDistrictHud(hero.transform.position, _foeBar.activeSelf);
        }

        void RefreshDistrictHud(Vector3 heroPos, bool inDuel)
        {
            if (_compassBar != null && _compassBar.activeSelf == inDuel)
                _compassBar.SetActive(!inDuel);

            var (district, subtitle) = GetDistrict(heroPos);
            if (district != _currentDistrict)
            {
                bool first = string.IsNullOrEmpty(_currentDistrict);
                _currentDistrict = district;
                if (!first || !inDuel)
                {
                    if (_districtToastTitle != null) _districtToastTitle.text = district;
                    if (_districtToastSub != null) _districtToastSub.text = subtitle;
                    _districtToastAge = 0f;
                }
            }

            if (_compassText != null)
            {
                var cam = Camera.main;
                string dir = cam != null ? CompassHeading(cam.transform.eulerAngles.y) : "N";
                _compassText.text = $"{dir}  ·  {district}";
            }

            if (_districtToastGroup != null)
            {
                if (_districtToastAge < 3.0f)
                {
                    _districtToastAge += Time.unscaledDeltaTime;
                    float a = 0f;
                    if (_districtToastAge < 0.35f) a = _districtToastAge / 0.35f;
                    else if (_districtToastAge < 2.35f) a = 1f;
                    else if (_districtToastAge < 2.95f) a = 1f - (_districtToastAge - 2.35f) / 0.6f;
                    _districtToastGroup.alpha = inDuel ? 0f : Mathf.Clamp01(a);
                }
                else
                {
                    _districtToastGroup.alpha = 0f;
                }
            }
        }

        static string CompassHeading(float yawDeg)
        {
            string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int idx = Mathf.RoundToInt(Mathf.Repeat(yawDeg, 360f) / 45f) % 8;
            return dirs[idx];
        }

        public static (string name, string subtitle) GetDistrict(Vector3 pos) => TownLife.WardAt(pos) switch
        {
            "plaza" => ("CRIMSON PLAZA", "CENTRAL DUEL COURT"),
            "market" => ("MAPLE GRAND BAZAAR", "WEST MARKET QUARTER"),
            "craft" => ("MARTIAL DOJO QUARTER", "EAST GARRISON & FORGE"),
            "shrine" => ("GRAND SHRINE TERRACE", "NORTH PAGODA PRECINCT"),
            "canal" => ("CANAL QUARTER", "BRIDGES & WATERFRONT"),
            "garden" => ("TEAHOUSE GARDENS", "SOUTH PROMENADE"),
            _ => ("OLD TOWN LANES", "RESIDENTIAL QUARTER")
        };

        static void Slide(Image bar, float target) => bar.fillAmount = Mathf.Lerp(bar.fillAmount, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));

        void OnMoment(CombatMoment moment, Vector3 pos)
        {
            switch (moment)
            {
                case CombatMoment.Parry: Call("PARRY", Palette.LanternCore, 0.52f); break;
                case CombatMoment.Peril: Call("DODGE", Palette.RoofRedLight); break;
                case CombatMoment.GuardBreak:
                    var foe = GameLoop.Instance.Duelist;
                    bool theirs = foe != null && foe.GuardFraction <= 0f;
                    Call(theirs ? "GUARD BROKEN  ·  HEAVY TO FINISH" : "GUARD BROKEN", Palette.UiAccent);
                    break;
                case CombatMoment.HeroFell: Call("YOU FELL", Palette.RoofRedLight, 2.2f); break;
                case CombatMoment.DuelistFell: Call("DUEL WON", Palette.UiAccent, 2.4f); break;
            }
        }

        void Call(string text, Color color, float seconds = 0.9f)
        {
            _callout.text = text;
            _calloutColor = color;
            _calloutUntil = Time.unscaledTime + seconds;
        }

        void OnStateChanged(RunState state)
        {
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(TransitionToState(state));
        }

        IEnumerator TransitionToState(RunState state)
        {
            yield return Ease.Tween(0.15f, t => SetFadeAlpha(t), Ease.OutCubic, unscaled: true);
            ApplyStateImmediate(state);
            yield return Ease.Tween(0.15f, t => SetFadeAlpha(1f - t), Ease.OutCubic, unscaled: true);
            SetFadeAlpha(0f);
        }

        void SetFadeAlpha(float a)
        {
            if (_fadeOverlay == null) return;
            _fadeOverlay.color = Palette.WithAlpha(Palette.ShadowDark, a);
            _fadeOverlay.raycastTarget = a > 0.05f;
        }

        void ApplyStateImmediate(RunState state)
        {
            if (_titlePanel != null) _titlePanel.SetActive(state == RunState.Ready);
            if (_hudPanel != null) _hudPanel.SetActive(state == RunState.Running);
            if (_pausePanel != null) _pausePanel.SetActive(state == RunState.Paused);
            RefreshHudNumbers();
        }

        void OnScoreChanged(int totalDamage) => RefreshHudNumbers();

        void OnDummyHit(Vector3 pos, int damage, bool isHeavy, int combo)
        {
            _targetBarFill = Mathf.Clamp01(combo / 10f);
            RefreshHudNumbers();
        }

        void RefreshHudNumbers()
        {
            if (GameLoop.Instance == null) return;
            if (_comboText != null) _comboText.text = $"COMBO  x{GameLoop.Instance.ComboCount}";
            if (_damageText != null) _damageText.text = $"DAMAGE  {GameLoop.Instance.TotalDamage}";
            if (_lastHitText != null) _lastHitText.text = GameLoop.Instance.LastHitDamage > 0 ? $"LAST HIT  {GameLoop.Instance.LastHitDamage}" : "RONIN WAITS BY THE GATE";
            if (GameLoop.Instance.ComboCount == 0) _targetBarFill = 0f;
        }

        void BuildUiHierarchy()
        {
            var canvas = GetComponent<Canvas>();
            if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 1.5f;
            canvas.sortingOrder = 100;

            var scaler = GetComponent<CanvasScaler>();
            if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            if (GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();

            // Safe-area root for all HUD & menu content
            var safeGo = CreateRect("SafeAreaRoot", transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _safeAreaFitter = safeGo.AddComponent<SafeAreaFitter>();

            BuildTitlePanel(safeGo.transform);
            BuildHudPanel(safeGo.transform);
            BuildPausePanel(safeGo.transform);

            // Full-bleed fade overlay OUTSIDE SafeAreaRoot
            var fadeGo = CreateRect("FadeOverlay", transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _fadeOverlay = fadeGo.AddComponent<Image>();
            _fadeOverlay.sprite = SpriteFactory.UiBox;
            _fadeOverlay.color = Palette.WithAlpha(Palette.ShadowDark, 0f);
            _fadeOverlay.raycastTarget = false;
        }

        void BuildTitlePanel(Transform parent)
        {
            _titlePanel = CreateRect("TitlePanel", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var scrim = CreateRect("TitleScrim", _titlePanel.transform, new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.64f), Vector2.zero, new Vector2(960f, 185f));
            var scrimImg = scrim.AddComponent<Image>();
            scrimImg.sprite = SpriteFactory.UiBox;
            scrimImg.type = Image.Type.Sliced;
            scrimImg.color = Palette.WithAlpha(Palette.UiPanel, 0.82f);
            scrimImg.raycastTarget = false;

            var titleTmp = CreateText("GameTitle", scrim.transform, "CRIMSON COURTYARD", 58, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Center);
            var titleRect = titleTmp.rectTransform;
            titleRect.anchorMin = Vector2.zero; titleRect.anchorMax = Vector2.one;
            titleRect.offsetMin = new Vector2(20, 62); titleRect.offsetMax = new Vector2(-20, -14);

            var subTmp = CreateText("GameSubtitle", scrim.transform, "FOUR WEAPONS  ·  ONE DUELIST", 22, FontStyles.Bold, Palette.UiTextSecondary, TextAlignmentOptions.Center);
            subTmp.characterSpacing = 6f;
            var subRect = subTmp.rectTransform;
            subRect.anchorMin = Vector2.zero; subRect.anchorMax = Vector2.one;
            subRect.offsetMin = new Vector2(20, 14); subRect.offsetMax = new Vector2(-20, -118);

            var startBtn = CreateStyledButton("StartButton", _titlePanel.transform, "TAP OR PRESS START", new Vector2(0.5f, 0.25f), new Vector2(440f, 76f), Palette.RoofRedDark, Palette.UiTextPrimary);
            _titlePrompt = startBtn.GetComponentInChildren<TextMeshProUGUI>();
            _titlePrompt.characterSpacing = 4f;
            startBtn.onClick.AddListener(() =>
            {
                AudioSynthManager.Instance?.PlayUiClick();
                GameLoop.Instance?.StartRun();
            });
        }

        void BuildHudPanel(Transform parent)
        {
            _hudPanel = CreateRect("HudPanel", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            _strikeHint = CreateText("StrikeHint", parent, "", 22, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Center);
            var hint = _strikeHint.rectTransform;
            hint.anchorMin = hint.anchorMax = new Vector2(.5f, 0f);
            hint.anchoredPosition = new Vector2(0f, 115f);
            hint.sizeDelta = new Vector2(800f, 44f);
            _strikeHint.outlineWidth = .24f;
            _strikeHint.outlineColor = Palette.UiStrikeOutline;
            _strikeHint.gameObject.SetActive(false);
            _hudVisibility = _hudPanel.AddComponent<CanvasGroup>();
            BuildVitals(_hudPanel.transform);

            // Combat readout card under the top-right buttons
            var statsCard = CreateRect("StatsCard", _hudPanel.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-166f, -192f), new Vector2(266f, 132f));
            var cardImg = statsCard.AddComponent<Image>();
            cardImg.sprite = SpriteFactory.UiBox;
            cardImg.type = Image.Type.Sliced;
            cardImg.color = Palette.WithAlpha(Palette.UiPanel, 0.86f);
            cardImg.raycastTarget = false;

            _comboText = CreateText("ComboText", statsCard.transform, "COMBO  x0", 30, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Left);
            SetAnchored(_comboText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -46f), new Vector2(-20f, -10f));

            _damageText = CreateText("DamageText", statsCard.transform, "DAMAGE  0", 22, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Left);
            SetAnchored(_damageText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -78f), new Vector2(-20f, -48f));

            _lastHitText = CreateText("LastHitText", statsCard.transform, "RONIN WAITS BY THE GATE", 16, FontStyles.Normal, Palette.UiTextSecondary, TextAlignmentOptions.Left);
            SetAnchored(_lastHitText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -104f), new Vector2(-20f, -80f));

            // Animated combo fill bar
            var barBg = CreateRect("ComboBarBg", statsCard.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 14f), new Vector2(-40f, 10f));
            var barBgImg = barBg.AddComponent<Image>();
            barBgImg.sprite = SpriteFactory.UiBox;
            barBgImg.color = Palette.BuildingShadow;
            barBgImg.raycastTarget = false;

            var barFillGo = CreateRect("ComboBarFill", barBg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _comboBarFill = barFillGo.AddComponent<Image>();
            _comboBarFill.sprite = SpriteFactory.UiBox;
            _comboBarFill.type = Image.Type.Filled;
            _comboBarFill.fillMethod = Image.FillMethod.Horizontal;
            _comboBarFill.fillAmount = 0f;
            _comboBarFill.color = Palette.SlashHeavyCore;
            _comboBarFill.raycastTarget = false;

            // Bottom-center controls legend (never overlaps top-left stats or top-right buttons)
            var controlsBar = CreateRect("ControlsLegend", _hudPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(1740f, 40f));
            var cbImg = controlsBar.AddComponent<Image>();
            cbImg.sprite = SpriteFactory.UiBox;
            cbImg.type = Image.Type.Sliced;
            cbImg.color = Palette.WithAlpha(Palette.UiPanel, 0.78f);
            cbImg.raycastTarget = false;

            _legend = CreateText("LegendText", controlsBar.transform, "", 16, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Center);
            _legend.enableAutoSizing = true;
            _legend.fontSizeMin = 12;
            _legend.fontSizeMax = 16;
            _legend.rectTransform.anchorMin = Vector2.zero; _legend.rectTransform.anchorMax = Vector2.one;
            _legend.rectTransform.offsetMin = Vector2.zero; _legend.rectTransform.offsetMax = Vector2.zero;

            // Top-right Reset + Pause buttons (always visible on desktop & mobile)
            var resetBtn = CreateStyledButton("ResetButton", _hudPanel.transform, "RESET", new Vector2(1f, 1f), new Vector2(126f, 52f), Palette.UiPanelElevated, Palette.UiTextPrimary);
            resetBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(-236f, -82f);
            resetBtn.onClick.AddListener(() =>
            {
                AudioSynthManager.Instance?.PlayUiClick();
                GameLoop.Instance?.ResetSandboxStats();
            });

            _pauseButton = CreateStyledButton("PauseButton", _hudPanel.transform, "PAUSE", new Vector2(1f, 1f), new Vector2(126f, 52f), Palette.UiPanelElevated, Palette.UiAccent);
            _pauseButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-96f, -82f);
            _pauseButton.onClick.AddListener(() =>
            {
                AudioSynthManager.Instance?.PlayUiClick();
                GameLoop.Instance?.TogglePause();
            });

            // Mobile Touch Controls (hidden on desktop unless ShowTouchControls is toggled)
            BuildTouchControls(_hudPanel.transform);
        }

        void BuildVitals(Transform parent)
        {
            var card = CreatePanel("VitalsCard", parent, new Vector2(0f, 1f), new Vector2(256f, -138f), new Vector2(432f, 164f), Palette.WithAlpha(Palette.UiPanel, 0.86f));
            _healthFill = CreateBar("Health", card, new Vector2(0f, 58f), new Vector2(396f, 20f), Palette.RoofRedLight);
            _guardFill = CreateBar("Guard", card, new Vector2(0f, 36f), new Vector2(396f, 10f), Palette.RoofTealLight);
            _emberFill = CreateBar("Ember", card, new Vector2(-88f, 14f), new Vector2(220f, 14f), Palette.SlashHeavyCore);
            _artText = CreateText("ArtText", card, "", 15, FontStyles.Bold, Palette.UiTextSecondary, TextAlignmentOptions.Right);
            Place(_artText.rectTransform, new Vector2(118f, 14f), new Vector2(160f, 22f));
            var skills = CreatePanel("Elements", parent, new Vector2(0f, 1f), new Vector2(256f, -244f),
                new Vector2(432f, 42f), Palette.WithAlpha(Palette.UiPanel, .88f));
            _nature = CreateText("Nature", skills, "", 16, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Left);
            Place(_nature.rectTransform, new Vector2(-102f, 0f), new Vector2(192f, 28f));
            _support = CreateText("Support", skills, "", 16, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Right);
            Place(_support.rectTransform, new Vector2(95f, 0f), new Vector2(206f, 28f));
            _vault = CreateText("Ultimate", card, "", 15, FontStyles.Bold, Palette.LanternCore, TextAlignmentOptions.Right);
            Place(_vault.rectTransform, new Vector2(96f, -12f), new Vector2(202f, 22f));
            _flaskText = CreateText("FlaskText", card, "", 16, FontStyles.Bold, Palette.RoofTealLight, TextAlignmentOptions.Left);
            Place(_flaskText.rectTransform, new Vector2(-98f, -12f), new Vector2(200f, 22f));
            for (int i = 0; i < _weaponSlots.Length; i++)
            {
                int slot = i;
                var btn = CreateStyledButton("WeaponSlot" + (i + 1), card, (i + 1) + "  " + Armory.All[i].Name, new Vector2(0.5f, 0.5f), new Vector2(96f, 40f), Palette.UiPanelElevated, Palette.UiTextPrimary);
                btn.GetComponent<RectTransform>().anchoredPosition = new Vector2(-150f + i * 100f, -50f);
                var label = btn.GetComponentInChildren<TextMeshProUGUI>();
                label.fontSize = 12;
                btn.navigation = new Navigation { mode = Navigation.Mode.None }; // Space must never press a weapon slot
                btn.onClick.AddListener(() => PlayerController3D.Hero?.SelectWeapon(slot));
                _weaponSlots[i] = btn.GetComponent<Image>();
            }

            _foeBar = CreatePanel("DuelistBar", parent, new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(680f, 78f), Palette.WithAlpha(Palette.UiPanel, 0.80f)).gameObject;
            _foeName = CreateText("DuelistName", _foeBar.transform, "", 20, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Center);
            Place(_foeName.rectTransform, new Vector2(0f, 20f), new Vector2(640f, 26f));
            _foeHealthFill = CreateBar("DuelistHealth", _foeBar.transform, new Vector2(0f, -6f), new Vector2(640f, 16f), Palette.RoofRedLight);
            _foeGuardFill = CreateBar("DuelistGuard", _foeBar.transform, new Vector2(0f, -24f), new Vector2(640f, 9f), Palette.UiAccent);
            _foeBar.SetActive(false);

            _callout = CreateText("Callout", parent, "", 30, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Center);
            _callout.characterSpacing = 6f;
            Place(_callout.rectTransform, new Vector2(0f, 250f), new Vector2(1100f, 60f));

            // Top-center Compass & District Bar (hides automatically during duels)
            _compassBar = CreatePanel("CompassBar", parent, new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(460f, 34f), Palette.WithAlpha(Palette.UiPanel, 0.78f)).gameObject;
            _compassText = CreateText("CompassText", _compassBar.transform, "N  ·  CRIMSON PLAZA", 16, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Center);
            _compassText.characterSpacing = 3f;
            _compassText.rectTransform.anchorMin = Vector2.zero; _compassText.rectTransform.anchorMax = Vector2.one;
            _compassText.rectTransform.offsetMin = Vector2.zero; _compassText.rectTransform.offsetMax = Vector2.zero;

            // Sleek District Arrival Toast
            var toastPanel = CreatePanel("DistrictToast", parent, new Vector2(0.5f, 1f), new Vector2(0f, -135f), new Vector2(620f, 84f), Palette.WithAlpha(Palette.UiPanel, 0.84f));
            _districtToastGroup = toastPanel.gameObject.AddComponent<CanvasGroup>();
            _districtToastGroup.alpha = 0f;
            _districtToastGroup.blocksRaycasts = false;
            _districtToastGroup.interactable = false;
            _districtToastTitle = CreateText("DistrictTitle", toastPanel, "CRIMSON PLAZA", 32, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Center);
            _districtToastTitle.characterSpacing = 5f;
            Place(_districtToastTitle.rectTransform, new Vector2(0f, 14f), new Vector2(580f, 40f));
            _districtToastSub = CreateText("DistrictSubtitle", toastPanel, "CENTRAL DUEL COURT", 14, FontStyles.Bold, Palette.UiTextSecondary, TextAlignmentOptions.Center);
            _districtToastSub.characterSpacing = 4f;
            Place(_districtToastSub.rectTransform, new Vector2(0f, -19f), new Vector2(580f, 22f));

            _lockMark = new GameObject("LockMark").AddComponent<SpriteRenderer>();
            _lockMark.sprite = SpriteFactory.UiBox;
            _lockMark.color = Palette.UiTextPrimary;
            _lockMark.sortingOrder = 28;
            _lockMark.transform.localScale = Vector3.one * (0.11f / Mathf.Max(0.01f, _lockMark.sprite.bounds.size.x));
            _lockMark.enabled = false;
        }

        static Transform CreatePanel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var img = CreateRect(name, parent, anchor, anchor, pos, size).AddComponent<Image>();
            img.sprite = SpriteFactory.UiBox;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img.transform;
        }

        static Image CreateBar(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
        {
            var back = CreatePanel(name + "Back", parent, new Vector2(0.5f, 0.5f), pos, size, Palette.BuildingShadow);
            var fill = CreateRect(name + "Fill", back, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-4f, -4f)).AddComponent<Image>();
            fill.sprite = SpriteFactory.UiBox;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.color = color;
            fill.raycastTarget = false;
            return fill;
        }

        static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        void BuildTouchControls(Transform parent)
        {
            _touchRoot = CreateRect("TouchControlsRoot", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Keep inactive while adding OnScreenControl components so controlPath is set before OnEnable
            _touchRoot.SetActive(false);

            // Left OnScreenStick bound to <Gamepad>/leftStick
            var stickBase = CreateRect("MoveStickBase", _touchRoot.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(160f, 150f), new Vector2(160f, 160f));
            var sbImg = stickBase.AddComponent<Image>();
            sbImg.sprite = SpriteFactory.UiCircle;
            sbImg.color = Palette.WithAlpha(Palette.UiPanel, 0.55f);
            sbImg.raycastTarget = false;

            var stickKnob = CreateRect("MoveStickKnob", stickBase.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(76f, 76f));
            var skImg = stickKnob.AddComponent<Image>();
            skImg.sprite = SpriteFactory.UiCircle;
            skImg.color = Palette.WithAlpha(Palette.UiTextPrimary, 0.85f);
            var stick = stickKnob.AddComponent<OnScreenStick>();
            stick.movementRange = 55f;
            stick.controlPath = "<Gamepad>/leftStick";

            // Right OnScreenButtons for Jump, Roll, Light, Heavy
            CreateTouchActionButton("TouchJump", _touchRoot.transform, "JUMP", new Vector2(-120f, 120f), "<Gamepad>/buttonSouth", Palette.RoofTealDark);
            CreateTouchActionButton("TouchRoll", _touchRoot.transform, "ROLL", new Vector2(-240f, 120f), "<Gamepad>/leftStickPress", Palette.RoofBlueDark);
            CreateTouchActionButton("TouchLight", _touchRoot.transform, "LIGHT", new Vector2(-120f, 235f), "<Gamepad>/buttonWest", Palette.UiAccent);
            CreateTouchActionButton("TouchHeavy", _touchRoot.transform, "HEAVY", new Vector2(-240f, 235f), "<Gamepad>/buttonNorth", Palette.RoofRedDark);

            CreateTouchActionButton("TouchGuard", _touchRoot.transform, "GUARD", new Vector2(-360f, 120f), "<Gamepad>/leftShoulder", Palette.RoofTealDark);
            CreateTouchActionButton("TouchArt", _touchRoot.transform, "ART", new Vector2(-360f, 235f), "<Gamepad>/rightShoulder", Palette.SlashHeavyCore);
            CreateTouchActionButton("TouchLock", _touchRoot.transform, "LOCK", new Vector2(-120f, 350f), "<Gamepad>/rightStickPress", Palette.UiPanelElevated);
            CreateTouchActionButton("TouchHeal", _touchRoot.transform, "HEAL", new Vector2(-240f, 350f), "<Gamepad>/dpad/up", Palette.UiPanelElevated);

            _touchRoot.SetActive(ShowTouchControls);
        }

        void CreateTouchActionButton(string name, Transform parent, string label, Vector2 pos, string controlPath, Color tint)
        {
            var go = CreateRect(name, parent, new Vector2(1f, 0f), new Vector2(1f, 0f), pos, new Vector2(96f, 96f));
            var img = go.AddComponent<Image>();
            img.sprite = SpriteFactory.UiCircle;
            img.color = Palette.WithAlpha(tint, 0.85f);
            go.AddComponent<Button>();
            var btn = go.AddComponent<OnScreenButton>();
            btn.controlPath = controlPath;

            var t = CreateText(name + "Label", go.transform, label, 18, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Center);
            t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = Vector2.zero; t.rectTransform.offsetMax = Vector2.zero;
        }

        void BuildPausePanel(Transform parent)
        {
            _pausePanel = CreateRect("PausePanel", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var dim = CreateRect("PauseDim", _pausePanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var dimImg = dim.AddComponent<Image>();
            dimImg.sprite = SpriteFactory.UiBox;
            dimImg.color = Palette.WithAlpha(Palette.ShadowDark, 0.72f);

            var card = CreateRect("PauseCard", _pausePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(540f, 520f));
            var cardImg = card.AddComponent<Image>();
            cardImg.sprite = SpriteFactory.UiBox;
            cardImg.type = Image.Type.Sliced;
            cardImg.color = Palette.UiPanel;

            var hdr = CreateText("PauseHeader", card.transform, "PAUSED", 42, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Center);
            SetAnchored(hdr.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -84f), new Vector2(-20f, -20f));

            // Music & SFX Sliders
            CreateVolumeSlider(card.transform, "MUSIC", new Vector2(0f, 95f), AudioSynthManager.MusicVolume, AudioSynthManager.SetMusicVolume);
            CreateVolumeSlider(card.transform, "SFX", new Vector2(0f, 25f), AudioSynthManager.SfxVolume, AudioSynthManager.SetSfxVolume);

            var resumeBtn = CreateStyledButton("ResumeButton", card.transform, "RESUME", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.RoofTealDark, Palette.UiTextPrimary);
            resumeBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -65f);
            resumeBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.ResumeRun(); });

            var restartBtn = CreateStyledButton("RestartButton", card.transform, "RELOAD SANDBOX", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.UiPanelElevated, Palette.UiTextPrimary);
            restartBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -135f);
            restartBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.RestartRun(); });

            var titleBtn = CreateStyledButton("TitleButton", card.transform, "TITLE SCREEN", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.RoofRedDark, Palette.UiTextPrimary);
            titleBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -205f);
            titleBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.ReturnToTitle(); });
        }

        void CreateVolumeSlider(Transform parent, string label, Vector2 centerPos, float initial, UnityEngine.Events.UnityAction<float> onChange)
        {
            var row = CreateRect(label + "SliderRow", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), centerPos, new Vector2(400f, 44f));
            var txt = CreateText(label + "Label", row.transform, label, 20, FontStyles.Bold, Palette.UiTextSecondary, TextAlignmentOptions.Left);
            SetAnchored(txt.rectTransform, new Vector2(0f, 0f), new Vector2(0.32f, 1f), Vector2.zero, Vector2.zero);

            var sliderGo = CreateRect(label + "Slider", row.transform, new Vector2(0.35f, 0.25f), new Vector2(1f, 0.75f), Vector2.zero, Vector2.zero);
            var bg = sliderGo.AddComponent<Image>();
            bg.sprite = SpriteFactory.UiBox;
            bg.color = Palette.BuildingShadow;

            var fillArea = CreateRect("FillArea", sliderGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var fillGo = CreateRect("Fill", fillArea.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = SpriteFactory.UiBox;
            fillImg.color = Palette.UiAccent;

            var handleGo = CreateRect("Handle", sliderGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 34f));
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.sprite = SpriteFactory.UiCircle;
            handleImg.color = Palette.UiTextPrimary;

            var slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fillGo.GetComponent<RectTransform>();
            slider.handleRect = handleGo.GetComponent<RectTransform>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = initial;
            slider.onValueChanged.AddListener(onChange);
        }

        static Button CreateStyledButton(string name, Transform parent, string label, Vector2 anchor, Vector2 size, Color bgColor, Color textColor)
        {
            var go = CreateRect(name, parent, anchor, anchor, Vector2.zero, size);
            var img = go.AddComponent<Image>();
            img.sprite = SpriteFactory.UiBox;
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Palette.SpriteNeutral;
            colors.highlightedColor = Palette.BuildingTrim;
            colors.pressedColor = Palette.UiBorder;
            btn.colors = colors;

            var txt = CreateText(name + "Text", go.transform, label, 22, FontStyles.Bold, textColor, TextAlignmentOptions.Center);
            txt.rectTransform.anchorMin = Vector2.zero; txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = Vector2.zero; txt.rectTransform.offsetMax = Vector2.zero;
            txt.raycastTarget = false;
            return btn;
        }

        static GameObject CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return go;
        }

        static void SetAnchored(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        static TextMeshProUGUI CreateText(string name, Transform parent, string content, float fontSize, FontStyles style, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
