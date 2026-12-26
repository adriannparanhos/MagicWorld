using MagicWorld.Profile;
using UnityEngine;

namespace MagicWorld.Presentation
{
    /// <summary>
    /// Construtor de avatar de mago: carrega o modelo estilizado humanoide 3D criado no Blender
    /// (Resources/Characters/PF_Mage_Female + PF_ArcaneStaff) mantendo 100% compatibilidade com
    /// NetworkMagePlayer, MenuDioramaController, BotMageController e PlayerProfileApplier.
    /// </summary>
    public static class BlockyHumanoidBuilder
    {
        private static GameObject _cachedMagePrefab;
        private static GameObject _cachedStaffPrefab;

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

            if (_cachedMagePrefab == null)
                _cachedMagePrefab = Resources.Load<GameObject>("Characters/PF_Mage_Female");

            if (_cachedMagePrefab != null)
            {
                return BuildStylizedFemaleMage(parent, rigName, _cachedMagePrefab, profile, robeColor, accentColor, hideHeadForFirstPerson, includeStaffInHand, rootOffsetY);
            }

            return BuildLegacyFallback(parent, rigName, profile, robeColor, accentColor, hideHeadForFirstPerson, includeStaffInHand, rootOffsetY);
        }

        private static BlockyCharacterAnimator BuildStylizedFemaleMage(
            Transform parent,
            string rigName,
            GameObject magePrefab,
            MageProfileData profile,
            Color robeColor,
            Color accentColor,
            bool hideHeadForFirstPerson,
            bool includeStaffInHand,
            float rootOffsetY)
        {
            GameObject root = Object.Instantiate(magePrefab, parent, false);
            root.name = rigName;
            root.transform.localPosition = new Vector3(0f, rootOffsetY, 0f);
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one * 1.04f;

            // Garante que o Animator Humanoid esteja ativo com AC_Mage_Female.controller (nunca congelada em A-pose!)
            Animator existingUnityAnim = root.GetComponentInChildren<Animator>(true);
            if (existingUnityAnim != null)
            {
                if (existingUnityAnim.runtimeAnimatorController == null)
                {
                    RuntimeAnimatorController ctrl = Resources.Load<RuntimeAnimatorController>("Characters/AC_Mage_Female");
                    if (ctrl != null) existingUnityAnim.runtimeAnimatorController = ctrl;
                }
                existingUnityAnim.applyRootMotion = false;
                existingUnityAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                existingUnityAnim.enabled = existingUnityAnim.runtimeAnimatorController != null;
            }

            // Localiza os ossos Humanoid reais exportados do Blender
            Transform hips = FindDeepChild(root.transform, "Hips");
            Transform spine = FindDeepChild(root.transform, "Spine");
            Transform chest = FindDeepChild(root.transform, "Chest") ?? FindDeepChild(root.transform, "UpperChest");
            Transform head = FindDeepChild(root.transform, "Head");
            Transform leftUpperArm = FindDeepChild(root.transform, "LeftUpperArm");
            Transform leftLowerArm = FindDeepChild(root.transform, "LeftLowerArm");
            Transform leftHand = FindDeepChild(root.transform, "LeftHand");
            Transform rightUpperArm = FindDeepChild(root.transform, "RightUpperArm");
            Transform rightLowerArm = FindDeepChild(root.transform, "RightLowerArm");
            Transform rightHand = FindDeepChild(root.transform, "RightHand");
            Transform leftUpperLeg = FindDeepChild(root.transform, "LeftUpperLeg");
            Transform leftLowerLeg = FindDeepChild(root.transform, "LeftLowerLeg");
            Transform rightUpperLeg = FindDeepChild(root.transform, "RightUpperLeg");
            Transform rightLowerLeg = FindDeepChild(root.transform, "RightLowerLeg");

            // Acopla o Cajado Arcano Estilizado na mão direita real do rig Humanoid!
            if (includeStaffInHand && rightHand != null)
            {
                AttachStylizedStaffToHand(rightHand, profile.staffIndex);
            }

            BlockyCharacterAnimator anim = root.GetComponent<BlockyCharacterAnimator>() ?? root.AddComponent<BlockyCharacterAnimator>();
            anim.ConfigureHumanoidRig(
                hips, spine, chest, head,
                leftUpperArm, leftLowerArm, leftHand,
                rightUpperArm, rightLowerArm, rightHand,
                leftUpperLeg, leftLowerLeg,
                rightUpperLeg, rightLowerLeg,
                hideHeadForFirstPerson);
            return anim;
        }

