using System.Collections;
using System.Collections.Generic;
using MagicWorld.Core;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using MagicWorld.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Consumidor Gravitacional do Cenário Real para o Buraco Negro Gargantua:
    /// - Arranca árvores reais (FlammableTreeVisual), estruturas/ruínas/rochas/menires (DestructibleArcaneProp)
    ///   e arbustos/tocos/troncos do StylizedNatureGenerator próximos, fazendo-os tremer, descolar do chão,
    ///   orbitar no plano do disco de acreção, sofrer espaguetificação perto do horizonte e serem arremessados no colapso!
    /// - Arranca blocos REAIS do terreno (VoxelWorldManager) criando crateras sob o buraco negro e lançando torrões
    ///   de grama/terra/pedra com a cor exata do bloco destruído para a órbita!
    /// - Restaura suavemente os props estáticos do cenário após 24s para manter a arena jogável em partidas longas.
    /// </summary>
    public sealed class SingularityWorldConsumer : MonoBehaviour
    {
        private const int MaxCapturedSceneProps = 22;
        private const int MaxRippedGroundClods = 26;
        private const float PropRespawnDelay = 24f;

        private sealed class CapturedPropEntry
        {
            public UprootedScenePropHandle Handle;
            public Transform Tr;
            public float CaptureTime;
            public float OrbitAngle;
            public float OrbitRadius;
            public float OrbitSpeed;
            public float OrbitHeight;
            public Vector3 TumbleAxis;
            public bool Swallowed;
        }

        private sealed class GroundClodEntry
        {
            public GameObject Go;
            public Transform Tr;
            public Vector3 BaseScale;
            public float Angle;
            public float Radius;
            public float Speed;
            public float Height;
            public Vector3 SpinAxis;
            public Vector3 FlingVel;
            public bool Flung;
            public bool Swallowed;
            public float Age;
        }

        private readonly List<CapturedPropEntry> _capturedProps = new List<CapturedPropEntry>(MaxCapturedSceneProps);
        private readonly List<GroundClodEntry> _groundClods = new List<GroundClodEntry>(MaxRippedGroundClods);

        private Transform _tiltAxis;
        private float _pullRadius = 18f;
        private float _horizonRadius = 1.6f;
        private Color _crackGlowColor = new Color(1.4f, 0.55f, 2.2f, 1f);
        private Material _sharedRockMat;
        private float _scanTimer = 0.12f;
        private float _groundRipTimer = 0.16f;
        private bool _released;
        private bool _isDestroying;

        public void Initialize(Transform tiltAxis, float pullRadius, float horizonRadius, Color crackGlowColor, Material sharedRockMat)
        {
            _tiltAxis = tiltAxis;
            _pullRadius = Mathf.Clamp(pullRadius, 18f, 52f);
            _horizonRadius = Mathf.Clamp(horizonRadius, 1.8f, 7.8f);
            _crackGlowColor = crackGlowColor;
            _sharedRockMat = sharedRockMat;
        }

        /// <summary>
        /// Chamado no instante exato da onda de choque pós-colapso: arremessa árvores, estruturas e torrões para fora!
        /// </summary>
        public void ReleaseAndFlingAll()
        {
            if (_released) return;
            _released = true;

            Vector3 center = transform.position;

            for (int i = 0; i < _capturedProps.Count; i++)
            {
                CapturedPropEntry e = _capturedProps[i];
                if (e == null || e.Handle == null) continue;
                if (e.Swallowed)
                {
                    e.Handle.BeginSwallowedRespawn(PropRespawnDelay);
                }
                else
                {
                    Vector3 outDir = (e.Tr != null ? (e.Tr.position - center) : Random.onUnitSphere);
                    if (outDir.sqrMagnitude < 0.04f) outDir = Random.onUnitSphere;
                    outDir.y = Mathf.Clamp(outDir.y, 0.25f, 0.85f);
                    outDir.Normalize();
                    e.Handle.ReleaseWithFling(outDir * Random.Range(14f, 24f) + Vector3.up * Random.Range(4f, 9f), PropRespawnDelay);
                }
            }
            _capturedProps.Clear();

            for (int i = 0; i < _groundClods.Count; i++)
            {
                GroundClodEntry c = _groundClods[i];
                if (c == null || c.Tr == null || c.Swallowed) continue;
                Vector3 outDir = c.Tr.position - center;
                if (outDir.sqrMagnitude < 0.04f) outDir = Random.onUnitSphere;
                outDir.y = Mathf.Clamp(outDir.y, 0.2f, 0.8f);
                outDir.Normalize();
                c.Flung = true;
                c.FlingVel = outDir * Random.Range(16f, 28f) + Vector3.up * Random.Range(3f, 8f);
                c.Tr.SetParent(null, true);
                Destroy(c.Go, 2.2f);
            }
        }

        private void OnDestroy()
        {
            _isDestroying = true;
            if (!_released)
                ReleaseAndFlingAll();

            for (int i = 0; i < _groundClods.Count; i++)
            {
                if (_groundClods[i] != null && _groundClods[i].Go != null && !_groundClods[i].Flung)
                    Destroy(_groundClods[i].Go);
            }
            _groundClods.Clear();
        }

        private void Update()
        {
            if (_isDestroying) return;
            float dt = Time.deltaTime;
            Vector3 center = transform.position;
            Quaternion diskRot = _tiltAxis != null ? _tiltAxis.rotation : Quaternion.identity;

            if (!_released)
            {
                _scanTimer -= dt;
                if (_scanTimer <= 0f)
                {
                    _scanTimer = 0.26f;
                    ScanAndUprootNearbySceneProps(center);
                }

                _groundRipTimer -= dt;
                if (_groundRipTimer <= 0f)
                {
                    _groundRipTimer = 0.20f;
                    TryRipRealGroundChunk(center);
                }

                StepCapturedSceneProps(center, diskRot, dt);
            }

            StepGroundClods(center, diskRot, dt);
        }

        private void ScanAndUprootNearbySceneProps(Vector3 center)
        {
            if (_capturedProps.Count >= MaxCapturedSceneProps) return;
            float rSq = _pullRadius * _pullRadius;

            // 1) Árvores reais do cenário (FlammableTreeVisual)
            for (int i = 0; i < FlammableTreeVisual.AllTrees.Count && _capturedProps.Count < MaxCapturedSceneProps; i++)
            {
                FlammableTreeVisual tree = FlammableTreeVisual.AllTrees[i];
                if (tree == null || !tree.gameObject.activeInHierarchy) continue;
                Vector3 d = tree.transform.position - center;
                d.y *= 0.45f;
                if (d.sqrMagnitude <= rSq)
                    TryCaptureProp(tree.gameObject, center);
            }

            // 2) Estruturas, Ruínas, Arcos, Pilares, Menires e Rochas reais (DestructibleArcaneProp)
            for (int i = 0; i < DestructibleArcaneProp.AllProps.Count && _capturedProps.Count < MaxCapturedSceneProps; i++)
            {
                DestructibleArcaneProp prop = DestructibleArcaneProp.AllProps[i];
                if (prop == null || !prop.gameObject.activeInHierarchy) continue;
                Vector3 d = prop.transform.position - center;
                d.y *= 0.45f;
                if (d.sqrMagnitude <= rSq)
                    TryCaptureProp(prop.gameObject, center);
            }

            // 3) Arbustos, tocos, troncos, cogumelos e flores do StylizedNatureGenerator
            if (_capturedProps.Count < MaxCapturedSceneProps && StylizedNatureGenerator.Instance != null)
            {
                Transform natRoot = StylizedNatureGenerator.Instance.transform;
                int childCount = natRoot.childCount;
                for (int i = 0; i < childCount && _capturedProps.Count < MaxCapturedSceneProps; i++)
                {
                    Transform ch = natRoot.GetChild(i);
                    if (ch == null || !ch.gameObject.activeInHierarchy) continue;
                    string n = ch.name;
                    if (n.IndexOf("Island", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Lake", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Bridge", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    Vector3 d = ch.position - center;
                    d.y *= 0.45f;
                    if (d.sqrMagnitude <= rSq)
                        TryCaptureProp(ch.gameObject, center);
                }
            }
        }

        private void TryCaptureProp(GameObject targetGo, Vector3 center)
        {
            if (targetGo == null || _capturedProps.Count >= MaxCapturedSceneProps) return;
            UprootedScenePropHandle handle = targetGo.GetComponent<UprootedScenePropHandle>();
            if (handle == null) handle = targetGo.AddComponent<UprootedScenePropHandle>();
            if (!handle.TryClaim()) return;

            Vector3 delta = targetGo.transform.position - center;
            float startDist = Mathf.Max(2.2f, new Vector2(delta.x, delta.z).magnitude);
            float startAng = Mathf.Atan2(delta.z, delta.x);

            // Efeito de poeira/terra explodindo das raízes quando o objeto descola do chão!
            SpawnRootRipDust(targetGo.transform.position);

            _capturedProps.Add(new CapturedPropEntry
            {
                Handle = handle,
                Tr = targetGo.transform,
                CaptureTime = Time.time,
                OrbitAngle = startAng,
                OrbitRadius = startDist,
                OrbitSpeed = Random.Range(1.4f, 2.6f),
                OrbitHeight = delta.y,
                TumbleAxis = Random.onUnitSphere
            });
        }

        private void StepCapturedSceneProps(Vector3 center, Quaternion diskRot, float dt)
        {
            for (int i = _capturedProps.Count - 1; i >= 0; i--)
            {
                CapturedPropEntry e = _capturedProps[i];
                if (e == null || e.Tr == null || e.Handle == null)
                {
                    _capturedProps.RemoveAt(i);
                    continue;
                }
                if (e.Swallowed) continue;

                float age = Time.time - e.CaptureTime;
                if (age < 0.30f)
                {
                    // Fase 1: Tremor violento arrancando as raízes/fundações do chão!
                    float shake = (1f - age / 0.30f) * 0.24f;
                    e.Tr.position = e.Handle.OriginalPosition + Random.insideUnitSphere * shake + Vector3.up * (age * 1.4f);
                    continue;
                }

                // Fase 2: Sobe em espiral até o plano do disco de acreção e acelera conforme se aproxima do horizonte!
                float targetR = Mathf.Max(_horizonRadius * 1.25f, e.OrbitRadius - dt * Mathf.Lerp(1.6f, 4.8f, 1f - Mathf.Clamp01(e.OrbitRadius / _pullRadius)));
                e.OrbitRadius = targetR;
                float keplerBoost = Mathf.Clamp(7.5f / Mathf.Max(1.6f, e.OrbitRadius), 0.9f, 3.8f);
                e.OrbitAngle += e.OrbitSpeed * keplerBoost * dt;
                e.OrbitHeight = Mathf.Lerp(e.OrbitHeight, Random.Range(-0.9f, 0.9f) * Mathf.Clamp01(e.OrbitRadius / 6f), dt * 2.2f);

                Vector3 localOrbit = new Vector3(Mathf.Cos(e.OrbitAngle) * e.OrbitRadius, e.OrbitHeight, Mathf.Sin(e.OrbitAngle) * e.OrbitRadius);
                Vector3 targetPos = center + diskRot * localOrbit;
                e.Tr.position = Vector3.Lerp(e.Tr.position, targetPos, Mathf.Clamp01(dt * 7.5f));
                e.Tr.Rotate(e.TumbleAxis, (120f + keplerBoost * 110f) * dt, Space.World);

                // Espaguetificação progressiva quando entra muito perto do Horizonte de Eventos!
                float nearHorizon = 1f - Mathf.Clamp01((e.OrbitRadius - _horizonRadius * 1.15f) / (_horizonRadius * 1.8f));
                if (nearHorizon > 0.01f)
                {
                    Vector3 origS = e.Handle.OriginalScale;
                    float thin = Mathf.Lerp(1f, 0.08f, nearHorizon);
                    float stretch = Mathf.Lerp(1f, 1.85f, Mathf.Sin(nearHorizon * Mathf.PI));
                    e.Tr.localScale = new Vector3(origS.x * thin, origS.y * stretch * Mathf.Lerp(1f, 0.05f, nearHorizon * nearHorizon), origS.z * thin);
                }

                if (e.OrbitRadius <= _horizonRadius * 1.28f && age > 1.4f)
                {
                    e.Swallowed = true;
                    e.Tr.localScale = Vector3.zero;
                    e.Handle.SetVisualsHidden(true);
                }
            }
        }

        private void TryRipRealGroundChunk(Vector3 center)
        {
            if (_groundClods.Count >= MaxRippedGroundClods) return;

            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(Mathf.Max(1.6f, _horizonRadius * 1.3f), _pullRadius * 0.78f);
            Vector3 probe = new Vector3(center.x + Mathf.Cos(angle) * dist, center.y, center.z + Mathf.Sin(angle) * dist);
            Color clodColor = new Color(0.32f, 0.56f, 0.24f, 1f);
            Vector3 spawnPos = new Vector3(probe.x, Mathf.Max(0.4f, center.y - 2.6f), probe.z);

            VoxelWorldManager vwm = VoxelWorldManager.Instance;
            if (vwm != null && vwm.IsWorldReady)
            {
                float sy = vwm.GetSurfaceHeight(probe.x, probe.z);
                Vector3 samplePt = new Vector3(probe.x, Mathf.Max(0.5f, sy - 0.35f), probe.z);
                BlockType blk = vwm.GetBlockAt(samplePt);
                if (blk != BlockType.Air && blk != BlockType.Bedrock && blk != BlockType.Water)
                {
                    clodColor = GetBlockVisualColor(blk);
                    spawnPos = samplePt + Vector3.up * 0.35f;

                    // Arranca bloco REAL do terreno (criando marcas de sucção sob o Buraco Negro!)
                    if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                        VoxelNetworkManager.Instance.RequestDestroyBlockAt(samplePt);
                    else
                        vwm.DestroyBlockAtLocal(samplePt);
                }
            }
            else if (Physics.Raycast(new Vector3(probe.x, center.y + 12f, probe.z), Vector3.down, out RaycastHit hit, 32f, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos = hit.point + Vector3.up * 0.25f;
            }

            GameObject clod = GameObject.CreatePrimitive(PrimitiveType.Cube);
            clod.name = "Singularity_RippedGroundClod";
            Collider col = clod.GetComponent<Collider>();
            if (col != null) Destroy(col);
            clod.transform.position = spawnPos;
            clod.transform.rotation = Random.rotation;

            float s = Random.Range(0.32f, 0.78f);
            Vector3 baseScale = new Vector3(s * Random.Range(0.75f, 1.45f), s * Random.Range(0.55f, 1.25f), s * Random.Range(0.75f, 1.45f));
            clod.transform.localScale = baseScale * 0.15f;

            MeshRenderer mr = clod.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = _sharedRockMat != null ? _sharedRockMat : SpellElementFlyweight.GetSharedUnlitMaterial();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                TornadoVisualBuilder.ApplySolidRockMpb(mr, clodColor, _crackGlowColor, 0.35f);
            }

            _groundClods.Add(new GroundClodEntry
            {
                Go = clod,
                Tr = clod.transform,
                BaseScale = baseScale,
                Angle = angle,
                Radius = dist,
                Speed = Random.Range(2.2f, 4.4f),
                Height = spawnPos.y - center.y,
                SpinAxis = Random.onUnitSphere
            });
        }

        private void StepGroundClods(Vector3 center, Quaternion diskRot, float dt)
        {
            for (int i = _groundClods.Count - 1; i >= 0; i--)
            {
                GroundClodEntry c = _groundClods[i];
                if (c == null || c.Tr == null)
                {
                    _groundClods.RemoveAt(i);
                    continue;
                }

                c.Age += dt;

                if (c.Flung)
                {
                    c.FlingVel += Vector3.down * (14f * dt);
                    c.Tr.position += c.FlingVel * dt;
                    c.Tr.Rotate(c.SpinAxis, 520f * dt, Space.Self);
                    continue;
                }

                if (c.Swallowed) continue;

                float popIn = Mathf.Clamp01(c.Age / 0.25f);
                c.Radius = Mathf.Max(_horizonRadius * 0.75f, c.Radius - dt * Mathf.Lerp(2.4f, 6.2f, 1f - Mathf.Clamp01(c.Radius / _pullRadius)));
                float kepler = Mathf.Clamp(6.5f / Mathf.Max(1.2f, c.Radius), 1.0f, 4.5f);
                c.Angle += c.Speed * kepler * dt;
                c.Height = Mathf.Lerp(c.Height, Mathf.Sin(c.Angle * 1.3f) * 0.45f, dt * 2.4f);

                Vector3 targetPos = center + diskRot * new Vector3(Mathf.Cos(c.Angle) * c.Radius, c.Height, Mathf.Sin(c.Angle) * c.Radius);
                c.Tr.position = Vector3.Lerp(c.Tr.position, targetPos, Mathf.Clamp01(dt * 9f));
                c.Tr.Rotate(c.SpinAxis, 280f * kepler * dt, Space.Self);

                float swallowT = 1f - Mathf.Clamp01((c.Radius - _horizonRadius * 0.85f) / (_horizonRadius * 1.4f));
                c.Tr.localScale = c.BaseScale * popIn * Mathf.Lerp(1f, 0.05f, swallowT);

                if (c.Radius <= _horizonRadius * 0.92f)
                {
                    c.Swallowed = true;
                    Destroy(c.Go);
                    _groundClods.RemoveAt(i);
                }
            }
        }

        private static Color GetBlockVisualColor(BlockType blk)
        {
            switch (blk)
            {
                case BlockType.Grass:     return new Color(0.32f, 0.62f, 0.22f, 1f);
                case BlockType.Dirt:      return new Color(0.46f, 0.32f, 0.19f, 1f);
                case BlockType.Stone:     return new Color(0.46f, 0.49f, 0.54f, 1f);
                case BlockType.DarkStone: return new Color(0.24f, 0.22f, 0.28f, 1f);
                case BlockType.Wood:      return new Color(0.40f, 0.25f, 0.14f, 1f);
                case BlockType.Leaves:    return new Color(0.22f, 0.56f, 0.22f, 1f);
                case BlockType.Ice:       return new Color(0.55f, 0.90f, 1.00f, 1f);
                default:                  return new Color(0.44f, 0.34f, 0.22f, 1f);
            }
        }

        private static void SpawnRootRipDust(Vector3 pos)
        {
            GameObject go = new GameObject("Singularity_RootRipDust");
            go.SetActive(false);
            go.transform.position = pos + Vector3.up * 0.4f;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.45f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.45f);
            main.startColor = new Color(0.38f, 0.28f, 0.18f, 0.72f);
            main.maxParticles = 14;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.85f;
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 1.5f);
        }
    }

    /// <summary>
    /// Gerencia o estado de um objeto real da cena (árvore, pilar, rocha, arbusto) arrancado por um Buraco Negro
    /// e garante sua restauração limpa na posição original após o tempo de respawn!
    /// </summary>
    public sealed class UprootedScenePropHandle : MonoBehaviour
    {
        private bool _isClaimed;
        private bool _isRespawning;
        private Vector3 _origPos;
        private Quaternion _origRot;
        private Vector3 _origScale;
        private Collider[] _colliders;
        private Renderer[] _renderers;

        public Vector3 OriginalPosition => _origPos;
        public Vector3 OriginalScale => _origScale;

        public bool TryClaim()
        {
            if (_isClaimed || _isRespawning) return false;
            _isClaimed = true;
            _origPos = transform.position;
            _origRot = transform.rotation;
            _origScale = transform.localScale;
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            SetCollidersEnabled(false);
            return true;
        }

        public void SetVisualsHidden(bool hidden)
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null) _renderers[i].enabled = !hidden;
        }

        public void BeginSwallowedRespawn(float respawnDelay)
        {
            if (_isRespawning) return;
            _isRespawning = true;
            SetVisualsHidden(true);
            StartCoroutine(RespawnAfterDelayRoutine(respawnDelay));
        }

        public void ReleaseWithFling(Vector3 velocity, float respawnDelay)
        {
            if (_isRespawning) return;
            _isRespawning = true;
            StartCoroutine(FlingAndRespawnRoutine(velocity, respawnDelay));
        }

        private IEnumerator FlingAndRespawnRoutine(Vector3 vel, float respawnDelay)
        {
            Vector3 spinAxis = Random.onUnitSphere;
            float t = 0f;
            const float flyDur = 1.9f;
            while (t < flyDur)
            {
                float dt = Time.deltaTime;
                t += dt;
                vel += Vector3.down * (16f * dt);
                transform.position += vel * dt;
                transform.Rotate(spinAxis, 260f * dt, Space.World);
                if (t > flyDur * 0.65f)
                {
                    float fade = 1f - Mathf.Clamp01((t - flyDur * 0.65f) / (flyDur * 0.35f));
                    transform.localScale = _origScale * fade;
                }
                yield return null;
            }

            SetVisualsHidden(true);
            yield return StartCoroutine(RespawnAfterDelayRoutine(Mathf.Max(4f, respawnDelay - flyDur)));
        }

        private IEnumerator RespawnAfterDelayRoutine(float delay)
        {
            yield return new WaitForSeconds(delay);

            transform.position = _origPos;
            transform.rotation = _origRot;
            transform.localScale = Vector3.zero;
            SetVisualsHidden(true);
            SetVisualsHidden(false);

            float t = 0f;
            const float growDur = 0.75f;
            while (t < growDur)
            {
                t += Time.deltaTime;
                float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / growDur));
                transform.localScale = _origScale * s;
                yield return null;
            }

            transform.localScale = _origScale;
            SetCollidersEnabled(true);
            _isClaimed = false;
            _isRespawning = false;
        }

        private void SetCollidersEnabled(bool enabled)
        {
            if (_colliders == null) return;
            for (int i = 0; i < _colliders.Length; i++)
                if (_colliders[i] != null) _colliders[i].enabled = enabled;
        }
    }
}
