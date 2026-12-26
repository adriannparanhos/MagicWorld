using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace MagicWorld.Magic.Core
{
    [Serializable]
    public sealed class MagicCircleData
    {
        public InvocationShape shape = InvocationShape.Trias;
        public MagicElement element = MagicElement.Ignis;
        public SpellTrajectory trajectory = SpellTrajectory.Vor;
        public CastLocation location = CastLocation.Locus;
        public SpellEffectMode effectMode = SpellEffectMode.Fragor;

        public MagicCircleData Clone() => new MagicCircleData
        {
            shape = shape,
            element = element,
            trajectory = trajectory,
            location = location,
            effectMode = effectMode
        };
    }

    /// <summary>
    /// Struct compacto (apenas bytes + seed) compatível com Photon Fusion 2 INetworkStruct.
    /// Garante payload mínimo em RPCs e execução determinística em todos os clientes.
    /// </summary>
    public struct NetworkSpellBlueprint : INetworkStruct
    {
        public byte CircleCount;
        public byte OuterTrigger;
        public byte CombineMode; // Link 0 -> 1
        public byte Link12;      // Link 1 -> 2

        public byte C0Shape;
        public byte C0Element;
        public byte C0Trajectory;
        public byte C0Location;
        public byte C0Effect;

        public byte C1Shape;
        public byte C1Element;
        public byte C1Trajectory;
        public byte C1Location;
        public byte C1Effect;

        public byte C2Shape;
        public byte C2Element;
        public byte C2Trajectory;
        public byte C2Location;
        public byte C2Effect;

        public int CastSeed;

        public bool IsValid => CircleCount > 0;

        public static NetworkSpellBlueprint FromBlueprint(SpellBlueprint bp, int castSeed = 0)
        {
            NetworkSpellBlueprint net = new NetworkSpellBlueprint { CastSeed = castSeed };
            if (bp == null || bp.IsEmpty) return net;

            bp.Sanitize();
            int count = Mathf.Clamp(bp.circles.Count, 1, SpellBlueprint.MaxCircles);
            net.CircleCount = (byte)count;
            net.OuterTrigger = (byte)bp.outerTrigger;
            net.CombineMode = (byte)bp.GetLinkMode(0);
            net.Link12 = (byte)bp.GetLinkMode(1);

            MagicCircleData c0 = bp.circles[0];
            net.C0Shape = (byte)c0.shape;
            net.C0Element = (byte)c0.element;
            net.C0Trajectory = (byte)c0.trajectory;
            net.C0Location = (byte)c0.location;
            net.C0Effect = (byte)c0.effectMode;

            if (count > 1)
            {
                MagicCircleData c1 = bp.circles[1];
                net.C1Shape = (byte)c1.shape;
                net.C1Element = (byte)c1.element;
                net.C1Trajectory = (byte)c1.trajectory;
                net.C1Location = (byte)c1.location;
                net.C1Effect = (byte)c1.effectMode;
            }

            if (count > 2)
            {
                MagicCircleData c2 = bp.circles[2];
                net.C2Shape = (byte)c2.shape;
                net.C2Element = (byte)c2.element;
                net.C2Trajectory = (byte)c2.trajectory;
                net.C2Location = (byte)c2.location;
                net.C2Effect = (byte)c2.effectMode;
            }

            return net;
        }

        public SpellBlueprint ToBlueprint()
        {
            if (CircleCount == 0) return null;
            int count = Mathf.Clamp(CircleCount, 1, SpellBlueprint.MaxCircles);
            SpellBlueprint bp = new SpellBlueprint
            {
                outerTrigger = (OuterRingTrigger)OuterTrigger,
                combineMode = (CircleCombineMode)CombineMode,
                secondaryCombineMode = (CircleCombineMode)Link12,
                circles = new List<MagicCircleData>(count)
            };

            bp.circles.Add(new MagicCircleData
            {
                shape = (InvocationShape)C0Shape,
                element = (MagicElement)C0Element,
                trajectory = (SpellTrajectory)C0Trajectory,
                location = (CastLocation)C0Location,
                effectMode = (SpellEffectMode)C0Effect
            });

            if (count > 1)
            {
                bp.circles.Add(new MagicCircleData
                {
                    shape = (InvocationShape)C1Shape,
                    element = (MagicElement)C1Element,
                    trajectory = (SpellTrajectory)C1Trajectory,
                    location = (CastLocation)C1Location,
                    effectMode = (SpellEffectMode)C1Effect
                });
            }

            if (count > 2)
            {
                bp.circles.Add(new MagicCircleData
                {
                    shape = (InvocationShape)C2Shape,
                    element = (MagicElement)C2Element,
                    trajectory = (SpellTrajectory)C2Trajectory,
                    location = (CastLocation)C2Location,
                    effectMode = (SpellEffectMode)C2Effect
                });
            }

            bp.Sanitize();
            return bp;
        }
    }

    /// <summary>
    /// Receita modular oficial de uma magia (1 a 3 círculos, anel externo Clavis/Porta e interligação).
    /// Todas as magias são conjuradas instantaneamente (sem delay Tardus).
    /// </summary>
    [Serializable]
    public sealed class SpellBlueprint
    {
        public const int MaxCircles = 3;

        public List<MagicCircleData> circles = new List<MagicCircleData>();
        public OuterRingTrigger outerTrigger = OuterRingTrigger.Clavis;
        public CircleCombineMode combineMode = CircleCombineMode.Fusion;          // Conector C0 -> C1 (link01)
        public CircleCombineMode secondaryCombineMode = CircleCombineMode.Fusion; // Conector C1 -> C2 (link12)

        public CircleCombineMode GetLinkMode(int linkIndex)
        {
            return linkIndex <= 0 ? combineMode : secondaryCombineMode;
        }

        public void SetLinkMode(int linkIndex, CircleCombineMode mode)
        {
            if (linkIndex <= 0)
            {
                combineMode = mode;
                // Quando link01 é Host, por padrão link12 funde C1+C2 automaticamente no payload (exceto se o jogador escolher outro link depois)
                if (mode == CircleCombineMode.Host && ( circles == null || circles.Count <= 2 ))
                    secondaryCombineMode = CircleCombineMode.Fusion;
            }
            else
            {
                secondaryCombineMode = mode;
            }
        }

        public bool IsEmpty => circles == null || circles.Count == 0;
        public bool HasMultipleCircles => circles != null && circles.Count > 1;

        public MagicCircleData PrimaryCircle
        {
            get
            {
                if (circles == null || circles.Count == 0) return null;
                return circles[0];
            }
        }

        public static SpellBlueprint CreateDefault()
        {
            SpellBlueprint bp = new SpellBlueprint
            {
                outerTrigger = OuterRingTrigger.Clavis,
                combineMode = CircleCombineMode.Fusion,
                secondaryCombineMode = CircleCombineMode.Fusion
            };
            bp.circles.Add(new MagicCircleData());
            return bp;
        }

        /// <summary>
        /// Receita secreta da Magia Proibida DOOM (6-6-6: 3 círculos de Umbra fundidos).
        /// </summary>
        public static SpellBlueprint CreateDoomBlueprint()
        {
            SpellBlueprint bp = new SpellBlueprint
            {
                outerTrigger = OuterRingTrigger.Clavis,
                combineMode = CircleCombineMode.Fusion,
                secondaryCombineMode = CircleCombineMode.Fusion
            };
            for (int i = 0; i < MaxCircles; i++)
            {
                bp.circles.Add(new MagicCircleData
                {
                    shape = InvocationShape.Penta,
                    element = MagicElement.Umbra,
                    trajectory = SpellTrajectory.Vor,
                    location = CastLocation.Cado,
                    effectMode = SpellEffectMode.Fragor
                });
            }
            return bp;
        }

        /// <summary>
        /// Retorna verdadeiro se a receita for a combinação secreta 6-6-6 (3 círculos de Umbra em Fusão).
        /// </summary>
        public bool IsDoomForbidden()
        {
            if (circles == null || circles.Count < MaxCircles) return false;
            if (GetLinkMode(0) != CircleCombineMode.Fusion || GetLinkMode(1) != CircleCombineMode.Fusion) return false;
            return circles[0].element == MagicElement.Umbra
                && circles[1].element == MagicElement.Umbra
                && circles[2].element == MagicElement.Umbra;
        }

        public void Sanitize()
        {
            if (circles == null) circles = new List<MagicCircleData>();
            if (circles.Count == 0) circles.Add(new MagicCircleData());
            while (circles.Count > MaxCircles) circles.RemoveAt(circles.Count - 1);
            // Modo Host foi removido -> normaliza receitas antigas para Fusion
            if (combineMode == CircleCombineMode.Host || (byte)combineMode > (byte)CircleCombineMode.OnHitTrigger)
                combineMode = CircleCombineMode.Fusion;
            if (secondaryCombineMode == CircleCombineMode.Host || (byte)secondaryCombineMode > (byte)CircleCombineMode.OnHitTrigger)
                secondaryCombineMode = CircleCombineMode.Fusion;

            for (int i = 0; i < circles.Count; i++)
            {
                MagicCircleData c = circles[i];
                if ((byte)c.shape > (byte)InvocationShape.Custos) c.shape = InvocationShape.Trias;
                if ((byte)c.trajectory > (byte)SpellTrajectory.Redeo) c.trajectory = SpellTrajectory.Vor;
                if ((byte)c.effectMode > (byte)SpellEffectMode.Muta) c.effectMode = SpellEffectMode.Fragor;

                if (c.shape == InvocationShape.Penta && c.location == CastLocation.Locus)
                {
                    // Penta nunca sai do cajado (Locus); padrão seguro é Surgo (do chão p/ cima)
                    c.location = CastLocation.Surgo;
                }
                else if (c.shape == InvocationShape.Orbis)
                {
                    // Orbis foi unificado em Quadra (Vallum) -> fallback seguro em receitas antigas
                    c.shape = InvocationShape.Quadra;
                    c.location = CastLocation.Surgo;
                    c.effectMode = SpellEffectMode.Flux;
                }
                else if (c.shape == InvocationShape.Saltus)
                {
                    // Saltus foi removido do jogo -> fallback seguro para Trias em receitas antigas
                    c.shape = InvocationShape.Trias;
                    c.location = CastLocation.Locus;
                }
                else if (c.shape == InvocationShape.Custos && (c.location == CastLocation.Cado || c.location == CastLocation.Circum))
                {
                    c.location = CastLocation.Locus;
                }
            }
        }

        public SpellBlueprint Clone()
        {
            SpellBlueprint copy = new SpellBlueprint
            {
                outerTrigger = outerTrigger,
                combineMode = combineMode,
                secondaryCombineMode = secondaryCombineMode,
                circles = new List<MagicCircleData>(circles != null ? circles.Count : 0)
            };
            if (circles != null)
            {
                for (int i = 0; i < circles.Count; i++)
                    copy.circles.Add(circles[i].Clone());
            }
            return copy;
        }

        public NetworkSpellBlueprint ToNetworkStruct(int castSeed = 0)
        {
            return NetworkSpellBlueprint.FromBlueprint(this, castSeed);
        }

        public string ToCompactJson()
        {
            return JsonUtility.ToJson(this, false);
        }

        public static SpellBlueprint FromCompactJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                SpellBlueprint bp = JsonUtility.FromJson<SpellBlueprint>(json);
                bp?.Sanitize();
                return bp;
            }
            catch
            {
                return null;
            }
        }
    }
}
