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
        GameObject _resultPanel, _resetButton;
        TextMeshProUGUI _resultTitle, _resultText, _restartLabel;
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
        TextMeshProUGUI _flaskText, _artText, _foeName, _callout;
        GameObject _foeBar, _foeMarks, _nightRow, _choicePanel;
        readonly Image[] _moons = new Image[7];
        readonly Button[] _gifts = new Button[3];
        readonly TextMeshProUGUI[] _giftNames = new TextMeshProUGUI[3], _giftTexts = new TextMeshProUGUI[3];
        readonly Image[] _giftBands = new Image[3];
        TextMeshProUGUI _choiceTitle, _choiceOwned, _pauseOwned;
        float _choiceOpenAt;
        readonly Image[] _weaponSlots = new Image[Armory.All.Length];
        SpriteRenderer _lockMark;
        float _calloutUntil;
        Color _calloutColor;

        GameObject _compassBar;
        TextMeshProUGUI _compassText;
        CanvasGroup _districtToastGroup;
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
                if (SiegeDirector.Instance != null) SiegeDirector.Instance.Announced += OnAnnounced;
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
            if (SiegeDirector.Instance != null) SiegeDirector.Instance.Announced -= OnAnnounced;
            if (Instance == this) Instance = null;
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
            RefreshChoice();
        }

        void RefreshVitals()
        {
            var hero = PlayerController3D.Hero;
            bool live = hero != null && _hudPanel != null && _hudPanel.activeSelf;
            Transform mark = live ? hero.LockTarget : null;
            if (_lockMark != null)
            {
                _lockMark.enabled = mark != null;
                var cam = Camera.main;
                if (mark != null && cam != null)
                {
                    _lockMark.transform.position = Vector3.MoveTowards(mark.position + Vector3.up * 1.25f, cam.transform.position, 0.8f);
                    _lockMark.transform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, 45f);
                }
            }
            if (!live) return;

            Slide(_healthFill, hero.HealthFraction);
            Slide(_guardFill, hero.GuardFraction);
            Slide(_emberFill, hero.EmberFraction);
            _emberFill.color = hero.EmberFraction >= hero.ArtCostFraction ? Palette.SlashHeavyCore : Palette.RoofGoldDark;
            _flaskText.text = $"FLASKS  {hero.Flasks}";
            _artText.text = hero.Weapon.ArtName;
            for (int i = 0; i < _weaponSlots.Length; i++)
                _weaponSlots[i].color = Armory.All[i] == hero.Weapon ? Palette.RoofRedDark : Palette.WithAlpha(Palette.UiPanelElevated, 0.80f);

            var foe = GameLoop.Instance != null ? GameLoop.Instance.Duelist as Duelist3D : null;
            var boss = SiegeDirector.Instance != null ? SiegeDirector.Instance.Boss : null;
            bool named = foe != null || boss != null;
            if (_foeBar.activeSelf != named) _foeBar.SetActive(named);
            if (foe != null)
            {
                _foeName.text = foe.Title;
                _foeMarks.SetActive(false);
                Slide(_foeHealthFill, foe.HealthFraction);
                Slide(_foeGuardFill, foe.GuardFraction);
                _foeGuardFill.color = foe.GuardBroken ? Palette.SlashHeavyEdge : Palette.UiAccent;
            }
            else if (boss != null)
            {
                _foeName.text = boss.Kind.Name;
                _foeMarks.SetActive(boss is FoxDragon);
                Slide(_foeHealthFill, boss.HealthFraction);
                Slide(_foeGuardFill, boss.GuardFraction);
                _foeGuardFill.color = boss.GuardBroken ? Palette.SlashHeavyEdge : Palette.UiAccent;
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

            if (GameLoop.Instance.Siege) RefreshSiege();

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

        void RefreshSiege()
        {
            var siege = SiegeDirector.Instance;
            bool night = siege.Phase == SiegePhase.Night;
            for (int i = 0; i < _moons.Length; i++)
            {
                bool dark = siege.Phase == SiegePhase.Night || siege.Phase == SiegePhase.Dusk, past = i + 1 < siege.Night || i + 1 == siege.Night && siege.Phase == SiegePhase.Dawn, now = i + 1 == siege.Night && !past;
                _moons[i].color = past ? Palette.LanternCore : now && dark ? Color.Lerp(Palette.RoofRedDark, Palette.SlashHeavyCore, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)) : now ? Palette.UiTextSecondary : Palette.WithAlpha(Palette.UiTextSecondary, 0.22f);
                _moons[i].rectTransform.localScale = Vector3.one * (now ? 1.3f : 1f);
            }
            _comboText.text = siege.Phase == SiegePhase.Day ? $"DAY {siege.Night}" : $"NIGHT {siege.Night}";
            int left = Mathf.CeilToInt(siege.SecondsToDusk);
            _damageText.text = night ? $"DEMONS LEFT  {siege.DemonsLeft}" : siege.Phase == SiegePhase.Day ? $"DUSK IN  {left / 60}:{left % 60:00}" : "";
            _lastHitText.text = night ? $"WAVE {siege.Wave} OF {siege.Waves}" : siege.Phase == SiegePhase.Day ? "PRESS N TO BRING THE NIGHT" : "";
            if (siege.Night != siege.LastNight) return;
            if (siege.Phase == SiegePhase.Day) _lastHitText.text = $"OFFERINGS  {siege.Offerings.Found} OF {siege.Offerings.Count}\nN BRINGS THE NIGHT";
            else if (night && siege.Boss is FoxDragon dragon)
            {
                _damageText.text = $"STAGE {dragon.Stage} OF {FoxDragon.Stages}";
                Vector3 way = dragon.transform.position - PlayerController3D.Hero.transform.position;
                _lastHitText.text = dragon.Waiting.HasValue ? $"FOLLOW HER  ·  {way.magnitude:0} M {CompassHeading(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg)}" : "STRIKE WHEN SHE CATCHES HER BREATH";
            }
            else if (night) { _damageText.text = ""; _lastHitText.text = ""; }
        }

        void OnAnnounced(string text, float seconds) => Call(text, Palette.UiAccent, seconds);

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
                case CombatMoment.Peril: Call("DODGE", Palette.RoofRedLight); break;
                case CombatMoment.GuardBreak:
                    var foe = GameLoop.Instance.Duelist;
                    bool theirs = GameLoop.Instance.Siege ? PlayerController3D.Hero.GuardFraction > 0f : foe != null && foe.GuardFraction <= 0f;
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
            bool siege = GameLoop.Instance != null && GameLoop.Instance.Siege;
            _resetButton.SetActive(!siege);
            _nightRow.SetActive(siege);
            _choicePanel.SetActive(state == RunState.Choosing);
            if (state == RunState.Choosing) ShowChoice();
            _pauseOwned.text = siege ? OwnedBlessings() : "";
            _restartLabel.text = siege ? "START OVER" : "RELOAD SANDBOX";
            _resultPanel.SetActive(state == RunState.Won || state == RunState.Lost);
            if (_resultPanel.activeSelf) ShowResult(state == RunState.Won);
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
            if (GameLoop.Instance == null || GameLoop.Instance.Siege) return; // RefreshSiege writes the card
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
            BuildResultPanel(safeGo.transform);
            BuildChoicePanel(safeGo.transform);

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

            var siegeBtn = CreateStyledButton("SevenNightsButton", _titlePanel.transform, "SEVEN NIGHTS", new Vector2(0.5f, 0.25f), new Vector2(440f, 76f), Palette.UiPanelElevated, Palette.UiAccent);
            siegeBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -96f);
            siegeBtn.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 4f;
            siegeBtn.onClick.AddListener(() =>
            {
                AudioSynthManager.Instance?.PlayUiClick();
                GameLoop.Instance?.StartRun(siege: true, resume: SiegeSave.HasRun);
            });

            if (!SiegeSave.TryLoad(out var saved)) return;
            siegeBtn.GetComponentInChildren<TextMeshProUGUI>().text = $"CONTINUE  ·  DAY {saved.day}";
            var newBtn = CreateStyledButton("NewRunButton", _titlePanel.transform, "NEW SEVEN NIGHTS", new Vector2(0.5f, 0.25f), new Vector2(440f, 52f), Palette.UiPanel, Palette.UiTextSecondary);
            newBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -170f);
            newBtn.onClick.AddListener(() =>
            {
                AudioSynthManager.Instance?.PlayUiClick();
                GameLoop.Instance?.StartRun(siege: true);
            });
        }

        void BuildHudPanel(Transform parent)
        {
            _hudPanel = CreateRect("HudPanel", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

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

            // Seven Nights: one moon for each night, gold once it is behind you
            _nightRow = CreatePanel("NightRow", _hudPanel.transform, new Vector2(1f, 1f), new Vector2(-166f, -286f), new Vector2(266f, 40f), Palette.WithAlpha(Palette.UiPanel, 0.86f)).gameObject;
            for (int i = 0; i < _moons.Length; i++)
            {
                _moons[i] = CreateRect("Moon" + (i + 1), _nightRow.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - 3) * 34f, 0f), new Vector2(18f, 18f)).AddComponent<Image>();
                _moons[i].sprite = SpriteFactory.UiCircle;
                _moons[i].raycastTarget = false;
            }
            _nightRow.SetActive(false);

            // Bottom-center controls legend (never overlaps top-left stats or top-right buttons)
            var controlsBar = CreateRect("ControlsLegend", _hudPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(1740f, 40f));
            var cbImg = controlsBar.AddComponent<Image>();
            cbImg.sprite = SpriteFactory.UiBox;
            cbImg.type = Image.Type.Sliced;
            cbImg.color = Palette.WithAlpha(Palette.UiPanel, 0.78f);
            cbImg.raycastTarget = false;

            var legend = CreateText("LegendText", controlsBar.transform, "WASD MOVE  ·  MOUSE LOOK  ·  SPACE JUMP  ·  J / LMB LIGHT  ·  K HEAVY  ·  L / RMB GUARD/PARRY  ·  SHIFT DODGE  ·  TAB LOCK ON  ·  F ART  ·  H HEAL  ·  1-4 / Q WEAPON", 16, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Center);
            legend.rectTransform.anchorMin = Vector2.zero; legend.rectTransform.anchorMax = Vector2.one;
            legend.rectTransform.offsetMin = Vector2.zero; legend.rectTransform.offsetMax = Vector2.zero;

            // Top-right Reset + Pause buttons (always visible on desktop & mobile)
            var resetBtn = CreateStyledButton("ResetButton", _hudPanel.transform, "RESET", new Vector2(1f, 1f), new Vector2(126f, 52f), Palette.UiPanelElevated, Palette.UiTextPrimary);
            _resetButton = resetBtn.gameObject;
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
            _foeMarks = CreateRect("StageMarks", _foeBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(636f, 16f));
            for (int i = 1; i < FoxDragon.Stages; i++) // where the dragon changes
                CreatePanel("Mark" + i, _foeMarks.transform, new Vector2(i / (float)FoxDragon.Stages, 0.5f), Vector2.zero, new Vector2(4f, 20f), Palette.UiTextPrimary);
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

            _pauseOwned = CreateText("PauseBlessings", card.transform, "", 15, FontStyles.Bold, Palette.UiTextSecondary, TextAlignmentOptions.Center);
            Place(_pauseOwned.rectTransform, new Vector2(0f, 148f), new Vector2(500f, 44f));

            // Music & SFX Sliders
            CreateVolumeSlider(card.transform, "MUSIC", new Vector2(0f, 95f), AudioSynthManager.MusicVolume, AudioSynthManager.SetMusicVolume);
            CreateVolumeSlider(card.transform, "SFX", new Vector2(0f, 25f), AudioSynthManager.SfxVolume, AudioSynthManager.SetSfxVolume);

            var resumeBtn = CreateStyledButton("ResumeButton", card.transform, "RESUME", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.RoofTealDark, Palette.UiTextPrimary);
            resumeBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -65f);
            resumeBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.ResumeRun(); });

            var restartBtn = CreateStyledButton("RestartButton", card.transform, "RELOAD SANDBOX", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.UiPanelElevated, Palette.UiTextPrimary);
            _restartLabel = restartBtn.GetComponentInChildren<TextMeshProUGUI>();
            restartBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -135f);
            restartBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.RestartRun(); });

            var titleBtn = CreateStyledButton("TitleButton", card.transform, "TITLE SCREEN", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.RoofRedDark, Palette.UiTextPrimary);
            titleBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -205f);
            titleBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.ReturnToTitle(); });
        }

        /// <summary>Three blessings side by side, to choose one at dawn.</summary>
        void BuildChoicePanel(Transform parent)
        {
            _choicePanel = CreateRect("ChoicePanel", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var dim = CreateRect("ChoiceDim", _choicePanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).AddComponent<Image>();
            dim.sprite = SpriteFactory.UiBox;
            dim.color = Palette.WithAlpha(Palette.ShadowDark, 0.50f);
            _choiceTitle = CreateText("ChoiceTitle", _choicePanel.transform, "", 44, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Center);
            _choiceTitle.characterSpacing = 6f;
            Place(_choiceTitle.rectTransform, new Vector2(0f, 330f), new Vector2(1400f, 60f));
            var sub = CreateText("ChoiceSubtitle", _choicePanel.transform, "CHOOSE ONE BLESSING. IT STAYS WITH YOU UNTIL THE END", 20, FontStyles.Bold, Palette.UiTextPrimary, TextAlignmentOptions.Center);
            Place(sub.rectTransform, new Vector2(0f, 280f), new Vector2(1400f, 30f));
            for (int i = 0; i < _gifts.Length; i++)
            {
                int slot = i;
                var btn = _gifts[i] = CreateStyledButton("Blessing" + (i + 1), _choicePanel.transform, (i + 1).ToString(), new Vector2(0.5f, 0.5f), new Vector2(380f, 340f), Palette.UiPanel, Palette.UiTextSecondary);
                btn.GetComponent<RectTransform>().anchoredPosition = new Vector2((i - 1) * 420f, 50f);
                var colors = btn.colors;
                colors.selectedColor = Palette.BuildingTrim;
                colors.disabledColor = colors.normalColor; // only for the first moment, so it shouldn't look switched off
                btn.colors = colors;
                var key = btn.GetComponentInChildren<TextMeshProUGUI>();
                Place(key.rectTransform, new Vector2(0f, -140f), new Vector2(60f, 30f));
                _giftBands[i] = CreatePanel("Band", btn.transform, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(380f, 16f), Color.white).GetComponent<Image>();
                _giftNames[i] = CreateText("Name", btn.transform, "", 28, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Center);
                Place(_giftNames[i].rectTransform, new Vector2(0f, 95f), new Vector2(350f, 44f));
                _giftTexts[i] = CreateText("Text", btn.transform, "", 22, FontStyles.Normal, Palette.UiTextPrimary, TextAlignmentOptions.Center);
                Place(_giftTexts[i].rectTransform, new Vector2(0f, -15f), new Vector2(320f, 160f));
                btn.onClick.AddListener(() => Pick(slot));
            }
            _choiceOwned = CreateText("ChoiceOwned", _choicePanel.transform, "", 18, FontStyles.Bold, Palette.UiTextSecondary, TextAlignmentOptions.Center);
            Place(_choiceOwned.rectTransform, new Vector2(0f, -190f), new Vector2(1400f, 60f));
            _choicePanel.SetActive(false);
        }

        void ShowChoice()
        {
            var siege = SiegeDirector.Instance;
            int left = siege.LastNight - siege.Night + 1;
            _choiceTitle.text = left == 1 ? "ONE NIGHT REMAINS" : $"{left} NIGHTS REMAIN";
            for (int i = 0; i < _gifts.Length; i++)
            {
                bool there = i < siege.Offer.Length;
                _gifts[i].gameObject.SetActive(there);
                _gifts[i].interactable = false;
                if (!there) continue;
                _giftNames[i].text = siege.Offer[i].Name;
                _giftTexts[i].text = siege.Offer[i].Text;
                _giftBands[i].color = siege.Offer[i].Color;
            }
            _choiceOwned.text = OwnedBlessings();
            _choiceOpenAt = Time.unscaledTime + 0.6f; // a button still held from the fight must not choose
        }

        static string OwnedBlessings()
        {
            var hero = PlayerController3D.Hero;
            if (hero == null || hero.Blessings.Count == 0) return "";
            var names = new string[hero.Blessings.Count];
            for (int i = 0; i < names.Length; i++) names[i] = Blessing.Find(hero.Blessings[i]).Name;
            return "YOURS:  " + string.Join("  ·  ", names);
        }

        void RefreshChoice()
        {
            if (!_choicePanel.activeSelf || Time.unscaledTime < _choiceOpenAt) return;
            if (!_gifts[0].interactable)
            {
                foreach (var gift in _gifts) gift.interactable = true;
                if (UnityEngine.InputSystem.Gamepad.current != null) UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(_gifts[0].gameObject);
            }
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (keys == null) return;
            if (keys.digit1Key.wasPressedThisFrame) Pick(0);
            else if (keys.digit2Key.wasPressedThisFrame) Pick(1);
            else if (keys.digit3Key.wasPressedThisFrame) Pick(2);
        }

        void Pick(int slot)
        {
            var siege = SiegeDirector.Instance;
            if (GameLoop.Instance.State != RunState.Choosing || !_choicePanel.activeSelf || Time.unscaledTime < _choiceOpenAt || slot >= siege.Offer.Length) return;
            AudioSynthManager.Instance?.PlayUiClick();
            siege.Choose(siege.Offer[slot]);
        }

        /// <summary>The end of a Seven Nights run, won or lost.</summary>
        void BuildResultPanel(Transform parent)
        {
            _resultPanel = CreateRect("ResultPanel", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var dimImg = CreateRect("ResultDim", _resultPanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).AddComponent<Image>();
            dimImg.sprite = SpriteFactory.UiBox;
            dimImg.color = Palette.WithAlpha(Palette.ShadowDark, 0.62f);

            var card = CreatePanel("ResultCard", _resultPanel.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 420f), Palette.UiPanel).transform;
            _resultTitle = CreateText("ResultTitle", card, "", 46, FontStyles.Bold, Palette.UiAccent, TextAlignmentOptions.Center);
            SetAnchored(_resultTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -110f), new Vector2(-20f, -36f));
            _resultText = CreateText("ResultText", card, "", 22, FontStyles.Bold, Palette.UiTextSecondary, TextAlignmentOptions.Center);
            SetAnchored(_resultText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -190f), new Vector2(-20f, -120f));

            var againBtn = CreateStyledButton("AgainButton", card, "TRY AGAIN", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.RoofRedDark, Palette.UiTextPrimary);
            againBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -50f);
            againBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.RestartRun(); });
            var titleBtn = CreateStyledButton("ResultTitleButton", card, "TITLE SCREEN", new Vector2(0.5f, 0.5f), new Vector2(320f, 58f), Palette.UiPanelElevated, Palette.UiTextPrimary);
            titleBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -124f);
            titleBtn.onClick.AddListener(() => { AudioSynthManager.Instance?.PlayUiClick(); GameLoop.Instance?.ReturnToTitle(); });
        }

        void ShowResult(bool won)
        {
            var siege = SiegeDirector.Instance;
            _resultTitle.text = won ? "YOU SAW THE DAWN" : "THE NIGHT TOOK YOU";
            _resultTitle.color = won ? Palette.UiAccent : Palette.RoofRedLight;
            _resultText.text = (won ? $"NIGHTS SURVIVED  {siege.Night}" : $"FELL ON NIGHT {siege.Night}") + $"\nDEMONS SLAIN  {siege.Slain}   ·   BEST NIGHT  {SiegeSave.BestNight}";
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
