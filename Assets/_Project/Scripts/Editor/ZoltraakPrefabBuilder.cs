#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Constrói e salva automaticamente o Prefab Hero da Ordem 1:
    /// Assets/_Project/Resources/VFX/VFX_Hero_ZoltraakBeam.prefab
    /// ligando todas as malhas exportadas do Blender (Helix, Shockwave_Ring, Impact_Cone)
    /// e materiais do Master Shader MagicWorld/AnimeVfxMaster (incluindo Custom Vertex Streams Custom1.x -> Erosion).
    /// </summary>
    public static class ZoltraakPrefabBuilder
    {
        private const string PrefabPath = "Assets/_Project/Resources/VFX/VFX_Hero_ZoltraakBeam.prefab";
        private const string MatFolder = "Assets/_Project/Materials/VFX";
        private const string HelixFbx = "Assets/_Project/Models/VFX/VFX_Zoltraak_Helix.fbx";
        private const string RingFbx = "Assets/_Project/Models/VFX/VFX_Shockwave_Ring.fbx";
        private const string ConeFbx = "Assets/_Project/Models/VFX/VFX_Impact_Cone.fbx";

        [MenuItem("MagicWorld/VFX/Build Hero Zoltraak Beam Prefab")]
        public static GameObject BuildHeroPrefab()
        {
            Shader masterShader = Shader.Find("MagicWorld/AnimeVfxMaster");
            if (masterShader == null)
                throw new System.Exception("[ZoltraakPrefabBuilder] Shader 'MagicWorld/AnimeVfxMaster' não encontrado!");

            Mesh helixMesh = LoadFirstMesh(HelixFbx);
            Mesh ringMesh = LoadFirstMesh(RingFbx);
            Mesh coneMesh = LoadFirstMesh(ConeFbx);

            if (helixMesh == null || ringMesh == null || coneMesh == null)
                throw new System.Exception($"[ZoltraakPrefabBuilder] Malha FBX faltando! helix={helixMesh != null}, ring={ringMesh != null}, cone={coneMesh != null}");

            EnsureFolder(MatFolder);
            EnsureFolder(Path.GetDirectoryName(PrefabPath));

            // Materiais persistentes baseados no AnimeVfxMaster
            Material matCore = CreateOrUpdateMat(masterShader, $"{MatFolder}/MAT_Zoltraak_Core.mat",
                new Color(2.1f, 2.0f, 1.85f, 1f), new Color(1.9f, 1.5f, 0.5f, 1f),
                new Vector4(0.25f, -3.2f, -0.4f, -4.8f), noiseScale: 4.5f, fresnelPower: 2.0f, fresnelInt: 1.0f, centerAlpha: 0.95f, edgeFade: 0.04f);

            Material matAura = CreateOrUpdateMat(masterShader, $"{MatFolder}/MAT_Zoltraak_Aura.mat",
                new Color(1.9f, 1.6f, 0.55f, 1f), new Color(1.7f, 1.2f, 0.25f, 1f),
                new Vector4(0.35f, -3.6f, -0.55f, -5.2f), noiseScale: 5.5f, fresnelPower: 2.4f, fresnelInt: 1.35f, centerAlpha: 0.68f, edgeFade: 0.06f);

            Material matHelix = CreateOrUpdateMat(masterShader, $"{MatFolder}/MAT_Zoltraak_Helix.mat",
                new Color(1.9f, 1.65f, 0.65f, 1f), new Color(2.1f, 1.95f, 1.6f, 1f),
                new Vector4(0.45f, -4.0f, -0.65f, -6.0f), noiseScale: 6.0f, fresnelPower: 2.2f, fresnelInt: 1.45f, centerAlpha: 0.75f, edgeFade: 0.12f);

            Material matRing = CreateOrUpdateMat(masterShader, $"{MatFolder}/MAT_Zoltraak_ShockwaveRing.mat",
                new Color(2.0f, 1.85f, 1.2f, 1f), new Color(1.85f, 1.35f, 0.35f, 1f),
                new Vector4(0.6f, -2.5f, -0.4f, -3.5f), noiseScale: 5.0f, fresnelPower: 1.8f, fresnelInt: 1.25f, centerAlpha: 0.85f, edgeFade: 0.04f);

            Material matCone = CreateOrUpdateMat(masterShader, $"{MatFolder}/MAT_Zoltraak_ImpactCone.mat",
                new Color(1.95f, 1.6f, 0.5f, 1f), new Color(2.1f, 1.95f, 1.6f, 1f),
                new Vector4(0.5f, -3.8f, -0.5f, -5.4f), noiseScale: 6.5f, fresnelPower: 2.1f, fresnelInt: 1.4f, centerAlpha: 0.68f, edgeFade: 0.12f);

            Material matSparks = CreateOrUpdateMat(masterShader, $"{MatFolder}/MAT_Zoltraak_Sparks.mat",
                new Color(2.1f, 1.95f, 1.5f, 1f), new Color(1.9f, 1.4f, 0.35f, 1f),
                new Vector4(0.2f, -1.5f, -0.2f, -2.0f), noiseScale: 3.5f, fresnelPower: 1.5f, fresnelInt: 1.0f, centerAlpha: 0.95f, edgeFade: 0.02f);

            // Monta hierarquia temporária na cena para salvar como Prefab Asset
            GameObject root = new GameObject("VFX_Hero_ZoltraakBeam");
            ZoltraakBeamController ctrl = root.AddComponent<ZoltraakBeamController>();

            // ==================== FASE 1: ANTECIPAÇÃO ====================
            GameObject antCore = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            antCore.name = "AnticipationCore";
            antCore.transform.SetParent(root.transform, false);
            antCore.transform.localPosition = new Vector3(0f, 0f, 0.32f);
            antCore.transform.localScale = Vector3.one * 0.25f;
            Object.DestroyImmediate(antCore.GetComponent<Collider>());
            Renderer antRend = antCore.GetComponent<Renderer>();
            antRend.sharedMaterial = matCore;
            antRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            antRend.receiveShadows = false;
            ctrl.anticipationCore = antCore.transform;

            GameObject antSparksGo = new GameObject("AnticipationSparks");
            antSparksGo.transform.SetParent(root.transform, false);
            antSparksGo.transform.localPosition = new Vector3(0f, 0f, 0.32f);
            ParticleSystem antSparks = antSparksGo.AddComponent<ParticleSystem>();
            antSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var asMain = antSparks.main;
            asMain.playOnAwake = false;
            asMain.loop = false;
            asMain.duration = 0.18f;
            asMain.startLifetime = 0.15f;
            asMain.startSize = 0.07f;
            asMain.startSpeed = -4.2f; // Velocidade radial negativa puxando faíscas para dentro!
            var asEm = antSparks.emission;
            asEm.rateOverTime = 0f;
            asEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
            var asShape = antSparks.shape;
            asShape.shapeType = ParticleSystemShapeType.Sphere;
            asShape.radius = 0.65f;
            asShape.radiusThickness = 0.15f;
            antSparksGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = matSparks;
            ctrl.anticipationSparks = antSparks;

            // ==================== FASE 2: ESTOURO / SNAP (MUZZLE SHOCKWAVE) ====================
            float ringNorm = SpellVisualAssembler.GetNormalizedMeshScale(ringMesh, 1.0f);
            ParticleSystem muzzleRingPs = CreateMeshRingParticleSystem(
                root.transform, "MuzzleShockwave", ringMesh, matRing,
                localPos: new Vector3(0f, 0f, 0.35f),
                loop: false, duration: 0.30f, lifetime: 0.25f, speed: 0.6f,
                startSize: ringNorm, burstCount: 1, rateOverTime: 0f,
                sizeStart: 0.15f, sizeEnd: 2.20f, startRotXDeg: 90f);
            ctrl.muzzleShockwave = muzzleRingPs;

            // ==================== FASE 3: SUSTENTAÇÃO VIVA ====================
            ctrl.coreBeam = CreateBeamLine(root.transform, "CoreBeam", matCore, 0.18f);
            ctrl.outerAuraBeam = CreateBeamLine(root.transform, "OuterAuraBeam", matAura, 0.48f);

            GameObject helixGo = new GameObject("HelixMesh");
            helixGo.transform.SetParent(root.transform, false);
            helixGo.AddComponent<MeshFilter>().sharedMesh = helixMesh;
            MeshRenderer helixMr = helixGo.AddComponent<MeshRenderer>();
            helixMr.sharedMaterial = matHelix;
            helixMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            helixMr.receiveShadows = false;
            ctrl.helixMeshTransform = helixGo.transform;
            ctrl.helixRenderer = helixMr;

            // TravelingRings: emite VFX_Shockwave_Ring viajando ao longo do feixe
            ctrl.travelingRings = CreateMeshRingParticleSystem(
                root.transform, "TravelingRings", ringMesh, matRing,
                localPos: new Vector3(0f, 0f, 0.40f),
                loop: true, duration: 3.0f, lifetime: 0.65f, speed: 24.0f,
                startSize: ringNorm * 0.9f, burstCount: 0, rateOverTime: 10f,
                sizeStart: 0.45f, sizeEnd: 1.55f, startRotXDeg: 90f);

            // ImpactGroup (alinhado à normal da superfície atingida)
            GameObject impactGroup = new GameObject("ImpactGroup");
            impactGroup.transform.SetParent(root.transform, false);
            ctrl.impactGroup = impactGroup.transform;

            GameObject coneGo = new GameObject("ImpactCone");
            coneGo.transform.SetParent(impactGroup.transform, false);
            coneGo.AddComponent<MeshFilter>().sharedMesh = coneMesh;
            MeshRenderer coneMr = coneGo.AddComponent<MeshRenderer>();
            coneMr.sharedMaterial = matCone;
            coneMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            coneMr.receiveShadows = false;
            ctrl.impactConeTransform = coneGo.transform;
            ctrl.impactConeRenderer = coneMr;

            GameObject hovlAnchor = new GameObject("ImpactHovlAnchor");
            hovlAnchor.transform.SetParent(impactGroup.transform, false);
            ctrl.impactHovlAnchor = hovlAnchor.transform;

            GameObject lightGo = new GameObject("ImpactLight");
            lightGo.transform.SetParent(impactGroup.transform, false);
            lightGo.transform.localPosition = Vector3.up * 0.35f;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.0f, 0.88f, 0.45f);
            l.intensity = 2.2f;
            l.range = 7.5f;
            ctrl.impactLight = l;

            // ==================== FASE 4: AFTERMATH SHOCKWAVE ====================
            ctrl.aftermathShockwave = CreateMeshRingParticleSystem(
                root.transform, "AftermathShockwave", ringMesh, matRing,
                localPos: Vector3.zero,
                loop: false, duration: 0.40f, lifetime: 0.34f, speed: 0f,
                startSize: ringNorm, burstCount: 1, rateOverTime: 0f,
                sizeStart: 0.25f, sizeEnd: 2.85f, startRotXDeg: 0f);

            // Salva o Prefab Asset final
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ZoltraakPrefabBuilder] Prefab Hero salvo com sucesso em {PrefabPath}!");
            return savedPrefab;
        }

        private static ParticleSystem CreateMeshRingParticleSystem(
            Transform parent, string name, Mesh ringMesh, Material mat, Vector3 localPos,
            bool loop, float duration, float lifetime, float speed, float startSize,
            int burstCount, float rateOverTime, float sizeStart, float sizeEnd, float startRotXDeg)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = loop;
            main.duration = duration;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.startSize = startSize;
            main.startRotation3D = true;
            main.startRotationX = startRotXDeg * Mathf.Deg2Rad;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 24;

            var em = ps.emission;
            em.rateOverTime = rateOverTime;
            if (burstCount > 0)
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0.01f;
            shape.radius = 0.02f;

            // Curva exponencial rápida de escala (0.15 -> 2.2)
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, sizeStart, 0f, 6.0f),
                new Keyframe(0.35f, Mathf.Lerp(sizeStart, sizeEnd, 0.78f), 1.5f, 1.5f),
                new Keyframe(1f, sizeEnd, 0.2f, 0f));
            sol.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // CustomData Custom1.x dirige _Erosion (0 -> 1) no AnimeVfxMaster.shader!
            var custom = ps.customData;
            custom.enabled = true;
            custom.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            custom.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 1);
            AnimationCurve erosionCurve = new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.45f, 0.12f),
                new Keyframe(1f, 1.0f));
            custom.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f, erosionCurve));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = ringMesh;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.Custom1X
            });

            return ps;
        }

        private static LineRenderer CreateBeamLine(Transform parent, string name, Material mat, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.startWidth = width;
            lr.endWidth = width * 0.75f;
            lr.sharedMaterial = mat;
            lr.startColor = Color.white;
            lr.endColor = Color.white;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = 2;
            return lr;
        }

        private static Material CreateOrUpdateMat(
            Shader shader, string assetPath, Color coreHdr, Color rimHdr, Vector4 scrollSpeed,
            float noiseScale, float fresnelPower, float fresnelInt, float centerAlpha, float edgeFade)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_CoreColor", coreHdr);
            mat.SetColor("_RimColor", rimHdr);
            mat.SetVector("_ScrollSpeed", scrollSpeed);
            mat.SetFloat("_NoiseScale", noiseScale);
            mat.SetFloat("_Erosion", 0f);
            mat.SetFloat("_ErosionSoftness", 0.065f);
            mat.SetFloat("_FresnelPower", fresnelPower);
            mat.SetFloat("_FresnelIntensity", fresnelInt);
            mat.SetFloat("_CenterAlpha", centerAlpha);
            mat.SetFloat("_EdgeFade", edgeFade);
            mat.SetFloat("_HdrClamp", 2.15f);
            mat.SetFloat("_Alpha", 0.92f);
            mat.SetFloat("_BlendMode", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh LoadFirstMesh(string fbxPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (all == null) return null;
            for (int i = 0; i < all.Length; i++)
                if (all[i] is Mesh m) return m;
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
                Directory.CreateDirectory(path);
        }
    }
}
#endif
