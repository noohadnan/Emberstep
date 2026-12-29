using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Camera target proxy: gently pans across the 2D twilight ruins on the Title screen
    /// (~0.5 units/s, per game-shell 2D delta) and follows the player during gameplay.
    /// </summary>
    public class CameraTargetProxy : MonoBehaviour
    {
        [SerializeField] Transform playerTarget;
        [SerializeField] float panCenterX = 8f;
        [SerializeField] float panRangeX = 6f;
        [SerializeField] float panSpeed = 0.5f;

        float _panClock;

        public void SetPlayerTarget(Transform target) => playerTarget = target;

        void LateUpdate()
        {
            if (GameLoop.Instance != null && GameLoop.Instance.State == RunState.Ready)
            {
                _panClock += Time.unscaledDeltaTime * (panSpeed / Mathf.Max(1f, panRangeX));
                float x = panCenterX + Mathf.Sin(_panClock) * panRangeX;
                transform.position = new Vector3(x, 2.2f, 0f);
                return;
            }

            if (playerTarget != null)
            {
                transform.position = new Vector3(playerTarget.position.x, playerTarget.position.y + 0.8f, 0f);
            }
        }
    }
}
