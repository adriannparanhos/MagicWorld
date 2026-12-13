# MagicWorld — Referência Oficial do Sistema de Magia (Dialeto, Símbolos e Fusões)

## Regras Estruturais
- **Sem input de texto (`T`):** Magias são montadas no Grimório (`G`) ou conjuradas por Voz (`V`).
- **Composição:** Até **3 círculos de invocação** por magia, podendo ser interligados.
- **Elemento por círculo:** Cada círculo recebe até **1 elemento base**. Combinar dois círculos com elementos diferentes gera automaticamente a **Fusão Elemental** correspondente.
- **Anel Externo:** Apenas o círculo mais externo define se é **Fechado** (disparo imediato) ou **Aberto** (armadilha de toque em chão, parede, inimigos ou colisão com outra magia).

---

## 1. Dialeto Mágico e Símbolos

### Elementos Base (7)
| Elemento | Palavra (Voz) | Símbolo | Comportamento Físico Base |
| :--- | :--- | :--- | :--- |
| **Água** | **Aqua** | Gota / Onda | Empurra com peso fluido, apaga fogo e cria poças deslizantes. |
| **Fogo** | **Ignis** | Chama | Dano alto, queimadura contínua e ignição em blocos voláteis. |
| **Terra** | **Terra** | Rocha / Losango | Cria/lança blocos sólidos, alto impacto e quebra de postura. |
| **Vento** | **Ventus** | Espiral | Alta velocidade, repulsão forte (knockback) e desvio de projéteis. |
| **Luz** | **Lux** | Estrela / Sol | Velocidade instantânea (hitscan/feixe rápido) e cegueira breve. |
| **Trevas** | **Umbra** | Lua Negra | Drena MP/HP, atravessa escudos finos e reduz visão. |
| **Gravidade** | **Gravis** | Órbita / Anel | Puxa, esmaga contra o chão ou levita alvos e blocos soltos. |

### Formas / Círculos de Invocação (4)
| Forma | Palavra (Voz) | Símbolo | Função na Magia |
| :--- | :--- | :--- | :--- |
| **Círculo** | **Orbis** | `○` | Envolve ao redor do jogador (escudo, aura, voo, anel orbital). |
| **Triângulo** | **Trias** | `△` | Magias disparadas (projéteis, lanças, feixes direcionados). |
| **Pentagrama** | **Penta** | `☆` | Magias em área (domos, chuvas, zonas de efeito). |
| **Quadrado** | **Quadra** | `□` | Magias de cerco (muralhas, prisões, pilares, barreiras). |

### Direcionais (4)
| Direção | Palavra (Voz) | Símbolo | Vetor de Aplicação |
| :--- | :--- | :--- | :--- |
| **Frente** | **Vor** | `↑` | Direção da mira do jogador. |
| **Trás** | **Retro** | `↓` | Oposto à mira (recuo, fuga ou armadilha atrás). |
| **Esquerda** | **Sinis** | `←` | Flanco esquerdo em relação à mira. |
| **Direita** | **Dex** | `→` | Flanco direito em relação à mira. |

### Anel Externo (Gatilho) & Timing (4)
| Categoria | Opção | Palavra (Voz) | Símbolo | Comportamento |
| :--- | :--- | :--- | :--- | :--- |
| **Anel Externo** | **Fechado** | **Clavis** | Anel contínuo | Dispara imediatamente ao concluir a conjuração. |
| **Anel Externo** | **Aberto** | **Porta** | Anel quebrado | Fica armado como armadilha de toque (chão, parede, inimigo ou colisão com outra magia). |
| **Timing** | **Instantâneo** | **Nunc** | Raio curto | Execução sem espera após o gatilho. |
| **Timing** | **Delay** | **Tardus** | Ampulheta | Aguarda um intervalo (ex: `1.5s`) piscando antes de detonar. |

### Localização da Conjuração (5)
| Localização | Palavra (Voz) | Símbolo | Origem Física |
| :--- | :--- | :--- | :--- |
| **Do próprio círculo** | **Locus** | Ponto central | Sai direto do cajado / círculo armado. |
| **De baixo para cima** | **Surgo** | Seta subindo | Erupção vertical saindo do chão. |
| **De cima para baixo** | **Cado** | Seta descendo | Queda meteórica / pilar vindo do céu. |
| **Metros à frente** | **Procul** | Ponto distante | Conjura a ~8m à frente da mira. |
| **Metros atrás** | **Post** | Ponto recuado | Conjura a ~6m atrás do jogador (ou atrás do alvo). |

