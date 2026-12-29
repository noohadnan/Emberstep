using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// 2D parallax backdrop layer; also drives gentle title-screen pan when State == Ready.
    /// </summary>
    public class ParallaxLayer : MonoBehaviour
    {
        [SerializeField] float parallaxFactor = 0.35f;

        Transform _cam;
        Vector3 _startPos;

        public void SetFactor(float factor) => parallaxFactor = factor;

        void Start()
        {
            _cam = Camera.main != null ? Camera.main.transform : null;
            _startPos = transform.position;
        }

        void LateUpdate()
        {
            if (_cam == null) return;
            float offsetX = _cam.position.x * parallaxFactor;
            transform.position = new Vector3(_startPos.x + offsetX, _startPos.y, _startPos.z);
        }
    }
}
