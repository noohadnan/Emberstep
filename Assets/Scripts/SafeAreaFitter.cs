using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Fits the HUD & menu container inside Screen.safeArea for notched mobile displays.
    /// Exposes ApplySafeArea(Rect) so verification checks can feed synthetic insets and restore.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        RectTransform _rect;
        Rect _lastApplied;

        void Awake()
        {
            _rect = GetComponent<RectTransform>();
            ApplySafeArea(Screen.safeArea);
        }

        void Update()
        {
            if (Screen.safeArea != _lastApplied)
                ApplySafeArea(Screen.safeArea);
        }

        public void ApplySafeArea(Rect safeArea)
        {
            if (_rect == null) _rect = GetComponent<RectTransform>();
            _lastApplied = safeArea;

            float w = Mathf.Max(1f, Screen.width);
            float h = Mathf.Max(1f, Screen.height);

            Vector2 anchorMin = new Vector2(safeArea.xMin / w, safeArea.yMin / h);
            Vector2 anchorMax = new Vector2(safeArea.xMax / w, safeArea.yMax / h);
            _rect.anchorMin = anchorMin;
            _rect.anchorMax = anchorMax;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }
    }
}
