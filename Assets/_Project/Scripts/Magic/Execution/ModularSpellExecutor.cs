using System.Collections;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using MagicWorld.World;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Motor Físico Modular Oficial:
    /// Executa 1..3 círculos (Orbis/Trias/Penta/Quadra/Saltus/Custos), 7 Elementos e 21 Fusões,
    /// 5 Trajetórias Táticas (Vor/Sequor/Spargo/Reverbero/Redeo),
    /// 3 Localizações (Locus/Surgo/Cado), Modos (Flux/Pulsus/Fragor) e Armadilhas (Porta).
    /// Todas as magias são instantâneas (sem delay Tardus).
    /// Dano, cura, congelamento, impulsos e destruição de voxels rodam exclusivamente no Host.
    /// </summary>
    public sealed class ModularSpellExecutor : MonoBehaviour
    {
        public void ExecuteSpell(SpellBlueprint blueprint, CombatantIdentity owner, Vector3 castOrigin, Vector3 aimDir, Vector3 aimPoint, int castSeed = 0)
        {
            if (blueprint == null || blueprint.IsEmpty) return;
            blueprint.Sanitize();

            ResolvedElementProfile profile = ElementalFusionResolver.Resolve(blueprint);

            // Modo PORTA: planta armadilha sincronizada (SpellTrap) no terreno mirado
            if (blueprint.outerTrigger == OuterRingTrigger.Porta)
            {
                PlantPortaTrap(blueprint, profile, owner, castOrigin, aimDir, aimPoint, castSeed);
                return;
            }

            ExecuteResolvedSpell(blueprint, owner, castOrigin, aimDir, aimPoint, castSeed, powerScale: 1f);
        }

        public void ExecuteResolvedSpell(SpellBlueprint blueprint, CombatantIdentity owner, Vector3 castOrigin, Vector3 aimDir, Vector3 aimPoint, int castSeed = 0, float powerScale = 1f)
        {
            if (blueprint == null || blueprint.IsEmpty) return;
            ResolvedElementProfile profile = ElementalFusionResolver.Resolve(blueprint);
            if (!Mathf.Approximately(powerScale, 1f))
                profile = profile.CloneWithPowerScale(powerScale);
            StartCoroutine(ExecuteCirclesRoutine(blueprint, profile, owner, castOrigin, aimDir, aimPoint, castSeed, powerScale));
        }

        /// <summary>
        /// Encaminha payloads de OnHitTrigger pelo NetworkSpellCaster autoritativo em GameMode.Shared
        /// (garantindo sincronia 100% exata do ponto de impacto entre todos os jogadores) com fallback local offline.
        /// </summary>
        public void DispatchTriggerPayloadAuthoritative(SpellBlueprint payload, CombatantIdentity owner, Vector3 hitPos, Vector3 hitDir, int seed, float powerScale = 0.85f)
        {
            if (payload == null || payload.IsEmpty) return;

            NetworkSpellCaster netCaster = owner != null ? owner.GetComponent<NetworkSpellCaster>() : GetComponent<NetworkSpellCaster>();
            if (netCaster != null)
            {
                netCaster.DispatchTriggeredPayloadAuthoritative(payload, hitPos, hitDir, seed, powerScale);
                return;
            }

            if (!IsCasterOwner(owner)) return;
            ExecuteResolvedSpell(payload, owner, hitPos, hitDir, hitPos, seed, powerScale);
        }

        private void PlantPortaTrap(SpellBlueprint bp, ResolvedElementProfile profile, CombatantIdentity owner, Vector3 castOrigin, Vector3 aimDir, Vector3 aimPoint, int castSeed)
        {
            Vector3 trapPos = aimPoint;
            if (Physics.Raycast(castOrigin, aimDir.normalized, out RaycastHit hit, 36f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    trapPos = hit.point;
            }
            if (trapPos.sqrMagnitude < 0.001f)
                trapPos = (owner != null ? owner.transform.position : castOrigin) + aimDir.normalized * 6f;

            NetworkSpellCaster netCaster = owner != null ? owner.GetComponent<NetworkSpellCaster>() : GetComponent<NetworkSpellCaster>();
            Fusion.PlayerRef casterRef = Fusion.PlayerRef.None;
            if (netCaster != null && netCaster.Object != null && netCaster.Object.IsValid)
                casterRef = netCaster.Object.StateAuthority != Fusion.PlayerRef.None ? netCaster.Object.StateAuthority : netCaster.Object.InputAuthority;

            SpawnSyncedSpellTrap(bp, owner, netCaster, casterRef, trapPos, aimDir, castSeed != 0 ? castSeed : Random.Range(1, int.MaxValue), castSeed);
        }

        public SpellTrap SpawnSyncedSpellTrap(
            SpellBlueprint bp,
            CombatantIdentity owner,
            NetworkSpellCaster casterNetwork,
            Fusion.PlayerRef casterRef,
            Vector3 groundPos,
            Vector3 forwardDir,
            int trapId,
            int castSeed)
        {
            ResolvedElementProfile profile = ElementalFusionResolver.Resolve(bp);
            GameObject trapGo = new GameObject($"SpellTrap_{profile.DialectWord}_{trapId}");
            trapGo.transform.position = groundPos;
            SpellTrap trap = trapGo.AddComponent<SpellTrap>();
            trap.Initialize(bp, profile, owner, this, casterNetwork, casterRef, groundPos, forwardDir, trapId, castSeed);
            Debug.Log($"[ModularSpellExecutor] Instanciada SpellTrap ({profile.DialectWord}) id={trap.TrapId} em {trap.transform.position} | lifeTime=45s");
            return trap;
        }

        public const float HostPulsePowerScale = 0.50f;
        public const float SingleTriggerPowerScale = 0.85f;
        public const float MultiTriggerPowerScale = 0.55f;
        public const float ThirdCircleCastDuration = 2.0f;

        private bool _isCastingThirdCircle;
        public bool IsCastingThirdCircle => _isCastingThirdCircle;

        private IEnumerator ExecuteCirclesRoutine(SpellBlueprint bp, ResolvedElementProfile profile, CombatantIdentity owner, Vector3 castOrigin, Vector3 aimDir, Vector3 aimPoint, int castSeed, float powerScale = 1f)
        {
            int count = bp.circles.Count;
            bool isThirdCircleRoot = count >= 3 && Mathf.Approximately(powerScale, 1f);

            // MAGIA PROIBIDA SECRETA DOOM (6-6-6): Ritual de 3.0s com silêncio + 3 sinos + Olho Abissal no céu!
            if (isThirdCircleRoot && profile != null && profile.Cataclysm == TripleCataclysm.Doom)
            {
                bool doomCompleted = false;
                DoomCataclysmBehaviour.SkyRiftVisualHandle skyRiftHandle = null;
                Vector3 initialTarget = aimPoint.sqrMagnitude > 0.01f ? aimPoint : (owner != null ? owner.transform.position + aimDir.normalized * 16f : castOrigin);
                yield return StartCoroutine(DoomForbiddenCastRoutine(owner, initialTarget, (ok, rift) =>
                {
                    doomCompleted = ok;
                    skyRiftHandle = rift;
                }));
                if (!doomCompleted) yield break;

                // Atualiza ponto mirado ao final das 3 badaladas do sino
                NetworkMagePlayer doomMage = owner != null ? owner.GetComponent<NetworkMagePlayer>() : null;
                if (doomMage != null && doomMage.PlayerCamera != null && doomMage.PlayerCamera.enabled)
                {
                    doomMage.GetCrosshairAim(out castOrigin, out aimDir, out aimPoint, 75f);
                }

                Vector3 climaxCenter = aimPoint.sqrMagnitude > 0.01f ? aimPoint : initialTarget;
                GameObject doomGo = new GameObject("DoomForbiddenCataclysm");
                DoomCataclysmBehaviour doomBehaviour = doomGo.AddComponent<DoomCataclysmBehaviour>();
                doomBehaviour.Launch(skyRiftHandle, climaxCenter, profile, owner, this, castSeed, IsCasterOwner(owner));
                yield break;
            }

            // Magias de 3º Círculo exigem tempo de conjuração (2.0s) com animação épica + círculo ritual!
            if (isThirdCircleRoot)
            {
                bool castCompleted = false;
                yield return StartCoroutine(GrandThirdCircleCastRoutine(bp, profile, owner, ok => castCompleted = ok));
                if (!castCompleted) yield break;

                // Atualiza mira/origem após o tempo de conjuração para disparar onde o jogador está mirando agora
                NetworkMagePlayer mage = owner != null ? owner.GetComponent<NetworkMagePlayer>() : null;
                if (mage != null && mage.PlayerCamera != null && mage.PlayerCamera.enabled)
                {
                    mage.GetCrosshairAim(out castOrigin, out aimDir, out aimPoint, 65f);
                }

                // Poder destrutivo e escala ampliados para magias de 3º Círculo!
                if (profile != null)
                {
                    profile.ScaleMultiplier = Mathf.Max(profile.ScaleMultiplier, 1.85f);
                    profile.VoxelExplosionRadius = Mathf.Clamp(profile.VoxelExplosionRadius * 1.75f, 3.0f, 8.5f);
                    profile.BaseDamage *= 1.35f;
                }
            }

            CircleCombineMode link01 = bp.GetLinkMode(0);
            CircleCombineMode link12 = bp.GetLinkMode(1);

            // 1. Conector 0->1 é GATILHO (OnHitTrigger): C0 executa sozinho e carrega C1(..C2 com link12) no impacto!
            if (link01 == CircleCombineMode.OnHitTrigger && count >= 2)
            {
                MagicCircleData primaryCircle = bp.circles[0];
                ResolvedElementProfile primaryProf = ElementalFusionResolver.GetBaseProfile(
                    primaryCircle.element != MagicElement.None ? primaryCircle.element : MagicElement.Ignis);
                if (!Mathf.Approximately(powerScale, 1f))
                    primaryProf = primaryProf.CloneWithPowerScale(powerScale);

                CircleCombineMode subLink = count >= 3 && link12 == CircleCombineMode.OnHitTrigger
                    ? CircleCombineMode.OnHitTrigger
                    : CircleCombineMode.Fusion;
                SpellBlueprint payload = BuildSubPayload(bp, startIndex: 1, subLink);
                Vector3 origin = ResolveOrigin(primaryCircle.location, castOrigin, aimPoint);
                Vector3 dir = ResolveLaunchDirection(primaryCircle.location, origin, aimDir, aimPoint);
                ExecuteSingleCircle(bp, primaryCircle, primaryProf, owner, origin, dir, aimPoint, castSeed, onHitPayload: payload);
                yield break;
            }

            // 2. Conector 0->1 é FUSÃO, mas há um 3º círculo ligado por GATILHO (link12)!
            // Ex: (Aqua + Ventus = Glacies) [Fusion] -> [OnHitTrigger] -> Penta Gravis!
            if (count >= 3 && link01 == CircleCombineMode.Fusion && link12 == CircleCombineMode.OnHitTrigger)
            {
                MagicCircleData fusedPrimaryCircle = bp.circles[0];
                ResolvedElementProfile fusedPrimaryProf = ElementalFusionResolver.ResolveFusedRange(bp.circles, 0, 2);
                if (!Mathf.Approximately(powerScale, 1f))
                    fusedPrimaryProf = fusedPrimaryProf.CloneWithPowerScale(powerScale);

                SpellBlueprint tailPayload = BuildSubPayload(bp, startIndex: 2, CircleCombineMode.Fusion);
                Vector3 origin = ResolveOrigin(fusedPrimaryCircle.location, castOrigin, aimPoint);
                Vector3 dir = ResolveLaunchDirection(fusedPrimaryCircle.location, origin, aimDir, aimPoint);
                ExecuteSingleCircle(bp, fusedPrimaryCircle, fusedPrimaryProf, owner, origin, dir, aimPoint, castSeed, onHitPayload: tailPayload);
                yield break;
            }

            // 3. Modo FUSÃO / EMPILHAMENTO completo (1, 2 ou 3 círculos em Fusion):
            MagicCircleData fusedCircle = bp.circles[0];
            Vector3 fusedOrigin = ResolveOrigin(fusedCircle.location, castOrigin, aimPoint);
            Vector3 fusedDir = ResolveLaunchDirection(fusedCircle.location, fusedOrigin, aimDir, aimPoint);
            ExecuteSingleCircle(bp, fusedCircle, profile, owner, fusedOrigin, fusedDir, aimPoint, castSeed, onHitPayload: null);
            yield break;
        }

        private IEnumerator GrandThirdCircleCastRoutine(SpellBlueprint bp, ResolvedElementProfile prof, CombatantIdentity owner, System.Action<bool> onComplete)
        {
            _isCastingThirdCircle = true;
            NetworkMagePlayer mage = owner != null ? owner.GetComponent<NetworkMagePlayer>() : null;
            NetworkCombatant combatant = owner != null ? owner.GetComponent<NetworkCombatant>() : null;
            if (mage != null) mage.TriggerGrandCastAnimation(ThirdCircleCastDuration);

            // Telegrafia épica de Cataclismo Triplo (Banner na HUD + Som Grave Arcano + Efeito Ambiental de 2s)
            GameObject cataclysmTelegraph = null;
            if (prof != null && prof.IsCataclysm && owner != null)
            {
                string bannerTitle = !string.IsNullOrEmpty(prof.DialectWord) ? prof.DialectWord : prof.Cataclysm.ToString();
                MagicWorld.Magic.UI.CombatEventBannerHUD.ShowCataclysmBanner(prof.Cataclysm, prof.DisplayName, prof.PrimaryColor, bannerTitle);
                SpellAudioLibrary.PlayCataclysmCastBoom(owner.transform.position);
                cataclysmTelegraph = FusionSignatureEffects.SpawnCataclysmCastTelegraph(prof.Cataclysm, owner.transform.position, prof);
            }

            // Spawna Torre Monumental de 5 Círculos Mágicos HDR Empilhados ao redor e acima do mago (estilo Explosion / Ritual 3º Círculo!)
            Color exactElemCol = LuminousAoECircleBuilder.ResolveExactElementColor(prof);
            GameObject ritualRoot = new GameObject($"GrandThirdCircleRitual_{prof?.DialectWord ?? "Arcane"}");
            GameObject stackedTower = LuminousAoECircleBuilder.CreateStackedRitualSkyCircles(
                ritualRoot.transform,
                "GrandRitualStackedTower",
                baseRadius: prof != null && prof.IsCataclysm ? 3.8f : 2.8f,
                elementColor: exactElemCol,
                tiers: 5,
                heightStep: prof != null && prof.IsCataclysm ? 4.8f : 3.4f,
                intensity: 3.4f);

            float elapsed = 0f;
            bool cancelled = false;
            while (elapsed < ThirdCircleCastDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float p = Mathf.Clamp01(elapsed / ThirdCircleCastDuration);

                if (owner == null || (combatant != null && combatant.IsDead) || (mage != null && (mage.IsStunned || mage.IsFrozen)))
                {
                    cancelled = true;
                    break;
                }

                // Lentidão tática enquanto canaliza magia de 3º círculo
                if (mage != null && IsCasterOwner(owner))
                    mage.RequestApplyControlDebuff(0.35f, 0.55f, 0.25f);

                ritualRoot.transform.position = owner.transform.position;
                if (cataclysmTelegraph != null) cataclysmTelegraph.transform.position = owner.transform.position;
                if (stackedTower != null)
                {
                    float s = Mathf.Lerp(0.32f, 1.18f, 1f - (1f - p) * (1f - p));
                    stackedTower.transform.localScale = Vector3.one * s;
                    stackedTower.transform.Rotate(0f, (42f + p * 110f) * dt, 0f, Space.Self);
                }

                yield return null;
            }

            if (cataclysmTelegraph != null) Destroy(cataclysmTelegraph);
            Destroy(ritualRoot);
            _isCastingThirdCircle = false;
            onComplete?.Invoke(!cancelled);
        }

        /// <summary>
        /// Ritual proibido de 3.0s exclusivo de DOOM (6-6-6):
        /// - Silencia a música da arena instantaneamente (terror psicológico)
        /// - Exibe faixa preta minimalista "D O O M" tremendo na tela (sem explicação)
        /// - 3 badaladas graves de sino de catedral (t=0s, 1s, 2s) + Sub-Bass Drop
        /// - Rasga lentamente o Olho Abissal 3D no céu em penumbra carmesim-negra
        /// - Interrompível se o mago for atordoado, congelado ou abatido antes da 3ª badalada!
        /// </summary>
        private IEnumerator DoomForbiddenCastRoutine(
            CombatantIdentity owner,
            Vector3 initialArenaTarget,
            System.Action<bool, DoomCataclysmBehaviour.SkyRiftVisualHandle> onComplete)
        {
            _isCastingThirdCircle = true;
            NetworkMagePlayer mage = owner != null ? owner.GetComponent<NetworkMagePlayer>() : null;
            NetworkCombatant combatant = owner != null ? owner.GetComponent<NetworkCombatant>() : null;
            Vector3 ownerPos = owner != null ? owner.transform.position : initialArenaTarget;

            // 1) Silêncio absoluto na música da arena + Banner preto "D O O M" + 1ª badalada + Sub-Bass Drop
            ArenaMusicManager.Instance?.DuckForSeconds(9.8f, fadeOutSec: 0.12f, fadeInSec: 2.2f);
            MagicWorld.Magic.UI.CombatEventBannerHUD.ShowDoomBanner(DoomCataclysmBehaviour.CastDuration + 0.55f);
            SpellAudioLibrary.PlayDoomCathedralBell(ownerPos, tollIndex: 0);
            SpellAudioLibrary.PlayDoomSubBassDrop(ownerPos);

            // Levita o conjurador exposto no ar durante os 3.0s de ritual
            if (mage != null)
            {
                mage.TriggerGrandCastAnimation(DoomCataclysmBehaviour.CastDuration);
                if (IsCasterOwner(owner))
                    mage.RequestAnchorHover(DoomCataclysmBehaviour.CastDuration + 0.15f);
            }

            // 2) Abre a Fenda Dimensional / Olho Abissal no céu + penumbra carmesim-negra
            DoomCataclysmBehaviour.SkyRiftVisualHandle skyRift = DoomCataclysmBehaviour.SpawnSkyRiftOverhead(initialArenaTarget);

            // Selo proibido carmesim-negro girando sob o conjurador
            GameObject casterSealRoot = new GameObject("DoomCasterRitualSeal");
            casterSealRoot.transform.position = ownerPos;
            GameObject casterTower = LuminousAoECircleBuilder.CreateStackedRitualSkyCircles(
                casterSealRoot.transform,
                "DoomRitualStackedCircles",
                baseRadius: 4.4f,
                elementColor: new Color(0.92f, 0.05f, 0.14f, 1f),
                tiers: 3,
                heightStep: 3.6f,
                intensity: 3.4f);

            float elapsed = 0f;
            bool bell2Played = false;
            bool bell3Played = false;
            bool cancelled = false;

            while (elapsed < DoomCataclysmBehaviour.CastDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float u = Mathf.Clamp01(elapsed / DoomCataclysmBehaviour.CastDuration);

                if (owner == null || (combatant != null && combatant.IsDead) || (mage != null && (mage.IsStunned || mage.IsFrozen)))
                {
                    cancelled = true;
                    break;
                }

                // 2ª badalada em 1.0s e 3ª badalada em 2.0s com tremores crescentes
                if (!bell2Played && elapsed >= 1.0f)
                {
                    bell2Played = true;
                    SpellAudioLibrary.PlayDoomCathedralBell(owner.transform.position, tollIndex: 1);
                    if (NetworkMagePlayer.LocalPlayer != null)
                        NetworkMagePlayer.LocalPlayer.TriggerCameraMicroShake(0.14f, 0.28f);
                }
                if (!bell3Played && elapsed >= 2.0f)
                {
                    bell3Played = true;
                    SpellAudioLibrary.PlayDoomCathedralBell(owner.transform.position, tollIndex: 2);
                    if (NetworkMagePlayer.LocalPlayer != null)
                        NetworkMagePlayer.LocalPlayer.TriggerCameraMicroShake(0.24f, 0.34f);
                }

                // Rasga o Olho Abissal progressivamente de fenda fina (0.04) até totalmente escancarado (1.0)
                float openAmt = Mathf.SmoothStep(0.03f, 1.0f, u);
                if (skyRift != null)
                {
                    skyRift.ApplyEyeState(openAmt, pulseIntensity: 0.6f + u * 1.2f, slitWidth: Mathf.Lerp(0.14f, 0.10f, u), alpha: 1.0f);
                    if (skyRift.PenumbraToken >= 0)
                        EclipsePenumbraAtmosphereController.SetWeight(skyRift.PenumbraToken, Mathf.SmoothStep(0.15f, 1.0f, u), isCrimson: true);
                    if (skyRift.HaloRingTransform != null)
                        skyRift.HaloRingTransform.Rotate(0f, (18f + u * 35f) * dt, 0f, Space.Self);
                }

                casterSealRoot.transform.position = owner.transform.position;
                if (casterTower != null)
                    casterTower.transform.Rotate(0f, -(45f + u * 120f) * dt, 0f, Space.Self);

                yield return null;
            }

            Destroy(casterSealRoot);
            _isCastingThirdCircle = false;

            if (cancelled)
            {
                MagicWorld.Magic.UI.CombatEventBannerHUD.HideDoomBannerImmediate();
                ArenaMusicManager.Instance?.CancelDuckAndRestore(1.2f);
                MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("DOOM INTERROMPIDO!", new Color(1f, 0.35f, 0.35f), 1.8f);
                if (skyRift != null) StartCoroutine(DoomCataclysmBehaviour.CollapseInterruptedRiftRoutine(skyRift));
                onComplete?.Invoke(false, null);
                yield break;
            }

            onComplete?.Invoke(true, skyRift);
        }

        private static SpellBlueprint BuildSubPayload(SpellBlueprint bp, int startIndex, CircleCombineMode subMode)
        {
            SpellBlueprint payload = new SpellBlueprint
            {
                outerTrigger = OuterRingTrigger.Clavis,
                combineMode = subMode,
                secondaryCombineMode = CircleCombineMode.Fusion
            };
            for (int i = startIndex; i < bp.circles.Count; i++)
                payload.circles.Add(bp.circles[i].Clone());
            payload.Sanitize();
            return payload;
        }

        private void BindHostToPassenger(ISpellHost host, SpellBlueprint passengerPayload, CombatantIdentity owner, int seedBase, float pulsePowerScale = HostPulsePowerScale)
        {
            int pulseCounter = 0;
            bool fireOnExpireOnly = passengerPayload.PrimaryCircle != null && passengerPayload.PrimaryCircle.effectMode == SpellEffectMode.Fragor
                && passengerPayload.PrimaryCircle.shape == InvocationShape.Penta;

            if (!fireOnExpireOnly)
            {
                host.OnHostPulse += (emitPos, emitDir) =>
                {
                    if (this == null || !gameObject.activeInHierarchy) return;
                    pulseCounter++;
                    if (pulseCounter > 8) return; // Limite de segurança contra spam infinito
                    Vector3 aimPt = emitPos + (emitDir.sqrMagnitude > 0.001f ? emitDir.normalized : Vector3.forward) * 20f;
                    // Divisão justa de potência por pulso (evita multiplicação abusiva de DPS em Orbis/Custos/Penta Host)
                    ExecuteResolvedSpell(passengerPayload, owner, emitPos, emitDir, aimPt, seedBase + pulseCounter * 7, pulsePowerScale);
                };
            }
            else
            {
                host.OnHostExpired += expirePos =>
                {
                    if (this == null || !gameObject.activeInHierarchy) return;
                    ExecuteResolvedSpell(passengerPayload, owner, expirePos, Vector3.forward, expirePos, seedBase + 99, SingleTriggerPowerScale);
                };
            }
        }

        private ISpellHost ExecuteSingleCircle(SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner, Vector3 origin, Vector3 dir, Vector3 aimPoint, int castSeed, SpellBlueprint onHitPayload = null)
        {
            Debug.Log($"[ModularSpellExecutor] Instanciando forma {circle.shape} ({circle.effectMode}, {circle.trajectory}, {circle.location}) com elemento {prof.DialectWord} em {origin} | TriggerPayload={(onHitPayload != null)}");
            SpellAudioLibrary.PlayCast(prof, origin);
            SpellVisualAssembler.SpawnCastMuzzleFlash(prof, origin, dir);
            SpellCameraFeedback.NotifySpellCast(owner, bp, circle, prof);

            // Dispara variação de animação Mixamo adequada ao arquétipo conjurado (Quick / Heavy / Area / Channel)
            if (owner != null)
            {
                NetworkMagePlayer casterMage = owner.GetComponent<NetworkMagePlayer>();
                if (casterMage != null)
                {
                    int castStyle = 0; // 0=Quick (1H Magic Attack)
                    float channelDur = 0f;
                    if (circle.shape == InvocationShape.Penta)
                        castStyle = 2; // 2=Area (2H Cast Spell)
                    else if ((circle.shape == InvocationShape.Trias && circle.effectMode == SpellEffectMode.Flux) ||
                             circle.shape == InvocationShape.Quadra)
                    {
                        castStyle = 3; // 3=Channel (1H Cast Spell)
                        channelDur = circle.shape == InvocationShape.Trias
                            ? (prof != null && prof.IsFluxTriple ? ComputeFluxDuration(bp, prof) : 1.4f)
                            : 0.75f;
                    }
                    else if (circle.effectMode == SpellEffectMode.Fragor || circle.effectMode == SpellEffectMode.Muta || (prof != null && prof.IsFusion))
                        castStyle = 1; // 1=Heavy (2H Magic Attack)

                    casterMage.TriggerCastAnimation(castStyle, channelDur);
                }
            }

            // Conjurar Lux (ex: Orbis Lux) remove imediatamente Cegueira de Umbra!
            if (owner != null && (circle.element == MagicElement.Lux || (prof != null && prof.BaseElement == MagicElement.Lux)))
            {
                NetworkMagePlayer ownerMage = owner.GetComponent<NetworkMagePlayer>();
                if (ownerMage != null) ownerMage.ClearBlind();
                ElementalStatusTracker ownerTracker = owner.GetComponent<ElementalStatusTracker>();
                if (ownerTracker != null) ownerTracker.ClearBlind();
            }

            switch (circle.shape)
            {
                case InvocationShape.Trias:
                    ExecuteTrias(bp, circle, prof, owner, origin, dir, aimPoint, castSeed, onHitPayload);
                    return null;
                case InvocationShape.Penta:
                    return ExecutePenta(bp, circle, prof, owner, origin, dir, aimPoint, castSeed, onHitPayload);
                case InvocationShape.Quadra:
                case InvocationShape.Orbis: // Legado de blueprints antigos: redireciona para Quadra Vallum (Muralha/Escudo)
                    if (circle.shape == InvocationShape.Orbis) circle.location = CastLocation.Surgo;
                    return ExecuteQuadra(bp, circle, prof, owner, origin, dir, aimPoint);
                case InvocationShape.Custos:
                    return ExecuteCustos(circle, prof, owner, dir, aimPoint);
            }
            return null;
        }

        private ISpellHost ExecuteCustos(MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner, Vector3 dir, Vector3 aimPoint)
        {
            Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = owner != null ? owner.transform.forward : Vector3.forward;
            flatFwd.Normalize();

            // Localização Custos: Locus = Na Mira | Surgo = Ao Meu Lado
            Vector3 spawnPos = circle.location == CastLocation.Surgo && owner != null
                ? owner.transform.position + flatFwd * 2.5f
                : (aimPoint.sqrMagnitude > 0.001f ? aimPoint : (owner != null ? owner.transform.position + flatFwd * 8f : Vector3.zero));

            GameObject go = new GameObject($"CustosSentinel_{circle.element}_{circle.effectMode}");
            go.transform.position = spawnPos;
            SpellSentinel sentinel = go.AddComponent<SpellSentinel>();
            sentinel.Initialize(circle, prof, owner, this, spawnPos);
            return sentinel;
        }

        private void ExecuteTrias(SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner, Vector3 origin, Vector3 dir, Vector3 aimPoint, int castSeed, SpellBlueprint onHitPayload = null)
        {
            // Localização CIRCUM (Pinça Lateral): abre 2 portais à esquerda e direita do alvo mirado (6m) disparando em cruzamento!
            if (circle.location == CastLocation.Circum)
            {
                Vector3 targetCenter = aimPoint.sqrMagnitude > 0.001f ? aimPoint : origin + dir.normalized * 12f;
                Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, flatFwd.normalized).normalized;

                Vector3 leftPortalPos = targetCenter - right * 6.0f + Vector3.up * 1.15f;
                Vector3 rightPortalPos = targetCenter + right * 6.0f + Vector3.up * 1.15f;
                Vector3 leftDir = (targetCenter + Vector3.up * 0.9f - leftPortalPos).normalized;
                Vector3 rightDir = (targetCenter + Vector3.up * 0.9f - rightPortalPos).normalized;

                SpawnLateralPortalVisual(leftPortalPos, leftDir, prof);
                SpawnLateralPortalVisual(rightPortalPos, rightDir, prof);

                MagicCircleData portalCircle = circle.Clone();
                portalCircle.location = CastLocation.Circum;
                if (portalCircle.effectMode == SpellEffectMode.Flux)
                {
                    SpawnChanneledBeam(bp, portalCircle, prof, owner, leftPortalPos, leftDir, onHitPayload);
                    SpawnChanneledBeam(bp, portalCircle, prof, owner, rightPortalPos, rightDir, null);
                    return;
                }

                portalCircle.location = CastLocation.Locus;
                bool heavy = portalCircle.effectMode == SpellEffectMode.Fragor;
                SpawnModularProjectile(bp, portalCircle, prof, owner, leftPortalPos, leftDir, targetCenter, heavy, 0.78f, 0.90f, castSeed + 101, onHitPayload);
                SpawnModularProjectile(bp, portalCircle, prof, owner, rightPortalPos, rightDir, targetCenter, heavy, 0.78f, 0.90f, castSeed + 102, null);
                return;
            }

            if (circle.effectMode == SpellEffectMode.Flux)
            {
                SpawnChanneledBeam(bp, circle, prof, owner, origin, dir, onHitPayload);
                return;
            }

            bool isHeavy = circle.effectMode == SpellEffectMode.Fragor || circle.effectMode == SpellEffectMode.Muta;
            int volleyCount = circle.effectMode == SpellEffectMode.Pulsus ? 4 : 1;
            if (prof.SplitsOnCast && circle.trajectory != SpellTrajectory.Spargo)
                volleyCount = Mathf.Max(volleyCount, 3);

            StartCoroutine(TriasProjectileVolleyRoutine(bp, circle, prof, owner, origin, dir, aimPoint, volleyCount, isHeavy, castSeed, onHitPayload));
        }

        private ChanneledBeamController SpawnChanneledBeam(
            SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner,
            Vector3 origin, Vector3 dir, SpellBlueprint onHitPayload)
        {
            GameObject beamGo = new GameObject($"ChanneledBeam_{circle.element}_{circle.trajectory}");
            beamGo.transform.position = origin;
            ChanneledBeamController ctrl = beamGo.AddComponent<ChanneledBeamController>();
            ctrl.Initialize(bp, circle, prof, owner, this, origin, dir, onHitPayload);
            return ctrl;
        }

        private IEnumerator TriasGyrusOrbitRoutine(
            SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner,
            Vector3 initialDir, Vector3 initialAim, int castSeed, SpellBlueprint onHitPayload)
        {
            const float chargeDuration = 2.0f;
            const int orbCount = 3;
            GameObject[] orbs = new GameObject[orbCount];
            Vector3 fallbackPos = owner != null ? owner.transform.position + Vector3.up * 1.35f : initialAim;

            for (int i = 0; i < orbCount; i++)
            {
                orbs[i] = SpellObjectPool.SpawnPooledPentaOrb(fallbackPos, scale: 0.55f, lifetimeSeconds: chargeDuration + 0.2f, profile: prof);
                if (orbs[i] != null) orbs[i].name = $"GyrusOrbitOrb_{i}";
            }

            float elapsed = 0f;
            while (elapsed < chargeDuration)
            {
                elapsed += Time.deltaTime;
                Vector3 center = owner != null ? owner.transform.position + Vector3.up * 1.35f : fallbackPos;
                for (int i = 0; i < orbCount; i++)
                {
                    if (orbs[i] == null) continue;
                    float angle = (elapsed * 4.2f) + i * (Mathf.PI * 2f / orbCount);
                    orbs[i].transform.position = center + new Vector3(Mathf.Cos(angle) * 2.0f, Mathf.Sin(elapsed * 5f + i) * 0.25f, Mathf.Sin(angle) * 2.0f);
                }
                yield return null;
            }

            // Dispara todos os 3 orbes simultaneamente na direção atual da mira do jogador!
            NetworkMagePlayer mage = owner != null ? owner.GetComponent<NetworkMagePlayer>() : null;
            Vector3 aimDir = initialDir;
            Vector3 aimTarget = initialAim;
            if (mage != null && mage.PlayerCamera != null)
            {
                aimDir = mage.PlayerCamera.transform.forward;
                aimTarget = mage.PlayerCamera.transform.position + aimDir * 28f;
                if (Physics.Raycast(mage.PlayerCamera.transform.position, aimDir, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore))
                    aimTarget = hit.point;
            }

            MagicCircleData launchCircle = circle.Clone();
            launchCircle.trajectory = SpellTrajectory.Vor;
            for (int i = 0; i < orbCount; i++)
            {
                Vector3 spawnPos = orbs[i] != null ? orbs[i].transform.position : fallbackPos;
                if (orbs[i] != null) SpellObjectPool.Release(orbs[i]);
                Vector3 shotDir = (aimTarget - spawnPos).sqrMagnitude > 0.25f ? (aimTarget - spawnPos).normalized : aimDir.normalized;
                SpawnModularProjectile(bp, launchCircle, prof, owner, spawnPos, shotDir, aimTarget, isHeavy: false,
                    damageScale: 0.72f, visualScale: 0.85f, shotSeed: castSeed + 200 + i, onHitPayload: i == 0 ? onHitPayload : null);
            }
        }

        public static void SpawnLateralPortalVisual(Vector3 pos, Vector3 facingDir, ResolvedElementProfile prof)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(prof);
            GameObject portal = new GameObject("CircumLateralPortal");
            portal.transform.position = pos;
            portal.transform.rotation = Quaternion.LookRotation(facingDir.sqrMagnitude > 0.001f ? facingDir.normalized : Vector3.forward, Vector3.up);

            LineRenderer lr = portal.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 28;
            lr.positionCount = segs;
            lr.startWidth = 0.16f;
            lr.endWidth = 0.16f;
            lr.numCapVertices = 0;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = fw.PrimaryColor;
            lr.endColor = fw.HdrCoreColor;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, fw.PrimaryColor, fw.HdrCoreColor);

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * 1.45f, Mathf.Sin(a) * 1.45f, 0f));
            }
            Object.Destroy(portal, 1.35f);
        }

        private IEnumerator TriasProjectileVolleyRoutine(
            SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner,
            Vector3 origin, Vector3 dir, Vector3 aimPoint, int count, bool isHeavy, int castSeed, SpellBlueprint onHitPayload = null)
        {
            Vector3 fwd = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(fwd, right).normalized;

            bool useShoulderArc = !isHeavy && count >= 3 && circle.trajectory != SpellTrajectory.Spargo && circle.location == CastLocation.Locus;
            Vector3 anchorCenter = owner != null ? owner.transform.position + Vector3.up * 1.48f : origin;
            Vector3 aimTarget = aimPoint.sqrMagnitude > 0.001f ? aimPoint : origin + fwd * 28f;
            if (circle.location == CastLocation.Locus && Physics.Raycast(origin, fwd, out RaycastHit aimHit, 45f, ~0, QueryTriggerInteraction.Ignore))
                aimTarget = aimHit.point;

            bool isSpargo = circle.trajectory == SpellTrajectory.Spargo;
            float[] spargoAngles = { -14f, 0f, 14f };

            // Bloom estilo Zoltraak (Frieren): círculos menores, suaves e bem espalhados nas bordas (deixando o centro/mira limpo!)
            Vector3[] spreadArcSlots = null;
            if (useShoulderArc)
            {
                int slotCount = Mathf.Clamp(count, 3, 6);
                spreadArcSlots = new Vector3[slotCount];
                for (int b = 0; b < slotCount; b++)
                {
                    // Alterna esquerda/direita bem abertos (2.2m..4.1m lateral, alturas variadas) e levemente à frente do mago
                    float side = (b % 2 == 0) ? -1f : 1f;
                    int tier = b / 2;
                    float lateral = side * (2.15f + tier * 0.95f);
                    float vertical = (tier == 0 ? 1.15f : (tier == 1 ? 2.15f : -0.15f)) + ((b % 3) - 1) * 0.28f;
                    float forwardOff = 1.05f + tier * 0.45f;
                    Vector3 bPos = anchorCenter + right * lateral + up * vertical + fwd * forwardOff;
                    spreadArcSlots[b] = bPos;
                    Vector3 bDir = (aimTarget - bPos).sqrMagnitude > 0.25f ? (aimTarget - bPos).normalized : fwd;
                    float r = 0.42f + (b % 2) * 0.10f;
                    SpellVisualAssembler.SpawnShoulderMiniCircle(prof, bPos, bDir, life: 0.92f, radius: r, intensity: 2.15f);
                }
            }
            else if (circle.location == CastLocation.Locus)
            {
                // Disparo único (Fragor/Spargo): rosácea compacta e sutil deslocada ao lado do cajado
                Vector3 singlePos = origin + fwd * 0.55f + right * 0.55f + up * 0.22f;
                SpellVisualAssembler.SpawnShoulderMiniCircle(prof, singlePos, fwd, life: 0.68f, radius: isHeavy ? 0.62f : 0.42f, intensity: 2.20f);
            }

            for (int i = 0; i < count; i++)
            {
                if (isSpargo)
                {
                    // Spargo: leque horizontal de 3 projéteis (-14°, 0°, +14°) com dano e escala balanceados
                    for (int s = 0; s < spargoAngles.Length; s++)
                    {
                        Vector3 fanDir = Quaternion.AngleAxis(spargoAngles[s], Vector3.up) * fwd;
                        Vector3 spawnPos = origin + fanDir * 0.90f;
                        Vector3 fanTarget = origin + fanDir * Vector3.Distance(origin, aimTarget);
                        SpawnModularProjectile(bp, circle, prof, owner, spawnPos, fanDir, fanTarget, isHeavy,
                            damageScale: 0.58f, visualScale: 0.78f, shotSeed: castSeed + i * 3 + s,
                            onHitPayload: (i == 0 && s == 1) ? onHitPayload : null);
                    }
                }
                else
                {
                    Vector3 spawnPos;
                    Vector3 shotDir;

                    if (useShoulderArc && spreadArcSlots != null && spreadArcSlots.Length > 0)
                    {
                        // Dispara exatamente de dentro dos círculos espalhados (sem duplicar círculos empilhados no centro!)
                        spawnPos = spreadArcSlots[i % spreadArcSlots.Length];
                        shotDir = (aimTarget - spawnPos).sqrMagnitude > 0.25f ? (aimTarget - spawnPos).normalized : fwd;
                    }
                    else
                    {
                        shotDir = fwd;
                        if (prof.SplitsOnCast && count > 1)
                        {
                            float spread = (i - (count - 1) * 0.5f) * 10f;
                            shotDir = Quaternion.AngleAxis(spread, Vector3.up) * fwd;
                        }
                        spawnPos = origin + shotDir * 0.90f;
                    }

                    SpawnModularProjectile(bp, circle, prof, owner, spawnPos, shotDir, aimTarget, isHeavy,
                        damageScale: 1.0f, visualScale: 1.0f, shotSeed: castSeed + i,
                        onHitPayload: i == 0 ? onHitPayload : null);
                }

                if (!prof.SplitsOnCast && i + 1 < count)
                    yield return new WaitForSeconds(0.11f);
            }
        }

        private void SpawnModularProjectile(
            SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner,
            Vector3 pos, Vector3 dir, Vector3 aimTarget, bool isHeavy, float damageScale, float visualScale, int shotSeed, SpellBlueprint onHitPayload = null)
        {
            GameObject proj = SpellVisualAssembler.BuildTriasProjectile(circle, prof, pos, dir, isHeavy);
            if (onHitPayload != null && !onHitPayload.IsEmpty)
            {
                SpellVisualAssembler.AttachTriggerPayloadTelegraph(proj, onHitPayload);
            }
            float totalScale = visualScale * (prof != null ? Mathf.Clamp(prof.ScaleMultiplier, 1f, 2.2f) : 1f);
            if (circle.element == MagicElement.Terra) totalScale *= 1.25f;
            if (!Mathf.Approximately(totalScale, 1f))
                proj.transform.localScale *= totalScale;

            Rigidbody rb = proj.AddComponent<Rigidbody>();
            // Física conceitual por Fusão / Elemento (conforme TRIAS_CONCEPT_DESIGN_RULES.md):
            // Nunca herda quique de pedra quando o projétil é uma fusão viscosa/magma (ex: Lutum = Lama!).
            bool noGravityTraj = circle.trajectory == SpellTrajectory.Sequor || circle.trajectory == SpellTrajectory.Redeo;
            bool isBouncingRock = !noGravityTraj && IsBouncingRockProfile(prof, circle.element);
            bool isHeavySplat = !noGravityTraj && IsHeavySplatProfile(prof);
            rb.useGravity = isBouncingRock || isHeavySplat;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            float baseSpeed = (isHeavy ? prof.BaseSpeed : prof.BaseSpeed * 1.35f) * GetConceptSpeedMultiplier(prof, circle.element);

            if (circle.trajectory == SpellTrajectory.Sequor)
                baseSpeed *= 0.75f;

            Vector3 launchVel = dir.normalized * baseSpeed;
            if (isBouncingRock) launchVel += Vector3.up * 3.8f;      // Arco balístico rígido da rocha
            else if (isHeavySplat) launchVel += Vector3.up * 2.2f;   // Arco pesado de lama/magma/veneno (sem quicar)
            Quaternion spawnRotation = ModularSpellVfxController.ComputeSafeLookRotation(launchVel);
            proj.transform.rotation = spawnRotation;
            rb.rotation = spawnRotation;
            rb.linearVelocity = launchVel;

            // Ignora colisão com todos os colliders do próprio conjurador para evitar auto-colisão no frame 0
            Collider projCol = proj.GetComponent<Collider>();
            if (projCol != null && owner != null)
            {
                Collider[] ownerCols = owner.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < ownerCols.Length; i++)
                {
                    if (ownerCols[i] != null) Physics.IgnoreCollision(projCol, ownerCols[i], true);
                }
            }

            SpellCollisionVolume vol = proj.AddComponent<SpellCollisionVolume>();
            vol.Initialize(bp, prof, owner);

            ModularProjectileDriver driver = proj.AddComponent<ModularProjectileDriver>();
            int powerLevel = SpellClashSystem.ComputePowerLevel(bp);
            float maxLife = circle.effectMode == SpellEffectMode.Muta ? 9.0f : (circle.trajectory == SpellTrajectory.Reverbero || circle.trajectory == SpellTrajectory.Redeo ? 7.5f : 5.5f);
            driver.Initialize(prof, owner, this, circle.trajectory, circle.effectMode, pos, dir.normalized, aimTarget, baseSpeed, isHeavy, damageScale, shotSeed, onHitPayload, powerLevel, maxLife);
        }

        public static bool IsBouncingRockProfile(ResolvedElementProfile prof, MagicElement fallbackElem = MagicElement.None)
        {
            if (prof != null && prof.IsFusion)
                return prof.Fusion == ElementalFusion.Obside || prof.Fusion == ElementalFusion.Seismos;

            MagicElement elem = prof != null && prof.BaseElement != MagicElement.None ? prof.BaseElement : fallbackElem;
            return elem == MagicElement.Terra;
        }

        public static bool IsHeavySplatProfile(ResolvedElementProfile prof)
        {
            if (prof == null || !prof.IsFusion) return false;
            return prof.Fusion == ElementalFusion.Lutum
                || prof.Fusion == ElementalFusion.Vulcan
                || prof.Fusion == ElementalFusion.Venenum;
        }

        public static float GetConceptSpeedMultiplier(ResolvedElementProfile prof, MagicElement fallbackElem = MagicElement.None)
        {
            if (prof != null && prof.IsFusion)
            {
                switch (prof.Fusion)
                {
                    case ElementalFusion.Fulgur: return 1.85f;
                    case ElementalFusion.Solis: return 1.60f;
                    case ElementalFusion.Prisma:
                    case ElementalFusion.Quasar: return 1.45f;
                    case ElementalFusion.Vortex:
                    case ElementalFusion.Inferna:
                    case ElementalFusion.Eclipsa: return 1.30f;
                    case ElementalFusion.Glacies:
                    case ElementalFusion.Crysta: return 1.25f;
                    case ElementalFusion.Arena:
                    case ElementalFusion.Vacuus: return 1.20f;
                    case ElementalFusion.Lutum:
                    case ElementalFusion.Vulcan: return 0.82f;
                    case ElementalFusion.Nebula: return 0.78f;
                    case ElementalFusion.Nihil:
                    case ElementalFusion.Obside:
                    case ElementalFusion.Seismos: return 0.86f;
                    default: return 1.0f;
                }
            }

            MagicElement elem = prof != null && prof.BaseElement != MagicElement.None ? prof.BaseElement : fallbackElem;
            switch (elem)
            {
                case MagicElement.Lux: return 1.55f;
                case MagicElement.Ventus: return 1.35f;
                case MagicElement.Terra:
                case MagicElement.Gravis: return 0.88f;
                default: return 1.0f;
            }
        }

        public static float ComputeFluxDuration(SpellBlueprint bp, ResolvedElementProfile prof)
        {
            int circleCount = bp != null && bp.circles != null ? bp.circles.Count : 1;
            if (circleCount >= 3)
            {
                // Magias de 3º círculo têm duração significativamente maior!
                return prof != null && prof.IsFusion ? 6.2f : 5.6f;
            }
            int extraCircles = Mathf.Max(0, circleCount - 1);
            float baseDur = 3.0f + extraCircles * 0.45f + (prof != null && prof.IsFusion ? 0.30f : 0f);
            return Mathf.Clamp(baseDur, 2.8f, 4.4f);
        }

        private static bool IsCasterOwner(CombatantIdentity owner)
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (owner == null) return NetworkAuthorityContext.IsAuthoritative;
            Fusion.NetworkObject netObj = owner.GetComponent<Fusion.NetworkObject>();
            if (netObj == null || !netObj.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return netObj.HasStateAuthority;
        }

        public static void CarveVoxelsAuthoritative(Vector3 pos, float radius, float debrisChance, CombatantIdentity owner = null)
        {
            if (!IsCasterOwner(owner)) return;
            if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
            {
                VoxelNetworkManager.Instance.RequestExplodeRadius(pos, radius, debrisChance);
            }
            else
            {
                VoxelWorldManager.Instance?.ExplodeRadius(pos, radius, debrisChance);
            }
        }

        private IEnumerator TriasFluxBeamRoutine(SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner, Vector3 origin, Vector3 dir, SpellBlueprint onHitPayload = null)
        {
            float dur = ComputeFluxDuration(bp, prof);
            Vector3 smoothDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            NetworkMagePlayer mageOwner = owner != null ? owner.GetComponent<NetworkMagePlayer>() : null;

            ZoltraakBeamController heroCtrl = SpellVisualAssembler.SpawnHeroZoltraakBeam(
                prof, origin, smoothDir, dur,
                mageOwner != null ? mageOwner.ActiveStaffTip : null,
                null, owner, externallyDriven: true);

            ZoltraakBeamRig fallbackRig = heroCtrl == null
                ? SpellVisualAssembler.BuildZoltraakBeam(prof, origin, smoothDir, dur)
                : null;

            GameObject beamGo = heroCtrl != null ? heroCtrl.gameObject : fallbackRig.gameObject;
            SpellLoopAudioHandle loopAudio = SpellAudioLibrary.AttachFluxLoop(beamGo, prof, 0.68f);
            if (heroCtrl != null)
            {
                heroCtrl.BindLoopAudio(loopAudio);
            }
            else
            {
                SpellAudioLibrary.PlayImpact(prof, origin + smoothDir * 0.5f);
                SpellCameraFeedback.NotifyFluxChannel(owner, dur, prof.IsFusion);
            }

            // Adaptações de trajetória para Feixe (Spargo = 2 feixes laterais em leque; Reverbero = 1 reflexão no impacto)
            LineRenderer auxLeftBeam = null;
            LineRenderer auxRightBeam = null;
            LineRenderer auxReflectBeam = null;
            if (circle.trajectory == SpellTrajectory.Spargo)
            {
                auxLeftBeam = CreateAuxBeamLine(beamGo.transform, "SpargoBeam_Left", prof.PrimaryColor, 0.14f);
                auxRightBeam = CreateAuxBeamLine(beamGo.transform, "SpargoBeam_Right", prof.PrimaryColor, 0.14f);
            }
            else if (circle.trajectory == SpellTrajectory.Reverbero)
            {
                auxReflectBeam = CreateAuxBeamLine(beamGo.transform, "ReverberoBeam_Bounce", prof.PrimaryColor, 0.22f);
            }

            float elapsed = 0f;
            float tickTimer = 0.14f;
            float impactSfxTimer = 0.15f;
            Vector3 lastEndPos = origin + smoothDir * 24f;
            Vector3 lastHitNormal = Vector3.up;

            ActiveFluxBeamRecord beamRecord = new ActiveFluxBeamRecord
            {
                BeamId = beamGo.GetHashCode(),
                Owner = owner,
                PowerLevel = SpellClashSystem.ComputePowerLevel(bp),
                Origin = origin,
                Direction = smoothDir,
                MaxRange = 34f,
                BeamColor = prof != null ? prof.PrimaryColor : Color.cyan
            };
            SpellClashSystem.RegisterFluxBeam(beamRecord);

            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                tickTimer -= Time.deltaTime;
                impactSfxTimer -= Time.deltaTime;

                Vector3 targetDir = smoothDir;
                if (mageOwner != null && circle.location == CastLocation.Locus)
                {
                    if (mageOwner.PlayerCamera != null && mageOwner.PlayerCamera.enabled)
                        targetDir = mageOwner.PlayerCamera.transform.forward;
                    else
                        targetDir = Quaternion.Euler(mageOwner.NetworkPitch, mageOwner.NetworkYaw, 0f) * Vector3.forward;
                }
                smoothDir = Vector3.Slerp(smoothDir, targetDir.normalized, Mathf.Clamp01(Time.deltaTime * 16f)).normalized;

                Vector3 curOrigin = circle.location == CastLocation.Locus
                    ? ((mageOwner != null && mageOwner.ActiveStaffTip != null)
                        ? mageOwner.ActiveStaffTip.position + smoothDir * 0.22f
                        : (owner != null ? owner.transform.position + Vector3.up * 1.45f + smoothDir * 0.85f : origin))
                    : origin;

                Vector3 endPos = curOrigin + smoothDir * 34f;
                Vector3 hitNormal = -smoothDir;
                bool hitSurface = false;

                beamRecord.Origin = curOrigin;
                beamRecord.Direction = smoothDir;
                if (SpellClashSystem.TryResolveBeamStruggle(beamRecord, Time.deltaTime, out Vector3 strugglePoint))
                {
                    endPos = strugglePoint;
                    hitNormal = -smoothDir;
                    hitSurface = false;
                }
                else if (!prof.PiercesWalls && Physics.Raycast(curOrigin, smoothDir, out RaycastHit hit, 34f, ~0, QueryTriggerInteraction.Ignore))
                {
                    endPos = hit.point;
                    hitNormal = hit.normal;
                    hitSurface = true;
                }

                lastEndPos = endPos;
                lastHitNormal = hitNormal;

                // Spargo: atualiza 2 feixes laterais (-14° e +14°)
                Vector3 leftEnd = endPos;
                Vector3 rightEnd = endPos;
                if (auxLeftBeam != null && auxRightBeam != null)
                {
                    Vector3 lDir = Quaternion.AngleAxis(-14f, Vector3.up) * smoothDir;
                    Vector3 rDir = Quaternion.AngleAxis(14f, Vector3.up) * smoothDir;
                    leftEnd = Physics.Raycast(curOrigin, lDir, out RaycastHit lh, 28f, ~0, QueryTriggerInteraction.Ignore) ? lh.point : curOrigin + lDir * 28f;
                    rightEnd = Physics.Raycast(curOrigin, rDir, out RaycastHit rh, 28f, ~0, QueryTriggerInteraction.Ignore) ? rh.point : curOrigin + rDir * 28f;
                    auxLeftBeam.SetPosition(0, curOrigin);
                    auxLeftBeam.SetPosition(1, leftEnd);
                    auxRightBeam.SetPosition(0, curOrigin);
                    auxRightBeam.SetPosition(1, rightEnd);
                }

                // Reverbero: reflete o feixe 1x no ponto de impacto
                Vector3 bounceEnd = endPos;
                bool hasBounce = false;
                if (auxReflectBeam != null)
                {
                    auxReflectBeam.enabled = hitSurface;
                    if (hitSurface)
                    {
                        Vector3 reflDir = Vector3.Reflect(smoothDir, hitNormal).normalized;
                        Vector3 bounceOrigin = endPos + hitNormal * 0.12f;
                        bounceEnd = Physics.Raycast(bounceOrigin, reflDir, out RaycastHit bh, 18f, ~0, QueryTriggerInteraction.Ignore)
                            ? bh.point
                            : bounceOrigin + reflDir * 18f;
                        auxReflectBeam.SetPosition(0, bounceOrigin);
                        auxReflectBeam.SetPosition(1, bounceEnd);
                        hasBounce = true;
                    }
                }

                if (tickTimer <= 0f)
                {
                    if (IsCasterOwner(owner))
                    {
                        float mainDmgMult = auxLeftBeam != null ? 0.22f : 0.32f;
                        ApplyAreaEffectAuthoritative(endPos, 2.3f, prof, owner, prof.BaseDamage * mainDmgMult);
                        if (auxLeftBeam != null)
                        {
                            ApplyAreaEffectAuthoritative(leftEnd, 1.8f, prof, owner, prof.BaseDamage * 0.18f);
                            ApplyAreaEffectAuthoritative(rightEnd, 1.8f, prof, owner, prof.BaseDamage * 0.18f);
                        }
                        if (hasBounce)
                        {
                            ApplyAreaEffectAuthoritative(bounceEnd, 2.0f, prof, owner, prof.BaseDamage * 0.24f);
                        }
                        if (hitSurface)
                        {
                            float carveRadius = Mathf.Clamp(prof.VoxelExplosionRadius * 0.60f, 1.15f, 1.75f);
                            CarveVoxelsAuthoritative(endPos, carveRadius, 0.25f, owner);
                        }
                    }
                    tickTimer = 0.26f;
                }

                if (hitSurface && impactSfxTimer <= 0f)
                {
                    SpellAudioLibrary.PlayImpact(prof, endPos);
                    impactSfxTimer = 0.50f;
                }

                if (heroCtrl != null)
                    heroCtrl.UpdateBeamState(curOrigin, endPos, lastHitNormal, elapsed);
                else if (fallbackRig != null)
                {
                    beamGo.transform.position = curOrigin;
                    fallbackRig.UpdateBeam(curOrigin, endPos, lastHitNormal, elapsed);
                }

                yield return null;
            }

            if (fallbackRig != null) fallbackRig.TriggerClimaxDischarge();
            else SpellVisualAssembler.SpawnImpactExplosion(prof, lastEndPos, scale: 1.15f, withShockwaveDome: false);

            SpellAudioLibrary.PlayImpact(prof, lastEndPos);
            if (fallbackRig != null) SpellCameraFeedback.NotifyFluxClimax(owner, prof.IsFusion);

            if (IsCasterOwner(owner))
            {
                ApplyAreaEffectAuthoritative(lastEndPos, 3.0f, prof, owner, prof.BaseDamage * 0.55f);
                CarveVoxelsAuthoritative(lastEndPos, Mathf.Clamp(prof.VoxelExplosionRadius * 0.85f, 1.4f, 2.4f), 0.35f, owner);
            }

            if (onHitPayload != null && !onHitPayload.IsEmpty)
            {
                DispatchTriggerPayloadAuthoritative(onHitPayload, owner, lastEndPos, smoothDir, 77, SingleTriggerPowerScale);
            }

            SpellClashSystem.UnregisterFluxBeam(beamRecord);
            if (loopAudio != null) loopAudio.FadeOutAndStop(0.16f);
            Destroy(beamGo, 0.40f);
        }

        private static LineRenderer CreateAuxBeamLine(Transform parent, string name, Color col, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width * 0.7f;
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = new Material(sh);
            mat.color = new Color(Mathf.Clamp(col.r * 1.6f, 0f, 1.8f), Mathf.Clamp(col.g * 1.6f, 0f, 1.8f), Mathf.Clamp(col.b * 1.6f, 0f, 1.8f), 0.85f);
            lr.material = mat;
            lr.startColor = mat.color;
            lr.endColor = mat.color;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return lr;
        }

        private ISpellHost ExecutePenta(SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner, Vector3 origin, Vector3 dir, Vector3 aimPoint, int castSeed, SpellBlueprint onHitPayload = null)
        {
            // Localização CIRCUM em Penta: abre 2 portais laterais a 6m que lançam áreas convergindo no alvo!
            if (circle.location == CastLocation.Circum)
            {
                Vector3 center = aimPoint.sqrMagnitude > 0.001f ? aimPoint : origin;
                Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, flatFwd.normalized).normalized;

                Vector3 leftPos = center - right * 6.0f;
                Vector3 rightPos = center + right * 6.0f;
                SpawnLateralPortalVisual(leftPos + Vector3.up * 1.4f, right, prof);
                SpawnLateralPortalVisual(rightPos + Vector3.up * 1.4f, -right, prof);

                MagicCircleData subCircle = circle.Clone();
                subCircle.location = CastLocation.Surgo;
                subCircle.trajectory = SpellTrajectory.Vor;

                GameObject leftGo = new GameObject($"PentaCircumLeft_{prof.DialectWord}");
                leftGo.transform.position = leftPos;
                PentaAreaEffect leftArea = leftGo.AddComponent<PentaAreaEffect>();
                leftArea.Initialize(subCircle, prof, owner, this, leftPos, right, castSeed + 11, onHitPayload);

                GameObject rightGo = new GameObject($"PentaCircumRight_{prof.DialectWord}");
                rightGo.transform.position = rightPos;
                rightGo.AddComponent<PentaAreaEffect>().Initialize(subCircle, prof, owner, this, rightPos, -right, castSeed + 22);
                return leftArea;
            }

            // Penta nunca nasce no cajado: sempre ancorado no ponto mirado (aimPoint) com Surgo ou Cado
            bool isThirdCircle = bp != null && bp.circles != null && bp.circles.Count >= 3;
            Vector3 targetPos = aimPoint.sqrMagnitude > 0.001f ? aimPoint : origin;
            GameObject areaGo = new GameObject($"PentaArea_{circle.location}_{circle.effectMode}_{prof.DialectWord}");
            areaGo.transform.position = targetPos;
            areaGo.AddComponent<SpellCollisionVolume>().Initialize(bp, prof, owner);

            PentaAreaEffect area = areaGo.AddComponent<PentaAreaEffect>();
            area.Initialize(circle, prof, owner, this, targetPos, dir, castSeed, onHitPayload, isThirdCircle);
            return area;
        }

        private void SpawnPentaInstance(SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner, Vector3 zonePos, float radius, float dur, float dmgMult)
        {
            GameObject zone = SpellVisualAssembler.BuildPentaVisual(circle, prof, zonePos, radius, dur);
            zone.AddComponent<SpellCollisionVolume>().Initialize(bp, prof, owner);
            if (circle.effectMode == SpellEffectMode.Flux)
            {
                SpellAudioLibrary.AttachFluxLoop(zone, prof, 0.62f);
                SpellCameraFeedback.NotifyFluxChannel(owner, dur, prof.IsFusion);
                StartCoroutine(PentaFluxTickRoutine(zonePos, radius, dur, prof, owner));
            }
            else if (circle.effectMode == SpellEffectMode.Fragor)
            {
                SpellAudioLibrary.PlayImpact(prof, zonePos);
            }

            if (IsCasterOwner(owner))
            {
                ApplyAreaEffectAuthoritative(zonePos, radius, prof, owner, prof.BaseDamage * dmgMult);
                if (circle.effectMode == SpellEffectMode.Fragor || prof.VoxelExplosionRadius >= 2.2f)
                {
                    CarveVoxelsAuthoritative(zonePos, prof.VoxelExplosionRadius * (dmgMult < 1f ? 0.72f : 1f), 0.35f, owner);
                }
            }
        }

        private IEnumerator PentaFluxTickRoutine(Vector3 center, float radius, float dur, ResolvedElementProfile prof, CombatantIdentity owner)
        {
            float elapsed = 0f;
            while (elapsed < dur - 0.25f)
            {
                yield return new WaitForSeconds(0.32f);
                elapsed += 0.32f;
                if (IsCasterOwner(owner))
                {
                    ApplyAreaEffectAuthoritative(center, radius, prof, owner, prof.BaseDamage * 0.28f);
                    CarveVoxelsAuthoritative(center, Mathf.Clamp(prof.VoxelExplosionRadius * 0.55f, 1.2f, 2.0f), 0.22f, owner);
                }
            }

            SpellAudioLibrary.PlayImpact(prof, center);
            SpellCameraFeedback.NotifyFluxClimax(owner, prof.IsFusion);
        }

        private ISpellHost ExecuteQuadra(SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof, CombatantIdentity owner, Vector3 origin, Vector3 dir, Vector3 aimPoint)
        {
            Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = owner != null ? owner.transform.forward : Vector3.forward;
            flatFwd.Normalize();

            // QUADRA (3 modos esculpidos em Blender 5.0):
            // 1) Locus  -> CARCER (Prisão fechada com teto, max 10s, 0 debuffs passivos, quebra só pelo elemento contraposto + Shatter Combo +25%!)
            // 2) Circum -> CATENA (Corrente/grilhão rápido anti-voo de 3.5s, quebra voo Mach 2 e ancora em 2.8m!)
            // 3) Surgo  -> VALLUM (Muralha curva 3D / escudo defensivo que absorve projéteis — substitui o antigo Orbis!)
            if (circle.location == CastLocation.Locus)
            {
                Vector3 carcerPos = aimPoint.sqrMagnitude > 0.001f
                    ? aimPoint
                    : (owner != null ? owner.transform.position + flatFwd * 8.5f : origin);
                GameObject carcerGo = new GameObject($"QuadraCarcer_{prof.DialectWord}");
                QuadraCarcerBehaviour carcer = carcerGo.AddComponent<QuadraCarcerBehaviour>();
                carcer.Initialize(bp, circle, prof, owner, this, carcerPos);
                return null;
            }

            if (circle.location == CastLocation.Circum)
            {
                Vector3 launchOrigin = owner != null ? owner.transform.position + Vector3.up * 1.4f + flatFwd * 0.6f : origin;
                Vector3 launchDir = dir.sqrMagnitude > 0.001f ? dir.normalized : flatFwd;
                GameObject catenaGo = new GameObject($"QuadraCatena_{prof.DialectWord}");
                QuadraCatenaBehaviour catena = catenaGo.AddComponent<QuadraCatenaBehaviour>();
                catena.Initialize(circle, prof, owner, launchOrigin, launchDir);
                return null;
            }

            // Padrão / Surgo (e fallback seguro para blueprints antigos de Orbis/Pons/Columna) -> VALLUM!
            Vector3 wallPos = owner != null
                ? owner.transform.position + flatFwd * 4.0f
                : (aimPoint.sqrMagnitude > 0.001f ? aimPoint : origin);
            if (VoxelWorldManager.Instance != null)
            {
                float groundY = VoxelWorldManager.Instance.GetSurfaceHeightBilinear(wallPos.x, wallPos.z);
                if (Mathf.Abs(wallPos.y - groundY) < 4.5f)
                    wallPos.y = groundY;
            }

            GameObject vallumGo = new GameObject($"QuadraVallum_{prof.DialectWord}");
            QuadraVallumBehaviour vallum = vallumGo.AddComponent<QuadraVallumBehaviour>();
            vallum.Initialize(bp, circle, prof, owner, wallPos, flatFwd);
            return null;
        }

        public void ApplyAreaEffectAuthoritative(Vector3 center, float radius, ResolvedElementProfile prof, CombatantIdentity owner, float damage, float verticalHeight = 0f)
        {
            // Notifica qualquer CARCER próximo (em todos os clientes para que a quebra / Shatter Combo sincronize visualmente!)
            QuadraCarcerBehaviour.NotifyHitNearPosition(
                center, radius, owner, prof != null ? prof.BaseElement : MagicElement.None, prof, damage, this);
            ApplyAreaEffectInternal(center, radius, prof, owner, damage, allowElementalReactions: true, verticalHeight: verticalHeight);
        }

        private void ApplyAreaEffectInternal(Vector3 center, float radius, ResolvedElementProfile prof, CombatantIdentity owner, float damage, bool allowElementalReactions, float verticalHeight = 0f)
        {
            if (!IsCasterOwner(owner)) return;

            Fusion.NetworkObject ownerNetObj = owner != null ? owner.GetComponent<Fusion.NetworkObject>() : null;
            Fusion.PlayerRef attackerRef = (ownerNetObj != null && ownerNetObj.IsValid)
                ? (ownerNetObj.StateAuthority != Fusion.PlayerRef.None ? ownerNetObj.StateAuthority : ownerNetObj.InputAuthority)
                : Fusion.PlayerRef.None;

            // Química Ambiental de Terreno (VoxelSurfaceStateManager) + Reacoes Fisicas no Mundo (Grama GPU, Arvores, Pilares, Lago, Superficies)
            if (allowElementalReactions && prof != null)
            {
                Vector3 windDir = owner != null ? owner.transform.forward : Vector3.forward;
                VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(center, Mathf.Clamp(radius * 0.85f, 1.0f, 5.0f), prof.BaseElement, attackerRef, prof.Fusion, windDir);
                EnvironmentalReactionHub.TriggerElementEnvironmentalReaction(center, Mathf.Clamp(radius * 1.35f, 3.2f, 20.0f), prof, owner, windDir);
            }

            System.Collections.Generic.HashSet<int> hitCombatants = new System.Collections.Generic.HashSet<int>();
            // Para Pilares Beam (verticalHeight > 0), aplica dano em TODO o comprimento vertical (chão até o céu!)
            Collider[] hits = verticalHeight > 0.5f
                ? Physics.OverlapCapsule(center, center + Vector3.up * verticalHeight, radius, ~0, QueryTriggerInteraction.Collide)
                : Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                // Detona armadilhas mágicas atingidas por qualquer magia em área (reação em cadeia)
                SpellTrap hitTrap = hits[i].GetComponentInParent<SpellTrap>();
                if (hitTrap != null && hitTrap.IsArmed)
                {
                    hitTrap.TriggerTrap(center);
                    continue;
                }

                // Muralha defensiva VALLUM inimiga absorve parte do impacto de área
                QuadraVallumBehaviour hitVallum = hits[i].GetComponentInParent<QuadraVallumBehaviour>();
                if (hitVallum != null && !hitVallum.IsBroken && hitVallum.Owner != owner && hitCombatants.Add(hitVallum.gameObject.GetHashCode()))
                {
                    hitVallum.AbsorbHit(Mathf.Max(14f, damage * 0.65f), center);
                    continue;
                }

                CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == owner) continue;
                if (!hitCombatants.Add(target.gameObject.GetHashCode())) continue;

                Fusion.NetworkObject targetNetObj = target.GetComponent<Fusion.NetworkObject>();
                if (attackerRef != Fusion.PlayerRef.None && targetNetObj != null && targetNetObj.IsValid)
                {
                    Fusion.PlayerRef targetRef = targetNetObj.StateAuthority != Fusion.PlayerRef.None ? targetNetObj.StateAuthority : targetNetObj.InputAuthority;
                    if (targetRef == attackerRef) continue;
                }

                NetworkCombatant targetNetCombatant = target.GetComponent<NetworkCombatant>();
                ElementalStatusTracker tracker = target.GetComponent<ElementalStatusTracker>();
                if (tracker == null) tracker = target.gameObject.AddComponent<ElementalStatusTracker>();

                Vector3 hitPoint = target.transform.position + Vector3.up;
                float effectiveDamage = damage;
                NetworkMagePlayer targetMage = target.GetComponent<NetworkMagePlayer>();

                // ==================== QUÍMICA ELEMENTAL DE SUPERFÍCIE / STATUS ====================
                if (allowElementalReactions && prof != null)
                {
                    bool targetIsWet = (targetNetCombatant != null && targetNetCombatant.IsWet) || tracker.IsWet;
                    bool targetIsBurning = (targetNetCombatant != null && targetNetCombatant.IsBurning) || tracker.IsBurning;

                    bool isElectric = prof.ChainLightning || prof.Fusion == ElementalFusion.Fulgur;
                    bool isIce = prof.FreezesTarget || prof.Fusion == ElementalFusion.Glacies;
                    bool isWind = prof.BaseElement == MagicElement.Ventus || prof.Fusion == ElementalFusion.Vortex || prof.Fusion == ElementalFusion.Inferna;
                    bool isFire = prof.BaseElement == MagicElement.Ignis || prof.CreatesMagma || prof.Fusion == ElementalFusion.Vulcan || prof.Fusion == ElementalFusion.Inferna || prof.Fusion == ElementalFusion.Solis;
                    bool isWater = prof.BaseElement == MagicElement.Aqua || prof.Fusion == ElementalFusion.Abyssus;
                    bool isUmbra = prof.BaseElement == MagicElement.Umbra || prof.Fusion == ElementalFusion.Eclipsa || prof.Fusion == ElementalFusion.Nihil;

                    // Reação 1: MOLHADO (Aqua) + RELÂMPAGO (Fulgur) -> Eletrochoque (+40% dano + Stun 1.4s interrompendo canalização!)
                    if (targetIsWet && isElectric)
                    {
                        effectiveDamage = Mathf.Max(effectiveDamage, prof.BaseDamage * 0.5f) * 1.40f;
                        if (targetNetCombatant != null) targetNetCombatant.CleanseWet();
                        tracker.CleanseWet();
                        tracker.ApplyStun(1.4f);
                        tracker.RecordReaction("ElectroShock");

                        if (targetMage != null)
                        {
                            targetMage.RequestApplyStun(1.4f);
                            targetMage.RequestApplyControlDebuff(0.45f, 0.45f, 1.4f, rootDuration: 1.1f);
                        }
                        ChanneledBeamController.InterruptForOwner(target);
                        ArcaneCombatUtils.SpawnBurst(hitPoint, 2.8f, new Color(0.95f, 0.98f, 0.30f), null);
                        Debug.Log($"[ElementalChemistry] ELETROCHOQUE (Aqua + Fulgur) em '{target.PlayerId}'! Dano={effectiveDamage:0.0} | Stun=1.4s");
                    }
                    // Fulgur em alvo seco -> Stun breve (0.8s) interrompendo canalização
                    else if (isElectric)
                    {
                        tracker.ApplyStun(0.8f);
                        if (targetMage != null) targetMage.RequestApplyStun(0.8f);
                        ChanneledBeamController.InterruptForOwner(target);
                    }
                    // Reação 2: GELO (Glacies) -> 3 acúmulos = Congelado 2.5s; se já estiver Molhado (Aqua) = 1 único hit congela!
                    else if (isIce)
                    {
                        if (targetIsWet)
                        {
                            effectiveDamage = Mathf.Max(effectiveDamage, prof.BaseDamage * 0.5f) * 1.25f;
                            if (targetNetCombatant != null) targetNetCombatant.CleanseWet();
                            tracker.CleanseWet();
                            ArcaneCombatUtils.SpawnBurst(hitPoint, 2.6f, new Color(0.55f, 0.95f, 1.0f), null);
                        }
                        tracker.ApplyChillStack(targetIsWet, freezeDuration: 2.5f);
                        if (targetMage != null) targetMage.RequestApplyChillStack(targetIsWet, freezeDuration: 2.5f);
                    }
                    // Reação 3: EM CHAMAS (Ignis) + VENTO (Ventus/Vortex) -> Combustão Explosiva em Área!
                    else if (targetIsBurning && isWind)
                    {
                        if (targetNetCombatant != null) targetNetCombatant.CleanseBurn();
                        tracker.CleanseBurn();
                        tracker.RecordReaction("FirestormCombustion");

                        ResolvedElementProfile fireBurstProf = ElementalFusionResolver.GetFusionProfile(ElementalFusion.Inferna, MagicElement.Ignis);
                        SpellVisualAssembler.SpawnImpactExplosion(fireBurstProf, hitPoint, scale: 1.15f, withShockwaveDome: true);
                        ApplyAreaEffectInternal(target.transform.position, 3.8f, fireBurstProf, owner, 18.0f, allowElementalReactions: false);
                        Debug.Log($"[ElementalChemistry] COMBUSTAO EXPLOSIVA (Ignis + Ventus) ao redor de '{target.PlayerId}'!");
                    }
                    // Aplicação de estados primários (Molhado / Em Chamas) + quebra de Congelamento por Ignis
                    else if (isWater)
                    {
                        if (targetNetCombatant != null) targetNetCombatant.RequestApplyWet(4.5f);
                        tracker.ApplyWet(4.5f);
                    }
                    else if (isFire)
                    {
                        // Ignis quebra Congelamento na hora!
                        tracker.BreakFreeze();
                        if (targetMage != null) targetMage.RequestBreakFreeze();

                        string atkId = owner != null ? owner.PlayerId : "IgnisBurn";
                        if (targetNetCombatant != null) targetNetCombatant.RequestApplyBurn(6.0f, 3.2f, attackerRef, atkId);
                        tracker.ApplyBurn(6.0f, 3.2f);
                    }

                    // Cegueira (Umbra): aplica 3.0s de Cegueira (removida ao conjurar Lux)
                    if (isUmbra)
                    {
                        tracker.ApplyBlind(3.0f);
                        if (targetMage != null) targetMage.RequestApplyBlind(3.0f);
                    }

                    // Assinaturas táticas exclusivas das 21 Fusões e Catalisadores (Grounding, Silence, ManaBurn, Seismos Stun, Arena Interrupt)
                    FusionSignatureEffects.ApplyTargetSignatures(prof, target, targetMage, targetNetCombatant, hitPoint);
                }

                if (effectiveDamage > 0f)
                {
                    // Em GameMode.Shared: se o alvo é outro jogador (!HasStateAuthority), envia RPC_TakeDamage para o dono dele!
                    if (targetNetCombatant != null && targetNetCombatant.Object != null && targetNetCombatant.Object.IsValid && !targetNetCombatant.HasStateAuthority)
                    {
                        targetNetCombatant.RPC_TakeDamage(effectiveDamage, attackerRef, hitPoint);
                        SpellVisualAssembler.SpawnEnemyHitSparks(prof, hitPoint);
                    }
                    else
                    {
                        HealthComponent hp = target.GetComponent<HealthComponent>();
                        if (hp != null)
                        {
                            DamageContext ctx = new DamageContext(
                                owner != null ? owner.PlayerId : "World",
                                owner != null ? owner.TeamId : TeamId.None,
                                effectiveDamage,
                                hitPoint,
                                prof != null ? prof.DialectWord : "Spell");
                            hp.TakeDamage(ctx);
                            SpellVisualAssembler.SpawnEnemyHitSparks(prof, hitPoint);
                        }
                    }
                }

                if (prof != null && prof.DrainsMana)
                {
                    NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                    if (nc != null) nc.TryConsumeManaOnHost(15f);
                }

                if (prof != null && (prof.PullsObjects || prof.PushesTargets))
                {
                    Vector3 delta = target.transform.position - center;
                    Vector3 pushDir = delta.sqrMagnitude > 0.01f ? delta.normalized : Vector3.up;
                    Vector3 force = prof.PullsObjects ? (-pushDir * 20f) : (pushDir * 12f + Vector3.up * 5f);
                    bool isVentusPush = !prof.PullsObjects && (prof.BaseElement == MagicElement.Ventus || prof.Fusion == ElementalFusion.Vortex);

                    if (targetMage != null && (isVentusPush || prof.PullsObjects))
                        targetMage.RequestApplyExternalPull(force, isVentusKnockback: isVentusPush);

                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null)
                    {
                        bool onFrozen = VoxelSurfaceStateManager.Instance != null &&
                                        VoxelSurfaceStateManager.Instance.GetSurfaceStateAt(target.transform.position - Vector3.up * 0.15f) == SurfaceState.Frozen;
                        imp.AddImpulse(isVentusPush && onFrozen ? force * 1.8f : force);
                    }
                }
            }

            // Magias com Gravis puxam TAMBÉM projéteis/magias próximas e o próprio jogador se estiver no alcance!
            if (prof != null && (prof.PullsObjects || prof.BaseElement == MagicElement.Gravis))
            {
                MagicWorld.Magic.Execution.Fields.GravityWellField.ApplyImplosionImpulse(
                    center + Vector3.up * 0.8f, Mathf.Clamp(radius * 1.65f, 9f, 24f), 20f, owner, affectOwner: true);
            }
        }

        private static Vector3 ResolveOrigin(CastLocation loc, Vector3 staffOrigin, Vector3 aimPoint)
        {
            switch (loc)
            {
                case CastLocation.Surgo: return aimPoint + Vector3.up * 0.25f;
                case CastLocation.Cado: return aimPoint + Vector3.up * 85f;
                default: return staffOrigin;
            }
        }

        private static Vector3 ResolveLaunchDirection(CastLocation loc, Vector3 origin, Vector3 aimDir, Vector3 aimPoint)
        {
            Vector3 fwd = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : Vector3.forward;
            switch (loc)
            {
                case CastLocation.Surgo: return Vector3.up;
                case CastLocation.Cado:
                    Vector3 toGround = aimPoint - origin;
                    return toGround.sqrMagnitude > 0.01f ? toGround.normalized : Vector3.down;
                default: return fwd;
            }
        }
    }

    /// <summary>
    /// Controlador determinístico de projéteis modulares com suporte às 5 Trajetórias Táticas:
    /// Vor (Direto), Sequor (Perseguidor), Spargo (Leque),
    /// Reverbero (Ricochete até 3x em terreno Marching Cubes) e Redeo (Bumerangue).
    /// </summary>
    public sealed class ModularProjectileDriver : MonoBehaviour, IClashableProjectile
    {
        public const int MaxReverberoBounces = 3;

        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private Fusion.PlayerRef _casterRef;
        private int _projectileId;
        private int _powerLevel = 2;
        private ModularSpellExecutor _executor;
        private SpellTrajectory _trajectory;
        private SpellEffectMode _effectMode;
        private Rigidbody _rb;

        private Vector3 _startPos;
        private Vector3 _axisDir;
        private Vector3 _axisRight;
        private Vector3 _axisUp;
        private Vector3 _aimTarget;
        private float _speed;
        private bool _isHeavy;
        private float _damageScale;
        private int _shotSeed;
        private SpellBlueprint _onHitPayload;

        private float _age;
        private bool _impacted;
        private int _bouncesRemaining;
        private int _terraBounceRemaining;
        private float _bounceCooldown;
        private float _signaturePulseTimer = 0.25f;
        private Vector3 _initialScale;

        // Sequor (homing)
        private CombatantIdentity _homingTarget;

        // Redeo (Bumerangue)
        private bool _redeoReturning;
        private readonly System.Collections.Generic.HashSet<int> _redeoHitTargets = new System.Collections.Generic.HashSet<int>();

        // Muta (Bomba-Relógio Adesiva 2.5s +35% dano) & Expiração controlada
        private bool _mutaStuck;
        private Transform _mutaStickTarget;
        private Vector3 _mutaLocalOffset;
        private float _maxLifetime = 5.5f;
        private bool _hasDetonated;
        private bool _telekinesisHeld;

        public bool IsRedeoReturning => _redeoReturning;
        public bool IsMutaStuck => _mutaStuck;
        public bool HasDetonated => _hasDetonated;
        public bool IsTelekinesisHeld => _telekinesisHeld;
        public ResolvedElementProfile Profile => _profile;

        public int BouncesCompleted { get; private set; }
        public SpellTrajectory Trajectory => _trajectory;
        public CombatantIdentity Owner => _owner;
        public Vector3 CurrentVelocity => _rb != null ? _rb.linearVelocity : _axisDir * _speed;
        public int ProjectileId => _projectileId;
        public int PowerLevel => _powerLevel;
        public CombatantIdentity OwnerIdentity => _owner;
        public Fusion.PlayerRef CasterRef => _casterRef;
        public Vector3 CurrentPosition => transform.position;
        public bool IsClashActive => !_impacted && !_telekinesisHeld && gameObject.activeInHierarchy;

        public void SetTelekinesisHeld(bool held)
        {
            _telekinesisHeld = held;
            if (held)
            {
                _age = Mathf.Min(_age, _maxLifetime * 0.35f);
                if (_rb != null)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
            }
        }

        public void ReleaseTelekinesisThrow(Vector3 direction, float throwSpeed, CombatantIdentity newOwner, Fusion.PlayerRef newCasterRef)
        {
            _telekinesisHeld = false;
            if (_impacted || _hasDetonated || _rb == null) return;
            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : _axisDir;
            _speed = Mathf.Max(throwSpeed, _speed * 1.35f);
            _axisDir = dir;
            _trajectory = SpellTrajectory.Vor;
            _age = 0f;
            _maxLifetime = Mathf.Max(_maxLifetime, 5.0f);
            _powerLevel = Mathf.Max(_powerLevel + 1, 2);
            _damageScale = Mathf.Min(2.0f, _damageScale * 1.2f);
            _casterRef = newCasterRef;
            if (newOwner != null) _owner = newOwner;
            _rb.linearVelocity = dir * _speed;
            AlignRotationToVelocity(dir);

            Collider projCol = GetComponent<Collider>();
            if (projCol != null && newOwner != null)
            {
                Collider[] ownerCols = newOwner.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < ownerCols.Length; i++)
                    if (ownerCols[i] != null) Physics.IgnoreCollision(projCol, ownerCols[i], true);
            }
        }

        public void ReducePowerFromClash(int newPowerLevel, float damageRatio)
        {
            _powerLevel = Mathf.Max(1, newPowerLevel);
            _damageScale = Mathf.Max(0.25f, _damageScale * Mathf.Clamp01(damageRatio));
        }

        public void ShatterFromClash(Vector3 clashPoint)
        {
            if (_impacted || _hasDetonated) return;
            _impacted = true;
            _hasDetonated = true;
            SpellClashSystem.UnregisterProjectile(this);
            // Dissipação suave do chassi modular VFX_Chassis_Trias (mantém o Trail sumindo por 0.3s sem corte seco)
            ModularSpellVfxController vfxCtrl = GetComponentInChildren<ModularSpellVfxController>();
            if (vfxCtrl != null)
                vfxCtrl.PlayImpactAndFade(clashPoint);

            Destroy(gameObject);
        }

        public void ApplyParryReflect(Vector3 newDirection, CombatantIdentity newOwner, Fusion.PlayerRef newCasterRef, float speedMult = 1.30f, int powerBonus = 1)
        {
            if (_impacted || _rb == null) return;
            Vector3 dir = newDirection.sqrMagnitude > 0.001f ? newDirection.normalized : -_axisDir;
            _speed = Mathf.Max(10f, _speed * speedMult);
            _axisDir = dir;
            _trajectory = SpellTrajectory.Vor;
            _rb.linearVelocity = dir * _speed;
            AlignRotationToVelocity(dir);
            _powerLevel += Mathf.Max(1, powerBonus);
            _casterRef = newCasterRef;
            if (newOwner != null) _owner = newOwner;
        }

        public void Reflect(Vector3 newDir, CombatantIdentity newOwner)
        {
            if (_impacted || _rb == null) return;
            Vector3 dir = newDir.sqrMagnitude > 0.001f ? newDir.normalized : -_axisDir;
            _axisDir = dir;
            _trajectory = SpellTrajectory.Vor;
            _rb.linearVelocity = dir * _speed;
            AlignRotationToVelocity(dir);
            if (newOwner != null) _owner = newOwner;
        }

        public void DeflectOutward(Vector3 outwardDir)
        {
            if (_impacted || _rb == null) return;
            Vector3 dir = outwardDir.sqrMagnitude > 0.001f ? outwardDir.normalized : -_axisDir;
            _axisDir = dir;
            _trajectory = SpellTrajectory.Vor;
            _rb.linearVelocity = dir * _speed;
            AlignRotationToVelocity(dir);
        }

        public void Initialize(
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            SpellTrajectory trajectory,
            SpellEffectMode effectMode,
            Vector3 startPos,
            Vector3 launchDir,
            Vector3 aimTarget,
            float speed,
            bool isHeavy = false,
            float damageScale = 1f,
            int shotSeed = 0,
            SpellBlueprint onHitPayload = null,
            int powerLevel = 2,
            float maxLifetime = 5.5f)
        {
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _trajectory = trajectory;
            _effectMode = effectMode;
            _startPos = startPos;
            _axisDir = launchDir.sqrMagnitude > 0.001f ? launchDir.normalized : Vector3.forward;
            _aimTarget = aimTarget;
            _speed = Mathf.Max(4f, speed);
            _isHeavy = isHeavy;
            _damageScale = Mathf.Clamp(damageScale, 0.2f, 2f);
            _shotSeed = shotSeed;
            _onHitPayload = onHitPayload;
            _powerLevel = Mathf.Max(1, powerLevel);
            _maxLifetime = Mathf.Max(0.5f, maxLifetime);
            _hasDetonated = false;
            _rb = GetComponent<Rigidbody>();
            _initialScale = transform.localScale;
            AlignRotationToVelocity(_rb != null && _rb.linearVelocity.sqrMagnitude > 0.001f ? _rb.linearVelocity : _axisDir);
            if (ModularSpellExecutor.IsBouncingRockProfile(_profile) && _trajectory != SpellTrajectory.Reverbero)
                _terraBounceRemaining = 1; // Apenas rocha sólida (Terra/Obside/Seismos) quica 1x; Lama (Lutum) e Magma (Vulcan) dão splat direto!

            Fusion.NetworkObject ownerNet = owner != null ? owner.GetComponent<Fusion.NetworkObject>() : null;
            _casterRef = (ownerNet != null && ownerNet.IsValid)
                ? (ownerNet.StateAuthority != Fusion.PlayerRef.None ? ownerNet.StateAuthority : ownerNet.InputAuthority)
                : Fusion.PlayerRef.None;
            _projectileId = SpellClashSystem.AllocateProjectileId(shotSeed);
            SpellClashSystem.RegisterProjectile(this);

            _axisRight = Vector3.Cross(Vector3.up, _axisDir);
            if (_axisRight.sqrMagnitude < 0.001f) _axisRight = Vector3.right;
            _axisRight.Normalize();
            _axisUp = Vector3.Cross(_axisDir, _axisRight).normalized;

            if (_trajectory == SpellTrajectory.Reverbero)
            {
                _bouncesRemaining = MaxReverberoBounces;
            }
            else if (_trajectory == SpellTrajectory.Sequor)
            {
                _homingTarget = FindBestHomingTarget(_startPos, _axisDir, _owner);
            }
        }

        private void FixedUpdate()
        {
            if (_impacted || _hasDetonated || _mutaStuck || _telekinesisHeld || _rb == null) return;
            float dt = Time.fixedDeltaTime;
            _age += dt;
            if (_bounceCooldown > 0f) _bounceCooldown -= dt;

            // Expiração natural ao fim do tempo máximo de vida -> explosão elemental de encerramento!
            if (_age >= _maxLifetime)
            {
                ExpireWithElementalExplosion(transform.position);
                return;
            }

            // Identidade física em voo por Fusão / Elemento (TRIAS_CONCEPT_DESIGN_RULES.md)
            if (_profile != null && _trajectory != SpellTrajectory.Sequor && _trajectory != SpellTrajectory.Redeo)
            {
                if (_profile.IsFusion)
                {
                    switch (_profile.Fusion)
                    {
                        case ElementalFusion.Abyssus:
                        case ElementalFusion.Stella:
                            _rb.linearVelocity += Vector3.down * (5.5f * dt);
                            break;
                        case ElementalFusion.Nebula:
                            // Vapor: expande em nuvem larga (+65%)
                            transform.localScale = _initialScale * (1f + Mathf.Clamp01(_age / 1.4f) * 0.65f);
                            break;
                        case ElementalFusion.Inferna:
                            transform.localScale = _initialScale * (1f + Mathf.Clamp01(_age / 1.1f) * 0.35f);
                            break;
                        case ElementalFusion.Cineris:
                            transform.localScale = _initialScale * (1f + Mathf.Clamp01(_age / 1.2f) * 0.22f);
                            break;
                        case ElementalFusion.Fulgur:
                            // Relâmpago: micro-zigue-zague elétrico lateral sem perder o alvo
                            float zig = Mathf.Sin(_age * 52f + _shotSeed) * 6.5f;
                            _rb.linearVelocity = (_axisDir * _speed) + (_axisRight * zig);
                            break;
                    }
                }
                else
                {
                    if (_profile.BaseElement == MagicElement.Aqua)
                    {
                        // Fluido pesado: arco suave de gravidade
                        _rb.linearVelocity += Vector3.down * (6.5f * dt);
                    }
                    else if (_profile.BaseElement == MagicElement.Ignis)
                    {
                        // Bola de fogo expansiva em voo (+28% ao longo de 1.2s)
                        float grow = 1f + Mathf.Clamp01(_age / 1.2f) * 0.28f;
                        transform.localScale = _initialScale * grow;
                    }
                }
            }

            switch (_trajectory)
            {
                case SpellTrajectory.Sequor:
                    StepSequor(dt);
                    break;
                case SpellTrajectory.Reverbero:
                    StepReverbero(dt);
                    break;
                case SpellTrajectory.Redeo:
                    StepRedeo(dt);
                    break;
            }

            AlignRotationToVelocity(_rb.linearVelocity);
            FusionSignatureEffects.TickInFlightSignatures(transform.position, _profile, _owner, _executor, ref _signaturePulseTimer);
        }

        private void LateUpdate()
        {
            if (_impacted || _mutaStuck || _rb == null) return;
            AlignRotationToVelocity(_rb.linearVelocity);
        }

        private void AlignRotationToVelocity(Vector3 velocity)
        {
            if (velocity.sqrMagnitude <= 0.001f) return;
            Quaternion targetRot = ModularSpellVfxController.ComputeSafeLookRotation(velocity);
            transform.rotation = targetRot;
            if (_rb != null) _rb.rotation = targetRot;
        }

        private void StepRedeo(float dt)
        {
            if (!_redeoReturning)
            {
                _rb.linearVelocity = _axisDir * _speed;
                if (Vector3.Distance(_startPos, transform.position) >= 17.5f || _age >= 1.15f)
                {
                    _redeoReturning = true;
                    _redeoHitTargets.Clear(); // Reseta alvos atingidos para causar dano na volta também!
                }
            }
            else
            {
                Vector3 returnTarget = _owner != null ? _owner.transform.position + Vector3.up * 1.15f : _startPos;
                Vector3 toOwner = returnTarget - transform.position;
                if (toOwner.magnitude <= 1.5f)
                {
                    if (_hasDetonated || _impacted) return;
                    _impacted = true;
                    _hasDetonated = true;
                    SpellClashSystem.UnregisterProjectile(this);
                    ElementalEndExplosionVfx.Spawn(_profile, transform.position, baseScale: 0.72f);
                    SpellAudioLibrary.PlayImpact(_profile, transform.position);
                    ModularSpellVfxController redeoVfx = GetComponentInChildren<ModularSpellVfxController>();
                    if (redeoVfx != null) redeoVfx.PlayImpactAndFade(transform.position);
                    Destroy(gameObject);
                    return;
                }
                Vector3 retDir = toOwner.normalized;
                _rb.linearVelocity = retDir * (_speed * 1.15f);
                AlignRotationToVelocity(retDir);
            }
        }

        private void AttachMutaStickyBomb(Collider hitCollider, Vector3 hitPos)
        {
            if (_mutaStuck) return;
            _mutaStuck = true;
            if (_rb != null)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.isKinematic = true;
            }
            Collider myCol = GetComponent<Collider>();
            if (myCol != null) myCol.enabled = false;

            if (hitCollider != null)
            {
                CombatantIdentity stuckTarget = hitCollider.GetComponentInParent<CombatantIdentity>();
                _mutaStickTarget = stuckTarget != null ? stuckTarget.transform : hitCollider.transform;
                _mutaLocalOffset = _mutaStickTarget.InverseTransformPoint(hitPos);
            }

            StartCoroutine(MutaStickyCountdownRoutine());
        }

        private System.Collections.IEnumerator MutaStickyCountdownRoutine()
        {
            const float fuseDuration = 2.5f;
            float elapsed = 0f;
            float beepTimer = 0.45f;
            Vector3 baseScale = transform.localScale;

            while (elapsed < fuseDuration)
            {
                elapsed += Time.deltaTime;
                if (_mutaStickTarget != null)
                    transform.position = _mutaStickTarget.TransformPoint(_mutaLocalOffset);

                float p = Mathf.Clamp01(elapsed / fuseDuration);
                float blink = 1f + Mathf.Sin(elapsed * Mathf.Lerp(10f, 38f, p)) * 0.28f;
                transform.localScale = baseScale * blink;

                beepTimer -= Time.deltaTime;
                if (beepTimer <= 0f)
                {
                    beepTimer = Mathf.Lerp(0.45f, 0.12f, p);
                    SpellAudioLibrary.PlayPortaArm(transform.position);
                }
                yield return null;
            }

            _damageScale *= 1.35f; // +35% de dano na detonação da bomba adesiva!
            _isHeavy = true;
            DetonateAt(transform.position);
        }

        private void StepSequor(float dt)
        {
            if (_homingTarget == null)
                _homingTarget = FindBestHomingTarget(transform.position, _rb.linearVelocity.normalized, _owner);

            if (_homingTarget != null)
            {
                Vector3 targetPos = _homingTarget.transform.position + Vector3.up * 1.1f;
                Vector3 desiredDir = (targetPos - transform.position).normalized;
                Vector3 curDir = _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : _axisDir;
                Vector3 steered = Vector3.RotateTowards(curDir, desiredDir, 220f * Mathf.Deg2Rad * dt, 0f).normalized;
                _rb.linearVelocity = steered * _speed;
                AlignRotationToVelocity(steered);
            }
        }

        private void StepReverbero(float dt)
        {
            Vector3 vel = _rb.linearVelocity;
            float stepDist = vel.magnitude * dt + 0.35f;
            if (stepDist <= 0.01f || _bounceCooldown > 0f) return;

            Vector3 dir = vel.normalized;
            if (Physics.SphereCast(transform.position, 0.22f, dir, out RaycastHit hit, stepDist, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponent<SpellCollisionVolume>() != null) return;
                CombatantIdentity hitCombatant = hit.collider.GetComponentInParent<CombatantIdentity>();
                if (hitCombatant != null && hitCombatant == _owner) return;

                // Se acertou um jogador/alvo, explode imediatamente!
                if (hitCombatant != null)
                {
                    DetonateAt(hit.point);
                    return;
                }

                // Se acertou terreno (Marching Cubes / obstáculos) e ainda tem ricochetes, reflete!
                if (_bouncesRemaining > 0)
                {
                    PerformRicochet(hit.point, hit.normal, dir);
                }
                else
                {
                    DetonateAt(hit.point);
                }
            }
        }

        private void PerformRicochet(Vector3 hitPoint, Vector3 hitNormal, Vector3 incomingDir)
        {
            _bouncesRemaining--;
            BouncesCompleted++;
            _bounceCooldown = 0.06f;

            Vector3 reflected = Vector3.Reflect(incomingDir, hitNormal).normalized;
            transform.position = hitPoint + hitNormal * 0.28f;
            _rb.linearVelocity = reflected * _speed;
            AlignRotationToVelocity(reflected);

            SpellAudioLibrary.PlayImpact(_profile, hitPoint);
            ArcaneCombatUtils.SpawnBurst(hitPoint, 0.9f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);
            Debug.Log($"[ModularProjectileDriver] Reverbero ricochete #{BouncesCompleted}! Restantes={_bouncesRemaining} | normal={hitNormal}");
        }

        private void OnDestroy()
        {
            SpellClashSystem.UnregisterProjectile(this);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_impacted || _telekinesisHeld || other == null) return;

            // Spell Clash: colisão Projétil x Projétil inimigo no ar!
            IClashableProjectile otherProj = other.GetComponentInParent<IClashableProjectile>();
            if (otherProj != null && !ReferenceEquals(otherProj, this))
            {
                if (SpellClashSystem.TryResolveProjectileClash(this, otherProj))
                    return;
            }

            // Qualquer projétil Trias atingindo uma SpellTrap armada detona a armadilha imediatamente!
            SpellTrap hitTrap = other.GetComponentInParent<SpellTrap>();
            if (hitTrap != null && hitTrap.IsArmed)
            {
                hitTrap.TriggerTrap(transform.position);
                DetonateAt(transform.position);
                return;
            }

            if (other.GetComponent<SpellCollisionVolume>() != null) return;
            CombatantIdentity hitOwner = other.GetComponentInParent<CombatantIdentity>();
            if (hitOwner != null && hitOwner == _owner) return;

            // Lux em superfícies Frozen / Crysta: reflete automaticamente via Vector3.Reflect (até 2 reflexões)!
            if (_profile != null && _profile.BaseElement == MagicElement.Lux && hitOwner == null &&
                BouncesCompleted < 2 && _bounceCooldown <= 0f &&
                VoxelSurfaceStateManager.IsReflectiveSurfaceAt(transform.position, other))
            {
                Vector3 dir = _rb != null && _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : _axisDir;
                Vector3 reflNormal = Vector3.up;
                if (Physics.Raycast(transform.position - dir * 0.8f, dir, out RaycastHit luxHit, 2.2f, ~0, QueryTriggerInteraction.Ignore))
                    reflNormal = luxHit.normal;
                PerformRicochet(transform.position, reflNormal, dir);
                return;
            }

            // Terra (pedregulho pesado): quica 1x no terreno antes de explodir!
            if (_terraBounceRemaining > 0 && hitOwner == null && _bounceCooldown <= 0f)
            {
                _terraBounceRemaining--;
                Vector3 dir = _rb != null && _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : _axisDir;
                Vector3 normal = Vector3.up;
                if (Physics.Raycast(transform.position - dir * 0.6f, dir, out RaycastHit terraHit, 1.8f, ~0, QueryTriggerInteraction.Ignore))
                    normal = terraHit.normal;
                PerformRicochet(transform.position, normal, dir);
                if (_rb != null) _rb.linearVelocity *= 0.72f; // Perde energia cinética no quique pesado
                return;
            }

            // Para Reverbero, se tocou terreno sem o SphereCast ter pego antes, tenta refletir
            if (_trajectory == SpellTrajectory.Reverbero && hitOwner == null && _bouncesRemaining > 0 && _bounceCooldown <= 0f)
            {
                Vector3 dir = _rb != null && _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : _axisDir;
                if (Physics.Raycast(transform.position - dir * 0.6f, dir, out RaycastHit hit, 1.8f, ~0, QueryTriggerInteraction.Ignore))
                {
                    PerformRicochet(hit.point, hit.normal, dir);
                    return;
                }
                PerformRicochet(transform.position, Vector3.up, dir);
                return;
            }

            // Redeo (Bumerangue) atravessa inimigos causando dano sem se destruir (ida e volta!)
            if (_trajectory == SpellTrajectory.Redeo && hitOwner != null)
            {
                if (_redeoHitTargets.Add(hitOwner.gameObject.GetHashCode()) && _executor != null && _profile != null)
                    _executor.ApplyAreaEffectAuthoritative(transform.position, 2.2f, _profile, _owner, _profile.BaseDamage * 0.65f);
                return;
            }

            // Muta: gruda na superfície/inimigo por 2.5s antes de detonar (+35% dano)
            if (_effectMode == SpellEffectMode.Muta && !_mutaStuck)
            {
                AttachMutaStickyBomb(other, transform.position);
                return;
            }

            DetonateAt(transform.position);
        }

        private void ExpireWithElementalExplosion(Vector3 pos)
        {
            if (_hasDetonated || _impacted) return;
            _hasDetonated = true;
            _impacted = true;

            SpellClashSystem.UnregisterProjectile(this);
            bool heavyEnd = _isHeavy || _effectMode == SpellEffectMode.Fragor || _effectMode == SpellEffectMode.Muta;
            ElementalEndExplosionVfx.Spawn(_profile, pos, baseScale: heavyEnd ? 1.15f : 0.90f, isFragorOrMuta: heavyEnd, triggerImpactFrameAndShake: heavyEnd);
            SpellAudioLibrary.PlayImpact(_profile, pos);

            ModularSpellVfxController vfxCtrl = GetComponentInChildren<ModularSpellVfxController>();
            if (vfxCtrl != null)
                vfxCtrl.PlayImpactAndFade(pos);

            Destroy(gameObject);
        }

        private void DetonateAt(Vector3 pos)
        {
            if (_hasDetonated || _impacted) return;
            _hasDetonated = true;
            _impacted = true;

            bool heavyBlast = _isHeavy || _effectMode == SpellEffectMode.Fragor || _effectMode == SpellEffectMode.Muta;
            SpellVisualAssembler.SpawnImpactExplosion(_profile, pos, heavyBlast ? 1.15f : 0.88f, withShockwaveDome: heavyBlast);
            SpellAudioLibrary.PlayImpact(_profile, pos);

            if (_profile != null && _executor != null)
            {
                float dmg = _profile.BaseDamage * _damageScale;
                float explodeRadius = _profile.VoxelExplosionRadius * (_damageScale < 0.9f ? 0.72f : 1f);
                if (_profile.IsFusion && (_profile.Fusion == ElementalFusion.Lutum || _profile.Fusion == ElementalFusion.Vulcan || _profile.Fusion == ElementalFusion.Venenum))
                    explodeRadius *= 1.55f; // Splat amplo de lama / magma / veneno!
                else if (!_profile.IsFusion && _profile.BaseElement == MagicElement.Aqua)
                    explodeRadius *= 1.45f; // Poça de água mais larga!
                _executor.ApplyAreaEffectAuthoritative(pos, Mathf.Max(2.2f, explodeRadius), _profile, _owner, dmg);
                if (_profile.PullsObjects || _profile.BaseElement == MagicElement.Gravis)
                {
                    float pullRad = Mathf.Clamp(explodeRadius * 2.5f, 12f, 22f);
                    MagicWorld.Magic.Execution.Fields.GravityWellField.ApplyImplosionImpulse(pos, pullRad, 22f, _owner, affectOwner: true);

                    // Cria um poço gravitacional real breve (1.85s) no impacto de TRIAS Gravis para curvar magias e puxar jogadores (inclusive o próprio player!)
                    GameObject wellGo = new GameObject("TriasGravisWell");
                    wellGo.transform.position = pos;
                    var well = wellGo.AddComponent<MagicWorld.Magic.Execution.Fields.GravityWellField>();
                    well.ConfigureField(_profile, _owner, pullRad, 38f, Vector3.zero, affectOwner: true);
                    Destroy(wellGo, 1.85f);
                }

                // Executa assinaturas exclusivas das 21 Fusões + Catalisador do 3º Elemento + 6 Cataclismos Triplos
                FusionSignatureEffects.ExecuteImpactSignatures(pos, _axisDir, _profile, _owner, _executor);
                // Interação ambiental universal + despejo de fluido 3D real com autoridade do dono (escorre e corrói por 20s!)
                EnvironmentalReactionHub.TriggerElementEnvironmentalReaction(pos, Mathf.Max(3.5f, explodeRadius * 1.6f), _profile, _owner, _axisDir);

                bool isOwner = !NetworkAuthorityContext.IsOnline ||
                               (_owner != null && _owner.GetComponent<Fusion.NetworkObject>() != null && _owner.GetComponent<Fusion.NetworkObject>().HasStateAuthority) ||
                               (_owner == null && NetworkAuthorityContext.IsAuthoritative);
                if (isOwner)
                {
                    if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                        VoxelNetworkManager.Instance.RequestExplodeRadius(pos, explodeRadius, 0.35f);
                    else
                        VoxelWorldManager.Instance?.ExplodeRadius(pos, explodeRadius, 0.35f);
                }
            }

            // Encadeamento no Impacto (Trigger — Estilo Noita): dispara o payload autoritativamente no hitPoint exato!
            if (_onHitPayload != null && !_onHitPayload.IsEmpty && _executor != null)
            {
                SpellBlueprint payloadToRun = _onHitPayload;
                _onHitPayload = null;
                Debug.Log($"[ModularProjectileDriver] ON-HIT TRIGGER ativado em {pos}! Disparando {payloadToRun.PrimaryCircle.element} + {payloadToRun.PrimaryCircle.shape}");
                _executor.DispatchTriggerPayloadAuthoritative(payloadToRun, _owner, pos, _axisDir, _shotSeed + 31, ModularSpellExecutor.SingleTriggerPowerScale);
            }

            // Dissipação suave do chassi modular VFX_Chassis_Trias (mantém o Trail sumindo por 0.3s sem corte seco)
            ModularSpellVfxController vfxCtrl = GetComponentInChildren<ModularSpellVfxController>();
            if (vfxCtrl != null)
                vfxCtrl.PlayImpactAndFade(pos);

            Destroy(gameObject);
        }

        private static CombatantIdentity FindBestHomingTarget(Vector3 origin, Vector3 aimDir, CombatantIdentity owner)
        {
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
            CombatantIdentity best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == owner || !c.gameObject.activeInHierarchy) continue;

                HealthComponent hp = c.GetComponent<HealthComponent>();
                if (hp != null && hp.IsDead) continue;

                Vector3 toTarget = (c.transform.position + Vector3.up * 1.1f) - origin;
                float dist = toTarget.magnitude;
                if (dist < 1.0f || dist > 38f) continue;

                float angle = Vector3.Angle(aimDir, toTarget / dist);
                if (angle > 42f) continue;

                // Prioriza o inimigo mais próximo da linha de mira
                float score = angle * 0.65f + dist * 0.35f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            return best;
        }
    }

    /// <summary>
    /// Micro-projétil em Object Pool disparado pela fragmentação Fissura (5 estilhaços em cone).
    /// </summary>
    public sealed class FissuraShardBehaviour : MonoBehaviour
    {
        private Vector3 _velocity;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private float _damageScale;
        private bool _active;

        public void Launch(Vector3 dir, float speed, ResolvedElementProfile profile, CombatantIdentity owner, ModularSpellExecutor executor, float damageScale)
        {
            _velocity = dir.normalized * Mathf.Max(8f, speed);
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _damageScale = damageScale;
            _active = true;
        }

        private void Update()
        {
            if (!_active) return;
            float dt = Time.deltaTime;
            Vector3 step = _velocity * dt;
            if (Physics.Raycast(transform.position, _velocity.normalized, out RaycastHit hit, step.magnitude + 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                CombatantIdentity cid = hit.collider.GetComponentInParent<CombatantIdentity>();
                if (cid == null || cid != _owner)
                {
                    _active = false;
                    if (_executor != null && _profile != null)
                        _executor.ApplyAreaEffectAuthoritative(hit.point, 1.8f, _profile, _owner, _profile.BaseDamage * _damageScale);
                    SpellObjectPool.Release(gameObject);
                    return;
                }
            }
            transform.position += step;
        }

        private void OnDisable()
        {
            _active = false;
        }
    }
}
