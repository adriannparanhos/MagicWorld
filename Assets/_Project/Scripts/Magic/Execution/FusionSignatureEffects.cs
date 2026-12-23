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
                QuadraProjectorBehaviour.InterruptForOwner(target);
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

                case TripleCataclysm.Aurora: // Tempestade Glacial Refratária (6 raios cristalinos)
                    FireRefractionStar(pos, prof, owner, executor, rayCount: 6, dmgMult: 0.38f);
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
            }
        }

        private static IEnumerator SupernovaCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            Vector3 sunCenter = center + Vector3.up * 3.5f;
            GameObject root = new GameObject("Cataclysm_Supernova");
            root.transform.position = sunCenter;

            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            GameObject sunCore = CreateVfxPrimitive(root.transform, "SupernovaSun", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.6f, addMat, new Color(4.5f, 3.6f, 1.2f, 0.95f));
            GameObject ringA = CreateVfxPrimitive(root.transform, "SolarRingA", PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.5f, 0.06f, 1.5f), addMat, new Color(4.0f, 1.8f, 0.2f, 0.85f));
            GameObject ringB = CreateVfxPrimitive(root.transform, "SolarRingB", PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.5f, 0.06f, 1.5f), addMat, new Color(3.2f, 3.2f, 2.0f, 0.85f));
            ringA.transform.localRotation = Quaternion.Euler(28f, 0f, 15f);
            ringB.transform.localRotation = Quaternion.Euler(-35f, 45f, 65f);

            // Fase 1: Sol crescendo rapidamente (0.45s) enquanto puxa levemente o ar ao redor
            float t = 0f;
            const float chargeDur = 0.45f;
            while (t < chargeDur)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / chargeDur);
                float coreScale = Mathf.Lerp(0.8f, 7.2f, p * p);
                sunCore.transform.localScale = Vector3.one * coreScale;
                ringA.transform.localScale = new Vector3(coreScale * 1.6f, 0.08f, coreScale * 1.6f);
                ringB.transform.localScale = new Vector3(coreScale * 1.5f, 0.08f, coreScale * 1.5f);
                ringA.transform.Rotate(0f, 480f * Time.deltaTime, 0f, Space.Self);
                ringB.transform.Rotate(0f, -520f * Time.deltaTime, 0f, Space.Self);
                yield return null;
            }

            // Fase 2: 3 Ondas de Choque Solares gigantes (até 16m) + 8 Raios Perfurantes (24m)
            for (int wave = 0; wave < 3; wave++)
            {
                if (executor == null || !executor.gameObject.activeInHierarchy) break;

                float radius = 10f + wave * 3.0f; // 10m -> 13m -> 16m
                SpellVisualAssembler.SpawnImpactExplosion(prof, sunCenter, scale: 2.0f + wave * 0.35f, withShockwaveDome: true);
                SpellAudioLibrary.PlayImpact(prof, sunCenter);
                ArcaneCombatUtils.SpawnBurst(sunCenter, radius * 0.75f, new Color(1.0f, 0.85f, 0.25f), null);

                if (wave == 0)
                    FireRefractionStar(sunCenter, prof, owner, executor, rayCount: 8, dmgMult: 0.45f, range: 24f);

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

                float shrink = Mathf.Lerp(7.2f, 2.5f, (wave + 1) / 3f);
                sunCore.transform.localScale = Vector3.one * shrink;
                yield return new WaitForSeconds(0.30f);
            }

            Object.Destroy(root);
        }

        private static IEnumerator SingularisCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            Vector3 corePos = center + Vector3.up * 4.0f;
            GameObject root = new GameObject("Cataclysm_Singularis");
            root.transform.position = corePos;

            Shader singShader = Shader.Find("Custom/MagicWorld/SingularityCore") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material voidMat = new Material(singShader);
            if (voidMat.HasProperty("_BaseColor")) voidMat.SetColor("_BaseColor", Color.black);
            if (voidMat.HasProperty("_RimColor")) voidMat.SetColor("_RimColor", new Color(3.2f, 0.8f, 5.5f, 1f));
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            GameObject blackHole = CreateVfxPrimitive(root.transform, "SingularisCore", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.5f, voidMat, Color.black);
            GameObject diskOuter = CreateVfxPrimitive(root.transform, "AccretionDiskOuter", PrimitiveType.Cylinder, Vector3.zero, new Vector3(11.0f, 0.08f, 11.0f), addMat, new Color(2.8f, 0.4f, 4.8f, 0.75f));
            GameObject diskEclipse = CreateVfxPrimitive(root.transform, "EclipseRing", PrimitiveType.Cylinder, Vector3.zero, new Vector3(7.2f, 0.06f, 7.2f), addMat, new Color(3.8f, 3.2f, 1.8f, 0.85f));
            diskOuter.transform.localRotation = Quaternion.Euler(22f, 0f, 12f);
            diskEclipse.transform.localRotation = Quaternion.Euler(-26f, 30f, -18f);

            // Lente gravitacional colossal no disco de acreção + detritos de terreno sendo sugados!
            GameObject lensSphere = EnvironmentalReactionHub.SpawnLensingDistortion(
                root.transform, corePos, scale: 12.5f, ringHdrColor: new Color(2.8f, 0.7f, 5.2f, 1f), strength: 0.14f, swirlSpeed: 5.5f, duration: 0f);
            EnvironmentalReactionHub.SpawnOrbitingTerrainDebris(corePos, 11.5f, count: 16, duration: 2.75f, explodeOutward: false);

            const float activeDur = 2.8f;
            float elapsed = 0f;
            float tickTimer = 0f;

            while (elapsed < activeDur)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                tickTimer -= dt;

                float grow = Mathf.Clamp01(elapsed / 0.35f);
                float pulse = 3.8f * grow + Mathf.Sin(elapsed * 14f) * 0.22f;
                blackHole.transform.localScale = Vector3.one * pulse;
                diskOuter.transform.Rotate(0f, 340f * dt, 0f, Space.Self);
                diskEclipse.transform.Rotate(0f, -440f * dt, 0f, Space.Self);

                if (tickTimer <= 0f && executor != null && executor.gameObject.activeInHierarchy)
                {
                    tickTimer = 0.25f;
                    // Sucção gravitacional massiva (15m) + dispel de barreiras/armadilhas + dreno de mana
                    GravityWellField.ApplyImplosionImpulse(corePos, 15.0f, 14.5f, owner);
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

            // Colapso Cósmico Final (14m de raio + cegueira 2.5s + implosão violenta)
            if (executor != null && executor.gameObject.activeInHierarchy)
            {
                SpellVisualAssembler.SpawnImpactExplosion(prof, corePos, scale: 2.4f, withShockwaveDome: true);
                SpellAudioLibrary.PlayImpact(prof, corePos);
                ArcaneCombatUtils.SpawnBurst(corePos, 11.0f, new Color(0.55f, 0.1f, 1.0f), null);
                GravityWellField.ApplyImplosionImpulse(corePos, 15.0f, 22.0f, owner);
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

            Object.Destroy(voidMat);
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

            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
            const float swampRadius = 11.0f;

            // Poça/Lago ácido gigante no chão
            GameObject poolDisc = CreateVfxPrimitive(root.transform, "MiasmaSwampPool", PrimitiveType.Cylinder,
                Vector3.up * 0.08f, new Vector3(swampRadius * 2f, 0.08f, swampRadius * 2f), addMat, new Color(0.16f, 0.42f, 0.12f, 0.78f));

            // 6 Gêiseres Ácidos distribuídos pelo pântano
            Transform[] geysers = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                float ang = (i / 6f) * Mathf.PI * 2f;
                float dist = (i % 2 == 0) ? 4.2f : 7.8f;
                Vector3 gPos = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                GameObject g = CreateVfxPrimitive(root.transform, $"AcidGeyser_{i}", PrimitiveType.Cylinder,
                    gPos + Vector3.up * 2.2f, new Vector3(1.4f, 2.4f, 1.4f), addMat, new Color(0.28f, 0.85f, 0.18f, 0.65f));
                geysers[i] = g.transform;
            }

            const float duration = 5.5f;
            float elapsed = 0f;
            float tickTimer = 0f;

            while (elapsed < duration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                tickTimer -= dt;

                // Animação borbulhante dos gêiseres ácidos
                for (int i = 0; i < geysers.Length; i++)
                {
                    if (geysers[i] == null) continue;
                    float h = 1.4f + Mathf.Abs(Mathf.Sin(elapsed * 4.2f + i * 1.1f)) * 3.2f;
                    geysers[i].localScale = new Vector3(1.35f, h, 1.35f);
                    Vector3 lp = geysers[i].localPosition;
                    geysers[i].localPosition = new Vector3(lp.x, h, lp.z);
                }

                if (tickTimer <= 0f && executor != null && executor.gameObject.activeInHierarchy)
                {
                    tickTimer = 0.55f;
                    executor.ApplyAreaEffectAuthoritative(groundPos, swampRadius, prof, owner, prof.BaseDamage * 0.24f);
                    ArcaneCombatUtils.SpawnBurst(groundPos + Vector3.up * 1.2f, 5.5f, new Color(0.32f, 0.95f, 0.20f), null);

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

            if (poolDisc != null) poolDisc.SetActive(false);
            Object.Destroy(root);
        }

        private static IEnumerator MonolithCataclysmRoutine(
            Vector3 center, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor)
        {
            GameObject root = new GameObject("Cataclysm_Monolith");
            root.transform.position = center;

            Shader rockShader = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material rockMat = new Material(rockShader);
            if (rockMat.HasProperty("_BaseColor")) rockMat.SetColor("_BaseColor", new Color(0.42f, 0.32f, 0.22f, 1f));
            if (rockMat.HasProperty("_ShadowColor")) rockMat.SetColor("_ShadowColor", new Color(0.18f, 0.12f, 0.08f, 1f));
            if (rockMat.HasProperty("_CrackColor")) rockMat.SetColor("_CrackColor", new Color(1.8f, 1.0f, 0.3f, 1f));
            if (rockMat.HasProperty("_CrackIntensity")) rockMat.SetFloat("_CrackIntensity", 0.65f);

            const int rockCount = 8;
            Transform[] monoliths = new Transform[rockCount];
            for (int i = 0; i < rockCount; i++)
            {
                GameObject m = CreateVfxPrimitive(root.transform, $"GiantMonolith_{i}", PrimitiveType.Cube,
                    Vector3.zero, new Vector3(1.8f, 4.4f, 1.8f), rockMat, Color.white);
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

            // Clímax: Todos os 8 Monolitos colidem violentamente no centro -> Explosão Sísmica Colossal (13m) + Stun 1.2s!
            if (executor != null && executor.gameObject.activeInHierarchy)
            {
                SpellVisualAssembler.SpawnImpactExplosion(prof, center + Vector3.up * 1.5f, scale: 2.5f, withShockwaveDome: true);
                SpellAudioLibrary.PlayImpact(prof, center);
                ArcaneCombatUtils.SpawnBurst(center + Vector3.up * 1.5f, 11.0f, new Color(0.85f, 0.55f, 0.25f), null);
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

            Object.Destroy(rockMat);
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
            for (int i = 0; i < 4; i++)
            {
                yield return new WaitForSeconds(0.24f);
                if (executor == null || !executor.gameObject.activeInHierarchy) yield break;
                float angle = i * (Mathf.PI * 0.5f) + 0.4f;
                Vector3 hitPos = center + new Vector3(Mathf.Cos(angle) * 3.8f, 0f, Mathf.Sin(angle) * 3.8f);
                SpellVisualAssembler.SpawnImpactExplosion(prof, hitPos, scale: 1.1f, withShockwaveDome: false);
                SpellAudioLibrary.PlayImpact(prof, hitPos);
                executor.ApplyAreaEffectAuthoritative(hitPos, 3.8f, prof, owner, prof.BaseDamage * 0.35f);
            }
        }

        private static void FireRefractionStar(
            Vector3 origin, ResolvedElementProfile prof, CombatantIdentity owner, ModularSpellExecutor executor, int rayCount, float dmgMult, float range = 14f)
        {
            Vector3 start = origin + Vector3.up * 0.65f;
            for (int i = 0; i < rayCount; i++)
            {
                float angle = (i / (float)rayCount) * 360f;
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                Vector3 end = start + dir * range;

                if (Physics.Raycast(start, dir, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    CombatantIdentity cid = hit.collider.GetComponentInParent<CombatantIdentity>();
                    if (cid != null && cid != owner)
                        executor.ApplyAreaEffectAuthoritative(end, 1.8f, prof, owner, prof.BaseDamage * dmgMult);
                }

                SpawnRefractionRayVisual(start, end, prof.PrimaryColor);
            }
        }

        private static void SpawnRefractionRayVisual(Vector3 start, Vector3 end, Color color)
        {
            GameObject go = null;
            while (RayPool.Count > 0 && go == null)
                go = RayPool.Dequeue();

            LineRenderer lr;
            if (go == null)
            {
                go = new GameObject("RefractionRay_Pooled");
                lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.14f;
                lr.endWidth = 0.05f;
                lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
            }
            else
            {
                lr = go.GetComponent<LineRenderer>();
                go.SetActive(true);
            }

            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startColor = color;
            lr.endColor = Color.white;

            PooledAutoReturn ret = go.GetComponent<PooledAutoReturn>() ?? go.AddComponent<PooledAutoReturn>();
            ret.Arm(0.28f, () =>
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
                OrbisRockPlate plate = c.GetComponentInParent<OrbisRockPlate>();
                if (plate != null)
                {
                    Object.Destroy(plate.gameObject);
                    shatteredAny = true;
                    continue;
                }
                QuadraZoneBehaviour quadra = c.GetComponentInParent<QuadraZoneBehaviour>();
                if (quadra != null && quadra.gameObject != null)
                {
                    SpellCollisionVolume vol = quadra.GetComponent<SpellCollisionVolume>();
                    if (vol == null || vol.Owner != attacker)
                    {
                        Object.Destroy(quadra.gameObject);
                        shatteredAny = true;
                    }
                }
            }
            if (shatteredAny)
                MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("ESCUDO QUEBRADO!", new Color(1.0f, 0.34f, 0.46f));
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
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            Color col = prof != null ? prof.PrimaryColor : Color.white;

            if (cataclysm == TripleCataclysm.Singularis)
            {
                _savedAmbientIntensity = RenderSettings.ambientIntensity;
                RenderSettings.ambientIntensity = Mathf.Max(0.18f, _savedAmbientIntensity * 0.25f);
                _modifiedAmbient = true;
            }

            int count = cataclysm == TripleCataclysm.Supernova ? 3 : 6;
            _props = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                PrimitiveType shape = cataclysm == TripleCataclysm.Monolith || cataclysm == TripleCataclysm.Aurora
                    ? PrimitiveType.Cube
                    : PrimitiveType.Sphere;
                GameObject go = GameObject.CreatePrimitive(shape);
                go.name = $"CataclysmTelegraphProp_{i}";
                go.transform.SetParent(transform, false);
                Collider c = go.GetComponent<Collider>();
                if (c != null) Destroy(c);

                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.sharedMaterial = addMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(mr, col, col * 3.5f);
                }

                float ang = (i / (float)count) * Mathf.PI * 2f;
                go.transform.localPosition = new Vector3(Mathf.Cos(ang) * 2.8f, 0.4f, Mathf.Sin(ang) * 2.8f);
                go.transform.localScale = cataclysm == TripleCataclysm.Aurora
                    ? new Vector3(0.28f, 1.8f, 0.28f)
                    : (cataclysm == TripleCataclysm.Monolith ? new Vector3(0.65f, 0.95f, 0.65f) : Vector3.one * 0.55f);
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
