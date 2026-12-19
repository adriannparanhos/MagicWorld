using MagicWorld.Magic.Curated.Application;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Host visual 100% desacoplado da mecânica:
    /// instancia o visualPrefab do SpellData (trocável no Inspector sem tocar em C#) e
    /// aplica tinta colorida via MaterialPropertyBlock para diferenciar cada magia usando os prefabs base por arquétipo.
    /// </summary>
    public sealed class SpellVisualProxy : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private GameObject _visualInstance;
        private Vector3 _initialVisualScale = Vector3.one;

        public void AttachVisual(GameObject visualPrefab, Color tintColor, bool applyTintOverride = true)
        {
            if (_visualInstance != null) Destroy(_visualInstance);

            if (visualPrefab != null)
            {
                _visualInstance = Instantiate(visualPrefab, transform);
                _visualInstance.transform.localPosition = Vector3.zero;
                _visualInstance.transform.localRotation = Quaternion.identity;
            }
            else
            {
                _visualInstance = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _visualInstance.name = "FallbackPrimitive";
                Collider col = _visualInstance.GetComponent<Collider>();
                if (col != null) Destroy(col);
                _visualInstance.transform.SetParent(transform, false);
            }

            _initialVisualScale = _visualInstance.transform.localScale;

            if (applyTintOverride)
            {
                Renderer[] rends = _visualInstance.GetComponentsInChildren<Renderer>(true);
                MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] == null) continue;
                    // Preserva núcleo preto puro de singularidades (Buraco Negro)
                    if (rends[i].gameObject.name.Contains("SingularityCore")) continue;
                    rends[i].GetPropertyBlock(mpb);
                    mpb.SetColor(BaseColorId, tintColor);
                    mpb.SetColor(ColorId, tintColor);
                    rends[i].SetPropertyBlock(mpb);
                }
            }
        }

        public void SetIntegrityRatio(float ratio01)
        {
            if (_visualInstance == null) return;
            float clamped = Mathf.Clamp(ratio01, 0.2f, 1f);
            _visualInstance.transform.localScale = new Vector3(
                _initialVisualScale.x,
                Mathf.Max(0.2f, _initialVisualScale.y * clamped),
                _initialVisualScale.z);
        }

        public void SetBeamLengthScale(float actualLength, float referenceLength = 26f)
        {
            if (_visualInstance == null) return;
            float zRatio = Mathf.Clamp(actualLength / Mathf.Max(1f, referenceLength), 0.08f, 3.0f);
            _visualInstance.transform.localScale = new Vector3(
                _initialVisualScale.x,
                _initialVisualScale.y,
                _initialVisualScale.z * zRatio);
        }

        public static void SpawnImpactPlaceholder(GameObject impactPrefab, Vector3 position, Color color, float radius)
        {
            if (impactPrefab != null)
            {
                GameObject fx = Instantiate(impactPrefab, position, Quaternion.identity);
                Destroy(fx, 1.5f);
                return;
            }

            GameObject burst = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            burst.name = "Placeholder_Impact";
            Destroy(burst.GetComponent<Collider>());
            burst.transform.position = position;
            burst.transform.localScale = Vector3.one * 0.4f;
            ApplyTransparentColor(burst, new Color(color.r, color.g, color.b, 0.5f));
            burst.AddComponent<ExpandingFadeEffect>().Configure(Mathf.Max(1.5f, radius * 1.4f), 0.35f);
        }

        // ==================== PLACEHOLDERS GLOBAIS DE INTERAÇÃO ====================

        public static void BindGlobalFeedback(SpellInteractionResolver resolver)
        {
            if (resolver == null) return;
            resolver.OnShockwaveFeedback -= HandleShockwave;
            resolver.OnShockwaveFeedback += HandleShockwave;
            resolver.OnSliceFeedback -= HandleSlice;
            resolver.OnSliceFeedback += HandleSlice;
            resolver.OnScenarioCutFeedback -= HandleScenarioCut;
            resolver.OnScenarioCutFeedback += HandleScenarioCut;
            resolver.OnSteamCloudFeedback -= HandleSteam;
            resolver.OnSteamCloudFeedback += HandleSteam;
            resolver.OnReflectFeedback -= HandleReflect;
            resolver.OnReflectFeedback += HandleReflect;
            resolver.OnConductiveBoostFeedback -= HandleConductiveBoost;
            resolver.OnConductiveBoostFeedback += HandleConductiveBoost;
        }

        private static void HandleShockwave(Vector3 center, float radius, Color color, GameObject customPrefab)
        {
            if (customPrefab != null)
            {
                GameObject fx = Instantiate(customPrefab, center, Quaternion.identity);
                Destroy(fx, 2.0f);
                return;
            }

            GameObject wave = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            wave.name = "Placeholder_Shockwave";
            Destroy(wave.GetComponent<Collider>());
            wave.transform.position = center;
            wave.transform.localScale = Vector3.one * 0.5f;
            ApplyTransparentColor(wave, new Color(color.r, color.g, color.b, 0.45f));
            wave.AddComponent<ExpandingFadeEffect>().Configure(radius * 2f, 0.6f);
        }

        private static void HandleSlice(Vector3 center, Color color, float radius)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject half = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                half.name = "Placeholder_SlicedHalf";
                Destroy(half.GetComponent<Collider>());
                half.transform.position = center + Vector3.right * (side * radius * 0.4f);
                half.transform.localScale = new Vector3(radius * 0.7f, radius * 1.1f, radius * 1.1f);
                ApplySolidColor(half, color);
                half.AddComponent<DivergingHalfEffect>().Configure(new Vector3(side * 6.5f, 2.5f, 0f), 1.0f);
            }
        }

        private static Material _sharedCutScarMat;

        private static void HandleScenarioCut(Vector3 point, Vector3 normal, Vector3 cutDir, Color color, float width)
        {
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Vector3 tangent = Vector3.ProjectOnPlane(cutDir, n);
            if (tangent.sqrMagnitude < 0.001f)
                tangent = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right);
            tangent.Normalize();

            // Marca incandescente de corte laser no cenário (esfria e some suavemente em 4s)
            GameObject scar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            scar.name = "LuxCutScar";
            Collider col = scar.GetComponent<Collider>();
            if (col != null) Destroy(col);
            scar.transform.position = point + n * 0.03f;
            scar.transform.rotation = Quaternion.LookRotation(tangent, n);
            scar.transform.localScale = new Vector3(Mathf.Clamp(width * 0.22f, 0.10f, 0.28f), 0.04f, Mathf.Clamp(width * 1.45f, 0.55f, 1.85f));

            Renderer r = scar.GetComponent<Renderer>();
            if (r != null)
            {
                if (_sharedCutScarMat == null)
                {
                    Shader sh = Shader.Find("MagicWorld/CuratedVFX/SG_EnergyBlade")
                             ?? Shader.Find("Universal Render Pipeline/Unlit");
                    if (sh != null)
                    {
                        _sharedCutScarMat = new Material(sh) { name = "MAT_Runtime_LuxCutScar" };
                        if (_sharedCutScarMat.HasProperty("_CoreColor"))
                            _sharedCutScarMat.SetColor("_CoreColor", new Color(5.0f, 4.4f, 2.2f, 1f));
                        if (_sharedCutScarMat.HasProperty("_EdgeColor"))
                            _sharedCutScarMat.SetColor("_EdgeColor", new Color(3.4f, 1.4f, 0.15f, 1f));
                    }
                }
                if (_sharedCutScarMat != null)
                {
                    r.sharedMaterial = _sharedCutScarMat;
                    MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                    mpb.SetColor(BaseColorId, color * 3.0f);
                    mpb.SetColor(ColorId, color * 3.0f);
                    r.SetPropertyBlock(mpb);
                }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            scar.AddComponent<CoolingCutScarEffect>().Configure(4.0f);
        }

        private static void HandleSteam(Vector3 center, float radius)
        {
            GameObject steam = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            steam.name = "Placeholder_SteamCloud";
            Destroy(steam.GetComponent<Collider>());
            steam.transform.position = center;
            steam.transform.localScale = Vector3.one * 0.8f;
            ApplyTransparentColor(steam, new Color(0.78f, 0.80f, 0.84f, 0.42f));
            steam.AddComponent<ExpandingFadeEffect>().Configure(radius * 2.2f, 1.35f);
        }

        private static void HandleReflect(Vector3 pos, Vector3 normal, Color color)
        {
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Cube);
            flash.name = "Placeholder_ReflectFlash";
            Destroy(flash.GetComponent<Collider>());
            flash.transform.position = pos;
            flash.transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.forward, Vector3.up);
            flash.transform.localScale = new Vector3(1.6f, 1.6f, 0.15f);
            ApplyTransparentColor(flash, new Color(color.r, color.g, color.b, 0.65f));
            Destroy(flash, 0.25f);
        }

        private static void HandleConductiveBoost(Vector3 pos, Color color)
        {
            GameObject spark = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spark.name = "Placeholder_ConductiveArc";
            Destroy(spark.GetComponent<Collider>());
            spark.transform.position = pos;
            spark.transform.localScale = new Vector3(0.35f, 3.0f, 0.35f);
            ApplySolidColor(spark, new Color(0.45f, 0.92f, 1f, 1f));
            Destroy(spark, 0.3f);
        }

        private static void ApplySolidColor(GameObject go, Color col)
        {
            Renderer r = go.GetComponent<Renderer>();
            if (r == null) return;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) return;
            Material m = new Material(sh);
            m.color = col;
            r.sharedMaterial = m;
        }

        private static void ApplyTransparentColor(GameObject go, Color col)
        {
            Renderer r = go.GetComponent<Renderer>();
            if (r == null) return;
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (sh == null) return;
            Material m = new Material(sh);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
            m.color = col;
            r.sharedMaterial = m;
        }

        private sealed class ExpandingFadeEffect : MonoBehaviour
        {
            private float _targetScale;
            private float _duration;
            private float _elapsed;

            public void Configure(float targetScale, float duration)
            {
                _targetScale = Mathf.Max(1f, targetScale);
                _duration = Mathf.Max(0.15f, duration);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_elapsed / _duration);
                float s = Mathf.Lerp(0.5f, _targetScale, 1f - (1f - t) * (1f - t));
                transform.localScale = Vector3.one * s;
                if (_elapsed >= _duration) Destroy(gameObject);
            }
        }

        private sealed class DivergingHalfEffect : MonoBehaviour
        {
            private Vector3 _velocity;
            private float _duration;
            private float _elapsed;
            private Vector3 _initialScale;

            public void Configure(Vector3 velocity, float duration)
            {
                _velocity = velocity;
                _duration = Mathf.Max(0.2f, duration);
                _initialScale = transform.localScale;
            }

            private void Update()
            {
                float dt = Time.deltaTime;
                _elapsed += dt;
                _velocity += Vector3.down * (12f * dt);
                transform.position += _velocity * dt;
                transform.Rotate(Vector3.up * (180f * dt), Space.Self);
                float t = Mathf.Clamp01(_elapsed / _duration);
                transform.localScale = Vector3.Lerp(_initialScale, Vector3.zero, t);
                if (_elapsed >= _duration) Destroy(gameObject);
            }
        }

        private sealed class CoolingCutScarEffect : MonoBehaviour
        {
            private float _duration;
            private float _elapsed;
            private Vector3 _initialScale;

            public void Configure(float duration)
            {
                _duration = Mathf.Max(0.5f, duration);
                _initialScale = transform.localScale;
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_elapsed / _duration);
                float widthFade = 1f - t * t;
                transform.localScale = new Vector3(_initialScale.x * widthFade, _initialScale.y, _initialScale.z);
                if (_elapsed >= _duration) Destroy(gameObject);
            }
        }
    }
}
