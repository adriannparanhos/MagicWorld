using System;
using System.Collections.Generic;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    /// <summary>
    /// Executor 100% livre que combina Múltiplas Direções, Múltiplos Formatos, Múltiplos Verbos,
    /// Fusões Elementais e Leis Físicas / Paradoxos em 0ms.
    /// </summary>
    public sealed class ArcaneSpellExecutor : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Materials (URP Lit)")]
        [SerializeField] private Material baseUrpMaterial;

        [Header("Audio Clips (A.M.P. DEMO)")]
        [SerializeField] private AudioClip castClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private AudioClip whooshClip;
        [SerializeField] private AudioClip magicClip;
        [SerializeField] private AudioClip iceClip;
        [SerializeField] private AudioClip lightningClip;
        [SerializeField] private AudioClip healClip;

        private Material _translucentKineticMaterial;

        public void Execute(
            ArcaneSpellSentence s,
            CombatantIdentity owner,
            Vector3 staffOrigin,
            Vector3 aimDirection,
            Vector3 aimPoint)
        {
            if (s.IsEmpty) return;

            // Registra fusão descoberta ao conjurar
            if (s.reaction.isFusion)
            {
                ElementalReactionResolver.MarkDiscovered(s.reaction.kind);
            }

            Vector3 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector3.forward;
            Vector3 flatForward = new Vector3(dir.x, 0f, dir.z);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 ownerPos = owner != null ? owner.transform.position : staffOrigin;
            Color color = ArcaneVisuals.GetReactionColor(s);
            Material mat = s.HasElement ? baseUrpMaterial : GetOrCreateTranslucentMaterial();

            // 1. Recuo por Sobrecarga (2+ Magna, Caos Primordial, ou Magna sem forma/direção)
            if (s.lawReport.triggersOverloadRecoil)
            {
                AudioController.PlayClip3D(explosionClip != null ? explosionClip : impactClip, ownerPos, 0.95f);
                ArcaneCombatUtils.ApplyImpulse(owner, -flatForward * 15f + Vector3.up * 11f);
                if (s.reaction.isPrimordialChaos)
                {
                    ArcaneCombatUtils.SpawnBurst(staffOrigin, 2.8f, color, mat);
                    ArcaneCombatUtils.DamageSelf(owner, Mathf.Clamp(s.damage * 0.25f, 5f, 15f), s.incantation);
                }
            }

            // 2. LEI DO VERBO REFICIO (Paradoxos, Cura Pura, Armadura de Pedra, Estase)
            if (s.HasVerbType(ArcaneVerb.Reficio))
            {
                if (ExecuteReficioLaw(s, owner, ownerPos, staffOrigin, color, mat))
                {
                    return;
                }
            }

            // 3. Sem Direção com elemento destrutivo -> manifesta no próprio conjurador (Auto-Dano)
            if (!s.HasDirection && s.HasDestructiveElement())
            {
                ExecuteSelfManifestation(s, owner, ownerPos, color, mat);
                return;
            }

            // 4. Sem Formato -> descarga caótica em cada direção escolhida
            if (!s.HasForm)
            {
                ExecuteFormless(s, owner, ownerPos, staffOrigin, dir, aimPoint, color, mat);
                return;
            }

            // 5. MULTI-DIREÇÃO & MULTI-FORMATO
            List<ArcaneDirection> uniqueDirs = GetUniqueDirections(s.directions);
            if (uniqueDirs.Count == 0) uniqueDirs.Add(ArcaneDirection.Ego);

            for (int d = 0; d < uniqueDirs.Count; d++)
            {
                ExecuteFormsForDirection(s, uniqueDirs[d], owner, ownerPos, staffOrigin, dir, flatForward, aimPoint, color, mat);
            }
        }

        private bool ExecuteReficioLaw(
            ArcaneSpellSentence s,
            CombatantIdentity owner,
            Vector3 ownerPos,
            Vector3 staffOrigin,
            Color color,
            Material mat)
        {
            if (s.lawReport.triggersReficioParadox)
            {
                // Paradoxo: Cauterização/Sobrecarga ou Implosão Gravitacional
                AudioController.PlayClip3D(explosionClip != null ? explosionClip : magicClip, ownerPos, 1f);
                ArcaneCombatUtils.SpawnBurst(ownerPos + Vector3.up, 3.6f, color, mat);
                ArcaneCombatUtils.DamageSelf(owner, Mathf.Clamp(s.damage * 0.55f, 10f, 24f), s.incantation);
                ArcaneCombatUtils.AreaEffect(ownerPos, 4.5f, s.damage * 0.6f, owner, s, pushOverride: 10f);
                return true;
            }

            if (s.lawReport.isPureHeal)
            {
                HealthComponent hp = owner != null ? owner.GetComponent<HealthComponent>() : null;
                hp?.Heal(Mathf.Clamp(s.damage + 18f, 18f, 50f));
                ArcaneCombatUtils.SpawnBurst(ownerPos + Vector3.up, 2.2f, color, mat);
                AudioController.PlayClip3D(healClip != null ? healClip : magicClip, ownerPos, 0.9f);
                return true;
            }

            if (s.lawReport.isStoneArmor)
            {
                // Armadura de Pedra: anel sólido protetor ao redor do mago (não cura HP)
                AudioController.PlayClip3D(impactClip != null ? impactClip : castClip, ownerPos, 0.9f);
                ArcaneFieldZone.Create(
                    ownerPos, owner != null ? owner.transform : null, s, owner, color, mat,
                    radius: 3.5f, duration: s.durationSeconds, dps: 0f, pullStrength: -14f,
                    explodeAtEnd: s.HasVerbType(ArcaneVerb.Expando), explosionClip: explosionClip,
                    showCore: false, ownerDps: 0f);
                return true;
            }

            if (s.lawReport.isIceStasis)
            {
                AudioController.PlayClip3D(iceClip != null ? iceClip : magicClip, ownerPos, 0.9f);
                ArcaneSelfAffliction.Apply(owner, s, color, isProtectiveStasis: true);
                return true;
            }

            return false;
        }

        private void ExecuteSelfManifestation(ArcaneSpellSentence s, CombatantIdentity owner, Vector3 ownerPos, Color color, Material mat)
        {
            AudioController.PlayClip3D(explosionClip != null ? explosionClip : magicClip, ownerPos, 0.9f);

            if (s.HasElementType(ArcaneElement.Gravis))
            {
                ArcaneFieldZone.Create(
                    ownerPos, owner != null ? owner.transform : null, s, owner, color, mat,
                    radius: Mathf.Max(6f, s.radius), duration: s.durationSeconds, dps: s.damage * 0.6f,
                    pullStrength: 17f, explodeAtEnd: s.HasVerbType(ArcaneVerb.Expando),
                    explosionClip: explosionClip, showCore: false, ownerDps: 3f);
                return;
            }

            ArcaneSelfAffliction.Apply(owner, s, color, isProtectiveStasis: false);
        }

        private void ExecuteFormless(
            ArcaneSpellSentence s,
            CombatantIdentity owner,
            Vector3 ownerPos,
            Vector3 staffOrigin,
            Vector3 dir,
            Vector3 aimPoint,
            Color color,
            Material mat)
        {
            if (s.HasVerbType(ArcaneVerb.Muta) && owner != null)
            {
                CombatantIdentity swapTarget = ArcaneCombatUtils.FindNearestEnemy(
                    s.HasDirectionType(ArcaneDirection.Ibi) ? aimPoint : ownerPos + dir * 10f, 15f, owner);
                if (swapTarget != null)
                {
                    ArcaneCombatUtils.Swap(owner.gameObject, swapTarget.gameObject);
                    ArcaneCombatUtils.SpawnBurst(owner.transform.position + Vector3.up, 2f, color, mat);
                    AudioController.PlayClip3D(magicClip, owner.transform.position, 0.9f);
                    return;
                }
            }

            Vector3 burstOrigin = (!s.HasDirection || s.HasDirectionType(ArcaneDirection.Ego))
                ? ownerPos + Vector3.up * 1.1f
                : (s.HasDirectionType(ArcaneDirection.Ibi) ? aimPoint + Vector3.up * 0.8f : staffOrigin + dir * 1.5f);

            float chaoticRadius = Mathf.Clamp(s.radius * 0.95f, 2.8f, 6f);
            AudioController.PlayClip3D(ResolveAudioClip(s), burstOrigin, 0.9f);

            for (int i = 0; i < 3; i++)
            {
                ArcaneCombatUtils.SpawnBurst(burstOrigin + UnityEngine.Random.insideUnitSphere * 0.9f, chaoticRadius * 0.6f, color, mat);
            }

            ArcaneCombatUtils.AreaEffect(burstOrigin, chaoticRadius, s.damage * 0.75f, owner, s, pushOverride: 10f);
        }

        private void ExecuteFormsForDirection(
            ArcaneSpellSentence s,
            ArcaneDirection direction,
            CombatantIdentity owner,
            Vector3 ownerPos,
            Vector3 staffOrigin,
            Vector3 dir,
            Vector3 flatForward,
            Vector3 aimPoint,
            Color color,
            Material mat)
        {
            List<ArcaneForm> projForms = new List<ArcaneForm>();
            List<ArcaneForm> areaForms = new List<ArcaneForm>();

            for (int i = 0; i < s.forms.Count; i++)
            {
                ArcaneForm f = s.forms[i];
                if (f == ArcaneForm.Sphaera || f == ArcaneForm.Hasta)
                {
                    if (!projForms.Contains(f)) projForms.Add(f);
                }
                else if (f != ArcaneForm.None)
                {
                    if (!areaForms.Contains(f)) areaForms.Add(f);
                }
            }

            Vector3 anchor = ResolveAnchorPoint(direction, ownerPos, flatForward, aimPoint);

            // Multi-Form: Projectile + Area/Containment (ex: Sphaera + Carcer -> dispara Sphaera e ergue Carcer no impacto!)
            if (projForms.Count > 0)
            {
                Action<Vector3> secondaryOnHit = null;
                if (areaForms.Count > 0)
                {
                    secondaryOnHit = hitPos =>
                    {
                        for (int a = 0; a < areaForms.Count; a++)
                        {
                            SpawnStationaryForm(areaForms[a], direction, s, owner, hitPos, flatForward, color, mat, followCaster: false);
                        }
                    };
                }

                for (int p = 0; p < projForms.Count; p++)
                {
                    bool elongated = projForms[p] == ArcaneForm.Hasta;
                    ExecuteProjectileForm(s, direction, owner, staffOrigin, dir, anchor, color, mat, elongated, p == 0 ? secondaryOnHit : null);
                }
                return;
            }

            // Stationary/Area forms (supports multi-form like Murus + Vortex simultaneously!)
            bool followCaster = direction == ArcaneDirection.Ego && s.lawReport.isDefensiveEgoMantle;
            for (int a = 0; a < areaForms.Count; a++)
            {
                SpawnStationaryForm(areaForms[a], direction, s, owner, anchor, flatForward, color, mat, followCaster);
            }
        }

        private void ExecuteProjectileForm(
            ArcaneSpellSentence s,
            ArcaneDirection direction,
            CombatantIdentity owner,
            Vector3 staffOrigin,
            Vector3 dir,
            Vector3 anchor,
            Color color,
            Material mat,
            bool elongated,
            Action<Vector3> onImpactSecondary)
        {
            AudioController.PlayClip3D(ResolveAudioClip(s), staffOrigin, 0.85f);

            if (direction == ArcaneDirection.Caelum)
            {
                Vector3 skyPos = new Vector3(anchor.x, 15f, anchor.z);
                SpawnProjectile(s, owner, skyPos, Vector3.down * Mathf.Max(18f, s.speed * 0.7f), true, color, mat, elongated, s.damage, s.radius * 0.75f, onImpactSecondary);
                return;
            }

            if (direction == ArcaneDirection.Ego)
            {
                // Lei do Ego: forma ofensiva destrutiva em si mesmo causa auto-dano real!
                ArcaneCombatUtils.SpawnBurst(anchor + Vector3.up, s.radius, color, mat);
                ArcaneCombatUtils.AreaEffect(anchor, s.radius, s.damage, owner, s, pushOverride: 11f);
                if (s.lawReport.triggersSelfDamage)
                {
                    ArcaneCombatUtils.DamageSelf(owner, Mathf.Clamp(s.damage * 0.45f, 8f, 22f), s.incantation);
                }
                onImpactSecondary?.Invoke(anchor);
                return;
            }

            Vector3 spawnPos = staffOrigin + dir * 0.75f;
            bool useGravity = s.HasElementType(ArcaneElement.Petra) && s.reaction.kind != ElementalReactionKind.Plasma;
            SpawnProjectile(s, owner, spawnPos, dir * Mathf.Max(18f, s.speed), useGravity, color, mat, elongated, s.damage, 0f, onImpactSecondary);
        }

        public void SpawnProjectile(
            ArcaneSpellSentence s,
            CombatantIdentity owner,
            Vector3 spawnPos,
            Vector3 velocity,
            bool useGravity,
            Color color,
            Material mat,
            bool elongated,
            float damage,
            float areaRadius,
            Action<Vector3> onImpactSecondary = null)
        {
            string shape = elongated ? "capsule" : "sphere";
            Vector3 scale = elongated
                ? new Vector3(0.28f, 1.15f, 0.28f) * s.scale
                : Vector3.one * (0.45f * s.scale);

            GameObject go = ProceduralShapeFactory.CreateShape(shape, spawnPos, scale, color, useGravity, isSolid: false, mat);
            go.name = $"ArcaneProj_{s.displayName}";
            ProceduralShapeFactory.AttachProceduralVfx(go, ArcaneVisuals.GetVfx(s), color);

            ArcaneProjectile proj = go.AddComponent<ArcaneProjectile>();
            proj.Initialize(s, owner, velocity, useGravity, damage, areaRadius, elongated, mat, impactClip, explosionClip, onImpactSecondary);
        }

        private void SpawnStationaryForm(
            ArcaneForm form,
            ArcaneDirection direction,
            ArcaneSpellSentence s,
            CombatantIdentity owner,
            Vector3 anchorPoint,
            Vector3 flatForward,
            Color color,
            Material mat,
            bool followCaster)
        {
            switch (form)
            {
                case ArcaneForm.Murus:
                    float h = 3.2f * Mathf.Clamp(s.scale, 0.7f, 1.6f);
                    float w = 4.8f * Mathf.Clamp(s.scale, 0.7f, 1.6f);
                    Vector3 wallPos = followCaster && owner != null
                        ? owner.transform.position + flatForward * 2.4f + Vector3.up * (h * 0.5f)
                        : ArcaneCombatUtils.ClampArena(new Vector3(anchorPoint.x, h * 0.5f, anchorPoint.z));

                    GameObject wall = ProceduralShapeFactory.CreateShape("cube", wallPos, new Vector3(w, h, 0.55f), color, false, isSolid: true, mat);
                    wall.name = $"ArcaneWall_{s.displayName}";
                    wall.transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
                    ProceduralShapeFactory.AttachProceduralVfx(wall, ArcaneVisuals.GetVfx(s), color);
                    AudioController.PlayClip3D(ResolveAudioClip(s), wallPos, 0.9f);
                    if (s.HasVerbType(ArcaneVerb.Expando))
                        ArcaneDelayedBurst.Schedule(wallPos, s.durationSeconds, s.radius, s.damage, s, owner, color, mat, explosionClip);
                    Destroy(wall, s.durationSeconds);
                    break;

                case ArcaneForm.Carcer:
                    float sc = Mathf.Clamp(s.scale, 0.75f, 1.5f);
                    float r = 2.4f * sc;
                    float ph = 3.4f * sc;
                    Vector3 center = ArcaneCombatUtils.ClampArena(new Vector3(anchorPoint.x, ph * 0.5f, anchorPoint.z));
                    AudioController.PlayClip3D(impactClip != null ? impactClip : castClip, center, 0.9f);
                    for (int i = 0; i < 6; i++)
                    {
                        float angle = (i / 6f) * Mathf.PI * 2f;
                        Vector3 p = new Vector3(center.x + Mathf.Cos(angle) * r, center.y, center.z + Mathf.Sin(angle) * r);
                        GameObject col = ProceduralShapeFactory.CreateShape("cylinder", p, new Vector3(0.8f, ph, 0.8f), color, false, isSolid: true, mat);
                        col.name = $"ArcaneCage_{i}";
                        ProceduralShapeFactory.AttachProceduralVfx(col, ArcaneVisuals.GetVfx(s), color);
                        Destroy(col, s.durationSeconds);
                    }
                    if (s.HasVerbType(ArcaneVerb.Expando))
                        ArcaneDelayedBurst.Schedule(center, s.durationSeconds, s.radius, s.damage, s, owner, color, mat, explosionClip);
                    break;

                case ArcaneForm.Vortex:
                    Vector3 vCenter = ArcaneCombatUtils.ClampArena(anchorPoint) + Vector3.up * 1.4f;
                    Transform follow = followCaster && owner != null ? owner.transform : null;
                    float pull = s.HasVerbType(ArcaneVerb.Impello) ? -18f : 18f;
                    AudioController.PlayClip3D(magicClip != null ? magicClip : castClip, vCenter, 0.95f);
                    ArcaneFieldZone.Create(
                        vCenter, follow, s, owner, color, mat,
                        radius: s.radius, duration: s.durationSeconds, dps: s.damage,
                        pullStrength: pull, explodeAtEnd: s.HasVerbType(ArcaneVerb.Expando),
                        explosionClip: explosionClip, showCore: follow == null, ownerDps: 0f);
                    break;

                case ArcaneForm.Pluvia:
                    Vector3 rainCenter = ArcaneCombatUtils.ClampArena(anchorPoint);
                    AudioController.PlayClip3D(whooshClip != null ? whooshClip : magicClip, rainCenter + Vector3.up * 6f, 0.9f);
                    ArcaneRainSpawner.Begin(this, rainCenter, s, owner, color, mat);
                    if (direction == ArcaneDirection.Ego && s.lawReport.triggersSelfDamage)
                    {
                        ArcaneCombatUtils.DamageSelf(owner, Mathf.Clamp(s.damage * 0.4f, 6f, 18f), s.incantation);
                    }
                    break;
            }
        }

        private static List<ArcaneDirection> GetUniqueDirections(List<ArcaneDirection> dirs)
        {
            List<ArcaneDirection> unique = new List<ArcaneDirection>();
            if (dirs == null) return unique;
            for (int i = 0; i < dirs.Count; i++)
            {
                if (dirs[i] != ArcaneDirection.None && !unique.Contains(dirs[i])) unique.Add(dirs[i]);
            }
            return unique;
        }

        private static Vector3 ResolveAnchorPoint(ArcaneDirection direction, Vector3 ownerPos, Vector3 flatForward, Vector3 aimPoint)
        {
            switch (direction)
            {
                case ArcaneDirection.Ego: return ownerPos;
                case ArcaneDirection.Ibi: return aimPoint;
                case ArcaneDirection.Caelum: return aimPoint;
                default: return ownerPos + flatForward * 4.5f;
            }
        }

        private AudioClip ResolveAudioClip(ArcaneSpellSentence s)
        {
            if (s.reaction.isPrimordialChaos) return explosionClip != null ? explosionClip : magicClip;
            switch (s.PrimaryElement)
            {
                case ArcaneElement.Glacies: return iceClip != null ? iceClip : castClip;
                case ArcaneElement.Fulmen: return lightningClip != null ? lightningClip : castClip;
                case ArcaneElement.Gravis: return magicClip != null ? magicClip : castClip;
                case ArcaneElement.Petra: return impactClip != null ? impactClip : castClip;
                case ArcaneElement.Lux: return healClip != null ? healClip : magicClip;
                default: return castClip;
            }
        }

        private Material GetOrCreateTranslucentMaterial()
        {
            if (_translucentKineticMaterial != null) return _translucentKineticMaterial;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader) { name = "ArcaneKineticTranslucent" };
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            mat.SetColor(BaseColorId, ArcaneVisuals.GetColor(ArcaneElement.None));
            mat.EnableKeyword("_EMISSION");
            mat.SetColor(EmissionColorId, new Color(0.55f, 0.85f, 1f, 1f) * 0.9f);
            _translucentKineticMaterial = mat;
            return _translucentKineticMaterial;
        }
    }
}
