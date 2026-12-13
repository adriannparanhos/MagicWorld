using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    /// <summary>
    /// JSON executável retornado pelo Compilador de Engenharia Mágica (IA ou fallback local).
    /// Usa "manifestationType" obrigatório (10 manifestações físicas distintas) + "secondaryEffect" (aninhamento).
    /// Todos os campos são validados e clamped em C# para balanceamento PvP 3v3.
    /// </summary>
    [Serializable]
    public sealed class CompiledAtelierSpell
    {
        public string manifestationType = "ContinuousStream";
        public string secondaryEffect = string.Empty;
        public string stabilityStatus = "ESTÁVEL";
        public string grimoireAnalysisPt = string.Empty;
        public string aiRawDesignIntent = string.Empty;
        public string primaryHexColor = "#FF5511";
        public string secondaryHexColor = "#FFAA33";

        public float manaCost = 22f;
        public float cooldown = 2.0f;
        public float duration = 3.5f;
        public float scale = 1.0f;
        public float speed = 22f;
        public float damage = 18f;
        public float healOrShieldAmount = 0f;
        public float areaRadius = 2.5f;
        public float impulseForce = 0f;
        public float erraticSpread = 0f;

        public bool startsArmed;
        public bool hasGravity;
        public bool isSolidBarrier;
        public float selfDamageOnCast;
        public float selfRecoilForce;

        public List<string> whileActiveBehaviors = new List<string>();
        public List<string> onHitBehaviors = new List<string>();

        // Metadados geométricos pré-calculados em C# (salvos junto para HUD e Counter-Spell em 0ms)
        public float symmetryScore = 1f;
        public float sizePowerMultiplier = 1f;
        public float linkBonusMultiplier = 1f;
        public int nestedLayerCount;
        public int chainedLinkCount;
        public CounterSignature counterSignature;
        public bool compiledByAI;

        [NonSerialized] public AtelierSpellBlueprint source;

        public static readonly HashSet<string> AllowedManifestations = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SelfFlight", "StoneCage", "ElementalCeiling", "GroundEruption",
            "ContinuousStream", "FreezeBlock", "SolidWall", "VortexField",
            "BoomerangUnstable", "Projectile"
        };

        public static readonly HashSet<string> AllowedWhileActive = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DamageOverTime", "PullEnemies", "PushEnemies", "LiftEnemies",
            "CrushDown", "ShrinkTarget", "GrowOverTime", "OrbitCaster"
        };

        public static readonly HashSet<string> AllowedOnHit = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ExplodeArea", "SpawnBarrier", "PullCenter", "LaunchUpward",
            "CrushDown", "ChainLightning", "NullifyMagic"
        };

        public string StatusLabel => $"[{stabilityStatus}]";
        public string ManifestationBadge => $"[MANIFESTAÇÃO: {GetManifestationLabelPt()}]";
        public Color PrimaryColor => ParseHex(primaryHexColor, new Color(1f, 0.45f, 0.2f, 1f));
        public Color SecondaryColor => ParseHex(secondaryHexColor, Color.white);

        public string GetManifestationLabelPt()
        {
            switch (manifestationType)
            {
                case "SelfFlight": return "Voo";
                case "StoneCage": return "Prisão Sólida";
                case "ElementalCeiling": return "Teto Elemental";
                case "GroundEruption": return "Erupção Terrestre";
                case "ContinuousStream": return "Jato Contínuo";
                case "FreezeBlock": return "Bloco de Congelamento";
                case "SolidWall": return "Muralha Sólida";
                case "VortexField": return "Campo Vórtice";
                case "BoomerangUnstable": return "Bumerangue Instável";
                case "Projectile": return "Projétil Compacto";
                default: return manifestationType;
            }
        }

        public Color GetStatusColor()
        {
            string s = (stabilityStatus ?? string.Empty).ToUpperInvariant();
            if (s.Contains("ARMAD")) return new Color(0.35f, 0.88f, 1.0f, 1f);
            if (s.Contains("PARADOX")) return new Color(1.0f, 0.50f, 0.15f, 1f);
            if (s.Contains("COLAPS")) return new Color(1.0f, 0.25f, 0.28f, 1f);
            if (s.Contains("INST")) return new Color(1.0f, 0.78f, 0.22f, 1f);
            return new Color(0.35f, 0.96f, 0.50f, 1f);
        }

        public bool HasWhileActive(string behavior) => ContainsBehavior(whileActiveBehaviors, behavior);
        public bool HasOnHit(string behavior) => ContainsBehavior(onHitBehaviors, behavior);

        /// <summary>
        /// Validação autoritativa de orçamento PvP (clamping rígido + whitelist de manifestação e behaviors).
        /// </summary>
        public void ValidateAndClamp()
        {
            manifestationType = NormalizeManifestation(manifestationType);
            stabilityStatus = NormalizeStatus(stabilityStatus);
            if (string.IsNullOrWhiteSpace(grimoireAnalysisPt))
                grimoireAnalysisPt = $"Diagrama compilado como {GetManifestationLabelPt()} segundo as leis da engenharia mágica.";

            primaryHexColor = SanitizeHex(primaryHexColor, "#FF5511");
            secondaryHexColor = SanitizeHex(secondaryHexColor, "#FFAA33");

            manaCost = Mathf.Clamp(manaCost, 10f, 95f);
            cooldown = Mathf.Clamp(cooldown, 0.8f, 14.0f);
            duration = Mathf.Clamp(duration, 0.5f, 10.0f);
            scale = Mathf.Clamp(scale, 0.3f, 4.0f);
            speed = Mathf.Clamp(speed, 0f, 35f);
            damage = Mathf.Clamp(damage, 0f, 60f);
            healOrShieldAmount = Mathf.Clamp(healOrShieldAmount, 0f, 40f);
            areaRadius = Mathf.Clamp(areaRadius, 0.5f, 10.0f);
            impulseForce = Mathf.Clamp(impulseForce, -25f, 25f);
            erraticSpread = Mathf.Clamp01(erraticSpread);
            selfDamageOnCast = Mathf.Clamp(selfDamageOnCast, 0f, 35f);
            selfRecoilForce = Mathf.Clamp(selfRecoilForce, 0f, 22f);

            whileActiveBehaviors = FilterAllowed(whileActiveBehaviors, AllowedWhileActive);
            onHitBehaviors = FilterAllowed(onHitBehaviors, AllowedOnHit);

            if (manifestationType == "SolidWall" || manifestationType == "StoneCage" || manifestationType == "FreezeBlock")
                isSolidBarrier = true;

            if (startsArmed && stabilityStatus == "ESTÁVEL")
                stabilityStatus = "ARMADO";
        }

        public CompiledAtelierSpell Clone()
        {
            return new CompiledAtelierSpell
            {
                manifestationType = manifestationType,
                secondaryEffect = secondaryEffect,
                stabilityStatus = stabilityStatus,
                grimoireAnalysisPt = grimoireAnalysisPt,
                aiRawDesignIntent = aiRawDesignIntent,
                primaryHexColor = primaryHexColor,
                secondaryHexColor = secondaryHexColor,
                manaCost = manaCost,
                cooldown = cooldown,
                duration = duration,
                scale = scale,
                speed = speed,
                damage = damage,
                healOrShieldAmount = healOrShieldAmount,
                areaRadius = areaRadius,
                impulseForce = impulseForce,
                erraticSpread = erraticSpread,
                startsArmed = startsArmed,
                hasGravity = hasGravity,
                isSolidBarrier = isSolidBarrier,
                selfDamageOnCast = selfDamageOnCast,
                selfRecoilForce = selfRecoilForce,
                whileActiveBehaviors = whileActiveBehaviors != null ? new List<string>(whileActiveBehaviors) : new List<string>(),
                onHitBehaviors = onHitBehaviors != null ? new List<string>(onHitBehaviors) : new List<string>(),
                symmetryScore = symmetryScore,
                sizePowerMultiplier = sizePowerMultiplier,
                linkBonusMultiplier = linkBonusMultiplier,
                nestedLayerCount = nestedLayerCount,
                chainedLinkCount = chainedLinkCount,
                counterSignature = counterSignature,
                compiledByAI = compiledByAI,
                source = source
            };
        }

        private static string NormalizeManifestation(string raw)
        {
            if (!string.IsNullOrWhiteSpace(raw))
            {
                string trimmed = raw.Trim();
                foreach (string canonical in AllowedManifestations)
                    if (string.Equals(trimmed, canonical, StringComparison.OrdinalIgnoreCase))
                        return canonical;
            }
            return "ContinuousStream";
        }

        private static bool ContainsBehavior(List<string> list, string target)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static List<string> FilterAllowed(List<string> input, HashSet<string> allowed)
        {
            List<string> result = new List<string>();
            if (input == null) return result;
            for (int i = 0; i < input.Count; i++)
            {
                string val = input[i]?.Trim();
                if (string.IsNullOrEmpty(val)) continue;
                foreach (string canonical in allowed)
                {
                    if (string.Equals(val, canonical, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!result.Contains(canonical)) result.Add(canonical);
                        break;
                    }
                }
            }
            return result;
        }

        private static string NormalizeStatus(string raw)
        {
            string s = (raw ?? string.Empty).Trim().ToUpperInvariant();
            if (s.Contains("ARMAD")) return "ARMADO";
            if (s.Contains("PARADOX")) return "PARADOXO";
            if (s.Contains("COLAPS") || s.Contains("BACKFIRE")) return "COLAPSO";
            if (s.Contains("INST")) return "INSTÁVEL";
            return "ESTÁVEL";
        }

        private static string SanitizeHex(string hex, string fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            string clean = hex.Trim();
            if (!clean.StartsWith("#")) clean = "#" + clean;
            return ColorUtility.TryParseHtmlString(clean, out _) ? clean : fallback;
        }

        private static Color ParseHex(string hex, Color fallback)
        {
            return !string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex, out Color c) ? c : fallback;
        }
    }
}
