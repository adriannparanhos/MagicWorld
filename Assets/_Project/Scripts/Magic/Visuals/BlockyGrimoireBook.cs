using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Grimório 3D Diegético em blocos (CharacterAnimeToon.shader):
    /// capa azul-obsidiana com detalhes dourados/ciano, páginas claras e folha central articulada
    /// que vira fisicamente (~0.18s) com brilho rúnico e som 3D de página virando.
    /// Usado tanto em 1ª pessoa (canto inferior esquerdo) quanto em 3ª pessoa (mão esquerda do mago em rede).
    /// </summary>
    public sealed class BlockyGrimoireBook : MonoBehaviour
    {
        private Transform _bookRoot;
        private Transform _flippingPagePivot;
        private Renderer _runeGlowRenderer;
        private Material _runeGlowMat;

        private Vector3 _openLocalPos;
        private Vector3 _closedLocalPos;
        private Quaternion _openLocalRot;
        private Quaternion _closedLocalRot;

        private bool _isOpen;
        private float _openLerp;
        private float _flipTimer;
        private float _flipDirection = 1f;
        private const float FlipDuration = 0.18f;

        public bool IsOpen => _isOpen;

        public static BlockyGrimoireBook BuildUnder(Transform parent, bool isFirstPerson)
        {
            GameObject host = new GameObject(isFirstPerson ? "FirstPersonGrimoireBook" : "ThirdPersonGrimoireBook");
            host.transform.SetParent(parent, false);

            BlockyGrimoireBook book = host.AddComponent<BlockyGrimoireBook>();
            book.ConstructMesh(isFirstPerson);
            return book;
        }

        private void ConstructMesh(bool isFirstPerson)
        {
            Shader sh = Shader.Find("MagicWorld/CharacterAnimeToon")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Simple Lit");

            // Cores explícitas (capa couro escuro #1E1B2E, detalhes dourados #E6B85C, papel pergaminho #F3E8CE sem emissão)
            Color coverCol = new Color(0.118f, 0.106f, 0.180f, 1f);  // #1E1B2E
            Color goldCol = new Color(0.902f, 0.722f, 0.361f, 1f);   // #E6B85C
            Color pageCol = new Color(0.953f, 0.910f, 0.808f, 1f);   // #F3E8CE
            Color runeCol = new Color(0.220f, 0.910f, 1.000f, 1f);   // #38E8FF

            Material coverMat = CreateMat(sh, coverCol, emissive: false);
            Material goldMat = CreateMat(sh, goldCol, emissive: false);
            Material pageMat = CreateMat(sh, pageCol, emissive: false);
            _runeGlowMat = CreateMat(sh, runeCol, emissive: true, emissMult: 0.75f);

            _bookRoot = new GameObject("BookModel").transform;
            _bookRoot.SetParent(transform, false);

            if (isFirstPerson)
            {
                _openLocalPos = new Vector3(-0.38f, -0.30f, 0.56f);
                _closedLocalPos = new Vector3(-0.52f, -0.78f, 0.38f);
                _openLocalRot = Quaternion.Euler(34f, 22f, -8f);
                _closedLocalRot = Quaternion.Euler(78f, 32f, -24f);
                _bookRoot.localScale = Vector3.one * 0.72f;
            }
            else
            {
                // Preso na mão esquerda do modelo em 3ª pessoa
                _openLocalPos = new Vector3(0.02f, -0.58f, 0.22f);
                _closedLocalPos = new Vector3(0.02f, -0.58f, 0.10f);
                _openLocalRot = Quaternion.Euler(28f, 0f, 0f);
                _closedLocalRot = Quaternion.Euler(80f, 0f, 0f);
                _bookRoot.localScale = Vector3.one * 0.78f;
            }

            // Lombada central
            CreateBlock("Spine", _bookRoot, new Vector3(0f, -0.02f, 0f), new Vector3(0.06f, 0.045f, 0.38f), goldMat);

            // Capa + bloco de páginas da esquerda (levemente inclinada aberta)
            Transform leftWing = new GameObject("LeftWing").transform;
            leftWing.SetParent(_bookRoot, false);
            leftWing.localRotation = Quaternion.Euler(0f, 0f, -14f);
            CreateBlock("LeftCover", leftWing, new Vector3(-0.145f, -0.022f, 0f), new Vector3(0.27f, 0.024f, 0.38f), coverMat);
            CreateBlock("LeftTrim", leftWing, new Vector3(-0.27f, -0.020f, 0f), new Vector3(0.026f, 0.028f, 0.385f), goldMat);
            CreateBlock("LeftPages", leftWing, new Vector3(-0.135f, 0.008f, 0f), new Vector3(0.245f, 0.036f, 0.34f), pageMat);

            // Capa + bloco de páginas da direita
            Transform rightWing = new GameObject("RightWing").transform;
            rightWing.SetParent(_bookRoot, false);
            rightWing.localRotation = Quaternion.Euler(0f, 0f, 14f);
            CreateBlock("RightCover", rightWing, new Vector3(0.145f, -0.022f, 0f), new Vector3(0.27f, 0.024f, 0.38f), coverMat);
            CreateBlock("RightTrim", rightWing, new Vector3(0.27f, -0.020f, 0f), new Vector3(0.026f, 0.028f, 0.385f), goldMat);
            CreateBlock("RightPages", rightWing, new Vector3(0.135f, 0.008f, 0f), new Vector3(0.245f, 0.036f, 0.34f), pageMat);

            // Detalhe rúnico brilhante central sobre as páginas
            GameObject runeGo = CreateBlock("RuneGlow", _bookRoot, new Vector3(0f, 0.04f, 0f), new Vector3(0.16f, 0.006f, 0.16f), _runeGlowMat);
            runeGo.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            _runeGlowRenderer = runeGo.GetComponent<Renderer>();

            // Folha central articulada para animação física de virar página
            _flippingPagePivot = new GameObject("FlippingPagePivot").transform;
            _flippingPagePivot.SetParent(_bookRoot, false);
            _flippingPagePivot.localPosition = new Vector3(0f, 0.028f, 0f);
            CreateBlock("FlippingLeaf", _flippingPagePivot, new Vector3(0.115f, 0f, 0f), new Vector3(0.23f, 0.007f, 0.33f), pageMat);
            _flippingPagePivot.gameObject.SetActive(false);

            transform.localPosition = _closedLocalPos;
            transform.localRotation = _closedLocalRot;
            _bookRoot.gameObject.SetActive(false);
        }

        public void SetOpen(bool open)
        {
            _isOpen = open;
            if (open && _bookRoot != null && !_bookRoot.gameObject.activeSelf)
                _bookRoot.gameObject.SetActive(true);
        }

        public void TriggerPageFlip(bool forward = true, bool playSound = true)
        {
            _flipDirection = forward ? 1f : -1f;
            _flipTimer = FlipDuration;
            if (_flippingPagePivot != null) _flippingPagePivot.gameObject.SetActive(true);

            if (playSound)
            {
                VoxelAudioManager.Instance?.PlayPageFlip(transform.position);
            }
        }

        private void LateUpdate()
        {
            float target = _isOpen ? 1f : 0f;
            _openLerp = Mathf.MoveTowards(_openLerp, target, Time.deltaTime * 7.5f);

            if (_bookRoot != null)
            {
                if (_openLerp <= 0.001f && !_isOpen)
                {
                    if (_bookRoot.gameObject.activeSelf) _bookRoot.gameObject.SetActive(false);
                    return;
                }

                float ease = Mathf.SmoothStep(0f, 1f, _openLerp);
                float bobY = _isOpen ? Mathf.Sin(Time.time * 2.8f) * 0.006f : 0f;
                transform.localPosition = Vector3.Lerp(_closedLocalPos, _openLocalPos, ease) + new Vector3(0f, bobY, 0f);
                transform.localRotation = Quaternion.Slerp(_closedLocalRot, _openLocalRot, ease);
            }

            // Animação física da folha virando (~0.18s) + pulso rúnico
            if (_flipTimer > 0f && _flippingPagePivot != null)
            {
                _flipTimer = Mathf.Max(0f, _flipTimer - Time.deltaTime);
                float p = 1f - (_flipTimer / FlipDuration); // 0 -> 1
                float angle = _flipDirection > 0f
                    ? Mathf.Lerp(14f, 166f, p)
                    : Mathf.Lerp(166f, 14f, p);
                _flippingPagePivot.localRotation = Quaternion.Euler(0f, 0f, angle);

                if (_runeGlowMat != null && _runeGlowMat.HasProperty("_EmissionColor"))
                {
                    float flash = 1.4f + Mathf.Sin(p * Mathf.PI) * 3.5f;
                    _runeGlowMat.SetColor("_EmissionColor", new Color(0.24f, 0.90f, 1.0f) * flash);
                }

                if (_flipTimer <= 0f)
                {
                    _flippingPagePivot.gameObject.SetActive(false);
                }
            }
            else if (_runeGlowMat != null && _runeGlowMat.HasProperty("_EmissionColor"))
            {
                float idleGlow = 1.1f + Mathf.Sin(Time.time * 3.2f) * 0.35f;
                _runeGlowMat.SetColor("_EmissionColor", new Color(0.24f, 0.90f, 1.0f) * idleGlow);
            }
        }

        private static GameObject CreateBlock(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        private static Material CreateMat(Shader sh, Color baseCol, bool emissive, float emissMult = 1.0f)
        {
            Material m = new Material(sh);
            m.color = baseCol;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
            if (m.HasProperty("_ShadowTint")) m.SetColor("_ShadowTint", new Color(0.18f, 0.16f, 0.24f, 1f));
            if (m.HasProperty("_EmissionColor"))
            {
                if (emissive)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", baseCol * emissMult);
                }
                else
                {
                    m.DisableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", Color.black);
                }
            }
            return m;
        }
    }
}
