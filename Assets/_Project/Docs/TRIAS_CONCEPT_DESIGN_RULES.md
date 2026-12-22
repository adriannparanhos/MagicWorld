# Regras de Design Conceitual — Projéteis TRIAS (7 Elementos Base + 21 Fusões)

Este documento define as regras obrigatórias de **visual, shader, silhueta, partículas, física de voo e impacto** para todos os **28 projéteis `TRIAS`** do *MagicWorld* (Unity 6 URP + Photon Fusion 2).

---

## 1. Regras Arquiteturais e de Performance
1. **100% Local no Visual (Photon Fusion):** Nenhum prefab visual de `TRIAS` usa `Runner.Spawn`. O `NetworkSpellBlueprint` sincroniza o elemento/fusão via RPC e todos os clientes instanciam o prefab visual localmente dentro de `VFX_Chassis_Trias/VisualRoot`.
2. **Zero Clonagem de Material:** Toda variação por elemento/fusão usa `MaterialPropertyBlock` sobre materiais compartilhados (`MAT_Trias_Solid`, `MAT_Trias_Viscous`, `MAT_Trias_Crystal`, `MAT_Trias_Shell`, `MAT_Trias_Core`, `MAT_Trias_VoidCore`, `MAT_Trias_Particle`).
3. **Sem Sombras em VFX:** Todos os `MeshRenderer`, `TrailRenderer` e `ParticleSystemRenderer` de projéteis devem ter `shadowCastingMode = ShadowCastingMode.Off` e `receiveShadows = false`.
4. **Alinhamento Contínuo:** A ponta frontal (`+Z`) do chassi acompanha continuamente a velocidade real (`rb.linearVelocity`) em `FixedUpdate` e `LateUpdate` via `ComputeSafeLookRotation`, e nenhum giro secundário altera a rotação global do pai.
5. **Dissipação Suave:** Ao impactar, as malhas e a luz são desativadas, as partículas em `World Space` param apenas de emitir (`StopEmitting`) e o rastro termina de apagar por `0.38s` antes da destruição.

---

## 2. Famílias de Shader Estilizado (Anime / URP)

| Família | Shader | Uso Conceitual |
|---|---|---|
| **Solid** | `Custom/MagicWorld/StylizedSolidSpell` | Opaco cel-shaded com rachaduras emissivas opcionais (`_CrackIntensity`). Usado em **Terra, Vulcan, Obside, Seismos, Arena**. |
| **Viscous** | `Custom/MagicWorld/StylizedViscousSpell` | Fluido/viscoso brilhante com deformação orgânica (*wobble*) nos vértices e brilho úmido. Usado em **Lutum (Lama), Venenum (Veneno), Aqua, Abyssus**. |
| **Crystal** | `Custom/MagicWorld/StylizedCrystalSpell` | Cristal/gelo translúcido facetado com Fresnel nítido nas arestas. Usado em **Glacies (Gelo), Crysta (Cristal), Prisma**. |
| **Energy** | `Shader Graphs/SG_ModularSpell_Shell` + `URP/Unlit` | Energia pura aditiva com Bloom HDR. Usado em **Ignis, Inferna, Ventus, Vortex, Nebula, Lux, Solis, Fulgur**. |
| **Void** | `MAT_Trias_VoidCore` (preto puro) + `SG_ModularSpell_Shell` | Núcleo negro absoluto cercado por aura/disco HDR. Usado em **Umbra, Gravis, Cineris, Vacuus, Eclipsa, Stella, Quasar, Nihil**. |

---

## 3. Regras de Física de Voo e Impacto (por Conceito)
Nunca aplicar física de `Terra` (quique de pedra) quando o projétil for uma **fusão** (ex.: `Lutum` é lama, não pedra!). A física é decidida primeiro pela **Fusão** (`prof.Fusion`) e só depois pelo **Elemento Base** (`prof.BaseElement`):

- **Balístico Pesado com Quique (Rocha):** `Terra`, `Obside`, `Seismos` → gravidade real + arco inicial + quica `1x` perdendo energia cinética antes de estilhaçar.
- **Balístico Pesado Splat (Sem Quique — Lama / Magma / Veneno):** `Lutum`, `Vulcan`, `Venenum` → gravidade pesada, **não quica**, achata/estoura no primeiro toque criando poça/superfície ampla (`Muddy` / `Molten` / corrosão).
- **Arco Fluido (Água / Maremoto):** `Aqua`, `Abyssus` → gravidade suave (`6.5 m/s²`), impacto em splash largo (`1.45x` raio).
- **Expansivo / Volátil (Fogo / Tempestade Ígnea / Chama Negra):** `Ignis`, `Inferna`, `Cineris` → cresce em voo (`+28%` a `+40%`), velocidade média-alta, sem gravidade.
- **Corte / Rajada Ultrarrápida (Vento / Tornado / Areia / Vapor):**
  - `Ventus`, `Vortex` → velocidade alta (`1.35x`), giro axial rápido, empurra alvos.
  - `Nebula` (Vapor) → velocidade mais lenta (`0.78x`), cresce em nuvem (`+65%`), obscura visão no impacto.
  - `Arena` (Areia) → jato rápido abrasivo com nuvem cegante no impacto.
