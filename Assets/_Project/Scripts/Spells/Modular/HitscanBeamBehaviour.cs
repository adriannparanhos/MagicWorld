using UnityEngine;

namespace MagicWorld.Spells.Modular
{
    public sealed class HitscanBeamBehaviour : MonoBehaviour
    {
        private LineRenderer _line;
        private Color _baseColor;
        private float _duration = 0.35f;
        private float _elapsed;

        public static void Spawn(Vector3 start, Vector3 end, Color color)
        {
            GameObject go = new GameObject("ModularHitscanBeam");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = 0.16f;
            lr.endWidth = 0.08f;
            lr.useWorldSpace = true;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(unlit);
            mat.color = color;
            lr.material = mat;
            lr.startColor = color;
            lr.endColor = Color.white;

            HitscanBeamBehaviour beam = go.AddComponent<HitscanBeamBehaviour>();
            beam._line = lr;
            beam._baseColor = color;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            if (_line != null)
            {
                Color c = _baseColor;
                c.a = 1f - t;
                _line.startColor = c;
                _line.endColor = new Color(1f, 1f, 1f, 1f - t);
                _line.startWidth = Mathf.Lerp(0.16f, 0.01f, t);
                _line.endWidth = Mathf.Lerp(0.08f, 0.01f, t);
            }

            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
            }
        }
    }
}
