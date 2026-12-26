using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Construtor visual dedicado para o novo QUADRA (Blender 5.0 + 2 Shaders URP):
    /// - CARCER: Jaula 3D fechada com teto (SM_VFX_Quadra_CarcerCage + QuadraCarcerPrism.shader)
    /// - CATENA: Colar/Grilhão 3D rúnico (SM_VFX_Quadra_CatenaShackle + correntes HDR)
    /// - VALLUM: Muralha/Escudo Defensivo Curvo 3D (SM_VFX_Quadra_VallumWall + QuadraVallumShield.shader)
    /// - Estilhaços físicos 3D (SM_VFX_Quadra_CarcerShard) para Quebra de Contraposto & Shatter Combo!
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem) e ShadowCastingMode.Off.
    /// </summary>
    public static class QuadraVisualBuilder
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
        private static readonly int SolidnessId = Shader.PropertyToID("_Solidness");
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        private static Material _sharedCarcerMat;
        private static Material _sharedVallumMat;
        private static MaterialPropertyBlock _mpb;

        private static MaterialPropertyBlock Mpb => _mpb ?? (_mpb = new MaterialPropertyBlock());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedCarcerMat = null;
            _sharedVallumMat = null;
            _mpb = null;
        }

        public static Material GetSharedCarcerMaterial()
        {
            if (_sharedCarcerMat != null) return _sharedCarcerMat;
            Shader sh = Shader.Find("Custom/MagicWorld/QuadraCarcerPrism")
                        ?? Shader.Find("Universal Render Pipeline/Lit");
            _sharedCarcerMat = new Material(sh) { name = "MAT_Quadra_CarcerPrism_Shared" };
            return _sharedCarcerMat;
        }

        public static Material GetSharedVallumMaterial()
        {
            if (_sharedVallumMat != null) return _sharedVallumMat;
            Shader sh = Shader.Find("Custom/MagicWorld/QuadraVallumShield")
                        ?? Shader.Find("Universal Render Pipeline/Lit");
            _sharedVallumMat = new Material(sh) { name = "MAT_Quadra_VallumShield_Shared" };
            return _sharedVallumMat;
        }

        public struct QuadraPalette
        {
            public Color BaseColor;
            public Color GlowHdr;
            public float Solidness; // 0 = cristal/energia translúcida, 1 = obsidiana/pedra sólida
            public bool IsReflectiveWall;
        }

        public static QuadraPalette ResolvePalette(ResolvedElementProfile profile, MagicElement fallbackElem)
        {
            MagicElement baseEl = profile != null && profile.BaseElement != MagicElement.None ? profile.BaseElement : fallbackElem;
            bool isEarthSolid = baseEl == MagicElement.Terra
                || (profile != null && (profile.HighStructureDurability || profile.Fusion == ElementalFusion.Obside || profile.Fusion == ElementalFusion.Vulcan));
            bool isDark = baseEl == MagicElement.Umbra || (profile != null && (profile.Fusion == ElementalFusion.Obside || profile.Fusion == ElementalFusion.Cineris || profile.Fusion == ElementalFusion.Nihil));
            bool isReflective = baseEl == MagicElement.Lux || (profile != null && (profile.Fusion == ElementalFusion.Prisma || profile.Fusion == ElementalFusion.Crysta));

            Color accent = profile != null ? profile.PrimaryColor : Color.cyan;
            Color baseCol;
            float solidness;

            if (isEarthSolid && isDark)
            {
                baseCol = new Color(0.08f, 0.04f, 0.14f, 1f);
                solidness = 0.96f;
            }
            else if (isEarthSolid)
            {
                baseCol = profile != null && profile.Fusion == ElementalFusion.Vulcan
                    ? new Color(0.20f, 0.08f, 0.05f, 1f)
                    : Color.Lerp(new Color(0.36f, 0.28f, 0.20f, 1f), accent, 0.28f);
                solidness = 0.94f;
            }
            else if (isDark)
            {
                baseCol = new Color(0.09f, 0.03f, 0.18f, 0.92f);
                solidness = 0.72f;
            }
            else
            {
                baseCol = Color.Lerp(accent, Color.white, 0.14f);
                solidness = baseEl == MagicElement.Aqua || baseEl == MagicElement.Lux ? 0.16f : 0.28f;
            }

            return new QuadraPalette
            {
                BaseColor = baseCol,
                GlowHdr = accent * 2.15f,
                Solidness = solidness,
                IsReflectiveWall = isReflective
            };
        }

        public static GameObject CreateCarcerCageMesh(Transform parent, QuadraPalette pal, float radius, float heightScale)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh mesh = lib != null && lib.quadraCarcerCageMesh != null
                ? lib.quadraCarcerCageMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();

            GameObject go = new GameObject("CarcerCageMesh_3D");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = new Vector3(radius, heightScale, radius);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedCarcerMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ApplyCarcerMpb(mr, pal, reveal: 0f, hitFlash: 0f, dissolve: 0f);
            return go;
        }

        public static GameObject CreateCatenaShackleMesh(Transform parent, QuadraPalette pal, float radius)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh mesh = lib != null && lib.quadraCatenaShackleMesh != null
                ? lib.quadraCatenaShackleMesh
                : ProceduralSpellMeshCache.GetAccretionDiskMesh();

            GameObject go = new GameObject("CatenaShackleRing_3D");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * radius;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedCarcerMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ApplyCarcerMpb(mr, pal, reveal: 1f, hitFlash: 0.25f, dissolve: 0f);
            return go;
        }

        public static GameObject CreateVallumWallMesh(Transform parent, QuadraPalette pal, float scaleMult)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh mesh = lib != null && lib.quadraVallumWallMesh != null
                ? lib.quadraVallumWallMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();

            GameObject go = new GameObject("VallumFortressWall_3D");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * scaleMult;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedVallumMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ApplyVallumMpb(mr, pal, reveal: 0f, hitFlash: 0f, dissolve: 0f);
            return go;
        }

        public static void ApplyCarcerMpb(Renderer r, QuadraPalette pal, float reveal, float hitFlash, float dissolve)
        {
            if (r == null) return;
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(BaseColorId, pal.BaseColor);
            b.SetColor(GlowColorId, pal.GlowHdr);
            b.SetFloat(SolidnessId, pal.Solidness);
            b.SetFloat(RevealId, Mathf.Clamp01(reveal));
            b.SetFloat(HitFlashId, Mathf.Clamp01(hitFlash));
            b.SetFloat(DissolveId, Mathf.Clamp01(dissolve));
            r.SetPropertyBlock(b);
        }

        public static void ApplyVallumMpb(Renderer r, QuadraPalette pal, float reveal, float hitFlash, float dissolve)
        {
            if (r == null) return;
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(BaseColorId, pal.BaseColor);
            b.SetColor(GlowColorId, pal.GlowHdr);
            b.SetFloat(SolidnessId, pal.Solidness);
            b.SetFloat(RevealId, Mathf.Clamp01(reveal));
            b.SetFloat(HitFlashId, Mathf.Clamp01(hitFlash));
            b.SetFloat(DissolveId, Mathf.Clamp01(dissolve));
            r.SetPropertyBlock(b);
        }

        /// <summary>
        /// Explode a jaula ou muralha em 18-24 estilhaços 3D reais com gravidade, rotação e dissolve em brasas!
        /// </summary>
        public static void SpawnQuadraShatterShards(Vector3 center, QuadraPalette pal, int count, float spreadRadius, float burstSpeed, bool isShatterCombo)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh shardMesh = lib != null && lib.quadraCarcerShardMesh != null
                ? lib.quadraCarcerShardMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            Material mat = GetSharedCarcerMaterial();

            GameObject root = new GameObject(isShatterCombo ? "QuadraShatterComboBurst" : "QuadraBreakShards");
            root.transform.position = center;

            QuadraShardBurstAnimator anim = root.AddComponent<QuadraShardBurstAnimator>();
            Transform[] shards = new Transform[count];
            Renderer[] rends = new Renderer[count];
            Vector3[] vels = new Vector3[count];
            Vector3[] angVels = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                Vector3 off = Random.insideUnitSphere * spreadRadius;
                off.y = Mathf.Abs(off.y) * 1.15f + 0.35f;
                GameObject sGo = new GameObject($"QuadraShard_{i}");
                sGo.transform.SetParent(root.transform, false);
                sGo.transform.localPosition = off;
                sGo.transform.localRotation = Random.rotation;
                float sc = Random.Range(0.75f, 1.55f) * (isShatterCombo ? 1.25f : 1.0f);
                sGo.transform.localScale = new Vector3(sc, sc * Random.Range(0.9f, 1.45f), sc);

                MeshFilter mf = sGo.AddComponent<MeshFilter>();
                mf.sharedMesh = shardMesh;
                MeshRenderer mr = sGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ApplyCarcerMpb(mr, pal, reveal: 1f, hitFlash: isShatterCombo ? 0.65f : 0.25f, dissolve: 0f);

                shards[i] = sGo.transform;
                rends[i] = mr;
                Vector3 dir = off.sqrMagnitude > 0.05f ? off.normalized : Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.7f + 0.35f;
                vels[i] = dir.normalized * Random.Range(burstSpeed * 0.65f, burstSpeed * 1.30f);
                angVels[i] = new Vector3(Random.Range(-420f, 420f), Random.Range(-420f, 420f), Random.Range(-420f, 420f));
            }

            // Onda de choque + anel extra em Shatter Combo!
            AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 1.2f, Vector3.up, pal.GlowHdr * (isShatterCombo ? 1.8f : 1.1f), spreadRadius * (isShatterCombo ? 2.6f : 1.7f));
            if (isShatterCombo)
            {
                AnimeImpactFX.TriggerAnimeImpactFrame(2, 0.78f);
                AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 1.4f, (Vector3.up + Vector3.right * 0.45f).normalized, Color.white * 2.8f, spreadRadius * 2.2f);
            }

            anim.Launch(shards, rends, vels, angVels, pal, lifetime: 1.35f);
        }
    }

    public sealed class QuadraShardBurstAnimator : MonoBehaviour
    {
        private Transform[] _shards;
        private Renderer[] _rends;
        private Vector3[] _vels;
        private Vector3[] _angVels;
        private QuadraVisualBuilder.QuadraPalette _pal;
        private float _lifetime = 1.35f;
        private float _elapsed;

        public void Launch(Transform[] shards, Renderer[] rends, Vector3[] vels, Vector3[] angVels, QuadraVisualBuilder.QuadraPalette pal, float lifetime)
        {
            _shards = shards;
            _rends = rends;
            _vels = vels;
            _angVels = angVels;
            _pal = pal;
            _lifetime = Mathf.Max(0.5f, lifetime);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            float u = Mathf.Clamp01(_elapsed / _lifetime);
            float diss = Mathf.Clamp01((u - 0.35f) / 0.65f);
            float flash = Mathf.Clamp01(1f - u * 4.5f);

            if (_shards != null)
            {
                for (int i = 0; i < _shards.Length; i++)
                {
                    if (_shards[i] == null) continue;
                    _vels[i] += Vector3.down * (16.5f * dt);
                    _shards[i].position += _vels[i] * dt;
                    _shards[i].Rotate(_angVels[i] * dt, Space.Self);
                    QuadraVisualBuilder.ApplyCarcerMpb(_rends[i], _pal, reveal: 1f, hitFlash: flash, dissolve: diss);
                }
            }

            if (_elapsed >= _lifetime)
                Destroy(gameObject);
        }
    }
}
