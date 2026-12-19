#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Magic.Curated.Infrastructure;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Editor Tool oficial: gera o catálogo completo de 189 Magias Curadas (63 combinações × 3),
    /// os 9 Prefabs geométricos base por arquétipo + placeholders dedicados das 8 magias de validação,
    /// a SpellClashRecipe (Buraco Negro vs Buraco Branco) e vincula tudo ao CuratedSpellCatalog.
    /// </summary>
    public static class FullSpellCatalogGenerator
    {
        private const string SpellsDir = "Assets/_Project/ScriptableObjects/CuratedSpells";
        private const string CatalogDir = "Assets/_Project/Resources/Magic";
        private const string PrefabsDir = "Assets/_Project/Prefabs/CuratedSpells";
        private const string MaterialsDir = "Assets/_Project/Materials/CuratedSpells";

        private struct SpellSpec
        {
            public string Name;
            public ElementType[] Elements;
            public SpellArchetype Archetype;
            public SpellInteractionTag Tags;
            public float Damage;
            public float Cooldown;
            public float Duration;
            public float Range;
            public float Speed;
            public float Radius;
            public float Force;
            public string[] ExtraAliases;

            public SpellSpec(string name, ElementType[] elems, SpellArchetype arch, SpellInteractionTag tags,
                float dmg = 22f, float cd = 1.5f, float dur = 4.5f, float range = 26f, float speed = 22f, float radius = 3.0f, float force = 14f, params string[] extraAliases)
            {
                Name = name;
                Elements = elems;
                Archetype = arch;
                Tags = tags;
                Damage = dmg;
                Cooldown = cd;
                Duration = dur;
                Range = range;
                Speed = speed;
                Radius = radius;
                Force = force;
                ExtraAliases = extraAliases;
            }
        }

        [MenuItem("MagicWorld/Setup/Generate Full Spell Catalog")]
        public static void GenerateFullSpellCatalog()
        {
            EnsureDir(SpellsDir);
            EnsureDir(CatalogDir);
            EnsureDir(PrefabsDir);
            EnsureDir(MaterialsDir);

            // 1. Materiais base simples URP
            Material matSolid = CreateBaseMaterial("MAT_Curated_Solid", Color.white, transparent: false);
            Material matTrans = CreateBaseMaterial("MAT_Curated_Transparent", new Color(1f, 1f, 1f, 0.52f), transparent: true);
            Material matBlack = CreateBaseMaterial("MAT_Curated_SingularityBlack", new Color(0.02f, 0.02f, 0.03f, 1f), transparent: false);
            Material matPurple = CreateBaseMaterial("MAT_Curated_PurpleDisk", new Color(0.58f, 0.16f, 0.95f, 0.78f), transparent: true);

            // 2. 9 Prefabs geométricos base (1 por SpellArchetype)
            Dictionary<SpellArchetype, GameObject> archPrefabs = new Dictionary<SpellArchetype, GameObject>
            {
                [SpellArchetype.Projectile]   = CreatePrimitivePrefab("PF_Arch_Projectile", PrimitiveType.Sphere, new Vector3(1.1f, 1.1f, 1.1f), Vector3.zero, matSolid),
                [SpellArchetype.Beam]         = CreatePrimitivePrefab("PF_Arch_Beam", PrimitiveType.Cylinder, new Vector3(0.45f, 13.0f, 0.45f), new Vector3(90f, 0f, 0f), matSolid),
                [SpellArchetype.AreaGround]   = CreatePrimitivePrefab("PF_Arch_AreaGround", PrimitiveType.Cylinder, new Vector3(7.0f, 2.2f, 7.0f), Vector3.zero, matTrans, new Vector3(0f, 2.2f, 0f)),
                [SpellArchetype.Barrier]      = CreatePrimitivePrefab("PF_Arch_Barrier", PrimitiveType.Cube, new Vector3(5.0f, 3.0f, 1.0f), Vector3.zero, matSolid),
                [SpellArchetype.Singularity]  = CreateSingularityPrefab("PF_Arch_Singularity", matBlack, matPurple),
                [SpellArchetype.DashMovement] = CreatePrimitivePrefab("PF_Arch_DashMovement", PrimitiveType.Capsule, new Vector3(1.1f, 1.1f, 1.1f), new Vector3(90f, 0f, 0f), matTrans),
                [SpellArchetype.SelfBuff]     = CreatePrimitivePrefab("PF_Arch_SelfBuff", PrimitiveType.Sphere, new Vector3(2.4f, 2.4f, 2.4f), Vector3.zero, matTrans),
                [SpellArchetype.Summon]       = CreatePrimitivePrefab("PF_Arch_Summon", PrimitiveType.Capsule, new Vector3(1.6f, 2.2f, 1.6f), Vector3.zero, matSolid, new Vector3(0f, 1.1f, 0f)),
                [SpellArchetype.Nova]         = CreatePrimitivePrefab("PF_Arch_Nova", PrimitiveType.Sphere, new Vector3(1.5f, 1.5f, 1.5f), Vector3.zero, matTrans)
            };

            // Placeholders dedicados para destaque das 8 magias de validação
            GameObject pfFlameCone = CreatePrimitivePrefab("PF_Special_LancaChamas", PrimitiveType.Cylinder, new Vector3(2.2f, 3.2f, 2.2f), new Vector3(90f, 0f, 0f), matTrans);
            GameObject pfMeteor = CreatePrimitivePrefab("PF_Special_Meteoro", PrimitiveType.Sphere, new Vector3(4.5f, 4.5f, 4.5f), Vector3.zero, matSolid);
            GameObject pfWhiteHole = CreatePrimitivePrefab("PF_Special_BuracoBranco", PrimitiveType.Sphere, new Vector3(2.8f, 2.8f, 2.8f), Vector3.zero, matSolid);

            // 3. Definição completa das 189 magias (63 combinações × 3)
            List<SpellSpec> allSpecs = BuildAll189Specs();
            List<SpellData> generatedSpells = new List<SpellData>(allSpecs.Count);
            Dictionary<string, SpellData> byId = new Dictionary<string, SpellData>();

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < allSpecs.Count; i++)
                {
                    SpellSpec spec = allSpecs[i];
                    string id = Slugify(spec.Name);
                    string assetPath = $"{SpellsDir}/Spell_{id}.asset";

                    SpellData data = AssetDatabase.LoadAssetAtPath<SpellData>(assetPath);
                    if (data == null)
                    {
                        data = ScriptableObject.CreateInstance<SpellData>();
                        AssetDatabase.CreateAsset(data, assetPath);
                    }

                    data.spellId = id;
                    data.displayName = spec.Name;
                    data.voiceAliases = BuildVoiceAliases(spec.Name, id, spec.ExtraAliases);
                    data.elements = spec.Elements;
                    data.archetype = spec.Archetype;
                    data.interactionTags = spec.Tags;
                    data.manaCost = 12f + spec.Elements.Length * 8f;
                    data.damage = spec.Damage;
                    data.cooldown = spec.Cooldown;
                    data.duration = spec.Duration;
                    data.range = spec.Range;
                    data.speed = spec.Speed;
                    data.radius = spec.Radius;
                    data.integrity = spec.Archetype == SpellArchetype.Barrier ? 100f : 40f;
                    data.forceStrength = spec.Force;
                    data.primaryColor = BlendElementColor(spec.Elements);

                    if (id == "lanca_chamas") data.visualPrefab = pfFlameCone;
                    else if (id == "meteoro") data.visualPrefab = pfMeteor;
                    else if (id == "buraco_branco") data.visualPrefab = pfWhiteHole;
                    else data.visualPrefab = archPrefabs[spec.Archetype];

                    EditorUtility.SetDirty(data);
                    generatedSpells.Add(data);
                    byId[id] = data;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            // 4. Receita de Clash Icônico: Buraco Negro vs Buraco Branco
            string clashPath = $"{SpellsDir}/Clash_BuracoNegro_vs_BuracoBranco.asset";
            SpellClashRecipe clashRecipe = AssetDatabase.LoadAssetAtPath<SpellClashRecipe>(clashPath);
            if (clashRecipe == null)
            {
                clashRecipe = ScriptableObject.CreateInstance<SpellClashRecipe>();
                AssetDatabase.CreateAsset(clashRecipe, clashPath);
            }
            byId.TryGetValue("buraco_negro", out SpellData bhSpell);
            byId.TryGetValue("buraco_branco", out SpellData whSpell);
            clashRecipe.spellA = bhSpell;
            clashRecipe.spellB = whSpell;
            clashRecipe.spellIdA = "buraco_negro";
            clashRecipe.spellIdB = "buraco_branco";
            clashRecipe.outcome = ClashOutcome.AnnihilateWithShockwave;
            clashRecipe.shockwaveRadius = 15f;
            clashRecipe.shockwaveForce = 24f;
            clashRecipe.shockwaveDamage = 30f;
            clashRecipe.clashColor = new Color(0.85f, 0.72f, 1f, 1f);
            EditorUtility.SetDirty(clashRecipe);

            // 5. Catálogo Central em Resources/Magic/CuratedSpellCatalog.asset
            string catalogPath = $"{CatalogDir}/CuratedSpellCatalog.asset";
            SpellCatalog catalog = AssetDatabase.LoadAssetAtPath<SpellCatalog>(catalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<SpellCatalog>();
                AssetDatabase.CreateAsset(catalog, catalogPath);
            }
            catalog.spells = generatedSpells;
            catalog.clashRecipes = new List<SpellClashRecipe> { clashRecipe };
            catalog.RebuildIndex();
            EditorUtility.SetDirty(catalog);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 6. Garantir CuratedSpellSystem na SampleScene (preservando a cena aberta no Editor)
            string previousScenePath = EditorSceneManager.GetActiveScene().path;
            WireIntoSampleScene(catalog);
            if (!string.IsNullOrEmpty(previousScenePath) && File.Exists(previousScenePath) && previousScenePath != "Assets/Scenes/SampleScene.unity")
            {
                EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
            }

            Debug.Log($"[FullSpellCatalogGenerator] SUCESSO! Geradas {generatedSpells.Count} magias em {catalog.CombinationCount} combinacoes unicas (esperado: 189 magias / 63 combinacoes) + 1 SpellClashRecipe!");
        }

        private static List<SpellSpec> BuildAll189Specs()
        {
            List<SpellSpec> list = new List<SpellSpec>(189);
            const ElementType Ig = ElementType.Ignis, Aq = ElementType.Aqua, Te = ElementType.Terra,
                              Ae = ElementType.Ventus, Gr = ElementType.Gravis, Lu = ElementType.Lux, Um = ElementType.Umbra;

            // ==================== 4.1 MAGIAS ÚNICAS (7 × 3 = 21) ====================
            // Ignis
            list.Add(new SpellSpec("Lança-Chamas", new[] { Ig }, SpellArchetype.Beam, SpellInteractionTag.Heat | SpellInteractionTag.Burning, 28f, 1.4f, 3.5f, 10f, 0f, 3.2f, 4f, "flamethrower"));
            list.Add(new SpellSpec("Passos de Brasa", new[] { Ig }, SpellArchetype.DashMovement, SpellInteractionTag.Heat | SpellInteractionTag.Burning, 14f, 2.0f, 2.5f, 12f, 18f, 2.0f, 16f));
            list.Add(new SpellSpec("Bola de Fogo", new[] { Ig }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Heat | SpellInteractionTag.AreaOfEffect, 24f, 0.9f, 4.5f, 35f, 24f, 2.8f, 10f, "fireball"));
            // Aqua
            list.Add(new SpellSpec("Dilúvio", new[] { Aq }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.AreaOfEffect, 12f, 1.8f, 5.5f, 24f, 0f, 4.8f, 6f, "chuva"));
            list.Add(new SpellSpec("Jato de Pressão", new[] { Aq }, SpellArchetype.Beam, SpellInteractionTag.Water | SpellInteractionTag.GravityPush, 16f, 1.4f, 0.8f, 24f, 30f, 1.5f, 20f));
            list.Add(new SpellSpec("Maremoto", new[] { Aq }, SpellArchetype.Projectile, SpellInteractionTag.Water | SpellInteractionTag.Projectile, 20f, 1.6f, 4.0f, 28f, 18f, 3.2f, 14f));
            // Terra
            list.Add(new SpellSpec("Muralha", new[] { Te }, SpellArchetype.Barrier, SpellInteractionTag.Earth | SpellInteractionTag.Shield, 0f, 1.8f, 16.0f, 12f, 0f, 3.0f, 0f, "parede", "wall"));
            list.Add(new SpellSpec("Estacas Sísmicas", new[] { Te }, SpellArchetype.Projectile, SpellInteractionTag.Earth | SpellInteractionTag.Piercing | SpellInteractionTag.Projectile, 25f, 1.5f, 2.5f, 22f, 22f, 1.8f, 12f));
            list.Add(new SpellSpec("Armadura de Rocha", new[] { Te }, SpellArchetype.SelfBuff, SpellInteractionTag.Earth | SpellInteractionTag.Shield, 0f, 4.0f, 8.0f, 0f, 0f, 1.6f, 0f));
            // Aer
            list.Add(new SpellSpec("Lâmina de Vento", new[] { Ae }, SpellArchetype.Projectile, SpellInteractionTag.Wind | SpellInteractionTag.Cutting | SpellInteractionTag.Projectile, 18f, 0.9f, 3.5f, 32f, 30f, 1.8f, 8f));
            list.Add(new SpellSpec("Tornado", new[] { Ae }, SpellArchetype.AreaGround, SpellInteractionTag.Wind | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 10f, 2.5f, 5.5f, 24f, 0f, 5.5f, 16f));
            list.Add(new SpellSpec("Impulso Aéreo", new[] { Ae }, SpellArchetype.DashMovement, SpellInteractionTag.Wind, 0f, 1.4f, 0.8f, 14f, 22f, 1.5f, 20f));
            // Gravis
            list.Add(new SpellSpec("Esmagamento", new[] { Gr }, SpellArchetype.AreaGround, SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 22f, 2.2f, 4.0f, 24f, 0f, 5.0f, 20f));
            list.Add(new SpellSpec("Repulsão", new[] { Gr }, SpellArchetype.Nova, SpellInteractionTag.GravityPush, 14f, 2.0f, 0.6f, 10f, 0f, 7.0f, 24f));
            list.Add(new SpellSpec("Levitação", new[] { Gr }, SpellArchetype.AreaGround, SpellInteractionTag.AreaOfEffect, 0f, 2.5f, 5.0f, 20f, 0f, 5.0f, 8f));
            // Lux
            list.Add(new SpellSpec("Corte Solar", new[] { Lu }, SpellArchetype.Beam, SpellInteractionTag.Cutting, 30f, 1.4f, 0.45f, 28f, 36f, 1.5f, 10f, "solar cut"));
            list.Add(new SpellSpec("Clarão", new[] { Lu }, SpellArchetype.Nova, SpellInteractionTag.Blinding, 10f, 2.4f, 0.6f, 12f, 0f, 8.0f, 6f));
            list.Add(new SpellSpec("Prisma", new[] { Lu }, SpellArchetype.Barrier, SpellInteractionTag.Shield | SpellInteractionTag.Reflective, 0f, 2.4f, 10.0f, 10f, 0f, 3.0f, 0f));
            // Umbra
            list.Add(new SpellSpec("Passo Sombrio", new[] { Um }, SpellArchetype.DashMovement, SpellInteractionTag.Stealth, 0f, 2.0f, 0.8f, 14f, 24f, 1.5f, 22f));
            list.Add(new SpellSpec("Correntes Abissais", new[] { Um }, SpellArchetype.AreaGround, SpellInteractionTag.AreaOfEffect, 18f, 2.2f, 4.5f, 22f, 0f, 4.0f, 10f));
            list.Add(new SpellSpec("Manto Noturno", new[] { Um }, SpellArchetype.SelfBuff, SpellInteractionTag.Stealth, 0f, 4.5f, 7.0f, 0f, 0f, 1.5f, 0f));

            // ==================== 4.2 FUSÕES DUPLAS (21 × 3 = 63) ====================
            // Ignis + Aqua
            list.Add(new SpellSpec("Névoa Escaldante", new[] { Ig, Aq }, SpellArchetype.AreaGround, SpellInteractionTag.Heat | SpellInteractionTag.Water | SpellInteractionTag.Blinding | SpellInteractionTag.AreaOfEffect, 16f, 2.4f, 6.0f));
            list.Add(new SpellSpec("Gêiser", new[] { Ig, Aq }, SpellArchetype.AreaGround, SpellInteractionTag.Heat | SpellInteractionTag.Water | SpellInteractionTag.GravityPush, 24f, 2.2f, 2.5f));
            list.Add(new SpellSpec("Bolha de Vapor", new[] { Ig, Aq }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Heat | SpellInteractionTag.Water | SpellInteractionTag.GravityPush, 26f, 2.0f, 4.5f, 26f, 14f, 3.5f, 18f));
            // Ignis + Terra
            list.Add(new SpellSpec("Meteoro", new[] { Ig, Te }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Heat | SpellInteractionTag.Earth | SpellInteractionTag.Sliceable | SpellInteractionTag.AreaOfEffect, 55f, 3.5f, 7.0f, 40f, 8.5f, 4.8f, 20f, "meteor"));
            list.Add(new SpellSpec("Vulcão", new[] { Ig, Te }, SpellArchetype.Summon, SpellInteractionTag.Heat | SpellInteractionTag.Earth | SpellInteractionTag.Burning, 22f, 4.0f, 8.0f));
            list.Add(new SpellSpec("Rio de Magma", new[] { Ig, Te }, SpellArchetype.AreaGround, SpellInteractionTag.Heat | SpellInteractionTag.Earth | SpellInteractionTag.Burning | SpellInteractionTag.AreaOfEffect, 28f, 2.6f, 6.0f));
            // Ignis + Aer
            list.Add(new SpellSpec("Tornado Flamejante", new[] { Ig, Ae }, SpellArchetype.AreaGround, SpellInteractionTag.Heat | SpellInteractionTag.Wind | SpellInteractionTag.Burning | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 24f, 3.0f, 6.0f));
            list.Add(new SpellSpec("Sopro do Dragão", new[] { Ig, Ae }, SpellArchetype.Beam, SpellInteractionTag.Heat | SpellInteractionTag.Wind | SpellInteractionTag.Burning, 30f, 2.2f, 1.5f));
            list.Add(new SpellSpec("Fênix", new[] { Ig, Ae }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Heat | SpellInteractionTag.Wind | SpellInteractionTag.Burning, 32f, 2.6f, 5.0f));
            // Ignis + Gravis
            list.Add(new SpellSpec("Supernova", new[] { Ig, Gr }, SpellArchetype.Nova, SpellInteractionTag.Heat | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 45f, 4.0f, 2.2f));
            list.Add(new SpellSpec("Chuva de Cometas", new[] { Ig, Gr }, SpellArchetype.AreaGround, SpellInteractionTag.Heat | SpellInteractionTag.Projectile | SpellInteractionTag.Sliceable | SpellInteractionTag.AreaOfEffect, 34f, 3.2f, 5.0f));
            list.Add(new SpellSpec("Núcleo Solar", new[] { Ig, Gr }, SpellArchetype.Summon, SpellInteractionTag.Heat | SpellInteractionTag.GravityPull | SpellInteractionTag.Burning, 26f, 3.8f, 7.0f));
            // Ignis + Lux
            list.Add(new SpellSpec("Raio de Plasma", new[] { Ig, Lu }, SpellArchetype.Beam, SpellInteractionTag.Heat | SpellInteractionTag.Cutting | SpellInteractionTag.Piercing, 36f, 2.4f, 1.2f));
            list.Add(new SpellSpec("Anel Solar", new[] { Ig, Lu }, SpellArchetype.SelfBuff, SpellInteractionTag.Heat | SpellInteractionTag.Cutting, 24f, 3.5f, 6.0f));
            list.Add(new SpellSpec("Pilar Purificador", new[] { Ig, Lu }, SpellArchetype.AreaGround, SpellInteractionTag.Heat | SpellInteractionTag.Burning | SpellInteractionTag.AreaOfEffect, 38f, 3.0f, 3.5f));
            // Ignis + Umbra
            list.Add(new SpellSpec("Fogo Fátuo", new[] { Ig, Um }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Burning, 28f, 2.0f, 5.5f));
            list.Add(new SpellSpec("Inferno Sombrio", new[] { Ig, Um }, SpellArchetype.AreaGround, SpellInteractionTag.Heat | SpellInteractionTag.Burning | SpellInteractionTag.AreaOfEffect, 26f, 3.0f, 6.0f));
            list.Add(new SpellSpec("Lança da Ruína", new[] { Ig, Um }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Heat | SpellInteractionTag.Piercing, 34f, 2.4f, 4.0f));
            // Aqua + Terra
            list.Add(new SpellSpec("Pântano", new[] { Aq, Te }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.Earth | SpellInteractionTag.AreaOfEffect, 10f, 2.4f, 8.0f));
            list.Add(new SpellSpec("Lança de Coral", new[] { Aq, Te }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Water | SpellInteractionTag.Earth | SpellInteractionTag.Piercing, 26f, 1.6f, 4.0f));
            list.Add(new SpellSpec("Muralha de Barro", new[] { Aq, Te }, SpellArchetype.Barrier, SpellInteractionTag.Water | SpellInteractionTag.Earth | SpellInteractionTag.Shield, 0f, 2.2f, 14.0f));
            // Aqua + Aer
            list.Add(new SpellSpec("Nevasca", new[] { Aq, Ae }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.Wind | SpellInteractionTag.Frozen | SpellInteractionTag.AreaOfEffect, 18f, 2.6f, 6.5f));
            list.Add(new SpellSpec("Estilhaços de Gelo", new[] { Aq, Ae }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Frozen | SpellInteractionTag.Cutting, 24f, 1.3f, 3.5f));
            list.Add(new SpellSpec("Ciclone Pluvial", new[] { Aq, Ae }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.Wind | SpellInteractionTag.GravityPush | SpellInteractionTag.AreaOfEffect, 18f, 2.8f, 5.5f));
            // Aqua + Gravis
            list.Add(new SpellSpec("Prisão Abissal", new[] { Aq, Gr }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 24f, 2.8f, 4.5f));
            list.Add(new SpellSpec("Vórtice Marinho", new[] { Aq, Gr }, SpellArchetype.Singularity, SpellInteractionTag.Water | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 20f, 3.0f, 5.5f));
            list.Add(new SpellSpec("Gota Colossal", new[] { Aq, Gr }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Water | SpellInteractionTag.Sliceable, 38f, 2.8f, 5.0f));
            // Aqua + Lux
            list.Add(new SpellSpec("Miragem", new[] { Aq, Lu }, SpellArchetype.Summon, SpellInteractionTag.Water | SpellInteractionTag.Reflective | SpellInteractionTag.Blinding, 0f, 3.5f, 7.0f));
            list.Add(new SpellSpec("Feixe Prismático", new[] { Aq, Lu }, SpellArchetype.Beam, SpellInteractionTag.Water | SpellInteractionTag.Cutting | SpellInteractionTag.Reflective, 28f, 2.0f, 0.8f));
            list.Add(new SpellSpec("Fonte Curativa", new[] { Aq, Lu }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.AreaOfEffect, 0f, 4.0f, 7.0f));
            // Aqua + Umbra
            list.Add(new SpellSpec("Poça Abissal", new[] { Aq, Um }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.Blinding | SpellInteractionTag.GravityPull, 16f, 2.6f, 6.0f));
            list.Add(new SpellSpec("Serpente de Tinta", new[] { Aq, Um }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Water | SpellInteractionTag.Blinding, 24f, 1.8f, 4.5f));
            list.Add(new SpellSpec("Chuva Corrosiva", new[] { Aq, Um }, SpellArchetype.AreaGround, SpellInteractionTag.Water | SpellInteractionTag.AreaOfEffect, 22f, 2.8f, 5.5f));
            // Terra + Aer
            list.Add(new SpellSpec("Tempestade de Areia", new[] { Te, Ae }, SpellArchetype.AreaGround, SpellInteractionTag.Earth | SpellInteractionTag.Wind | SpellInteractionTag.Blinding | SpellInteractionTag.AreaOfEffect, 16f, 2.8f, 6.5f));
            list.Add(new SpellSpec("Canhão de Cascalho", new[] { Te, Ae }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Earth | SpellInteractionTag.Wind, 26f, 1.4f, 2.5f));
            list.Add(new SpellSpec("Duna Móvel", new[] { Te, Ae }, SpellArchetype.DashMovement, SpellInteractionTag.Earth | SpellInteractionTag.Wind, 12f, 2.2f, 2.2f));
            // Terra + Gravis
            list.Add(new SpellSpec("Terremoto", new[] { Te, Gr }, SpellArchetype.Nova, SpellInteractionTag.Earth | SpellInteractionTag.GravityPush | SpellInteractionTag.AreaOfEffect, 32f, 3.2f, 1.5f));
            list.Add(new SpellSpec("Órbita de Rochas", new[] { Te, Gr }, SpellArchetype.SelfBuff, SpellInteractionTag.Earth | SpellInteractionTag.Shield | SpellInteractionTag.Projectile, 22f, 3.5f, 8.0f));
            list.Add(new SpellSpec("Monólito", new[] { Te, Gr }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Earth | SpellInteractionTag.Sliceable, 46f, 3.4f, 6.0f, 36f, 9f, 4.2f, 18f));
            // Terra + Lux
            list.Add(new SpellSpec("Espelhos de Cristal", new[] { Te, Lu }, SpellArchetype.Barrier, SpellInteractionTag.Earth | SpellInteractionTag.Shield | SpellInteractionTag.Reflective, 0f, 2.6f, 12.0f));
            list.Add(new SpellSpec("Lança de Quartzo", new[] { Te, Lu }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Earth | SpellInteractionTag.Piercing | SpellInteractionTag.Cutting, 32f, 1.8f, 4.0f));
            list.Add(new SpellSpec("Cúpula Cristalina", new[] { Te, Lu }, SpellArchetype.Barrier, SpellInteractionTag.Earth | SpellInteractionTag.Shield | SpellInteractionTag.Reflective, 0f, 3.8f, 10.0f));
            // Terra + Umbra
            list.Add(new SpellSpec("Prisão de Obsidiana", new[] { Te, Um }, SpellArchetype.Barrier, SpellInteractionTag.Earth | SpellInteractionTag.Shield | SpellInteractionTag.Cutting, 18f, 3.0f, 8.0f));
            list.Add(new SpellSpec("Fenda Sombria", new[] { Te, Um }, SpellArchetype.AreaGround, SpellInteractionTag.Earth | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 20f, 2.6f, 6.0f));
            list.Add(new SpellSpec("Golem Sombrio", new[] { Te, Um }, SpellArchetype.Summon, SpellInteractionTag.Earth | SpellInteractionTag.Shield, 24f, 4.5f, 10.0f));
            // Aer + Gravis
            list.Add(new SpellSpec("Implosão de Vácuo", new[] { Ae, Gr }, SpellArchetype.Nova, SpellInteractionTag.Wind | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 28f, 2.8f, 1.2f));
            list.Add(new SpellSpec("Câmara Sem Ar", new[] { Ae, Gr }, SpellArchetype.AreaGround, SpellInteractionTag.Wind | SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 14f, 3.2f, 6.5f));
            list.Add(new SpellSpec("Corte de Pressão", new[] { Ae, Gr }, SpellArchetype.Beam, SpellInteractionTag.Wind | SpellInteractionTag.Cutting | SpellInteractionTag.GravityPush, 28f, 1.8f, 0.5f));
            // Aer + Lux
            list.Add(new SpellSpec("Relâmpago", new[] { Ae, Lu }, SpellArchetype.Beam, SpellInteractionTag.Wind | SpellInteractionTag.Conductive | SpellInteractionTag.Piercing, 34f, 2.0f, 0.4f, 35f, 50f, 2.0f, 12f, "raio", "lightning"));
            list.Add(new SpellSpec("Velocidade da Luz", new[] { Ae, Lu }, SpellArchetype.DashMovement, SpellInteractionTag.Wind | SpellInteractionTag.Conductive, 16f, 2.4f, 0.6f, 18f, 36f, 1.6f, 26f));
            list.Add(new SpellSpec("Corrente Elétrica", new[] { Ae, Lu }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Conductive, 26f, 1.8f, 3.5f));
            // Aer + Umbra
            list.Add(new SpellSpec("Corte Fantasma", new[] { Ae, Um }, SpellArchetype.Projectile, SpellInteractionTag.Projectile | SpellInteractionTag.Wind | SpellInteractionTag.Cutting | SpellInteractionTag.Piercing | SpellInteractionTag.Stealth, 26f, 1.7f, 3.5f));
            list.Add(new SpellSpec("Fumaça Tóxica", new[] { Ae, Um }, SpellArchetype.AreaGround, SpellInteractionTag.Wind | SpellInteractionTag.Blinding | SpellInteractionTag.AreaOfEffect, 16f, 2.6f, 6.5f));
            list.Add(new SpellSpec("Vendaval Sombrio", new[] { Ae, Um }, SpellArchetype.Beam, SpellInteractionTag.Wind | SpellInteractionTag.GravityPush | SpellInteractionTag.Blinding, 18f, 2.0f, 0.9f));
            // Gravis + Lux
            list.Add(new SpellSpec("Buraco Branco", new[] { Gr, Lu }, SpellArchetype.Singularity, SpellInteractionTag.GravityPush | SpellInteractionTag.AreaOfEffect, 20f, 4.5f, 6.5f, 24f, 0f, 11.0f, 20f, "white hole"));
            list.Add(new SpellSpec("Salto Espacial", new[] { Gr, Lu }, SpellArchetype.DashMovement, SpellInteractionTag.GravityPull, 0f, 3.2f, 0.8f));
            list.Add(new SpellSpec("Lente Gravitacional", new[] { Gr, Lu }, SpellArchetype.Barrier, SpellInteractionTag.GravityPush | SpellInteractionTag.Reflective, 0f, 3.0f, 8.0f));
            // Gravis + Umbra
            list.Add(new SpellSpec("Buraco Negro", new[] { Gr, Um }, SpellArchetype.Singularity, SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 20f, 4.5f, 6.5f, 24f, 0f, 11.0f, 18f, "black hole"));
            list.Add(new SpellSpec("Horizonte de Eventos", new[] { Gr, Um }, SpellArchetype.AreaGround, SpellInteractionTag.GravityPull | SpellInteractionTag.AreaOfEffect, 18f, 3.4f, 6.0f));
            list.Add(new SpellSpec("Colapso", new[] { Gr, Um }, SpellArchetype.Nova, SpellInteractionTag.GravityPull, 40f, 3.8f, 1.0f));
            // Lux + Umbra
            list.Add(new SpellSpec("Eclipse", new[] { Lu, Um }, SpellArchetype.Singularity, SpellInteractionTag.Blinding | SpellInteractionTag.AreaOfEffect, 26f, 3.6f, 6.0f));
            list.Add(new SpellSpec("Lâmina do Crepúsculo", new[] { Lu, Um }, SpellArchetype.Beam, SpellInteractionTag.Cutting | SpellInteractionTag.Piercing, 32f, 2.0f, 0.5f));
            list.Add(new SpellSpec("Espelho Sombrio", new[] { Lu, Um }, SpellArchetype.Barrier, SpellInteractionTag.Shield | SpellInteractionTag.Reflective, 0f, 3.2f, 6.0f));

            // ==================== 4.3 FUSÕES TRIPLAS (35 × 3 = 105) ====================
            AddTriple(list, new[] { Ig, Aq, Te }, ("Caldeira Vulcânica", SpellArchetype.AreaGround), ("Lança de Obsidiana", SpellArchetype.Projectile), ("Chuva de Cinzas", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Ig, Aq, Ae }, ("Tufão Escaldante", SpellArchetype.AreaGround), ("Choque Térmico", SpellArchetype.Nova), ("Nuvem de Tempestade", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Ig, Aq, Gr }, ("Bomba de Pressão", SpellArchetype.Projectile), ("Maré Fervente", SpellArchetype.AreaGround), ("Núcleo Hidrotermal", SpellArchetype.Summon));
            AddTriple(list, new[] { Ig, Aq, Lu }, ("Aurora Escaldante", SpellArchetype.AreaGround), ("Laser de Vapor", SpellArchetype.Beam), ("Esfera de Refração", SpellArchetype.Singularity));
            AddTriple(list, new[] { Ig, Aq, Um }, ("Pântano Ardente", SpellArchetype.AreaGround), ("Vapor Maldito", SpellArchetype.AreaGround), ("Ebulição Sombria", SpellArchetype.Nova));
            AddTriple(list, new[] { Ig, Te, Ae }, ("Fluxo Piroclástico", SpellArchetype.Beam), ("Tempestade de Brasas", SpellArchetype.AreaGround), ("Erupção Direcionada", SpellArchetype.Projectile));
            AddTriple(list, new[] { Ig, Te, Gr }, ("Chuva de Meteoros", SpellArchetype.Projectile), ("Núcleo Planetário", SpellArchetype.Singularity), ("Fenda Gravitacional", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Ig, Te, Lu }, ("Cristal de Magma", SpellArchetype.Summon), ("Martelo Solar", SpellArchetype.Nova), ("Muralha de Vidro", SpellArchetype.Barrier));
            AddTriple(list, new[] { Ig, Te, Um }, ("Trono de Cinzas", SpellArchetype.Summon), ("Meteoro Sombrio", SpellArchetype.Projectile), ("Lança de Escória", SpellArchetype.Projectile));
            AddTriple(list, new[] { Ig, Ae, Gr }, ("Cometa", SpellArchetype.Projectile), ("Implosão Solar", SpellArchetype.Nova), ("Órbita Flamejante", SpellArchetype.SelfBuff));
            AddTriple(list, new[] { Ig, Ae, Lu }, ("Relâmpago Solar", SpellArchetype.Beam), ("Asas de Plasma", SpellArchetype.DashMovement), ("Ciclone de Plasma", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Ig, Ae, Um }, ("Vórtice Infernal", SpellArchetype.Singularity), ("Corte Incandescente", SpellArchetype.Beam), ("Sopro do Abismo", SpellArchetype.Beam));
            AddTriple(list, new[] { Ig, Gr, Lu }, ("Quasar", SpellArchetype.Beam), ("Estrela de Nêutrons", SpellArchetype.Singularity), ("Colapso Estelar", SpellArchetype.Nova));
            AddTriple(list, new[] { Ig, Gr, Um }, ("Anã Negra", SpellArchetype.Singularity), ("Gravidade Infernal", SpellArchetype.AreaGround), ("Esfera de Entropia", SpellArchetype.Projectile));
            AddTriple(list, new[] { Ig, Lu, Um }, ("Sol Negro", SpellArchetype.Singularity), ("Lança do Crepúsculo", SpellArchetype.Projectile), ("Purgatório", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Aq, Te, Ae }, ("Avalanche", SpellArchetype.Projectile), ("Tempestade de Granizo", SpellArchetype.AreaGround), ("Muralha Glacial", SpellArchetype.Barrier));
            AddTriple(list, new[] { Aq, Te, Gr }, ("Esmagamento Abissal", SpellArchetype.AreaGround), ("Coluna de Coral", SpellArchetype.Barrier), ("Tsunami de Lama", SpellArchetype.Projectile));
            AddTriple(list, new[] { Aq, Te, Lu }, ("Jardim de Cristais", SpellArchetype.AreaGround), ("Onda Prismática", SpellArchetype.Nova), ("Santuário", SpellArchetype.Barrier));
            AddTriple(list, new[] { Aq, Te, Um }, ("Areia Movediça Sombria", SpellArchetype.AreaGround), ("Golem de Lodo", SpellArchetype.Summon), ("Espinhos de Turfa", SpellArchetype.Projectile));
            AddTriple(list, new[] { Aq, Ae, Gr }, ("Olho do Furacão", SpellArchetype.Singularity), ("Chuva de Gelo Pesado", SpellArchetype.AreaGround), ("Vórtice Polar", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Aq, Ae, Lu }, ("Tormenta", SpellArchetype.AreaGround), ("Aurora Boreal", SpellArchetype.AreaGround), ("Lança de Trovão", SpellArchetype.Projectile));
            AddTriple(list, new[] { Aq, Ae, Um }, ("Manto de Neblina", SpellArchetype.SelfBuff), ("Tornado Gélido Sombrio", SpellArchetype.AreaGround), ("Chuva de Agulhas Negras", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Aq, Gr, Lu }, ("Maré Alta", SpellArchetype.Nova), ("Esfera de Refração Gravitacional", SpellArchetype.Singularity), ("Fonte Estelar", SpellArchetype.Summon));
            AddTriple(list, new[] { Aq, Gr, Um }, ("Kraken Abissal", SpellArchetype.Summon), ("Fossa Sem Fundo", SpellArchetype.AreaGround), ("Pressão do Abismo", SpellArchetype.Nova));
            AddTriple(list, new[] { Aq, Lu, Um }, ("Reflexo Perfeito", SpellArchetype.Barrier), ("Ilusão da Maré", SpellArchetype.Summon), ("Lágrima do Eclipse", SpellArchetype.Projectile));
            AddTriple(list, new[] { Te, Ae, Gr }, ("Anel de Detritos", SpellArchetype.SelfBuff), ("Canhão Orbital", SpellArchetype.Beam), ("Tornado Sísmico", SpellArchetype.AreaGround));
            AddTriple(list, new[] { Te, Ae, Lu }, ("Chuva de Prismas", SpellArchetype.AreaGround), ("Raio Sísmico", SpellArchetype.Beam), ("Asas de Quartzo", SpellArchetype.DashMovement));
            AddTriple(list, new[] { Te, Ae, Um }, ("Ciclone de Lâminas", SpellArchetype.AreaGround), ("Poeira Sombria", SpellArchetype.AreaGround), ("Corte Tectônico", SpellArchetype.Beam));
            AddTriple(list, new[] { Te, Gr, Lu }, ("Pilar Celestial", SpellArchetype.AreaGround), ("Cúpula de Gravidade", SpellArchetype.Barrier), ("Órbita Prismática", SpellArchetype.SelfBuff));
            AddTriple(list, new[] { Te, Gr, Um }, ("Sarcófago", SpellArchetype.Barrier), ("Terremoto Abissal", SpellArchetype.Nova), ("Meteoro de Obsidiana", SpellArchetype.Projectile));
            AddTriple(list, new[] { Te, Lu, Um }, ("Paredes de Espelho Negro", SpellArchetype.Barrier), ("Estacas do Crepúsculo", SpellArchetype.Projectile), ("Prisão Prismática", SpellArchetype.Barrier));
            AddTriple(list, new[] { Ae, Gr, Lu }, ("Pulso EMP", SpellArchetype.Nova), ("Canhão de Luz", SpellArchetype.Beam), ("Salto Relâmpago", SpellArchetype.DashMovement));
            AddTriple(list, new[] { Ae, Gr, Um }, ("Corte Dimensional", SpellArchetype.Beam), ("Silêncio Absoluto", SpellArchetype.AreaGround), ("Implosão Fantasma", SpellArchetype.Nova));
            AddTriple(list, new[] { Ae, Lu, Um }, ("Raio Negro", SpellArchetype.Beam), ("Dança das Sombras", SpellArchetype.DashMovement), ("Corte da Aurora", SpellArchetype.Beam));
            AddTriple(list, new[] { Gr, Lu, Um }, ("Big Bang", SpellArchetype.Nova), ("Distorção Temporal", SpellArchetype.AreaGround), ("Fenda do Vazio", SpellArchetype.Singularity));

            return list;
        }

        private static void AddTriple(List<SpellSpec> list, ElementType[] elems,
            (string name, SpellArchetype arch) s1, (string name, SpellArchetype arch) s2, (string name, SpellArchetype arch) s3)
        {
            list.Add(BuildAutoTripleSpec(s1.name, elems, s1.arch));
            list.Add(BuildAutoTripleSpec(s2.name, elems, s2.arch));
            list.Add(BuildAutoTripleSpec(s3.name, elems, s3.arch));
        }

        private static SpellSpec BuildAutoTripleSpec(string name, ElementType[] elems, SpellArchetype arch)
        {
            SpellInteractionTag tags = DeriveTagsFromElementsAndArchetype(elems, arch, name);
            float dmg = arch == SpellArchetype.Barrier || arch == SpellArchetype.SelfBuff ? 15f : 42f;
            float dur = arch == SpellArchetype.Beam ? 0.9f : (arch == SpellArchetype.Barrier ? 14f : 6.0f);
            float rad = arch == SpellArchetype.Singularity ? 10f : 4.5f;
            return new SpellSpec(name, elems, arch, tags, dmg, 3.8f, dur, 32f, 22f, rad, 18f);
        }

        private static SpellInteractionTag DeriveTagsFromElementsAndArchetype(ElementType[] elems, SpellArchetype arch, string name)
        {
            SpellInteractionTag t = SpellInteractionTag.None;
            bool hasIg = false, hasAq = false, hasTe = false, hasAe = false, hasGr = false, hasLu = false, hasUm = false;
            for (int i = 0; i < elems.Length; i++)
            {
                switch (elems[i])
                {
                    case ElementType.Ignis:  hasIg = true; t |= SpellInteractionTag.Heat | SpellInteractionTag.Burning; break;
                    case ElementType.Aqua:   hasAq = true; t |= SpellInteractionTag.Water; break;
                    case ElementType.Terra:  hasTe = true; t |= SpellInteractionTag.Earth; break;
                    case ElementType.Ventus: hasAe = true; t |= SpellInteractionTag.Wind; break;
                    case ElementType.Gravis: hasGr = true; break;
                    case ElementType.Lux:    hasLu = true; break;
                    case ElementType.Umbra:  hasUm = true; break;
                }
            }

            if (hasAq && hasAe) t |= SpellInteractionTag.Frozen;
            if (hasAe && hasLu) t |= SpellInteractionTag.Conductive;
            if (hasGr) t |= hasLu && !hasUm ? SpellInteractionTag.GravityPush : SpellInteractionTag.GravityPull;
            if (hasLu && (name.Contains("Corte") || name.Contains("Raio") || name.Contains("Laser"))) t |= SpellInteractionTag.Cutting;
            if (hasLu && (name.Contains("Espelho") || name.Contains("Prisma") || name.Contains("Refração") || name.Contains("Reflexo"))) t |= SpellInteractionTag.Reflective;
            if (hasUm && (name.Contains("Somb") || name.Contains("Neblina") || name.Contains("Fumaça"))) t |= SpellInteractionTag.Blinding;

            if (arch == SpellArchetype.Projectile) t |= SpellInteractionTag.Projectile;
            if (arch == SpellArchetype.AreaGround || arch == SpellArchetype.Nova) t |= SpellInteractionTag.AreaOfEffect;
            if (arch == SpellArchetype.Barrier) t |= SpellInteractionTag.Shield;
            if (name.Contains("Meteoro") || name.Contains("Cometa")) t |= SpellInteractionTag.Sliceable;
            if (name.Contains("Corte") || name.Contains("Lâmina")) t |= SpellInteractionTag.Cutting;
            if (name.Contains("Lança")) t |= SpellInteractionTag.Piercing;

            return t;
        }

        private static Color BlendElementColor(ElementType[] elems)
        {
            if (elems == null || elems.Length == 0) return Color.white;
            Color sum = Color.black;
            for (int i = 0; i < elems.Length; i++) sum += GetElementColor(elems[i]);
            Color avg = sum / elems.Length;
            avg.a = 1f;
            return avg;
        }

        private static Color GetElementColor(ElementType e)
        {
            switch (e)
            {
                case ElementType.Ignis:  return new Color(1.0f, 0.28f, 0.08f, 1f);
                case ElementType.Aqua:   return new Color(0.15f, 0.58f, 1.0f, 1f);
                case ElementType.Terra:  return new Color(0.52f, 0.36f, 0.20f, 1f);
                case ElementType.Ventus: return new Color(0.55f, 0.96f, 0.78f, 1f);
                case ElementType.Gravis: return new Color(0.45f, 0.16f, 0.85f, 1f);
                case ElementType.Lux:    return new Color(1.0f, 0.94f, 0.35f, 1f);
                case ElementType.Umbra:  return new Color(0.18f, 0.08f, 0.28f, 1f);
                default:                 return Color.white;
            }
        }

        private static string[] BuildVoiceAliases(string displayName, string slug, string[] extra)
        {
            List<string> aliases = new List<string> { displayName.ToLowerInvariant(), slug.Replace('_', ' ') };
            if (extra != null)
            {
                for (int i = 0; i < extra.Length; i++)
                    if (!string.IsNullOrWhiteSpace(extra[i]) && !aliases.Contains(extra[i].ToLowerInvariant()))
                        aliases.Add(extra[i].ToLowerInvariant());
            }
            return aliases.ToArray();
        }

        private static string Slugify(string text)
        {
            string normalized = text.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                else if (c == ' ' || c == '-') sb.Append('_');
            }
            return sb.ToString();
        }

        private static void WireIntoSampleScene(SpellCatalog catalog)
        {
            const string scenePath = "Assets/Scenes/SampleScene.unity";
            if (!File.Exists(scenePath)) return;

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject sysGo = GameObject.Find("CuratedSpellSystem");
            if (sysGo == null) sysGo = new GameObject("CuratedSpellSystem");

            var resolver = sysGo.GetComponent<SpellInteractionResolver>() ?? sysGo.AddComponent<SpellInteractionResolver>();
            var caster = sysGo.GetComponent<CuratedSpellCaster>() ?? sysGo.AddComponent<CuratedSpellCaster>();
            var ui = sysGo.GetComponent<CuratedGrimoireUI>() ?? sysGo.AddComponent<CuratedGrimoireUI>();

            SetCatalogField(caster, catalog);
            SetCatalogField(ui, catalog);
            EditorUtility.SetDirty(resolver);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void SetCatalogField(Object target, SpellCatalog catalog)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty("catalog");
            if (prop != null)
            {
                prop.objectReferenceValue = catalog;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(target);
        }

        private static Material CreateBaseMaterial(string name, Color color, bool transparent)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find(transparent ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")
                        ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (sh != null && mat.shader != sh)
            {
                mat.shader = sh;
            }

            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
            }
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject CreatePrimitivePrefab(
            string name, PrimitiveType type, Vector3 scale, Vector3 localEuler, Material mat, Vector3 localPos = default)
        {
            string path = $"{PrefabsDir}/{name}.prefab";
            GameObject root = new GameObject(name);
            GameObject prim = GameObject.CreatePrimitive(type);
            prim.name = "Mesh";
            Object.DestroyImmediate(prim.GetComponent<Collider>());
            prim.transform.SetParent(root.transform, false);
            prim.transform.localPosition = localPos;
            prim.transform.localEulerAngles = localEuler;
            prim.transform.localScale = scale;
            if (mat != null) prim.GetComponent<MeshRenderer>().sharedMaterial = mat;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject CreateSingularityPrefab(string name, Material coreMat, Material diskMat)
        {
            string path = $"{PrefabsDir}/{name}.prefab";
            GameObject root = new GameObject(name);

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "SingularityCore";
            Object.DestroyImmediate(core.GetComponent<Collider>());
            core.transform.SetParent(root.transform, false);
            core.transform.localScale = Vector3.one * 2.4f;
            if (coreMat != null) core.GetComponent<MeshRenderer>().sharedMaterial = coreMat;

            GameObject disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name = "AccretionDisk";
            Object.DestroyImmediate(disk.GetComponent<Collider>());
            disk.transform.SetParent(root.transform, false);
            disk.transform.localEulerAngles = new Vector3(16f, 0f, 0f);
            disk.transform.localScale = new Vector3(5.6f, 0.08f, 5.6f);
            if (diskMat != null) disk.GetComponent<MeshRenderer>().sharedMaterial = diskMat;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void EnsureDir(string assetDir)
        {
            if (!Directory.Exists(assetDir))
                Directory.CreateDirectory(assetDir);
        }
    }
}
#endif
