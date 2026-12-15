using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Presentation
{
    public sealed class BlockyStaffCrystalSpinner : MonoBehaviour
    {
        [SerializeField] private float rotateSpeed = 55f;
        [SerializeField] private float bobSpeed = 2.6f;
        [SerializeField] private float bobAmplitude = 0.022f;
        [SerializeField] private Light staffLight;
        [SerializeField] private float baseLightIntensity = 3.2f;

        private Vector3 _baseLocalPos;
        private Vector3 _baseLocalScale = Vector3.one;
        private float _pulseTimer;

        public void SetLight(Light l) => staffLight = l;

        public void TriggerCastPulse()
        {
            _pulseTimer = 0.28f;
        }

        private void Awake()
        {
            _baseLocalPos = transform.localPosition;
            _baseLocalScale = transform.localScale;
        }

        private void Update()
        {
            float pulseBoost = 0f;
            if (_pulseTimer > 0f)
            {
                _pulseTimer = Mathf.Max(0f, _pulseTimer - Time.deltaTime);
                pulseBoost = Mathf.Sin((_pulseTimer / 0.28f) * Mathf.PI);
            }

            float spinMult = 1f + pulseBoost * 4.5f;
            transform.Rotate(new Vector3(22f, rotateSpeed * spinMult, 14f) * Time.deltaTime, Space.Self);
            transform.localPosition = _baseLocalPos + new Vector3(0f, Mathf.Sin(Time.time * bobSpeed) * bobAmplitude, 0f);
            transform.localScale = _baseLocalScale * (1f + pulseBoost * 0.42f);

            if (staffLight != null)
            {
                float nf = DayNightCycleController.Instance != null ? DayNightCycleController.Instance.NightFactor : 0f;
                staffLight.intensity = baseLightIntensity * Mathf.Lerp(1.0f, 1.85f, nf) * (1f + pulseBoost * 1.4f);
            }
        }
    }

    /// <summary>
    /// Animador de viewmodel em 1ª pessoa acoplado ao pivô do cajado na mão direita:
    /// balanço suave ao andar + recuo rápido seguido de impulso para frente ao conjurar + pulso no cristal.
    /// </summary>
    public sealed class FirstPersonStaffAnimator : MonoBehaviour
    {
        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot;
        private float _castTimer;
        private const float CastDuration = 0.34f;
        private BlockyStaffCrystalSpinner _crystalSpinner;

        public void CaptureBasePose()
        {
            _baseLocalPos = transform.localPosition;
            _baseLocalRot = transform.localRotation;
            _crystalSpinner = GetComponentInChildren<BlockyStaffCrystalSpinner>(true);
        }

        public void TriggerCastAnimation()
        {
            _castTimer = CastDuration;
            if (_crystalSpinner == null) _crystalSpinner = GetComponentInChildren<BlockyStaffCrystalSpinner>(true);
            _crystalSpinner?.TriggerCastPulse();
        }

        private void LateUpdate()
        {
            float bobX = Mathf.Cos(Time.time * 2.1f) * 0.008f;
            float bobY = Mathf.Sin(Time.time * 4.2f) * 0.010f;
            Vector3 offsetPos = new Vector3(bobX, bobY, 0f);
            Vector3 offsetEuler = Vector3.zero;

            if (_castTimer > 0f)
            {
                _castTimer = Mathf.Max(0f, _castTimer - Time.deltaTime);
                float p = 1f - (_castTimer / CastDuration); // 0 -> 1

                if (p < 0.28f)
                {
                    // Fase 1: leve recuo para trás preparando a magia
                    float k = Mathf.Sin((p / 0.28f) * Mathf.PI * 0.5f);
                    offsetPos += new Vector3(0.02f * k, -0.02f * k, -0.09f * k);
                    offsetEuler += new Vector3(-14f * k, 4f * k, -5f * k);
                }
                else
                {
                    // Fase 2: avanço/impulso firme para frente e retorno suave ao idle
                    float k = Mathf.Sin(((p - 0.28f) / 0.72f) * Mathf.PI);
                    offsetPos += new Vector3(-0.02f * k, 0.03f * k, 0.16f * k);
                    offsetEuler += new Vector3(24f * k, -6f * k, 6f * k);
                }
            }

            transform.localPosition = _baseLocalPos + offsetPos;
            transform.localRotation = _baseLocalRot * Quaternion.Euler(offsetEuler);
        }
    }

    /// <summary>
    /// Constrói 5 variações distintas de Cajados 100% em blocos (Voxel Anime):
    /// 0: Cristal Arcano | 1: Cajado de Brasa | 2: Galho Antigo | 3: Cetro Lunar | 4: Bastão de Obsidiana
    /// </summary>
    public static class BlockyStaffBuilder
    {
        public static Transform BuildFirstPersonStaff(Transform staffPivot, out GameObject staffRoot)
        {
            return BuildFirstPersonStaff(staffPivot, 0, out staffRoot);
        }

        public static Transform BuildFirstPersonStaff(Transform staffPivot, int staffIndex, out GameObject staffRoot)
        {
            Transform existing = staffPivot.Find("BlockyStaff");
            if (existing != null)
            {
                if (Application.isPlaying) Object.Destroy(existing.gameObject);
                else Object.DestroyImmediate(existing.gameObject);
            }

            staffRoot = new GameObject("BlockyStaff");
            staffRoot.transform.SetParent(staffPivot, false);
            staffRoot.transform.localPosition = new Vector3(0.38f, -0.34f, 0.56f);
            staffRoot.transform.localRotation = Quaternion.Euler(14f, -8f, 6f);

            BuildStaffGeometry(staffRoot.transform, staffIndex, includeLight: true, outlineWidth: 0.008f);

            GameObject spawnPoint = new GameObject("SpellSpawnPoint");
            spawnPoint.transform.SetParent(staffRoot.transform, false);
            spawnPoint.transform.localPosition = new Vector3(0f, 0.80f, 0.12f);
            return spawnPoint.transform;
        }

        public static GameObject BuildHeldStaff(Transform rightArmPivot, int staffIndex)
        {
            GameObject held = new GameObject("HeldBlockyStaff");
            held.transform.SetParent(rightArmPivot, false);
            held.transform.localPosition = new Vector3(0f, -0.46f, 0.20f);
            held.transform.localRotation = Quaternion.Euler(78f, 0f, 0f);
            held.transform.localScale = Vector3.one * 1.15f;

            BuildStaffGeometry(held.transform, staffIndex, includeLight: false, outlineWidth: 0.015f);

            GameObject tip = new GameObject("ThirdPersonStaffTip");
            tip.transform.SetParent(held.transform, false);
            tip.transform.localPosition = new Vector3(0f, 0.80f, 0.12f);
            return held;
        }

        private static void BuildStaffGeometry(Transform root, int staffIndex, bool includeLight, float outlineWidth)
        {
            Color shaftCol, ringCol, headCol, coreCol, emissCol;
            switch (staffIndex)
            {
                case 1: // Cajado de Brasa
                    shaftCol = new Color(0.16f, 0.12f, 0.12f);
                    ringCol = new Color(0.45f, 0.22f, 0.14f);
                    headCol = new Color(0.24f, 0.14f, 0.12f);
                    coreCol = new Color(1.0f, 0.42f, 0.08f);
                    emissCol = new Color(1.65f, 0.55f, 0.10f);
                    break;
                case 2: // Galho Antigo
                    shaftCol = new Color(0.40f, 0.27f, 0.14f);
                    ringCol = new Color(0.20f, 0.65f, 0.28f);
                    headCol = new Color(0.32f, 0.22f, 0.11f);
                    coreCol = new Color(0.18f, 0.95f, 0.42f);
                    emissCol = new Color(0.25f, 1.45f, 0.55f);
                    break;
                case 3: // Cetro Lunar
                    shaftCol = new Color(0.72f, 0.78f, 0.88f);
                    ringCol = new Color(0.28f, 0.46f, 0.85f);
                    headCol = new Color(0.84f, 0.90f, 1.0f);
                    coreCol = new Color(0.65f, 0.88f, 1.0f);
                    emissCol = new Color(0.85f, 1.25f, 1.65f);
                    break;
                case 4: // Bastão de Obsidiana
                    shaftCol = new Color(0.10f, 0.09f, 0.14f);
                    ringCol = new Color(0.95f, 0.76f, 0.22f);
                    headCol = new Color(0.16f, 0.12f, 0.22f);
                    coreCol = new Color(0.82f, 0.24f, 1.0f);
                    emissCol = new Color(1.30f, 0.35f, 1.65f);
                    break;
                default: // 0: Cristal Arcano
                    shaftCol = new Color(0.28f, 0.17f, 0.10f);
                    ringCol = new Color(0.84f, 0.70f, 0.30f);
                    headCol = new Color(0.22f, 0.24f, 0.32f);
                    coreCol = new Color(0.133f, 0.898f, 1.0f);
                    emissCol = new Color(0.25f, 1.45f, 1.75f);
                    break;
            }

            Material shaftMat = CreateStaffMat(shaftCol, Color.black, outlineWidth);
            Material ringMat = CreateStaffMat(ringCol, Color.black, outlineWidth);
            Material headMat = CreateStaffMat(headCol, Color.black, outlineWidth);
            Material coreMat = CreateStaffMat(coreCol, emissCol, outlineWidth);

            // Haste + Anéis
            CreatePart("Shaft", root, Vector3.zero, new Vector3(0.055f, 1.05f, 0.055f), shaftMat);
            CreatePart("RingBottom", root, new Vector3(0f, -0.42f, 0f), new Vector3(0.078f, 0.05f, 0.078f), ringMat);
            CreatePart("RingGrip", root, new Vector3(0f, -0.10f, 0f), new Vector3(0.074f, 0.04f, 0.074f), headMat);
            CreatePart("RingNeck", root, new Vector3(0f, 0.38f, 0f), new Vector3(0.088f, 0.06f, 0.088f), ringMat);

            // Ponta distinta conforme variação do cajado
            if (staffIndex == 2) // Galho Antigo com ramos e folhas
            {
                CreatePart("BranchL", root, new Vector3(-0.07f, 0.56f, 0f), new Vector3(0.045f, 0.22f, 0.045f), shaftMat);
                CreatePart("BranchR", root, new Vector3(0.07f, 0.58f, 0.03f), new Vector3(0.045f, 0.24f, 0.045f), shaftMat);
                CreatePart("LeafL", root, new Vector3(-0.11f, 0.64f, 0f), new Vector3(0.09f, 0.07f, 0.09f), ringMat);
                CreatePart("LeafR", root, new Vector3(0.11f, 0.66f, 0.03f), new Vector3(0.09f, 0.07f, 0.09f), ringMat);
            }
            else if (staffIndex == 3) // Cetro Lunar com meia-lua em blocos
            {
                CreatePart("MoonBase", root, new Vector3(0f, 0.54f, 0f), new Vector3(0.18f, 0.05f, 0.06f), headMat);
                CreatePart("MoonArcL", root, new Vector3(-0.10f, 0.68f, 0f), new Vector3(0.05f, 0.24f, 0.06f), headMat);
                CreatePart("MoonTipTop", root, new Vector3(-0.03f, 0.80f, 0f), new Vector3(0.14f, 0.05f, 0.06f), headMat);
            }
            else
            {
                CreatePart("HeadBase", root, new Vector3(0f, 0.53f, 0f), new Vector3(0.15f, 0.06f, 0.15f), headMat);
                CreatePart("ProngL", root, new Vector3(-0.085f, 0.64f, 0f), new Vector3(0.036f, 0.20f, 0.05f), ringMat);
                CreatePart("ProngR", root, new Vector3(0.085f, 0.64f, 0f), new Vector3(0.036f, 0.20f, 0.05f), ringMat);
                CreatePart("ProngF", root, new Vector3(0f, 0.63f, 0.085f), new Vector3(0.05f, 0.18f, 0.036f), headMat);
                CreatePart("ProngB", root, new Vector3(0f, 0.63f, -0.085f), new Vector3(0.05f, 0.18f, 0.036f), headMat);
            }

            // Núcleo giratório na ponta
            GameObject crystal = CreatePart("ArcaneCrystalCube", root, new Vector3(0f, 0.70f, 0f), new Vector3(0.11f, 0.11f, 0.11f), coreMat);
            BlockyStaffCrystalSpinner spinner = crystal.AddComponent<BlockyStaffCrystalSpinner>();

            if (includeLight)
            {
                GameObject lightGo = new GameObject("StaffCrystalLight");
                lightGo.transform.SetParent(crystal.transform, false);
                lightGo.transform.localPosition = Vector3.zero;
                Light ptLight = lightGo.AddComponent<Light>();
                ptLight.type = LightType.Point;
                ptLight.color = coreCol;
                ptLight.intensity = 3.2f;
                ptLight.range = 8.5f;
                ptLight.shadows = LightShadows.None;
                spinner.SetLight(ptLight);
            }
        }

        private static GameObject CreatePart(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        private static Material CreateStaffMat(Color baseCol, Color emissCol, float outlineWidth)
        {
            Shader sh = Shader.Find("MagicWorld/CharacterAnimeToon") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material m = new Material(sh);
            m.color = baseCol;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emissCol);
            if (m.HasProperty("_OutlineThickness")) m.SetFloat("_OutlineThickness", outlineWidth);
            return m;
        }
    }
}
