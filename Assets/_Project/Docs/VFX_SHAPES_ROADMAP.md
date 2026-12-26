# MagicWorld — Roadmap & Padrões de Qualidade de Shapes VFX

> **Regra obrigatória:** Sempre consultar e atualizar este documento antes de iniciar ou concluir o refinamento de qualquer shape VFX do jogo. Só avançar para o próximo shape da fila quando o atual estiver aprovado pelo usuário.

---

## Padrão Ouro de Qualidade (Aplicar em TODOS os Shapes)
1. **Malhas 3D no Blender 5.0:** Exportar em `Assets/_Project/Models/VFX/SM_VFX_<Shape>_*.fbx` (`axis_forward='-Z'`, `axis_up='Y'`, `shade_smooth`, UVs limpas voltadas para scroll no shader) e vincular ao `Assets/_Project/Resources/SpellVfxLibrary.asset` via Editor MenuItem.
2. **Shader URP Dedicado:** Suporte a `MaterialPropertyBlock` (ZERO clonagem de `renderer.material`), suporte a elementos escuros/negros (Alpha Blend + HDR Emission), `ShadowCastingMode.Off`, e parâmetros de ciclo de vida (`_RevealParams` / `_LifecycleParams`).
3. **Refração / Distorção Real (`_CameraOpaqueTexture`):** Sempre que fizer sentido físico (vento, gravidade, calor extremo), usar refração transparente de tela (sem nunca gerar bolhas sólidas opacas).
4. **Sistema de Partículas Multi-Elemento:** Cada elemento que compõe a magia (`Ignis`, `Aqua`, `Terra`, `Ventus`, `Lux`, `Umbra`, `Gravis`) adiciona automaticamente suas partículas, trilhas orgânicas (`WindRibbonWisp` / `Fire` / `Smoke`, ZERO palitos retos e ZERO quadrados) e paleta coerente.
5. **Ciclo de Vida Cinemático (Aparição + Sustentação + Fim):** Todo shape precisa de efeito marcante de nascimento (spawn) e encerramento (dissipação/colapso/desmoronamento), luz dinâmica pulsante leve no chão (`Point Light`, sem sombras) e interação com a grama GPU (`EnvironmentalReactionHub.RegisterField`).
6. **Compilação & Rede:** 0 erros no Console da Unity 6 (URP) e 100% compatível com Photon Fusion 2 (`GameMode.Shared`).

---

## Fila de Prioridade Aprovada (Ordem de Execução)

