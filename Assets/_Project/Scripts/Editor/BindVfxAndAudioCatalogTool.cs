#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using MagicWorld.Infrastructure.Audio;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Magic.Curated.Infrastructure;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Editor Tool oficial:
    /// 1. Cria Prefab Variants organizadas por elemento (Ignis, Aqua, Terra, Aer, Gravis, Lux, Umbra, Fusions)
    ///    a partir dos pacotes em Assets/ThirdParty/VFX/ SEM editar nenhum prefab original de terceiros.
    /// 2. Vincula automaticamente visualPrefab, impactPrefab e os 4 canais de SpellAudioProfile em todas as 189 magias do SpellCatalog.
    /// 3. Atualiza a SpellClashRecipe (Buraco Negro vs Buraco Branco) e o PlayerMovementAudioController no NetworkMagePlayer.prefab.
    /// </summary>
    public static class BindVfxAndAudioCatalogTool
    {
        private const string VfxVariantsRoot = "Assets/_Project/Prefabs/VFX/Spells";
        private const string CatalogPath = "Assets/_Project/Resources/Magic/CuratedSpellCatalog.asset";
        private const string PlayerPrefabPath = "Assets/_Project/Resources/Fusion/NetworkMagePlayer.prefab";

        private const string GabrielDir = "Assets/ThirdParty/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs";
        private const string HovlDir = "Assets/ThirdParty/VFX/Hovl Studio/Magic effects pack/Prefabs";
        private const string VefectsDir = "Assets/ThirdParty/VFX/Vefects/Easy Shockwaves VFX URP/VFX";
        private const string AmpAudioDir = "Assets/A.M.P. DEMO";
        private const string VefectsAudioDir = "Assets/ThirdParty/VFX/Vefects/Easy Shockwaves VFX URP/Audio/WAV";

        [MenuItem("MagicWorld/Setup/Bind VFX & Audio to Full Spell Catalog")]
        public static void BindAllVfxAndAudio()
        {
            // Garante que os placeholders .wav existem antes de vincular
            PlaceholderSfxGenerator.GenerateAllPlaceholderSfx();

            SpellCatalog catalog = AssetDatabase.LoadAssetAtPath<SpellCatalog>(CatalogPath);
            if (catalog == null || catalog.spells == null || catalog.spells.Count == 0)
            {
                Debug.LogError($"[BindVfxAndAudio] CuratedSpellCatalog não encontrado ou vazio em '{CatalogPath}'. Execute 'Generate Full Spell Catalog' primeiro.");
                return;
            }

            // 1. Criar subpastas organizadas de Prefab Variants
            string[] subFolders = { "Ignis", "Aqua", "Terra", "Aer", "Gravis", "Lux", "Umbra", "Fusions", "Impacts" };
            EnsureDir(VfxVariantsRoot);
            foreach (string sf in subFolders) EnsureDir($"{VfxVariantsRoot}/{sf}");

            // 2. Carregar Prefabs Base dos pacotes de terceiros (somente leitura!)
            GameObject baseProjectile    = LoadPrefab($"{GabrielDir}/vfx_Projectile_01.prefab");
            GameObject baseFlamethrower  = LoadPrefab($"{GabrielDir}/vfx_Flamethrower_01.prefab");
            GameObject baseRain          = LoadPrefab($"{GabrielDir}/vfx_Rain_01.prefab");
            GameObject baseTornado       = LoadPrefab($"{GabrielDir}/vfx_Tornado_01.prefab");
            GameObject baseShield        = LoadPrefab($"{HovlDir}/Magic shields/Magic shield blue.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Shield_01.prefab");
            GameObject baseBeam          = LoadPrefab($"{HovlDir}/AoE effects/Laser AOE.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Lightning_01.prefab");
            GameObject baseSolarSlash    = LoadPrefab($"{HovlDir}/Slash effects/Charge slash blue.prefab") ?? baseBeam;
            GameObject baseMeteor        = LoadPrefab($"{HovlDir}/AoE effects/Meteors AOE.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_MeteorRain_01.prefab");
            GameObject baseBlackHole     = LoadPrefab($"{GabrielDir}/vfx_Implosion_01.prefab") ?? LoadPrefab($"{HovlDir}/Portals/Portal blue.prefab");
            GameObject baseWhiteHole     = LoadPrefab($"{HovlDir}/Portals/Portal yellow.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Portal_01.prefab");
            GameObject baseAreaGeneric   = LoadPrefab($"{HovlDir}/Magic circles/Magic circle.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Flames_01.prefab");
            GameObject baseDash          = LoadPrefab($"{HovlDir}/Environment/Teleport.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Hyperdrive_01.prefab");
            GameObject baseSelfBuff      = LoadPrefab($"{HovlDir}/Character auras/Buff.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Heal_01.prefab");
            GameObject baseSummon        = LoadPrefab($"{HovlDir}/Environment/Crystal effect blue.prefab") ?? LoadPrefab($"{HovlDir}/Portals/Portal blue.prefab");
            GameObject baseNova          = LoadPrefab($"{VefectsDir}/Shockwaves/Particles/VFX_Shockwave_01_White_Big_1s.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Shockwave_01.prefab");
            GameObject baseImpactExpl    = LoadPrefab($"{HovlDir}/Hits and explosions/Explosion.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Explosion_01.prefab");
            GameObject baseImpactHit     = LoadPrefab($"{HovlDir}/Hits and explosions/Electro hit.prefab") ?? LoadPrefab($"{GabrielDir}/vfx_Impact_01.prefab");
            GameObject baseClashWave     = LoadPrefab($"{VefectsDir}/Shockwaves Distortion/Particles/VFX_Shockwave_01_Distortion_Big_2s.prefab") ?? baseNova;

            // 3. Cache de Prefab Variants criadas (por chave pasta/nome) para evitar duplicatas e acelerar o processo
            Dictionary<string, GameObject> variantCache = new Dictionary<string, GameObject>();

            // Pre-gera 7 Prefab Variants de Impacto (1 por elemento)
            Dictionary<ElementType, GameObject> impactVariantsByElem = new Dictionary<ElementType, GameObject>();
            for (int e = 0; e < 7; e++)
            {
                ElementType el = (ElementType)e;
                GameObject srcImp = (el == ElementType.Ignis || el == ElementType.Terra) ? baseImpactExpl : baseImpactHit;
                Color c1 = GetPrimaryElementColor(el);
                Color c2 = GetSecondaryElementColor(el);
                string impPath = $"{VfxVariantsRoot}/Impacts/VFX_Impact_{GetFolderName(el)}.prefab";
                impactVariantsByElem[el] = CreateOrUpdateVfxVariant(srcImp, impPath, c1, c2, 1.0f);
            }

            // 4. Carregar biblioteca de AudioClips (reaproveitando A.M.P. DEMO + Vefects + Placeholders)
            var audioLib = LoadAudioLibrary();

            // 5. Percorrer todas as 189 magias e vincular VFX Prefab Variant + Impact Variant + 4 canais SFX
            int boundVfx = 0;
            int boundAudio = 0;

            for (int i = 0; i < catalog.spells.Count; i++)
            {
                SpellData spell = catalog.spells[i];
                if (spell == null) continue;

                ElementType primaryEl = (spell.elements != null && spell.elements.Length > 0) ? spell.elements[0] : ElementType.Ignis;
                bool isFusion = spell.elements != null && spell.elements.Length >= 2;
                ElementType secondaryEl = isFusion ? spell.elements[1] : primaryEl;

                Color colA = GetPrimaryElementColor(primaryEl);
                Color colB = isFusion ? GetPrimaryElementColor(secondaryEl) : GetSecondaryElementColor(primaryEl);

                // Escolhe o melhor prefab base de terceiros para as 8 magias de validação e cada arquétipo
                GameObject baseSrc = PickBestBasePrefab(spell, baseProjectile, baseFlamethrower, baseRain, baseTornado,
                    baseShield, baseBeam, baseSolarSlash, baseMeteor, baseBlackHole, baseWhiteHole,
                    baseAreaGeneric, baseDash, baseSelfBuff, baseSummon, baseNova);

                float scaleMult = PickVariantScale(spell);
                string folder = isFusion ? "Fusions" : GetFolderName(primaryEl);
                string variantKey = isFusion
                    ? $"VFX_{spell.archetype}_{primaryEl}_{secondaryEl}"
                    : $"VFX_{spell.archetype}_{GetFolderName(primaryEl)}";

                // Dedica variantes exclusivas para as 8 magias principais de validação
                if (IsCoreValidationSpell(spell.spellId))
                    variantKey = $"VFX_Core_{spell.spellId}";

                string variantPath = $"{VfxVariantsRoot}/{folder}/{variantKey}.prefab";
                if (!variantCache.TryGetValue(variantPath, out GameObject variantPrefab))
                {
                    variantPrefab = CreateOrUpdateVfxVariant(baseSrc, variantPath, colA, colB, scaleMult);
                    variantCache[variantPath] = variantPrefab;
                }

                if (variantPrefab != null)
                {
                    spell.visualPrefab = variantPrefab;
                    boundVfx++;
                }

                if (impactVariantsByElem.TryGetValue(primaryEl, out GameObject impVar) && impVar != null)
                {
                    spell.impactPrefab = impVar;
                }

                // Vincula os 4 canais de SpellAudioProfile por elemento
                spell.audioProfile = BuildAudioProfileForSpell(spell, primaryEl, audioLib);
                boundAudio++;

                EditorUtility.SetDirty(spell);
            }

            // 6. Vincular VFX da SpellClashRecipe (Buraco Negro vs Buraco Branco)
            if (catalog.clashRecipes != null)
            {
                for (int i = 0; i < catalog.clashRecipes.Count; i++)
                {
                    SpellClashRecipe recipe = catalog.clashRecipes[i];
                    if (recipe == null) continue;
                    string clashVarPath = $"{VfxVariantsRoot}/Fusions/VFX_Clash_BlackWhiteHole.prefab";
                    recipe.clashVfxPrefab = CreateOrUpdateVfxVariant(baseClashWave, clashVarPath, new Color(0.75f, 0.45f, 1.0f, 1f), Color.white, 1.8f);
                    EditorUtility.SetDirty(recipe);
                }
            }

            // 7. Vincular PlayerMovementAudioController no NetworkMagePlayer.prefab
            BindMovementAudioOnPlayerPrefab(audioLib);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[BindVfxAndAudio] SUCESSO! Variantes criadas={variantCache.Count + impactVariantsByElem.Count}, Magias com VFX={boundVfx}/189, Magias com SFX={boundAudio}/189, PlayerPrefab atualizado!");
        }

        private static bool IsCoreValidationSpell(string id)
        {
            return id == "bola_de_fogo" || id == "lanca_chamas" || id == "diluvio" || id == "muralha" ||
                   id == "corte_solar" || id == "meteoro" || id == "buraco_negro" || id == "buraco_branco";
        }

        private static GameObject PickBestBasePrefab(
            SpellData spell, GameObject proj, GameObject flame, GameObject rain, GameObject tornado,
            GameObject shield, GameObject beam, GameObject slash, GameObject meteor, GameObject bh, GameObject wh,
            GameObject area, GameObject dash, GameObject buff, GameObject summon, GameObject nova)
        {
            switch (spell.spellId)
            {
                case "lanca_chamas":  return flame ?? proj;
                case "diluvio":       return rain ?? area;
                case "tornado":       return tornado ?? area;
                case "corte_solar":   return slash ?? beam;
                case "meteoro":       return meteor ?? proj;
                case "buraco_negro":  return bh ?? nova;
                case "buraco_branco": return wh ?? nova;
                case "muralha":       return shield ?? area;
                case "bola_de_fogo":  return proj;
            }

            switch (spell.archetype)
            {
                case SpellArchetype.Projectile:   return proj;
                case SpellArchetype.Beam:         return (spell.interactionTags & SpellInteractionTag.Cutting) != 0 ? (slash ?? beam) : beam;
                case SpellArchetype.AreaGround:   return (spell.interactionTags & SpellInteractionTag.Wind) != 0 ? (tornado ?? area) : area;
                case SpellArchetype.Barrier:      return shield;
                case SpellArchetype.Singularity:  return (spell.interactionTags & SpellInteractionTag.GravityPush) != 0 ? (wh ?? bh) : bh;
                case SpellArchetype.DashMovement: return dash;
                case SpellArchetype.SelfBuff:     return buff;
                case SpellArchetype.Summon:       return summon;
                case SpellArchetype.Nova:         return nova;
                default:                          return proj;
            }
        }

        private static float PickVariantScale(SpellData spell)
        {
            if (spell.spellId == "meteoro") return 1.6f;
            if (spell.spellId == "buraco_negro" || spell.spellId == "buraco_branco") return 1.45f;
            if (spell.spellId == "muralha") return 1.5f;
            if (spell.spellId == "corte_solar") return 1.35f;
            return 1.0f;
        }

        /// <summary>
        /// Cria uma Prefab Variant a partir do prefab original de terceiros (NUNCA modifica o original!)
        /// e aplica gradiente de cor entre primaryColor e secondaryColor em todos os ParticleSystems filhos.
        /// </summary>
        private static GameObject CreateOrUpdateVfxVariant(GameObject basePrefab, string variantPath, Color primary, Color secondary, float scaleMult)
        {
            if (basePrefab == null) return null;

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            if (instance == null) return null;

            try
            {
                instance.name = Path.GetFileNameWithoutExtension(variantPath);
                instance.transform.localScale = basePrefab.transform.localScale * scaleMult;

                ParticleSystem[] systems = instance.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    ParticleSystem ps = systems[i];
                    var main = ps.main;
                    main.playOnAwake = true;
                    // Combina cor primária e secundária (para elementos puros e fusões duplas/triplas!)
                    Color cA = new Color(primary.r, primary.g, primary.b, main.startColor.color.a > 0.05f ? main.startColor.color.a : 1f);
                    Color cB = new Color(secondary.r, secondary.g, secondary.b, cA.a);
                    main.startColor = new ParticleSystem.MinMaxGradient(cA, cB);
                }

                // Remove qualquer AudioSource embutido no prefab de terceiro para centralizar 100% no AudioPoolService!
                AudioSource[] embeddedAudio = instance.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < embeddedAudio.Length; i++)
                {
                    embeddedAudio[i].enabled = false;
                    embeddedAudio[i].playOnAwake = false;
                }

                GameObject savedVariant = PrefabUtility.SaveAsPrefabAsset(instance, variantPath);
                return savedVariant;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private sealed class AudioLibrary
        {
            public Dictionary<ElementType, AudioClip> CastByElem = new Dictionary<ElementType, AudioClip>();
            public Dictionary<ElementType, AudioClip> LaunchByElem = new Dictionary<ElementType, AudioClip>();
            public Dictionary<ElementType, AudioClip> LoopByElem = new Dictionary<ElementType, AudioClip>();
            public Dictionary<ElementType, AudioClip> ImpactByElem = new Dictionary<ElementType, AudioClip>();
            public AudioClip[] Footsteps;
            public AudioClip Dash;
            public AudioClip FlightLoop;
        }

        private static AudioLibrary LoadAudioLibrary()
        {
            AudioLibrary lib = new AudioLibrary();

            // Reaproveitamento dos clipes reais de A.M.P. DEMO + Vefects Shockwaves + Loops sintetizados
            AudioClip fireCast  = LoadClip($"{AmpAudioDir}/AMP_Fire_Cast_04.wav");
            AudioClip fireImp   = LoadClip($"{AmpAudioDir}/AMP_Fire_Impact_01.wav");
            AudioClip waterCast = LoadClip($"{AmpAudioDir}/AMP_Water_Cast_06.wav");
            AudioClip waterImp  = LoadClip($"{AmpAudioDir}/AMP_Water_Impact_02.wav");
            AudioClip earthCast = LoadClip($"{AmpAudioDir}/AMP_Earth_Cast_02.wav");
            AudioClip earthImp  = LoadClip($"{AmpAudioDir}/AMP_Earth_Impact_01.wav");
            AudioClip windCast  = LoadClip($"{AmpAudioDir}/AMP_Wind_Cast_02.wav");
            AudioClip windImp   = LoadClip($"{AmpAudioDir}/AMP_Wind_Impact_01.wav");
            AudioClip lightCast = LoadClip($"{AmpAudioDir}/AMP_Lightning_Cast_05.wav");
            AudioClip lightImp  = LoadClip($"{AmpAudioDir}/AMP_Lightning_Impact_06.wav");
            AudioClip darkCast  = LoadClip($"{AmpAudioDir}/Dark_magic_03.wav");
            AudioClip debuffImp = LoadClip($"{AmpAudioDir}/AMP_DeBuff_06.wav");
            AudioClip genCast   = LoadClip($"{AmpAudioDir}/AMP_Cast_General_01.wav");
            AudioClip shock500  = LoadClip($"{VefectsAudioDir}/SFX_Vefects_Shockwave_03_500ms.wav");
            AudioClip shock1s   = LoadClip($"{VefectsAudioDir}/SFX_Vefects_Shockwave_08_1s.wav");
            AudioClip shock2s   = LoadClip($"{VefectsAudioDir}/SFX_Vefects_Shockwave_15_2s.wav");

            lib.CastByElem[ElementType.Ignis]  = fireCast ?? genCast;
            lib.CastByElem[ElementType.Aqua]   = waterCast ?? genCast;
            lib.CastByElem[ElementType.Terra]  = earthCast ?? genCast;
            lib.CastByElem[ElementType.Ventus] = windCast ?? genCast;
            lib.CastByElem[ElementType.Gravis] = darkCast ?? genCast;
            lib.CastByElem[ElementType.Lux]    = lightCast ?? genCast;
            lib.CastByElem[ElementType.Umbra]  = darkCast ?? genCast;

            lib.LaunchByElem[ElementType.Ignis]  = shock500 ?? fireCast;
            lib.LaunchByElem[ElementType.Aqua]   = waterCast ?? shock500;
            lib.LaunchByElem[ElementType.Terra]  = shock1s ?? earthCast;
            lib.LaunchByElem[ElementType.Ventus] = windCast ?? shock500;
            lib.LaunchByElem[ElementType.Gravis] = shock2s ?? darkCast;
            lib.LaunchByElem[ElementType.Lux]    = lightCast ?? shock500;
            lib.LaunchByElem[ElementType.Umbra]  = darkCast ?? shock1s;

            lib.ImpactByElem[ElementType.Ignis]  = fireImp ?? shock1s;
            lib.ImpactByElem[ElementType.Aqua]   = waterImp ?? shock500;
            lib.ImpactByElem[ElementType.Terra]  = earthImp ?? shock1s;
            lib.ImpactByElem[ElementType.Ventus] = windImp ?? shock500;
            lib.ImpactByElem[ElementType.Gravis] = shock2s ?? debuffImp;
            lib.ImpactByElem[ElementType.Lux]    = lightImp ?? shock500;
            lib.ImpactByElem[ElementType.Umbra]  = debuffImp ?? shock1s;

            string pDir = PlaceholderSfxGenerator.PlaceholderDir;
            lib.LoopByElem[ElementType.Ignis]  = LoadClip($"{pDir}/Spell_Loop_Ignis.wav");
            lib.LoopByElem[ElementType.Aqua]   = LoadClip($"{pDir}/Spell_Loop_Aqua.wav");
            lib.LoopByElem[ElementType.Terra]  = LoadClip($"{pDir}/Spell_Loop_Terra.wav");
            lib.LoopByElem[ElementType.Ventus] = LoadClip($"{pDir}/Spell_Loop_Ventus.wav");
            lib.LoopByElem[ElementType.Gravis] = LoadClip($"{pDir}/Spell_Loop_Gravis.wav");
            lib.LoopByElem[ElementType.Lux]    = LoadClip($"{pDir}/Spell_Loop_Lux.wav");
            lib.LoopByElem[ElementType.Umbra]  = LoadClip($"{pDir}/Spell_Loop_Umbra.wav");

            lib.Footsteps = new[]
            {
                LoadClip($"{pDir}/Footstep_01.wav"),
                LoadClip($"{pDir}/Footstep_02.wav"),
                LoadClip($"{pDir}/Footstep_03.wav"),
                LoadClip($"{pDir}/Footstep_04.wav")
            };
            lib.Dash = LoadClip($"{pDir}/Player_Dash.wav");
            lib.FlightLoop = LoadClip($"{pDir}/Player_Flight_Loop.wav");

            return lib;
        }

        private static SpellAudioProfile BuildAudioProfileForSpell(SpellData spell, ElementType primaryEl, AudioLibrary lib)
        {
            SpellAudioProfile prof = SpellAudioProfile.Default;
            lib.CastByElem.TryGetValue(primaryEl, out prof.castClip);
            lib.LaunchByElem.TryGetValue(primaryEl, out prof.launchClip);
            lib.LoopByElem.TryGetValue(primaryEl, out prof.loopEffectClip);
            lib.ImpactByElem.TryGetValue(primaryEl, out prof.hitImpactClip);

            // Varia timbre/pitch sutilmente conforme o peso do elemento
            if (primaryEl == ElementType.Gravis || primaryEl == ElementType.Terra)
            {
                prof.minPitch = 0.80f;
                prof.maxPitch = 0.94f;
            }
            else if (primaryEl == ElementType.Lux || primaryEl == ElementType.Ventus)
            {
                prof.minPitch = 1.02f;
                prof.maxPitch = 1.18f;
            }
            else
            {
                prof.minPitch = 0.92f;
                prof.maxPitch = 1.08f;
            }

            prof.volume = spell.elements != null && spell.elements.Length >= 3 ? 0.92f : 0.82f;
            prof.loopVolume = 0.45f;
            prof.loopFadeOutSeconds = 0.30f;
            return prof;
        }

        private static void BindMovementAudioOnPlayerPrefab(AudioLibrary lib)
        {
            if (!File.Exists(PlayerPrefabPath)) return;
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null) return;

            try
            {
                PlayerMovementAudioController ctrl = root.GetComponent<PlayerMovementAudioController>();
                if (ctrl == null) ctrl = root.AddComponent<PlayerMovementAudioController>();

                SerializedObject so = new SerializedObject(ctrl);
                SerializedProperty stepsProp = so.FindProperty("footstepClips");
                if (stepsProp != null && lib.Footsteps != null)
                {
                    stepsProp.arraySize = lib.Footsteps.Length;
                    for (int i = 0; i < lib.Footsteps.Length; i++)
                        stepsProp.GetArrayElementAtIndex(i).objectReferenceValue = lib.Footsteps[i];
                }
                SerializedProperty dashProp = so.FindProperty("dashClip");
                if (dashProp != null) dashProp.objectReferenceValue = lib.Dash;
                SerializedProperty flightProp = so.FindProperty("flightLoopClip");
                if (flightProp != null) flightProp.objectReferenceValue = lib.FlightLoop;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static string GetFolderName(ElementType el) => el == ElementType.Ventus ? "Aer" : el.ToString();

        private static Color GetPrimaryElementColor(ElementType el)
        {
            switch (el)
            {
                case ElementType.Ignis:  return new Color(1.0f, 0.32f, 0.06f, 1f);  // Laranja / Vermelho vibrante
                case ElementType.Aqua:   return new Color(0.10f, 0.68f, 1.0f, 1f);  // Azul / Ciano
                case ElementType.Terra:  return new Color(0.68f, 0.44f, 0.18f, 1f); // Marrom / Âmbar terroso
                case ElementType.Ventus: return new Color(0.75f, 1.0f, 0.90f, 1f);  // Branco / Verde-água translúcido
                case ElementType.Gravis: return new Color(0.36f, 0.12f, 0.78f, 1f); // Roxo escuro / Índigo
                case ElementType.Lux:    return new Color(1.0f, 0.92f, 0.32f, 1f);  // Amarelo dourado / Branco HDR
                case ElementType.Umbra:  return new Color(0.28f, 0.06f, 0.45f, 1f); // Preto / Roxo neon escuro
                default:                 return Color.white;
            }
        }

        private static Color GetSecondaryElementColor(ElementType el)
        {
            switch (el)
            {
                case ElementType.Ignis:  return new Color(1.0f, 0.08f, 0.02f, 1f);
                case ElementType.Aqua:   return new Color(0.05f, 0.35f, 0.95f, 1f);
                case ElementType.Terra:  return new Color(0.42f, 0.25f, 0.10f, 1f);
                case ElementType.Ventus: return new Color(0.95f, 1.0f, 1.0f, 1f);
                case ElementType.Gravis: return new Color(0.16f, 0.04f, 0.42f, 1f);
                case ElementType.Lux:    return new Color(1.0f, 1.0f, 0.92f, 1f);
                case ElementType.Umbra:  return new Color(0.05f, 0.02f, 0.08f, 1f);
                default:                 return Color.white;
            }
        }

        private static GameObject LoadPrefab(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
        private static AudioClip LoadClip(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        private static void EnsureDir(string dir) { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); }
    }
}
#endif
