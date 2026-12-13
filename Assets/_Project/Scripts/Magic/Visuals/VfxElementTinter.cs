using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Sanitiza prefabs do pacote Hovl Studio para PvP online (remove Collider/Rigidbody/scripts de demo,
    /// força AudioSource 3D Linear 3m..25m, auto-destruição), aplica tintagem elemental com trava anti-estouro
    /// de Bloom (HDR Clamp <= 1.45) e transparência obrigatória (alpha 0.24..0.38) em magias ao redor do jogador.
    /// </summary>
    public static class VfxElementTinter
    {
        private const float MaxHdrIntensity = 1.40f;
        private const float SurroundingAlphaMin = 0.24f;
        private const float SurroundingAlphaMax = 0.36f;

        public static void SanitizeForPvP(GameObject vfxRoot, float autoDestroySeconds = -1f, bool isSurroundingPlayer = false)
        {
            if (vfxRoot == null) return;

            // 1. Remove colliders e rigidbodies internos do prefab VFX
            Collider[] cols = vfxRoot.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null) continue;
                if (Application.isPlaying) Object.Destroy(cols[i]);
                else Object.DestroyImmediate(cols[i]);
            }

            Rigidbody[] rbs = vfxRoot.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++)
            {
                if (rbs[i] == null) continue;
                if (Application.isPlaying) Object.Destroy(rbs[i]);
                else Object.DestroyImmediate(rbs[i]);
            }

            // 2. Desativa scripts de demonstração de terceiros (mantém apenas MagicWorld.*)
            MonoBehaviour[] behaviours = vfxRoot.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour mb = behaviours[i];
                if (mb == null) continue;
                string ns = mb.GetType().Namespace ?? string.Empty;
                if (!ns.StartsWith("MagicWorld"))
                {
                    mb.enabled = false;
                }
            }

            // 3. Força Áudio Espacial 3D Linear em qualquer AudioSource embutido
            AudioSource[] sources = vfxRoot.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = sources[i];
                if (src == null) continue;
                src.spatialBlend = 1.0f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 3.0f;
                src.maxDistance = 25.0f;
            }

            // 4. Limita todas as PointLights internas para evitar estouro branco de Bloom
            ClampLights(vfxRoot, isSurroundingPlayer);

            // 5. Auto-destruição limpa
            if (autoDestroySeconds > 0f && Application.isPlaying)
            {
                Object.Destroy(vfxRoot, autoDestroySeconds);
            }
        }

        public static void ApplyElementTint(GameObject vfxRoot, ResolvedElementProfile profile, bool isSurroundingPlayer = false)
        {
            if (vfxRoot == null || profile == null) return;

            // Clamp HDR para nunca estourar Bloom em branco puro (especialmente em shaders Additive)
            float maxAlpha = isSurroundingPlayer ? SurroundingAlphaMax : 0.92f;
            float minAlpha = isSurroundingPlayer ? SurroundingAlphaMin : 0.72f;

            Color primary = ClampHdrColor(profile.PrimaryColor, MaxHdrIntensity, maxAlpha);
            Color bright = ClampHdrColor(Color.Lerp(profile.PrimaryColor, Color.white, isSurroundingPlayer ? 0.14f : 0.25f), MaxHdrIntensity, minAlpha);

            ParticleSystem[] systems = vfxRoot.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                var main = systems[i].main;
                main.startColor = new ParticleSystem.MinMaxGradient(primary, bright);
            }

            TrailRenderer[] trails = vfxRoot.GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < trails.Length; i++)
            {
                trails[i].startColor = bright;
                trails[i].endColor = new Color(primary.r, primary.g, primary.b, 0f);
            }

            LineRenderer[] lines = vfxRoot.GetComponentsInChildren<LineRenderer>(true);
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i].startColor = bright;
                lines[i].endColor = primary;
            }

            // Em magias ao redor do jogador, garante transparência nos materiais das partículas/malhas
            if (isSurroundingPlayer)
            {
                Renderer[] rends = vfxRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] == null || rends[i].sharedMaterial == null) continue;
                    Material mat = Application.isPlaying ? rends[i].material : rends[i].sharedMaterial;
                    if (mat.HasProperty("_BaseColor"))
                    {
                        Color bc = mat.GetColor("_BaseColor");
                        bc = ClampHdrColor(bc, 1.25f, Mathf.Min(bc.a, SurroundingAlphaMax));
                        mat.SetColor("_BaseColor", bc);
                    }
                    if (mat.HasProperty("_Color"))
                    {
                        Color c = mat.GetColor("_Color");
                        c = ClampHdrColor(c, 1.25f, Mathf.Min(c.a, SurroundingAlphaMax));
                        mat.SetColor("_Color", c);
                    }
                }
            }

            Light[] lights = vfxRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i].color = new Color(primary.r, primary.g, primary.b, 1f);
            }
            ClampLights(vfxRoot, isSurroundingPlayer);
        }

        private static void ClampLights(GameObject vfxRoot, bool isSurroundingPlayer)
        {
            float maxIntensity = isSurroundingPlayer ? 1.15f : 2.5f;
            float maxRange = isSurroundingPlayer ? 6.0f : 8.0f;
            Light[] lights = vfxRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                lights[i].intensity = Mathf.Min(lights[i].intensity, maxIntensity);
                lights[i].range = Mathf.Min(lights[i].range, maxRange);
            }
        }

        private static Color ClampHdrColor(Color col, float maxChannel, float alpha)
        {
            float peak = Mathf.Max(col.r, Mathf.Max(col.g, col.b));
            if (peak > maxChannel && peak > 0.001f)
            {
                float scale = maxChannel / peak;
                col.r *= scale;
                col.g *= scale;
                col.b *= scale;
            }
            col.a = Mathf.Clamp01(alpha);
            return col;
        }
    }
}
