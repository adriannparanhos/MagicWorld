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
    C -- "Sim: Fusion" --> E["Fusão Elemental (21 Duplas / 7 Catalisadores / 6 Cataclismos)"]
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

### 3.1 As 6 Formas (`InvocationShape`)

| Tecla | Forma | Conceito | O que faz na prática |
|---|---|---|---|
| `[1]` | **Orbis** | ○ Ao Redor (Escudo / Aura) | Envolve o mago em campo físico protetor ou placas orbitais (ex.: `Orbis Terra/Obside` bloqueia projéteis; `Orbis Crysta` reflete; `Orbis Lux` remove cegueira). |
| `[2]` | **Trias** | △ Disparo (Projétil / Feixe) | Lança projétil físico com chassi modular + visual conceitual próprio (ou feixe canalizado se combinado com `Flux`). |
| `[3]` | **Penta** | ☆ Em Área (Zona / Chuva / Meteoro) | Invoca área de efeito no ponto mirado com **5 arquétipos visuais** (`Beam`, `Vortex`, `Storm`, `Singularity`, `Eruption`). |
| `[4]` | **Quadra** | □ Cerco / Estrutura / Projetor | Cria muralha (`Surgo`), prisão (`Locus`), ponte/rampa (`Pons`), pilar elevador (`Columna`) ou **Lente Projetora Direcional** quando usado em modo `Host`. |
| `[5]` | **Saltus** | » Mobilidade (Dash / Blink) | Deslocamento mágico instantâneo/impulso na direção da mira carregando o efeito do elemento. |
| `[6]` | **Custos** | + Sentinela Autônoma | Invoca torre/orbe autônomo na mira (`Locus`) ou ao lado (`Surgo`) que dispara periodicamente em inimigos próximos. |

### 3.2 Os 4 Modos / Efeitos (`SpellEffectMode`)

| Modo | Comportamento |
|---|---|
| **Flux** | Contínuo / sustentado (feixe canalizado em `Trias`, zona persistente em `Penta`, aura contínua em `Orbis`). |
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
| **Fusion** | Funde 2 elementos diferentes nas **21 Fusões Duplas**; se forem iguais (`Terra + Terra`), empilha massa/escala; 3 elementos diferentes ativam **Catalisador** ou **Cataclismo Triplo** (com `2.0s` de conjuração ritual). |
| **OnHitTrigger** | O Círculo seguinte nasce exatamente no **ponto de impacto** do Círculo anterior (ex.: `Trias Ignis` → no impacto abre `Penta Gravis`). |
| **Host** | O Círculo anterior vira o **corpo/hospedeiro** que carrega e dispara o próximo círculo (ex.: `Orbis` ou `Quadra Surgo` projetando rajadas contínuas do payload). |

---

## 4. Os 7 Elementos Base — Identidade, Física e Combinações

### 4.1 `[1] Aqua` (Água — Fluido / Controle / Condutor)
- **O que faz sozinho:** Arco gravitacional suave em `Trias` com splash largo (`1.45x`); aplica status **Molhado (`Wet`)** em inimigos e solo; apaga fogo e solidifica lava (`Molten`) em **Obsidiana + nuvem de vapor (`Nebula`)**.
- **Com Formas:** `Penta Aqua` gera tempestade/chuva atmosférica (`Storm`); `Quadra Aqua` cria barreira/projetor de jorro pesado; `Orbis Aqua` limpa queimaduras.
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
- **Com Formas:** `Penta Ignis` gera pilar de fogo (`Beam`); `Quadra Ignis` cria muralha flamejante; `Trias Ignis` dispara labaredas expansivas com pós-efeito de brasas.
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
- **Com Formas:** `Penta Terra` faz erupção de picos de rocha (`Eruption`); `Quadra Terra` ergue muralhas/pontes/colunas sólidas de longa duração; `Orbis Terra` cria placas orbitais físicas que bloqueiam projéteis.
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
- **Com Formas:** `Penta Ventus` cria funil/tornado (`Vortex`); `Quadra Ventus + Host` vira **Lança-Chamas / Sopro Cônico**; `Saltus Ventus` dá impulso aéreo longo.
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
- **Com Formas:** `Penta Lux` gera feixe vertical celestial (`Beam`); `Trias Lux + Flux` dispara laser contínuo; `Orbis Lux` purifica debuffs de sombra.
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
- **Com Formas:** `Penta Umbra` cria zona de singularidade sombria (`Singularity`); `Orbis Umbra` drena inimigos próximos.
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
- **Com Formas:** `Penta Gravis` cria singularidade com disco de acreção (`Singularity`); `Orbis Gravis` deflete projéteis em órbita ao redor do mago.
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

## 6. Magias de 3º Círculo: Catalisadores & 6 Cataclismos Triplos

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

### 6.2 Os 6 Cataclismos Triplos Icônicos (Ordem-Independentes)
Durante os `2s` de cast, exibem **Banner épico na HUD**, tocam **sub-grave arcano** e criam **telegrafia ambiental** ao redor do conjurador:

| Cataclismo | Receita | Efeito Colossal no Impacto |
|---|---|---|
| **Cataclysmus** | `Ignis + Terra + Gravis` | Impacto de magma + **chuva de 4 meteoros secundários** ao redor do ponto atingido. |
| **Aurora** | `Aqua + Ventus + Lux` | Congelamento amplo + **estrela de 6 raios glaciais refratários**. |
| **Supernova** | `Ignis + Ventus + Lux` | **Sol gigante (`7.2m`)** crescendo e explodindo em **3 ondas de choque (`10m → 16m`)** + **8 raios solares (`24m`)** + cegueira `2.5s`. |
| **Singularis** | `Umbra + Gravis + Lux` | **Buraco Negro (`3.8m`) + discos (`11m`) + lente gravitacional** sugando `15m` por `2.8s` com dispel → **Colapso Cósmico (`14m`)**. |
| **Miasma** | `Aqua + Terra + Umbra` | **Pântano Ácido (`11m`) por `5.5s`** com **6 gêiseres borbulhantes**, dano corrosivo contínuo, lentidão pesada e *grounding* de voadores. |
| **Monolith** | `Terra + Ventus + Gravis` | **8 Monolitos gigantes (`4.4m`)** em tornado (`9.2m → 2.0m`) por `2.4s`, quebrando escudos → **explosão sísmica (`13m`) + Stun `1.2s`**. |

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
- **Zero Clonagem de Material:** todos os renderers de `VFX_Chassis_Trias`, `VFX_MagicCircle`, `LuminousAoECircleBuilder`, `AnimeImpactFX` e `EnvironmentalReactionHub` utilizam `MaterialPropertyBlock` sobre materiais compartilhados.
- **Autoridade de Rede (Photon Fusion `GameMode.Shared`):** toda receita é sincronizada via `NetworkSpellBlueprint` em RPC leve; visuais, partículas e áudio rodam 100% localmente em todos os clientes; dano, status, mana e destruição são validados com autoridade (`HasStateAuthority` / `RPC_TakeDamage`).