### Efeito / Modo de Disparo (3)
| Efeito | Palavra (Voz) | Símbolo | Comportamento |
| :--- | :--- | :--- | :--- |
| **Contínuo (Feixe)** | **Flux** | Linha ondulada | Canalização contínua (jato, raio, parede sustentada). |
| **Em Intervalos** | **Pulsus** | 3 pontos | Rajadas/pulsos ritmados em sequência. |
| **Explosivo** | **Fragor** | Estilhaço | Detonação concentrada com destruição de voxels (`ExplodeRadius`). |

---

## 2. Tabela das 21 Fusões Elementais (2 Círculos)

A ordem dos elementos não altera o resultado. Na voz (`V`), o jogador pode falar os dois elementos base ou diretamente a **Palavra Mágica** da fusão.

| Combinação | Fusão | Palavra Mágica (Voz) | Efeito Físico e Visual no PvP |
| :--- | :--- | :--- | :--- |
| **Água + Vento** | Gelo | **Glacies** | Congela o alvo (`FreezeBlock`), cria blocos de `Ice` escorregadios. |
| **Água + Fogo** | Vapor | **Nebula** | Nuvem quente escaldante que empurra para cima e obscurece a visão. |
| **Água + Terra** | Lama | **Lutum** | Cria blocos de `Mud` que prendem e desaceleram fortemente o inimigo. |
| **Água + Luz** | Prisma | **Prisma** | Refrata o feixe/projétil em múltiplos raios menores em leque. |
| **Água + Trevas** | Veneno / Ácido | **Venenum** | Corrói blocos lentamente e aplica dano contínuo no alvo. |
| **Água + Gravidade** | Maremoto | **Abyssus** | Onda pesada que arrasta o inimigo junto com o deslocamento da magia. |
| **Fogo + Terra** | Magma | **Vulcan** | Derrete/destrói terreno e deixa blocos `MagmaVolatile` no impacto. |
| **Fogo + Vento** | Tempestade Ígnea | **Inferna** | Aumenta alcance, velocidade e raio de propagação das chamas. |
| **Fogo + Luz** | Plasma / Solar | **Solis** | Feixe/explosão de altíssima penetração que perfura paredes de pedra. |
| **Fogo + Trevas** | Chama Negra | **Cineris** | Queima HP e MP simultaneamente e não se apaga com água comum. |
| **Fogo + Gravidade** | Estrela / Meteoro | **Stella** | Esfera densa em queda acelerada com cratera massiva no impacto. |
| **Terra + Vento** | Tempestade de Areia | **Arena** | Múltiplos estilhaços abrasivos que empurram e atrapalham a mira. |
| **Terra + Luz** | Cristal | **Crysta** | Gera estruturas cristalinas refletoras (ricocheteia projéteis inimigos). |
| **Terra + Trevas** | Obsidiana | **Obside** | Cria barreiras/prisões (`Quadra`) ultra-resistentes à destruição. |
| **Terra + Gravidade** | Sismo / Terremoto | **Seismos** | Fratura o chão em ondas, lançando blocos e jogadores para o alto. |
| **Vento + Luz** | Relâmpago | **Fulgur** | Velocidade quase instantânea com salto elétrico para alvos próximos. |
| **Vento + Trevas** | Vácuo | **Vacuus** | Silencia/puxa o ar para dentro, interrompendo canalizações inimigas. |
| **Vento + Gravidade** | Tornado | **Vortex** | Vórtice que suga e arremessa jogadores e blocos soltos em espiral. |
| **Luz + Trevas** | Eclipse | **Eclipsa** | Anula/dissipa magias inimigas na colisão (contra-ataque). |
| **Luz + Gravidade** | Pulsar | **Quasar** | Ondas de choque concussivas em ritmo que repelem tudo ao redor. |
| **Trevas + Gravidade** | Buraco Negro | **Nihil** | Singularidade que atrai jogadores, projéteis e voxels antes de colapsar. |
