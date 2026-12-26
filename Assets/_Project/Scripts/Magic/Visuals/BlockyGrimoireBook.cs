using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Sigilo Arcano 3D Diegético do Grimório (substitui o antigo livro em cubos/blocos!):
    /// - Oculto quando o Grimório está fechado (zero caixas flutuantes ao lado da maga!).
    /// - Quando aberto [G], projeta um delicado círculo rúnico luminoso giratório na palma esquerda
    ///   com pulso suave ao virar páginas.
    /// </summary>
    public sealed class BlockyGrimoireBook : MonoBehaviour
    {
        private GameObject _sigilRoot;
        private bool _isOpen;
        private float _openLerp;
        private float _flipPulseTimer;

        public bool IsOpen => _isOpen;

        public static BlockyGrimoireBook BuildUnder(Transform parent, bool isFirstPerson)
        {
            GameObject host = new GameObject(isFirstPerson ? "FirstPersonGrimoireSigil" : "ThirdPersonGrimoireSigil");
            host.transform.SetParent(parent, false);

            BlockyGrimoireBook book = host.AddComponent<BlockyGrimoireBook>();
            book.ConstructSigil(isFirstPerson);
            return book;
        }

        private void ConstructSigil(bool isFirstPerson)
        {
            transform.localPosition = isFirstPerson ? new Vector3(-0.32f, -0.22f, 0.50f) : new Vector3(0.0f, 0.14f, 0.18f);
            transform.localRotation = Quaternion.identity;

            // Delicado círculo rúnico dourado-ciano (MaterialPropertyBlock, ZERO cubos/blocos!)
            _sigilRoot = LuminousAoECircleBuilder.CreateZoltraakBloomCircle(
                transform,
                "GrimoireCastSigil",
                radius: isFirstPerson ? 0.22f : 0.34f,
                elementColor: new Color(0.95f, 0.80f, 0.38f, 1f),
                intensity: 1.55f);
            _sigilRoot.transform.localScale = Vector3.zero;
            _sigilRoot.SetActive(false);
        }

        public void SetOpen(bool open)
        {
            _isOpen = open;
            if (open && _sigilRoot != null && !_sigilRoot.activeSelf)
                _sigilRoot.SetActive(true);
        }

        public void TriggerPageFlip(bool forward, bool playSound = true)
        {
            _flipPulseTimer = 0.20f;
            if (playSound && _sigilRoot != null)
            {
                MagicWorld.Magic.Audio.SpellAudioLibrary.PlayDash(transform.position);
            }
        }

        private void Update()
        {
            if (_sigilRoot == null) return;
            float dt = Time.deltaTime;
            float target = _isOpen ? 1f : 0f;
            _openLerp = Mathf.MoveTowards(_openLerp, target, dt * 7.5f);

            if (_openLerp <= 0.01f && !_isOpen)
            {
                if (_sigilRoot.activeSelf) _sigilRoot.SetActive(false);
                return;
            }

            if (!_sigilRoot.activeSelf) _sigilRoot.SetActive(true);

            float pulse = 1.0f;
            if (_flipPulseTimer > 0f)
            {
                _flipPulseTimer = Mathf.Max(0f, _flipPulseTimer - dt);
                pulse = 1.0f + Mathf.Sin((_flipPulseTimer / 0.20f) * Mathf.PI) * 0.28f;
            }

            _sigilRoot.transform.localScale = Vector3.one * (_openLerp * pulse);
            _sigilRoot.transform.Rotate(0f, 0f, 55f * dt, Space.Self);
        }
    }
}