- **Instantâneo / Perfurante / Elétrico (Luz / Plasma / Relâmpago / Prisma):**
  - `Lux`, `Solis`, `Prisma` → velocidade altíssima (`1.55x`), trajetória reta sem gravidade (`Lux` reflete em gelo/cristal).
  - `Fulgur` (Relâmpago) → velocidade extrema (`1.85x`) com micro-zigue-zague elétrico em voo + cadeia elétrica em superfícies molhadas.
- **Estaca / Estilhaço (Gelo / Cristal):** `Glacies`, `Crysta` → velocidade rápida (`1.25x`), trajetória reta precisa, congela/estilhaça no impacto.
- **Gravitacional / Singularidade (Gravidade / Buraco Negro / Estrela / Pulsar / Vácuo / Eclipse / Trevas):**
  - `Gravis`, `Nihil`, `Vacuus` → velocidade controlada (`0.88x`), puxa projéteis/alvos no impacto (implosão).
  - `Stella` (Meteoro/Estrela) → pesado, gravidade suave, impacto de alto raio destrutivo + implosão.
  - `Quasar`, `Eclipsa`, `Umbra` → velocidade alta-média, drenagem/cegueira/anulação conforme o perfil.

---

## 4. Tabela Completa dos 28 Projéteis TRIAS

| # | Elemento / Fusão | Família Shader | Silhueta Procedural | Partículas (World Space) | Física em Voo |
|---|---|---|---|---|---|
| 1 | **Aqua** | Viscous | Gota fluida alongada | Gotículas caindo (`g=0.25`) | Arco fluido suave + splash |
| 2 | **Ignis** | Energy | Labareda/cometa de fogo | Brasas subindo (`g=-0.2`) | Expande em voo (+28%) |
| 3 | **Terra** | Solid | Pedregulho facetado fosco | Poeira/cascalho (`g=0.45`) | Arco pesado + quica 1x |
| 4 | **Ventus** | Energy | Lâmina/foice espiral afiada | Traços rápidos de vento | Muito rápido (1.35x) |
| 5 | **Lux** | Energy | Lança fina de luz | Faíscas douradas finas | Ultrarrápido (1.55x) + reflete em gelo |
| 6 | **Umbra** | Void | Orbe negro com aura roxa | Névoa sombria lenta | Reto médio + cegueira |
| 7 | **Gravis** | Void | Núcleo negro + anel inclinado | Partículas orbitais | Controlado + implosão |
| 8 | **Glacies** (Gelo) | Crystal | Estaca de gelo pontiaguda | Flocos/cristais brilhantes | Rápido (1.25x) + congela |
| 9 | **Nebula** (Vapor) | Energy | Nuvem/vórtice macio largo | Vapor branco subindo (`g=-0.15`) | Lento (0.78x) + expande (+65%) |
| 10 | **Lutum** (Lama) | Viscous | Massa viscosa irregular de lama | Respingos marrons pesados (`g=0.55`) | Pesado, **sem quique**, splat de lama |
| 11 | **Prisma** | Crystal | Prisma hexagonal iridescente | Faíscas prismáticas | Ultrarrápido (1.45x) + divide no cast |
| 12 | **Venenum** (Veneno) | Viscous | Gota tóxica borbulhante verde | Gotas ácidas + fumaça (`g=0.2`) | Arco viscoso, sem quique + corrói |
| 13 | **Abyssus** (Maremoto) | Viscous | Orbe oceânico escuro + anel d'água | Spray azul profundo | Arco fluido pesado + puxa/empurra |
| 14 | **Vulcan** (Magma) | Solid | Rocha rachada com lava HDR | Brasas + fumaça vulcânica (`g=-0.1`) | Pesado, **sem quique**, deixa magma |
| 15 | **Inferna** (Temp. Ígnea) | Energy | Espiral flamejante intensa | Turbilhão de faíscas (`g=-0.25`) | Rápido (1.30x) + expande (+35%) |
| 16 | **Solis** (Plasma) | Energy | Lança solar superbrilhante | Centelhas solares brancas | Ultrarrápido (1.60x) + perfura |
| 17 | **Cineris** (Chama Negra) | Void | Chama negra com borda carmesim | Cinzas negras/vermelhas (`g=-0.18`) | Médio-rápido + expande (+22%) |
| 18 | **Stella** (Meteoro) | Void | Núcleo estelar + anel flamejante | Cauda de meteorito dourada | Arco pesado + implosão/cratera |
| 19 | **Arena** (Areia) | Solid | Nuvem de fragmentos arenosos | Grãos de areia rápidos | Rápido (1.20x) + cega |
| 20 | **Crysta** (Cristal) | Crystal | Aglomerado de cristais afiados | Estilhaços turquesa | Rápido (1.25x) + estilhaço |
| 21 | **Obside** (Obsidiana) | Solid | Bloco afiado negro com veios roxos | Lascas escuras (`g=0.4`) | Arco pesado + quica 1x |
| 22 | **Seismos** (Sismo) | Solid | Rocha maciça com fissuras âmbar | Poeira sísmica densa (`g=0.5`) | Arco muito pesado + quica 1x + onda |
| 23 | **Fulgur** (Relâmpago) | Energy | Dardo elétrico fino | Arcos/faíscas azul-elétrico | Extremo (1.85x) + micro-zigue-zague |
| 24 | **Vacuus** (Vácuo) | Void | Esfera de vácuo cortante | Fios violeta sugados | Rápido (1.20x) + implosão |
| 25 | **Vortex** (Tornado) | Energy | Mini-funil/espiral de vento | Correntes em espiral | Rápido (1.30x) + puxa/empurra |
| 26 | **Eclipsa** (Eclipse) | Void | Esfera negra + corona solar | Faíscas douradas/sombrias | Rápido (1.30x) + anula magias |
| 27 | **Quasar** (Pulsar) | Void | Núcleo negro + disco ciano veloz | Pulsos ciano-branco | Muito rápido (1.45x) + cega |
| 28 | **Nihil** (Buraco Negro) | Void | Singularidade negra + disco roxo | Matéria sendo sugada | Lento-médio (0.85x) + forte implosão |