        public static GameObject AttachStylizedStaffToHand(Transform rightHand, int staffIndex)
        {
            if (rightHand == null) return null;

            Transform old = rightHand.Find("HeldBlockyStaff");
            if (old != null)
            {
                if (Application.isPlaying) Object.Destroy(old.gameObject);
                else Object.DestroyImmediate(old.gameObject);
            }

            if (_cachedStaffPrefab == null)
                _cachedStaffPrefab = Resources.Load<GameObject>("Characters/PF_ArcaneStaff");

            if (_cachedStaffPrefab != null)
            {
                GameObject held = Object.Instantiate(_cachedStaffPrefab, rightHand, false);
                held.name = "HeldBlockyStaff";
                held.transform.localPosition = new Vector3(0.01f, 0.04f, 0.02f);
                // Segura o cajado naturalmente ereto/diagonal à frente com o cristal acima do ombro
                held.transform.localRotation = Quaternion.Euler(22f, 0f, -16f);
                held.transform.localScale = Vector3.one * 0.94f;

                if (held.transform.Find("ThirdPersonStaffTip") == null)
                {
                    GameObject tip = new GameObject("ThirdPersonStaffTip");
                    tip.transform.SetParent(held.transform, false);
                    tip.transform.localPosition = new Vector3(0f, 0.96f, 0f);
                }
                return held;
            }

            return BlockyStaffBuilder.BuildHeldStaff(rightHand, staffIndex);
        }

        private static Transform FindDeepChild(Transform parent, string name)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == name) return child;
                Transform found = FindDeepChild(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static BlockyCharacterAnimator BuildLegacyFallback(
            Transform parent,
            string rigName,
            MageProfileData profile,
            Color robeColor,
            Color accentColor,
            bool hideHeadForFirstPerson,
            bool includeStaffInHand,
            float rootOffsetY)
        {
            GameObject root = new GameObject(rigName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0f, rootOffsetY, 0f);
            root.transform.localRotation = Quaternion.identity;

            Material robeMat = CreateLitMat(robeColor);
            Material skinMat = CreateLitMat(profile.GetSkinColor());
            Material darkMat = CreateLitMat(new Color(0.14f, 0.14f, 0.18f));

            CreateBlock("Torso", root.transform, new Vector3(0f, 0.96f, 0f), new Vector3(0.46f, 0.64f, 0.29f), robeMat);
            Transform headPivot = CreatePivot("HeadPivot", root.transform, new Vector3(0f, 1.28f, 0f));
            CreateBlock("Head", headPivot, new Vector3(0f, 0.24f, 0f), new Vector3(0.44f, 0.44f, 0.44f), skinMat);

            Transform leftArmPivot = CreatePivot("LeftArmPivot", root.transform, new Vector3(-0.33f, 1.22f, 0f));
            CreateBlock("LeftArm", leftArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.17f, 0.58f, 0.17f), robeMat);

            Transform rightArmPivot = CreatePivot("RightArmPivot", root.transform, new Vector3(0.33f, 1.22f, 0f));
            CreateBlock("RightArm", rightArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.17f, 0.58f, 0.17f), robeMat);
            if (includeStaffInHand)
                BlockyStaffBuilder.BuildHeldStaff(rightArmPivot, profile.staffIndex);

            Transform leftLegPivot = CreatePivot("LeftLegPivot", root.transform, new Vector3(-0.14f, 0.64f, 0f));
            CreateBlock("LeftLeg", leftLegPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.21f, 0.64f, 0.21f), darkMat);

            Transform rightLegPivot = CreatePivot("RightLegPivot", root.transform, new Vector3(0.14f, 0.64f, 0f));
            CreateBlock("RightLeg", rightLegPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.21f, 0.64f, 0.21f), darkMat);

            BlockyCharacterAnimator anim = root.AddComponent<BlockyCharacterAnimator>();
            anim.ConfigurePivots(headPivot, leftArmPivot, rightArmPivot, leftLegPivot, rightLegPivot, hideHeadForFirstPerson);
            return anim;
        }

        private static Transform CreatePivot(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void CreateBlock(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = localPos;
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

        private static Material CreateLitMat(Color col)
        {
            Shader sh = Shader.Find("MagicWorld/CharacterAnimeToon") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material mat = new Material(sh);
            mat.color = col;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            return mat;
        }
    }
}
