using System.Collections.Generic;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.World
{
    /// <summary>
    /// Componente de Destrutibilidade Fisica para Pilares, Ruinas Arcanas e Rochas da Arena:
    /// - Reage a Terra / Seismos / Gravis / Fragor arrancando estilhacos fisicos com Rigidbody + gravidade!
    /// - Usa apenas MaterialPropertyBlock sobre material compartilhado (ZERO clonagem).
    /// - Regenera suavemente apos 35s em combates PvP longos para manter cover na arena.
    /// </summary>
    public sealed class DestructibleArcaneProp : MonoBehaviour
    {
        public static readonly List<DestructibleArcaneProp> AllProps = new List<DestructibleArcaneProp>();

        [SerializeField] private float maxIntegrity = 100f;
        [SerializeField] private float respawnSeconds = 35f;
        [SerializeField] private Color debrisColor = new Color(0.54f, 0.56f, 0.60f, 1f);

        private float _integrity;
        private bool _isFractured;
        private float _restoreAt;
        private Vector3 _baseScale;
        private Renderer[] _renderers;
        private Collider[] _colliders;
        private static Material _sharedDebrisMat;
        private static MaterialPropertyBlock _mpb;

        private void Awake()
        {
            _integrity = maxIntegrity;
            _baseScale = transform.localScale;
            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        private void OnEnable()
        {
            if (!AllProps.Contains(this)) AllProps.Add(this);
        }

        private void OnDisable()
        {
            AllProps.Remove(this);
        }

        public void ApplyElementalImpact(Vector3 impactPos, float radius, ResolvedElementProfile prof)
        {
            if (_isFractured || prof == null) return;

            bool heavyEarthOrGrav = prof.BaseElement == MagicElement.Terra
                || prof.BaseElement == MagicElement.Gravis
                || prof.Fusion == ElementalFusion.Seismos
                || prof.Fusion == ElementalFusion.Vulcan
                || prof.Fusion == ElementalFusion.Obside
                || prof.Fusion == ElementalFusion.Stella
                || prof.Cataclysm == TripleCataclysm.Monolith
                || prof.Cataclysm == TripleCataclysm.Cataclysmus
                || prof.IsCataclysm;

            float dmg = heavyEarthOrGrav ? 55f : 22f;
            if (prof.IsCataclysm) dmg = 110f;

            _integrity -= dmg;
            SpawnPhysicalDebrisChunks(impactPos, heavyEarthOrGrav ? 7 : 4, prof.PullsObjects);

            if (_integrity <= 0f)
            {
                FractureProp(impactPos, prof.PullsObjects);
            }
        }

        private void FractureProp(Vector3 impactPos, bool pullInward)
        {
            _isFractured = true;
            _restoreAt = Time.time + respawnSeconds;
            SpawnPhysicalDebrisChunks(transform.position + Vector3.up * 2.0f, 10, pullInward);

            // Rebaixa para toco quebrado / esconde partes superiores mantendo silhueta de ruina
            transform.localScale = new Vector3(_baseScale.x, _baseScale.y * 0.24f, _baseScale.z);
        }

        private void Update()
        {
            if (!_isFractured || Time.time < _restoreAt) return;
            _isFractured = false;
            _integrity = maxIntegrity;
            transform.localScale = _baseScale;
        }

        private void SpawnPhysicalDebrisChunks(Vector3 origin, int count, bool pullInward)
        {
            if (_sharedDebrisMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
                _sharedDebrisMat = new Material(sh) { name = "MAT_SharedDestructibleDebris" };
            }
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            int clamped = Mathf.Clamp(count, 1, 12);
            for (int i = 0; i < clamped; i++)
            {
                GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "ArcaneRuinDebris";
                chunk.transform.position = origin + Random.insideUnitSphere * 1.1f + Vector3.up * 0.8f;
                chunk.transform.rotation = Random.rotation;
                chunk.transform.localScale = new Vector3(
                    Random.Range(0.28f, 0.72f),
                    Random.Range(0.22f, 0.58f),
                    Random.Range(0.28f, 0.72f));

                Renderer r = chunk.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = _sharedDebrisMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_BaseColor", debrisColor);
                    _mpb.SetColor("_ShadowColor", debrisColor * 0.45f);
                    r.SetPropertyBlock(_mpb);
                }

                Rigidbody rb = chunk.AddComponent<Rigidbody>();
                rb.mass = 2.5f;
                Vector3 dir = pullInward
                    ? (origin - chunk.transform.position).normalized * 6.5f + Vector3.up * 5.0f
                    : (chunk.transform.position - origin).normalized * Random.Range(7f, 15f) + Vector3.up * Random.Range(4f, 9f);
                rb.linearVelocity = dir;
                rb.angularVelocity = Random.insideUnitSphere * 8f;

                Destroy(chunk, Random.Range(2.4f, 3.8f));
            }
        }
    }
}