| Ordem | Status | Shape / Grupo | Magias Principais |
| :---: | :---: | :--- | :--- |
| 0 | ✅ **Concluído** | **`Vortex` (Tornado 3D)** | `Ventus`, `Vortex`, `Inferna`, `Purgatorium`, `Arena`, `Colossus`, `Olympus`, `Aurelia`, `Charybdis`, `Cometa`, `Incendium`, `Vastitas`, `Abyssus`, `Pelagus`, `Vorago` |
| **1** | ✅ **Concluído** | **`Singularity` (Buraco Negro)** | `Gravis`, `Umbra`, `Nihil`, `Vacuus`, `Ultima`, `Perditio`, `Vacuitas`, `Profundum`, `PENTA CADO BlackHoleMoon`, `FLUX GuidedCelestialOrb` (Buraco Negro), `Singularis` |
| **2** | ✅ **Concluído** | **`Beam` (Pilar Celestial / Raio Cortante)** | `Solstitium`, `Solis`, `Lux`, `Fulgur`, `Quasar`, `Ignis`, `Prisma`, `FLUX PrismaticCuttingBeam` |
| **3** | ✅ **Concluído** | **`Eruption` + `CADO` (`MagmaMeteor`, `CelestialSpear`, `GiantIceberg`, `FloatingMountain`, `CrystalCathedral`, `TitanicLightning`, `BleachEclipseMoon`)** | `Terra`, `Vulcan`, `Crysta`, `Obside`, `Seismos`, `Crystallum`, `Solarium`, `Sepulcrum`, `Firmamentum`, `Exitium`, `Orcus`, `Crateris`, `Glaciarium`, `Gehenna`, `Solstitium`, `Hyperborea`, `Diesirae`, `Fulgur`, `Colossus`, `Putredo` |
| **★** | ✅ **Concluído** | **Magia Proibida Secreta: `D O O M` (`6-6-6` / Voz `"Doom"`)** | `Umbra + Umbra + Umbra` (3x Fusão) — Fenda no Céu / Olho Abissal 3D (`SM_VFX_Doom_SkyRiftEye.fbx`, ~392m), silêncio de trilha + 3 badaladas de catedral, Inversão Gravitacional (`84m`) + Esmagamento + 19 Pilares de Chamas Negras & Carmesins |
| **4** | ✅ **Concluído** | **`Storm` (Expansão de Domínio / Santuário Rúnico — Ideia 2; malhas do Astrolábio preservadas)** | `Aqua`, `Glacies`, `Nebula`, `Lutum`, `Venenum`, `Cineris`, `Iridis`, `Hyperborea`, `Tenebrae`, `Nimbus`, `Pestilentia`, `Putredo`, `Bruma` + `FLUX` (`Venenum`, `Procella`, `Fumigatio`) |
| **5** | ✅ **Concluído** | **`Eclipse` & `CollapsingStar` (Esfera Dyson Rachada 3D + Supernova)** | `Diesirae`, `Eclipsa`, `Lethaeus`, `Collapsus` (PENTA `2+5+7`), `Sideralis` (FLUX `2+5+7`), `Stella` (FLUX `2+7`), `Fervor` (FLUX `1+2+7`) |
| **6** | 🧪 **Aguardando Aprovação** | **`QUADRA` (`CARCER`, `CATENA`, `VALLUM`) — Orbis, Saltus, Pons, Columna e +HOST removidos!** | Prisão 3D fechada com teto (`10s`, 0 debuffs passivos, quebra só por elemento contraposto + **Shatter Combo `+25%`**), Corrente anti-voo (`3.5s`) e Muralha/Escudo defensivo curvo 3D |
| 7 | ⏳ Pendente | **`FLUX` Formas Restantes** | `ElementalSerpent`, `GroundTidalWave`, `SpiralDrillTunnel`, `CrescentSlashWave`, `LivingTendrilsWeb`, `EtherealAuroraCurtain`, `ClassicFlamethrower` |
| 8 | ⏳ Pendente | **`TRIAS` & `CUSTOS`** | Projéteis base e obeliscos sentinelas |

---

## Catálogo Completo de Shapes do Jogo

