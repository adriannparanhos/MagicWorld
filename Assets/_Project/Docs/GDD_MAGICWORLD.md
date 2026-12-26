# MagicWorld — Game Design Document (GDD)

> **Engine:** Unity 6 (URP) · **Multiplayer:** Photon Fusion 2 (`GameMode.Shared`) · **Voz Offline:** Vosk (`pt-BR`)  
> **Fantasia Central:** Combate PvP 3D em alta velocidade (voo até **Mach 2** e dashes infinitos) onde magos compõem feitiços em tempo real combinando **Elementos**, **Formas**, **Modos**, **Trajetórias**, **Localizações** e **Conexões de até 3 Círculos**, com física real e reações químicas no ambiente.

---

## 1. Visão Geral e Loop Principal

```mermaid
flowchart LR
    A["Abrir Grimório [G] ou Voz [RMB]"] --> B["Círculo 1: Elemento + Forma + Modus"]
    B --> C{"Adicionar Círculo 2 / 3?"}
    C -- "Não (Disparo Rápido)" --> D["Execução Instantânea (Clavis / Porta)"]
    C -- "Sim: Fusion" --> E["Fusão Elemental (21 Duplas / 7 Catalisadores / 35 Trias + 35 Flux + 35 Penta)"]
    C -- "Sim: OnHitTrigger" --> F["Gatilho em Cadeia no Ponto de Impacto"]
    C -- "Sim: Host" --> G["Corpo/Estrutura ou Lente Projetora disparando Payload"]
    E --> D
    F --> D
    G --> D
    D --> H["Física + Química de Terreno + Interação Ambiental"]
    H --> I["Janela de 10s [N]: Nomear Magia no Dicionário de Voz"]
```

---

## 2. Controles, Mobilidade e Câmera (3ª Pessoa)

| Ação | Tecla / Controle | Comportamento |
|---|---|---|
| **Movimentação** | `W / A / S / D` | Andar no solo; em voo, `W` voa exatamente na direção da mira 3D da câmera e `S` voa de costas (*kiting*). |
| **Pulo / Voo 3D** | `Espaço` / `2× Espaço` | Pulo alto (`3.0m`). **Toque duplo em `Espaço`** liga/desliga o voo contínuo (sem precisar segurar). |
| **Velocidade Supersônica** | `E` ou `Left Ctrl` | Alterna marcha de voo: **Normal** → **Mach 1 (`343 m/s`)** → **Mach 2 (`686 m/s`)** com FOV dinâmico e inclinação (*banking*). |
| **Dash Infinito** | `Left Shift` | Sem cooldown (`0s`), adapta velocidade ao Mach atual e gera pós-imagens translúcidas estilo *Mega Man X*. |
| **Câmera 3ª Pessoa** | Mouse + `Scroll` | Câmera *over-the-shoulder* descentralizada (estilo Unreal 4) com zoom suave (`2.0m–8.5m`) e anti-clipping. |
| **Grimório Modular** | `G` + `1–7` / `Backspace` | Abre barra compacta estilo *Magicka* na base da tela sem travar câmera ou movimentação. |
| **Conjuração por Voz** | Segurar `RMB` | Reconhecimento offline **Vosk** com gramática dinâmica e disparo instantâneo por `PartialResult`. |
| **Nomear Última Magia** | `N` (até `10s` pós-cast) | Salva a receita no JSON persistente (`spell_dictionary.json`) para invocar por voz. |
| **Detonar Armadilhas (`Porta`)** | `F` | Ativa remotamente selos/armadilhas plantados no terreno. |
| **Placar / Dicionário** | `Tab` | Exibe placar de combate (ou aba de magias nomeadas com Grimório aberto). |

---

## 3. Anatomia de uma Magia (As Peças do Grimório)

### 3.1 As 6 Formas Base (`InvocationShape`) e a Forma `FLUX` no Grimório

