using System.Collections;
using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution.Fields;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Executa as assinaturas táticas exclusivas das 21 Fusões Duplas,
    /// o Catalisador Universal do 3º Elemento e os 6 Cataclismos Triplos.
    /// </summary>
    public static class FusionSignatureEffects
    {
        private static readonly Collider[] OverlapBuf = new Collider[32];
        private static readonly Queue<GameObject> RayPool = new Queue<GameObject>(32);
        private static readonly Queue<ObsidianSpikeHazard> SpikePool = new Queue<ObsidianSpikeHazard>(24);

        private static Material _sharedSingularityVoidMat;
        private static Material _sharedMonolithRockMat;
        private static MaterialPropertyBlock _sharedCataclysmMpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCataclysmStatics()
        {
            _sharedSingularityVoidMat = null;
            _sharedMonolithRockMat = null;
            _sharedCataclysmMpb = null;
        }

        private static Material GetSharedSingularityVoidMaterial()
        {
            if (_sharedSingularityVoidMat == null)
            {
                Shader singShader = Shader.Find("Custom/MagicWorld/SingularityCore") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedSingularityVoidMat = new Material(singShader) { name = "MAT_SharedSingularisCore", enableInstancing = true };
            }
            return _sharedSingularityVoidMat;
        }

        private static Material GetSharedMonolithRockMaterial()
        {
            if (_sharedMonolithRockMat == null)
            {
                Shader rockShader = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedMonolithRockMat = new Material(rockShader) { name = "MAT_SharedMonolithRock", enableInstancing = true };
            }
            return _sharedMonolithRockMat;
        }

        /// <summary>
        /// Spawna telegrafia ambiental épica ao redor do conjurador durante os 2s de cast de um Cataclismo Triplo.
        /// Retorna o GameObject raiz (destruído ao fim/interrupção do cast) e restaura atmosfera automaticamente.
        /// </summary>
        public static GameObject SpawnCataclysmCastTelegraph(TripleCataclysm cataclysm, Vector3 casterPos, ResolvedElementProfile prof)
        {
            GameObject root = new GameObject($"CataclysmCastTelegraph_{cataclysm}");
            root.transform.position = casterPos;
            CataclysmCastTelegraphBehaviour beh = root.AddComponent<CataclysmCastTelegraphBehaviour>();
            beh.Initialize(cataclysm, prof);
            return root;
        }

        /// <summary>
        /// Assinaturas em voo (Quasar pulsos rítmicos, Stella/Collapse pré-puxão, Eclipsa dispel).
        /// </summary>
        public static void TickInFlightSignatures(
            Vector3 pos, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor,
            ref float pulseTimer)
        {
            if (prof == null) return;

            // Eclipsa / Singularis: anula projéteis e armadilhas inimigas no trajeto!
            if (prof.NegatesSpells)
            {
                int hits = Physics.OverlapSphereNonAlloc(pos, 2.8f, OverlapBuf, ~0, QueryTriggerInteraction.Collide);
                for (int i = 0; i < hits; i++)
                {
                    Collider c = OverlapBuf[i];
                    if (c == null) continue;
                    SpellTrap trap = c.GetComponentInParent<SpellTrap>();
                    if (trap != null && trap.IsArmed)
                    {
                        Object.Destroy(trap.gameObject);
                        ArcaneCombatUtils.SpawnBurst(pos, 1.4f, prof.PrimaryColor, null);
                    }
                }
            }

            // Quasar: emite pulsos rítmicos de empurrão + flash a cada 0.45s em voo
            if (prof.EmitsRhythmicPulses)
            {
                pulseTimer -= Time.fixedDeltaTime;
                if (pulseTimer <= 0f)
                {
                    pulseTimer = 0.45f;
                    ArcaneCombatUtils.SpawnBurst(pos, 2.6f, prof.PrimaryColor, null);
                    if (executor != null)
                        executor.ApplyAreaEffectAuthoritative(pos, 3.2f, prof, owner, prof.BaseDamage * 0.22f);
                }
            }

            // Stella / Collapse: puxa inimigos próximos em direção ao projétil durante a aproximação
            if (prof.PreImpactPull)
            {
                int hits = Physics.OverlapSphereNonAlloc(pos, 5.5f, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                    if (cid == null || cid == owner) continue;
                    NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                    if (mage != null)
                    {
                        Vector3 pullDir = (pos - cid.transform.position).normalized;
                        mage.RequestApplyExternalPull(pullDir * 6.5f);
                    }
                }
            }
        }

        /// <summary>
        /// Aplica efeitos táticos por alvo dentro de ApplyAreaEffectInternal (Grounding, Silence, ManaBurn, Arena Interrupt, Seismos Stun).
        /// </summary>
        public static void ApplyTargetSignatures(
            ResolvedElementProfile prof, CombatantIdentity target, NetworkMagePlayer targetMage, NetworkCombatant targetNc, Vector3 hitPoint)
        {
            if (prof == null || target == null) return;

            // Lutum / Abyssus / Seismos: derruba magos que estejam voando (counter de Mach 1/2!)
            if (prof.GroundsFlyingTargets && targetMage != null)
            {
                float downForce = prof.Fusion == ElementalFusion.Abyssus ? 28f : 20f;
                targetMage.RequestForceGroundFlight(downForce);
            }

            // Vacuus / Cursed Catalyst: silencia conjuração por 1.5s
            if (prof.SilencesTarget && targetMage != null)
            {
                targetMage.RequestApplySilence(1.5f);
            }

            // Cineris: Chama Negra queima Mana adicional junto com o HP
            if (prof.UnquenchableManaBurn && targetNc != null)
            {
                targetNc.TryConsumeManaOnHost(18f);
            }

            // Arena: rajada abrasiva interrompe canalização + cegueira breve
            if (prof.Fusion == ElementalFusion.Arena)
            {
                ChanneledBeamController.InterruptForOwner(target);
                if (targetMage != null) targetMage.RequestApplyBlind(1.25f);
            }

            // Seismos: onda de choque no chão atordoa brevemente alvos próximos do solo
            if (prof.Fusion == ElementalFusion.Seismos && targetMage != null)
            {
                targetMage.RequestApplyStun(0.75f);
            }

            // Quasar / Supernova / Singularis: flash de cegueira breve
            if (prof.BlindsTarget && prof.Fusion != ElementalFusion.Arena && targetMage != null)
            {
                targetMage.RequestApplyBlind(1.6f);
            }
        }

        /// <summary>
        /// Assinaturas no impacto: Obside (estilhaços no chão + quebra de barreiras), Prisma (refração 3x),
        /// Solis (detonação secundária), Catalisador do 3º Elemento e 6 Cataclismos Triplos.
        /// </summary>
        public static void ExecuteImpactSignatures(
            Vector3 impactPos, Vector3 travelDir, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            if (prof == null || executor == null) return;

            // 1. Obside: deixa 3 estilhaços negros fincados no chão por 6s + quebra barreiras próximas
            if (prof.Fusion == ElementalFusion.Obside)
            {
                SpawnObsidianSpikes(impactPos, prof, owner, executor);
            }

            // 2. Quebra de barreiras próximas (Obside, Seismos, Venenum, Monolith)
            if (prof.BreaksShields)
            {
                ShatterNearbyEnemyBarriers(impactPos, 4.2f, owner);
            }

            // 3. Prisma: refrata 3 rajadas luminosas em estrela a partir do impacto
            if (prof.Fusion == ElementalFusion.Prisma)
            {
                FireRefractionStar(impactPos, prof, owner, executor, rayCount: 3, dmgMult: 0.42f);
            }

            // 4. Solis: detonação superaquecida atrasada (0.4s) no ponto de impacto
            if (prof.Fusion == ElementalFusion.Solis)
            {
                executor.StartCoroutine(DelayedAftershockRoutine(impactPos, 3.6f, 0.40f, prof, owner, executor, 0.55f));
            }

            // 5. Catalisador Universal do 3º Elemento
            if (prof.HasCatalyst)
            {
                ExecuteCatalystImpact(impactPos, prof, owner, executor);
            }

            // 6. Cataclismos Triplos Icônicos
            if (prof.IsCataclysm)
            {
                ExecuteTripleCataclysm(impactPos, prof, owner, executor);
            }
        }

        private static void ExecuteCatalystImpact(Vector3 pos, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            switch (prof.Catalyst)
            {
                case ThirdCircleCatalyst.Volatile: // + Ignis: explosão secundária em cadeia
                    executor.StartCoroutine(DelayedAftershockRoutine(pos, Mathf.Max(3.5f, prof.VoxelExplosionRadius * 1.15f), 0.32f, prof, owner, executor, 0.45f));
                    break;

                case ThirdCircleCatalyst.Colossal: // + Terra: pilar/monolito rochoso temporário no impacto
                    SpawnObsidianSpikes(pos, prof, owner, executor, count: 1, scaleMult: 2.2f);
                    break;

                case ThirdCircleCatalyst.Cyclonic: // + Ventus: rajada ciclônica levantando inimigos
                {
                    int hits = Physics.OverlapSphereNonAlloc(pos, 5.2f, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < hits; i++)
                    {
                        CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                        if (cid == null || cid == owner) continue;
                        NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                        if (mage != null)
                            mage.RequestApplyExternalPull((cid.transform.position - pos).normalized * 8f + Vector3.up * 13f, isVentusKnockback: true);
                    }
                    ArcaneCombatUtils.SpawnBurst(pos + Vector3.up, 4.5f, new Color(0.55f, 1f, 0.9f), null);
                    break;
                }

                case ThirdCircleCatalyst.Refractory: // + Lux: 3 feixes perfurantes em estrela
                    FireRefractionStar(pos, prof, owner, executor, rayCount: 3, dmgMult: 0.40f);
                    break;

                case ThirdCircleCatalyst.Collapse: // + Gravis: implosão gravitacional no impacto
                    GravityWellField.ApplyImplosionImpulse(pos, 6.5f, 14f, owner);
                    break;
            }
        }

        private static void ExecuteTripleCataclysm(Vector3 pos, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            switch (prof.Cataclysm)
            {
                case TripleCataclysm.Cataclysmus: // Chuva de 4 meteoros secundários de magma
                    executor.StartCoroutine(CataclysmusMeteorShowerRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Aurora: // Tempestade Glacial Refratária (6 raios cristalinos + círculos celestes prismáticos)
                    GameObject auroraCircles = new GameObject("Cataclysm_AuroraSkyCircles");
                    auroraCircles.transform.position = pos;
                    LuminousAoECircleBuilder.CreateStackedRitualSkyCircles(auroraCircles.transform, "AuroraStackedCircles", 4.5f, new Color(0.28f, 0.96f, 1.0f), tiers: 4, heightStep: 5.0f, intensity: 3.5f);
                    Object.Destroy(auroraCircles, 3.2f);
                    FireRefractionStar(pos, prof, owner, executor, rayCount: 6, dmgMult: 0.38f, range: 20f);
                    AnimeImpactFX.TriggerAnimeImpactFrame(3, 0.85f);
                    break;

                case TripleCataclysm.Supernova: // Sol gigante crescendo -> 3 ondas de choque (16m) + 8 raios solares (24m)
                    executor.StartCoroutine(SupernovaCataclysmRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Singularis: // Buraco Negro colossal (3.8m) + discos (11m) sugando 15m por 2.8s -> Colapso Cósmico (14m)
                    executor.StartCoroutine(SingularisCataclysmRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Miasma: // Pântano Ácido colossal (11m) por 5.5s com 6 gêiseres ácidos + grounding contínuo
                    executor.StartCoroutine(MiasmaCataclysmRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Monolith: // Tornado de 8 Monolitos gigantes (13m) fechando em espiral -> colisão sísmica no centro!
                    executor.StartCoroutine(MonolithCataclysmRoutine(pos, prof, owner, executor));
                    break;

                // ==================== 29 CATACLISMOS COMPLEMENTARES ====================
                case TripleCataclysm.Caldera:
                    executor.StartCoroutine(ColossalGeyserFieldRoutine(pos, prof, owner, executor, geyserCount: 3, radius: 10.5f, duration: 4.5f, poolCol: new Color(0.85f, 0.25f, 0.05f, 0.75f), geyserCol: new Color(1f, 0.72f, 0.35f, 0.78f), grounds: false, drains: false));
                    break;
                case TripleCataclysm.Sulfur:
                    executor.StartCoroutine(ColossalGeyserFieldRoutine(pos, prof, owner, executor, geyserCount: 4, radius: 10.0f, duration: 4.5f, poolCol: new Color(0.45f, 0.55f, 0.06f, 0.75f), geyserCol: new Color(0.75f, 0.92f, 0.14f, 0.72f), grounds: false, drains: true));
                    break;
                case TripleCataclysm.Tartarus:
                    SpawnObsidianSpikes(pos, prof, owner, executor, count: 5, scaleMult: 1.65f);
                    executor.StartCoroutine(MultiAftershockSequenceRoutine(pos, prof, owner, executor, waves: 2, radius: 9.5f, interval: 0.45f, shatterBarriers: true));
                    break;
                case TripleCataclysm.Vitrifica:
                    executor.StartCoroutine(MultiAftershockSequenceRoutine(pos, prof, owner, executor, waves: 3, radius: 9.0f, interval: 0.38f, shatterBarriers: false));
                    break;
                case TripleCataclysm.Coronam:
                    ShatterNearbyEnemyBarriers(pos, 12f, owner);
                    executor.StartCoroutine(MultiAftershockSequenceRoutine(pos, prof, owner, executor, waves: 2, radius: 11.0f, interval: 0.42f, shatterBarriers: true));
                    break;
                case TripleCataclysm.Erebus:
                    GravityWellField.ApplyImplosionImpulse(pos, 12f, 16f, owner);
                    SpawnObsidianSpikes(pos, prof, owner, executor, count: 6, scaleMult: 1.8f);
                    ShatterNearbyEnemyBarriers(pos, 12f, owner);
                    break;

                case TripleCataclysm.Tempestas:
                case TripleCataclysm.Pyroclast:
                case TripleCataclysm.Cineravortex:
                case TripleCataclysm.Ignisfera:
                case TripleCataclysm.Maelstrom:
                case TripleCataclysm.Noxgelu:
                case TripleCataclysm.Sirocco:
                case TripleCataclysm.Desolatio:
                case TripleCataclysm.Aetherstorm:
                case TripleCataclysm.Voidstorm:
                    executor.StartCoroutine(ColossalVortexStormRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Mirage:
                case TripleCataclysm.Opalis:
                case TripleCataclysm.Obsilux:
                case TripleCataclysm.Astralith:
                case TripleCataclysm.Noxfulgur:
                    executor.StartCoroutine(CrystalRefractionCataclysmRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Hypernova:
                case TripleCataclysm.Hydroflare:
                    executor.StartCoroutine(DysonSupernovaCataclysmRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Oblivion:
                case TripleCataclysm.Leviathan:
                    executor.StartCoroutine(AbyssalCollapseCataclysmRoutine(pos, prof, owner, executor));
                    break;

                case TripleCataclysm.Avalanche:
                case TripleCataclysm.Tectonis:
                case TripleCataclysm.Styx:
                case TripleCataclysm.Tidalux:
                    executor.StartCoroutine(TidalSeismicSurgeRoutine(pos, prof, owner, executor));
                    break;
            }
        }

        private static IEnumerator ColossalGeyserFieldRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor,
            int geyserCount, float radius, float duration, Color poolCol, Color geyserCol, bool grounds, bool drains)
        {
            Vector3 groundPos = center;
            if (Physics.Raycast(center + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
                groundPos = hit.point;

            GameObject root = new GameObject($"Cataclysm_{prof.Cataclysm}");
            root.transform.position = groundPos;

            Fusion.PlayerRef ownerRef = Fusion.PlayerRef.None;
            if (owner != null)
            {
                Fusion.NetworkObject no = owner.GetComponent<Fusion.NetworkObject>();
                if (no != null && no.IsValid)
                    ownerRef = no.StateAuthority != Fusion.PlayerRef.None ? no.StateAuthority : no.InputAuthority;
            }
            bool isLava = prof != null && prof.CreatesMagma;
            EnvironmentalReactionHub.SpawnGroundLiquidPatch(
                groundPos, radius * 0.78f,
                isLava ? MagicWorld.World.SurfaceState.Molten : MagicWorld.World.SurfaceState.Muddy,
                MagicWorld.World.MagicFluidSimulationManager.DefaultFluidLifetime,
                overrideBase: poolCol, overrideEdge: geyserCol, owner: owner, ownerRef: ownerRef);

            // Névoa densa rasteira + vapores tóxicos/vulcânicos borbulhando sobre o fluido 3D real (ZERO cilindros sólidos!)
            Color mistMain = new Color(poolCol.r, poolCol.g, poolCol.b, 0.56f);
            Color mistHighlight = new Color(geyserCol.r, geyserCol.g, geyserCol.b, 0.42f);
            SpawnToxicOrVolcanicMistCloud(root.transform, radius * 0.82f, mistMain, mistHighlight, isVolcanic: isLava);

            float elapsed = 0f, tick = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                tick -= Time.deltaTime;

                if (tick <= 0f && executor != null && executor.gameObject.activeInHierarchy)
                {
                    tick = 0.55f;
                    executor.ApplyAreaEffectAuthoritative(groundPos, radius, prof, owner, prof.BaseDamage * 0.25f);
                    if (grounds || drains)
                    {
                        int hits = Physics.OverlapSphereNonAlloc(groundPos + Vector3.up * 3f, radius, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                        for (int i = 0; i < hits; i++)
                        {
                            CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                            if (cid == null || cid == owner) continue;
                            if (grounds) cid.GetComponent<NetworkMagePlayer>()?.RequestForceGroundFlight(24f);
                            if (drains) cid.GetComponent<NetworkCombatant>()?.TryConsumeManaOnHost(9f);
                        }
                    }
                }
                yield return null;
            }
            Object.Destroy(root);
        }

        private static IEnumerator MultiAftershockSequenceRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor,
            int waves, float radius, float interval, bool shatterBarriers)
        {
            for (int w = 0; w < waves; w++)
            {
                yield return new WaitForSeconds(interval);
                if (executor == null || !executor.gameObject.activeInHierarchy) yield break;
                SpellVisualAssembler.SpawnImpactExplosion(prof, center, scale: 1.6f + w * 0.3f, withShockwaveDome: true);
                SpellAudioLibrary.PlayImpact(prof, center);
                if (shatterBarriers) ShatterNearbyEnemyBarriers(center, radius, owner);
                executor.ApplyAreaEffectAuthoritative(center, radius + w * 1.5f, prof, owner, prof.BaseDamage * 0.45f);
            }
        }

        private static IEnumerator ColossalVortexStormRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            GameObject root = new GameObject($"CataclysmTornado_{prof.Cataclysm}");
            root.transform.position = center;

            PentaSpec spec = PentaTripleRegistry.ResolveForAnyPenta(prof, prof.BaseElement);
            var runtime = root.AddComponent<PentaFluxArchetypeRuntime>();
            runtime.Configure(FluxVisualArchetype.Vortex);
            var parts = TornadoVisualBuilder.BuildTornado(root.transform, prof, spec, baseRadius: 8.5f, addGroundCircle: true);
            runtime.SetTornadoParts(parts);

            const float dur = 3.2f;
            const float dissipateDur = 0.90f;
            float elapsed = 0f, tick = 0f;
            bool startedDissipate = false;
            while (elapsed < dur + dissipateDur)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                tick -= dt;
                if (!startedDissipate && elapsed >= dur)
                {
                    startedDissipate = true;
                    runtime.BeginDissipation(dissipateDur);
                }
                runtime.TickVisual(dt);

                if (!startedDissipate && tick <= 0f && executor != null && executor.gameObject.activeInHierarchy)
                {
                    tick = 0.42f;
                    if (prof.PullsObjects) GravityWellField.ApplyImplosionImpulse(center + Vector3.up * 2f, 14.5f, 18f, owner, affectOwner: true);
                    if (prof.BreaksShields) ShatterNearbyEnemyBarriers(center, 11f, owner);
                    if (prof.ChainLightning) FireRefractionStar(center + Vector3.up * 2f, prof, owner, executor, rayCount: 4, dmgMult: 0.25f, range: 16f);
                    executor.ApplyAreaEffectAuthoritative(center, 12.0f, prof, owner, prof.BaseDamage * 0.24f);
                }
                yield return null;
            }

            if (executor != null && executor.gameObject.activeInHierarchy)
            {
                SpellAudioLibrary.PlayImpact(prof, center);
                executor.ApplyAreaEffectAuthoritative(center, 13.0f, prof, owner, prof.BaseDamage * 0.45f);
            }
            Object.Destroy(root);
        }

        private static IEnumerator CrystalRefractionCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            if (prof.NegatesSpells) ShatterNearbyEnemyBarriers(center, 12f, owner);
            SpawnObsidianSpikes(center, prof, owner, executor, count: 6, scaleMult: 1.5f);
            FireRefractionStar(center + Vector3.up * 0.8f, prof, owner, executor, rayCount: 6, dmgMult: 0.42f, range: 22f);

            yield return new WaitForSeconds(0.45f);
            if (executor == null || !executor.gameObject.activeInHierarchy) yield break;
            SpellVisualAssembler.SpawnImpactExplosion(prof, center, scale: 1.9f, withShockwaveDome: true);
            FireRefractionStar(center + Vector3.up * 1.4f, prof, owner, executor, rayCount: 6, dmgMult: 0.35f, range: 22f);
            executor.ApplyAreaEffectAuthoritative(center, 11.5f, prof, owner, prof.BaseDamage * 0.50f);
        }

        private static IEnumerator DysonSupernovaCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            GameObject root = new GameObject($"CataclysmDysonStar_{prof.Cataclysm}");
            root.transform.position = center;

            PentaSpec spec = PentaTripleRegistry.ResolveForAnyPenta(prof, prof.BaseElement);
            var parts = CollapsingStarVisualBuilder.BuildCollapsingStar(
                root.transform, prof, spec, null,
                baseRadius: 9.2f,
                hoverHeight: 8.5f,
                addGroundCircle: false,
                compactMode: false,
                owner: owner);

            Vector3 corePos = center + Vector3.up * 8.5f;
            float t = 0f;
            while (t < 2.4f)
            {
                t += 0.3f;
                GravityWellField.ApplyImplosionImpulse(corePos, 24.0f, 18f, owner, affectOwner: true);
                if (executor != null && executor.gameObject.activeInHierarchy)
                    executor.ApplyAreaEffectAuthoritative(center, 15.0f, prof, owner, prof.BaseDamage * 0.16f);
                yield return new WaitForSeconds(0.3f);
            }

            // Ruptura da Contenção Dyson -> 14 placas explodem em 3D + Supernova sincronizada com o dano final!
            float breachDur = CollapsingStarDynamicAnimator.DefaultSupernovaCollapseDuration;
            parts.Animator?.BeginDissipation(breachDur);
            yield return new WaitForSeconds(breachDur * 0.54f);

            if (executor != null && executor.gameObject.activeInHierarchy)
            {
                SpellAudioLibrary.PlayImpact(prof, corePos);
                executor.ApplyAreaEffectAuthoritative(center, 16.5f, prof, owner, prof.BaseDamage * 0.90f);
            }

            yield return new WaitForSeconds(breachDur * 0.48f + 0.15f);
            Object.Destroy(root);
        }

        private static IEnumerator AbyssalCollapseCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            Vector3 corePos = center + Vector3.up * 9.5f;
            GameObject root = new GameObject($"CataclysmAbyssalSingularity_{prof.Cataclysm}");
            root.transform.position = corePos;

            PentaSpec spec = PentaTripleRegistry.ResolveForAnyPenta(prof, prof.BaseElement);
            var parts = SingularityVisualBuilder.BuildSingularity(
                root.transform, prof, spec, baseRadius: 8.8f, hoverHeight: 0f, addGroundCircle: false, compactMode: false);

            float t = 0f;
            while (t < 3.15f)
            {
                t += 0.3f;
                GravityWellField.ApplyImplosionImpulse(corePos, 26.0f, 22f, owner, affectOwner: true);
                if (executor != null && executor.gameObject.activeInHierarchy)
                    executor.ApplyAreaEffectAuthoritative(center, 16.0f, prof, owner, prof.BaseDamage * 0.18f);
                yield return new WaitForSeconds(0.3f);
            }

            // Colapso implosivo + Onda de Choque Gravitacional sincronizada com o dano final!
            float collapseDur = SingularityDynamicAnimator.DefaultCollapseDuration;
            parts.DynamicAnimator?.BeginCollapse(collapseDur);
            yield return new WaitForSeconds(collapseDur * SingularityDynamicAnimator.CollapseSnapRatio);

            if (executor != null && executor.gameObject.activeInHierarchy)
            {
                SpellAudioLibrary.PlayImpact(prof, corePos);
                GravityWellField.ApplyImplosionImpulse(corePos, 16.0f, 22f, owner, affectOwner: true);
                executor.ApplyAreaEffectAuthoritative(center, 14.5f, prof, owner, prof.BaseDamage * 0.85f);
            }

            yield return new WaitForSeconds(collapseDur * (1f - SingularityDynamicAnimator.CollapseSnapRatio));
            Object.Destroy(root);
        }

        private static IEnumerator TidalSeismicSurgeRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            for (int wave = 0; wave < 4; wave++)
            {
                if (executor == null || !executor.gameObject.activeInHierarchy) yield break;
                float r = 7.0f + wave * 2.5f;
                SpellVisualAssembler.SpawnImpactExplosion(prof, center, scale: 1.3f + wave * 0.25f, withShockwaveDome: wave == 3);
                SpellAudioLibrary.PlayImpact(prof, center);
                if (prof.NegatesSpells || prof.BreaksShields) ShatterNearbyEnemyBarriers(center, r, owner);
                executor.ApplyAreaEffectAuthoritative(center, r, prof, owner, prof.BaseDamage * 0.30f);

                int hits = Physics.OverlapSphereNonAlloc(center, r, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                    if (cid == null || cid == owner) continue;
                    NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                    if (mage != null)
                    {
                        if (prof.GroundsFlyingTargets) mage.RequestForceGroundFlight(26f);
                        if (wave == 0 && (prof.Cataclysm == TripleCataclysm.Avalanche || prof.Cataclysm == TripleCataclysm.Tectonis))
                            mage.RequestApplyStun(1.0f);
                    }
                }
                yield return new WaitForSeconds(0.38f);
            }
        }

        private static IEnumerator SupernovaCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            Vector3 sunCenter = center + Vector3.up * 2.5f;
            GameObject root = new GameObject("Cataclysm_Supernova");
            root.transform.position = sunCenter;

            // Círculos solares empilhados no céu + anéis de onda de choque (ZERO esfera sólida tampando a espada!)
            LuminousAoECircleBuilder.CreateStackedRitualSkyCircles(root.transform, "SupernovaSkyCircles", 7.0f, new Color(1.0f, 0.72f, 0.14f), tiers: 5, heightStep: 5.5f, intensity: 3.4f);

            // Fase 1: 2 Anéis solares convergentes preparando o pulso de choque (0.32s)
            AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 0.4f, Vector3.up, new Color(2.6f, 1.5f, 0.25f), 4.5f);
            yield return new WaitForSeconds(0.32f);

            // Fase 2: 3 Ondas de Choque Solares gigantes (até 18m) + 8 Raios Perfurantes (28m) + plumas de fogo
            for (int wave = 0; wave < 3; wave++)
            {
                if (executor == null || !executor.gameObject.activeInHierarchy) break;

                float radius = 11.5f + wave * 3.5f; // 11.5m -> 15m -> 18.5m
                SpellVisualAssembler.SpawnImpactExplosion(prof, center + Vector3.up * 0.35f, scale: 1.85f + wave * 0.32f, withShockwaveDome: true);
                SpellAudioLibrary.PlayImpact(prof, sunCenter);
                AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 0.3f, Vector3.up, new Color(2.8f, 1.85f, 0.35f), radius * 0.65f);

                if (wave == 0)
                    FireRefractionStar(sunCenter, prof, owner, executor, rayCount: 8, dmgMult: 0.45f, range: 28f);

                executor.ApplyAreaEffectAuthoritative(center, radius, prof, owner, prof.BaseDamage * (wave == 0 ? 0.60f : 0.35f));

                // Empurrão radial violento + cegueira de flash solar (2.5s)
                int hits = Physics.OverlapSphereNonAlloc(center, radius, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                    if (cid == null || cid == owner) continue;
                    NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                    if (mage != null)
                    {
                        Vector3 pushDir = (cid.transform.position - center).normalized;
                        mage.RequestApplyExternalPull(pushDir * 18f + Vector3.up * 10f, isVentusKnockback: true);
                        mage.RequestApplyBlind(2.5f);
                    }
                }

                yield return new WaitForSeconds(0.32f);
            }

            Object.Destroy(root, 0.8f);
        }

        private static IEnumerator SingularisCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            Vector3 corePos = center + Vector3.up * 11.5f;
            GameObject root = new GameObject("Cataclysm_Singularis");
            root.transform.position = corePos;

            PentaSpec spec = PentaTripleRegistry.ResolveForAnyPenta(prof, prof.BaseElement);
            var parts = SingularityVisualBuilder.BuildSingularity(
                root.transform, prof, spec, baseRadius: 11.5f, hoverHeight: 0f, addGroundCircle: false, compactMode: false);

            const float activeDur = 4.2f;
            float elapsed = 0f;
            float tickTimer = 0f;

            while (elapsed < activeDur)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                tickTimer -= dt;

                if (tickTimer <= 0f && executor != null && executor.gameObject.activeInHierarchy)
                {
                    tickTimer = 0.25f;
                    // Sucção gravitacional massiva (16m) + dispel de barreiras/armadilhas + dreno de mana
                    GravityWellField.ApplyImplosionImpulse(corePos, 16.0f, 16.5f, owner, affectOwner: true);
                    ShatterNearbyEnemyBarriers(center, 12.0f, owner);

                    int hits = Physics.OverlapSphereNonAlloc(corePos, 15.0f, OverlapBuf, ~0, QueryTriggerInteraction.Collide);
                    for (int i = 0; i < hits; i++)
                    {
                        Collider c = OverlapBuf[i];
                        if (c == null) continue;
                        SpellTrap trap = c.GetComponentInParent<SpellTrap>();
                        if (trap != null && trap.IsArmed) Object.Destroy(trap.gameObject);

                        CombatantIdentity cid = c.GetComponentInParent<CombatantIdentity>();
                        if (cid == null || cid == owner) continue;
                        NetworkCombatant nc = cid.GetComponent<NetworkCombatant>();
                        if (nc != null) nc.TryConsumeManaOnHost(6f);
                    }
                    executor.ApplyAreaEffectAuthoritative(center, 10.0f, prof, owner, prof.BaseDamage * 0.14f);
                }

                yield return null;
            }

            // Fase final: Implosão Crítica + Onda de Choque Gravitacional (1.05s) sincronizada com o dano cósmico de 14m + cegueira!
            float collapseDur = SingularityDynamicAnimator.DefaultCollapseDuration;
            parts.DynamicAnimator?.BeginCollapse(collapseDur);
            yield return new WaitForSeconds(collapseDur * SingularityDynamicAnimator.CollapseSnapRatio);

            if (executor != null && executor.gameObject.activeInHierarchy)
            {
                SpellAudioLibrary.PlayImpact(prof, corePos);
                GravityWellField.ApplyImplosionImpulse(corePos, 16.0f, 24.0f, owner, affectOwner: true);
                executor.ApplyAreaEffectAuthoritative(center, 14.0f, prof, owner, prof.BaseDamage * 0.85f);

                int hits = Physics.OverlapSphereNonAlloc(center, 14.0f, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                    if (cid == null || cid == owner) continue;
                    NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                    if (mage != null) mage.RequestApplyBlind(2.5f);
                }
            }

            yield return new WaitForSeconds(collapseDur * (1f - SingularityDynamicAnimator.CollapseSnapRatio));
            Object.Destroy(root);
        }

        private static IEnumerator MiasmaCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            Vector3 groundPos = center;
            if (Physics.Raycast(center + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
                groundPos = hit.point;

            GameObject root = new GameObject("Cataclysm_Miasma");
            root.transform.position = groundPos;

            const float swampRadius = 11.0f;

            // Pântano Ácido REAL 3D (escorre morro abaixo, cai em buracos e corrói agressivamente o terreno por 20s!)
            Fusion.PlayerRef miasmaOwnerRef = Fusion.PlayerRef.None;
            if (owner != null)
            {
                Fusion.NetworkObject no = owner.GetComponent<Fusion.NetworkObject>();
                if (no != null && no.IsValid)
                    miasmaOwnerRef = no.StateAuthority != Fusion.PlayerRef.None ? no.StateAuthority : no.InputAuthority;
            }
            MagicWorld.World.MagicFluidSimulationManager.PourFluid(
                groundPos, swampRadius * 0.56f, 1.85f,
                MagicWorld.World.MagicFluidType.Acid, owner, miasmaOwnerRef,
                MagicWorld.World.MagicFluidSimulationManager.DefaultFluidLifetime);
            LuminousAoECircleBuilder.CreateGroundMagicCircle(root.transform, "MiasmaSwampCircle", swampRadius * 1.02f, new Color(0.32f, 0.96f, 0.22f), out _, intensity: 2.4f);

            // Névoa tóxica densa e rasteira + bolhas/respingos ácidos vivos sobre o veneno líquido no chão (ZERO cilindros!)
            SpawnToxicOrVolcanicMistCloud(
                root.transform,
                swampRadius * 0.88f,
                new Color(0.18f, 0.72f, 0.14f, 0.62f),
                new Color(0.28f, 0.14f, 0.42f, 0.48f),
                isVolcanic: false);

            const float duration = 5.5f;
            float elapsed = 0f;
            float tickTimer = 0f;

            while (elapsed < duration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                tickTimer -= dt;

                if (tickTimer <= 0f && executor != null && executor.gameObject.activeInHierarchy)
                {
                    tickTimer = 0.55f;
                    executor.ApplyAreaEffectAuthoritative(groundPos, swampRadius, prof, owner, prof.BaseDamage * 0.24f);

                    // Derruba quem tentar voar sobre o pântano + lentidão pesada + dreno de mana
                    int hits = Physics.OverlapSphereNonAlloc(groundPos + Vector3.up * 4f, swampRadius, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < hits; i++)
                    {
                        CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                        if (cid == null || cid == owner) continue;
                        NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                        if (mage != null)
                        {
                            mage.RequestForceGroundFlight(26f);
                            mage.RequestApplyControlDebuff(0.45f, 0.50f, 1.0f);
                        }
                        NetworkCombatant nc = cid.GetComponent<NetworkCombatant>();
                        if (nc != null) nc.TryConsumeManaOnHost(7f);
                    }
                }

                yield return null;
            }

            Object.Destroy(root);
        }

        private static void SpawnToxicOrVolcanicMistCloud(Transform parent, float radius, Color primaryMist, Color darkAccent, bool isVolcanic)
        {
            // 1) Banco espesso de névoa tóxica / fumaceira vulcânica pairando baixo sobre o líquido real no chão
            GameObject mistGo = new GameObject(isVolcanic ? "VolcanicSteamBank" : "ToxicFogBank");
            mistGo.SetActive(false);
            mistGo.transform.SetParent(parent, false);
            mistGo.transform.localPosition = Vector3.up * 0.65f;
            ParticleSystem mistPs = mistGo.AddComponent<ParticleSystem>();
            var mm = mistPs.main;
            mm.playOnAwake = false;
            mm.loop = true;
            mm.duration = 2.0f;
            mm.simulationSpace = ParticleSystemSimulationSpace.World;
            mm.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.1f);
            mm.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.85f);
            mm.startSize = new ParticleSystem.MinMaxCurve(radius * 0.26f, radius * 0.52f);
            mm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            mm.startColor = new ParticleSystem.MinMaxGradient(primaryMist, darkAccent);
            mm.maxParticles = 96;

            var mem = mistPs.emission;
            mem.rateOverTime = 30f;

            var msh = mistPs.shape;
            msh.shapeType = ParticleSystemShapeType.Circle;
            msh.radius = radius;
            msh.rotation = new Vector3(-90f, 0f, 0f);

            var mvel = mistPs.velocityOverLifetime;
            mvel.enabled = true;
            mvel.y = new ParticleSystem.MinMaxCurve(0.45f, 1.25f);
            mvel.orbitalY = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            var mnoise = mistPs.noise;
            mnoise.enabled = true;
            mnoise.strength = 0.75f;
            mnoise.frequency = 0.42f;
            mnoise.scrollSpeed = 0.35f;

            var mcol = mistPs.colorOverLifetime;
            mcol.enabled = true;
            Gradient mg = new Gradient();
            mg.SetKeys(
                new[] { new GradientColorKey(primaryMist, 0f), new GradientColorKey(Color.Lerp(primaryMist, darkAccent, 0.55f), 0.55f), new GradientColorKey(darkAccent, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(primaryMist.a, 0.20f), new GradientAlphaKey(primaryMist.a * 0.78f, 0.65f), new GradientAlphaKey(0f, 1f) });
            mcol.color = mg;

            var msz = mistPs.sizeOverLifetime;
            msz.enabled = true;
            msz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.55f, 1.25f), new Keyframe(1f, 1.48f)));

            ParticleSystemRenderer mpsr = mistGo.GetComponent<ParticleSystemRenderer>();
            if (mpsr != null)
            {
                mpsr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                mpsr.shadowCastingMode = ShadowCastingMode.Off;
                mpsr.receiveShadows = false;
            }
            mistGo.SetActive(true);
            mistPs.Play(true);

            // 2) Bolhas e respingos ácidos/magma saltando da superfície líquida (com gravidade)
            GameObject bubGo = new GameObject(isVolcanic ? "LavaBubbles" : "AcidBubblesAndSplashes");
            bubGo.SetActive(false);
            bubGo.transform.SetParent(parent, false);
            bubGo.transform.localPosition = Vector3.up * 0.22f;
            ParticleSystem bubPs = bubGo.AddComponent<ParticleSystem>();
            var bm = bubPs.main;
            bm.playOnAwake = false;
            bm.loop = true;
            bm.duration = 2.0f;
            bm.simulationSpace = ParticleSystemSimulationSpace.World;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            bm.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            bm.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.62f);
            bm.gravityModifier = 0.95f;
            bm.startColor = isVolcanic
                ? new Color(1.0f, 0.52f, 0.10f, 0.95f)
                : new Color(0.42f, 1.0f, 0.20f, 0.92f);
            bm.maxParticles = 84;

            var bem = bubPs.emission;
            bem.rateOverTime = 38f;

            var bsh = bubPs.shape;
            bsh.shapeType = ParticleSystemShapeType.Circle;
            bsh.radius = radius * 0.88f;
            bsh.rotation = new Vector3(-90f, 0f, 0f);

            var bsz = bubPs.sizeOverLifetime;
            bsz.enabled = true;
            bsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.35f, 1.15f), new Keyframe(1f, 0.1f)));

            ParticleSystemRenderer bpsr = bubGo.GetComponent<ParticleSystemRenderer>();
            if (bpsr != null)
            {
                bpsr.sharedMaterial = isVolcanic ? SpellElementFlyweight.GetSharedFireMaterial() : SpellElementFlyweight.GetSharedFluidMaterial();
                bpsr.shadowCastingMode = ShadowCastingMode.Off;
                bpsr.receiveShadows = false;
            }
            bubGo.SetActive(true);
            bubPs.Play(true);
        }

        private static IEnumerator MonolithCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            GameObject root = new GameObject("Cataclysm_Monolith");
            root.transform.position = center;

            Material rockMat = GetSharedMonolithRockMaterial();
            if (_sharedCataclysmMpb == null) _sharedCataclysmMpb = new MaterialPropertyBlock();

            // Círculo sísmico colossal no chão (MaterialPropertyBlock)
            LuminousAoECircleBuilder.CreateGroundMagicCircle(root.transform, "MonolithSeismicCircle", 11.5f, new Color(0.92f, 0.62f, 0.22f), out _, intensity: 3.1f);

            const int rockCount = 8;
            SpellVfxLibrary vfxLib = SpellVfxLibrary.Load();
            Mesh monolithRockMesh = vfxLib != null && vfxLib.cadoFloatingMountainMesh != null
                ? vfxLib.cadoFloatingMountainMesh
                : null;

            Transform[] monoliths = new Transform[rockCount];
            for (int i = 0; i < rockCount; i++)
            {
                GameObject m;
                if (monolithRockMesh != null)
                {
                    m = new GameObject($"GiantMonolith_{i}");
                    m.transform.SetParent(root.transform, false);
                    m.transform.localScale = new Vector3(1.15f, 1.85f, 1.15f);
                    m.AddComponent<MeshFilter>().sharedMesh = monolithRockMesh;
                    MeshRenderer mrSculpt = m.AddComponent<MeshRenderer>();
                    mrSculpt.sharedMaterial = rockMat;
                    mrSculpt.shadowCastingMode = ShadowCastingMode.Off;
                    mrSculpt.receiveShadows = false;
                }
                else
                {
                    m = CreateVfxPrimitive(root.transform, $"GiantMonolith_{i}", PrimitiveType.Cube,
                        Vector3.zero, new Vector3(1.8f, 4.4f, 1.8f), rockMat, Color.white);
                }

                MeshRenderer mr = m.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    _sharedCataclysmMpb.Clear();
                    _sharedCataclysmMpb.SetColor("_BaseColor", new Color(0.42f, 0.34f, 0.25f, 1f));
                    _sharedCataclysmMpb.SetColor("_ShadowColor", new Color(0.17f, 0.13f, 0.10f, 1f));
                    _sharedCataclysmMpb.SetColor("_CrackColor", new Color(0.32f, 0.22f, 0.14f, 1f));
                    _sharedCataclysmMpb.SetFloat("_CrackIntensity", 0.12f);
                    mr.SetPropertyBlock(_sharedCataclysmMpb);
                }
                m.transform.localRotation = Quaternion.Euler(Random.Range(-22f, 22f), Random.Range(0f, 360f), Random.Range(-22f, 22f));
                monoliths[i] = m.transform;
            }

            // Fase 1: 8 Monolitos gigantes orbitando em tornado (9m -> 2.2m) durante 2.4s sugando tudo em 13m
            const float orbitDur = 2.4f;
            float elapsed = 0f;
            float tickTimer = 0f;

            while (elapsed < orbitDur)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                tickTimer -= dt;
                float p = Mathf.Clamp01(elapsed / orbitDur);

                float orbitRadius = Mathf.Lerp(9.2f, 2.0f, p * p);
                float angularSpeed = Mathf.Lerp(3.2f, 8.5f, p);

                for (int i = 0; i < rockCount; i++)
                {
                    float ang = elapsed * angularSpeed + (i / (float)rockCount) * Mathf.PI * 2f;
                    float y = 2.2f + Mathf.Sin(elapsed * 4f + i) * 1.2f + p * 2.5f;
                    monoliths[i].localPosition = new Vector3(Mathf.Cos(ang) * orbitRadius, y, Mathf.Sin(ang) * orbitRadius);
                    monoliths[i].Rotate(90f * dt, 140f * dt, 60f * dt, Space.Self);
                }

                if (tickTimer <= 0f && executor != null && executor.gameObject.activeInHierarchy)
                {
                    tickTimer = 0.35f;
                    GravityWellField.ApplyImplosionImpulse(center + Vector3.up * 2.5f, 13.0f, 15.0f, owner);
                    ShatterNearbyEnemyBarriers(center, 12.0f, owner);
                    executor.ApplyAreaEffectAuthoritative(center, 10.5f, prof, owner, prof.BaseDamage * 0.20f);
                }

                yield return null;
            }

            // Clímax: Todos os 8 Monolitos colidem e DESMORONAM em estilhaços reais de rocha + nuvem pesada de poeira sísmica (ZERO bolinha amarela!)
            if (executor != null && executor.gameObject.activeInHierarchy)
            {
                PentaVisualExtensions.SpawnShatterOrCrumbleDebris(
                    center + Vector3.up * 2.2f,
                    new Color(0.42f, 0.34f, 0.25f, 1f),
                    new Color(0.75f, 0.62f, 0.42f, 1f),
                    isCrystal: false,
                    isDark: false,
                    chunkCount: 24,
                    radius: 4.5f,
                    speed: 17f,
                    chunkScale: 1.15f);
                AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 0.3f, Vector3.up, new Color(1.6f, 1.15f, 0.55f), 8.0f);
                SpellAudioLibrary.PlayImpact(prof, center);
                ShatterNearbyEnemyBarriers(center, 13.0f, owner);
                executor.ApplyAreaEffectAuthoritative(center, 13.0f, prof, owner, prof.BaseDamage * 0.95f);

                int hits = Physics.OverlapSphereNonAlloc(center, 13.0f, OverlapBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    CombatantIdentity cid = OverlapBuf[i] != null ? OverlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                    if (cid == null || cid == owner) continue;
                    NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                    if (mage != null)
                    {
                        mage.RequestForceGroundFlight(28f);
                        mage.RequestApplyStun(1.2f);
                    }
                }
            }

            Object.Destroy(root);
        }

        private static GameObject CreateVfxPrimitive(
            Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Material mat, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (color != Color.white)
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(mr, color, color);
            }
            return go;
        }

        private static IEnumerator DelayedAftershockRoutine(
            Vector3 pos, float radius, float delay, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor, float dmgMult)
        {
            yield return new WaitForSeconds(delay);
            if (executor == null || !executor.gameObject.activeInHierarchy) yield break;
            SpellVisualAssembler.SpawnImpactExplosion(prof, pos, scale: 1.25f, withShockwaveDome: true);
            SpellAudioLibrary.PlayImpact(prof, pos);
            executor.ApplyAreaEffectAuthoritative(pos, radius, prof, owner, prof.BaseDamage * dmgMult);
        }

        private static IEnumerator CataclysmusMeteorShowerRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            // Torre colossal de 5 círculos flamejantes no céu + chuva real de 4 meteoros esculpidos caindo em ângulo (ZERO bolotas laranjas!)
            GameObject skyRoot = new GameObject("Cataclysmus_StackedExplosionCircles");
            skyRoot.transform.position = center;
            LuminousAoECircleBuilder.CreateStackedRitualSkyCircles(
                skyRoot.transform, "CataclysmusSkyTower", baseRadius: 6.2f,
                elementColor: new Color(1.0f, 0.42f, 0.10f), tiers: 5, heightStep: 6.2f, intensity: 3.4f);
            Object.Destroy(skyRoot, 3.4f);

            PentaSpec exitiumSpec = PentaTripleRegistry.ResolveForAnyPenta(prof, MagicElement.Ignis);
            for (int i = 0; i < 4; i++)
            {
                float angle = i * (Mathf.PI * 0.5f) + 0.4f;
                Vector3 hitPos = center + new Vector3(Mathf.Cos(angle) * 5.2f, 0f, Mathf.Sin(angle) * 5.2f);
                Vector3 skyStart = hitPos + new Vector3(Mathf.Cos(angle + 1.2f) * 14f, 44f, Mathf.Sin(angle + 1.2f) * 14f);
                const float fallDur = 0.34f;
                GameObject subMeteor = PentaVisualExtensions.SpawnTypedRainDrop(exitiumSpec, skyStart, hitPos, fallDur, isThirdCircle: true);
                float t = 0f;
                while (t < fallDur)
                {
                    t += Time.deltaTime;
                    if (subMeteor != null)
                        subMeteor.transform.position = Vector3.Lerp(skyStart, hitPos, Mathf.Clamp01(t / fallDur));
                    yield return null;
                }
                if (subMeteor != null) Object.Destroy(subMeteor);
                if (executor == null || !executor.gameObject.activeInHierarchy) yield break;

                AnimeImpactFX.SpawnFiveLayerExplosion(prof, hitPos, scale: i == 3 ? 1.55f : 1.08f, isHeavyOrFusion: true);
                PentaVisualExtensions.SpawnShatterOrCrumbleDebris(
                    hitPos + Vector3.up * 0.8f,
                    new Color(0.16f, 0.06f, 0.04f, 1f),
                    new Color(2.4f, 0.65f, 0.10f, 1f),
                    isCrystal: false, isDark: false, chunkCount: 12, radius: 2.2f, speed: 15f, chunkScale: 0.72f);
                SpellAudioLibrary.PlayImpact(prof, hitPos);
                executor.ApplyAreaEffectAuthoritative(hitPos, 5.2f, prof, owner, prof.BaseDamage * 0.35f);
            }
        }

        private static void FireRefractionStar(
            Vector3 origin, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor, int rayCount, float dmgMult, float range = 14f)
        {
            // Ângulo inicial aleatório + jitter angular + variação vertical -> NUNCA cria uma cruz rígida em '+'!
            float baseAngle = Random.Range(0f, 360f);
            bool isElectric = prof != null && (prof.ChainLightning || prof.Fusion == ElementalFusion.Fulgur || prof.Cataclysm == TripleCataclysm.Aetherstorm);
            Color primaryCol = prof != null ? prof.PrimaryColor : Color.cyan;
            Color secondaryCol = Color.Lerp(primaryCol, Color.white, 0.75f);

            for (int i = 0; i < rayCount; i++)
            {
                float angle = baseAngle + (i / (float)rayCount) * 360f + Random.Range(-22f, 22f);
                float pitch = Random.Range(-10f, 18f);
                Vector3 start = origin + Vector3.up * Random.Range(0.7f, 3.8f);
                Vector3 dir = Quaternion.Euler(pitch, angle, 0f) * Vector3.forward;
                Vector3 end = start + dir * range;

                if (Physics.Raycast(start, dir, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    CombatantIdentity cid = hit.collider.GetComponentInParent<CombatantIdentity>();
                    if (cid != null && cid != owner)
                        executor.ApplyAreaEffectAuthoritative(end, 1.8f, prof, owner, prof.BaseDamage * dmgMult);
                }

                if (isElectric)
                {
                    // Em Olympus / Fulgur: arcos elétricos luminosos fluidos e ramificados em vez de linhas retas em '+'!
                    PentaVisualExtensions.SpawnBranchingLightningBolt(start, end, primaryCol, secondaryCol, width: 0.34f, duration: 0.28f, subForks: 2);
                }
                else
                {
                    SpawnRefractionRayVisual(start, end, primaryCol);
                }
            }
        }

        private static void SpawnRefractionRayVisual(Vector3 start, Vector3 end, Color color)
        {
            GameObject go = null;
            while (RayPool.Count > 0 && go == null)
                go = RayPool.Dequeue();

            LineRenderer lr;
            LineRenderer coreLr;
            const int segs = 12;
            if (go == null)
            {
                go = new GameObject("RefractionRay_Pooled");
                lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = segs;
                lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.numCapVertices = 4;
                lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.25f, 1.0f), new Keyframe(0.85f, 0.45f), new Keyframe(1f, 0.04f));

                GameObject coreGo = new GameObject("FluidLightCore");
                coreGo.transform.SetParent(go.transform, false);
                coreLr = coreGo.AddComponent<LineRenderer>();
                coreLr.useWorldSpace = true;
                coreLr.positionCount = segs;
                coreLr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                coreLr.shadowCastingMode = ShadowCastingMode.Off;
                coreLr.receiveShadows = false;
                coreLr.numCapVertices = 4;
                coreLr.widthCurve = lr.widthCurve;
            }
            else
            {
                lr = go.GetComponent<LineRenderer>();
                Transform coreT = go.transform.Find("FluidLightCore");
                coreLr = coreT != null ? coreT.GetComponent<LineRenderer>() : null;
                go.SetActive(true);
            }

            // Curva orgânica fluida de luz (ondulação senoidal suave + núcleo branco-brilhante!)
            Vector3 delta = end - start;
            Vector3 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector3.forward;
            Vector3 sideA = Vector3.Cross(dir, Vector3.up);
            if (sideA.sqrMagnitude < 0.001f) sideA = Vector3.right;
            sideA.Normalize();
            Vector3 sideB = Vector3.Cross(dir, sideA).normalized;

            float waveAmp = Mathf.Clamp(delta.magnitude * 0.075f, 0.35f, 1.55f);
            float phase = Random.Range(0f, Mathf.PI * 2f);
            float freq = Random.Range(1.6f, 2.8f);
            float arcLift = Random.Range(0.2f, 1.1f);

            lr.positionCount = segs;
            lr.widthMultiplier = 0.52f;
            lr.startColor = Color.Lerp(color, Color.white, 0.35f) * 2.2f;
            lr.endColor = new Color(color.r, color.g, color.b, 0.15f);

            if (coreLr != null)
            {
                coreLr.positionCount = segs;
                coreLr.widthMultiplier = 0.20f;
                coreLr.startColor = Color.white * 3.0f;
                coreLr.endColor = Color.Lerp(color, Color.white, 0.65f) * 1.8f;
            }

            for (int i = 0; i < segs; i++)
            {
                float t = i / (float)(segs - 1);
                float env = Mathf.Sin(t * Mathf.PI);
                Vector3 p = Vector3.Lerp(start, end, t);
                p += sideA * (Mathf.Sin(t * Mathf.PI * freq + phase) * waveAmp * env);
                p += sideB * (Mathf.Cos(t * Mathf.PI * (freq * 0.7f) + phase) * waveAmp * 0.45f * env + arcLift * env);
                lr.SetPosition(i, p);
                if (coreLr != null) coreLr.SetPosition(i, p);
            }

            PooledAutoReturn ret = go.GetComponent<PooledAutoReturn>() ?? go.AddComponent<PooledAutoReturn>();
            ret.Arm(0.32f, () =>
            {
                if (go == null) return;
                go.SetActive(false);
                if (RayPool.Count < 48) RayPool.Enqueue(go);
                else Object.Destroy(go);
            });
        }

        private static void SpawnObsidianSpikes(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor, int count = 3, float scaleMult = 1.0f)
        {
            Material mat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
            for (int i = 0; i < count; i++)
            {
                float ang = (i / (float)Mathf.Max(1, count)) * Mathf.PI * 2f;
                Vector3 offset = count == 1 ? Vector3.zero : new Vector3(Mathf.Cos(ang) * 1.45f, 0f, Mathf.Sin(ang) * 1.45f);
                Vector3 pos = center + offset;
                if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                    pos = hit.point;

                ObsidianSpikeHazard hazard = null;
                while (SpikePool.Count > 0 && hazard == null)
                    hazard = SpikePool.Dequeue();

                GameObject spike;
                if (hazard == null)
                {
                    spike = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    spike.name = "ObsidianSpike_Pooled";
                    Collider col = spike.GetComponent<Collider>();
                    if (col != null) col.isTrigger = true;
                    MeshRenderer mrNew = spike.GetComponent<MeshRenderer>();
                    if (mrNew != null)
                    {
                        mrNew.sharedMaterial = mat;
                        mrNew.shadowCastingMode = ShadowCastingMode.Off;
                        mrNew.receiveShadows = false;
                    }
                    hazard = spike.AddComponent<ObsidianSpikeHazard>();
                }
                else
                {
                    spike = hazard.gameObject;
                    spike.SetActive(true);
                }

                spike.transform.position = pos + Vector3.up * (0.45f * scaleMult);
                spike.transform.rotation = Quaternion.Euler(Random.Range(-16f, 16f), Random.Range(0f, 360f), Random.Range(-16f, 16f));
                spike.transform.localScale = new Vector3(0.32f, 1.15f, 0.32f) * scaleMult;

                MeshRenderer mr = spike.GetComponent<MeshRenderer>();
                if (mr != null)
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(mr, new Color(0.14f, 0.06f, 0.24f), prof.EmissiveColor);

                hazard.Initialize(prof, owner, executor, lifetime: 6.0f, onExpire: h =>
                {
                    if (h == null) return;
                    h.gameObject.SetActive(false);
                    if (SpikePool.Count < 32) SpikePool.Enqueue(h);
                    else Object.Destroy(h.gameObject);
                });
            }
        }

        private static void ShatterNearbyEnemyBarriers(Vector3 center, float radius, CombatantIdentity attacker)
        {
            bool shatteredAny = false;
            int hits = Physics.OverlapSphereNonAlloc(center, radius, OverlapBuf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits; i++)
            {
                Collider c = OverlapBuf[i];
                if (c == null) continue;
                QuadraVallumBehaviour vallum = c.GetComponentInParent<QuadraVallumBehaviour>();
                if (vallum != null && !vallum.IsBroken && vallum.Owner != attacker)
                {
                    vallum.ShatterWall();
                    shatteredAny = true;
                }
            }
            if (shatteredAny)
                MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("MURALHA QUEBRADA!", new Color(1.0f, 0.34f, 0.46f));
        }
    }

    public sealed class PooledAutoReturn : MonoBehaviour
    {
        private float _returnAt;
        private System.Action _callback;
        private bool _armed;

        public void Arm(float delay, System.Action onReturn)
        {
            _returnAt = Time.time + delay;
            _callback = onReturn;
            _armed = true;
        }

        private void Update()
        {
            if (!_armed || Time.time < _returnAt) return;
            _armed = false;
            _callback?.Invoke();
        }
    }

    /// <summary>
    /// Efeito ambiental de 2s ao redor do conjurador durante o cast de um dos 6 Cataclismos Triplos.
    /// </summary>
    public sealed class CataclysmCastTelegraphBehaviour : MonoBehaviour
    {
        private TripleCataclysm _cataclysm;
        private Transform[] _props;
        private float _savedAmbientIntensity;
        private bool _modifiedAmbient;
        private float _elapsed;

        public void Initialize(TripleCataclysm cataclysm, ResolvedElementProfile prof)
        {
            _cataclysm = cataclysm;
            Color col = prof != null ? prof.PrimaryColor : Color.white;

            bool isDarkVoidOrEclipse =
                cataclysm == TripleCataclysm.Singularis ||
                cataclysm == TripleCataclysm.Coronam ||
                cataclysm == TripleCataclysm.Oblivion ||
                cataclysm == TripleCataclysm.Voidstorm ||
                cataclysm == TripleCataclysm.Leviathan ||
                cataclysm == TripleCataclysm.Erebus ||
                cataclysm == TripleCataclysm.Styx ||
                cataclysm == TripleCataclysm.Noxfulgur ||
                cataclysm == TripleCataclysm.Tartarus ||
                cataclysm == TripleCataclysm.Cineravortex ||
                cataclysm == TripleCataclysm.Obsilux ||
                cataclysm == TripleCataclysm.Noxgelu ||
                cataclysm == TripleCataclysm.Desolatio;

            if (cataclysm == TripleCataclysm.Singularis || cataclysm == TripleCataclysm.Coronam)
            {
                _savedAmbientIntensity = RenderSettings.ambientIntensity;
                RenderSettings.ambientIntensity = Mathf.Max(0.18f, _savedAmbientIntensity * 0.28f);
                _modifiedAmbient = true;
            }

            Material voidMat = PentaFluxArchetypeBuilder.GetSharedSingularityMaterial();
            Material vortexMat = PentaFluxArchetypeBuilder.GetSharedVortexScrollMaterial();
            Mesh spikeMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();

            int count = cataclysm == TripleCataclysm.Supernova ? 4 : 6;
            _props = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                GameObject go;
                if (cataclysm == TripleCataclysm.Monolith || cataclysm == TripleCataclysm.Aurora || cataclysm == TripleCataclysm.Opalis || cataclysm == TripleCataclysm.Astralith)
                {
                    go = new GameObject($"CataclysmTelegraphShard_{i}");
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = spikeMesh;
                    MeshRenderer mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = vortexMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mpb.Clear();
                    mpb.SetColor("_BaseColor", col * 1.4f);
                    mpb.SetColor("_SecondaryColor", Color.white * 1.2f);
                    mpb.SetVector("_ScrollSpeed", new Vector4(1.2f, -2.0f, 0f, 0f));
                    mpb.SetFloat("_AlphaFade", 0.85f);
                    mr.SetPropertyBlock(mpb);
                }
                else
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = $"CataclysmTelegraphOrb_{i}";
                    go.transform.SetParent(transform, false);
                    Collider c = go.GetComponent<Collider>();
                    if (c != null) Destroy(c);
                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                        mpb.Clear();
                        if (isDarkVoidOrEclipse)
                        {
                            // Orbes negros eclipsados com borda fina carmesim/violeta (ZERO quadrados amarelos estourados!)
                            mr.sharedMaterial = voidMat;
                            Color rim = cataclysm == TripleCataclysm.Coronam ? new Color(1.9f, 0.34f, 0.62f, 1f) : (col * 2.2f);
                            mpb.SetColor("_RimColor", rim);
                            mpb.SetFloat("_RimPower", 4.2f);
                        }
                        else
                        {
                            mr.sharedMaterial = vortexMat;
                            mpb.SetColor("_BaseColor", col * 1.45f);
                            mpb.SetColor("_SecondaryColor", Color.Lerp(col, Color.white, 0.45f) * 1.35f);
                            mpb.SetVector("_ScrollSpeed", new Vector4(2.2f, -1.8f, 0f, 0f));
                            mpb.SetFloat("_AlphaFade", 0.82f);
                        }
                        mr.SetPropertyBlock(mpb);
                    }
                }

                float ang = (i / (float)count) * Mathf.PI * 2f;
                go.transform.localPosition = new Vector3(Mathf.Cos(ang) * 2.8f, 0.6f, Mathf.Sin(ang) * 2.8f);
                go.transform.localScale = (cataclysm == TripleCataclysm.Monolith || cataclysm == TripleCataclysm.Aurora || cataclysm == TripleCataclysm.Opalis || cataclysm == TripleCataclysm.Astralith)
                    ? new Vector3(0.32f, 1.35f, 0.32f)
                    : Vector3.one * 0.48f;
                _props[i] = go.transform;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            float p = Mathf.Clamp01(_elapsed / 2.0f);
            if (_props == null) return;

            for (int i = 0; i < _props.Length; i++)
            {
                Transform t = _props[i];
                if (t == null) continue;
                float ang = _elapsed * (2.5f + p * 4.5f) + (i / (float)_props.Length) * Mathf.PI * 2f;
                float r = Mathf.Lerp(3.2f, 1.8f, p);
                float y = _cataclysm == TripleCataclysm.Supernova
                    ? 2.2f + p * 2.5f
                    : (0.4f + p * 3.0f + Mathf.Sin(_elapsed * 5f + i) * 0.35f);
                t.localPosition = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                t.Rotate(90f * dt, 180f * dt, 45f * dt, Space.Self);
            }
        }

        private void OnDestroy()
        {
            if (_modifiedAmbient)
                RenderSettings.ambientIntensity = _savedAmbientIntensity;
        }
    }

    /// <summary>
    /// Estilhaço de Obsidiana fincado no chão (dura 6s; causa dano + lentidão ao toque de inimigos; com pooling).
    /// </summary>
    public sealed class ObsidianSpikeHazard : MonoBehaviour
    {
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private float _nextTick;
        private float _expireAt;
        private System.Action<ObsidianSpikeHazard> _onExpire;

        public void Initialize(ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor, float lifetime, System.Action<ObsidianSpikeHazard> onExpire = null)
        {
            _profile = prof;
            _owner = owner;
            _executor = executor;
            _nextTick = 0f;
            _expireAt = Time.time + lifetime;
            _onExpire = onExpire;
        }

        private void Update()
        {
            if (Time.time >= _expireAt)
            {
                if (_onExpire != null) _onExpire(this);
                else Destroy(gameObject);
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (Time.time < _nextTick || other == null) return;
            CombatantIdentity cid = other.GetComponentInParent<CombatantIdentity>();
            if (cid == null || cid == _owner) return;

            _nextTick = Time.time + 0.65f;
            if (_executor != null && _profile != null)
                _executor.ApplyAreaEffectAuthoritative(transform.position, 1.4f, _profile, _owner, _profile.BaseDamage * 0.28f);

            NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
            if (mage != null)
                mage.RequestApplyControlDebuff(0.65f, 0.75f, 1.0f);
        }
    }
}
