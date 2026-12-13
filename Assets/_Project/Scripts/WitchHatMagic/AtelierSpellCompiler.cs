using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    /// <summary>
    /// Compilador geométrico determinístico de Atelier of Witch Hat (0ms):
    /// mapeia cada combinação de Selo, Signos (normais/invertidos), Simetria, Aninhamento e Ligações
    /// para uma das 10 manifestações físicas distintas (PROIBIDO usar Projectile como fallback padrão).
    /// </summary>
    public static class AtelierSpellCompiler
    {
        public static CompiledAtelierSpell Compile(AtelierSpellBlueprint bp)
        {
            CompiledAtelierSpell c = new CompiledAtelierSpell
            {
                source = bp ?? new AtelierSpellBlueprint(),
                symmetryScore = 1f,
                sizePowerMultiplier = 1f,
                linkBonusMultiplier = 1f,
                compiledByAI = false
            };

            if (bp == null || bp.IsEmpty)
            {
                c.manifestationType = "VortexField";
                c.stabilityStatus = "INSTÁVEL";
                c.grimoireAnalysisPt = "Diagrama vazio. Desenhe um Anel, escolha um Selo Central e posicione Signos ao redor.";
                c.ValidateAndClamp();
                return c;
            }

            bp.RecalculateNesting();

            // 1. Calcular simetria, tamanho, aninhamento e conflitos internos
            float totalSym = 0f;
            float maxRadius = 0.25f;
            int totalKeystones = 0;
            bool hasInternalOpposition = false;

            MagicGlyphNode innerPrimary = bp.glyphs[0];
            MagicGlyphNode outerLayer = null;

            for (int i = 0; i < bp.glyphs.Count; i++)
            {
                MagicGlyphNode g = bp.glyphs[i];
                totalSym += EvaluateGlyphSymmetry(g);
                if (g.ringRadius > maxRadius) maxRadius = g.ringRadius;
                totalKeystones += g.keystones.Count;

                if (g.parentGlyphId != -1)
                {
                    c.nestedLayerCount++;
                    innerPrimary = g; // Glifo interno define a manifestação principal!
                    outerLayer = bp.FindGlyph(g.parentGlyphId);
                }

                if (HasOpposingKeystonesInSameGlyph(g)) hasInternalOpposition = true;
            }

            c.symmetryScore = Mathf.Clamp01(totalSym / bp.glyphs.Count);
            c.sizePowerMultiplier = Mathf.Lerp(0.65f, 1.85f, Mathf.InverseLerp(0.22f, 0.88f, maxRadius));

            // 2. Avaliar Ligações (GlyphLink)
            int identicalLinks = 0;
            for (int i = 0; i < bp.links.Count; i++)
            {
                MagicGlyphNode a = bp.FindGlyph(bp.links[i].glyphIdA);
                MagicGlyphNode b = bp.FindGlyph(bp.links[i].glyphIdB);
                if (a == null || b == null) continue;
                if (AreGlyphsIdentical(a, b)) identicalLinks++;
                else c.chainedLinkCount++;
            }
            if (identicalLinks > 0) c.linkBonusMultiplier = 1f + identicalLinks * 0.55f;

            // 3. Cores e Counter-Signature
            c.primaryHexColor = "#" + ColorUtility.ToHtmlStringRGB(AtelierLabels.GetSigilColor(innerPrimary.centralSigil));
            Color secCol = outerLayer != null
                ? AtelierLabels.GetSigilColor(outerLayer.centralSigil)
                : Color.Lerp(AtelierLabels.GetSigilColor(innerPrimary.centralSigil), Color.white, 0.4f);
            c.secondaryHexColor = "#" + ColorUtility.ToHtmlStringRGB(secCol);

            if (innerPrimary.keystones.Count > 0)
            {
                c.counterSignature = new CounterSignature
                {
                    isValid = true,
                    sigil = innerPrimary.centralSigil,
                    keystone = innerPrimary.keystones[0].type,
                    isReversed = innerPrimary.keystones[0].isReversed
                };
            }

            // 4. Determinar ManifestationType rigorosamente pelas leis físicas
            c.startsArmed = bp.HasOpenRing;
            ResolveManifestation(innerPrimary, outerLayer, hasInternalOpposition, totalKeystones, c);

            // 5. Atributos finais balanceados para PvP
            float totalPower = c.sizePowerMultiplier * c.linkBonusMultiplier * (1f + c.nestedLayerCount * 0.25f);
            float symFactor = Mathf.Lerp(0.65f, 1.15f, c.symmetryScore);

            c.damage = Mathf.Clamp(16f * totalPower * symFactor, 6f, 58f);
            c.areaRadius = Mathf.Clamp(2.5f * c.sizePowerMultiplier * (1f + c.nestedLayerCount * 0.2f), 1.2f, 8.5f);
            c.scale = Mathf.Clamp(0.95f * c.sizePowerMultiplier, 0.5f, 3.4f);
            c.speed = (c.manifestationType == "Projectile" || c.manifestationType == "BoomerangUnstable")
                ? Mathf.Clamp(24f * symFactor, 14f, 34f)
                : 0f;
            c.duration = Mathf.Clamp((3.2f + c.nestedLayerCount * 1.4f) * symFactor, 1.5f, 8.5f);
            c.manaCost = Mathf.Clamp(16f + (maxRadius * 28f) + (bp.glyphs.Count - 1) * 12f + totalKeystones * 3.5f, 12f, 90f);
            c.cooldown = Mathf.Clamp(1.1f + (c.manaCost / 28f), 1.0f, 11f);

            if (c.manifestationType == "SelfFlight")
            {
                c.damage = 0f;
                c.duration = Mathf.Clamp(4.5f * c.sizePowerMultiplier, 3.0f, 9.0f);
            }

            c.ValidateAndClamp();
            return c;
        }

        private static void ResolveManifestation(
            MagicGlyphNode g,
            MagicGlyphNode outerLayer,
            bool hasInternalOpposition,
            int totalKeystones,
            CompiledAtelierSpell c)
        {
            // Regra de Instabilidade Extrema / Conflito -> BoomerangUnstable!
            if (hasInternalOpposition || c.symmetryScore < 0.45f)
            {
                c.manifestationType = "BoomerangUnstable";
                c.stabilityStatus = hasInternalOpposition ? "COLAPSO" : "INSTÁVEL";
                c.erraticSpread = 0.85f;
                c.selfRecoilForce = 12f;
                c.grimoireAnalysisPt = hasInternalOpposition
                    ? "Signos conflitantes no mesmo anel quebram a direção do selo: a massa elemental inverte o curso no ar e volta contra o próprio conjurador!"
                    : $"Simetria crítica ({Mathf.RoundToInt(c.symmetryScore * 100f)}%): o diagrama torto perde estabilidade após o lançamento e retorna em alta velocidade contra você!";
                return;
            }

            bool hasColNorm = HasKeystone(g, KeystoneType.Column, false);
            bool hasColRev = HasKeystone(g, KeystoneType.Column, true);
            bool hasDispNorm = HasKeystone(g, KeystoneType.Dispersion, false);
            bool hasDispRev = HasKeystone(g, KeystoneType.Dispersion, true);
            bool hasExpNorm = HasKeystone(g, KeystoneType.Expansion, false);
            bool hasElevNorm = HasKeystone(g, KeystoneType.Elevation, false);
            bool hasElevRev = HasKeystone(g, KeystoneType.Elevation, true);
            bool hasPulvRev = HasKeystone(g, KeystoneType.Pulverize, true);

            // Mapeamento lógico exato:
            if ((g.centralSigil == SigilElement.Wind || g.centralSigil == SigilElement.Light) && hasElevNorm)
            {
                c.manifestationType = "SelfFlight";
            }
            else if (hasExpNorm && hasElevNorm)
            {
                c.manifestationType = "ElementalCeiling";
                AddUnique(c.whileActiveBehaviors, "DamageOverTime");
            }
            else if (g.centralSigil == SigilElement.Earth && hasExpNorm)
            {
                c.manifestationType = "SolidWall";
                c.isSolidBarrier = true;
            }
            else if (g.centralSigil == SigilElement.Earth && (hasDispRev || totalKeystones == 0))
            {
                c.manifestationType = "StoneCage";
                c.isSolidBarrier = true;
            }
            else if (g.centralSigil == SigilElement.Water && (hasPulvRev || hasColRev))
            {
                c.manifestationType = "FreezeBlock";
                c.isSolidBarrier = true;
            }
            else if (hasDispRev && hasColNorm)
            {
                c.manifestationType = "Projectile";
                AddUnique(c.onHitBehaviors, "ExplodeArea");
            }
            else if (hasColNorm)
            {
                c.manifestationType = "ContinuousStream";
                c.impulseForce = 12f;
            }
            else if (hasColRev)
            {
                c.manifestationType = "VortexField";
                AddUnique(c.whileActiveBehaviors, "PullEnemies");
                AddUnique(c.whileActiveBehaviors, "DamageOverTime");
                c.impulseForce = -15f;
            }
            else if (hasElevNorm && (g.centralSigil == SigilElement.Earth || g.centralSigil == SigilElement.Fire))
            {
                c.manifestationType = "GroundEruption";
                AddUnique(c.onHitBehaviors, "LaunchUpward");
                c.impulseForce = 18f;
            }
            else if (hasElevRev)
            {
                c.manifestationType = "ElementalCeiling";
                AddUnique(c.whileActiveBehaviors, "CrushDown");
                AddUnique(c.whileActiveBehaviors, "DamageOverTime");
            }
            else if (hasDispNorm)
            {
                c.manifestationType = g.centralSigil == SigilElement.Fire ? "ElementalCeiling" : "VortexField";
                AddUnique(c.whileActiveBehaviors, "DamageOverTime");
                AddUnique(c.onHitBehaviors, "ExplodeArea");
            }
            else if (hasExpNorm)
            {
                c.manifestationType = "SolidWall";
                c.isSolidBarrier = true;
            }
            else if (g.centralSigil == SigilElement.Fire && hasPulvRev)
            {
                c.manifestationType = "BoomerangUnstable";
                c.stabilityStatus = "PARADOXO";
                c.selfDamageOnCast = 10f;
                c.grimoireAnalysisPt = "Paradoxo de Cauterização: Fogo com Integrate gera instabilidade térmica e retorna contra o conjurador.";
                return;
            }
            else
            {
                // Nunca usar Projectile como fallback!
                c.manifestationType = "GroundEruption";
            }

            // Glifo externo aninhado adiciona secondaryEffect!
            if (outerLayer != null)
            {
                switch (outerLayer.centralSigil)
                {
                    case SigilElement.Fire:
                        c.secondaryEffect = "FireAura";
                        AddUnique(c.whileActiveBehaviors, "DamageOverTime");
                        break;
                    case SigilElement.Water:
                        c.secondaryEffect = "IceFreeze";
                        break;
                    case SigilElement.Wind:
                        c.secondaryEffect = "WindPush";
                        AddUnique(c.whileActiveBehaviors, "PushEnemies");
                        break;
                    case SigilElement.Light:
                        c.secondaryEffect = "LightHeal";
                        break;
                    default:
                        c.secondaryEffect = "GravityPull";
                        AddUnique(c.whileActiveBehaviors, "PullEnemies");
                        break;
                }
            }

            c.erraticSpread = c.symmetryScore >= 0.78f ? 0f : Mathf.Clamp01((0.78f - c.symmetryScore) * 1.3f);
            c.stabilityStatus = c.startsArmed
                ? "ARMADO"
                : (c.symmetryScore >= 0.75f ? "ESTÁVEL" : "INSTÁVEL");

            int symPct = Mathf.RoundToInt(c.symmetryScore * 100f);
            string nestedNote = !string.IsNullOrEmpty(c.secondaryEffect)
                ? $" O anel externo aninhado acopla o efeito secundário {c.secondaryEffect}."
                : string.Empty;
            string armedNote = c.startsArmed
                ? " O anel aberto mantém a magia armada no cajado até fechar com [F] ou 'Claudo'."
                : string.Empty;

            c.grimoireAnalysisPt =
                $"Diagrama de {g.centralSigil} compilado como {c.GetManifestationLabelPt()} (Simetria {symPct}%).{nestedNote}{armedNote}";
        }

        private static bool HasOpposingKeystonesInSameGlyph(MagicGlyphNode g)
        {
            for (int i = 0; i < g.keystones.Count; i++)
                for (int j = i + 1; j < g.keystones.Count; j++)
                    if (g.keystones[i].type == g.keystones[j].type && g.keystones[i].isReversed != g.keystones[j].isReversed)
                        return true;
            return false;
        }

        private static bool HasKeystone(MagicGlyphNode g, KeystoneType type, bool reversed)
        {
            for (int i = 0; i < g.keystones.Count; i++)
                if (g.keystones[i].type == type && g.keystones[i].isReversed == reversed) return true;
            return false;
        }

        private static void AddUnique(List<string> list, string val)
        {
            if (!list.Contains(val)) list.Add(val);
        }

        public static float EvaluateGlyphSymmetry(MagicGlyphNode g)
        {
            int n = g.keystones.Count;
            if (n == 0) return 0.5f;

            if (n == 1)
            {
                float a = NormalizeAngle(g.keystones[0].angleDeg);
                float distToAxis = Mathf.Min(
                    Mathf.Min(AngularDiff(a, 0f), AngularDiff(a, 90f)),
                    Mathf.Min(AngularDiff(a, 180f), AngularDiff(a, 270f)));
                if (distToAxis <= 8f) return 1.0f;
                return Mathf.Clamp01(1f - (distToAxis - 8f) / 37f);
            }

            List<float> angles = new List<float>(n);
            for (int i = 0; i < n; i++) angles.Add(NormalizeAngle(g.keystones[i].angleDeg));
            angles.Sort();

            float idealStep = 360f / n;
            float totalError = 0f;
            for (int i = 0; i < n; i++)
            {
                float next = i + 1 < n ? angles[i + 1] : angles[0] + 360f;
                float gap = next - angles[i];
                float diff = Mathf.Abs(gap - idealStep);
                if (diff > 8f) totalError += diff - 8f;
            }

            float avgErr = totalError / n;
            return Mathf.Clamp01(1f - avgErr / 45f);
        }

        private static bool AreGlyphsIdentical(MagicGlyphNode a, MagicGlyphNode b)
        {
            if (a.centralSigil != b.centralSigil || a.keystones.Count != b.keystones.Count) return false;
            if (a.keystones.Count == 0) return true;
            return a.keystones[0].type == b.keystones[0].type && a.keystones[0].isReversed == b.keystones[0].isReversed;
        }

        private static float NormalizeAngle(float deg)
        {
            deg %= 360f;
            return deg < 0f ? deg + 360f : deg;
        }

        private static float AngularDiff(float a, float b)
        {
            float d = Mathf.Abs(NormalizeAngle(a) - NormalizeAngle(b));
            return d > 180f ? 360f - d : d;
        }
    }
}