| Tecla (Grimório) | Forma | Conceito | O que faz na prática |
|---|---|---|---|
| `[1]` | **Trias** | △ Projétil | Lança projétil físico com chassi modular (`VFX_Chassis_Trias`), visual/física conceitual por elemento e **35 Cataclismos Triplos** próprios no 3º Círculo. |
| `[2]` | **Flux** *(Trias + Flux)* | ═══> Jorro / Feixe Canalizado | Canalização contínua controlada em tempo real pela mira do jogador, com **movimentação e voo livres a `-20%` de velocidade**, física coerente por elemento (lança-chamas, arco d'água, trilha sísmica, vendaval ou feixe cortante de `Lux`) e **35 Fusões Triplas** com nomes próprios inéditos. |
| `[3]` | **Penta** | ☆ Em Área (Domínio / Meteoro / Chuva / Caçador) | Invoca área de efeito em 4 modos (`SURGO` chão, `CADO` colosso 3D do céu, `PULSUS` chuva tipada, `SEQUOR` caçador), com **5 arquétipos de domínio**, **8 colossos de queda**, **8 tipos de chuva** e **35 nomes próprios em latim** no 3º Círculo. |
| `[4]` | **Quadra** | □ Cerco / Estrutura / Projetor | Cria muralha (`Surgo`), prisão (`Locus`), ponte/rampa (`Pons`), pilar elevador (`Columna`) ou **Lente Projetora Direcional** quando usado em modo `Host`. |
| `[5]` | **Orbis** | ○ Ao Redor (Escudo / Aura) | Envolve o mago em campo físico protetor ou placas orbitais (ex.: `Orbis Terra/Obside` bloqueia projéteis; `Orbis Crysta` reflete; `Orbis Lux` remove cegueira). |
| `[6]` | **Saltus** | » Mobilidade (Dash / Blink) | Deslocamento mágico instantâneo/impulso na direção da mira carregando o efeito do elemento. |
| `[7]` | **Custos** | + Sentinela Autônoma | Invoca torre/orbe autônomo na mira (`Locus`) ou ao lado (`Surgo`) que dispara periodicamente em inimigos próximos. |

### 3.2 Os 4 Modos / Efeitos (`SpellEffectMode`)

| Modo | Comportamento |
|---|---|
| **Flux** | Contínuo / sustentado: jorro/feixe direcionável em `Trias` (jogador livre para andar e voar com **`-20%` de velocidade**), zona persistente em `Penta` ou aura contínua em `Orbis`. |
| **Pulsus** | Rajadas / ondas ritmadas (salva de 4 projéteis em arco de ombro em `Trias`; pulsos repetidos em `Penta`). |
| **Fragor** | Impacto único pesado (cometa/projétil maior com alto dano, onda de choque e maior destruição). |
| **Muta** | Adesivo / atrasado (`2.5s`): gruda no inimigo ou superfície e detona com **`+35%` de dano**. |

### 3.3 As 5 Trajetórias (`SpellTrajectory`)

| Trajetória | Comportamento |
|---|---|
| **Vor** | Linha reta direta na velocidade máxima até a mira. |
| **Sequor** | Perseguidor (*homing* suave no inimigo mais próximo da mira, `75%` da velocidade). |
| **Spargo** | Leque horizontal de **3 disparos simultâneos** (`-14°`, `0°`, `+14°`). |
| **Reverbero** | Ricocheteia no terreno e obstáculos até **3 vezes**; explode ao acertar um inimigo. |
| **Redeo** | Bumerangue: atravessa inimigos na ida, retorna ao conjurador e causa dano na volta também. |

### 3.4 As 6 Localizações (`CastLocation`) e 2 Gatilhos (`OuterRingTrigger`)

| Peça | Função |
|---|---|
| **Locus** | Nasce no cajado (em `Trias`) ou exatamente na mira (em `Penta`/`Quadra` Prisão/`Custos`). |
| **Surgo** | Emerge do chão para cima (`Quadra` = muralha; `Quadra + Host` = lente projetora acoplada à frente do mago). |
| **Cado** | Cai do céu para baixo (ex.: `Penta + Cado` = meteoro/chuva com telégrafo luminoso no chão). |
| **Circum** | Pinça lateral: abre **2 portais** à esquerda e direita do alvo (`6m`) disparando em cruzamento. |
| **Pons** | (`Quadra`) Cria ponte/rampa transitável inclinada na direção da mira. |
| **Columna** | (`Quadra`) Cria pilar elevador sob os pés ou sob o alvo. |
| **Clavis** | Gatilho fechado: disparo imediato. |
| **Porta** | Gatilho aberto: planta selo/armadilha no chão (`45s`) que detona por toque, projétil ou tecla `F`. |

### 3.5 Os 3 Modos de Ligação entre Círculos (`CircleCombineMode`)

| Ligação | O que faz |
|---|---|
| **Fusion** | Funde 2 elementos diferentes nas **21 Fusões Duplas**; se forem iguais (`Terra + Terra`), empilha massa/escala; 3 elementos diferentes ativam **Catalisador + 35 Cataclismos Triplos (`TRIAS`)** ou **35 Fusões Triplas de `FLUX`** (com `2.0s` de conjuração ritual, banner épico e prévia do nome direto nos cards do Grimório). |
| **OnHitTrigger** | O Círculo seguinte nasce exatamente no **ponto de impacto** do Círculo anterior (ex.: `Trias Ignis` → no impacto abre `Penta Gravis`). |
| **Host** | O Círculo anterior vira o **corpo/hospedeiro** que carrega e dispara o próximo círculo (ex.: `Orbis` ou `Quadra Surgo` projetando rajadas contínuas do payload). |

---

## 4. Os 7 Elementos Base — Identidade, Física e Combinações

### 4.1 `[1] Aqua` (Água — Fluido / Controle / Condutor)
- **O que faz sozinho:** Arco gravitacional suave em `Trias` com splash largo (`1.45x`); aplica status **Molhado (`Wet`)** em inimigos e solo; apaga fogo e solidifica lava (`Molten`) em **Obsidiana + nuvem de vapor (`Nebula`)**.
- **Com Formas:** `Flux Aqua` dispara **jorro parabólico com gravidade real** que encharca e solidifica lava; `Penta Aqua` gera tempestade/chuva atmosférica (`Storm`); `Quadra Aqua` cria barreira/projetor de jorro pesado; `Orbis Aqua` limpa queimaduras.
- **Shader & Impacto:** `StylizedViscousSpell` (gota fluida com *wobble*) · Impacto `LiquidSplash` · Partícula `T_Particle_Droplet`.
- **Combinações do `Aqua`:**
  - `Aqua + Ventus` → **Glacies** (Gelo)
  - `Aqua + Ignis` → **Nebula** (Vapor)
  - `Aqua + Terra` → **Lutum** (Lama)
  - `Aqua + Lux` → **Prisma** (Prisma)
  - `Aqua + Umbra` → **Venenum** (Veneno)
  - `Aqua + Gravis` → **Abyssus** (Maremoto)

### 4.2 `[2] Ignis` (Fogo — Volátil / Expansivo / Dano Contínuo)
- **O que faz sozinho:** Cresce `+28%` em voo (`Trias`); aplica **Queimadura (`Burning`)** em inimigos, árvores e solo; quebra congelamento (`Frozen`) na hora e derrete gelo em `Wet`.
- **Com Formas:** `Flux Ignis` projeta um **lança-chamas em cone volumétrico orgânico** (jamais um laser reto) que incendeia superfícies reais; `Penta Ignis` gera pilar de fogo (`Beam`); `Quadra Ignis` cria muralha flamejante; `Trias Ignis` dispara labaredas expansivas com pós-efeito de brasas.
- **Shader & Impacto:** `SG_ModularSpell_Shell` (energia HDR + *heat distortion*) · Impacto `FireballBurst` · Partícula `T_Particle_Flame` · Pós-efeito persistente ativo.
- **Combinações do `Ignis`:**
  - `Ignis + Aqua` → **Nebula** (Vapor)
  - `Ignis + Terra` → **Vulcan** (Magma)
  - `Ignis + Ventus` → **Inferna** (Tempestade Ígnea)
  - `Ignis + Lux` → **Solis** (Plasma Solar)
  - `Ignis + Umbra` → **Cineris** (Chama Negra)
  - `Ignis + Gravis` → **Stella** (Estrela / Meteoro)

### 4.3 `[3] Terra` (Rocha — Sólido / Estrutural / Balístico)
- **O que faz sozinho:** Pedregulho pesado com gravidade real que **quica `1x`** no solo antes de estilhaçar; arranca detritos rochosos do chão; maior durabilidade em barreiras e estruturas.
- **Com Formas:** `Flux Terra` cria **trilha sísmica rasteira** acompanhando o relevo e erguendo espinhos de pedra; `Penta Terra` faz erupção de picos de rocha (`Eruption`); `Quadra Terra` ergue muralhas/pontes/colunas sólidas de longa duração; `Orbis Terra` cria placas orbitais físicas que bloqueiam projéteis.
- **Shader & Impacto:** `StylizedSolidSpell` (cel-shaded fosco sem luz artificial) · Impacto `EarthRupture` (coroa de rochas) · Partícula `T_Particle_RockShard`.
- **Combinações do `Terra`:**
  - `Terra + Aqua` → **Lutum** (Lama)
  - `Terra + Ignis` → **Vulcan** (Magma)
  - `Terra + Ventus` → **Arena** (Tempestade de Areia)
  - `Terra + Lux` → **Crysta** (Cristal)
  - `Terra + Umbra` → **Obside** (Obsidiana)
  - `Terra + Gravis` → **Seismos** (Sismo / Terremoto)

### 4.4 `[4] Ventus` (Vento — Velocidade / Empurrão / Propagação)
- **O que faz sozinho:** Projéteis ultrarrápidos (`1.35x`); empurra alvos (`1.8x` mais forte se o alvo estiver sobre gelo `Frozen`!); **propaga fogo** em áreas `Burning` e dissipa nuvens (`Nebula`/`Venenum`); dobra a grama na GPU.
- **Com Formas:** `Flux Ventus` dispara **cone de vendaval** que desvia projéteis e funciona como propulsor de voo ao mirar para o chão; `Penta Ventus` cria funil/tornado (`Vortex`); `Quadra Ventus + Host` vira **Lança-Chamas / Sopro Cônico**; `Saltus Ventus` dá impulso aéreo longo.
- **Shader & Impacto:** `SG_ModularSpell_Shell` (lâmina girando a `900°/s`) · Impacto `WindCyclone` (4 anéis espirais, sem pilar) · Partícula `T_Particle_WindSwirl`.
- **Combinações do `Ventus`:**
  - `Ventus + Aqua` → **Glacies** (Gelo)
  - `Ventus + Ignis` → **Inferna** (Tempestade Ígnea)
  - `Ventus + Terra` → **Arena** (Tempestade de Areia)
  - `Ventus + Lux` → **Fulgur** (Relâmpago)
  - `Ventus + Umbra` → **Vacuus** (Vácuo)
  - `Ventus + Gravis` → **Vortex** (Tornado)

### 4.5 `[5] Lux` (Luz — Precisão / Reflexão / Purificação)
- **O que faz sozinho:** Dardo quase instantâneo (`1.55x`), trajetória perfeitamente reta; **reflete automaticamente** em superfícies `Frozen` e `Crysta` (`Vector3.Reflect`); conjurar `Lux` **remove Cegueira** do próprio mago.
- **Com Formas:** `Flux Lux` dispara **feixe cortante contínuo** com aquecimento progressivo (até `2.2x`) que reflete em gelo/cristal (e no 3º Círculo fatia terreno e magias inimigas); `Penta Lux` gera feixe vertical celestial (`Beam`); `Orbis Lux` purifica debuffs de sombra.
- **Shader & Impacto:** `SG_ModularSpell_Shell` (lança solar dourada HDR) · Impacto `SkyPillar` · Partícula `T_Particle_SparkStar`.
- **Combinações do `Lux`:**
  - `Lux + Aqua` → **Prisma** (Prisma)
  - `Lux + Ignis` → **Solis** (Plasma Solar)
  - `Lux + Terra` → **Crysta** (Cristal)
  - `Lux + Ventus` → **Fulgur** (Relâmpago)
  - `Lux + Umbra` → **Eclipsa** (Eclipse)
  - `Lux + Gravis` → **Quasar** (Pulsar)

### 4.6 `[6] Umbra` (Trevas — Maldição / Cegueira / Dreno)
- **O que faz sozinho:** Aplica **Cegueira (`3.0s`)** (vinheta escura fechada no alvo) e drena Mana; dessatura a grama ao redor.
- **Com Formas:** `Flux Umbra` cria **vínculo sombrio curvo** grudado no alvo drenando HP/MP continuamente; `Penta Umbra` cria zona de singularidade sombria (`Singularity`); `Orbis Umbra` drena inimigos próximos.
- **Shader & Impacto:** `Void` (`MAT_Trias_VoidCore` preto puro + aura roxa HDR) · Impacto `GravityImplosion` · Partícula `T_Particle_SmokePuff`.
- **Combinações do `Umbra`:**
  - `Umbra + Aqua` → **Venenum** (Veneno)
  - `Umbra + Ignis` → **Cineris** (Chama Negra)
  - `Umbra + Terra` → **Obside** (Obsidiana)
  - `Umbra + Ventus` → **Vacuus** (Vácuo)
  - `Umbra + Lux` → **Eclipsa** (Eclipse)
  - `Umbra + Gravis` → **Nihil** (Buraco Negro)

### 4.7 `[7] Gravis` (Gravidade — Sucção / Lente / Detritos Orbitais)
- **O que faz sozinho:** Puxa jogadores, objetos e **curva projéteis inimigos** em direção ao núcleo; inverte `Fragor` para **implosão**; possui **lente gravitacional (`_CameraOpaqueTexture`)** em voo e no impacto, **arranca detritos do terreno em órbita** e curva a grama para o centro.
- **Com Formas:** `Flux Gravis` ativa **raio trator com telecinese** (arranca e levita um bloco do terreno e o arremessa ao soltar); `Penta Gravis` cria singularidade com disco de acreção (`Singularity`); `Orbis Gravis` deflete projéteis em órbita ao redor do mago.
- **Shader & Impacto:** `Void` (núcleo negro + anel de acreção + lente gravitacional) · Impacto `GravityImplosion` · Partícula `T_Particle_VoidWisp`.
- **Combinações do `Gravis`:**
  - `Gravis + Aqua` → **Abyssus** (Maremoto)
  - `Gravis + Ignis` → **Stella** (Estrela / Meteoro)
  - `Gravis + Terra` → **Seismos** (Sismo / Terremoto)
  - `Gravis + Ventus` → **Vortex** (Tornado)
  - `Gravis + Lux` → **Quasar** (Pulsar)
  - `Gravis + Umbra` → **Nihil** (Buraco Negro)

---

## 5. Matriz Completa das 21 Fusões Duplas

```mermaid
graph TD
    subgraph Base["7 Elementos Base"]
        AQ[Aqua] --- IG[Ignis]
        IG --- TE[Terra]
        TE --- VE[Ventus]
        VE --- LU[Lux]
        LU --- UM[Umbra]
        UM --- GR[Gravis]
        GR --- AQ
    end
```

| # | Fusão | Receita | Shader / Impacto | Arquétipo `Penta` | Assinatura Tática Exclusiva |
|---|---|---|---|---|---|
| 1 | **Glacies** (Gelo) | `Aqua + Ventus` | `Crystal` / `IceShatter` | `Storm` | 3 acúmulos congelam (`2.5s`); **1 hit congela alvos Molhados**; congela água em ponte. |
| 2 | **Nebula** (Vapor) | `Aqua + Ignis` | `Energy` / `WindCyclone` | `Storm` | Lento, **expande `+65%` em voo**; cria cortina espessa que obscurece visão. |
| 3 | **Lutum** (Lama) | `Aqua + Terra` | `Viscous` / `LiquidSplash` | `Storm` | Splat pesado sem quique (`1.55x`), cria lama (`-45%` vel) e **derruba quem está voando**. |
| 4 | **Prisma** | `Aqua + Lux` | `Crystal` / `SkyPillar` | `Beam` | Divide no cast e **refrata 3 raios luminosos em estrela** no impacto. |
| 5 | **Venenum** (Veneno) | `Aqua + Umbra` | `Viscous` / `LiquidSplash` | `Storm` | Splat ácido sem quique, drena mana, corrói e **quebra escudos (`2x`)**. |
| 6 | **Abyssus** (Maremoto) | `Aqua + Gravis` | `Viscous` / `LiquidSplash` | `Vortex` | Pressão abissal: puxa e **derruba violentamente magos voando**. |
| 7 | **Vulcan** (Magma) | `Ignis + Terra` | `Solid` / `FireballBurst` | `Eruption` | Rocha com rachaduras HDR, splat sem quique (`1.55x`), deixa **lava (`Molten`) que vira Obsidiana**. |
| 8 | **Inferna** (Temp. Ígnea) | `Ignis + Ventus` | `Energy` / `FireballBurst` | `Vortex` | Expande `+35%` em voo, empurra e detona combustão explosiva em alvos `Burning`. |
| 9 | **Solis** (Plasma) | `Ignis + Lux` | `Energy` / `SkyPillar` | `Beam` | Ultrarrápido (`1.60x`), perfurante + **detonação secundária superaquecida após `0.40s`**. |
| 10 | **Cineris** (Chama Negra) | `Ignis + Umbra` | `Void` / `FireballBurst` | `Storm` | Expande `+22%` e aplica **queima de HP + dreno extra de `18 MP`**. |
| 11 | **Stella** (Meteoro) | `Ignis + Gravis` | `Void` / `FireballBurst` | `Eruption` | **Pré-puxão gravitacional em voo** + cratera flamejante de alto raio. |
| 12 | **Arena** (Areia) | `Terra + Ventus` | `Solid` / `WindCyclone` | `Vortex` | Rajada abrasiva que **interrompe canalizações** e cega brevemente (`1.25s`). |
| 13 | **Crysta** (Cristal) | `Terra + Lux` | `Crystal` / `IceShatter` | `Eruption` | Estruturas de `Crysta` **refletem feixes de `Lux` e projéteis inimigos**. |
| 14 | **Obside** (Obsidiana) | `Terra + Umbra` | `Solid` / `EarthRupture` | `Eruption` | **Dano `2x` em escudos**, finca **3 estilhaços no chão (`6s`)**; placas absorvem **`+12 MP`** ao bloquear. |
| 15 | **Seismos** (Sismo) | `Terra + Gravis` | `Solid` / `EarthRupture` | `Eruption` | Quica `1x`, **atordoa (`0.75s`)**, **derruba voadores** e estilhaça barreiras próximas. |
| 16 | **Fulgur** (Relâmpago) | `Ventus + Lux` | `Energy` / `SkyPillar` | `Beam` | Extremo (`1.85x`) com **zigue-zague elétrico**; **cadeia elétrica + Eletrochoque (`1.4s` stun) em `Wet`**. |
| 17 | **Vacuus** (Vácuo) | `Ventus + Umbra` | `Void` / `GravityImplosion` | `Singularity` | Puxão seco + dreno de mana + **Silêncio de conjuração (`1.5s`)**. |
| 18 | **Vortex** (Tornado) | `Ventus + Gravis` | `Energy` / `WindCyclone` | `Vortex` | Gira a `1100°/s`, captura inimigos/detritos em espiral e arremessa. |
| 19 | **Eclipsa** (Eclipse) | `Lux + Umbra` | `Void` / `GravityImplosion` | `Singularity` | **Dispel mágico:** anula armadilhas (`SpellTrap`) e magias no trajeto. |
| 20 | **Quasar** (Pulsar) | `Lux + Gravis` | `Void` / `SkyPillar` | `Beam` | Emite **pulsos rítmicos de dano/empurrão a cada `0.45s` em voo** + flash de cegueira. |
| 21 | **Nihil** (Buraco Negro) | `Umbra + Gravis` | `Void` / `GravityImplosion` | `Singularity` | **Engole projéteis** no horizonte de eventos (aumentando o dano final) + forte implosão + lente gravitacional. |

---

## 6. Magias de 3º Círculo: Catalisadores & 105 Combinações Triplas (`35 TRIAS` + `35 FLUX` + `35 PENTA`)

Toda magia com **3 Círculos** exige **`2.0s` de conjuração ritual** (círculo de 3 camadas ao redor do mago, `+35%` de dano e escala ampliada).

### 6.1 Os 7 Catalisadores Universais (Qualquer Trio Distinto)
Os 2 primeiros elementos definem a **Fusão**; o 3º elemento adiciona sua lei física:

| 3º Elemento | Catalisador | Efeito Adicional |
|---|---|---|
| `+ Ignis` | **Volatile** | `+18%` dano + explosão secundária em cadeia (`0.32s`). |
| `+ Aqua` | **Spread** | **`+50%` de raio** de explosão e superfície elemental. |
| `+ Terra` | **Colossal** | **`+45%` de escala** + ergue monolito rochoso no impacto. |
| `+ Ventus` | **Cyclonic** | **`+35%` velocidade** + rajada ascendente que levanta inimigos. |
| `+ Lux` | **Refractory** | Perfura + dispara **3 feixes luminosos em estrela** no impacto. |
| `+ Umbra` | **Cursed** | Adiciona dreno de mana + **Silêncio (`1.5s`)**. |
| `+ Gravis` | **Collapse** | Pré-puxão em voo + **implosão gravitacional** no impacto. |

### 6.2 Todos os 35 Cataclismos Triplos (100% dos Trios Distintos, Ordem-Independentes)
Durante os `2s` de cast, **qualquer combinação de 3 elementos distintos** exibe **Banner épico na HUD**, toca **sub-grave arcano** e cria **telegrafia ambiental** ao redor do conjurador:

| Cataclismo | Receita | Efeito Colossal no Impacto |
|---|---|---|
| **Cataclysmus** | `Ignis + Terra + Gravis` | Impacto de magma + **chuva de 4 meteoros secundários**. |
| **Aurora** | `Aqua + Ventus + Lux` | Congelamento amplo + **estrela de 6 raios glaciais**. |
| **Supernova** | `Ignis + Ventus + Lux` | **Sol gigante (`7.2m`)** → **3 ondas (`10–16m`)** + **8 raios (`24m`)** + cegueira `2.5s`. |
| **Singularis** | `Umbra + Gravis + Lux` | **Buraco Negro (`3.8m`) + discos (`11m`) + lente** sugando `15m` por `2.8s` → **Colapso (`14m`)**. |
| **Miasma** | `Aqua + Terra + Umbra` | **Pântano Ácido (`11m`) por `5.5s`** com **6 gêiseres**, corrosão e *grounding*. |
| **Monolith** | `Terra + Ventus + Gravis` | **8 Monolitos (`4.4m`)** em tornado → **explosão sísmica (`13m`) + Stun `1.2s`**. |
| **Caldera** | `Aqua + Ignis + Terra` | **3 Gêiseres Vulcânicos** de vapor escaldante + magma em `10.5m`. |
| **Tempestas** | `Aqua + Ignis + Ventus` | **Tufão Escaldante (`12m`)** que empurra e obscurece visão. |
| **Mirage** | `Aqua + Ignis + Lux` | **Refração Solar:** 6 pilares + 12 raios luminosos + cegueira. |
| **Sulfur** | `Aqua + Ignis + Umbra` | **Névoa de Enxofre:** 4 gêiseres tóxicos queimando HP + Mana. |
| **Hydroflare** | `Aqua + Ignis + Gravis` | **Colapso Hidrotermal:** lente + sucção `14.5m` → detonação de vapor. |
| **Avalanche** | `Aqua + Terra + Ventus` | **Avalanche Glacial:** 4 ondas geladas que derrubam voadores e dão *stun* (`1s`). |
| **Opalis** | `Aqua + Terra + Lux` | **Recife de Cristal:** 6 pilares refletores + 12 raios prismáticos. |
| **Tectonis** | `Aqua + Terra + Gravis` | **Fossa Abissal:** 4 ondas sísmicas com lama, *grounding* e *stun* (`1s`). |
| **Noxgelu** | `Aqua + Ventus + Umbra` | **Nevasca Sombria:** tornado congelante que silencia (`1.5s`) e cega. |
| **Maelstrom** | `Aqua + Ventus + Gravis` | **Redemoinho Oceânico:** vórtice `12m` que suga e derruba voadores. |
| **Styx** | `Aqua + Lux + Umbra` | **Maré do Eclipse:** 4 ondas espectrais com *Dispel* e dreno de mana. |
| **Tidalux** | `Aqua + Lux + Gravis` | **Maré Pulsar:** 4 pulsos oceânicos de empurrão + flash. |
| **Leviathan** | `Aqua + Umbra + Gravis` | **Abismo Devorador:** colapso abissal com lente + *grounding* + dreno de mana. |
| **Pyroclast** | `Ignis + Terra + Ventus` | **Nuvem Piroclástica:** tempestade vulcânica cegante de cinzas e magma. |
| **Vitrifica** | `Ignis + Terra + Lux` | **Forja Solar:** 3 detonações solares atrasadas em sequência. |
| **Tartarus** | `Ignis + Terra + Umbra` | **Fenda de Obsidiana:** 5 estacas gigantes + 2 explosões quebrando escudos. |
| **Cineravortex** | `Ignis + Ventus + Umbra` | **Tornado Chama Negra:** vórtice que queima HP+Mana e silencia. |
| **Ignisfera** | `Ignis + Ventus + Gravis` | **Vórtice Estelar:** tornado flamejante sugando e explodindo em `13m`. |
| **Coronam** | `Ignis + Lux + Umbra` | **Corona do Eclipse:** *Dispel* em `12m` + 2 ondas solares que queimam mana. |
| **Hypernova** | `Ignis + Lux + Gravis` | **Estrela Colapsante:** sucção com lente → explosão solar `14.5m` + cegueira. |
| **Oblivion** | `Ignis + Umbra + Gravis` | **Buraco Negro Ígneo:** singularidade flamejante sugando `14.5m` + queima de mana. |
| **Sirocco** | `Terra + Ventus + Lux` | **Tempestade Elétrica Areia:** tornado cegante disparando raios em cadeia. |
| **Desolatio** | `Terra + Ventus + Umbra` | **Tempestade Obsidiana:** vórtice que quebra escudos, silencia e cega. |
| **Obsilux** | `Terra + Lux + Umbra` | **Selo Prismático Sombrio:** gaiola de 6 pilares + *Dispel* + 12 raios. |
| **Astralith** | `Terra + Lux + Gravis` | **Meteoro de Cristal:** 6 pilares + 12 raios quebrando escudos. |
| **Erebus** | `Terra + Umbra + Gravis` | **Colapso de Obsidiana:** implosão `12m` + 6 estacas gigantes quebrando barreiras. |
| **Noxfulgur** | `Ventus + Lux + Umbra` | **Relâmpago do Eclipse:** *Dispel* + silêncio + 12 raios elétricos sombrios. |
| **Aetherstorm** | `Ventus + Lux + Gravis` | **Tornado de Relâmpagos:** vórtice `12m` sugando e disparando raios contínuos. |
| **Voidstorm** | `Ventus + Umbra + Gravis` | **Furacão do Vazio:** ciclone sombrio sugando `12.5m` + silêncio + dreno de mana. |

### 6.3 Sistema Unificado de `FLUX` — 12 Arquétipos Criativos (7 Solo + 21 Duplas + 35 Triplas em Latim)
Todas as **63 magias de `FLUX`** mantêm **movimentação e voo livres com `-20%` de velocidade** enquanto o jogador guia a magia com a mira, distribuídas em **12 Arquétipos Visuais Únicos** (o lança-chamas fica exclusivo de `Ignis` solo; cada fusão assume uma silhueta completamente própria):
- **A · `ElementalSerpent`** (Dragão/Serpente vivo com cabeça 3D) · **B · `CrescentSlashWave`** (Cortes Meia-Lua *Getsuga Tensho*) · **C · `CircleBarrageGatling`** (3–5 Mini-Círculos metralhadora) · **D · `GroundGeyserTrail`** (Fileira de Gêiseres/Pilares no solo) · **E · `GuidedCelestialOrb`** (Mini-Sol / Buraco Negro guiado na mira) · **F · `GuidedStormCloud`** (Nuvem de Tempestade acima da mira) · **G · `SpiralDrillTunnel`** (Broca/Furadeira Espiral) · **H · `GroundTidalWave`** (Ondas/Tsunamis 3D no solo) · **I · `LivingTendrilsWeb`** (3–5 Tentáculos / Teia de Relâmpagos) · **J · `PrismaticCuttingBeam`** (Feixe Cortante / Prisma / Railgun) · **K · `EtherealAuroraCurtain`** (Fitas de Aurora) · **L · `ClassicFlamethrower`** (Exclusivo `Ignis` solo).
- **Regra de `Lux` (`5` — 15 triplos):** cortam/destroem projéteis, escudos (`Orbis`), barreiras (`Quadra`), torres (`Custos`) e armadilhas no trajeto e esculpem sulcos incandescentes no terreno.
- **Regra de `Gravis` (`7` — 15 triplos):** aplicam **lente gravitacional em tempo real** (`_CameraOpaqueTexture`) e arrancam detritos do terreno.
- **Clímax Condicional (★):** apenas as 9 combinações temáticas disparam detonação/colapso épico ao encerrar.

| Nome em Latim (`FLUX`) | Receita | Arquétipo Visual | Espetáculo & Interação Ambiental |
|---|---|---|---|
| **Solivapor** | `Aqua + Ignis + Lux` | `EtherealAuroraCurtain` + Feixe | Cortina luminosa de vapor dourado + feixe cortante abrindo sulco fumegante. |
| **Vitrilux** | `Aqua + Terra + Lux` | `PrismaticCuttingBeam` (Tridente) | 3 feixes prismáticos (ciano, ouro, violeta) brotando arcos de cristal no solo. |
| **Borealis** | `Aqua + Ventus + Lux` | `EtherealAuroraCurtain` + Feixe | 3 fitas gigantes de Aurora Polar ondulando acima do feixe congelando o solo. |
| **Crepusculum** | `Aqua + Lux + Umbra` | `ElementalSerpent` (Gêmeas) | **2 serpentes entrelaçadas** (luz líquida branca + abismo roxo) anulando magias. |
| **Aequorlux** | `Aqua + Lux + Gravis` | `SpiralDrillTunnel` + Feixe | Broca oceânica relativística com anéis aceleradores e lente gravitacional. |
| **Fornax** ★ | `Ignis + Terra + Lux` | `GroundGeyserTrail` + Feixe | Sulco solar de lava com gêiseres em fila; **Clímax:** erupção em cadeia no sulco. |
| **Solaris** ★ | `Ignis + Ventus + Lux` | `ElementalSerpent` + Feixe | **Dragão de Fogo Dourado** envolvendo feixe solar; **Clímax:** dupla onda supernova. |
| **Umbrisol** | `Ignis + Lux + Umbra` | `CrescentSlashWave` + Halo | **Anel de eclipse** girando à frente disparando cortes de meia-lua de chama negra. |
| **Sideralis** ★ | `Ignis + Lux + Gravis` | `GuidedCelestialOrb` | **Mini-Sol guiado** ligado por feixe puxando destroços; **Clímax:** colapso estelar. |
| **Fulminaris** | `Terra + Ventus + Lux` | `LivingTendrilsWeb` + Feixe | Feixe cortante + 4 relâmpagos dourados chicoteando o chão e erguendo faíscas. |
| **Noxlamina** | `Terra + Lux + Umbra` | `CrescentSlashWave` | **Rajada colossal de meias-luas negras** partindo escudos e erguendo obsidiana. |
| **Caelestis** | `Terra + Lux + Gravis` | `CircleBarrageGatling` (5×) | **5 círculos orbitais** disparando metralhadora contínua de meteoritos iluminados. |
| **Tonitruum** | `Ventus + Lux + Umbra` | `LivingTendrilsWeb` | **4 raios gigantes (brancos e negros)** rasgando o ar e estilhaçando magias. |
| **Aetherius** | `Ventus + Lux + Gravis` | `PrismaticCuttingBeam` (Railgun) | **6 anéis aceleradores** flutuando em túnel disparando feixe supersônico + raios. |
| **Eventus** ★ | `Lux + Umbra + Gravis` | `GuidedCelestialOrb` + Cilindro | **Buraco Negro guiado** ligado por cilindro preto/branco + lente; **Clímax:** implosão → clarão. |
| **Fervor** ★ | `Aqua + Ignis + Gravis` | `GuidedCelestialOrb` | **Esfera Hidrotermal** em ebulição guiada na mira + lente; **Clímax:** implosão de vapor. |
| **Diluvium** | `Aqua + Terra + Gravis` | `GroundTidalWave` | **Tsunami 3D de lama e rochas** rolando colado ao terreno com lente gravitacional. |
| **Brumalis** | `Aqua + Ventus + Gravis` | `SpiralDrillTunnel` | **Broca glacial giratória** perfurando o ar com anéis azuis e estacas de gelo. |
| **Abyssalis** | `Aqua + Umbra + Gravis` | `LivingTendrilsWeb` (5×) | **5 tentáculos gigantes de água negra** chicoteando e drenando a área mirado. |
| **Eruptio** ★ | `Ignis + Terra + Gravis` | `CircleBarrageGatling` (4×) | **4 círculos vulcânicos** metralhando meteoros em chamas; **Clímax:** detonação vulcânica. |
| **Turboignis** ★ | `Ignis + Ventus + Gravis` | `SpiralDrillTunnel` | **Broca espiral de chamas** avançando como turbina; **Clímax:** explosão de brasas. |
| **Infernus** ★ | `Ignis + Umbra + Gravis` | `GuidedCelestialOrb` | **Sol Negro em Chamas Magenta** guiado na mira + lente; **Clímax:** colapso de cinzas. |
| **Ruina** | `Terra + Ventus + Gravis` | `CircleBarrageGatling` (4×) | **Catapulta de Monólitos** lançando rajada contínua de rochas giratórias + pilares. |
| **Barathrum** | `Terra + Umbra + Gravis` | `GroundGeyserTrail` | **Pilares gigantes de obsidiana** explodindo em fila no solo seguindo a mira. |
| **Inanitas** | `Ventus + Umbra + Gravis` | `SpiralDrillTunnel` | **Túnel de Vácuo** com anéis negros implosivos e lente gravitacional extrema. |
| **Aestuarium** | `Aqua + Ignis + Terra` | `GroundGeyserTrail` | **Fileira de gêiseres vulcânicos** de vapor e magma explodindo verticalmente no solo. |
| **Procella** | `Aqua + Ignis + Ventus` | `GuidedStormCloud` | **Nuvem de Tufão guiada** acima da mira chovendo relâmpagos e vapor de cima pra baixo. |
| **Fumigatio** | `Aqua + Ignis + Umbra` | `GuidedStormCloud` | **Nuvem de Enxofre** acima da mira detonando chamas verde-roxas e ácido. |
| **Grandinis** | `Aqua + Terra + Ventus` | `CircleBarrageGatling` (5×) | **5 círculos glaciais** disparando metralhadora colossal de estacas de gelo e rochas. |
| **Paludis** | `Aqua + Terra + Umbra` | `GroundTidalWave` | **Maré 3D de pântano ácido** borbulhante deslizando pelo chão. |
| **Algor** | `Aqua + Ventus + Umbra` | `EtherealAuroraCurtain` | **3 fitas espectrais de geada negra** congelando o terreno em cristais sombrios. |
| **Cinerator** ★ | `Ignis + Terra + Ventus` | `GroundTidalWave` | **Onda piroclástica rolante** de cinzas ardentes; **Clímax:** onda de choque. |
| **Avernus** | `Ignis + Terra + Umbra` | `GroundGeyserTrail` | **Erupção de obsidiana ardente** com estacas e colunas de fogo negro em fila. |
| **Maleflamma** | `Ignis + Ventus + Umbra` | `ElementalSerpent` | **Dragão colossal de chama negra** serpenteando pelo ar em direção à mira. |
| **Caligo** | `Terra + Ventus + Umbra` | `CrescentSlashWave` | **Tempestade de lâminas negras em meia-lua** fatiando tudo à frente + obsidiana. |

### 6.4 Sistema de `PENTA` — 35 Domínios & Cataclismos Triplos em Latim (`SURGO` / `CADO` / `PULSUS` / `SEQUOR`)
Todas as combinações de `PENTA` adaptam completamente sua silhueta nos 4 modos do Grimório:
- **`[1] SURGO` (Domínio no Chão):** ancorado exatamente no ponto escolhido (`Beam`, `Vortex`, `Storm`, `Singularity`, `Eruption`) + coroa de pilares, raios internos, *Dispel* e pintura de terreno.
- **`[2] CADO` (Colosso do Céu):** 8 silhuetas 3D estilizadas (`MagmaMeteor`, `GiantIceberg`, `CelestialSpear`, `BlackHoleMoon`, `ViscousBomb`, `TitanicLightning`, `FloatingMountain`, `CrystalCathedral`) com queda dramática de `3.2s` e detonação cataclísmica no 3º Círculo.
- **`[3] PULSUS` (Chuva Apocalíptica):** abre portal celeste rápido (`0.52s–0.80s`) e descarrega chuva densa com 8 estilos (`Meteors`, `IceLances`, `LightningBolts`, `MicroSingularities`, `LightSpears`, `AcidSludge`, `ObsidianBlades`, `FlameEmbers`).
- **`[4] SEQUOR` (Caçador):** desliza continuamente perseguindo o inimigo mais próximo da mira.

| Nome em Latim (`PENTA`) | Receita | `SURGO` / `SEQUOR` | `CADO` (Colosso) | `PULSUS` (Chuva) |
|---|---|---|---|---|
| **Iridis** | `1+2+5` | `Storm` Arco-Íris | `ViscousBomb` Solar | `LightSpears` |
| **Crystallum** | `1+3+5` | `Eruption` + 8 Cristais | `CrystalCathedral` | `ObsidianBlades` |
| **Hyperborea** | `1+4+5` | `Storm` Aurora Glacial | `GiantIceberg` | `IceLances` |
| **Lethaeus** | `1+5+6` | `Singularity` + *Dispel* | `BlackHoleMoon` | `LightSpears` |
| **Pelagus** | `1+5+7` | `Vortex` Pulsar + Lente | `ViscousBomb` | `LightSpears` |
| **Solarium** | `2+3+5` | `Eruption` Forja Solar | `MagmaMeteor` | `Meteors` |
| **Solstitium** | `2+4+5` | `Beam` Julgamento Solar | `CelestialSpear` | `LightSpears` |
| **Diesirae** | `2+5+6` | `Singularity` + *Dispel* | `BlackHoleMoon` | `FlameEmbers` |
| **Collapsus** | `2+5+7` | `Singularity` + Lente | `BlackHoleMoon` | `Meteors` |
| **Aurelia** | `3+4+5` | `Vortex` + Raios | `CelestialSpear` | `LightningBolts` |
| **Sepulcrum** | `3+5+6` | `Eruption` + *Dispel* + Pilares | `CelestialSpear` | `ObsidianBlades` |
| **Firmamentum** | `3+5+7` | `Eruption` + Lente + Cristais | `CrystalCathedral` | `Meteors` |
| **Tenebrae** | `4+5+6` | `Storm` + *Dispel* + Raios | `TitanicLightning` | `LightningBolts` |
| **Olympus** | `4+5+7` | `Vortex` + Lente + Raios | `TitanicLightning` | `LightningBolts` |
| **Ultima** | `5+6+7` | `Singularity` + *Dispel* + Lente | `BlackHoleMoon` | `MicroSingularities` |
| **Vorago** | `1+2+7` | `Singularity` Hidrotermal | `ViscousBomb` | `AcidSludge` |
| **Submersio** | `1+3+7` | `Eruption` Fossa de Lama | `ViscousBomb` | `AcidSludge` |
| **Charybdis** | `1+4+7` | `Vortex` Glacial + Lente | `GiantIceberg` | `IceLances` |
| **Profundum** | `1+6+7` | `Singularity` Abissal | `BlackHoleMoon` | `AcidSludge` |
| **Exitium** | `2+3+7` | `Eruption` Super-Vulcão | `MagmaMeteor` | `Meteors` |
| **Cometa** | `2+4+7` | `Vortex` Cometa + Lente | `MagmaMeteor` | `FlameEmbers` |
| **Perditio** | `2+6+7` | `Singularity` Ígnea | `BlackHoleMoon` | `MicroSingularities` |
| **Colossus** | `3+4+7` | `Vortex` + 8 Monólitos | `FloatingMountain` | `Meteors` |
| **Orcus** | `3+6+7` | `Eruption` Obsidiana + Lente | `CrystalCathedral` | `ObsidianBlades` |
| **Vacuitas** | `4+6+7` | `Singularity` Vácuo + Lente | `BlackHoleMoon` | `MicroSingularities` |
| **Crateris** | `1+2+3` | `Eruption` Gêiseres Magma | `MagmaMeteor` | `Meteors` |
| **Nimbus** | `1+2+4` | `Storm` Tufão + Raios | `ViscousBomb` | `LightningBolts` |
| **Pestilentia** | `1+2+6` | `Storm` Enxofre Ácido | `ViscousBomb` | `AcidSludge` |
| **Glaciarium** | `1+3+4` | `Eruption` Montanha Gelo | `GiantIceberg` | `IceLances` |
| **Putredo** | `1+3+6` | `Storm` Pântano Ácido | `ViscousBomb` | `AcidSludge` |
| **Bruma** | `1+4+6` | `Storm` Nevasca Sombria | `GiantIceberg` | `IceLances` |
| **Incendium** | `2+3+4` | `Vortex` Piroclástico | `MagmaMeteor` | `FlameEmbers` |
| **Gehenna** | `2+3+6` | `Eruption` Obsidiana/Lava | `MagmaMeteor` | `ObsidianBlades` |
| **Purgatorium** | `2+4+6` | `Vortex` Chamas Negras | `MagmaMeteor` | `FlameEmbers` |
| **Vastitas** | `3+4+6` | `Vortex` Areia Negra | `FloatingMountain` | `ObsidianBlades` |

---

## 7. Química Ambiental e Reações em Cadeia

```mermaid
flowchart TD
    WET["Solo / Alvo MOLHADO (Aqua)"] -->|" + Glacies "| FRZ["CONGELADO Instantâneo (2.5s)"]
    WET -->|" + Fulgur "| ELX["ELETROCHOQUE (+40% dano + Stun 1.4s + Cadeia BFS)"]
    FRZ -->|" + Ignis "| MELT["Derrete -> Molhado / Quebra Gelo"]
    FRZ -->|" + Ventus "| KB["Knockback Amplificado 1.8x"]
    FRZ -->|" + Lux "| REFL["Reflexão de Feixe (Vector3.Reflect)"]
    BURN["EM CHAMAS (Ignis)"] -->|" + Ventus "| COMB["COMBUSTÃO EXPLOSIVA + Propaga Incêndio"]
    MOLT["MAGMA / LAVA (Vulcan)"] -->|" + Aqua "| OBS["Solidifica em OBSIDIANA + Nuvem de VAPOR"]
    FLY["Mago Voando (Mach 1/2)"] -->|" + Lutum / Abyssus / Seismos "| GND["VOO INTERROMPIDO (Grounding)"]
```

---

## 8. Arquitetura Técnica e Personalização de VFX

- **Caminho dos 28 Perfis Editáveis:** `Assets/_Project/ScriptableObjects/VFX/Elements/EVP_*.asset` (registrados em `ElementVisualDatabase.asset`).
- **Texturas de Partícula 100% Trocáveis:** `Assets/_Project/Textures/VFX/Particles/` (basta substituir o arquivo ou arrastar qualquer imagem no campo `Particle Texture` de cada `EVP_*`; para `.jpeg` de fundo preto, usar `Alpha Source: From Gray Scale`).
- **Núcleo de `TRIAS`, `FLUX` e `PENTA` de 3º Círculo:** `ElementalFusionResolver.cs` (35 `TRIAS`), `FluxTripleRegistry.cs` + `TripleFluxBeamBehaviour.cs` (63 `FLUX` em 12 arquétipos criativos), `PentaTripleRegistry.cs` + `PentaVisualExtensions.cs` + `PentaAreaEffect.cs` (63 `PENTA` nos 4 modos `SURGO`/`CADO`/`PULSUS`/`SEQUOR` com 35 nomes em latim).
- **Zero Clonagem de Material:** todos os renderers de `VFX_Chassis_Trias`, `VFX_MagicCircle`, `LuminousAoECircleBuilder`, `AnimeImpactFX`, `TripleFluxBeamBehaviour` e `EnvironmentalReactionHub` utilizam `MaterialPropertyBlock` sobre materiais compartilhados.
- **Autoridade de Rede (Photon Fusion `GameMode.Shared`):** toda receita é sincronizada via `NetworkSpellBlueprint` em RPC leve; visuais, partículas e áudio rodam 100% localmente em todos os clientes; dano, status, mana e destruição são validados com autoridade (`HasStateAuthority` / `RPC_TakeDamage`).
