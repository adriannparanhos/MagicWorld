namespace MagicWorld.ArcaneLanguage
{
    /// <summary>
    /// Avalia as Leis da Natureza (Reficio, Ego, Acúmulo, Formatos e Direções) retornando um SpellLawReport determinístico.
    /// </summary>
    public static class ArcaneLawValidator
    {
        public static SpellLawReport Evaluate(ArcaneSpellSentence s)
        {
            SpellLawReport report = new SpellLawReport
            {
                status = SpellLawStatus.Stable,
                reason = "Encantamento em equilíbrio com as leis físicas."
            };

            if (s.IsEmpty)
            {
                report.status = SpellLawStatus.Unstable;
                report.reason = "Nenhuma palavra arcana reconhecida.";
                return report;
            }

            int magnaCount = s.CountPower(ArcanePower.Magna);
            bool overload = magnaCount >= 2 || s.reaction.isPrimordialChaos ||
                            (magnaCount >= 1 && (!s.HasForm || !s.HasDirection));
            report.triggersOverloadRecoil = overload;

            // 1. LEI DO VERBO REFICIO (Restaurar)
            if (s.HasVerbType(ArcaneVerb.Reficio))
            {
                if (s.HasElementType(ArcaneElement.Gravis))
                {
                    report.status = SpellLawStatus.Paradox;
                    report.triggersReficioParadox = true;
                    report.triggersSelfDamage = true;
                    report.reason = "PARADOXO (Implosão): Gravidade não restaura — colapso gravitacional!";
                    return report;
                }

                if (s.HasElementType(ArcaneElement.Ignis) || s.HasElementType(ArcaneElement.Fulmen))
                {
                    report.status = SpellLawStatus.Paradox;
                    report.triggersReficioParadox = true;
                    report.triggersSelfDamage = true;
                    report.reason = "PARADOXO (Cauterização): Fogo/Raio não regeneram carne — sobrecarga!";
                    return report;
                }

                if (s.HasElementType(ArcaneElement.Lux))
                {
                    report.isPureHeal = true;
                    report.status = overload ? SpellLawStatus.Unstable : SpellLawStatus.Stable;
                    report.reason = overload
                        ? "Cura de Luz em sobrecarga (recuo físico)."
                        : "Lei de Reficio + Lux: Cura pura de HP.";
                    return report;
                }

                if (s.HasElementType(ArcaneElement.Petra))
                {
                    report.isStoneArmor = true;
                    report.status = overload ? SpellLawStatus.Unstable : SpellLawStatus.Stable;
                    report.reason = "Lei de Reficio + Petra: Armadura de Pedra (escudo, não cura HP).";
                    return report;
                }

                if (s.HasElementType(ArcaneElement.Glacies))
                {
                    report.isIceStasis = true;
                    report.status = overload ? SpellLawStatus.Unstable : SpellLawStatus.Stable;
                    report.reason = "Lei de Reficio + Glacies: Estase glacial (protege temporariamente).";
                    return report;
                }
            }

            // 2. LEI DO EGO (Em si mesmo)
            bool hasEgo = s.HasDirectionType(ArcaneDirection.Ego);
            bool hasOffensiveForm = s.HasFormType(ArcaneForm.Pluvia) || s.HasFormType(ArcaneForm.Sphaera) || s.HasFormType(ArcaneForm.Hasta);
            bool hasContainmentForm = s.HasFormType(ArcaneForm.Murus) || s.HasFormType(ArcaneForm.Vortex) || s.HasFormType(ArcaneForm.Carcer);

            if (hasEgo && s.HasDestructiveElement() && hasOffensiveForm)
            {
                report.status = SpellLawStatus.SelfDamageDanger;
                report.triggersSelfDamage = true;
                report.reason = "Lei do Ego: forma ofensiva destrutiva em si mesmo causa auto-dano!";
                return report;
            }

            if (hasEgo && hasContainmentForm && !hasOffensiveForm)
            {
                report.isDefensiveEgoMantle = true;
                report.status = overload ? SpellLawStatus.Unstable : SpellLawStatus.Stable;
                report.reason = overload
                    ? "Manto de Contenção em sobrecarga (recuo físico)."
                    : "Lei do Ego: Manto de Contenção envolve o mago sem auto-dano.";
                return report;
            }

            // 3. LEI DE DIREÇÃO, FORMATO E ACÚMULO
            if (!s.HasDirection && s.HasDestructiveElement())
            {
                report.status = SpellLawStatus.SelfDamageDanger;
                report.triggersSelfDamage = true;
                report.reason = "Sem direção: energia destrutiva manifesta no próprio conjurador!";
                return report;
            }

            if (s.reaction.isPrimordialChaos)
            {
                report.status = SpellLawStatus.SelfDamageDanger;
                report.triggersSelfDamage = true;
                report.reason = "CAOS PRIMORDIAL (3+ elementos): instabilidade extrema com recuo!";
                return report;
            }

            if (!s.HasForm)
            {
                report.status = overload ? SpellLawStatus.SelfDamageDanger : SpellLawStatus.Unstable;
                report.reason = overload
                    ? "Sobrecarga sem formato: descarga caótica com recuo violento!"
                    : "Sem formato: descarga caótica sem forma sólida.";
                return report;
            }

            if (!s.HasElement)
            {
                report.status = SpellLawStatus.Unstable;
                report.reason = "Sem elemento: energia cinética translúcida pura.";
                return report;
            }

            if (overload)
            {
                report.status = SpellLawStatus.Unstable;
                report.reason = "Sobrecarga de Magna: alto custo e recuo físico no conjurador!";
                return report;
            }

            if (!s.HasDirection)
            {
                report.status = SpellLawStatus.Unstable;
                report.reason = "Sem direção: manifestação centrada no conjurador.";
                return report;
            }

            return report;
        }
    }
}
