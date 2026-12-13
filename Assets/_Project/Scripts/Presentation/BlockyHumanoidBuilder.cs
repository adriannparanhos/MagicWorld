using MagicWorld.Profile;
using UnityEngine;

namespace MagicWorld.Presentation
{
    public sealed class OrbitingTiaraSpinner : MonoBehaviour
    {
        private void Update() => transform.Rotate(Vector3.up, 65f * Time.deltaTime, Space.Self);
    }

    /// <summary>
    /// Construtor procedural de personagem humanoide articulado em blocos (estilo Voxel Anime):
    /// suporta MageProfileData (gênero, pele, olhos, 10 estilos de cabelo em blocos — 5 masc / 5 fem,
    /// 8 cores de cabelo, Sem Chapéu ou 5 chapéus distintos, e 5 cajados distintos).
    /// </summary>
    public static class BlockyHumanoidBuilder
    {
        public static BlockyCharacterAnimator BuildUnder(
            Transform parent,
            string rigName,
            Color robeColor,
            Color accentColor,
            Color crystalColor,
            bool hideHeadForFirstPerson,
            bool includeStaffInHand,
            float rootOffsetY = -0.9f)
        {
            return BuildFromProfile(parent, rigName, new MageProfileData(), robeColor, accentColor, hideHeadForFirstPerson, includeStaffInHand, rootOffsetY);
        }

        public static BlockyCharacterAnimator BuildFromProfile(
            Transform parent,
            string rigName,
            MageProfileData profile,
            Color robeColor,
            Color accentColor,
            bool hideHeadForFirstPerson,
            bool includeStaffInHand,
            float rootOffsetY = -0.9f)
        {
            if (profile == null) profile = new MageProfileData();
            profile.Sanitize();

            Transform existing = parent.Find(rigName);
            if (existing != null)
            {
                if (Application.isPlaying) Object.Destroy(existing.gameObject);
                else Object.DestroyImmediate(existing.gameObject);
            }

            GameObject root = new GameObject(rigName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0f, rootOffsetY, 0f);
            root.transform.localRotation = Quaternion.identity;

            bool isFemale = profile.gender == MageGender.Female;
            bool wearingHat = profile.hatIndex >= 0;

            Material robeMat = CreateLitMat(robeColor);
            Material skinMat = CreateLitMat(profile.GetSkinColor());
            Material eyeMat = CreateLitMat(profile.GetEyeColor(), emissive: true, emissMult: 1.2f);
            Material hairMat = CreateLitMat(profile.GetHairColor());
            Material darkMat = CreateLitMat(new Color(0.14f, 0.14f, 0.18f));
            Material accentMat = CreateLitMat(accentColor);

            // 1. Torso + Cinto
            float torsoW = isFemale ? 0.46f : 0.54f;
            CreateBlock("Torso", root.transform, new Vector3(0f, 0.96f, 0f), new Vector3(torsoW, 0.64f, 0.29f), robeMat);
            CreateBlock("Belt", root.transform, new Vector3(0f, 0.72f, 0f), new Vector3(torsoW + 0.04f, 0.09f, 0.32f), accentMat);
            if (isFemale)
                CreateBlock("TunicFlare", root.transform, new Vector3(0f, 0.58f, 0f), new Vector3(0.54f, 0.22f, 0.34f), robeMat);

            // 2. HeadPivot + Cabeça + Olhos + 10 Estilos de Cabelo + Chapéu (opcional)
            Transform headPivot = CreatePivot("HeadPivot", root.transform, new Vector3(0f, 1.28f, 0f));
            CreateBlock("Head", headPivot, new Vector3(0f, 0.24f, 0f), new Vector3(0.46f, 0.46f, 0.46f), skinMat);
            CreateBlock("LeftEye", headPivot, new Vector3(-0.10f, 0.27f, 0.236f), new Vector3(0.08f, 0.08f, 0.02f), eyeMat);
            CreateBlock("RightEye", headPivot, new Vector3(0.10f, 0.27f, 0.236f), new Vector3(0.08f, 0.08f, 0.02f), eyeMat);

            BuildHair(headPivot, isFemale, profile.hairStyleIndex, wearingHat, hairMat, accentMat);
            if (wearingHat)
                BuildHat(headPivot, profile.hatIndex, robeMat, accentMat, darkMat);

            // 3. Braços + Cajado
            float armX = isFemale ? 0.33f : 0.38f;
            float armW = isFemale ? 0.17f : 0.20f;
            Transform leftArmPivot = CreatePivot("LeftArmPivot", root.transform, new Vector3(-armX, 1.22f, 0f));
            CreateBlock("LeftArm", leftArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(armW, 0.58f, armW), robeMat);
            CreateBlock("LeftHand", leftArmPivot, new Vector3(0f, -0.56f, 0f), new Vector3(armW - 0.02f, 0.12f, armW - 0.02f), skinMat);

            Transform rightArmPivot = CreatePivot("RightArmPivot", root.transform, new Vector3(armX, 1.22f, 0f));
            CreateBlock("RightArm", rightArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(armW, 0.58f, armW), robeMat);
            CreateBlock("RightHand", rightArmPivot, new Vector3(0f, -0.56f, 0f), new Vector3(armW - 0.02f, 0.12f, armW - 0.02f), skinMat);
            if (includeStaffInHand)
                BlockyStaffBuilder.BuildHeldStaff(rightArmPivot, profile.staffIndex);

            // 4. Pernas
            Transform leftLegPivot = CreatePivot("LeftLegPivot", root.transform, new Vector3(-0.14f, 0.64f, 0f));
            CreateBlock("LeftLeg", leftLegPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.21f, 0.64f, 0.21f), darkMat);

