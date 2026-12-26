namespace MagicWorld.Magic.Core
{
    /// <summary>7 Elementos Base oficiais (MAGIC_SYSTEM_REFERENCE.md).</summary>
    public enum MagicElement : byte
    {
        None = 0,
        Aqua = 1,    // Água
        Ignis = 2,   // Fogo
        Terra = 3,   // Terra
        Ventus = 4,  // Vento
        Lux = 5,     // Luz
        Umbra = 6,   // Trevas
        Gravis = 7   // Gravidade
    }

    /// <summary>21 Fusões Elementais oficiais (combinação ordem-independente de 2 elementos base).</summary>
    public enum ElementalFusion : byte
    {
        None = 0,
        Glacies = 1,   // Água + Vento (Gelo)
        Nebula = 2,    // Água + Fogo (Vapor)
        Lutum = 3,     // Água + Terra (Lama)
        Prisma = 4,    // Água + Luz (Prisma)
        Venenum = 5,   // Água + Trevas (Veneno / Ácido)
        Abyssus = 6,   // Água + Gravidade (Maremoto)
        Vulcan = 7,    // Fogo + Terra (Magma)
        Inferna = 8,   // Fogo + Vento (Tempestade Ígnea)
        Solis = 9,     // Fogo + Luz (Plasma / Solar)
        Cineris = 10,  // Fogo + Trevas (Chama Negra)
        Stella = 11,   // Fogo + Gravidade (Estrela / Meteoro)
        Arena = 12,    // Terra + Vento (Tempestade de Areia)
        Crysta = 13,   // Terra + Luz (Cristal)
        Obside = 14,   // Terra + Trevas (Obsidiana)
        Seismos = 15,  // Terra + Gravidade (Sismo / Terremoto)
        Fulgur = 16,   // Vento + Luz (Relâmpago)
        Vacuus = 17,   // Vento + Trevas (Vácuo)
        Vortex = 18,   // Vento + Gravidade (Tornado)
        Eclipsa = 19,  // Luz + Trevas (Eclipse)
        Quasar = 20,   // Luz + Gravidade (Pulsar)
        Nihil = 21     // Trevas + Gravidade (Buraco Negro)
    }

    /// <summary>6 Formas / Círculos de Invocação oficiais.</summary>
    public enum InvocationShape : byte
    {
        Orbis = 0,   // Círculo ○ (campo físico local ao redor do jogador)
        Trias = 1,   // Triângulo △ (disparadas)
        Penta = 2,   // Pentagrama ☆ (em área)
        Quadra = 3,  // Quadrado □ (cerco / barreiras / projetor)
        Saltus = 4,  // Mobilidade / Deslocamento / Teleporte
        Custos = 5   // Sentinela / Invocação Autônoma
    }

    /// <summary>3 modos reais de interligação entre círculos (Circuito Composicional).</summary>
    public enum CircleCombineMode : byte
    {
        Fusion = 0,       // Funde 2 elementos nas 21 fusões; se iguais, empilha massa/escala/raio
        OnHitTrigger = 1, // Gatilho: Círculo N+1 nasce no exato ponto de impacto ou término do Círculo N
        Host = 2          // Hospedeiro: Círculo N vira estrutura/corpo que carrega e dispara Círculo N+1
    }

    /// <summary>5 Trajetórias Táticas oficiais focadas no ponto mirado.</summary>
    public enum SpellTrajectory : byte
    {
        Vor = 0,       // Direto (linha reta com velocidade máxima até a mira)
        Sequor = 1,    // Perseguidor (~75% velocidade, homing suave no inimigo mais próximo da mira)
        Spargo = 2,    // Leque / Rajada (divide em 3 projéteis/instâncias em leque -14°, 0°, +14°)
        Reverbero = 3, // Ricochete (reflete no terreno/obstáculos até 3x; explode em alvo)
        Redeo = 4      // Bumerangue (vai atravessando e retorna ao conjurador)
    }

    /// <summary>Gatilho do Anel Externo.</summary>
    public enum OuterRingTrigger : byte
    {
        Clavis = 0, // Fechado (disparo imediato)
        Porta = 1   // Aberto (armadilha de toque / colisão / F)
    }

    /// <summary>6 Localizações / Formatos espaciais oficiais de conjuração.</summary>
    public enum CastLocation : byte
    {
        Locus = 0,   // Do Cajado / Na Mira (Prisão em Quadra)
        Surgo = 1,   // Do Chão p/ Cima (Muralha em Quadra)
        Cado = 2,    // Do Céu p/ Baixo
        Circum = 3,  // Pinça Lateral (2 portais à esquerda e direita cruzando no alvo)
        Pons = 4,    // Ponte / Rampa transitável inclinada na direção da mira (Quadra)
        Columna = 5  // Pilar Elevador sob os pés ou na mira que ergue quem estiver em cima (Quadra)
    }

    /// <summary>4 Efeitos / Modos de Disparo oficiais.</summary>
    public enum SpellEffectMode : byte
    {
        Flux = 0,    // Contínuo / sustentado (feixe/canalização/campo)
        Pulsus = 1,  // Ondas / rajadas ritmadas
        Fragor = 2,  // Impacto / explosão única pesada (+ voxels)
        Muta = 3     // Adesivo / atrasado 2.5s (+35% dano) ou absorção/retaliação
    }

    /// <summary>5 Arquétipos Visuais Procedurais para Magias de Área (Penta + Flux).</summary>
    public enum FluxVisualArchetype : byte
    {
        Beam = 0,        // Pilar vertical (usa PF_VFX_VerticalBeam)
        Vortex = 1,      // Funil / Tornado giratório
        Storm = 2,       // Clima / Nuvem volumétrica larga e baixa
        Singularity = 3, // Buraco Negro / Esfera preta + disco de acreção
        Eruption = 4     // Picos/cristais emergindo do chão + fumaça/brasas
    }

    /// <summary>Catalisador Universal do 3º Elemento em magias de 3º Círculo (modifica a lei física da fusão).</summary>
    public enum ThirdCircleCatalyst : byte
    {
        None = 0,
        Volatile = 1,    // + Ignis: explosão secundária em cadeia
        Spread = 2,      // + Aqua: +50% raio/espalhamento de superfície
        Colossal = 3,    // + Terra: massa/escala colossal + obstáculo/cratera
        Cyclonic = 4,    // + Ventus: velocidade/vórtice ciclônico que levanta alvos
        Refractory = 5,  // + Lux: refração em 3 feixes perfurantes em estrela
        Cursed = 6,      // + Umbra: maldição de dreno de mana + silêncio breve
        Collapse = 7     // + Gravis: colapso/implosão gravitacional no impacto
    }

    /// <summary>Todos os 35 Cataclismos Triplos (todas as combinações ordem-independentes de 3 elementos distintos).</summary>
    public enum TripleCataclysm : byte
    {
        None = 0,
        // 6 Cataclismos Originais
        Cataclysmus = 1,   // Ignis + Terra + Gravis (Chuva de Meteoros de Magma)
        Aurora = 2,        // Aqua + Ventus + Lux (Tempestade Glacial Refratária)
        Supernova = 3,     // Ignis + Ventus + Lux (Explosão Solar Ciclônica)
        Singularis = 4,    // Umbra + Gravis + Lux (Eclipse de Buraco Negro)
        Miasma = 5,        // Aqua + Terra + Umbra (Pântano Ácido)
        Monolith = 6,      // Terra + Ventus + Gravis (Tornado de Rochas)
        // 29 Cataclismos Complementares (100% dos 35 trios únicos)
        Caldera = 7,       // Aqua + Ignis + Terra (Gêiser Vulcânico)
        Tempestas = 8,     // Aqua + Ignis + Ventus (Tufão Escaldante)
        Mirage = 9,        // Aqua + Ignis + Lux (Refração Solar)
        Sulfur = 10,       // Aqua + Ignis + Umbra (Névoa de Enxofre)
        Hydroflare = 11,   // Aqua + Ignis + Gravis (Colapso Hidrotermal)
        Avalanche = 12,    // Aqua + Terra + Ventus (Avalanche Glacial)
        Opalis = 13,       // Aqua + Terra + Lux (Recife de Cristal)
        Tectonis = 14,     // Aqua + Terra + Gravis (Fossa Abissal)
        Noxgelu = 15,      // Aqua + Ventus + Umbra (Nevasca Sombria)
        Maelstrom = 16,    // Aqua + Ventus + Gravis (Redemoinho Oceânico)
        Styx = 17,         // Aqua + Lux + Umbra (Maré do Eclipse)
        Tidalux = 18,      // Aqua + Lux + Gravis (Maré Pulsar)
        Leviathan = 19,    // Aqua + Umbra + Gravis (Abismo Devorador)
        Pyroclast = 20,    // Ignis + Terra + Ventus (Nuvem Piroclástica)
        Vitrifica = 21,    // Ignis + Terra + Lux (Forja Solar)
        Tartarus = 22,     // Ignis + Terra + Umbra (Fenda de Obsidiana)
        Cineravortex = 23, // Ignis + Ventus + Umbra (Tornado de Chama Negra)
        Ignisfera = 24,    // Ignis + Ventus + Gravis (Vórtice Estelar)
        Coronam = 25,      // Ignis + Lux + Umbra (Corona do Eclipse)
        Hypernova = 26,    // Ignis + Lux + Gravis (Estrela Colapsante)
        Oblivion = 27,     // Ignis + Umbra + Gravis (Buraco Negro Ígneo)
        Sirocco = 28,      // Terra + Ventus + Lux (Tempestade Elétrica de Areia)
        Desolatio = 29,    // Terra + Ventus + Umbra (Tempestade de Obsidiana)
        Obsilux = 30,      // Terra + Lux + Umbra (Selo Prismático Sombrio)
        Astralith = 31,    // Terra + Lux + Gravis (Meteoro de Cristal)
        Erebus = 32,       // Terra + Umbra + Gravis (Colapso de Obsidiana)
        Noxfulgur = 33,    // Ventus + Lux + Umbra (Relâmpago do Eclipse)
        Aetherstorm = 34,  // Ventus + Lux + Gravis (Tornado de Relâmpagos)
        Voidstorm = 35,    // Ventus + Umbra + Gravis (Furacão do Vazio)
        // Magia Proibida Secreta (6-6-6: Umbra + Umbra + Umbra)
        Doom = 36          // Fenda no Céu / Olho Abissal + Inversão Gravitacional + Pilares de Chamas Negras
    }
}
