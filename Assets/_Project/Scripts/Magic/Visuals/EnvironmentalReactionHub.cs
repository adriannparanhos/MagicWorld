using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Hub central de Interação Ambiental de Magias (60+ FPS, zero GC em Update):
    /// 1. Envia até 4 campos ativos para shaders de terreno/grama via globals (_SpellFieldPos / _SpellFieldParams).
    /// 2. Spawna esferas de distorção gravitacional / calor (_CameraOpaqueTexture) com pooling e MaterialPropertyBlock.
    /// 3. Arranca e orbita detritos do terreno atingido (TerrainDebrisOrbiter com pooling) em Gravis/Nihil/Vortex/Monolith/Seismos.
    /// </summary>
    public sealed class EnvironmentalReactionHub : MonoBehaviour
    {
        public const int MaxGpuFields = 4;

        private static readonly int SpellFieldPosId = Shader.PropertyToID("_SpellFieldPos");
        private static readonly int SpellFieldParamsId = Shader.PropertyToID("_SpellFieldParams");
        private static readonly int DistortionStrengthId = Shader.PropertyToID("_DistortionStrength");
        private static readonly int SwirlSpeedId = Shader.PropertyToID("_SwirlSpeed");
        private static readonly int RingColorId = Shader.PropertyToID("_RingColor");
        private static readonly int RingIntensityId = Shader.PropertyToID("_RingIntensity");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int CrackIntensityId = Shader.PropertyToID("_CrackIntensity");

        public static EnvironmentalReactionHub Instance { get; private set; }

        private struct ActiveGpuField
        {
            public Vector3 position;
            public float radius;
            public float forceSign; // +1 empurra (Ventus/Explosão), -1 puxa (Gravis/Nihil)
            public float tintType;  // 0=none, 1=burn, 2=freeze, 3=mud/toxic, 4=void
            public float startTime;
            public float expireTime;
        }

        private readonly ActiveGpuField[] _fields = new ActiveGpuField[MaxGpuFields];
        private readonly Vector4[] _gpuPos = new Vector4[MaxGpuFields];
        private readonly Vector4[] _gpuParams = new Vector4[MaxGpuFields];

        private static Material _sharedLensingMat;
        private static Material _sharedDebrisMat;
        private static readonly Queue<GameObject> LensingPool = new Queue<GameObject>(16);
        private static readonly Queue<OrbitingTerrainDebris> DebrisPool = new Queue<OrbitingTerrainDebris>(48);
        private static MaterialPropertyBlock _mpb;

        public static EnvironmentalReactionHub EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<EnvironmentalReactionHub>();
            if (Instance == null)
            {
                GameObject go = new GameObject("EnvironmentalReactionHub");
                Instance = go.AddComponent<EnvironmentalReactionHub>();
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                for (int i = 0; i < MaxGpuFields; i++)
                {
                    _gpuPos[i] = Vector4.zero;
                    _gpuParams[i] = Vector4.zero;
                }
                Shader.SetGlobalVectorArray(SpellFieldPosId, _gpuPos);
                Shader.SetGlobalVectorArray(SpellFieldParamsId, _gpuParams);
            }
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < MaxGpuFields; i++)
            {
                if (_fields[i].expireTime > now)
                {
                    float remaining = _fields[i].expireTime - now;
                    float total = Mathf.Max(0.1f, _fields[i].expireTime - _fields[i].startTime);
                    float fade = Mathf.Clamp01(remaining / Mathf.Min(0.8f, total * 0.4f));
                    _gpuPos[i] = new Vector4(_fields[i].position.x, _fields[i].position.y, _fields[i].position.z, _fields[i].radius);
                    _gpuParams[i] = new Vector4(_fields[i].forceSign, _fields[i].tintType, fade, 0f);
                }
                else
                {
                    _gpuPos[i] = Vector4.zero;
                    _gpuParams[i] = Vector4.zero;
                }
            }

            Shader.SetGlobalVectorArray(SpellFieldPosId, _gpuPos);
            Shader.SetGlobalVectorArray(SpellFieldParamsId, _gpuParams);
        }

        public static void RegisterField(Vector3 pos, float radius, float forceSign, float tintType, float duration)
        {
            EnvironmentalReactionHub hub = EnsureInstance();
            if (hub == null) return;

            float now = Time.time;
            int slot = 0;
            float earliestExpire = float.MaxValue;
            for (int i = 0; i < MaxGpuFields; i++)
            {
                if (hub._fields[i].expireTime <= now)
                {
                    slot = i;
                    break;
                }
                if (hub._fields[i].expireTime < earliestExpire)
                {
                    earliestExpire = hub._fields[i].expireTime;
                    slot = i;
                }
            }

            hub._fields[slot] = new ActiveGpuField
            {
                position = pos,
                radius = Mathf.Clamp(radius, 1.5f, 22f),
                forceSign = forceSign,
                tintType = tintType,
                startTime = now,
                expireTime = now + Mathf.Clamp(duration, 0.35f, 8f)
            };
        }

        /// <summary>
        /// Dispara automaticamente a reação ambiental correta para qualquer um dos 7 elementos base, 21 fusões e 6 cataclismos.
        /// </summary>
        public static void TriggerElementEnvironmentalReaction(Vector3 pos, float radius, ResolvedElementProfile prof)
        {
            if (prof == null) return;
            float envRadius = Mathf.Clamp(radius, 3.0f, 18.0f);

            // 1. Campo GPU na grama/vegetação (dobra com Ventus, curva p/ Gravis, congela com Glacies, queima com Ignis, murcha com Umbra)
            float forceSign = 0f;
            float tintType = 0f;
            float fieldDur = 3.5f;

            if (prof.PullsObjects || prof.BaseElement == MagicElement.Gravis)
                forceSign = -1.35f;
            else if (prof.PushesTargets || prof.BaseElement == MagicElement.Ventus)
                forceSign = 1.45f;
            else
                forceSign = 0.65f;

            if (prof.FreezesTarget || prof.CreatesIce || prof.Cataclysm == TripleCataclysm.Aurora)
                tintType = 2f; // Frost / Ice
            else if (prof.CreatesMagma || prof.BaseElement == MagicElement.Ignis || prof.Fusion == ElementalFusion.Inferna || prof.Fusion == ElementalFusion.Solis || prof.Cataclysm == TripleCataclysm.Supernova)
                tintType = 1f; // Burn / Char
            else if (prof.CreatesMud || prof.CorrodesBlocks || prof.Cataclysm == TripleCataclysm.Miasma)
                tintType = 3f; // Mud / Toxic
            else if (prof.BaseElement == MagicElement.Umbra || prof.Fusion == ElementalFusion.Nihil || prof.Fusion == ElementalFusion.Cineris || prof.Cataclysm == TripleCataclysm.Singularis)
                tintType = 4f; // Void desaturation

            RegisterField(pos, envRadius, forceSign, tintType, fieldDur);

            // 2. Distorção gravitacional / calor via _CameraOpaqueTexture
            bool isGravityLens = prof.PullsObjects
                || prof.BaseElement == MagicElement.Gravis
                || prof.Fusion == ElementalFusion.Nihil
                || prof.Fusion == ElementalFusion.Quasar
                || prof.Fusion == ElementalFusion.Vacuus
                || prof.Fusion == ElementalFusion.Stella
                || prof.Cataclysm == TripleCataclysm.Singularis;

            bool isHeatLens = prof.BaseElement == MagicElement.Ignis
                || prof.CreatesMagma
                || prof.Fusion == ElementalFusion.Solis
                || prof.Fusion == ElementalFusion.Inferna
                || prof.Cataclysm == TripleCataclysm.Supernova;

            if (isGravityLens)
            {
                float lensScale = prof.IsCataclysm ? 10.5f : (prof.IsFusion ? 5.2f : 3.8f);
                float dur = prof.IsCataclysm ? 2.6f : 1.15f;
                SpawnLensingDistortion(null, pos + Vector3.up * 1.4f, lensScale, prof.EmissiveColor, strength: 0.11f, swirlSpeed: 4.5f, duration: dur);
            }
            else if (isHeatLens)
            {
                float lensScale = prof.IsCataclysm ? 9.0f : 3.6f;
                SpawnLensingDistortion(null, pos + Vector3.up * 1.0f, lensScale, new Color(2.4f, 0.8f, 0.15f, 1f), strength: 0.055f, swirlSpeed: 2.2f, duration: 0.9f);
            }

            // 3. Detritos do próprio terreno arrancados e orbitando (Gravis, Nihil, Vortex, Seismos, Terra, Stella, Monolith, Cataclysmus)
            bool ripsDebris = prof.PullsObjects
                || prof.BaseElement == MagicElement.Gravis
                || prof.BaseElement == MagicElement.Terra
                || prof.Fusion == ElementalFusion.Vortex
                || prof.Fusion == ElementalFusion.Seismos
                || prof.Fusion == ElementalFusion.Vulcan
                || prof.Fusion == ElementalFusion.Stella
                || prof.Cataclysm == TripleCataclysm.Monolith
                || prof.Cataclysm == TripleCataclysm.Cataclysmus
                || prof.Cataclysm == TripleCataclysm.Singularis;

            if (ripsDebris)
            {
                int count = prof.IsCataclysm ? 14 : (prof.IsFusion ? 8 : 5);
                float orbitDur = prof.PullsObjects ? 2.2f : 1.35f;
                bool explodeOut = !prof.PullsObjects;
                SpawnOrbitingTerrainDebris(pos + Vector3.up * 1.6f, envRadius * 0.75f, count, orbitDur, explodeOut);
            }
        }

        public static GameObject SpawnLensingDistortion(
            Transform parent, Vector3 worldPos, float scale, Color ringHdrColor, float strength = 0.09f, float swirlSpeed = 3.8f, float duration = 1.2f)
        {
            Material mat = GetSharedLensingMaterial();
            if (mat == null) return null;

            GameObject go = null;
            while (LensingPool.Count > 0 && go == null)
                go = LensingPool.Dequeue();

            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "GravityLensingSphere_Pooled";
                Collider c = go.GetComponent<Collider>();
                if (c != null) Destroy(c);
                MeshRenderer mrNew = go.GetComponent<MeshRenderer>();
                if (mrNew != null)
                {
                    mrNew.sharedMaterial = mat;
                    mrNew.shadowCastingMode = ShadowCastingMode.Off;
                    mrNew.receiveShadows = false;
                }
            }
            else
            {
                go.SetActive(true);
            }

            go.transform.SetParent(parent, false);
            if (parent != null)
                go.transform.localPosition = Vector3.zero;
            else
                go.transform.position = worldPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * Mathf.Max(0.5f, scale);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                mr.GetPropertyBlock(_mpb);
                _mpb.SetFloat(DistortionStrengthId, strength);
                _mpb.SetFloat(SwirlSpeedId, swirlSpeed);
                _mpb.SetColor(RingColorId, ringHdrColor);
                _mpb.SetFloat(RingIntensityId, 1.15f);
                mr.SetPropertyBlock(_mpb);
            }

            if (duration > 0f)
            {
                LensingReturnTimer timer = go.GetComponent<LensingReturnTimer>() ?? go.AddComponent<LensingReturnTimer>();
                timer.Arm(duration, () => ReturnLensing(go));
            }
            else
            {
                LensingReturnTimer timer = go.GetComponent<LensingReturnTimer>();
                if (timer != null) timer.Cancel();
            }

            return go;
        }

        public static void ReturnLensing(GameObject go)
        {
            if (go == null) return;
            go.transform.SetParent(null, false);
            go.SetActive(false);
            if (LensingPool.Count < 24) LensingPool.Enqueue(go);
            else Destroy(go);
        }

        /// <summary>
        /// Arranca pedaços do terreno sob o ponto alvo e faz todos orbitarem em espiral ao redor do núcleo!
        /// </summary>
        public static void SpawnOrbitingTerrainDebris(Vector3 orbitCenter, float radius, int count, float duration, bool explodeOutward)
        {
            Material mat = GetSharedDebrisMaterial();
            Color groundColor = SampleGroundTint(orbitCenter);
            Color shadowColor = groundColor * 0.42f;
            shadowColor.a = 1f;

            int clamped = Mathf.Clamp(count, 1, 18);
            for (int i = 0; i < clamped; i++)
            {
                OrbitingTerrainDebris debris = null;
                while (DebrisPool.Count > 0 && debris == null)
                    debris = DebrisPool.Dequeue();

                GameObject go;
                if (debris == null)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = "TerrainDebris_Pooled";
                    Collider col = go.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    MeshRenderer mrNew = go.GetComponent<MeshRenderer>();
                    if (mrNew != null)
                    {
                        mrNew.sharedMaterial = mat;
                        mrNew.shadowCastingMode = ShadowCastingMode.Off;
                        mrNew.receiveShadows = false;
                    }
                    debris = go.AddComponent<OrbitingTerrainDebris>();
                }
                else
                {
                    go = debris.gameObject;
                    go.SetActive(true);
                }

                float ang = (i / (float)clamped) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
                float dist = Random.Range(radius * 0.35f, radius);
                Vector3 startPos = orbitCenter + new Vector3(Mathf.Cos(ang) * dist, -1.4f, Mathf.Sin(ang) * dist);
                if (Physics.Raycast(startPos + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                    startPos = hit.point + Vector3.up * 0.15f;

                go.transform.position = startPos;
                go.transform.rotation = Random.rotation;
                go.transform.localScale = new Vector3(Random.Range(0.22f, 0.55f), Random.Range(0.18f, 0.48f), Random.Range(0.22f, 0.55f));

                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    if (_mpb == null) _mpb = new MaterialPropertyBlock();
                    mr.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, groundColor);
                    _mpb.SetColor(ShadowColorId, shadowColor);
                    _mpb.SetFloat(CrackIntensityId, 0f);
                    mr.SetPropertyBlock(_mpb);
                }

                debris.Launch(orbitCenter, startPos, ang, dist, duration, explodeOutward, d =>
                {
                    if (d == null) return;
                    d.gameObject.SetActive(false);
                    if (DebrisPool.Count < 56) DebrisPool.Enqueue(d);
                    else Destroy(d.gameObject);
                });
            }
        }

        private static Color SampleGroundTint(Vector3 pos)
        {
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                Renderer r = hit.collider.GetComponent<Renderer>();
                if (r != null && r.sharedMaterial != null)
                {
                    if (r.sharedMaterial.HasProperty(BaseColorId))
                        return r.sharedMaterial.GetColor(BaseColorId);
                }
            }
            return new Color(0.42f, 0.34f, 0.24f, 1f);
        }

        private static Material GetSharedLensingMaterial()
        {
            if (_sharedLensingMat != null) return _sharedLensingMat;
            Shader sh = Shader.Find("Custom/MagicWorld/GravitationalLensingDistortion");
            if (sh == null) return null;
            _sharedLensingMat = new Material(sh) { name = "MAT_Runtime_GravitationalLensing" };
            return _sharedLensingMat;
        }

        private static Material GetSharedDebrisMaterial()
        {
            if (_sharedDebrisMat != null) return _sharedDebrisMat;
            Shader sh = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
            _sharedDebrisMat = new Material(sh) { name = "MAT_Runtime_TerrainDebris" };
            return _sharedDebrisMat;
        }
    }

    public sealed class LensingReturnTimer : MonoBehaviour
    {
        private float _expireAt;
        private System.Action _onReturn;
        private bool _armed;

        public void Arm(float duration, System.Action onReturn)
        {
            _expireAt = Time.time + duration;
            _onReturn = onReturn;
            _armed = true;
        }

        public void Cancel() => _armed = false;

        private void Update()
        {
            if (!_armed || Time.time < _expireAt) return;
            _armed = false;
            _onReturn?.Invoke();
        }
    }

    public sealed class OrbitingTerrainDebris : MonoBehaviour
    {
        private Vector3 _center;
        private float _angle;
        private float _startRadius;
        private float _startY;
        private float _elapsed;
        private float _duration;
        private bool _explodeOutward;
        private Vector3 _spinAxis;
        private Vector3 _baseScale;
        private System.Action<OrbitingTerrainDebris> _onDone;

        public void Launch(Vector3 center, Vector3 startPos, float startAngle, float startRadius, float duration, bool explodeOutward, System.Action<OrbitingTerrainDebris> onDone)
        {
            _center = center;
            _angle = startAngle;
            _startRadius = Mathf.Max(0.8f, startRadius);
            _startY = startPos.y;
            _elapsed = 0f;
            _duration = Mathf.Max(0.4f, duration);
            _explodeOutward = explodeOutward;
            _spinAxis = Random.onUnitSphere;
            _baseScale = transform.localScale;
            _onDone = onDone;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            float p = Mathf.Clamp01(_elapsed / _duration);

            if (p >= 1f)
            {
                _onDone?.Invoke(this);
                return;
            }

            // Espiral orbital: arranca do chão, sobe e fecha em direção ao disco de acreção (ou ejeta no final)
            float angularSpeed = Mathf.Lerp(2.8f, 9.5f, p);
            _angle += angularSpeed * dt;

            float radius = _explodeOutward
                ? Mathf.Lerp(_startRadius * 0.4f, _startRadius * 1.55f, p)
                : Mathf.Lerp(_startRadius, 0.35f, p * p);

            float y = _explodeOutward
                ? _startY + Mathf.Sin(p * Mathf.PI) * 3.8f
                : Mathf.Lerp(_startY, _center.y + Mathf.Sin(_angle * 2f) * 0.45f, Mathf.Clamp01(p * 1.4f));

            transform.position = new Vector3(_center.x + Mathf.Cos(_angle) * radius, y, _center.z + Mathf.Sin(_angle) * radius);
            transform.Rotate(_spinAxis, 240f * dt, Space.Self);

            // Fade suave de escala nos últimos 20%
            float scaleFade = p > 0.80f ? Mathf.Lerp(1f, 0f, (p - 0.80f) / 0.20f) : 1f;
            transform.localScale = _baseScale * scaleFade;
        }
    }
}
