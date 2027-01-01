using UnityEngine;

namespace Emberstep
{
    /// <summary>Turns the scene's daylight into moonlight and back: sun, ambient light, fog and sky together.</summary>
    public class NightSky : MonoBehaviour
    {
        static readonly Color Moon = new Color(0.55f, 0.68f, 1.0f), Zenith = new Color(0.012f, 0.016f, 0.05f), MidSky = new Color(0.025f, 0.032f, 0.085f),
            Horizon = new Color(0.05f, 0.055f, 0.12f), Haze = new Color(0.03f, 0.035f, 0.075f),
            Dusk = new Color(1.0f, 0.52f, 0.34f), Gloom = new Color(0.47f, 0.37f, 0.52f);
        static readonly int Night = Shader.PropertyToID("_Night"), MoonDir = Shader.PropertyToID("_MoonDir");
        const float Moonlight = 0.06f, GloomLight = 0.62f;

        Light _sun;
        Renderer _clouds;
        MaterialPropertyBlock _cloudTint;
        Material _sky;
        Color _sunColor, _fog, _ambientSky, _ambientEquator, _ambientGround;
        Color _zenith, _mid, _horizon, _glow;
        Quaternion _sunTurn;
        Vector4 _sunDir;
        LightShadows _shadowKind;
        float _sunPower, _shadows, _fogStart, _fogEnd;

        void Awake()
        {
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) _sun = l;
            _sunColor = _sun.color; _sunPower = _sun.intensity; _shadows = _sun.shadowStrength; _shadowKind = _sun.shadows; _sunTurn = _sun.transform.rotation;
            _fog = RenderSettings.fogColor; _fogStart = RenderSettings.fogStartDistance; _fogEnd = RenderSettings.fogEndDistance;
            _ambientSky = RenderSettings.ambientSkyColor; _ambientEquator = RenderSettings.ambientEquatorColor; _ambientGround = RenderSettings.ambientGroundColor;
            _sky = new Material(RenderSettings.skybox); // a copy, so the asset keeps its daylight
            RenderSettings.skybox = _sky;
            _zenith = _sky.GetColor("_ZenithColor"); _mid = _sky.GetColor("_MidSkyColor"); _horizon = _sky.GetColor("_HorizonColor"); _glow = _sky.GetColor("_SunColor");
            _sunDir = _sky.GetVector("_SunDir");
            Shader.SetGlobalFloat(Night, 0f);
        }

        void Start()
        {
            _cloudTint = new MaterialPropertyBlock();
            var clouds = GameObject.Find("Backdrop_Clouds_Large");
            if (clouds != null) _clouds = clouds.GetComponentInChildren<Renderer>();
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat(Night, 0f); // the Editor and the next run start in daylight
            if (_sky != null) Destroy(_sky);
        }

        /// <summary>night: 0 is day, 1 is full night. passed: how much of the night is over, which moves the moon.</summary>
        public void Show(float night, float passed)
        {
            Shader.SetGlobalFloat(Night, night);
            float ember = Mathf.Sin(Mathf.PI * night); // the red light in between
            // The light changes hands in a gloom without shadows, so they never swing round in view. It must not get darker than
            // that: CourtyardToon paints shade at a fixed brightness, and a weaker light would leave shadows brighter than the ground
            bool moonlit = night > 0.6f;
            float sunLeft = Mathf.Clamp01(1f - night / 0.6f), moonUp = Mathf.InverseLerp(0.6f, 1f, night);
            Quaternion moonTurn = Quaternion.Euler(46f, Mathf.Lerp(-70f, 50f, passed), 0f);
            _sun.transform.rotation = moonlit ? moonTurn : _sunTurn;
            _sun.color = moonlit ? Color.Lerp(Gloom, Moon, moonUp) : Color.Lerp(Gloom, Color.Lerp(_sunColor, Dusk, ember * 0.7f), sunLeft);
            _sun.intensity = moonlit ? Mathf.Lerp(GloomLight, Moonlight, moonUp) : Mathf.Lerp(GloomLight, _sunPower, sunLeft);
            _sun.shadowStrength = _shadows * Mathf.Clamp01(sunLeft * 2.5f);
            _sun.shadows = moonlit ? LightShadows.None : _shadowKind; // the moon is too faint for its shadows to be seen, and they cost 3 ms a frame

            RenderSettings.ambientSkyColor = Color.Lerp(_ambientSky, new Color(0.05f, 0.065f, 0.14f), night);
            RenderSettings.ambientEquatorColor = Color.Lerp(_ambientEquator, new Color(0.04f, 0.045f, 0.09f), night);
            RenderSettings.ambientGroundColor = Color.Lerp(_ambientGround, new Color(0.03f, 0.03f, 0.06f), night);
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(_fog, Haze, night), Dusk, ember * 0.35f);
            RenderSettings.fogStartDistance = Mathf.Lerp(_fogStart, 14f, night);
            RenderSettings.fogEndDistance = Mathf.Lerp(_fogEnd, 190f, night);

            _sky.SetColor("_ZenithColor", Color.Lerp(_zenith, Zenith, night));
            _sky.SetColor("_MidSkyColor", Color.Lerp(_mid, MidSky, night));
            _sky.SetColor("_HorizonColor", Color.Lerp(Color.Lerp(_horizon, Horizon, night), Dusk, ember * 0.6f));
            _sky.SetColor("_SunColor", moonlit ? Color.black : _glow * sunLeft);
            if (_clouds != null)
            {
                float left = Mathf.Clamp01(1f - night / 0.7f); // the clouds clear before the stars come out
                _cloudTint.SetColor("_BaseColor", Palette.WithAlpha(Color.Lerp(Color.white, Dusk, ember * 0.35f), left));
                _clouds.SetPropertyBlock(_cloudTint);
                _clouds.enabled = left > 0f;
            }
            _sky.SetVector("_SunDir", _sunDir);
            // Drawn lower than its light falls from, so it hangs above the roofs where the player can see it
            Shader.SetGlobalVector(MoonDir, Quaternion.Euler(-Mathf.Lerp(24f, 34f, Mathf.Sin(Mathf.PI * passed)), Mathf.Lerp(-38f, 38f, passed), 0f) * Vector3.forward);
        }
    }
}
