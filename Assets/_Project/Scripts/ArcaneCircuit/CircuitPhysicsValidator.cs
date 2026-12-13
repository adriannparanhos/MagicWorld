using MagicWorld.ArcaneLanguage;

namespace MagicWorld.ArcaneCircuit
{
    /// <summary>
    /// Validador de Leis Físicas e Conflitos por etapa do circuito.
    /// Detecta vetores opostos (Pressio+Expando, Impello+Sisto), excesso de vetores (>3),
    /// Lei de Reficio e ausência de vetor de direção na Etapa 1.
    /// </summary>
    public static class CircuitPhysicsValidator
    {
        public static CircuitValidationReport Validate(ArcaneCircuitBlueprint bp)
        {
            CircuitValidationReport report = new CircuitValidationReport
            {
                status = CircuitValidationStatus.Stable,
                reason = "Circuito equilibrado — núcleo pronto para conjuração."
            };

            if (bp == null || bp.IsEmpty)
            {
                report.status = CircuitValidationStatus.Unstable;
                report.reason = "Circuito vazio — adicione Matéria e Vetores.";
                return report;
            }

            // Avalia conflitos críticos na Etapa 1 e na Etapa 2
            if (CheckStageConflict(bp.primaryStage, "Etapa 1", ref report)) return report;
            if (bp.HasSecondaryStage && CheckStageConflict(bp.secondaryStage, "Etapa 2", ref report)) return report;

            CircuitStage s1 = bp.primaryStage;

            // Lei de Reficio (Restaurar)
            if (s1.HasVector(ArcaneVector.Reficio))
            {
                if (s1.HasElement(ArcaneElement.Ignis) || s1.HasElement(ArcaneElement.Fulmen))
                {
                    report.status = CircuitValidationStatus.Paradox;
                    report.collapsesInHand = true;
                    report.triggersOverloadRecoil = true;
                    report.reason = "PARADOXO (Reficio): Fogo/Raio não regeneram carne — cauterização/auto-dano!";
                    return report;
                }

                if (s1.HasElement(ArcaneElement.Gravis))
                {
                    report.status = CircuitValidationStatus.Paradox;
                    report.collapsesInHand = true;
                    report.triggersOverloadRecoil = true;
                    report.reason = "PARADOXO (Reficio): Gravidade não restaura — implosão na mão!";
                    return report;
                }

                if (s1.HasElement(ArcaneElement.Lux))
                {
                    report.isPureHeal = true;
                    report.reason = "Lei de Reficio + Lux: Restauração pura de HP.";
                    return report;
                }

                if (s1.HasElement(ArcaneElement.Petra))
                {
                    report.isStoneArmor = true;
                    report.reason = "Lei de Reficio + Petra: Armadura de Pedra temporária (escudo).";
                    return report;
                }
            }

            // Caos Primordial (3+ elementos)
            if (s1.reaction.isPrimordialChaos || (bp.HasSecondaryStage && bp.secondaryStage.reaction.isPrimordialChaos))
            {
                report.status = CircuitValidationStatus.Unstable;
                report.triggersOverloadRecoil = true;
                report.reason = "CAOS PRIMORDIAL (3+ elementos): poder extremo com recuo físico!";
                return report;
            }

            // Caelum + Impello na mesma etapa sem Tactus -> trajetória errática
            if (s1.HasVector(ArcaneVector.Caelum) && s1.HasVector(ArcaneVector.Impello) && bp.trigger != CircuitTrigger.Tactus)
            {
                report.status = CircuitValidationStatus.Unstable;
                report.reason = "Caelum + Impello sem Tactus: trajetória errática instável.";
                return report;
            }

            // Sem vetor de direção (Impello, Caelum, Sisto) na Etapa 1 -> manifesta no próprio conjurador!
            if (!s1.HasDirectionVector)
            {
                report.manifestsOnCaster = true;
                bool offensive = s1.elements.Count > 0 && !s1.HasElement(ArcaneElement.Lux);
                report.status = CircuitValidationStatus.Unstable;
                report.reason = offensive
                    ? "Sem direção (Impello/Caelum/Sisto): energia manifesta no próprio conjurador!"
                    : "Sem direção: núcleo manifestado ao redor do conjurador.";
                return report;
            }

            if (s1.elements.Count == 0)
            {
                report.status = CircuitValidationStatus.Unstable;
                report.reason = "Sem matéria elemental: núcleo de energia cinética pura.";
                return report;
            }

            if (bp.HasSecondaryStage)
            {
                report.reason = $"Circuito encadeado ({bp.trigger}): transição limpa entre Etapa 1 e Etapa 2.";
            }

            return report;
        }

        private static bool CheckStageConflict(CircuitStage stage, string stageLabel, ref CircuitValidationReport report)
        {
            if (stage == null || stage.IsEmpty) return false;

            if (stage.HasVector(ArcaneVector.Pressio) && stage.HasVector(ArcaneVector.Expando))
            {
                report.status = CircuitValidationStatus.PhysicalConflict;
                report.collapsesInHand = true;
                report.triggersOverloadRecoil = true;
                report.reason = $"Forças opostas na {stageLabel} (Comprimir vs Expandir) — o núcleo implode na conjuração!";
                return true;
            }

            if (stage.HasVector(ArcaneVector.Impello) && stage.HasVector(ArcaneVector.Sisto))
            {
                report.status = CircuitValidationStatus.PhysicalConflict;
                report.collapsesInHand = true;
                report.triggersOverloadRecoil = true;
                report.reason = $"Movimento e fixação simultâneos na {stageLabel} (Impello + Sisto) — colapso cinético!";
                return true;
            }

            if (stage.UniqueVectorCount() > 3)
            {
                report.status = CircuitValidationStatus.PhysicalConflict;
                report.collapsesInHand = true;
                report.triggersOverloadRecoil = true;
                report.reason = $"Sobrecarga do selo na {stageLabel} (>3 vetores) — explode no conjurador!";
                return true;
            }

            return false;
        }
    }
}
