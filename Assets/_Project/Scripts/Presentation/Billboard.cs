using UnityEngine;

namespace MagicWorld.Presentation
{
    public sealed class Billboard : MonoBehaviour
    {
        private Camera _cachedCamera;

        private void LateUpdate()
        {
            if (_cachedCamera == null)
            {
                _cachedCamera = Camera.main;
            }

            if (_cachedCamera == null)
            {
                return;
            }

            transform.forward = _cachedCamera.transform.forward;
        }
    }
}