### A. Domínios de Área (`PENTA` — `SURGO` / `SEQUOR`)
- **`Vortex` (Tornado):** ✅ 5 malhas Blender (`SM_VFX_Tornado_*`), `StylizedTornadoVFX.shader`, `TornadoAirDistortion.shader`, `WindRibbonWisp.shader`, `TornadoVisualBuilder.cs` (spawn espiral + rope-out + arremesso de detritos).
- **`Singularity` (Buraco Negro):** ✅ Shader volumétrico raymarched 360° estilo Gargantua (`GargantuaBlackHole.shader`, 72 passos, curvatura de Schwarzschild real, disco fibroso + aura translúcida na cor do elemento), 2 bandas planetárias estilo Saturno (Blender `SM_VFX_Singularity_AccretionDisk`), 3 anéis de runas arcanas (`Transparent+30`), partículas e formas 3D elementais, sucção real de árvores/estruturas/terreno (`SingularityWorldConsumer.cs`), 1.5s de contorção pré-implosão e fechamento CRT 1.25s estilo TV antiga.
- **`Beam` (Pilar Celestial / Julgamento):** ✅ 5 malhas Blender (`SM_VFX_Beam_Core`, `OuterSheath`, `HelixRibbons`, `ImpactCrown`, `AccelRing`), `StylizedBeamVFX.shader`, `BeamHeatDistortion.shader`, `BeamVisualBuilder.cs` (PENTA `SURGO`/`CADO` + `FLUX`, selo rúnico gigante no topo, dano em cápsula vertical completa de 105m, raios ramificados aleatórios em `Fulgur`, sem bola sólida na base).
- **`Eruption` + `CADO`:** ✅ 8 malhas Blender vinculadas (`SM_VFX_Cado_CelestialSword` 60m estilo Emily Stepp, `CrystalCastle` castelo gótico reflexivo para `Crystallum` e catedral de obsidiana para `Orcus`, `CrescentEclipseMoon` meia-lua crescente/minguante texturizada com penumbra atmosférica global em `Diesirae`/`Eclipsa`, `FloatingMountain`, `MagmaMeteor`, `GiantIceberg`, `CrystalCathedral`, `TitanicLightning`), `BleachEclipseMoon.shader`, `StylizedCrystalSpell.shader` 2-pass reflexivo, erradicação total das bolinhas sólidas, relâmpago fluido de 120m em `Olympus`/`Fulgur`, dissolução em brasas da espada e encerramentos físicos reais (`CrystalShatter` / `RockCrumble`).
- **Magia Proibida `D O O M` (`6-6-6`):** ✅ Malha Blender `SM_VFX_Doom_SkyRiftEye.fbx` (~392m no céu, afasta nuvens próximas), `DoomSkyRift.shader`, silenciamento instantâneo da música (`ArenaMusicManager.DuckForSeconds`), 3 badaladas de sino de catedral + Sub-Bass Drop + estrondo de julgamento (`SpellAudioLibrary`), banner minimalista preto `"D O O M"` (`CombatEventBannerHUD`), inversão gravitacional em `84m` de raio (inimigos, 54 árvores/estruturas, 56 rochas), Impact Frame 4-frames, esmagamento + 19 pilares verticais de chamas negras & carmesins (`DoomCataclysmBehaviour.cs`), Easter Egg de voz `"Doom"` (`SpellDictionary` + `VoiceSpellController`).
- **`Storm` (Expansão de Domínio / Santuário Rúnico — Ideia 2, com malhas da Ideia 3 preservadas):** ✅ 2 malhas Blender 5.0 (`SM_VFX_Domain_SanctuaryPillar` monólito gótico com 4 canaletas rúnicas + cristal flutuante e `SM_VFX_Domain_BarrierVeil` cúpula rúnica translúcida), 2 shaders URP (`DomainMonolith.shader` com dissolve vertical incandescente da base ao topo + `DomainBarrierVeil.shader` com subida do solo e estilhaçamento estilo vidro), 8 monólitos cercando o campo com tempestade de relâmpagos verticais finos e luminosos — cada raio abre um **círculo de conjuração rúnico no topo**, exibe sua **trajetória descendo do céu até o chão** (`DescendingLightningBoltAnimator`), dispara **som 3D de impacto**, **explosão/hit dinâmico personalizado por elemento** (gelo, ácido, fogo, água, trevas, rocha, ozônio) e **destruição real do terreno em voxels** (`CarveVoxelsAuthoritative`) — além de coliseu laser arco-íris, nevasca interna e gêiseres de solo; encerramento em **Colapso Dominó (`1.45s`)**: barreira estilhaça em cacos luminosos, monólitos dissolvem um por um ao redor do anel e os 8 cristais do topo voam em espiral até o centro num pulso final de faíscas (`DomainCrystalConvergenceFinisher`).
- **`Eclipse` (Lua Crescente / Eclipse):** ✅ Malha 3D Blender (`SM_VFX_Cado_CrescentEclipseMoon`), `BleachEclipseMoon.shader`, penumbra atmosférica global e encerramento dividido em cinzas (`Diesirae`, `Eclipsa`, `Lethaeus`).
- **`CollapsingStar` (Estrela Fragmentada / Casca Rachada estilo *Dyson Sphere* — Ideia 4, ZERO bola sólida):** ✅ 4 malhas 3D Blender 5.0 (`SM_VFX_Dyson_ShellPlate` 14 placas de armadura obsidiana-dourada flutuando separadas, `SM_VFX_Dyson_GyroRing` 2 anéis giroscópicos entalhados, `SM_VFX_Dyson_CrackBeams` 14 feixes volumétricos vazando pelas frestas, `SM_VFX_Dyson_InnerStar` núcleo cristalino interno), 2 shaders URP (`DysonContainmentArmor.shader` com bordas superaquecidas, veios de sobrecarga e dissolve em brasas + `DysonCrackLightShaft.shader` god-rays volumétricos), `CollapsingStarVisualBuilder.cs` com selamento das placas, tremor sob pressão e encerramento por **Ruptura da Contenção → 14 placas arremessadas fisicamente em 3D + Supernova** (`Collapsus`, `Sideralis`, `Stella`, `Fervor`).

