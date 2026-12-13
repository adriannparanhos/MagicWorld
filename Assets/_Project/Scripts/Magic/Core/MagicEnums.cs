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

    /// <summary>7 Formas / Círculos de Invocação oficiais.</summary>
    public enum InvocationShape : byte
    {
        Orbis = 0,   // Círculo ○ (ao redor do jogador)
        Trias = 1,   // Triângulo △ (disparadas)
        Penta = 2,   // Pentagrama ☆ (em área)
        Quadra = 3,  // Quadrado □ (cerco / barreiras)
        Saltus = 4,  // Mobilidade / Deslocamento / Teleporte
        Custos = 5,  // Sentinela / Invocação Autônoma
        Gladius = 6  // Lâmina / Corte Elemental
    }

    /// <summary>Modo de combinação entre múltiplos círculos (Fusão vs Encadeamento no Impacto estilo Noita).</summary>
    public enum CircleCombineMode : byte
    {
        Fusion = 0,       // Funde elementos / encadeia sequencialmente
        OnHitTrigger = 1  // Círculo 1 dispara o Círculo 2 no exato ponto de impacto (Trigger)
    }

    /// <summary>10 Trajetórias Táticas oficiais focadas no ponto mirado.</summary>
    public enum SpellTrajectory : byte
    {
        Vor = 0,       // Direto (linha reta com velocidade máxima até a mira)
        Arcus = 1,     // Curva / Flanco (abre lateralmente e faz curva fechada até a mira)
        Sequor = 2,    // Perseguidor (~75% velocidade, homing suave no inimigo mais próximo da mira)
        Spargo = 3,    // Leque / Rajada (divide em 3 projéteis/instâncias em leque -14°, 0°, +14°)
        Reverbero = 4, // Ricochete (reflete no terreno/obstáculos até 3x; explode em alvo)
        Helix = 5,     // Espiral (orbita em saca-rolhas ao redor do eixo até a mira)
        Redeo = 6,     // Bumerangue (vai atravessando e retorna ao conjurador)
        Fulgur = 7,    // Zigue-Zague / Relâmpago (quebras angulares rápidas)
        Subter = 8,    // Subterrâneo (viaja sob o terreno deixando rastro e emerge)
        Gyrus = 9      // Órbita Carregada (3 orbes orbitam 2s antes de disparar juntos)
    }

    /// <summary>Gatilho do Anel Externo.</summary>
    public enum OuterRingTrigger : byte
    {
        Clavis = 0, // Fechado (disparo imediato)
        Porta = 1   // Aberto (armadilha de toque / colisão / F)
    }

    /// <summary>4 Localizações oficiais de conjuração.</summary>
    public enum CastLocation : byte
    {
        Locus = 0,  // Do Cajado / Na Mira
        Surgo = 1,  // Do Chão p/ Cima
        Cado = 2,   // Do Céu p/ Baixo
        Circum = 3  // Pinça Lateral (2 portais à esquerda e direita cruzando no alvo)
    }

    /// <summary>7 Efeitos / Modos de Disparo oficiais.</summary>
    public enum SpellEffectMode : byte
    {
        Flux = 0,    // Contínuo (feixe/canalização/zona)
        Pulsus = 1,  // Em intervalos (rajadas/pulsos/ondas)
        Fragor = 2,  // Explosivo (detonação única brutal + voxels)
        Pluvia = 3,  // Chuva / Saraivada contínua (Penta)
        Ruptura = 4, // Cataclismo de terreno + forte knock-up (Penta)
        Fissura = 5, // Fragmentação em 5 micro-projéteis em cone
        Muta = 6     // Bomba-Relógio / Adesiva (gruda 2.5s e detona +35% dano)
    }
}
