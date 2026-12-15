using System.Collections;
using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// 5ª Forma — SALTUS (Mobilidade e Deslocamento) sincronizada em GameMode.Shared:
    /// Movimento/Teleporte/Dash/Grapple executa no dono (HasStateAuthority ou offline local) e VFX em todos os clientes:
    /// 1. Umbra: Passo Sombrio (Blink até 15m com Raycast de segurança + explosão de fumaça na origem/destino)
    /// 2. Ignis: Investida Flamejante (Dash veloz deixando trilha de fogo DoT no chão)
    /// 3. Terra: Salto Sísmico (Impulso parabólico alto; ao aterrissar: dano em área + knock-up + RPC_ApplyExplosion)
    /// 4. Gravis: Puxão Gravitacional (Feixe até 25m estilo grappling hook puxando o mago)
    /// 5. Lux: Miragem de Luz (Dash rápido deixando clone luminoso parado na origem por 3s)
    /// 6. Aqua: Surf / Recuo (Deslize rápido + onda que empurra inimigos colados)
    /// 7. Ventus: Impulso Aéreo (Boost vertical + horizontal instantâneo no ar)
    /// </summary>
    public sealed class SaltusMobilityBehaviour : MonoBehaviour
    {
        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private NetworkMagePlayer _mage;
        private CharacterController _cc;
        private Vector3 _aimDir;
        private Vector3 _aimPoint;
        private SpellBlueprint _onHitPayload;
        private bool _payloadFired;
        private bool _isOwnerAuthority;

        public bool DidBlinkTeleport { get; private set; }
        public bool DidSeismicLand { get; private set; }
        public bool DidFireTriggerPayload => _payloadFired;
        public Vector3 DestinationPoint { get; private set; }

        public void Execute(
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 aimDir,
            Vector3 aimPoint,
            SpellBlueprint onHitPayload = null)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _aimDir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : (owner != null ? owner.transform.forward : Vector3.forward);
            _aimPoint = aimPoint;
            _onHitPayload = onHitPayload;

            if (_owner != null)
            {
                _mage = _owner.GetComponent<NetworkMagePlayer>();
                _cc = _owner.GetComponent<CharacterController>();
            }
            _isOwnerAuthority = CheckIsOwnerAuthority(owner);

            switch (_circle.element)
            {
                case MagicElement.Umbra:
                    ExecuteUmbraBlink();
                    break;
                case MagicElement.Ignis:
                    StartCoroutine(ExecuteIgnisFireDash());
                    break;
                case MagicElement.Terra:
                    StartCoroutine(ExecuteTerraSeismicLeap());
                    break;
                case MagicElement.Gravis:
                    StartCoroutine(ExecuteGravisGrapple());
                    break;
                case MagicElement.Lux:
                    StartCoroutine(ExecuteLuxMirageDash());
                    break;
                case MagicElement.Aqua:
                    StartCoroutine(ExecuteAquaSurfRecuo());
                    break;
                case MagicElement.Ventus:
                    StartCoroutine(ExecuteVentusAirBoost());
                    break;
                default:
                    StartCoroutine(ExecuteVentusAirBoost());
                    break;
            }
        }

        // 1. UMBRA + SALTUS — Passo Sombrio (Blink até 15m com Raycast de segurança)
        private void ExecuteUmbraBlink()
        {
            if (_owner == null) { Destroy(gameObject); return; }

            Vector3 startPos = _owner.transform.position;
            Vector3 eyeOrigin = startPos + Vector3.up * 1.35f;
            float maxDist = _circle.effectMode == SpellEffectMode.Flux ? 15.0f : 12.5f;

            Vector3 dest = startPos + new Vector3(_aimDir.x, 0f, _aimDir.z).normalized * maxDist;
            if (Physics.Raycast(eyeOrigin, _aimDir, out RaycastHit hit, maxDist, ~0, QueryTriggerInteraction.Ignore))
            {
                // Para 1.0m antes da parede/terreno para nunca atravessar colisores
                dest = hit.point - _aimDir * 1.0f;
            }

            // Alinha ao chão abaixo do destino
            if (Physics.Raycast(dest + Vector3.up * 3.0f, Vector3.down, out RaycastHit groundHit, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (groundHit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    dest = groundHit.point + Vector3.up * 0.15f;
            }

            DestinationPoint = dest;
            SpawnSmokeBurst(startPos + Vector3.up * 0.9f, new Color(0.12f, 0.04f, 0.22f, 0.85f));
            SpawnSmokeBurst(dest + Vector3.up * 0.9f, new Color(0.28f, 0.08f, 0.45f, 0.90f));
            SpellAudioLibrary.PlayImpact(_profile, dest);

            if (_isOwnerAuthority)
            {
                TeleportOwnerSafe(dest);
                DidBlinkTeleport = true;
                if (_circle.effectMode == SpellEffectMode.Fragor && _executor != null)
                    _executor.ApplyAreaEffectAuthoritative(dest, 4.0f, _profile, _owner, _profile.BaseDamage * 0.65f);
            }

            FireTriggerPayloadAt(dest);
            Destroy(gameObject, 0.5f);
        }

        private void FireTriggerPayloadAt(Vector3 pos)
        {
            if (_payloadFired || _onHitPayload == null || _onHitPayload.IsEmpty || _executor == null) return;
            _payloadFired = true;
            SpellBlueprint payload = _onHitPayload;
            _onHitPayload = null;
            _executor.DispatchTriggerPayloadAuthoritative(payload, _owner, pos, _aimDir, 77, ModularSpellExecutor.SingleTriggerPowerScale);
        }

        private void OnDestroy()
        {
            if (!_payloadFired && _onHitPayload != null && !_onHitPayload.IsEmpty && _executor != null)
            {
                Vector3 pos = DestinationPoint.sqrMagnitude > 0.001f
                    ? DestinationPoint
                    : (_owner != null ? _owner.transform.position : transform.position);
                FireTriggerPayloadAt(pos);
            }
        }

        // 2. IGNIS + SALTUS — Investida Flamejante (Dash + trilha de fogo DoT no chão)
        private IEnumerator ExecuteIgnisFireDash()
        {
            if (_owner == null) { Destroy(gameObject); yield break; }

            Vector3 flatDir = new Vector3(_aimDir.x, 0f, _aimDir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = _owner.transform.forward;
            flatDir.Normalize();

            const float dashDuration = 0.34f;
            const float dashSpeed = 24.0f;
            float elapsed = 0f;
            float patchTimer = 0f;
            List<Vector3> firePatches = new List<Vector3>();

            while (elapsed < dashDuration && _owner != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                patchTimer -= dt;

                if (_isOwnerAuthority)
                    MoveOwnerStep(flatDir * (dashSpeed * dt));

                if (patchTimer <= 0f)
                {
                    patchTimer = 0.07f;
                    Vector3 p = SpellTrap.SnapToGround(_owner.transform.position);
                    firePatches.Add(p);
                    SpawnFireTrailPatchVisual(p, 3.2f);
                }
                yield return null;
            }

            // Trilha de chamas fica ativa por 3s aplicando DoT em inimigos que passarem por cima
            float trailElapsed = 0f;
            float tickTimer = 0f;
            while (trailElapsed < 3.0f)
            {
                trailElapsed += Time.deltaTime;
                tickTimer -= Time.deltaTime;
                if (tickTimer <= 0f && _isOwnerAuthority && _executor != null)
                {
                    tickTimer = 0.45f;
                    for (int i = 0; i < firePatches.Count; i++)
                        _executor.ApplyAreaEffectAuthoritative(firePatches[i], 2.0f, _profile, _owner, 7.5f);
                }
                yield return null;
            }

            Destroy(gameObject);
        }

        // 3. TERRA + SALTUS — Salto Sísmico (Impulso parabólico alto; ao cair: área + knock-up + RPC_ApplyExplosion)
        private IEnumerator ExecuteTerraSeismicLeap()
        {
            if (_owner == null) { Destroy(gameObject); yield break; }

            Vector3 flatDir = new Vector3(_aimDir.x, 0f, _aimDir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = _owner.transform.forward;
            flatDir.Normalize();

            Vector3 startPos = _owner.transform.position;
            float leapTime = 0.65f;
            float elapsed = 0f;
            Vector3 velocity = flatDir * 14.0f + Vector3.up * 11.5f;

            ArcaneCombatUtils.SpawnBurst(startPos + Vector3.up * 0.4f, 2.2f, _profile.PrimaryColor, null);

            while (elapsed < leapTime && _owner != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                velocity.y -= 28.0f * dt;

                if (_isOwnerAuthority)
                {
                    MoveOwnerStep(velocity * dt);
                    if (elapsed > 0.20f && _cc != null && _cc.isGrounded)
                        break;
                }
                yield return null;
            }

            // Impacto sísmico na aterrissagem!
            Vector3 landPos = _owner != null ? SpellTrap.SnapToGround(_owner.transform.position) : startPos;
            DestinationPoint = landPos;
            DidSeismicLand = true;

            SpellVisualAssembler.SpawnImpactExplosion(_profile, landPos + Vector3.up * 0.4f, scale: 1.45f, withShockwaveDome: true);
            SpellAudioLibrary.PlayImpact(_profile, landPos);

            if (_isOwnerAuthority)
            {
                if (_executor != null)
                    _executor.ApplyAreaEffectAuthoritative(landPos, 5.2f, _profile, _owner, _profile.BaseDamage * 1.15f);

                // Knock-up em inimigos próximos
                Collider[] hits = Physics.OverlapSphere(landPos + Vector3.up * 0.8f, 5.2f);
                for (int i = 0; i < hits.Length; i++)
                {
                    CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;
                    NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                    if (tm != null) tm.RequestApplyExternalPull(Vector3.up * 11.5f);
                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(Vector3.up * 11.5f);
                }

                // Cratera no VoxelWorld sincronizada via RPC_ApplyExplosion
                float craterR = _circle.effectMode == SpellEffectMode.Fragor ? 3.8f : 2.9f;
                if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                    VoxelNetworkManager.Instance.RequestExplodeRadius(landPos, craterR, 0.35f);
                else
                    VoxelWorldManager.Instance?.ExplodeRadius(landPos, craterR, 0.35f);
            }

            Destroy(gameObject, 0.4f);
        }

        // 4. GRAVIS + SALTUS — Puxão Gravitacional (Grappling Hook até 25m)
        private IEnumerator ExecuteGravisGrapple()
        {
            if (_owner == null) { Destroy(gameObject); yield break; }

            Vector3 eye = _owner.transform.position + Vector3.up * 1.35f;
            Vector3 anchor = _aimPoint;
            if (Physics.Raycast(eye, _aimDir, out RaycastHit hit, 25f, ~0, QueryTriggerInteraction.Ignore))
                anchor = hit.point - _aimDir * 0.8f;
            else if (Vector3.Distance(eye, anchor) > 25f)
                anchor = eye + _aimDir * 25f;

            DestinationPoint = anchor;

            // Feixe gravitacional Flyweight (LineRenderer + MaterialPropertyBlock)
            GameObject beamGo = new GameObject("GravisGrappleBeam");
            beamGo.transform.SetParent(transform, false);
            LineRenderer lr = beamGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.numCapVertices = 0;
            lr.startWidth = 0.22f;
            lr.endWidth = 0.14f;
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = fw.PrimaryColor;
            lr.endColor = fw.HdrCoreColor;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, fw.PrimaryColor, fw.HdrCoreColor);

            float elapsed = 0f;
            const float maxDuration = 0.75f;
            const float pullSpeed = 30.0f;

            while (elapsed < maxDuration && _owner != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                Vector3 cur = _owner.transform.position + Vector3.up * 1.1f;
                lr.SetPosition(0, cur);
                lr.SetPosition(1, anchor);

                Vector3 toAnchor = anchor - _owner.transform.position;
                if (toAnchor.magnitude < 1.6f) break;

                if (_isOwnerAuthority)
                    MoveOwnerStep(toAnchor.normalized * (pullSpeed * dt));

                yield return null;
            }

            Destroy(gameObject, 0.15f);
        }

        // 5. LUX + SALTUS — Miragem de Luz (Dash + clone luminoso parado na origem por 3s)
        private IEnumerator ExecuteLuxMirageDash()
        {
            if (_owner == null) { Destroy(gameObject); yield break; }

            Vector3 originPos = _owner.transform.position;
            Quaternion originRot = _owner.transform.rotation;
            SpawnLightMirageClone(originPos, originRot, 3.0f);

            Vector3 dashDir = new Vector3(_aimDir.x, 0f, _aimDir.z);
            if (dashDir.sqrMagnitude < 0.001f) dashDir = _owner.transform.forward;
            dashDir.Normalize();

            float elapsed = 0f;
            const float dur = 0.22f;
            while (elapsed < dur && _owner != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                if (_isOwnerAuthority)
                    MoveOwnerStep(dashDir * (28f * dt));
                yield return null;
            }

            Destroy(gameObject, 3.2f);
        }

        // 6. AQUA + SALTUS — Surf / Recuo (Deslize rápido + onda que empurra inimigos colados)
        private IEnumerator ExecuteAquaSurfRecuo()
        {
            if (_owner == null) { Destroy(gameObject); yield break; }

            Vector3 origin = _owner.transform.position;
            ArcaneCombatUtils.SpawnBurst(origin + Vector3.up * 0.5f, 4.2f, _profile.PrimaryColor, null);

            if (_isOwnerAuthority)
            {
                // Empurra inimigos colados para longe
                Collider[] hits = Physics.OverlapSphere(origin + Vector3.up * 0.8f, 4.5f);
                for (int i = 0; i < hits.Length; i++)
                {
                    CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;
                    Vector3 pushDir = (target.transform.position - origin);
                    pushDir.y = 0f;
                    pushDir = pushDir.sqrMagnitude > 0.01f ? pushDir.normalized : _owner.transform.forward;
                    NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                    if (tm != null) tm.RequestApplyExternalPull(pushDir * 13f + Vector3.up * 3f);
                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(pushDir * 13f + Vector3.up * 3f);
                }
            }

            // Desliza para frente (ou para trás em recuo se olhando para baixo/parado)
            Vector3 surfDir = new Vector3(_aimDir.x, 0f, _aimDir.z);
            if (surfDir.sqrMagnitude < 0.001f) surfDir = -_owner.transform.forward;
            surfDir.Normalize();
            if (_circle.effectMode == SpellEffectMode.Pulsus) surfDir = -surfDir; // Recuo tático

            float elapsed = 0f;
            const float dur = 0.32f;
            while (elapsed < dur && _owner != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                if (_isOwnerAuthority)
                    MoveOwnerStep(surfDir * (20f * dt));
                yield return null;
            }

            Destroy(gameObject, 0.3f);
        }

        // 7. VENTUS + SALTUS — Impulso Aéreo (Salto duplo / boost vertical + horizontal)
        private IEnumerator ExecuteVentusAirBoost()
        {
            if (_owner == null) { Destroy(gameObject); yield break; }

            ArcaneCombatUtils.SpawnBurst(_owner.transform.position + Vector3.up * 0.3f, 2.8f, _profile.PrimaryColor, null);
            Vector3 boostDir = (_aimDir * 0.7f + Vector3.up * 0.85f).normalized;

            if (_isOwnerAuthority && _mage != null)
                _mage.ActivateVentusFlight(1.1f, speedMult: 1.35f, initialLift: 8.5f);

            float elapsed = 0f;
            const float dur = 0.28f;
            while (elapsed < dur && _owner != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                if (_isOwnerAuthority)
                    MoveOwnerStep(boostDir * (19f * dt));
                yield return null;
            }

            Destroy(gameObject, 0.3f);
        }

        // ==================== HELPERS ====================

        private void TeleportOwnerSafe(Vector3 dest)
        {
            if (_mage != null)
            {
                _mage.TeleportAuthoritative(dest);
            }
            else if (_owner != null)
            {
                if (_cc != null) _cc.enabled = false;
                _owner.transform.position = dest;
                if (_cc != null) _cc.enabled = true;
            }
        }

        private void MoveOwnerStep(Vector3 delta)
        {
            if (_owner == null) return;
            if (_cc != null && _cc.enabled)
                _cc.Move(delta);
            else
                _owner.transform.position += delta;
        }

        private void SpawnSmokeBurst(Vector3 pos, Color col)
        {
            ArcaneCombatUtils.SpawnBurst(pos, 2.4f, col, null);
        }

        private void SpawnFireTrailPatchVisual(Vector3 pos, float life)
        {
            GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            patch.name = "IgnisSaltusFirePatch";
            Collider c = patch.GetComponent<Collider>();
            if (c != null) Destroy(c);
            patch.transform.position = pos + Vector3.up * 0.08f;
            patch.transform.localScale = new Vector3(1.9f, 0.08f, 1.9f);
            Renderer r = patch.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, fw.PrimaryColor, fw.HdrCoreColor);
            }
            Destroy(patch, life);
        }

        private void SpawnLightMirageClone(Vector3 pos, Quaternion rot, float duration)
        {
            GameObject clone = new GameObject("LuxSaltusMirage");
            clone.transform.SetPositionAndRotation(pos, rot);

            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            Material mat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            Color glow = new Color(fw.HdrCoreColor.r, fw.HdrCoreColor.g, fw.HdrCoreColor.b, 0.65f);

            // Silhueta luminosa do mago (corpo + cabeça) com MaterialPropertyBlock
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(clone.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            body.transform.localScale = new Vector3(0.65f, 1.15f, 0.42f);
            Renderer rb = body.GetComponent<Renderer>();
            rb.sharedMaterial = mat;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(rb, glow, fw.HdrCoreColor);

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(head.GetComponent<Collider>());
            head.transform.SetParent(clone.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            head.transform.localScale = Vector3.one * 0.48f;
            Renderer rh = head.GetComponent<Renderer>();
            rh.sharedMaterial = mat;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(rh, glow, fw.HdrCoreColor);

            Destroy(clone, duration);
        }

        private static bool CheckIsOwnerAuthority(CombatantIdentity owner)
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (owner == null) return NetworkAuthorityContext.IsAuthoritative;
            NetworkObject no = owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return no.HasStateAuthority;
        }
    }
}
