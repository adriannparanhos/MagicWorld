using UnityEngine;

namespace MagicWorld.Presentation
{
    public sealed class OrbitingTiaraSpinner : MonoBehaviour
    {
        private void Update() => transform.Rotate(Vector3.up, 65f * Time.deltaTime, Space.Self);
    }
}