### B. Colossos de Queda do Céu (`PENTA` — `CADO`)
1. `MagmaMeteor` — Meteoro vulcânico craquelado esculpido no Blender.
2. `GiantIceberg` — Glaciar/iceberg facetado com névoa fria.
3. `CelestialSpear` — Espada/Lança celestial ornamentada com guarda rúnica.
4. `BlackHoleMoon` — Lua negra com disco de acreção Gargantua (coberto no passo 1!).
5. `ViscousBomb` — Gota colossal orgânica que estoura em fluido 3D real.
6. `TitanicLightning` — Relâmpago titânico multi-ramificado rasgando do portal.
7. `FloatingMountain` — Ilha/rochedo flutuante facetado.
8. `CrystalCathedral` — Monólito/candelabro gótico de cristais/obsidiana.

### C. Canalizações Contínuas (`FLUX`) — 12 Formas
1. `ElementalSerpent` (Dragão/Serpente vivo)
2. `CrescentSlashWave` (Cortes de meia-lua)
3. `CircleBarrageGatling` (Metralhadora de 3–5 círculos)
4. `GroundGeyserTrail` (Fileira de gêiseres/pilares)
5. `GuidedCelestialOrb` (Astro/Buraco Negro guiado — coberto no passo 1 para Buraco Negro!)
6. `GuidedStormCloud` (Nuvem guiada — coberto no passo 4!)
7. `SpiralDrillTunnel` (Broca espiral perfurante)
8. `GroundTidalWave` (Tsunami/Onda rasteira 3D)
9. `LivingTendrilsWeb` (Tentáculos vivos / teia elétrica)
10. `PrismaticCuttingBeam` (Raio cortante / Tridente / Railgun — coberto no passo 2!)
11. `EtherealAuroraCurtain` (Cortina de aurora ondulando)
12. `ClassicFlamethrower` (Lança-chamas exclusivo Ignis solo)

### D. Formas Táticas & Projéteis (`ORBIS` e `SALTUS` removidos)
- **`QUADRA` (Defesa & Contenção — 🧪 Aguardando Aprovação):** 4 malhas Blender 5.0 (`SM_VFX_Quadra_CarcerCage`, `CarcerShard`, `CatenaShackle`, `VallumWall`), 2 shaders URP (`QuadraCarcerPrism.shader`, `QuadraVallumShield.shader`), `QuadraVisualBuilder.cs`, `QuadraSystem.cs` (`CARCER` prisão fechada 10s + quebra por contraposto + Shatter Combo `+25%`; `CATENA` grilhão anti-voo 3.5s; `VALLUM` muralha defensiva curva que absorve projéteis e substitui `ORBIS`).
- **`TRIAS`:** 7 silhuetas base (`Ignis`, `Aqua`, `Terra`, `Ventus`, `Lux`, `Umbra`, `Gravis`).
- **`CUSTOS`:** Sentinela/Obelisco flutuante autônomo.
