using System.Collections.Generic;
using System.IO;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Magic.Curated.Infrastructure;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Gera malhas 3D procedurais persistidas (.asset), materiais URP (5 Shaders Mestres)
    /// e Prefabs Volumétricos em Hierarquia de 4 Camadas (Solo Rúnico, Core 3D, Emissões Dinâmicas, Atmosfera + Luz)
    /// para Caldeira Vulcânica, as 8 magias principais e todas as 189 magias do CuratedSpellCatalog.
    /// </summary>
    public static class VolumetricSpellPrefabGenerator
    {
        private const string MeshDir = "Assets/_Project/Art/Meshes/CuratedVFX";
        private const string MatDir = "Assets/_Project/Materials/CuratedVFX";
        private const string PrefabDir = "Assets/_Project/Prefabs/VFX/Volumetric";
        private const string CatalogPath = "Assets/_Project/Resources/Magic/CuratedSpellCatalog.asset";

        private struct MeshLibrary
        {
            public Mesh VolcanoCrater;
            public Mesh MagmaPool;
            public Mesh Asteroid;
            public Mesh DrillProjectile;
            public Mesh BastionWall;
            public Mesh AccretionTorus;
            public Mesh EnergyBlade;
            public Mesh FlameCone;
            public Mesh DomeShell;
            public Mesh GroundDecal;
            public Mesh TornadoFunnel;
            public Mesh HydroJetStream;
            public Mesh SkyPillar;
            public Mesh TidalWave;
            public Mesh CrystalSpikesCrown;
            public Mesh CrescentSlash;
            public Mesh LightningBolt;
            public Mesh AbyssClaw;
        }

        private enum SemanticSilhouette
        {
            DefaultArchetype = 0,
            Tornado = 1,
            HydroJet = 2,
            SkyPillar = 3,
            TidalWave = 4,
            SpikesCrown = 5,
            CrescentSlash = 6,
            LightningBolt = 7
        }

        private struct ShaderLibrary
        {
            public Shader MoltenMagma;
            public Shader VolumetricVFX;
            public Shader RunicDecal;
            public Shader EnergyBlade;
            public Shader CrackedRock;
            public Shader SingularityCore;
        }

        private struct ElementPalette
        {
            public Color Main;
            public Color Accent;
            public Color DarkRock;
            public Color Smoke;
        }

        [MenuItem("MagicWorld/Setup/Rebuild Volumetric 3D Spell Prefabs")]
        public static void RebuildAllVolumetricPrefabs()
        {
            EnsureFolders();

            ShaderLibrary shaders = LoadShaders();
            MeshLibrary meshes = BuildAndPersistMeshes();
            Dictionary<ElementType, ElementPalette> palettes = BuildPalettes();

            // 1. Masterpiece: Caldeira Vulcânica (Ignis + Aqua + Terra)
            GameObject caldeiraPrefab = BuildCaldeiraVulcanicaPrefab(meshes, shaders);

            // 2. As 8 Magias Principais de Validação (4 camadas dedicadas)
            Dictionary<string, GameObject> bespokePrefabs = new Dictionary<string, GameObject>(System.StringComparer.OrdinalIgnoreCase)
            {
                ["caldeira_vulcanica"] = caldeiraPrefab,
                ["bola_de_fogo"] = BuildBolaDeFogoPrefab(meshes, shaders),
                ["lanca_chamas"] = BuildLancaChamasPrefab(meshes, shaders),
                ["diluvio"] = BuildDiluvioPrefab(meshes, shaders),
                ["muralha"] = BuildMuralhaPrefab(meshes, shaders),
                ["corte_solar"] = BuildCorteSolarPrefab(meshes, shaders),
                ["meteoro"] = BuildMeteoroPrefab(meshes, shaders, "VFX3D_Meteoro",
                    new Color(2.8f, 0.72f, 0.08f, 1f), new Color(4.2f, 2.0f, 0.4f, 1f), new Color(0.22f, 0.16f, 0.14f, 1f)),
                ["buraco_negro"] = BuildSingularityPrefab(meshes, shaders, "VFX3D_BuracoNegro", isWhiteHole: false),
                ["buraco_branco"] = BuildSingularityPrefab(meshes, shaders, "VFX3D_BuracoBranco", isWhiteHole: true),
                ["lancas_da_noite"] = BuildLancasDaNoitePrefab(meshes, shaders),
                ["garras_do_abismo"] = BuildGarrasDoAbismoPrefab(meshes, shaders),
                ["furia_dos_ventos"] = BuildFuriaDosVentosPrefab(meshes, shaders),
            };

            // Variantes de meteoros especiais
            bespokePrefabs["chuva_de_meteoros"] = bespokePrefabs["meteoro"];
            bespokePrefabs["meteoro_sombrio"] = BuildMeteoroPrefab(meshes, shaders, "VFX3D_MeteoroSombrio",
                new Color(1.8f, 0.25f, 3.2f, 1f), new Color(2.8f, 0.9f, 4.0f, 1f), new Color(0.10f, 0.06f, 0.14f, 1f));
            bespokePrefabs["meteoro_de_obsidiana"] = BuildMeteoroPrefab(meshes, shaders, "VFX3D_MeteoroObsidiana",
                new Color(2.4f, 0.45f, 0.12f, 1f), new Color(3.6f, 1.3f, 0.3f, 1f), new Color(0.08f, 0.07f, 0.09f, 1f));
            bespokePrefabs["monolito"] = BuildMeteoroPrefab(meshes, shaders, "VFX3D_Monolito",
                new Color(1.8f, 1.15f, 0.35f, 1f), new Color(2.6f, 1.85f, 0.75f, 1f), new Color(0.26f, 0.22f, 0.18f, 1f));

            // 3. Biblioteca completa (7 Elementos × 9 Arquétipos = 63 Prefabs + 7 Elementos × 7 Silhuetas Semânticas = 49 Prefabs)
            Dictionary<(ElementType, SpellArchetype), GameObject> matrixPrefabs = new Dictionary<(ElementType, SpellArchetype), GameObject>();
            Dictionary<(ElementType, SemanticSilhouette), GameObject> semanticPrefabs = new Dictionary<(ElementType, SemanticSilhouette), GameObject>();
            ElementType[] allElements = (ElementType[])System.Enum.GetValues(typeof(ElementType));
            SpellArchetype[] allArchetypes = (SpellArchetype[])System.Enum.GetValues(typeof(SpellArchetype));

            for (int e = 0; e < allElements.Length; e++)
            {
                ElementType elem = allElements[e];
                ElementPalette pal = palettes[elem];
                for (int a = 0; a < allArchetypes.Length; a++)
                {
                    SpellArchetype arch = allArchetypes[a];
                    matrixPrefabs[(elem, arch)] = BuildElementArchetypePrefab(elem, arch, pal, meshes, shaders);
                }

                for (int sil = 1; sil <= 7; sil++)
                {
                    SemanticSilhouette sType = (SemanticSilhouette)sil;
                    semanticPrefabs[(elem, sType)] = BuildSemanticSilhouettePrefab(elem, sType, pal, meshes, shaders);
                }
            }

            // 4. Auditar, corrigir durações/regras PvP e vincular em todas as 189 magias do CuratedSpellCatalog
            SpellCatalog catalog = AssetDatabase.LoadAssetAtPath<SpellCatalog>(CatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[VolumetricSpellPrefabGenerator] CuratedSpellCatalog não encontrado em {CatalogPath}!");
                return;
            }

            int replacedSkills = ApplyUmbraAndVentusReplacements(catalog);
            int luxConverted = EnforceLuxBeamRules(catalog, matrixPrefabs[(ElementType.Lux, SpellArchetype.Beam)]);
            int pvpSanitized = SanitizeAll189PvpSpells(catalog);

            int boundBespoke = 0;
            int boundSemantic = 0;
            int boundMatrix = 0;
            for (int i = 0; i < catalog.spells.Count; i++)
            {
                SpellData spell = catalog.spells[i];
                if (spell == null) continue;

                ElementType primaryElem = (spell.elements != null && spell.elements.Length > 0) ? spell.elements[0] : ElementType.Ignis;
                GameObject chosen;

                if (!string.IsNullOrWhiteSpace(spell.spellId) && bespokePrefabs.TryGetValue(spell.spellId.Trim(), out GameObject bespoke))
                {
                    chosen = bespoke;
                    boundBespoke++;
                }
                else
                {
                    SemanticSilhouette sil = ClassifySemanticSilhouette(spell);
                    if (sil != SemanticSilhouette.DefaultArchetype && semanticPrefabs.TryGetValue((primaryElem, sil), out GameObject semPrefab))
                    {
                        chosen = semPrefab;
                        boundSemantic++;
                    }
                    else
                    {
                        chosen = matrixPrefabs[(primaryElem, spell.archetype)];
                        boundMatrix++;
                    }
                }

                spell.visualPrefab = chosen;
                EditorUtility.SetDirty(spell);
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[VolumetricSpellPrefabGenerator] Concluído! 17 malhas 3D salvas, {bespokePrefabs.Count} dedicados + {semanticPrefabs.Count} silhuetas semânticas + {matrixPrefabs.Count} matriz. PvP ajustados={pvpSanitized}, Lux={luxConverted}. Catálogo: {boundBespoke} dedicados + {boundSemantic} semânticos + {boundMatrix} matriz = {boundBespoke + boundSemantic + boundMatrix}/{catalog.spells.Count} magias.");
        }

        [MenuItem("MagicWorld/Setup/Convert Lux Projectiles to Sustained Light Beams")]
        public static void ConvertLuxProjectilesMenu()
        {
            SpellCatalog catalog = AssetDatabase.LoadAssetAtPath<SpellCatalog>(CatalogPath);
            if (catalog == null) return;
            GameObject luxBeamPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/VFX3D_Lux_Beam.prefab");
            int updated = EnforceLuxBeamRules(catalog, luxBeamPrefab);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[VolumetricSpellPrefabGenerator] ConvertLuxProjectilesMenu: {updated} magias de Luz atualizadas para Feixe Sustentado (2.5s–3.0s) com Cutting.");
        }

        private static int ApplyUmbraAndVentusReplacements(SpellCatalog catalog)
        {
            int count = 0;
            for (int i = 0; i < catalog.spells.Count; i++)
            {
                SpellData s = catalog.spells[i];
                if (s == null) continue;
                string id = (s.spellId ?? string.Empty).Trim().ToLowerInvariant();

                if (id == "passo_sombrio" || id == "lancas_da_noite")
                {
                    s.spellId = "lancas_da_noite";
                    s.displayName = "Lanças da Noite";
                    s.voiceAliases = new[] { "lancas da noite", "lanças da noite", "lancas sombrias", "night spears" };
                    s.elements = new[] { ElementType.Umbra };
                    s.archetype = SpellArchetype.Projectile;
                    s.interactionTags = SpellInteractionTag.Projectile | SpellInteractionTag.Piercing;
                    s.manaCost = 20f;
                    s.damage = 38f;
                    s.cooldown = 1.8f;
                    s.duration = 3.5f;
                    s.range = 42f;
                    s.speed = 46f;
                    s.radius = 1.6f;
                    s.primaryColor = new Color(0.55f, 0.14f, 0.92f, 1f);
                    EditorUtility.SetDirty(s);
                    count++;
                }
                else if (id == "manto_noturno" || id == "garras_do_abismo")
                {
                    s.spellId = "garras_do_abismo";
                    s.displayName = "Garras do Abismo";
                    s.voiceAliases = new[] { "garras do abismo", "garra sombria", "garras", "abyss claws" };
                    s.elements = new[] { ElementType.Umbra };
                    s.archetype = SpellArchetype.Nova;
                    s.interactionTags = SpellInteractionTag.Cutting | SpellInteractionTag.AreaOfEffect | SpellInteractionTag.Piercing;
                    s.manaCost = 24f;
                    s.damage = 44f;
                    s.cooldown = 2.2f;
                    s.duration = 1.6f;
                    s.range = 12f;
                    s.speed = 0f;
                    s.radius = 6.2f;
                    s.primaryColor = new Color(0.45f, 0.08f, 0.85f, 1f);
                    EditorUtility.SetDirty(s);
                    count++;
                }
                else if (id == "impulso_aereo" || id == "furia_dos_ventos")
                {
                    s.spellId = "furia_dos_ventos";
                    s.displayName = "Fúria dos Ventos";
                    s.voiceAliases = new[] { "furia dos ventos", "fúria dos ventos", "domo de cortes", "wind fury" };
                    s.elements = new[] { ElementType.Ventus };
                    s.archetype = SpellArchetype.AreaGround;
                    s.interactionTags = SpellInteractionTag.Wind | SpellInteractionTag.Cutting | SpellInteractionTag.AreaOfEffect;
                    s.manaCost = 24f;
                    s.damage = 32f;
                    s.cooldown = 2.6f;
                    s.duration = 5.5f;
                    s.range = 34f;
                    s.speed = 0f;
                    s.radius = 6.2f;
                    s.primaryColor = new Color(0.42f, 0.98f, 0.78f, 1f);
                    EditorUtility.SetDirty(s);
                    count++;
                }
            }
            catalog.RebuildIndex();
            return count;
        }

        private static GameObject BuildLancasDaNoitePrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_LancasDaNoite");

            Color neonPurple = new Color(2.8f, 0.45f, 4.8f, 1f);
            Color deepViolet = new Color(1.4f, 0.12f, 2.8f, 1f);

            // Layer 1: Anel rúnico roxo de disparo na base da lança
            Material decalMat = CreateRunicDecalMat("MAT_Runic_LancasNoite", s, neonPurple, deepViolet, 3.2f, -4.5f, 5.5f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, 0f, -0.85f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.24f);

            // Layer 2: Lança negra facetada girando no eixo Z + anel energético roxo no disparo
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material spearMat = CreateCrackedRockMat("MAT_Rock_LancasNoite", s,
                new Color(0.06f, 0.04f, 0.10f, 1f), new Color(0.02f, 0.01f, 0.04f, 1f),
                neonPurple, crackScale: 4.0f, crackWidth: 0.13f, pulseSpeed: 4.0f);
            GameObject spearMesh = AddMeshChild(layer2, "ShadowSpear3D", m.DrillProjectile, spearMat,
                Vector3.zero, Quaternion.identity, new Vector3(0.62f, 0.62f, 1.35f));
            AddVisualAnimator(spearMesh, spin: new Vector3(0f, 0f, 540f), popDur: 0.16f, pulseAmp: 0.04f);

            Material ringMat = CreateEnergyBladeMat("MAT_Blade_LancasNoiteRing", s, neonPurple, deepViolet, 3.2f, 2.0f, 0.10f);
            GameObject launchRing = AddMeshChild(layer2, "PurpleLaunchRing3D", m.AccretionTorus, ringMat,
                new Vector3(0f, 0f, -0.75f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.26f);
            AddVisualAnimator(launchRing, spin: new Vector3(0f, 420f, 0f), popDur: 0.14f);

            // Layer 3: Rastro de energia sombria roxa
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material psMat = CreateVolumetricBillboardMat("MAT_VFX_LancasNoite", s,
                new Color(0.45f, 0.08f, 0.85f, 0.88f), neonPurple, 4.0f, 0.16f, 0.8f);
            AddTrailStreamPS(layer3, "SpearShadowTrailPS", psMat, new Vector3(0f, 0f, -0.4f),
                0.24f, 38f, 1.5f, 4.2f, 0.28f, 0.78f, new Color(0.75f, 0.22f, 1.0f, 0.95f), new Color(0.12f, 0.02f, 0.22f, 0f));

            // Layer 4: Faíscas roxas + Point Light
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            AddSparkEmbersPS(layer4, "SpearSparks", psMat, Vector3.zero, 0.45f, 18f, 1.2f, 3.2f, 0.10f, 0.24f, new Color(0.85f, 0.35f, 1.0f, 1f));
            AddPointLight(layer4, "SpearLight", Vector3.zero, new Color(0.65f, 0.18f, 1.0f), 8f, 10f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_LancasDaNoite.prefab");
        }

        private static GameObject BuildGarrasDoAbismoPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_GarrasDoAbismo");

            Color neonPurple = new Color(3.2f, 0.42f, 5.2f, 1f);
            Color deepBlackPurple = new Color(1.2f, 0.08f, 2.4f, 1f);

            // Layer 1: Decalque rúnico de ruptura espacial sob o golpe
            Material decalMat = CreateRunicDecalMat("MAT_Runic_GarrasAbismo", s, neonPurple, deepBlackPurple, -2.2f, 3.5f, 5.0f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, -1.4f, 0.8f), Quaternion.identity, Vector3.one * 1.15f);

            // Layer 2: Malha 3D de 3 lâminas/garras curvas gigantes (corpo sombrio sólido + borda roxa HDR brilhante)
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material clawBodyMat = CreateCrackedRockMat("MAT_Rock_GarrasAbismo", s,
                new Color(0.05f, 0.03f, 0.09f, 1f), new Color(0.01f, 0.01f, 0.03f, 1f),
                neonPurple, crackScale: 3.6f, crackWidth: 0.15f, pulseSpeed: 4.5f);
            GameObject clawBody = AddMeshChild(layer2, "AbyssClawSolid3D", m.AbyssClaw, clawBodyMat,
                Vector3.zero, Quaternion.identity, Vector3.one * 1.12f);
            AddVisualAnimator(clawBody, spin: Vector3.zero, popDur: 0.12f, pulseAmp: 0.05f);

            Material clawEdgeMat = CreateEnergyBladeMat("MAT_Blade_GarrasAbismoEdge", s, neonPurple, deepBlackPurple, 3.5f, 4.2f, 0.12f);
            GameObject clawEdge = AddMeshChild(layer2, "AbyssClawNeonEdge3D", m.AbyssClaw, clawEdgeMat,
                new Vector3(0f, 0f, 0.18f), Quaternion.identity, new Vector3(1.18f, 1.16f, 1.18f));
            AddVisualAnimator(clawEdge, spin: Vector3.zero, popDur: 0.12f, pulseAmp: 0.08f);

            // Layer 3: Rastro escuro e partículas de ruptura roxa acompanhando as garras
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material shadowPsMat = CreateVolumetricBillboardMat("MAT_VFX_GarrasAbismo", s,
                new Color(0.18f, 0.04f, 0.35f, 0.90f), neonPurple, 3.6f, 0.16f, 1.0f);
            AddTrailStreamPS(layer3, "AbyssSlashTrailPS", shadowPsMat, new Vector3(0f, 0f, 1.8f),
                2.4f, 70f, 3.0f, 8.0f, 0.85f, 2.3f, new Color(0.75f, 0.18f, 1.0f, 0.95f), new Color(0.05f, 0.01f, 0.10f, 0f));

            // Layer 4: Faíscas abissais + Point Light roxa intensa
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            AddSparkEmbersPS(layer4, "AbyssRiftSparks", shadowPsMat, new Vector3(0f, 0.2f, 1.6f),
                3.6f, 48f, 3.5f, 9.5f, 0.18f, 0.48f, new Color(0.88f, 0.32f, 1.0f, 1f));
            AddPointLight(layer4, "AbyssClawLight", new Vector3(0f, 0.5f, 1.8f), new Color(0.68f, 0.16f, 1.0f), 18f, 22f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_GarrasDoAbismo.prefab");
        }

        private static GameObject BuildFuriaDosVentosPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_FuriaDosVentos");

            Color windCyan = new Color(0.55f, 2.8f, 2.2f, 1f);
            Color windWhite = new Color(2.4f, 4.2f, 3.8f, 1f);

            // Layer 1: Círculo rúnico de tempestade delimitando o domo de cortes (raio ~6.2m)
            Material decalMat = CreateRunicDecalMat("MAT_Runic_FuriaVentos", s, windCyan, windWhite, 2.4f, -3.4f, 4.2f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, 0.04f, 0f), Quaternion.identity, Vector3.one * 1.32f);

            // Layer 2: Cúpula de ar girando + 8 lâminas/arcos 3D brilhantes riscando o interior em ângulos diferentes!
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material domeMat = CreateVolumetricMeshMat("MAT_MeshVFX_FuriaVentosDome", s,
                new Color(0.45f, 1.65f, 1.35f, 0.42f), windWhite, 4.2f, 0.20f);
            GameObject dome = AddMeshChild(layer2, "WindFuryDomeShell3D", m.DomeShell, domeMat,
                Vector3.zero, Quaternion.identity, new Vector3(2.45f, 2.15f, 2.45f));
            AddVisualAnimator(dome, spin: new Vector3(0f, 175f, 0f), popDur: 0.20f, pulseAmp: 0.04f);

            Material slashMat = CreateEnergyBladeMat("MAT_Blade_FuriaVentosSlash", s, windWhite, windCyan, 3.8f, 2.5f, 0.10f);
            float[] bladeHeights = { 0.85f, 1.45f, 2.05f, 2.65f, 3.25f, 3.85f, 1.75f, 2.95f };
            Vector3[] bladeTilts =
            {
                new Vector3(12f, 0f, 18f),
                new Vector3(-18f, 45f, -24f),
                new Vector3(24f, 90f, 15f),
                new Vector3(-15f, 135f, 28f),
                new Vector3(20f, 180f, -22f),
                new Vector3(-26f, 225f, 16f),
                new Vector3(32f, 270f, -30f),
                new Vector3(-22f, 315f, 25f)
            };
            for (int b = 0; b < 8; b++)
            {
                float scale = b < 4 ? 1.35f : 1.05f;
                GameObject blade = AddMeshChild(layer2, $"WindSlashArc3D_{b + 1}", m.CrescentSlash, slashMat,
                    new Vector3(0f, bladeHeights[b], 0f), Quaternion.Euler(bladeTilts[b]), Vector3.one * scale);
                float spinY = (b % 2 == 0 ? 1f : -1f) * (440f + b * 28f);
                AddVisualAnimator(blade, spin: new Vector3(0f, spinY, 0f), popDur: 0.18f, pulseAmp: 0.05f);
            }

            // Layer 3: Partículas cortantes em vórtice dentro da cúpula
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material psMat = CreateVolumetricBillboardMat("MAT_VFX_FuriaVentos", s,
                new Color(0.55f, 2.2f, 1.85f, 0.82f), windWhite, 4.0f, 0.16f, 1.0f);
            AddRadialGravityPS(layer3, "WindFuryVortexPS", psMat, 5.4f, -1.8f, 9.5f, 70f, new Color(0.75f, 1.0f, 0.92f, 0.95f));

            // Layer 4: Faíscas de vento + Point Light ciano-menta
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            AddSparkEmbersPS(layer4, "WindCutSparks", psMat, new Vector3(0f, 2.5f, 0f), 5.6f, 46f, 4.0f, 9.5f, 0.16f, 0.42f, new Color(0.82f, 1.0f, 0.95f, 1f));
            AddPointLight(layer4, "WindFuryLight", new Vector3(0f, 2.8f, 0f), new Color(0.45f, 1.0f, 0.82f), 15f, 20f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_FuriaDosVentos.prefab");
        }

        private static int EnforceLuxBeamRules(SpellCatalog catalog, GameObject luxBeamPrefab)
        {
            int count = 0;
            for (int i = 0; i < catalog.spells.Count; i++)
            {
                SpellData s = catalog.spells[i];
                if (s == null || s.elements == null) continue;
                bool hasLux = System.Array.IndexOf(s.elements, ElementType.Lux) >= 0;
                if (!hasLux) continue;

                float targetDuration = s.elements.Length >= 3 ? 3.0f : (s.elements.Length == 2 ? 2.8f : 2.5f);

                if (s.archetype == SpellArchetype.Projectile)
                {
                    s.archetype = SpellArchetype.Beam;
                    s.interactionTags = (s.interactionTags & ~SpellInteractionTag.Projectile) | SpellInteractionTag.Cutting | SpellInteractionTag.Piercing;
                    s.duration = targetDuration;
                    s.range = Mathf.Max(s.range, 34f);
                    if (luxBeamPrefab != null) s.visualPrefab = luxBeamPrefab;
                    EditorUtility.SetDirty(s);
                    count++;
                }
                else if (s.archetype == SpellArchetype.Beam)
                {
                    s.interactionTags |= SpellInteractionTag.Cutting;
                    s.duration = Mathf.Max(s.duration, targetDuration);
                    s.range = Mathf.Max(s.range, 34f);
                    EditorUtility.SetDirty(s);
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// Audita e corrige todas as 189 magias para combate PvP chamativo, espalhafatoso e controlável:
        /// - Jato de Pressão / Sopros / Feixes duram 2.8s–3.6s (nunca 0.5s instantâneo)
        /// - Tornados puxam com vento e dominam a arena (5.5s–6.5s)
        /// - Novas duram 1.6s–2.4s com raio generoso (nunca 0.6s nem congeladas por 6s)
        /// - Dashes duram 1.0s–2.0s (nunca 6s)
        /// </summary>
        private static int SanitizeAll189PvpSpells(SpellCatalog catalog)
        {
            int fixedCount = 0;
            for (int i = 0; i < catalog.spells.Count; i++)
            {
                SpellData s = catalog.spells[i];
                if (s == null) continue;
                string id = (s.spellId ?? string.Empty).ToLowerInvariant();
                bool changed = false;

                if (s.archetype == SpellArchetype.Beam)
                {
                    bool isStream = id.Contains("jato") || id.Contains("sopro") || id.Contains("fluxo") || id.Contains("vendaval") || id.Contains("lanca_chamas");
                    float minDur = isStream ? 3.5f : 2.8f;
                    if (s.duration < minDur) { s.duration = minDur; changed = true; }
                    if (s.range < 34f) { s.range = 36f; changed = true; }
                    if (s.radius < 1.8f) { s.radius = 2.0f; changed = true; }
                    if (isStream && (s.interactionTags & SpellInteractionTag.GravityPush) == 0 && (id.Contains("jato") || id.Contains("vendaval") || id.Contains("canhao")))
                    {
                        s.interactionTags |= SpellInteractionTag.GravityPush;
                        s.forceStrength = Mathf.Max(s.forceStrength, 18f);
                        changed = true;
                    }
                }
                else if (s.archetype == SpellArchetype.AreaGround)
                {
                    if (s.duration < 4.5f) { s.duration = 5.0f; changed = true; }
                    if (s.radius < 4.5f) { s.radius = 5.2f; changed = true; }
                    if (id.Contains("tornado") || id.Contains("ciclone") || id.Contains("tufao") || id.Contains("furacao") || id.Contains("vortice"))
                    {
                        s.interactionTags |= SpellInteractionTag.GravityPull | SpellInteractionTag.Wind;
                        s.forceStrength = Mathf.Max(s.forceStrength, 18f);
                        s.radius = Mathf.Max(s.radius, 6.2f);
                        s.duration = Mathf.Max(s.duration, 6.0f);
                        changed = true;
                    }
                }
                else if (s.archetype == SpellArchetype.Nova)
                {
                    if (s.duration < 1.5f || s.duration > 3.0f) { s.duration = 2.1f; changed = true; }
                    if (s.radius < 6.5f) { s.radius = 7.5f; changed = true; }
                }
                else if (s.archetype == SpellArchetype.DashMovement)
                {
                    if (s.duration < 1.0f || s.duration > 2.4f) { s.duration = 1.5f; changed = true; }
                }
                else if (s.archetype == SpellArchetype.Projectile)
                {
                    if (id.Contains("maremoto") || id.Contains("tsunami") || id.Contains("onda"))
                    {
                        s.radius = Mathf.Max(s.radius, 4.4f);
                        s.duration = Mathf.Max(s.duration, 4.5f);
                        changed = true;
                    }
                }

                if (changed)
                {
                    EditorUtility.SetDirty(s);
                    fixedCount++;
                }
            }
            return fixedCount;
        }

        private static SemanticSilhouette ClassifySemanticSilhouette(SpellData spell)
        {
            string id = (spell.spellId ?? string.Empty).ToLowerInvariant();
            string dn = (spell.displayName ?? string.Empty).ToLowerInvariant();
            string text = id + " " + dn;

            if (text.Contains("tornado") || text.Contains("ciclone") || text.Contains("tufao") || text.Contains("tufão")
                || text.Contains("furacao") || text.Contains("furacão") || text.Contains("redemoinho")
                || text.Contains("vortice") || text.Contains("vórtice") || text.Contains("camara_sem_ar") || text.Contains("nevasca"))
                return SemanticSilhouette.Tornado;

            if (text.Contains("jato") || text.Contains("sopro") || text.Contains("fluxo") || text.Contains("vendaval")
                || text.Contains("canhao") || text.Contains("canhão") || text.Contains("torrente") || text.Contains("laser_de_vapor"))
                return SemanticSilhouette.HydroJet;

            if (text.Contains("relampago") || text.Contains("relâmpago") || text.Contains("trovao") || text.Contains("trovão")
                || text.Contains("corrente_eletrica") || text.Contains("raio_") || text.Contains("plasma"))
                return SemanticSilhouette.LightningBolt;

            if (text.Contains("maremoto") || text.Contains("tsunami") || text.Contains("onda") || text.Contains("rio_de_magma"))
                return SemanticSilhouette.TidalWave;

            if (text.Contains("pilar") || text.Contains("geiser") || text.Contains("gêiser") || text.Contains("coluna")
                || text.Contains("erupcao") || text.Contains("erupção") || text.Contains("vulcao") || text.Contains("vulcão")
                || text.Contains("chuva_de_") || text.Contains("inferno") || text.Contains("horizonte") || text.Contains("nuvem"))
                return SemanticSilhouette.SkyPillar;

            if (text.Contains("estaca") || text.Contains("espinho") || text.Contains("corrente") || text.Contains("prisao")
                || text.Contains("prisão") || text.Contains("jaula") || text.Contains("esmagamento")
                || text.Contains("estilhaco") || text.Contains("estilhaço") || text.Contains("pantano") || text.Contains("pântano"))
                return SemanticSilhouette.SpikesCrown;

            if (text.Contains("lamina") || text.Contains("lâmina") || text.Contains("corte") || text.Contains("foice") || text.Contains("fenix") || text.Contains("fênix"))
                return SemanticSilhouette.CrescentSlash;

            return SemanticSilhouette.DefaultArchetype;
        }

        private static GameObject BuildSemanticSilhouettePrefab(ElementType elem, SemanticSilhouette sil, ElementPalette pal, MeshLibrary m, ShaderLibrary s)
        {
            string key = $"{elem}_{sil}";
            GameObject root = new GameObject($"VFX3D_{key}");

            Color hdrMain = pal.Main * 2.6f; hdrMain.a = 1f;
            Color hdrAccent = pal.Accent * 3.6f; hdrAccent.a = 1f;

            Material decalMat = CreateRunicDecalMat($"MAT_Runic_{elem}", s, hdrMain, hdrAccent, 1.4f, -2.2f, 3.6f);
            Material rockMat = CreateCrackedRockMat($"MAT_Rock_{elem}", s, pal.DarkRock, pal.DarkRock * 0.45f, hdrMain, 3.2f, 0.12f, 2.8f);
            Material bladeMat = CreateEnergyBladeMat($"MAT_Blade_{elem}", s, hdrAccent, hdrMain, 2.8f, 3.2f, 0.11f);
            Material meshVfxMat = CreateVolumetricMeshMat($"MAT_MeshVFX_{elem}", s,
                new Color(pal.Main.r * 1.7f, pal.Main.g * 1.7f, pal.Main.b * 1.7f, 0.78f), hdrAccent, 3.8f, 0.16f);
            Material psMat = CreateVolumetricBillboardMat($"MAT_VFX_{elem}", s,
                new Color(pal.Main.r * 1.8f, pal.Main.g * 1.8f, pal.Main.b * 1.8f, 0.88f), hdrAccent, 3.8f, 0.16f, 1.1f);

            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");

            switch (sil)
            {
                case SemanticSilhouette.Tornado:
                {
                    // Layer 1: Círculo rúnico giratório na base do funil
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.04f, 0f), Quaternion.identity, Vector3.one * 1.15f);

                    // Layer 2: Funil de Tornado 3D de 17m (núcleo interno girando rápido + camada externa volumétrica contra-giratória + 3 anéis orbitais de vento)
                    GameObject innerFunnel = AddMeshChild(layer2, "TornadoInnerFunnel3D", m.TornadoFunnel, bladeMat,
                        Vector3.zero, Quaternion.identity, new Vector3(0.62f, 1.02f, 0.62f));
                    AddVisualAnimator(innerFunnel, spin: new Vector3(0f, 420f, 0f), popDur: 0.22f, pulseAmp: 0.04f, swayAmp: 0.25f);

                    GameObject outerFunnel = AddMeshChild(layer2, "TornadoOuterFunnel3D", m.TornadoFunnel, meshVfxMat,
                        Vector3.zero, Quaternion.identity, Vector3.one);
                    AddVisualAnimator(outerFunnel, spin: new Vector3(0f, -260f, 0f), popDur: 0.26f, pulseAmp: 0.05f, swayAmp: 0.35f);

                    // 3 anéis de vento inclinados orbitando em diferentes alturas do funil
                    float[] ringY = { 2.2f, 6.8f, 12.2f };
                    float[] ringS = { 0.85f, 1.35f, 1.95f };
                    for (int r = 0; r < 3; r++)
                    {
                        GameObject ring = AddMeshChild(layer2, $"TornadoWindRing_{r + 1}", m.AccretionTorus, bladeMat,
                            new Vector3(0f, ringY[r], 0f), Quaternion.Euler(14f * (r % 2 == 0 ? 1 : -1), r * 60f, 10f),
                            new Vector3(ringS[r], 0.55f, ringS[r]));
                        AddVisualAnimator(ring, spin: new Vector3(0f, (r % 2 == 0 ? 340f : -310f), 0f), popDur: 0.24f);
                    }

                    // Layer 3: Partículas orbitais subindo pelo tornado + detritos girando na base
                    AddRadialGravityPS(layer3, "TornadoVortexSwirlPS", psMat, 4.2f, -2.5f, 8.5f, 65f, pal.Accent);
                    AddRisingPlumePS(layer3, "TornadoRisingCorePS", psMat, new Vector3(0f, 0.4f, 0f),
                        1.4f, 40f, 1.1f, 2.2f, 6.5f, 12.0f, 0.9f, 2.4f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f), -0.4f);

                    // Layer 4: Faíscas/folhas orbitais + Point Light forte no centro do funil
                    AddSparkEmbersPS(layer4, "TornadoDebrisSparks", psMat, new Vector3(0f, 5.5f, 0f), 4.6f, 36f, 3.0f, 7.5f, 0.18f, 0.45f, pal.Accent);
                    AddPointLight(layer4, "TornadoLight", new Vector3(0f, 4.5f, 0f), pal.Main, 16f, 22f);
                    break;
                }

                case SemanticSilhouette.HydroJet:
                {
                    // Layer 1: Bocal rúnico pressurizado na origem do jato
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0f, -12.2f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.48f);

                    // Layer 2: Tubo espiral pressurizado de 26m girando velozmente ao redor de Z + camada externa de espuma/vapor
                    GameObject coreJet = AddMeshChild(layer2, "HydroJetCore3D", m.HydroJetStream, bladeMat,
                        Vector3.zero, Quaternion.identity, new Vector3(0.75f, 0.75f, 1.0f));
                    AddVisualAnimator(coreJet, spin: new Vector3(0f, 0f, 540f), popDur: 0.15f, pulseAmp: 0.06f);

                    GameObject outerJet = AddMeshChild(layer2, "HydroJetSheath3D", m.HydroJetStream, meshVfxMat,
                        Vector3.zero, Quaternion.identity, new Vector3(1.22f, 1.22f, 1.0f));
                    AddVisualAnimator(outerJet, spin: new Vector3(0f, 0f, -360f), popDur: 0.18f, pulseAmp: 0.08f);

                    // Anéis de pressão ao longo do jato
                    for (int r = 0; r < 2; r++)
                    {
                        GameObject ring = AddMeshChild(layer2, $"JetPressureRing_{r + 1}", m.AccretionTorus, bladeMat,
                            new Vector3(0f, 0f, -9f + r * 7f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * (0.42f + r * 0.18f));
                        AddVisualAnimator(ring, spin: new Vector3(0f, 480f, 0f), popDur: 0.16f);
                    }

                    // Layer 3: Jato contínuo de gotículas/espuma para +Z
                    AddForwardConeStreamPS(layer3, "JetSprayStreamPS", psMat, new Vector3(0f, 0f, -12f),
                        coneAngle: 9f, rateOverTime: 65f, speedMin: 18f, speedMax: 28f, sizeMin: 0.55f, sizeMax: 1.65f,
                        startColor: pal.Accent, endColor: new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f));

                    // Layer 4: Névoa e luz intensa
                    AddSparkEmbersPS(layer4, "JetMistSparks", psMat, Vector3.zero, 1.8f, 40f, 2.5f, 7.0f, 0.18f, 0.45f, pal.Accent);
                    AddPointLight(layer4, "JetLight", new Vector3(0f, 0.5f, -4f), pal.Main, 14f, 18f);
                    break;
                }

                case SemanticSilhouette.SkyPillar:
                {
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.04f, 0f), Quaternion.identity, Vector3.one * 1.25f);

                    GameObject innerPillar = AddMeshChild(layer2, "SkyPillarCore3D", m.SkyPillar, bladeMat,
                        Vector3.zero, Quaternion.identity, new Vector3(0.68f, 1.0f, 0.68f));
                    AddVisualAnimator(innerPillar, spin: new Vector3(0f, 280f, 0f), popDur: 0.20f, pulseAmp: 0.06f);

                    GameObject outerPillar = AddMeshChild(layer2, "SkyPillarAura3D", m.SkyPillar, meshVfxMat,
                        Vector3.zero, Quaternion.identity, new Vector3(1.12f, 1.0f, 1.12f));
                    AddVisualAnimator(outerPillar, spin: new Vector3(0f, -180f, 0f), popDur: 0.24f, pulseAmp: 0.05f);

                    GameObject shockRing = AddMeshChild(layer2, "PillarBaseRing3D", m.AccretionTorus, bladeMat,
                        new Vector3(0f, 1.2f, 0f), Quaternion.identity, new Vector3(1.55f, 0.9f, 1.55f));
                    AddVisualAnimator(shockRing, spin: new Vector3(0f, 220f, 0f), popDur: 0.18f, pulseAmp: 0.10f);

                    AddRisingPlumePS(layer3, "PillarAscentPS", psMat, new Vector3(0f, 0.4f, 0f),
                        2.6f, 55f, 0.9f, 1.9f, 8.5f, 15.0f, 1.1f, 2.8f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f), -0.6f);
                    AddSparkEmbersPS(layer4, "PillarSparks", psMat, new Vector3(0f, 6f, 0f), 3.8f, 42f, 2.5f, 7.0f, 0.18f, 0.48f, pal.Accent);
                    AddPointLight(layer4, "PillarLight", new Vector3(0f, 4.5f, 0f), pal.Main, 18f, 24f);
                    break;
                }

                case SemanticSilhouette.TidalWave:
                {
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.04f, 0f), Quaternion.identity, new Vector3(1.3f, 1f, 0.9f));

                    GameObject waveBody = AddMeshChild(layer2, "TidalWaveBody3D", m.TidalWave, meshVfxMat,
                        Vector3.zero, Quaternion.identity, Vector3.one);
                    AddVisualAnimator(waveBody, spin: Vector3.zero, popDur: 0.22f, pulseAmp: 0.05f);

                    GameObject waveCrest = AddMeshChild(layer2, "TidalWaveCrest3D", m.TidalWave, bladeMat,
                        new Vector3(0f, 0.18f, 0.25f), Quaternion.identity, new Vector3(1.02f, 1.04f, 1.02f));
                    AddVisualAnimator(waveCrest, spin: Vector3.zero, popDur: 0.22f, pulseAmp: 0.07f);

                    AddRisingPlumePS(layer3, "WaveCrestSprayPS", psMat, new Vector3(0f, 2.8f, 1.2f),
                        3.8f, 55f, 0.7f, 1.4f, 3.0f, 7.5f, 0.9f, 2.3f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f), 1.5f);
                    AddSparkEmbersPS(layer4, "WaveFoamSparks", psMat, new Vector3(0f, 2.0f, 0.8f), 4.2f, 36f, 2.0f, 5.5f, 0.18f, 0.42f, pal.Accent);
                    AddPointLight(layer4, "WaveLight", new Vector3(0f, 3.2f, 0.5f), pal.Main, 14f, 18f);
                    break;
                }

                case SemanticSilhouette.SpikesCrown:
                {
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.04f, 0f), Quaternion.identity, Vector3.one * 1.15f);

                    GameObject spikes = AddMeshChild(layer2, "CrystalSpikesCrown3D", m.CrystalSpikesCrown, rockMat,
                        Vector3.zero, Quaternion.identity, Vector3.one);
                    AddVisualAnimator(spikes, spin: Vector3.zero, popDur: 0.16f, pulseAmp: 0.02f);

                    GameObject auraRing = AddMeshChild(layer2, "SpikesAuraRing3D", m.AccretionTorus, bladeMat,
                        new Vector3(0f, 1.2f, 0f), Quaternion.identity, new Vector3(1.35f, 0.7f, 1.35f));
                    AddVisualAnimator(auraRing, spin: new Vector3(0f, 210f, 0f), popDur: 0.20f);

                    AddRockDebrisMeshPS(layer3, "SpikeEruptionShards3D", m.Asteroid, rockMat, new Vector3(0f, 0.6f, 0f),
                        2.8f, 14f, 5.5f, 11.0f, 0.08f, 0.22f, 2.2f);
                    AddRisingPlumePS(layer3, "SpikeDustBurstPS", psMat, new Vector3(0f, 0.4f, 0f),
                        3.0f, 34f, 0.9f, 1.7f, 2.5f, 6.0f, 0.9f, 2.2f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f), -0.1f);
                    AddPointLight(layer4, "SpikesLight", new Vector3(0f, 2.5f, 0f), pal.Main, 12f, 16f);
                    break;
                }

                case SemanticSilhouette.CrescentSlash:
                {
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0f, -0.5f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.35f);

                    GameObject slashMain = AddMeshChild(layer2, "CrescentSlashMain3D", m.CrescentSlash, bladeMat,
                        Vector3.zero, Quaternion.identity, Vector3.one * 1.15f);
                    AddVisualAnimator(slashMain, spin: Vector3.zero, popDur: 0.12f, pulseAmp: 0.06f);

                    GameObject slashAura = AddMeshChild(layer2, "CrescentSlashAura3D", m.CrescentSlash, meshVfxMat,
                        new Vector3(0f, 0f, -0.35f), Quaternion.Euler(0f, 0f, 18f), Vector3.one * 1.28f);
                    AddVisualAnimator(slashAura, spin: Vector3.zero, popDur: 0.14f, pulseAmp: 0.08f);

                    AddTrailStreamPS(layer3, "SlashTrailPS", psMat, Vector3.zero, 1.4f, 50f, 2.0f, 6.0f, 0.45f, 1.3f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f));
                    AddSparkEmbersPS(layer4, "SlashSparks", psMat, Vector3.zero, 2.4f, 38f, 2.5f, 6.5f, 0.15f, 0.38f, pal.Accent);
                    AddPointLight(layer4, "SlashLight", Vector3.zero, pal.Main, 12f, 15f);
                    break;
                }

                case SemanticSilhouette.LightningBolt:
                default:
                {
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0f, -12.2f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.46f);

                    GameObject boltMain = AddMeshChild(layer2, "LightningBoltCore3D", m.LightningBolt, bladeMat,
                        Vector3.zero, Quaternion.identity, new Vector3(1.2f, 1.2f, 1.0f));
                    AddVisualAnimator(boltMain, spin: new Vector3(0f, 0f, 720f), popDur: 0.10f, pulseAmp: 0.12f);

                    GameObject boltCross = AddMeshChild(layer2, "LightningBoltCross3D", m.LightningBolt, bladeMat,
                        Vector3.zero, Quaternion.Euler(0f, 0f, 90f), new Vector3(0.95f, 0.95f, 1.0f));
                    AddVisualAnimator(boltCross, spin: new Vector3(0f, 0f, -640f), popDur: 0.10f, pulseAmp: 0.14f);

                    AddSparkEmbersPS(layer3, "LightningArcSparksPS", psMat, Vector3.zero, 2.6f, 70f, 4.0f, 11.0f, 0.18f, 0.52f, pal.Accent);
                    AddPointLight(layer4, "LightningLight", Vector3.zero, pal.Accent, 18f, 22f);
                    break;
                }
            }

            return SavePrefab(root, $"{PrefabDir}/VFX3D_{key}.prefab");
        }

        private static void AddVisualAnimator(GameObject target, Vector3 spin, float popDur = 0.18f, float pulseAmp = 0f, float swayAmp = 0f)
        {
            SpellVisualAnimator anim = target.AddComponent<SpellVisualAnimator>();
            anim.spinSpeedDeg = spin;
            anim.spawnPopDuration = popDur;
            anim.pulseAmplitude = pulseAmp;
            anim.pulseSpeed = 4.5f;
            anim.swayAmplitude = swayAmp;
            anim.swaySpeed = 2.4f;
        }

        // ==================== 1. CALDEIRA VULCÂNICA (MASTERPIECE 4 CAMADAS) ====================

        private static GameObject BuildCaldeiraVulcanicaPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_CaldeiraVulcanica");

            // CAMADA 1: Base / Solo — Decalque Rúnico de Área + Fissuras Brilhantes
            Material decalMat = CreateRunicDecalMat("MAT_Runic_Caldeira", s,
                new Color(3.2f, 0.75f, 0.10f, 1f), new Color(4.2f, 1.85f, 0.35f, 1f), 0.45f, -0.85f, 3.2f);
            GameObject layer1 = AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, 0.02f, 0f), Quaternion.identity, new Vector3(1.15f, 1f, 1.15f));

            // CAMADA 2: Core Volumétrico 3D — Cratera Basáltica Oca + Piscina de Magma Fervente
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material craterMat = CreateCrackedRockMat("MAT_Rock_CaldeiraBasalt", s,
                new Color(0.18f, 0.14f, 0.13f, 1f), new Color(0.07f, 0.06f, 0.08f, 1f),
                new Color(3.8f, 0.85f, 0.10f, 1f), crackScale: 3.4f, crackWidth: 0.12f, pulseSpeed: 2.8f);
            AddMeshChild(layer2, "VolcanoCrater3D", m.VolcanoCrater, craterMat,
                Vector3.zero, Quaternion.identity, Vector3.one);

            Material magmaMat = CreateMoltenMagmaMat("MAT_Magma_CaldeiraPool", s,
                new Color(3.2f, 0.72f, 0.08f, 1f), new Color(5.0f, 2.5f, 0.55f, 1f),
                new Color(0.12f, 0.06f, 0.05f, 1f), bubbleAmp: 0.22f, bubbleSpeed: 2.8f, heightThreshold: 0.40f);
            AddMeshChild(layer2, "BoilingMagmaPool3D", m.MagmaPool, magmaMat,
                Vector3.zero, Quaternion.identity, Vector3.one);

            // CAMADA 3: Emissões Dinâmicas — 3 Colunas de Vapor (Aqua), Jatos de Fogo/Lava (Ignis), Rochas Parabólicas (Terra)
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");

            Material steamMat = CreateVolumetricBillboardMat("MAT_VFX_CaldeiraSteam", s,
                new Color(0.85f, 0.96f, 1.0f, 0.72f), new Color(1.4f, 1.9f, 2.2f, 1f),
                noiseScale: 3.2f, dissolve: 0.22f, depthFade: 1.5f);

            // 3 colunas de vapor pressurizado (Aqua) saindo da caldeira
            Vector3[] steamOffsets =
            {
                new Vector3(0f, 0.85f, 0f),
                new Vector3(-1.35f, 0.90f, 0.85f),
                new Vector3(1.25f, 0.90f, -0.95f)
            };
            for (int i = 0; i < steamOffsets.Length; i++)
            {
                AddRisingPlumePS(layer3, $"AquaSteamColumn_{i + 1}", steamMat, steamOffsets[i],
                    shapeRadius: 0.55f, rateOverTime: 18f, lifetimeMin: 1.4f, lifetimeMax: 2.4f,
                    speedMin: 4.5f, speedMax: 7.5f, sizeMin: 0.95f, sizeMax: 2.1f,
                    startColor: new Color(0.86f, 0.97f, 1.0f, 0.68f),
                    endColor: new Color(0.75f, 0.88f, 0.96f, 0f),
                    gravity: -0.35f);
            }

            // Labaredas e jatos de magma (Ignis)
            Material flameMat = CreateVolumetricBillboardMat("MAT_VFX_CaldeiraFire", s,
                new Color(2.8f, 0.85f, 0.12f, 0.92f), new Color(4.5f, 2.2f, 0.45f, 1f),
                noiseScale: 4.2f, dissolve: 0.16f, depthFade: 0.9f);
            AddRisingPlumePS(layer3, "IgnisMagmaJets", flameMat, new Vector3(0f, 0.75f, 0f),
                shapeRadius: 1.85f, rateOverTime: 34f, lifetimeMin: 0.75f, lifetimeMax: 1.45f,
                speedMin: 3.5f, speedMax: 6.8f, sizeMin: 0.75f, sizeMax: 1.75f,
                startColor: new Color(1.0f, 0.58f, 0.12f, 0.95f),
                endColor: new Color(0.9f, 0.15f, 0.02f, 0f),
                gravity: -0.15f);

            // Pedaços de rocha basáltica 3D arremessados em trajetória parabólica (Terra)
            AddRockDebrisMeshPS(layer3, "TerraRockChunks3D", m.Asteroid, craterMat, new Vector3(0f, 0.9f, 0f),
                shapeRadius: 1.6f, rateOverTime: 10f, speedMin: 6.5f, speedMax: 11.5f,
                sizeMin: 0.08f, sizeMax: 0.20f, gravity: 2.4f);

            // CAMADA 4: Atmosférico — Fumaça Densa Estilizada + Faíscas/Brasas + Luz Quente Real-Time
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            Material smokeMat = CreateVolumetricBillboardMat("MAT_VFX_CaldeiraSmoke", s,
                new Color(0.26f, 0.21f, 0.20f, 0.65f), new Color(1.4f, 0.55f, 0.20f, 1f),
                noiseScale: 2.6f, dissolve: 0.28f, depthFade: 1.8f);
            AddRisingPlumePS(layer4, "AtmosphericSmokePlume", smokeMat, new Vector3(0f, 1.35f, 0f),
                shapeRadius: 2.3f, rateOverTime: 14f, lifetimeMin: 2.2f, lifetimeMax: 3.6f,
                speedMin: 1.8f, speedMax: 3.5f, sizeMin: 1.8f, sizeMax: 3.4f,
                startColor: new Color(0.32f, 0.25f, 0.24f, 0.62f),
                endColor: new Color(0.15f, 0.13f, 0.14f, 0f),
                gravity: -0.1f);

            AddSparkEmbersPS(layer4, "FloatingEmbers", flameMat, new Vector3(0f, 1.1f, 0f),
                shapeRadius: 3.0f, rateOverTime: 26f, speedMin: 2.0f, speedMax: 5.5f,
                sizeMin: 0.12f, sizeMax: 0.30f, color: new Color(1.0f, 0.72f, 0.22f, 1f));

            AddPointLight(layer4, "CalderaPointLight", new Vector3(0f, 2.2f, 0f),
                new Color(1.0f, 0.45f, 0.12f), intensity: 14f, range: 16f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_CaldeiraVulcanica.prefab");
        }

        // ==================== 2. AS 8 MAGIAS PRINCIPAIS DE VALIDAÇÃO ====================

        private static GameObject BuildBolaDeFogoPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_BolaDeFogo");

            // Layer 1: Anel rúnico frontal de propulsão
            Material decalMat = CreateRunicDecalMat("MAT_Runic_Fireball", s,
                new Color(3.2f, 0.75f, 0.10f, 1f), new Color(4.5f, 2.2f, 0.4f, 1f), 2.5f, -3.5f, 5.0f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, 0f, -0.35f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.22f);

            // Layer 2: Core Volumétrico 3D (esfera vulcânica em ebulição + cone espiral de fogo na cauda)
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material magmaMat = CreateMoltenMagmaMat("MAT_Magma_Fireball", s,
                new Color(3.2f, 0.78f, 0.10f, 1f), new Color(5.2f, 2.8f, 0.65f, 1f),
                new Color(0.22f, 0.06f, 0.02f, 1f), bubbleAmp: 0.14f, bubbleSpeed: 4.5f, heightThreshold: 0.28f);
            AddMeshChild(layer2, "MoltenCore3D", m.Asteroid, magmaMat,
                Vector3.zero, Quaternion.identity, Vector3.one * 0.30f);

            Material shellMat = CreateVolumetricMeshMat("MAT_MeshVFX_FireTail", s,
                new Color(2.6f, 0.68f, 0.08f, 0.72f), new Color(4.4f, 2.1f, 0.4f, 1f),
                noiseScale: 4.5f, dissolve: 0.15f);
            AddMeshChild(layer2, "FlameWakeCone3D", m.FlameCone, shellMat,
                new Vector3(0f, 0f, -0.8f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.32f, 0.32f, 0.35f));

            // Layer 3: Emissões Dinâmicas (rastro de chamas)
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material firePSMat = CreateVolumetricBillboardMat("MAT_VFX_FireTrail", s,
                new Color(2.8f, 0.75f, 0.10f, 0.90f), new Color(4.5f, 2.2f, 0.45f, 1f),
                noiseScale: 4.0f, dissolve: 0.16f, depthFade: 0.6f);
            AddTrailStreamPS(layer3, "FireTrailPS", firePSMat, Vector3.zero,
                shapeRadius: 0.35f, rateOverTime: 42f, speedMin: 1.5f, speedMax: 4.0f,
                sizeMin: 0.45f, sizeMax: 1.15f,
                startColor: new Color(1.0f, 0.68f, 0.16f, 0.95f), endColor: new Color(0.75f, 0.12f, 0.02f, 0f));

            // Layer 4: Atmosférico (brasas + Point Light)
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            AddSparkEmbersPS(layer4, "FireEmbers", firePSMat, Vector3.zero,
                shapeRadius: 0.45f, rateOverTime: 24f, speedMin: 1.0f, speedMax: 3.5f,
                sizeMin: 0.10f, sizeMax: 0.24f, color: new Color(1.0f, 0.8f, 0.25f, 1f));
            AddPointLight(layer4, "FireballLight", Vector3.zero, new Color(1.0f, 0.52f, 0.12f), intensity: 8f, range: 10f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_BolaDeFogo.prefab");
        }

        private static GameObject BuildLancaChamasPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_LancaChamas");

            // Layer 1: Bocal Rúnico giratório na ponta do cone
            Material decalMat = CreateRunicDecalMat("MAT_Runic_Flamethrower", s,
                new Color(3.4f, 0.85f, 0.12f, 1f), new Color(4.8f, 2.3f, 0.45f, 1f), 2.0f, -2.8f, 4.5f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, 0f, -3.1f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.32f);

            // Layer 2: Cones Espirais Volumétricos 3D Concêntricos (interno incandescente + externo envolvente)
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material innerConeMat = CreateEnergyBladeMat("MAT_Blade_FlameInner", s,
                new Color(4.8f, 2.8f, 0.75f, 1f), new Color(3.4f, 0.75f, 0.10f, 1f),
                scrollX: 1.8f, scrollY: -4.2f, distort: 0.12f);
            AddMeshChild(layer2, "InnerFlameCone3D", m.FlameCone, innerConeMat,
                Vector3.zero, Quaternion.identity, new Vector3(0.68f, 0.68f, 1.0f));

            Material outerConeMat = CreateVolumetricMeshMat("MAT_MeshVFX_FlameOuter", s,
                new Color(2.8f, 0.52f, 0.06f, 0.78f), new Color(4.2f, 1.4f, 0.25f, 1f),
                noiseScale: 3.6f, dissolve: 0.18f);
            AddMeshChild(layer2, "OuterFlameCone3D", m.FlameCone, outerConeMat,
                Vector3.zero, Quaternion.identity, new Vector3(1.12f, 1.12f, 1.05f));

            // Layer 3: Jato contínuo de partículas volumétricas de fogo para +Z
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material firePSMat = CreateVolumetricBillboardMat("MAT_VFX_FlamethrowerStream", s,
                new Color(3.0f, 0.85f, 0.12f, 0.88f), new Color(4.8f, 2.2f, 0.45f, 1f),
                noiseScale: 3.8f, dissolve: 0.16f, depthFade: 1.0f);
            AddForwardConeStreamPS(layer3, "FlameStreamPS", firePSMat, new Vector3(0f, 0f, -2.8f),
                coneAngle: 16f, rateOverTime: 55f, speedMin: 11f, speedMax: 16f,
                sizeMin: 0.65f, sizeMax: 2.2f,
                startColor: new Color(1.0f, 0.72f, 0.18f, 0.95f), endColor: new Color(0.85f, 0.12f, 0.02f, 0f));

            // Layer 4: Fumaça + Brasas + Luz
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            Material smokeMat = CreateVolumetricBillboardMat("MAT_VFX_FlameSmoke", s,
                new Color(0.22f, 0.18f, 0.17f, 0.55f), new Color(1.6f, 0.55f, 0.15f, 1f),
                noiseScale: 2.8f, dissolve: 0.26f, depthFade: 1.4f);
            AddForwardConeStreamPS(layer4, "FlameSmokePS", smokeMat, new Vector3(0f, 0.2f, -1.5f),
                coneAngle: 20f, rateOverTime: 18f, speedMin: 6f, speedMax: 10f,
                sizeMin: 1.1f, sizeMax: 2.6f,
                startColor: new Color(0.35f, 0.25f, 0.22f, 0.55f), endColor: new Color(0.12f, 0.10f, 0.10f, 0f));
            AddPointLight(layer4, "FlamethrowerLight", new Vector3(0f, 0.5f, 1.2f), new Color(1.0f, 0.48f, 0.10f), intensity: 12f, range: 14f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_LancaChamas.prefab");
        }

        private static GameObject BuildDiluvioPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_Diluvio");

            // Layer 1: Decalque Rúnico Aquático no solo
            Material decalMat = CreateRunicDecalMat("MAT_Runic_Diluvio", s,
                new Color(0.25f, 1.65f, 3.2f, 1f), new Color(0.75f, 2.8f, 4.0f, 1f), 0.7f, -1.2f, 2.8f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, 0.03f, 0f), Quaternion.identity, new Vector3(1.15f, 1f, 1.15f));

            // Layer 2: Core 3D — Superfície de Água Turbulenta + Domo de Torrente
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material waterPoolMat = CreateMoltenMagmaMat("MAT_Water_DiluvioPool", s,
                new Color(0.15f, 1.25f, 2.6f, 1f), new Color(0.85f, 2.4f, 3.5f, 1f),
                new Color(0.04f, 0.22f, 0.42f, 1f), bubbleAmp: 0.18f, bubbleSpeed: 3.2f, heightThreshold: 0.48f);
            AddMeshChild(layer2, "ChurningWaterBase3D", m.MagmaPool, waterPoolMat,
                new Vector3(0f, -0.45f, 0f), Quaternion.identity, new Vector3(1.65f, 0.8f, 1.65f));

            Material waterDomeMat = CreateVolumetricMeshMat("MAT_MeshVFX_DiluvioDome", s,
                new Color(0.25f, 1.35f, 2.8f, 0.55f), new Color(1.2f, 2.6f, 3.8f, 1f),
                noiseScale: 3.5f, dissolve: 0.20f);
            AddMeshChild(layer2, "WaterTorrentDome3D", m.DomeShell, waterDomeMat,
                Vector3.zero, Quaternion.identity, new Vector3(1.8f, 1.4f, 1.8f));

            // Layer 3: Gêiseres de água e chuva torrencial
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material mistMat = CreateVolumetricBillboardMat("MAT_VFX_AquaMist", s,
                new Color(0.55f, 1.45f, 2.6f, 0.72f), new Color(1.4f, 2.4f, 3.2f, 1f),
                noiseScale: 3.2f, dissolve: 0.22f, depthFade: 1.4f);
            AddRisingPlumePS(layer3, "AquaGeyserSurge", mistMat, new Vector3(0f, 0.4f, 0f),
                shapeRadius: 3.4f, rateOverTime: 38f, lifetimeMin: 0.9f, lifetimeMax: 1.7f,
                speedMin: 4.0f, speedMax: 8.5f, sizeMin: 0.85f, sizeMax: 2.1f,
                startColor: new Color(0.45f, 0.88f, 1.0f, 0.82f), endColor: new Color(0.85f, 0.97f, 1.0f, 0f),
                gravity: 1.4f);

            // Layer 4: Névoa + Gotas luminosas + Luz Ciano
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            AddSparkEmbersPS(layer4, "AquaDroplets", mistMat, new Vector3(0f, 2.5f, 0f),
                shapeRadius: 4.2f, rateOverTime: 45f, speedMin: 2.5f, speedMax: 6.0f,
                sizeMin: 0.14f, sizeMax: 0.34f, color: new Color(0.65f, 0.95f, 1.0f, 0.9f));
            AddPointLight(layer4, "DiluvioLight", new Vector3(0f, 2.4f, 0f), new Color(0.25f, 0.78f, 1.0f), intensity: 10f, range: 15f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_Diluvio.prefab");
        }

        private static GameObject BuildMuralhaPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_Muralha");

            // Layer 1: Decalque Rúnico na base do chão (BarrierBehavior posiciona entity em ground + 1.8m)
            Material decalMat = CreateRunicDecalMat("MAT_Runic_Muralha", s,
                new Color(2.4f, 1.45f, 0.32f, 1f), new Color(3.4f, 2.3f, 0.75f, 1f), 0.35f, -0.55f, 2.2f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, -1.72f, 0f), Quaternion.identity, new Vector3(0.85f, 1f, 0.55f));

            // Layer 2: Muralha Bastião 3D esculpida (5 monolitos com degrau + ranhuras rúnicas brilhantes)
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material bastionMat = CreateCrackedRockMat("MAT_Rock_BastionWall", s,
                new Color(0.36f, 0.28f, 0.21f, 1f), new Color(0.14f, 0.11f, 0.09f, 1f),
                new Color(2.8f, 1.65f, 0.35f, 1f), crackScale: 2.6f, crackWidth: 0.09f, pulseSpeed: 1.8f);
            AddMeshChild(layer2, "BastionWall3D", m.BastionWall, bastionMat,
                Vector3.zero, Quaternion.identity, Vector3.one);

            // Layer 3: Poeira erguendo da base + fragmentos de rocha
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material dustMat = CreateVolumetricBillboardMat("MAT_VFX_TerraDust", s,
                new Color(0.55f, 0.44f, 0.32f, 0.65f), new Color(1.4f, 1.05f, 0.55f, 1f),
                noiseScale: 3.0f, dissolve: 0.24f, depthFade: 1.4f);
            AddRisingPlumePS(layer3, "WallDustSurge", dustMat, new Vector3(0f, -1.4f, 0f),
                shapeRadius: 2.4f, rateOverTime: 22f, lifetimeMin: 1.0f, lifetimeMax: 1.9f,
                speedMin: 1.2f, speedMax: 3.2f, sizeMin: 0.9f, sizeMax: 2.0f,
                startColor: new Color(0.62f, 0.50f, 0.36f, 0.65f), endColor: new Color(0.45f, 0.38f, 0.30f, 0f),
                gravity: -0.05f);
            AddRockDebrisMeshPS(layer3, "WallRockChips3D", m.Asteroid, bastionMat, new Vector3(0f, -1.2f, 0f),
                shapeRadius: 2.2f, rateOverTime: 6f, speedMin: 2.5f, speedMax: 5.5f,
                sizeMin: 0.06f, sizeMax: 0.14f, gravity: 2.0f);

            // Layer 4: Partículas rúnicas âmbar + Luz quente
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            AddSparkEmbersPS(layer4, "RunicStoneSparks", dustMat, new Vector3(0f, 0.2f, 0f),
                shapeRadius: 2.6f, rateOverTime: 16f, speedMin: 0.8f, speedMax: 2.2f,
                sizeMin: 0.12f, sizeMax: 0.28f, color: new Color(1.0f, 0.78f, 0.30f, 1f));
            AddPointLight(layer4, "BastionLight", new Vector3(0f, 0.5f, 0.8f), new Color(1.0f, 0.72f, 0.28f), intensity: 7f, range: 11f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_Muralha.prefab");
        }

        private static GameObject BuildCorteSolarPrefab(MeshLibrary m, ShaderLibrary s)
        {
            GameObject root = new GameObject("VFX3D_CorteSolar");

            // Layer 1: Anel rúnico no ponto de origem do feixe cortante
            Material decalMat = CreateRunicDecalMat("MAT_Runic_CorteSolar", s,
                new Color(4.0f, 3.2f, 1.0f, 1f), new Color(5.2f, 4.8f, 2.8f, 1f), 3.0f, -4.5f, 6.0f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, 0f, -12f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.45f);

            // Layer 2: Lâmina de Energia 3D afiada (principal horizontal + aura vertical cruzada)
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material bladeMat = CreateEnergyBladeMat("MAT_Blade_CorteSolar", s,
                new Color(5.2f, 4.8f, 2.6f, 1f), new Color(3.6f, 1.85f, 0.20f, 1f),
                scrollX: 2.8f, scrollY: 4.5f, distort: 0.09f);
            AddMeshChild(layer2, "SolarBladePrimary3D", m.EnergyBlade, bladeMat,
                Vector3.zero, Quaternion.identity, new Vector3(1.25f, 1.0f, 1.15f));
            AddMeshChild(layer2, "SolarBladeCross3D", m.EnergyBlade, bladeMat,
                Vector3.zero, Quaternion.Euler(0f, 0f, 90f), new Vector3(0.55f, 0.65f, 1.15f));

            // Layer 3: Faíscas solares ao longo do feixe
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material sparkMat = CreateVolumetricBillboardMat("MAT_VFX_SolarSparks", s,
                new Color(4.0f, 3.2f, 1.0f, 0.95f), new Color(5.0f, 4.5f, 2.4f, 1f),
                noiseScale: 4.5f, dissolve: 0.14f, depthFade: 0.5f);
            AddSparkEmbersPS(layer3, "SolarSlashSparks", sparkMat, Vector3.zero,
                shapeRadius: 2.2f, rateOverTime: 60f, speedMin: 3.5f, speedMax: 9.0f,
                sizeMin: 0.18f, sizeMax: 0.48f, color: new Color(1.0f, 0.92f, 0.48f, 1f));

            // Layer 4: Halo luminoso + Point Light solar
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            AddPointLight(layer4, "SolarBladeLight", Vector3.zero, new Color(1.0f, 0.90f, 0.50f), intensity: 16f, range: 20f);

            return SavePrefab(root, $"{PrefabDir}/VFX3D_CorteSolar.prefab");
        }

        private static GameObject BuildMeteoroPrefab(MeshLibrary m, ShaderLibrary s, string prefabName,
            Color magmaColor, Color hotColor, Color rockColor)
        {
            GameObject root = new GameObject(prefabName);

            // Layer 1: Anel rúnico orbital ao redor do meteoro
            Material decalMat = CreateRunicDecalMat($"MAT_Runic_{prefabName}", s,
                magmaColor, hotColor, 1.6f, -2.4f, 4.0f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                Vector3.zero, Quaternion.Euler(35f, 0f, 20f), Vector3.one * 0.95f);

            // Layer 2: Asteroide 3D massivo com crateras + fissuras incandescentes + envelope de entrada atmosférica
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            Material rockMat = CreateCrackedRockMat($"MAT_Rock_{prefabName}", s,
                rockColor, rockColor * 0.35f, magmaColor * 1.25f, crackScale: 3.8f, crackWidth: 0.14f, pulseSpeed: 3.4f);
            AddMeshChild(layer2, "AsteroidBody3D", m.Asteroid, rockMat,
                Vector3.zero, Quaternion.identity, Vector3.one * 1.25f);

            Material wakeMat = CreateVolumetricMeshMat($"MAT_MeshVFX_{prefabName}Wake", s,
                new Color(magmaColor.r, magmaColor.g, magmaColor.b, 0.65f), hotColor,
                noiseScale: 3.5f, dissolve: 0.20f);
            AddMeshChild(layer2, "AtmosphericReentryCone3D", m.FlameCone, wakeMat,
                new Vector3(0f, 3.2f, 0f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(1.45f, 1.45f, 1.15f));

            // Layer 3: Fragmentos de rocha 3D orbitando + jato de fogo atmosférico
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            AddRockDebrisMeshPS(layer3, "OrbitingAsteroidChunks3D", m.Asteroid, rockMat, Vector3.zero,
                shapeRadius: 3.0f, rateOverTime: 16f, speedMin: 2.0f, speedMax: 5.5f,
                sizeMin: 0.10f, sizeMax: 0.26f, gravity: 0.15f);

            Material firePSMat = CreateVolumetricBillboardMat($"MAT_VFX_{prefabName}Fire", s,
                new Color(magmaColor.r, magmaColor.g, magmaColor.b, 0.90f), hotColor,
                noiseScale: 3.8f, dissolve: 0.16f, depthFade: 1.2f);
            AddRisingPlumePS(layer3, "MeteorFireWakePS", firePSMat, Vector3.zero,
                shapeRadius: 2.4f, rateOverTime: 48f, lifetimeMin: 0.9f, lifetimeMax: 1.8f,
                speedMin: 3.5f, speedMax: 8.0f, sizeMin: 1.4f, sizeMax: 3.2f,
                startColor: new Color(Mathf.Clamp01(hotColor.r), Mathf.Clamp01(hotColor.g), Mathf.Clamp01(hotColor.b), 0.95f),
                endColor: new Color(Mathf.Clamp01(magmaColor.r * 0.4f), Mathf.Clamp01(magmaColor.g * 0.2f), Mathf.Clamp01(magmaColor.b * 0.2f), 0f),
                gravity: -0.4f);

            // Layer 4: Fumaça espessa + Brasas + Luz intensa
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            Material smokeMat = CreateVolumetricBillboardMat($"MAT_VFX_{prefabName}Smoke", s,
                new Color(0.18f, 0.14f, 0.15f, 0.65f), magmaColor * 0.6f,
                noiseScale: 2.5f, dissolve: 0.25f, depthFade: 1.6f);
            AddRisingPlumePS(layer4, "MeteorSmokeTrail", smokeMat, new Vector3(0f, 1.5f, 0f),
                shapeRadius: 2.8f, rateOverTime: 22f, lifetimeMin: 1.8f, lifetimeMax: 3.2f,
                speedMin: 2.0f, speedMax: 4.5f, sizeMin: 2.2f, sizeMax: 4.4f,
                startColor: new Color(0.25f, 0.20f, 0.20f, 0.65f), endColor: new Color(0.10f, 0.08f, 0.09f, 0f),
                gravity: -0.2f);

            Color lightCol = new Color(Mathf.Clamp01(magmaColor.r * 0.5f), Mathf.Clamp01(magmaColor.g * 0.7f), Mathf.Clamp01(magmaColor.b * 0.7f));
            AddPointLight(layer4, "MeteorLight", Vector3.zero, lightCol, intensity: 20f, range: 26f);

            return SavePrefab(root, $"{PrefabDir}/{prefabName}.prefab");
        }

        private static GameObject BuildSingularityPrefab(MeshLibrary m, ShaderLibrary s, string prefabName, bool isWhiteHole)
        {
            GameObject root = new GameObject(prefabName);

            Color primary = isWhiteHole ? new Color(4.5f, 4.2f, 2.8f, 1f) : new Color(2.4f, 0.35f, 4.2f, 1f);
            Color accent = isWhiteHole ? new Color(1.6f, 3.8f, 4.6f, 1f) : new Color(0.95f, 0.15f, 2.8f, 1f);

            // Layer 1: Decalque Rúnico projetado no chão sob a singularidade (flutua a +3.2m)
            Material decalMat = CreateRunicDecalMat($"MAT_Runic_{prefabName}", s,
                primary, accent, isWhiteHole ? 1.8f : -1.8f, isWhiteHole ? -2.8f : 2.8f, 3.6f);
            AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                new Vector3(0f, -3.05f, 0f), Quaternion.identity, new Vector3(1.25f, 1f, 1.25f));

            // Layer 2: Esfera Central + 2 Toros de Acreção 3D Ondulados Inclinados
            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");

            Material coreMat;
            if (!isWhiteHole && s.SingularityCore != null)
            {
                coreMat = CreateOrLoadMat($"MAT_Core_{prefabName}", s.SingularityCore);
                if (coreMat.HasProperty("_RimColor")) coreMat.SetColor("_RimColor", primary);
                if (coreMat.HasProperty("_RimPower")) coreMat.SetFloat("_RimPower", 2.8f);
                EditorUtility.SetDirty(coreMat);
            }
            else
            {
                coreMat = CreateMoltenMagmaMat($"MAT_Core_{prefabName}", s,
                    isWhiteHole ? new Color(4.8f, 4.6f, 3.8f, 1f) : new Color(0.02f, 0.0f, 0.05f, 1f),
                    primary,
                    isWhiteHole ? new Color(3.2f, 3.5f, 4.0f, 1f) : new Color(0.0f, 0.0f, 0.0f, 1f),
                    bubbleAmp: 0.08f, bubbleSpeed: 3.0f, heightThreshold: isWhiteHole ? 0.05f : 0.92f);
            }

            // Esfera de horizonte de eventos (preserva nome SingularityCore)
            GameObject sphereCore = AddMeshChild(layer2, "SingularityCore", GetBuiltinSphereMesh(), coreMat,
                Vector3.zero, Quaternion.identity, Vector3.one * 2.4f);

            Material torusMat1 = CreateEnergyBladeMat($"MAT_Torus1_{prefabName}", s,
                primary, accent, scrollX: 3.2f, scrollY: 1.5f, distort: 0.10f);
            AddMeshChild(layer2, "AccretionTorusMain3D", m.AccretionTorus, torusMat1,
                Vector3.zero, Quaternion.Euler(18f, 0f, -12f), Vector3.one * 1.15f);

            Material torusMat2 = CreateEnergyBladeMat($"MAT_Torus2_{prefabName}", s,
                accent, primary, scrollX: -2.4f, scrollY: 2.2f, distort: 0.14f);
            AddMeshChild(layer2, "AccretionTorusCross3D", m.AccretionTorus, torusMat2,
                Vector3.zero, Quaternion.Euler(-38f, 45f, 22f), Vector3.one * 0.92f);

            // Layer 3: Fluxo gravitacional de partículas (sucção para Buraco Negro, repulsão para Buraco Branco)
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            Material streamMat = CreateVolumetricBillboardMat($"MAT_VFX_{prefabName}Stream", s,
                new Color(primary.r * 0.6f, primary.g * 0.6f, primary.b * 0.6f, 0.85f), accent,
                noiseScale: 3.8f, dissolve: 0.18f, depthFade: 1.0f);
            AddRadialGravityPS(layer3, isWhiteHole ? "RepulsionWavePS" : "GravitySuctionPS", streamMat,
                shapeRadius: isWhiteHole ? 1.5f : 5.5f,
                radialSpeed: isWhiteHole ? 9.5f : -7.5f,
                orbitalSpeed: isWhiteHole ? -2.2f : 3.5f,
                rateOverTime: 55f,
                color: isWhiteHole ? new Color(0.95f, 0.98f, 1.0f, 0.95f) : new Color(0.75f, 0.25f, 1.0f, 0.92f));

            // Layer 4: Halo atmosférico + Point Light
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");
            Color lightCol = isWhiteHole ? new Color(0.92f, 0.96f, 1.0f) : new Color(0.62f, 0.20f, 1.0f);
            AddPointLight(layer4, "SingularityLight", Vector3.zero, lightCol, intensity: isWhiteHole ? 18f : 14f, range: 22f);

            return SavePrefab(root, $"{PrefabDir}/{prefabName}.prefab");
        }

        // ==================== 3. MATRIZ COMPLETA (7 ELEMENTOS × 9 ARQUÉTIPOS = 63 PREFABS 3D) ====================

        private static GameObject BuildElementArchetypePrefab(ElementType elem, SpellArchetype arch, ElementPalette pal, MeshLibrary m, ShaderLibrary s)
        {
            string key = $"{elem}_{arch}";
            GameObject root = new GameObject($"VFX3D_{key}");

            Color hdrMain = pal.Main * 2.4f; hdrMain.a = 1f;
            Color hdrAccent = pal.Accent * 3.2f; hdrAccent.a = 1f;

            Material decalMat = CreateRunicDecalMat($"MAT_Runic_{elem}", s, hdrMain, hdrAccent, 0.9f, -1.4f, 3.0f);
            Material rockMat = CreateCrackedRockMat($"MAT_Rock_{elem}", s, pal.DarkRock, pal.DarkRock * 0.45f, hdrMain, 3.2f, 0.11f, 2.4f);
            Material bladeMat = CreateEnergyBladeMat($"MAT_Blade_{elem}", s, hdrAccent, hdrMain, 2.4f, 1.6f, 0.09f);
            Material meshVfxMat = CreateVolumetricMeshMat($"MAT_MeshVFX_{elem}", s,
                new Color(pal.Main.r * 1.5f, pal.Main.g * 1.5f, pal.Main.b * 1.5f, 0.68f), hdrAccent, 3.6f, 0.18f);
            Material psMat = CreateVolumetricBillboardMat($"MAT_VFX_{elem}", s,
                new Color(pal.Main.r * 1.6f, pal.Main.g * 1.6f, pal.Main.b * 1.6f, 0.85f), hdrAccent, 3.8f, 0.18f, 1.1f);

            GameObject layer2 = CreateGroup(root, "Layer2_CoreMesh3D");
            GameObject layer3 = CreateGroup(root, "Layer3_DynamicParticles");
            GameObject layer4 = CreateGroup(root, "Layer4_AtmosphereAndLight");

            switch (arch)
            {
                case SpellArchetype.Projectile:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0f, -0.45f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.18f);
                    AddMeshChild(layer2, "DrillProjectile3D", m.DrillProjectile, elem == ElementType.Terra ? rockMat : bladeMat,
                        Vector3.zero, Quaternion.identity, Vector3.one * 0.72f);
                    AddMeshChild(layer2, "WakeCone3D", m.FlameCone, meshVfxMat,
                        new Vector3(0f, 0f, -0.7f), Quaternion.Euler(0f, 180f, 0f), Vector3.one * 0.26f);
                    AddTrailStreamPS(layer3, "ProjectileTrailPS", psMat, Vector3.zero, 0.28f, 34f, 1.5f, 3.8f, 0.35f, 0.95f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f));
                    AddPointLight(layer4, "SpellLight", Vector3.zero, pal.Main, 7f, 9f);
                    break;

                case SpellArchetype.Beam:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0f, -12f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.42f);
                    AddMeshChild(layer2, "EnergyBlade3D", m.EnergyBlade, bladeMat,
                        Vector3.zero, Quaternion.identity, new Vector3(1.1f, 0.9f, 1.15f));
                    AddMeshChild(layer2, "BeamSheath3D", m.FlameCone, meshVfxMat,
                        new Vector3(0f, 0f, -4f), Quaternion.identity, new Vector3(0.65f, 0.65f, 2.2f));
                    AddSparkEmbersPS(layer3, "BeamSparksPS", psMat, Vector3.zero, 1.8f, 45f, 2.5f, 7.0f, 0.16f, 0.42f, pal.Accent);
                    AddPointLight(layer4, "SpellLight", Vector3.zero, pal.Main, 12f, 16f);
                    break;

                case SpellArchetype.AreaGround:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.03f, 0f), Quaternion.identity, Vector3.one * 1.05f);
                    if (elem == ElementType.Terra || elem == ElementType.Ignis || elem == ElementType.Gravis)
                    {
                        AddMeshChild(layer2, "AreaCrater3D", m.VolcanoCrater, rockMat,
                            Vector3.zero, Quaternion.identity, new Vector3(0.88f, 0.72f, 0.88f));
                        Material poolMat = CreateMoltenMagmaMat($"MAT_Pool_{elem}", s, hdrMain, hdrAccent, pal.DarkRock, 0.16f, 2.6f, 0.44f);
                        AddMeshChild(layer2, "AreaCorePool3D", m.MagmaPool, poolMat,
                            new Vector3(0f, -0.15f, 0f), Quaternion.identity, new Vector3(0.92f, 0.9f, 0.92f));
                    }
                    else
                    {
                        AddMeshChild(layer2, "AreaDomeShell3D", m.DomeShell, meshVfxMat,
                            Vector3.zero, Quaternion.identity, new Vector3(1.55f, 0.95f, 1.55f));
                        AddMeshChild(layer2, "AreaTorusRing3D", m.AccretionTorus, bladeMat,
                            new Vector3(0f, 0.45f, 0f), Quaternion.identity, new Vector3(1.25f, 0.75f, 1.25f));
                    }
                    AddRisingPlumePS(layer3, "AreaPlumePS", psMat, new Vector3(0f, 0.4f, 0f),
                        2.6f, 30f, 1.0f, 2.0f, 2.5f, 5.5f, 0.8f, 1.9f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f), -0.15f);
                    AddSparkEmbersPS(layer4, "AreaAtmosphereSparks", psMat, new Vector3(0f, 1.2f, 0f), 3.4f, 24f, 1.2f, 3.8f, 0.14f, 0.32f, pal.Accent);
                    AddPointLight(layer4, "SpellLight", new Vector3(0f, 2.0f, 0f), pal.Main, 11f, 14f);
                    break;

                case SpellArchetype.Barrier:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, -1.72f, 0f), Quaternion.identity, new Vector3(0.85f, 1f, 0.55f));
                    AddMeshChild(layer2, "BastionWall3D", m.BastionWall,
                        (elem == ElementType.Terra || elem == ElementType.Ignis || elem == ElementType.Umbra) ? rockMat : meshVfxMat,
                        Vector3.zero, Quaternion.identity, Vector3.one);
                    AddRisingPlumePS(layer3, "BarrierAuraPS", psMat, new Vector3(0f, -1.2f, 0f),
                        2.2f, 22f, 0.9f, 1.7f, 1.5f, 3.8f, 0.65f, 1.45f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f), -0.1f);
                    AddPointLight(layer4, "SpellLight", new Vector3(0f, 0.4f, 0.7f), pal.Main, 8f, 11f);
                    break;

                case SpellArchetype.Singularity:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, -3.05f, 0f), Quaternion.identity, Vector3.one * 1.15f);
                    AddMeshChild(layer2, "SingularityCore", GetBuiltinSphereMesh(),
                        (elem == ElementType.Gravis || elem == ElementType.Umbra) && s.SingularityCore != null ? CreateSingularityCoreMat(elem, s, hdrMain) : rockMat,
                        Vector3.zero, Quaternion.identity, Vector3.one * 2.0f);
                    AddMeshChild(layer2, "AccretionTorus3D", m.AccretionTorus, bladeMat,
                        Vector3.zero, Quaternion.Euler(20f, 0f, -10f), Vector3.one * 1.05f);
                    AddRadialGravityPS(layer3, "GravitySwirlPS", psMat, 4.6f, -6.0f, 3.2f, 44f, pal.Accent);
                    AddPointLight(layer4, "SpellLight", Vector3.zero, pal.Main, 13f, 18f);
                    break;

                case SpellArchetype.DashMovement:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.08f, 0f), Quaternion.identity, Vector3.one * 0.45f);
                    AddMeshChild(layer2, "DashCone3D", m.FlameCone, meshVfxMat,
                        new Vector3(0f, 0.9f, -0.4f), Quaternion.Euler(0f, 180f, 0f), Vector3.one * 0.42f);
                    AddTrailStreamPS(layer3, "DashSlipstreamPS", psMat, new Vector3(0f, 0.9f, 0f), 0.55f, 45f, 2.0f, 5.0f, 0.4f, 1.1f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f));
                    AddPointLight(layer4, "SpellLight", new Vector3(0f, 1.0f, 0f), pal.Main, 8f, 10f);
                    break;

                case SpellArchetype.SelfBuff:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.05f, 0f), Quaternion.identity, Vector3.one * 0.52f);
                    AddMeshChild(layer2, "BuffDome3D", m.DomeShell, meshVfxMat,
                        Vector3.zero, Quaternion.identity, new Vector3(0.68f, 0.92f, 0.68f));
                    AddMeshChild(layer2, "BuffOrbitRing3D", m.AccretionTorus, bladeMat,
                        new Vector3(0f, 1.05f, 0f), Quaternion.Euler(12f, 0f, 8f), Vector3.one * 0.52f);
                    AddSparkEmbersPS(layer3, "BuffSparksPS", psMat, new Vector3(0f, 1.0f, 0f), 1.3f, 28f, 1.2f, 3.0f, 0.12f, 0.30f, pal.Accent);
                    AddPointLight(layer4, "SpellLight", new Vector3(0f, 1.3f, 0f), pal.Main, 8f, 10f);
                    break;

                case SpellArchetype.Summon:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.05f, 0f), Quaternion.identity, Vector3.one * 0.62f);
                    AddMeshChild(layer2, "SummonGolemCore3D", m.Asteroid, rockMat,
                        new Vector3(0f, 1.6f, 0f), Quaternion.identity, Vector3.one * 0.42f);
                    AddMeshChild(layer2, "SummonHalo3D", m.AccretionTorus, bladeMat,
                        new Vector3(0f, 1.6f, 0f), Quaternion.Euler(22f, 0f, 0f), Vector3.one * 0.58f);
                    AddRisingPlumePS(layer3, "SummonEnergyPS", psMat, new Vector3(0f, 1.1f, 0f),
                        1.1f, 24f, 0.8f, 1.5f, 1.5f, 3.8f, 0.45f, 1.1f, pal.Accent, new Color(pal.Main.r, pal.Main.g, pal.Main.b, 0f), -0.15f);
                    AddPointLight(layer4, "SpellLight", new Vector3(0f, 1.8f, 0f), pal.Main, 10f, 12f);
                    break;

                case SpellArchetype.Nova:
                default:
                    AddMeshChild(root, "Layer1_GroundRunes", m.GroundDecal, decalMat,
                        new Vector3(0f, 0.04f, 0f), Quaternion.identity, Vector3.one * 1.18f);
                    AddMeshChild(layer2, "NovaDome3D", m.DomeShell, meshVfxMat,
                        Vector3.zero, Quaternion.identity, new Vector3(1.65f, 1.35f, 1.65f));
                    AddMeshChild(layer2, "NovaShockwaveRing3D", m.AccretionTorus, bladeMat,
                        new Vector3(0f, 0.55f, 0f), Quaternion.identity, new Vector3(1.45f, 0.95f, 1.45f));
                    AddRadialGravityPS(layer3, "NovaBurstPS", psMat, 1.4f, 11.0f, 1.2f, 52f, pal.Accent);
                    AddPointLight(layer4, "SpellLight", new Vector3(0f, 1.8f, 0f), pal.Main, 15f, 18f);
                    break;
            }

            return SavePrefab(root, $"{PrefabDir}/VFX3D_{key}.prefab");
        }

        // ==================== PERSISTÊNCIA DE MALHAS E MATERIAIS ====================

        private static MeshLibrary BuildAndPersistMeshes()
        {
            return new MeshLibrary
            {
                VolcanoCrater   = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateVolcanoCraterMesh(), $"{MeshDir}/Mesh_VolcanoCrater3D.asset"),
                MagmaPool       = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateMagmaPoolDiskMesh(), $"{MeshDir}/Mesh_MagmaPoolDisk3D.asset"),
                Asteroid        = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateAsteroidMesh(), $"{MeshDir}/Mesh_AsteroidMeteor3D.asset"),
                DrillProjectile = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateDrillProjectileMesh(), $"{MeshDir}/Mesh_DrillProjectile3D.asset"),
                BastionWall     = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateBastionWallMesh(), $"{MeshDir}/Mesh_BastionWall3D.asset"),
                AccretionTorus  = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateAccretionTorusMesh(), $"{MeshDir}/Mesh_AccretionTorus3D.asset"),
                EnergyBlade     = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateEnergyBladeMesh(), $"{MeshDir}/Mesh_EnergyBlade3D.asset"),
                FlameCone       = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateConcentricFlameConeMesh(), $"{MeshDir}/Mesh_FlameCone3D.asset"),
                DomeShell       = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateDomeShellMesh(), $"{MeshDir}/Mesh_DomeShell3D.asset"),
                GroundDecal        = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateGroundDecalQuadMesh(), $"{MeshDir}/Mesh_RunicGroundDecal.asset"),
                TornadoFunnel      = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateTornadoFunnelMesh(), $"{MeshDir}/Mesh_TornadoFunnel3D.asset"),
                HydroJetStream     = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateHydroJetStreamMesh(), $"{MeshDir}/Mesh_HydroJetStream3D.asset"),
                SkyPillar          = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateSkyPillarMesh(), $"{MeshDir}/Mesh_SkyPillar3D.asset"),
                TidalWave          = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateTidalWaveMesh(), $"{MeshDir}/Mesh_TidalWave3D.asset"),
                CrystalSpikesCrown = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateCrystalSpikesCrownMesh(), $"{MeshDir}/Mesh_CrystalSpikesCrown3D.asset"),
                CrescentSlash      = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateCrescentSlashMesh(), $"{MeshDir}/Mesh_CrescentSlash3D.asset"),
                LightningBolt      = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateLightningBoltMesh(), $"{MeshDir}/Mesh_LightningBolt3D.asset"),
                AbyssClaw          = SaveOrReplaceMesh(ProceduralSpellMeshBuilder.CreateAbyssClawMesh(), $"{MeshDir}/Mesh_AbyssClaw3D.asset"),
            };
        }

        private static Mesh SaveOrReplaceMesh(Mesh freshMesh, string assetPath)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(freshMesh, existing);
                Object.DestroyImmediate(freshMesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(freshMesh, assetPath);
            return freshMesh;
        }

        private static ShaderLibrary LoadShaders()
        {
            Shader fallback = Shader.Find("Universal Render Pipeline/Unlit");
            return new ShaderLibrary
            {
                MoltenMagma     = Shader.Find("MagicWorld/CuratedVFX/SG_MoltenMagma") ?? fallback,
                VolumetricVFX   = Shader.Find("MagicWorld/CuratedVFX/SG_VolumetricStylizedVFX") ?? fallback,
                RunicDecal      = Shader.Find("MagicWorld/CuratedVFX/SG_RunicGroundDecal") ?? fallback,
                EnergyBlade     = Shader.Find("MagicWorld/CuratedVFX/SG_EnergyBlade") ?? fallback,
                CrackedRock     = Shader.Find("MagicWorld/CuratedVFX/SG_CrackedEmissiveRock") ?? fallback,
                SingularityCore = Shader.Find("Custom/MagicWorld/SingularityCore"),
            };
        }

        private static Material CreateOrLoadMat(string matName, Shader shader)
        {
            string path = $"{MatDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = matName };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static Material CreateMoltenMagmaMat(string name, ShaderLibrary s, Color magma, Color hot, Color rock, float bubbleAmp, float bubbleSpeed, float heightThreshold)
        {
            Material m = CreateOrLoadMat(name, s.MoltenMagma);
            m.SetColor("_MagmaColor", magma);
            m.SetColor("_HotCoreColor", hot);
            m.SetColor("_RockColor", rock);
            m.SetFloat("_BubbleAmp", bubbleAmp);
            m.SetFloat("_BubbleSpeed", bubbleSpeed);
            m.SetFloat("_HeightThreshold", heightThreshold);
            m.SetFloat("_NoiseScale", 4.5f);
            m.SetFloat("_FresnelPower", 2.4f);
            m.SetFloat("_PulseSpeed", 2.8f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateCrackedRockMat(string name, ShaderLibrary s, Color rock, Color shadow, Color crack, float crackScale, float crackWidth, float pulseSpeed)
        {
            Material m = CreateOrLoadMat(name, s.CrackedRock);
            m.SetColor("_RockColor", rock);
            m.SetColor("_ShadowColor", shadow);
            m.SetColor("_CrackColor", crack);
            m.SetFloat("_CrackScale", crackScale);
            m.SetFloat("_CrackWidth", crackWidth);
            m.SetFloat("_PulseSpeed", pulseSpeed);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateRunicDecalMat(string name, ShaderLibrary s, Color main, Color accent, float outerRot, float innerRot, float pulseSpeed)
        {
            Material m = CreateOrLoadMat(name, s.RunicDecal);
            m.SetColor("_MainColor", main);
            m.SetColor("_AccentColor", accent);
            m.SetFloat("_OuterRotSpeed", outerRot);
            m.SetFloat("_InnerRotSpeed", innerRot);
            m.SetFloat("_PulseSpeed", pulseSpeed);
            m.SetFloat("_Alpha", 0.92f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateEnergyBladeMat(string name, ShaderLibrary s, Color core, Color edge, float scrollX, float scrollY, float distort)
        {
            Material m = CreateOrLoadMat(name, s.EnergyBlade);
            m.SetColor("_CoreColor", core);
            m.SetColor("_EdgeColor", edge);
            m.SetVector("_ScrollSpeed", new Vector4(scrollX, scrollY, 0f, 0f));
            m.SetFloat("_DistortStrength", distort);
            m.SetFloat("_FresnelPower", 2.0f);
            m.SetFloat("_DissolveEdge", 0.10f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateVolumetricBillboardMat(string name, ShaderLibrary s, Color baseCol, Color rimCol, float noiseScale, float dissolve, float depthFade)
        {
            Material m = CreateOrLoadMat(name, s.VolumetricVFX);
            m.SetColor("_BaseColor", baseCol);
            m.SetColor("_RimColor", rimCol);
            m.SetFloat("_NoiseScale", noiseScale);
            m.SetVector("_ScrollSpeed", new Vector4(0.28f, 0.72f, 0f, 0f));
            m.SetFloat("_DissolveAmount", dissolve);
            m.SetFloat("_DepthFadeDistance", depthFade);
            m.SetFloat("_RimPower", 2.2f);
            m.SetFloat("_UseRadialMask", 1.0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateVolumetricMeshMat(string name, ShaderLibrary s, Color baseCol, Color rimCol, float noiseScale, float dissolve)
        {
            Material m = CreateOrLoadMat(name, s.VolumetricVFX);
            m.SetColor("_BaseColor", baseCol);
            m.SetColor("_RimColor", rimCol);
            m.SetFloat("_NoiseScale", noiseScale);
            m.SetVector("_ScrollSpeed", new Vector4(0.45f, 1.35f, 0f, 0f));
            m.SetFloat("_DissolveAmount", dissolve);
            m.SetFloat("_DepthFadeDistance", 1.15f);
            m.SetFloat("_RimPower", 2.0f);
            m.SetFloat("_UseRadialMask", 0.0f); // Fade axial para malhas 3D (cones/domos)
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateSingularityCoreMat(ElementType elem, ShaderLibrary s, Color rimColor)
        {
            Material m = CreateOrLoadMat($"MAT_SingularityCore_{elem}", s.SingularityCore);
            if (m.HasProperty("_RimColor")) m.SetColor("_RimColor", rimColor);
            if (m.HasProperty("_RimPower")) m.SetFloat("_RimPower", 2.8f);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ==================== HELPERS DE HIERARQUIA E PARTÍCULAS ====================

        private static GameObject CreateGroup(GameObject parent, string name)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent.transform, false);
            return g;
        }

        private static GameObject AddMeshChild(GameObject parent, string name, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static void AddPointLight(GameObject parent, string name, Vector3 localPos, Color color, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private static void AddRisingPlumePS(GameObject parent, string name, Material mat, Vector3 localPos,
            float shapeRadius, float rateOverTime, float lifetimeMin, float lifetimeMax,
            float speedMin, float speedMax, float sizeMin, float sizeMax,
            Color startColor, Color endColor, float gravity)
        {
            GameObject go = CreateGroup(parent, name);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // Emite para +Y

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetimeMin, lifetimeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravity;
            main.maxParticles = 140;

            var em = ps.emission;
            em.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = shapeRadius;
            shape.angle = 14f;

            ConfigureColorAndSizeFade(ps, startColor, endColor, 0.55f, 1.45f);
            ConfigureRenderer(ps, mat, ParticleSystemRenderMode.Billboard, null);
        }

        private static void AddForwardConeStreamPS(GameObject parent, string name, Material mat, Vector3 localPos,
            float coneAngle, float rateOverTime, float speedMin, float speedMax, float sizeMin, float sizeMax,
            Color startColor, Color endColor)
        {
            GameObject go = CreateGroup(parent, name);
            go.transform.localPosition = localPos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.82f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = 160;

            var em = ps.emission;
            em.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = 0.25f;
            shape.angle = coneAngle;

            ConfigureColorAndSizeFade(ps, startColor, endColor, 0.35f, 1.55f);
            ConfigureRenderer(ps, mat, ParticleSystemRenderMode.Billboard, null);
        }

        private static void AddTrailStreamPS(GameObject parent, string name, Material mat, Vector3 localPos,
            float shapeRadius, float rateOverTime, float speedMin, float speedMax, float sizeMin, float sizeMax,
            Color startColor, Color endColor)
        {
            GameObject go = CreateGroup(parent, name);
            go.transform.localPosition = localPos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.maxParticles = 120;

            var em = ps.emission;
            em.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = shapeRadius;

            ConfigureColorAndSizeFade(ps, startColor, endColor, 0.9f, 0.15f);
            ConfigureRenderer(ps, mat, ParticleSystemRenderMode.Billboard, null);
        }

        private static void AddRockDebrisMeshPS(GameObject parent, string name, Mesh rockMesh, Material rockMat, Vector3 localPos,
            float shapeRadius, float rateOverTime, float speedMin, float speedMax, float sizeMin, float sizeMax, float gravity)
        {
            GameObject go = CreateGroup(parent, name);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravity;
            main.maxParticles = 45;

            var em = ps.emission;
            em.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = shapeRadius;
            shape.angle = 36f;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.x = new ParticleSystem.MinMaxCurve(-3.5f, 3.5f);
            rot.y = new ParticleSystem.MinMaxCurve(-3.5f, 3.5f);

            ConfigureRenderer(ps, rockMat, ParticleSystemRenderMode.Mesh, rockMesh);
        }

        private static void AddSparkEmbersPS(GameObject parent, string name, Material mat, Vector3 localPos,
            float shapeRadius, float rateOverTime, float speedMin, float speedMax, float sizeMin, float sizeMax, Color color)
        {
            GameObject go = CreateGroup(parent, name);
            go.transform.localPosition = localPos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.gravityModifier = -0.25f;
            main.maxParticles = 120;

            var em = ps.emission;
            em.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = shapeRadius;

            ConfigureColorAndSizeFade(ps, color, new Color(color.r, color.g, color.b, 0f), 1.0f, 0.1f);
            ConfigureRenderer(ps, mat, ParticleSystemRenderMode.Billboard, null);
        }

        private static void AddRadialGravityPS(GameObject parent, string name, Material mat,
            float shapeRadius, float radialSpeed, float orbitalSpeed, float rateOverTime, Color color)
        {
            GameObject go = CreateGroup(parent, name);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
            main.startSpeed = 0.2f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.72f);
            main.maxParticles = 150;

            var em = ps.emission;
            em.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = shapeRadius;
            shape.radiusThickness = 0.35f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.radial = radialSpeed;
            vel.orbitalY = orbitalSpeed;

            ConfigureColorAndSizeFade(ps, color, new Color(color.r, color.g, color.b, 0f), 0.7f, 0.2f);
            ConfigureRenderer(ps, mat, ParticleSystemRenderMode.Billboard, null);
        }

        private static void ConfigureColorAndSizeFade(ParticleSystem ps, Color startCol, Color endCol, float sizeStart, float sizeEnd)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(startCol.a, 0.18f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, sizeStart, 1f, sizeEnd));
        }

        private static void ConfigureRenderer(ParticleSystem ps, Material mat, ParticleSystemRenderMode mode, Mesh mesh)
        {
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = mode;
            pr.sharedMaterial = mat;
            if (mode == ParticleSystemRenderMode.Mesh && mesh != null)
                pr.mesh = mesh;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static Mesh GetBuiltinSphereMesh()
        {
            return Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        }

        private static GameObject SavePrefab(GameObject tempRoot, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(tempRoot, path);
            Object.DestroyImmediate(tempRoot);
            return prefab;
        }

        private static Dictionary<ElementType, ElementPalette> BuildPalettes()
        {
            return new Dictionary<ElementType, ElementPalette>
            {
                [ElementType.Ignis]  = new ElementPalette { Main = new Color(1.00f, 0.36f, 0.08f, 1f), Accent = new Color(1.00f, 0.82f, 0.25f, 1f), DarkRock = new Color(0.20f, 0.12f, 0.10f, 1f), Smoke = new Color(0.26f, 0.20f, 0.19f, 0.65f) },
                [ElementType.Aqua]   = new ElementPalette { Main = new Color(0.14f, 0.65f, 1.00f, 1f), Accent = new Color(0.68f, 0.96f, 1.00f, 1f), DarkRock = new Color(0.10f, 0.24f, 0.36f, 1f), Smoke = new Color(0.75f, 0.92f, 1.00f, 0.60f) },
                [ElementType.Terra]  = new ElementPalette { Main = new Color(0.82f, 0.56f, 0.22f, 1f), Accent = new Color(1.00f, 0.82f, 0.42f, 1f), DarkRock = new Color(0.32f, 0.25f, 0.18f, 1f), Smoke = new Color(0.55f, 0.46f, 0.34f, 0.65f) },
                [ElementType.Ventus] = new ElementPalette { Main = new Color(0.45f, 0.96f, 0.78f, 1f), Accent = new Color(0.88f, 1.00f, 0.95f, 1f), DarkRock = new Color(0.18f, 0.36f, 0.32f, 1f), Smoke = new Color(0.82f, 0.98f, 0.94f, 0.55f) },
                [ElementType.Gravis] = new ElementPalette { Main = new Color(0.58f, 0.22f, 0.98f, 1f), Accent = new Color(0.92f, 0.58f, 1.00f, 1f), DarkRock = new Color(0.14f, 0.08f, 0.22f, 1f), Smoke = new Color(0.24f, 0.12f, 0.36f, 0.65f) },
                [ElementType.Lux]    = new ElementPalette { Main = new Color(1.00f, 0.88f, 0.32f, 1f), Accent = new Color(1.00f, 0.98f, 0.82f, 1f), DarkRock = new Color(0.38f, 0.34f, 0.22f, 1f), Smoke = new Color(1.00f, 0.96f, 0.76f, 0.60f) },
                [ElementType.Umbra]  = new ElementPalette { Main = new Color(0.52f, 0.12f, 0.78f, 1f), Accent = new Color(0.90f, 0.35f, 1.00f, 1f), DarkRock = new Color(0.08f, 0.06f, 0.12f, 1f), Smoke = new Color(0.12f, 0.08f, 0.18f, 0.72f) },
            };
        }

        private static void EnsureFolders()
        {
            string[] folders = { MeshDir, MatDir, PrefabDir };
            for (int i = 0; i < folders.Length; i++)
            {
                if (!Directory.Exists(folders[i]))
                    Directory.CreateDirectory(folders[i]);
            }
            AssetDatabase.Refresh();
        }
    }
}
