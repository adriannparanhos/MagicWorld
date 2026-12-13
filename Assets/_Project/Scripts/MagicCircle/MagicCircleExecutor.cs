using MagicWorld.ArcaneCircuit;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.MagicCircle
{
    /// <summary>
    /// Executa um CompiledCircleSpell: projeta o holograma 3D na ponta do cajado e dispara
    /// a física correspondente (Colapso, Jato Contínuo de Anel Aberto, Núcleo Projétil, Barreira Fixa ou Vórtice).
    /// </summary>
    public sealed class MagicCircleExecutor : MonoBehaviour
    {
        [Header("Material (URP Lit)")]
        [SerializeField] private Material baseUrpMaterial;

        [Header("Audio Clips (A.M.P. DEMO)")]
        [SerializeField] private AudioClip castClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private AudioClip whooshClip;
        [SerializeField] private AudioClip magicClip;
        [SerializeField] private AudioClip healClip;

        public void Execute(
            CompiledCircleSpell compiled,
            CombatantIdentity owner,
            Vector3 staffOrigin,
            Vector3 aimDirection,
            Vector3 aimPoint)
        {
            if (compiled == null || compiled.source == null) return;

            Vector3 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector3.forward;
            Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Vector3 ownerPos = owner != null ? owner.transform.position : staffOrigin;
            Color color = compiled.analysis.primaryColor;

            // Registra fusão descoberta se houver
            if (compiled.analysis.reaction.isFusion)
            {
                ElementalReactionResolver.MarkDiscovered(compiled.analysis.reaction.kind);
            }

            // Projeta o holograma 3D do círculo desenhado na ponta do cajado (~0.6s)
            MagicCircleHologram3D.Spawn(compiled.source, staffOrigin, dir, color);

            // 1. COLAPSO / BACKFIRE ou CONFLITO CINÉTICO
            if (compiled.collapsesOnCaster)
            {
                AudioController.PlayClip3D(explosionClip != null ? explosionClip : impactClip, staffOrigin, 1f);
                ArcaneCombatUtils.SpawnBurst(staffOrigin, 3.2f, color, baseUrpMaterial);
                ArcaneCombatUtils.ApplyImpulse(owner, -flatFwd * 15f + Vector3.up * 11f);
                ArcaneCombatUtils.DamageSelf(owner, Mathf.Clamp(compiled.damage * 0.45f, 8f, 22f), compiled.source.normalizedTrigger);
                return;
            }

            if (compiled.triggersOverloadRecoil)
            {
                ArcaneCombatUtils.ApplyImpulse(owner, -flatFwd * 10f + Vector3.up * 6f);
            }

            // 2. Cura pura (Lux em anel fechado sem setas)
            if (compiled.isPureHeal && owner != null)
            {
                owner.GetComponent<HealthComponent>()?.Heal(Mathf.Clamp(compiled.damage + 16f, 18f, 48f));
                ArcaneCombatUtils.SpawnBurst(ownerPos + Vector3.up, 2.2f, color, baseUrpMaterial);
                AudioController.PlayClip3D(healClip != null ? healClip : magicClip, ownerPos, 0.9f);
                return;
            }

            // 3. ANEL ABERTO -> VAZAMENTO DIRECIONADO (Jato/Cone contínuo da ponta do cajado)
            if (compiled.isJetLeak)
            {
                AudioController.PlayClip3D(whooshClip != null ? whooshClip : castClip, staffOrigin, 0.95f);
                MagicCircleJetStream.Spawn(compiled, owner, staffOrigin, dir, color, baseUrpMaterial, explosionClip);
                return;
            }

            // 4. ANEL FECHADO -> Constrói um ArcaneCircuitBlueprint equivalente e delega para o núcleo físico único!
            ArcaneCircuitExecutor circuitExec = GetComponent<ArcaneCircuitExecutor>();
            if (circuitExec != null)
            {
                ArcaneCircuitBlueprint adapter = BuildCircuitAdapter(compiled);
                circuitExec.Execute(adapter, owner, staffOrigin, dir, aimPoint);
                return;
            }

            // Fallback direto se ArcaneCircuitExecutor não estiver presente
            ArcaneCombatUtils.SpawnBurst(aimPoint, compiled.radius, color, baseUrpMaterial);
            AudioController.PlayClip3D(castClip, staffOrigin, 0.85f);
        }

        private static ArcaneCircuitBlueprint BuildCircuitAdapter(CompiledCircleSpell compiled)
        {
            CircuitStage s1 = new CircuitStage();
            if (compiled.source.glyphs != null)
            {
                for (int i = 0; i < compiled.source.glyphs.Count; i++)
                {
                    ArcaneElement el = compiled.source.glyphs[i].element;
                    if (!s1.elements.Contains(el)) s1.elements.Add(el);
                }
            }

            if (compiled.isFixedTrap)
            {
                s1.vectors.Add(ArcaneVector.Sisto);
            }
            else
            {
                s1.vectors.Add(ArcaneVector.Impello);
                if (compiled.analysis.concentration01 >= 0.6f) s1.vectors.Add(ArcaneVector.Pressio);
            }

            if (compiled.hasVortexPull || compiled.hasOrbitalPush)
            {
                s1.vectors.Add(ArcaneVector.Gyrum);
            }

            ArcaneCircuitBlueprint bp = new ArcaneCircuitBlueprint
            {
                rawPhrase = compiled.source.spellName,
                incantation = compiled.source.spellName,
                displayName = compiled.source.spellName,
                primaryStage = s1,
                trigger = !compiled.isFixedTrap && compiled.analysis.concentration01 < 0.55f ? CircuitTrigger.Tactus : CircuitTrigger.None,
                secondaryStage = new CircuitStage(),
                manaCost = compiled.manaCost,
                cooldown = compiled.cooldown,
                damage = compiled.damage,
                radius = compiled.radius,
                speed = compiled.speed,
                durationSeconds = compiled.duration,
                coreScale = compiled.coreScale,
                validation = new CircuitValidationReport
                {
                    status = CircuitValidationStatus.Stable,
                    reason = compiled.analysis.summary
                }
            };

            bp.primaryStage.reaction = compiled.analysis.reaction;
            if (bp.trigger == CircuitTrigger.Tactus)
            {
                bp.secondaryStage.vectors.Add(ArcaneVector.Expando);
            }
            return bp;
        }
    }

    /// <summary>
    /// Jato/cone contínuo gerado por um Anel de Contenção Aberto (Vazamento Direcionado).
    /// Acompanha o conjurador disparando rajadas contínuas de partículas e dano em cone pela abertura.
    /// </summary>
    public sealed class MagicCircleJetStream : MonoBehaviour
    {
        private CompiledCircleSpell _compiled;
        private CombatantIdentity _owner;
        private Transform _cameraTransform;
        private Color _color;
        private Material _material;
        private AudioClip _tickClip;
        private float _remaining;
        private float _tickTimer;

        public static void Spawn(
            CompiledCircleSpell compiled,
            CombatantIdentity owner,
            Vector3 origin,
            Vector3 dir,
            Color color,
            Material material,
            AudioClip tickClip)
        {
            GameObject go = new GameObject($"JetStream_{compiled.source.spellName}");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(dir);

            ProceduralShapeFactory.AttachProceduralVfx(go, "fire", color);

            MagicCircleJetStream jet = go.AddComponent<MagicCircleJetStream>();
            jet._compiled = compiled;
            jet._owner = owner;
            jet._cameraTransform = owner != null ? owner.GetComponentInChildren<Camera>()?.transform : null;
            jet._color = color;
            jet._material = material;
            jet._tickClip = tickClip;
            jet._remaining = Mathf.Clamp(compiled.duration * 0.7f, 2.0f, 4.5f);
            jet._tickTimer = 0.05f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _remaining -= dt;
            if (_remaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 dir = _cameraTransform != null ? _cameraTransform.forward : transform.forward;
            if (_cameraTransform != null)
            {
                transform.position = _cameraTransform.position + dir * 1.1f - _cameraTransform.up * 0.15f;
                transform.rotation = Quaternion.LookRotation(dir);
            }

            _tickTimer -= dt;
            if (_tickTimer > 0f) return;
            _tickTimer = 0.22f;

            // Cone damage along the jet stream (up to 14m)
            float coneRange = Mathf.Clamp(_compiled.radius * 2.4f, 9f, 16f);
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (!ArcaneCombatUtils.IsEnemy(_owner, c)) continue;

                Vector3 toTarget = (c.transform.position + Vector3.up * 0.9f) - transform.position;
                float dist = toTarget.magnitude;
                if (dist > coneRange || dist < 0.2f) continue;

                float dot = Vector3.Dot(dir, toTarget / dist);
                if (dot >= 0.82f) // ~35 deg cone
                {
                    ArcaneCombatUtils.Damage(c, _compiled.damage * 0.35f, c.transform.position + Vector3.up, _owner, _compiled.source.normalizedTrigger);
                    ArcaneCombatUtils.ApplyImpulse(c, dir * 5f + Vector3.up * 1.5f);
                }
            }

            // Visual globule surging down the jet
            GameObject glob = ProceduralShapeFactory.CreateShape(
                "sphere", transform.position + dir * 1.5f, Vector3.one * 0.45f, _color, false, false, _material);
            Destroy(glob.GetComponent<Collider>());
            Rigidbody rb = glob.GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.linearVelocity = dir * 24f;
            Destroy(glob, 0.55f);
        }
    }
}