---

## 5. Assinaturas Táticas Exclusivas das 21 Fusões Duplas
- **Obside (`Terra + Umbra`):** Quebra-escudos (`2x` dano em `Orbis`/`Quadra`), finca 3 estilhaços negros no chão (6s, dano + lentidão) e estruturas de Obsidiana absorvem `+12 MP` ao bloquear projéteis.
- **Lutum (`Aqua + Terra`) & Abyssus (`Aqua + Gravis`):** Derrubam magos que estejam voando (`RequestForceGroundFlight`).
- **Seismos (`Terra + Gravis`):** Derruba alvos voando, atordoa brevemente (`0.75s`) e estilhaça barreiras próximas.
- **Vacuus (`Ventus + Umbra`):** Aplica **Silêncio de conjuração (`1.5s`)**.
- **Cineris (`Ignis + Umbra`):** Chama Negra que queima Mana extra (`18 MP`) junto com o HP.
- **Prisma (`Aqua + Lux`):** Refrata 3 raios luminosos em estrela a partir do ponto de impacto.
- **Solis (`Ignis + Lux`):** Detonação superaquecida secundária após `0.40s`.
- **Quasar (`Lux + Gravis`):** Emite pulsos rítmicos de empurrão/flash a cada `0.45s` durante o voo.
- **Stella (`Ignis + Gravis`):** Puxão gravitacional contínuo nos alvos antes do impacto.
- **Eclipsa (`Lux + Umbra`):** Anula armadilhas (`SpellTrap`) e magias no caminho.
- **Arena (`Terra + Ventus`):** Interrompe canalizações (`Flux`/`QuadraProjector`) e aplica cegueira breve (`1.25s`).

---

## 6. Catalisador Universal do 3º Elemento & 6 Cataclismos Triplos
Em magias de **3º Círculo** com 3 elementos distintos em `Fusion`:
- **`+ Ignis` (`Volatile`):** `+18%` dano + explosão secundária em cadeia (`0.32s`).
- **`+ Aqua` (`Spread`):** `+50%` raio de espalhamento/área.
- **`+ Terra` (`Colossal`):** `+45%` escala + monolito rochoso no impacto.
- **`+ Ventus` (`Cyclonic`):** `+35%` velocidade + rajada ciclônica que levanta inimigos.
- **`+ Lux` (`Refractory`):** Perfura + 3 feixes refratários em estrela no impacto.
- **`+ Umbra` (`Cursed`):** Dreno de mana + silêncio breve.
- **`+ Gravis` (`Collapse`):** Pré-puxão em voo + implosão gravitacional no impacto.

**6 Cataclismos Triplos Icônicos (ordem-independentes):**
1. `Ignis + Terra + Gravis` → **Cataclysmus** (Chuva de 4 Meteoros de Magma)
2. `Aqua + Ventus + Lux` → **Aurora** (Tempestade Glacial com 6 raios refratários)
3. `Ignis + Ventus + Lux` → **Supernova** (Sol gigante crescendo até 7.2m -> 3 ondas de choque de 10–16m + 8 raios solares de 24m + cegueira 2.5s + empurrão massivo)
4. `Umbra + Gravis + Lux` → **Singularis** (Buraco Negro de 3.8m com discos de 11m sugando 15m + dispel + dreno de mana por 2.8s -> Colapso Cósmico de 14m)
5. `Aqua + Terra + Umbra` → **Miasma** (Pântano Ácido de 11m por 5.5s com 6 gêiseres borbulhantes, dano contínuo, lentidão pesada, dreno de mana e grounding de voadores)
6. `Terra + Ventus + Gravis` → **Monolith** (Tornado de 8 Monolitos gigantes de 4.4m fechando em espiral de 9m → 2m por 2.4s, quebrando escudos e colidindo em explosão sísmica de 13m + stun 1.2s)