            Transform rightLegPivot = CreatePivot("RightLegPivot", root.transform, new Vector3(0.14f, 0.64f, 0f));
            CreateBlock("RightLeg", rightLegPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.21f, 0.64f, 0.21f), darkMat);

            BlockyCharacterAnimator anim = root.AddComponent<BlockyCharacterAnimator>();
            anim.ConfigurePivots(headPivot, leftArmPivot, rightArmPivot, leftLegPivot, rightLegPivot, hideHeadForFirstPerson);
            return anim;
        }

        private static void BuildHair(Transform headPivot, bool isFemale, int styleIndex, bool wearingHat, Material hairMat, Material tieMat)
        {
            // Base superior e traseira (compacta sob chapéus para evitar clipping)
            CreateBlock("HairCap", headPivot, new Vector3(0f, 0.46f, -0.01f), new Vector3(0.48f, 0.07f, 0.48f), hairMat);
            CreateBlock("HairBackBase", headPivot, new Vector3(0f, 0.28f, -0.23f), new Vector3(0.48f, 0.36f, 0.07f), hairMat);

            if (!isFemale)
            {
                switch (styleIndex)
                {
                    case 0: // Espetado Shonen
                        CreateBlock("BangL", headPivot, new Vector3(-0.12f, 0.40f, 0.24f), new Vector3(0.14f, 0.12f, 0.06f), hairMat);
                        CreateBlock("BangR", headPivot, new Vector3(0.12f, 0.41f, 0.24f), new Vector3(0.14f, 0.10f, 0.06f), hairMat);
                        if (!wearingHat)
                        {
                            CreateBlock("Spike1", headPivot, new Vector3(0f, 0.56f, 0.06f), new Vector3(0.14f, 0.16f, 0.14f), hairMat, new Vector3(18f, 0f, 0f));
                            CreateBlock("Spike2", headPivot, new Vector3(-0.16f, 0.54f, -0.04f), new Vector3(0.12f, 0.15f, 0.14f), hairMat, new Vector3(-12f, 0f, 22f));
                            CreateBlock("Spike3", headPivot, new Vector3(0.16f, 0.54f, -0.04f), new Vector3(0.12f, 0.15f, 0.14f), hairMat, new Vector3(-12f, 0f, -22f));
                            CreateBlock("SpikeBack", headPivot, new Vector3(0f, 0.50f, -0.22f), new Vector3(0.24f, 0.14f, 0.12f), hairMat, new Vector3(-28f, 0f, 0f));
                        }
                        break;

                    case 1: // Franja Lateral Anime
                        CreateBlock("SideBangMain", headPivot, new Vector3(-0.06f, 0.38f, 0.24f), new Vector3(0.32f, 0.14f, 0.06f), hairMat, new Vector3(0f, 0f, 12f));
                        CreateBlock("SideLockL", headPivot, new Vector3(-0.24f, 0.24f, 0.08f), new Vector3(0.07f, 0.32f, 0.22f), hairMat);
                        CreateBlock("SideLockR", headPivot, new Vector3(0.24f, 0.30f, 0.02f), new Vector3(0.06f, 0.22f, 0.18f), hairMat);
                        break;

                    case 2: // Topete / Undercut
                        if (!wearingHat)
                        {
                            CreateBlock("Pompadour", headPivot, new Vector3(0f, 0.53f, 0.06f), new Vector3(0.34f, 0.13f, 0.44f), hairMat, new Vector3(8f, 0f, 0f));
                            CreateBlock("PompadourFront", headPivot, new Vector3(0f, 0.49f, 0.24f), new Vector3(0.30f, 0.10f, 0.10f), hairMat);
                        }
                        else
                        {
                            CreateBlock("UndercutBang", headPivot, new Vector3(0f, 0.42f, 0.24f), new Vector3(0.34f, 0.08f, 0.05f), hairMat);
                        }
                        break;

                    case 3: // Médio Bagunçado
                        CreateBlock("MessyBackLong", headPivot, new Vector3(0f, 0.08f, -0.24f), new Vector3(0.50f, 0.24f, 0.10f), hairMat);
                        CreateBlock("MessySideL", headPivot, new Vector3(-0.24f, 0.20f, 0.02f), new Vector3(0.08f, 0.36f, 0.26f), hairMat);
                        CreateBlock("MessySideR", headPivot, new Vector3(0.24f, 0.20f, 0.02f), new Vector3(0.08f, 0.36f, 0.26f), hairMat);
                        CreateBlock("MessyBang1", headPivot, new Vector3(-0.10f, 0.39f, 0.24f), new Vector3(0.16f, 0.13f, 0.06f), hairMat);
                        CreateBlock("MessyBang2", headPivot, new Vector3(0.11f, 0.40f, 0.24f), new Vector3(0.15f, 0.11f, 0.06f), hairMat);
                        break;

                    case 4: // Rabo Baixo
                        CreateBlock("LowTailTie", headPivot, new Vector3(0f, 0.12f, -0.27f), new Vector3(0.12f, 0.08f, 0.08f), tieMat);
                        CreateBlock("LowTail", headPivot, new Vector3(0f, -0.06f, -0.30f), new Vector3(0.14f, 0.32f, 0.12f), hairMat);
                        CreateBlock("LowTailBang", headPivot, new Vector3(0f, 0.41f, 0.24f), new Vector3(0.42f, 0.09f, 0.05f), hairMat);
                        break;
                }
            }
            else
            {
                switch (styleIndex)
                {
                    case 0: // Longo Liso
                        CreateBlock("BangStraight", headPivot, new Vector3(0f, 0.40f, 0.24f), new Vector3(0.46f, 0.11f, 0.06f), hairMat);
                        CreateBlock("LongBack", headPivot, new Vector3(0f, -0.10f, -0.24f), new Vector3(0.48f, 0.62f, 0.10f), hairMat);
                        CreateBlock("LongSideL", headPivot, new Vector3(-0.24f, 0.12f, 0.04f), new Vector3(0.08f, 0.50f, 0.22f), hairMat);
                        CreateBlock("LongSideR", headPivot, new Vector3(0.24f, 0.12f, 0.04f), new Vector3(0.08f, 0.50f, 0.22f), hairMat);
                        break;

                    case 1: // Maria-Chiquinha
                        CreateBlock("TwinBang", headPivot, new Vector3(0f, 0.40f, 0.24f), new Vector3(0.44f, 0.11f, 0.06f), hairMat);
                        CreateBlock("TieL", headPivot, new Vector3(-0.28f, 0.34f, -0.04f), new Vector3(0.08f, 0.09f, 0.09f), tieMat);
                        CreateBlock("TieR", headPivot, new Vector3(0.28f, 0.34f, -0.04f), new Vector3(0.08f, 0.09f, 0.09f), tieMat);
                        CreateBlock("TwinTailL", headPivot, new Vector3(-0.34f, 0.02f, -0.06f), new Vector3(0.14f, 0.62f, 0.14f), hairMat, new Vector3(0f, 0f, -8f));
                        CreateBlock("TwinTailR", headPivot, new Vector3(0.34f, 0.02f, -0.06f), new Vector3(0.14f, 0.62f, 0.14f), hairMat, new Vector3(0f, 0f, 8f));
                        break;

                    case 2: // Rabo de Cavalo Alto
                        CreateBlock("HighTailBang", headPivot, new Vector3(0f, 0.40f, 0.24f), new Vector3(0.42f, 0.11f, 0.06f), hairMat);
                        float tailY = wearingHat ? 0.30f : 0.44f;
                        CreateBlock("HighTailTie", headPivot, new Vector3(0f, tailY, -0.28f), new Vector3(0.13f, 0.10f, 0.10f), tieMat);
                        CreateBlock("HighTailFlow", headPivot, new Vector3(0f, tailY - 0.32f, -0.35f), new Vector3(0.18f, 0.56f, 0.14f), hairMat, new Vector3(12f, 0f, 0f));
                        break;

                    case 3: // Corte Chanel / Bob
                        CreateBlock("BobBang", headPivot, new Vector3(0f, 0.40f, 0.24f), new Vector3(0.46f, 0.10f, 0.06f), hairMat);
                        CreateBlock("BobSideL", headPivot, new Vector3(-0.25f, 0.20f, 0.02f), new Vector3(0.10f, 0.40f, 0.34f), hairMat);
                        CreateBlock("BobSideR", headPivot, new Vector3(0.25f, 0.20f, 0.02f), new Vector3(0.10f, 0.40f, 0.34f), hairMat);
                        CreateBlock("BobBack", headPivot, new Vector3(0f, 0.12f, -0.24f), new Vector3(0.50f, 0.24f, 0.10f), hairMat);
                        break;

                    case 4: // Trança Lateral
                        CreateBlock("BraidBang", headPivot, new Vector3(0.05f, 0.40f, 0.24f), new Vector3(0.38f, 0.11f, 0.06f), hairMat);
                        CreateBlock("BraidSideR", headPivot, new Vector3(0.24f, 0.22f, 0.02f), new Vector3(0.08f, 0.34f, 0.24f), hairMat);
                        CreateBlock("BraidSeg1", headPivot, new Vector3(-0.24f, 0.16f, 0.10f), new Vector3(0.12f, 0.24f, 0.12f), hairMat);
                        CreateBlock("BraidSeg2", headPivot, new Vector3(-0.22f, -0.06f, 0.15f), new Vector3(0.11f, 0.24f, 0.11f), hairMat);
                        CreateBlock("BraidTie", headPivot, new Vector3(-0.22f, -0.20f, 0.16f), new Vector3(0.12f, 0.07f, 0.12f), tieMat);
                        CreateBlock("BraidTip", headPivot, new Vector3(-0.22f, -0.30f, 0.16f), new Vector3(0.09f, 0.14f, 0.09f), hairMat);
                        break;
                }
            }
        }

        private static void BuildHat(Transform headPivot, int hatIndex, Material robeMat, Material accentMat, Material darkMat)
        {
            switch (hatIndex)
            {
                case 0: // Pontudo Clássico
                    CreateBlock("HatBrim", headPivot, new Vector3(0f, 0.50f, 0f), new Vector3(0.76f, 0.06f, 0.76f), robeMat);
                    CreateBlock("HatBand", headPivot, new Vector3(0f, 0.56f, 0f), new Vector3(0.48f, 0.07f, 0.48f), accentMat);
                    CreateBlock("HatMid", headPivot, new Vector3(0f, 0.70f, -0.02f), new Vector3(0.36f, 0.22f, 0.36f), robeMat);
                    CreateBlock("HatTip", headPivot, new Vector3(0f, 0.88f, -0.06f), new Vector3(0.20f, 0.20f, 0.20f), robeMat);
                    break;

                case 1: // Capuz Arcano
                    CreateBlock("HoodTop", headPivot, new Vector3(0f, 0.52f, -0.02f), new Vector3(0.58f, 0.10f, 0.60f), robeMat);
                    CreateBlock("HoodBack", headPivot, new Vector3(0f, 0.24f, -0.29f), new Vector3(0.58f, 0.56f, 0.10f), robeMat);
                    CreateBlock("HoodL", headPivot, new Vector3(-0.29f, 0.24f, -0.02f), new Vector3(0.08f, 0.54f, 0.56f), robeMat);
                    CreateBlock("HoodR", headPivot, new Vector3(0.29f, 0.24f, -0.02f), new Vector3(0.08f, 0.54f, 0.56f), robeMat);
                    CreateBlock("HoodTrim", headPivot, new Vector3(0f, 0.50f, 0.27f), new Vector3(0.58f, 0.06f, 0.06f), accentMat);
                    break;

                case 2: // Coroa Rúnica
                    Material gemMat = CreateLitMat(new Color(0.15f, 0.90f, 1.0f), emissive: true, emissMult: 1.8f);
                    CreateBlock("CrownRing", headPivot, new Vector3(0f, 0.51f, 0f), new Vector3(0.52f, 0.08f, 0.52f), accentMat);
                    CreateBlock("CrownSpikeF", headPivot, new Vector3(0f, 0.61f, 0.23f), new Vector3(0.10f, 0.16f, 0.06f), accentMat);
                    CreateBlock("CrownSpikeL", headPivot, new Vector3(-0.23f, 0.59f, 0f), new Vector3(0.06f, 0.12f, 0.10f), accentMat);
                    CreateBlock("CrownSpikeR", headPivot, new Vector3(0.23f, 0.59f, 0f), new Vector3(0.06f, 0.12f, 0.10f), accentMat);
                    CreateBlock("CrownGem", headPivot, new Vector3(0f, 0.58f, 0.27f), new Vector3(0.09f, 0.09f, 0.04f), gemMat);
                    break;

                case 3: // Chapéu de Aba Larga (Witch Hat)
                    CreateBlock("WideBrim", headPivot, new Vector3(0f, 0.50f, 0f), new Vector3(1.04f, 0.05f, 1.04f), darkMat);
                    CreateBlock("WideBand", headPivot, new Vector3(0f, 0.56f, 0f), new Vector3(0.52f, 0.09f, 0.52f), accentMat);
                    CreateBlock("WideCone1", headPivot, new Vector3(0f, 0.72f, -0.02f), new Vector3(0.40f, 0.24f, 0.40f), darkMat);
                    CreateBlock("WideCone2", headPivot, new Vector3(0f, 0.90f, -0.08f), new Vector3(0.24f, 0.22f, 0.24f), darkMat);
                    CreateBlock("WideTip", headPivot, new Vector3(0f, 1.04f, -0.16f), new Vector3(0.14f, 0.14f, 0.18f), darkMat);
                    break;

                case 4: // Tiara de Cristais Flutuantes
                    Material crystalMat = CreateLitMat(new Color(0.75f, 0.35f, 1.0f), emissive: true, emissMult: 2.0f);
                    GameObject orbit = new GameObject("CrystalTiaraOrbit");
                    orbit.transform.SetParent(headPivot, false);
                    orbit.transform.localPosition = new Vector3(0f, 0.60f, 0f);
                    orbit.AddComponent<OrbitingTiaraSpinner>();
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i * (Mathf.PI * 2f / 5f);
                        CreateBlock($"Crystal_{i}", orbit.transform, new Vector3(Mathf.Cos(a) * 0.36f, 0f, Mathf.Sin(a) * 0.36f), new Vector3(0.09f, 0.15f, 0.09f), crystalMat);
                    }
                    break;
            }
        }

        private static Transform CreatePivot(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void CreateBlock(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = localPos;
            cube.transform.localRotation = Quaternion.Euler(euler);
            cube.transform.localScale = scale;

            Collider col = cube.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }

            MeshRenderer mr = cube.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
        }

        private static Material CreateLitMat(Color col, bool emissive = false, float emissMult = 2.0f)
        {
            Shader sh = Shader.Find("MagicWorld/CharacterAnimeToon")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
            Material mat = new Material(sh);
            mat.color = col;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", col * emissMult);
            }
            return mat;
        }
    }
}
