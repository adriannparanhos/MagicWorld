using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Construtor de Malhas 3D Volumétricas Procedurais (zero planos 2D ou cubos esticados):
    /// gera crateras vulcânicas ocas, piscinas de magma tesseladas, asteroides com crateras,
    /// projéteis em broca espiral, muralhas bastião com degraus/ranhuras, toros de acreção 3D,
    /// lâminas de energia curvadas, cones espirais concêntricos e domos volumétricos.
    /// </summary>
    public static class ProceduralSpellMeshBuilder
    {
        /// <summary>1. Cratera Vulcânica 3D real: anel cônico oco com bordas externas escarpadas e depressão central profunda.</summary>
        public static Mesh CreateVolcanoCraterMesh(int radialSegments = 36, float outerRadius = 4.6f, float rimRadius = 2.85f, float innerBowlRadius = 1.95f, float rimHeight = 1.75f, float innerDepth = 0.25f)
        {
            Mesh mesh = new Mesh { name = "Mesh_VolcanoCrater3D" };
            // 5 anéis de perfil (base externa -> encosta média -> crista escarpada -> parede interna -> fundo da piscina)
            const int rings = 5;
            Vector3[] verts = new Vector3[rings * (radialSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>((rings - 1) * radialSegments * 6);

            float[] ringRadii  = { outerRadius, Mathf.Lerp(outerRadius, rimRadius, 0.55f), rimRadius, Mathf.Lerp(rimRadius, innerBowlRadius, 0.65f), innerBowlRadius };
            float[] ringHeights = { 0f, rimHeight * 0.52f, rimHeight, rimHeight * 0.45f, innerDepth };
            float[] jaggedAmp   = { 0.35f, 0.28f, 0.38f, 0.16f, 0.05f };

            for (int r = 0; r < rings; r++)
            {
                float vCoord = r / (float)(rings - 1);
                for (int s = 0; s <= radialSegments; s++)
                {
                    int idx = r * (radialSegments + 1) + s;
                    float uCoord = s / (float)radialSegments;
                    float angle = (s % radialSegments) / (float)radialSegments * Mathf.PI * 2f;

                    float ridge = Mathf.Sin(angle * 7f) * 0.5f + Mathf.Cos(angle * 13f + r * 1.1f) * 0.35f + Mathf.Sin(angle * 5f - r) * 0.15f;
                    float rad = ringRadii[r] + ridge * jaggedAmp[r];
                    float h = ringHeights[r] + (r == 2 ? ridge * 0.28f : ridge * 0.08f);
                    if (r == 0) h = -0.08f; // Afunda levemente no solo para nunca flutuar

                    verts[idx] = new Vector3(Mathf.Cos(angle) * rad, h, Mathf.Sin(angle) * rad);
                    uvs[idx] = new Vector2(uCoord * 4f, vCoord);
                }
            }

            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < radialSegments; s++)
                {
                    int i0 = r * (radialSegments + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = (r + 1) * (radialSegments + 1) + s;
                    int i3 = i2 + 1;

                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>2. Disco/Domo altamente tesselado para a piscina de magma fervente (suporta Vertex Displacement suave).</summary>
        public static Mesh CreateMagmaPoolDiskMesh(int radialSegments = 32, int concentricRings = 10, float radius = 2.65f, float baseHeight = 0.65f)
        {
            Mesh mesh = new Mesh { name = "Mesh_MagmaPoolDisk3D" };
            List<Vector3> verts = new List<Vector3>(1 + radialSegments * concentricRings);
            List<Vector2> uvs = new List<Vector2>(1 + radialSegments * concentricRings);
            List<int> tris = new List<int>();

            verts.Add(new Vector3(0f, baseHeight + 0.14f, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));

            for (int r = 1; r <= concentricRings; r++)
            {
                float t = r / (float)concentricRings;
                float rad = t * radius;
                float domeY = baseHeight + Mathf.Cos(t * Mathf.PI * 0.5f) * 0.14f;
                for (int s = 0; s < radialSegments; s++)
                {
                    float a = (s / (float)radialSegments) * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, domeY, Mathf.Sin(a) * rad));
                    uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * t * 0.5f, 0.5f + Mathf.Sin(a) * t * 0.5f));
                }
            }

            // Centro -> Anel 1
            for (int s = 0; s < radialSegments; s++)
            {
                int next = (s + 1) % radialSegments;
                tris.Add(0); tris.Add(1 + next); tris.Add(1 + s);
            }

            // Anel r -> r+1
            for (int r = 0; r < concentricRings - 1; r++)
            {
                int startA = 1 + r * radialSegments;
                int startB = 1 + (r + 1) * radialSegments;
                for (int s = 0; s < radialSegments; s++)
                {
                    int next = (s + 1) % radialSegments;
                    tris.Add(startA + s); tris.Add(startA + next); tris.Add(startB + s);
                    tris.Add(startA + next); tris.Add(startB + next); tris.Add(startB + s);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>3. Asteroide / Meteoro 3D irregular deformado por ruído 3D + crateras de impacto.</summary>
        public static Mesh CreateAsteroidMesh(int latSegments = 18, int lonSegments = 28, float radius = 2.4f)
        {
            Mesh mesh = new Mesh { name = "Mesh_AsteroidMeteor3D" };
            int vCount = (latSegments + 1) * (lonSegments + 1);
            Vector3[] verts = new Vector3[vCount];
            Vector2[] uvs = new Vector2[vCount];
            List<int> tris = new List<int>(latSegments * lonSegments * 6);

            Vector3[] craters =
            {
                new Vector3(0.6f, 0.5f, 0.5f).normalized,
                new Vector3(-0.7f, 0.2f, 0.6f).normalized,
                new Vector3(0.1f, -0.8f, 0.5f).normalized,
                new Vector3(-0.3f, 0.4f, -0.8f).normalized,
                new Vector3(0.7f, -0.3f, -0.5f).normalized
            };

            for (int lat = 0; lat <= latSegments; lat++)
            {
                float v = lat / (float)latSegments;
                float phi = v * Mathf.PI;
                for (int lon = 0; lon <= lonSegments; lon++)
                {
                    float u = lon / (float)lonSegments;
                    float theta = u * Mathf.PI * 2f;

                    Vector3 dir = new Vector3(
                        Mathf.Sin(phi) * Mathf.Cos(theta),
                        Mathf.Cos(phi),
                        Mathf.Sin(phi) * Mathf.Sin(theta));

                    float n1 = Mathf.Sin(dir.x * 4.2f) * Mathf.Cos(dir.y * 3.8f) * Mathf.Sin(dir.z * 4.5f);
                    float n2 = Mathf.Sin(dir.x * 9.1f + dir.z * 7.3f) * 0.35f;
                    float r = radius * (1f + n1 * 0.16f + n2 * 0.06f);

                    // Afunda crateras na superfície do asteroide
                    for (int c = 0; c < craters.Length; c++)
                    {
                        float dot = Vector3.Dot(dir, craters[c]);
                        if (dot > 0.78f)
                        {
                            float depth = (dot - 0.78f) / 0.22f;
                            r -= radius * 0.18f * depth * depth;
                        }
                    }

                    int idx = lat * (lonSegments + 1) + lon;
                    verts[idx] = dir * r;
                    uvs[idx] = new Vector2(u, v);
                }
            }

            for (int lat = 0; lat < latSegments; lat++)
            {
                for (int lon = 0; lon < lonSegments; lon++)
                {
                    int i0 = lat * (lonSegments + 1) + lon;
                    int i1 = i0 + 1;
                    int i2 = (lat + 1) * (lonSegments + 1) + lon;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>4. Projétil / Lança em Broca Espiral 3D com aletas esculpidas apontando para +Z.</summary>
        public static Mesh CreateDrillProjectileMesh(int radialSegments = 18, int lengthSegments = 10, float radius = 0.55f, float length = 2.4f)
        {
            Mesh mesh = new Mesh { name = "Mesh_DrillProjectile3D" };
            Vector3[] verts = new Vector3[(lengthSegments + 1) * (radialSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>(lengthSegments * radialSegments * 6);

            for (int l = 0; l <= lengthSegments; l++)
            {
                float t = l / (float)lengthSegments; // 0 = cauda, 1 = ponta (+Z)
                float z = Mathf.Lerp(-length * 0.45f, length * 0.55f, t);
                float profile = t < 0.25f ? Mathf.Lerp(0.15f, 1.0f, t / 0.25f) : Mathf.Pow(1f - (t - 0.25f) / 0.75f, 0.75f);
                float twist = t * Mathf.PI * 2.5f;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float a = u * Mathf.PI * 2f;
                    float flute = 1f + 0.24f * Mathf.Sin(a * 3f + twist);
                    float rad = Mathf.Max(0.01f, radius * profile * flute);

                    int idx = l * (radialSegments + 1) + s;
                    verts[idx] = new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, z);
                    uvs[idx] = new Vector2(u, t);
                }
            }

            for (int l = 0; l < lengthSegments; l++)
            {
                for (int s = 0; s < radialSegments; s++)
                {
                    int i0 = l * (radialSegments + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = (l + 1) * (radialSegments + 1) + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>5. Muralha Bastião 3D esculpida: 5 monolitos angulares em arco com base em degrau, topo chanfrado e ranhuras.</summary>
        public static Mesh CreateBastionWallMesh(float totalWidth = 5.4f, float height = 3.2f, float thickness = 1.15f)
        {
            Mesh mesh = new Mesh { name = "Mesh_BastionWall3D" };
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();

            // 5 pilares esculpidos lado a lado formando um bastião arqueado com alturas irregulares + degrau na base
            int pillars = 5;
            float pillarW = totalWidth / pillars;
            for (int p = 0; p < pillars; p++)
            {
                float norm = (p / (float)(pillars - 1)) * 2f - 1f; // -1..+1
                float centerX = norm * (totalWidth * 0.42f);
                float archZ = -Mathf.Abs(norm) * 0.45f; // Leve arco defensivo
                float pHeight = height * (1.0f - Mathf.Abs(norm) * 0.16f + (p % 2 == 0 ? 0.12f : -0.05f));
                float pThick = thickness * (1.0f - Mathf.Abs(norm) * 0.1f);

                // Base em degrau (plinto mais largo)
                AppendTaperedPrism(verts, uvs, tris,
                    new Vector3(centerX, -height * 0.5f, archZ),
                    pillarW * 1.06f, pThick * 1.28f,
                    pillarW * 0.94f, pThick * 1.05f,
                    0.55f);

                // Corpo principal afunilado com topo biselado
                AppendTaperedPrism(verts, uvs, tris,
                    new Vector3(centerX, -height * 0.5f + 0.52f, archZ),
                    pillarW * 0.94f, pThick * 1.02f,
                    pillarW * 0.78f, pThick * 0.72f,
                    pHeight - 0.52f);
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>6. Toro de Acreção 3D ondulado (espessura real + ondulação senoidal para Buraco Negro / Buraco Branco).</summary>
        public static Mesh CreateAccretionTorusMesh(int majorSegments = 42, int minorSegments = 14, float majorRadius = 2.8f, float minorRadius = 0.42f)
        {
            Mesh mesh = new Mesh { name = "Mesh_AccretionTorus3D" };
            Vector3[] verts = new Vector3[(majorSegments + 1) * (minorSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>(majorSegments * minorSegments * 6);

            for (int i = 0; i <= majorSegments; i++)
            {
                float u = i / (float)majorSegments;
                float theta = u * Mathf.PI * 2f;
                float waveY = Mathf.Sin(theta * 3f) * 0.22f;
                float radScale = 1f + 0.08f * Mathf.Cos(theta * 4f);
                Vector3 ringCenter = new Vector3(Mathf.Cos(theta) * majorRadius * radScale, waveY, Mathf.Sin(theta) * majorRadius * radScale);
                Vector3 radialOut = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));

                for (int j = 0; j <= minorSegments; j++)
                {
                    float v = j / (float)minorSegments;
                    float phi = v * Mathf.PI * 2f;
                    // Seção achatada em lâmina de acreção (mais larga horizontalmente, fina verticalmente)
                    Vector3 offset = radialOut * (Mathf.Cos(phi) * minorRadius * 1.45f) + Vector3.up * (Mathf.Sin(phi) * minorRadius * 0.42f);
                    int idx = i * (minorSegments + 1) + j;
                    verts[idx] = ringCenter + offset;
                    uvs[idx] = new Vector2(u * 3f, v);
                }
            }

            for (int i = 0; i < majorSegments; i++)
            {
                for (int j = 0; j < minorSegments; j++)
                {
                    int i0 = i * (minorSegments + 1) + j;
                    int i1 = i0 + 1;
                    int i2 = (i + 1) * (minorSegments + 1) + j;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>7. Lâmina de Energia 3D afiada (para Corte Solar / Beams cortantes apontando ao longo do eixo Z).</summary>
        public static Mesh CreateEnergyBladeMesh(float length = 26f, float width = 1.6f, float thickness = 0.28f)
        {
            Mesh mesh = new Mesh { name = "Mesh_EnergyBlade3D" };
            int segs = 12;
            // Seção em losango afiado (4 vértices ao redor + costura)
            Vector3[] verts = new Vector3[(segs + 1) * 5];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();

            Vector2[] diamond =
            {
                new Vector2(0f, 1f),
                new Vector2(1f, 0f),
                new Vector2(0f, -1f),
                new Vector2(-1f, 0f),
                new Vector2(0f, 1f)
            };

            for (int l = 0; l <= segs; l++)
            {
                float t = l / (float)segs;
                float z = Mathf.Lerp(-length * 0.5f, length * 0.5f, t);
                float taper = Mathf.Sin(t * Mathf.PI) * 0.85f + 0.15f;
                for (int s = 0; s < 5; s++)
                {
                    int idx = l * 5 + s;
                    verts[idx] = new Vector3(diamond[s].x * width * 0.5f * taper, diamond[s].y * thickness * 0.5f * taper, z);
                    uvs[idx] = new Vector2(s / 4f, t);
                }
            }

            for (int l = 0; l < segs; l++)
            {
                for (int s = 0; s < 4; s++)
                {
                    int i0 = l * 5 + s;
                    int i1 = i0 + 1;
                    int i2 = (l + 1) * 5 + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>8. Cone Espiral Volumétrico 3D aberto (para Lança-Chamas / jatos cônicos apontando para +Z).</summary>
        public static Mesh CreateConcentricFlameConeMesh(int radialSegments = 24, int lengthSegments = 10, float startRadius = 0.35f, float endRadius = 2.6f, float length = 8.5f)
        {
            Mesh mesh = new Mesh { name = "Mesh_FlameCone3D" };
            Vector3[] verts = new Vector3[(lengthSegments + 1) * (radialSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();

            for (int l = 0; l <= lengthSegments; l++)
            {
                float t = l / (float)lengthSegments;
                float z = Mathf.Lerp(-length * 0.35f, length * 0.65f, t);
                float baseR = Mathf.Lerp(startRadius, endRadius, Mathf.Pow(t, 0.82f));
                float twist = t * Mathf.PI * 2.0f;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float a = u * Mathf.PI * 2f;
                    float ripple = 1f + 0.14f * Mathf.Sin(a * 5f + twist) * t;
                    int idx = l * (radialSegments + 1) + s;
                    verts[idx] = new Vector3(Mathf.Cos(a) * baseR * ripple, Mathf.Sin(a) * baseR * ripple, z);
                    uvs[idx] = new Vector2(u * 2f, t);
                }
            }

            for (int l = 0; l < lengthSegments; l++)
            {
                for (int s = 0; s < radialSegments; s++)
                {
                    int i0 = l * (radialSegments + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = (l + 1) * (radialSegments + 1) + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>9. Domo Hemisférico 3D (para Nova, SelfBuff e cúpulas de tempestade).</summary>
        public static Mesh CreateDomeShellMesh(int latSegs = 12, int lonSegs = 24, float radius = 2.4f)
        {
            Mesh mesh = new Mesh { name = "Mesh_DomeShell3D" };
            Vector3[] verts = new Vector3[(latSegs + 1) * (lonSegs + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();

            for (int lat = 0; lat <= latSegs; lat++)
            {
                float v = lat / (float)latSegs;
                float phi = v * Mathf.PI * 0.5f;
                for (int lon = 0; lon <= lonSegs; lon++)
                {
                    float u = lon / (float)lonSegs;
                    float theta = u * Mathf.PI * 2f;
                    int idx = lat * (lonSegs + 1) + lon;
                    verts[idx] = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta) * radius, Mathf.Cos(phi) * radius, Mathf.Sin(phi) * Mathf.Sin(theta) * radius);
                    uvs[idx] = new Vector2(u * 2f, v);
                }
            }

            for (int lat = 0; lat < latSegs; lat++)
            {
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    int i0 = lat * (lonSegs + 1) + lon;
                    int i1 = i0 + 1;
                    int i2 = (lat + 1) * (lonSegs + 1) + lon;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>10. Quad horizontal elevado (UV 0..1) para o shader SG_RunicGroundDecal.</summary>
        public static Mesh CreateGroundDecalQuadMesh(float radius = 4.8f)
        {
            Mesh mesh = new Mesh { name = "Mesh_RunicGroundDecal" };
            mesh.vertices = new[]
            {
                new Vector3(-radius, 0.06f, -radius),
                new Vector3( radius, 0.06f, -radius),
                new Vector3( radius, 0.06f,  radius),
                new Vector3(-radius, 0.06f,  radius)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>11. Funil de Tornado 3D imponente (17m de altura, base fina 0.75m abrindo em espiral até 5.6m no topo com nervuras helicoidais).</summary>
        public static Mesh CreateTornadoFunnelMesh(int radialSegments = 32, int heightSegments = 18, float baseRadius = 0.75f, float topRadius = 5.6f, float height = 17.0f)
        {
            Mesh mesh = new Mesh { name = "Mesh_TornadoFunnel3D" };
            Vector3[] verts = new Vector3[(heightSegments + 1) * (radialSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>(heightSegments * radialSegments * 6);

            for (int h = 0; h <= heightSegments; h++)
            {
                float t = h / (float)heightSegments; // 0 = chão, 1 = topo
                float y = t * height;
                // Perfil exponencial clássico de tornado (fino embaixo, abre dramaticamente no topo)
                float profileR = Mathf.Lerp(baseRadius, topRadius, Mathf.Pow(t, 1.55f));
                // Leve curva em S característica de tornado real
                float bendX = Mathf.Sin(t * Mathf.PI * 1.4f) * (0.65f * t);
                float bendZ = Mathf.Cos(t * Mathf.PI * 1.1f) * (0.45f * t);
                float twist = t * Mathf.PI * 5.0f;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float a = u * Mathf.PI * 2f;
                    // Nervuras helicoidais de vento subindo em espiral
                    float flute = 1f + 0.16f * Mathf.Sin(a * 4f - twist) + 0.08f * Mathf.Cos(a * 7f - twist * 1.4f);
                    float r = profileR * flute;

                    int idx = h * (radialSegments + 1) + s;
                    verts[idx] = new Vector3(Mathf.Cos(a) * r + bendX, y, Mathf.Sin(a) * r + bendZ);
                    uvs[idx] = new Vector2(u * 3f, t);
                }
            }

            for (int h = 0; h < heightSegments; h++)
            {
                for (int s = 0; s < radialSegments; s++)
                {
                    int i0 = h * (radialSegments + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = (h + 1) * (radialSegments + 1) + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>12. Jato Pressurizado Espiral 3D (26m de comprimento ao longo de Z, bocal fino abrindo em torrente helicoidal para Jato d'Água / Sopros / Canhões).</summary>
        public static Mesh CreateHydroJetStreamMesh(int radialSegments = 24, int lengthSegments = 18, float startRadius = 0.36f, float endRadius = 1.45f, float length = 26f)
        {
            Mesh mesh = new Mesh { name = "Mesh_HydroJetStream3D" };
            Vector3[] verts = new Vector3[(lengthSegments + 1) * (radialSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>(lengthSegments * radialSegments * 6);

            for (int l = 0; l <= lengthSegments; l++)
            {
                float t = l / (float)lengthSegments;
                float z = Mathf.Lerp(-length * 0.5f, length * 0.5f, t);
                float baseR = Mathf.Lerp(startRadius, endRadius, Mathf.Pow(t, 0.72f));
                float twist = t * Mathf.PI * 6.0f;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float a = u * Mathf.PI * 2f;
                    float swirl = 1f + 0.22f * Mathf.Sin(a * 3f + twist) + 0.10f * Mathf.Cos(a * 6f - twist * 0.7f);
                    float r = baseR * swirl;

                    int idx = l * (radialSegments + 1) + s;
                    verts[idx] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z);
                    uvs[idx] = new Vector2(u * 2f, t);
                }
            }

            for (int l = 0; l < lengthSegments; l++)
            {
                for (int s = 0; s < radialSegments; s++)
                {
                    int i0 = l * (radialSegments + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = (l + 1) * (radialSegments + 1) + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>13. Pilar Celestial / Gêiser 3D (22m de altura vertical com base alargada e espirais ascendentes).</summary>
        public static Mesh CreateSkyPillarMesh(int radialSegments = 28, int heightSegments = 14, float baseRadius = 3.6f, float shaftRadius = 1.95f, float height = 22f)
        {
            Mesh mesh = new Mesh { name = "Mesh_SkyPillar3D" };
            Vector3[] verts = new Vector3[(heightSegments + 1) * (radialSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>(heightSegments * radialSegments * 6);

            for (int h = 0; h <= heightSegments; h++)
            {
                float t = h / (float)heightSegments;
                float y = t * height;
                float flare = Mathf.Pow(1f - t, 3.2f) * (baseRadius - shaftRadius);
                float rBase = shaftRadius + flare + Mathf.Sin(t * Mathf.PI * 3f) * 0.22f;
                float twist = t * Mathf.PI * 3.5f;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float a = u * Mathf.PI * 2f;
                    float flute = 1f + 0.14f * Mathf.Sin(a * 5f + twist);
                    float r = rBase * flute;

                    int idx = h * (radialSegments + 1) + s;
                    verts[idx] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                    uvs[idx] = new Vector2(u * 3f, t);
                }
            }

            for (int h = 0; h < heightSegments; h++)
            {
                for (int s = 0; s < radialSegments; s++)
                {
                    int i0 = h * (radialSegments + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = (h + 1) * (radialSegments + 1) + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>14. Onda / Tsunami 3D curvada quebrando para frente (+Z, 5.2m de altura × 8.4m de largura).</summary>
        public static Mesh CreateTidalWaveMesh(int widthSegments = 20, int curlSegments = 14, float width = 8.4f, float height = 5.2f)
        {
            Mesh mesh = new Mesh { name = "Mesh_TidalWave3D" };
            Vector3[] verts = new Vector3[(widthSegments + 1) * (curlSegments + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>(widthSegments * curlSegments * 6);

            for (int w = 0; w <= widthSegments; w++)
            {
                float u = w / (float)widthSegments;
                float xNorm = u * 2f - 1f; // -1..+1
                float x = xNorm * (width * 0.5f);
                float archScale = 1f - 0.35f * xNorm * xNorm; // Mais alta no centro
                float zBow = (1f - xNorm * xNorm) * 1.4f;     // Curvatura para frente

                for (int c = 0; c <= curlSegments; c++)
                {
                    float v = c / (float)curlSegments; // 0 = base traseira, 1 = crista curvando para frente
                    float angle = v * Mathf.PI * 1.28f;
                    float y = Mathf.Sin(Mathf.Min(angle, Mathf.PI * 0.85f)) * height * archScale;
                    if (v > 0.7f) y = height * archScale * (1f - (v - 0.7f) * 0.65f);
                    float z = zBow - Mathf.Cos(angle) * (2.6f * archScale) + (v > 0.65f ? (v - 0.65f) * 3.2f : 0f);

                    int idx = w * (curlSegments + 1) + c;
                    verts[idx] = new Vector3(x, Mathf.Max(0f, y), z);
                    uvs[idx] = new Vector2(u * 2f, v);
                }
            }

            for (int w = 0; w < widthSegments; w++)
            {
                for (int c = 0; c < curlSegments; c++)
                {
                    int i0 = w * (curlSegments + 1) + c;
                    int i1 = i0 + 1;
                    int i2 = (w + 1) * (curlSegments + 1) + c;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>15. Coroa de Estacas / Espinhos 3D (9 espinhos gigantes irrompendo em ângulo feroz ao redor do centro).</summary>
        public static Mesh CreateCrystalSpikesCrownMesh(int spikeCount = 9, float ringRadius = 2.8f, float spikeHeight = 5.4f, float spikeRadius = 0.62f)
        {
            Mesh mesh = new Mesh { name = "Mesh_CrystalSpikesCrown3D" };
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();

            for (int i = 0; i < spikeCount; i++)
            {
                float angle = (i / (float)spikeCount) * Mathf.PI * 2f;
                float r = ringRadius * (0.82f + 0.32f * Mathf.Sin(i * 2.3f));
                float h = spikeHeight * (0.78f + 0.38f * Mathf.Cos(i * 1.9f));
                Vector3 basePos = new Vector3(Mathf.Cos(angle) * r, -0.15f, Mathf.Sin(angle) * r);
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 tipPos = basePos + outward * (h * 0.32f) + Vector3.up * h;

                AppendSharpSpike(verts, uvs, tris, basePos, tipPos, spikeRadius, sides: 5);
            }

            // Espinho central dominante
            AppendSharpSpike(verts, uvs, tris, new Vector3(0f, -0.2f, 0f), new Vector3(0f, spikeHeight * 1.15f, 0f), spikeRadius * 1.25f, sides: 6);

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>16. Corte em Lua Crescente 3D (arco afiado de 6.8m de largura apontando para +Z para Lâmina de Vento / Cortes / Fênix).</summary>
        public static Mesh CreateCrescentSlashMesh(int arcSegments = 20, float radius = 3.4f, float chordWidth = 1.65f, float thickness = 0.26f)
        {
            Mesh mesh = new Mesh { name = "Mesh_CrescentSlash3D" };
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();

            // Seção em losango afiado ao longo de um arco de -70° a +70°
            for (int i = 0; i <= arcSegments; i++)
            {
                float t = i / (float)arcSegments;
                float ang = Mathf.Lerp(-72f, 72f, t) * Mathf.Deg2Rad;
                float taper = Mathf.Sin(t * Mathf.PI); // 0 nas pontas, 1 no centro
                float w = chordWidth * (0.12f + 0.88f * taper);
                float th = thickness * (0.15f + 0.85f * taper);

                Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                Vector3 outer = dir * (radius + w * 0.45f) - Vector3.forward * (radius * 0.65f);
                Vector3 inner = dir * (radius - w * 0.55f) - Vector3.forward * (radius * 0.65f);
                Vector3 midTop = (outer + inner) * 0.5f + Vector3.up * th;
                Vector3 midBot = (outer + inner) * 0.5f - Vector3.up * th;

                verts.Add(outer); verts.Add(midTop); verts.Add(inner); verts.Add(midBot); verts.Add(outer);
                uvs.Add(new Vector2(0f, t)); uvs.Add(new Vector2(0.25f, t)); uvs.Add(new Vector2(0.5f, t)); uvs.Add(new Vector2(0.75f, t)); uvs.Add(new Vector2(1f, t));
            }

            for (int i = 0; i < arcSegments; i++)
            {
                for (int s = 0; s < 4; s++)
                {
                    int i0 = i * 5 + s;
                    int i1 = i0 + 1;
                    int i2 = (i + 1) * 5 + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>17. Raio / Relâmpago 3D em Zigue-Zague (26m ao longo de Z com 2 ramificações laterais para Relâmpago / Corrente Elétrica / Plasma).</summary>
        public static Mesh CreateLightningBoltMesh(int segments = 14, float length = 26f, float radius = 0.34f, float jitter = 0.85f)
        {
            Mesh mesh = new Mesh { name = "Mesh_LightningBolt3D" };
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();

            Vector3[] spine = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float z = Mathf.Lerp(-length * 0.5f, length * 0.5f, t);
                float env = Mathf.Sin(t * Mathf.PI); // Preso nas pontas, zigue-zague forte no meio
                float ox = Mathf.Sin(i * 2.7f) * jitter * env;
                float oy = Mathf.Cos(i * 3.9f) * jitter * 0.7f * env;
                spine[i] = new Vector3(ox, oy, z);
            }
            AppendTubeAlongSpine(verts, uvs, tris, spine, radius, sides: 5);

            // Ramificação 1
            Vector3[] branch1 = { spine[4], spine[4] + new Vector3(1.6f, 0.9f, 2.2f), spine[4] + new Vector3(2.9f, 0.3f, 4.8f) };
            AppendTubeAlongSpine(verts, uvs, tris, branch1, radius * 0.52f, sides: 4);

            // Ramificação 2
            Vector3[] branch2 = { spine[8], spine[8] + new Vector3(-1.7f, -0.7f, 2.5f), spine[8] + new Vector3(-3.1f, 0.4f, 5.1f) };
            AppendTubeAlongSpine(verts, uvs, tris, branch2, radius * 0.48f, sides: 4);

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>18. Garras do Abismo 3D: 3 lâminas/garras curvas gigantes paralelas rasgando o ar em arco amplo (6.6m de alcance).</summary>
        public static Mesh CreateAbyssClawMesh(int arcSegments = 20, float reachRadius = 4.6f, float bladeSpacing = 1.15f)
        {
            Mesh mesh = new Mesh { name = "Mesh_AbyssClaw3D" };
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();

            float[] yOffsets = { -bladeSpacing, 0f, bladeSpacing };
            float[] radScales = { 0.88f, 1.08f, 0.88f };
            float[] tiltDegs = { -12f, 0f, 12f };

            for (int b = 0; b < 3; b++)
            {
                int baseVert = verts.Count;
                float rBlade = reachRadius * radScales[b];
                float yOff = yOffsets[b];
                Quaternion tilt = Quaternion.Euler(0f, 0f, tiltDegs[b]);

                for (int i = 0; i <= arcSegments; i++)
                {
                    float t = i / (float)arcSegments; // 0 = base da garra, 1 = ponta afiada
                    float ang = Mathf.Lerp(-76f, 76f, t) * Mathf.Deg2Rad;
                    float taper = Mathf.Sin(t * Mathf.PI);
                    float chord = 1.35f * (0.08f + 0.92f * taper) * (b == 1 ? 1.15f : 0.92f);
                    float thick = 0.24f * (0.12f + 0.88f * taper);

                    Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                    Vector3 centerShift = new Vector3(0f, yOff, -rBlade * 0.45f);
                    Vector3 outer = tilt * (dir * (rBlade + chord * 0.55f)) + centerShift;
                    Vector3 inner = tilt * (dir * (rBlade - chord * 0.45f)) + centerShift;
                    Vector3 top = (outer + inner) * 0.5f + tilt * (Vector3.up * thick);
                    Vector3 bot = (outer + inner) * 0.5f - tilt * (Vector3.up * thick);

                    verts.Add(outer); verts.Add(top); verts.Add(inner); verts.Add(bot); verts.Add(outer);
                    uvs.Add(new Vector2(0f, t)); uvs.Add(new Vector2(0.25f, t)); uvs.Add(new Vector2(0.5f, t)); uvs.Add(new Vector2(0.75f, t)); uvs.Add(new Vector2(1f, t));
                }

                for (int i = 0; i < arcSegments; i++)
                {
                    for (int s = 0; s < 4; s++)
                    {
                        int i0 = baseVert + i * 5 + s;
                        int i1 = i0 + 1;
                        int i2 = baseVert + (i + 1) * 5 + s;
                        int i3 = i2 + 1;
                        tris.Add(i0); tris.Add(i2); tris.Add(i1);
                        tris.Add(i1); tris.Add(i2); tris.Add(i3);
                    }
                }
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AppendSharpSpike(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 basePos, Vector3 tipPos, float radius, int sides)
        {
            Vector3 axis = (tipPos - basePos).normalized;
            Vector3 right = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 fwd = Vector3.Cross(right, axis).normalized;

            int baseStart = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                Vector3 p = basePos + (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * radius;
                verts.Add(p);
                uvs.Add(new Vector2(s / (float)sides, 0f));
            }
            int tipIdx = verts.Count;
            verts.Add(tipPos);
            uvs.Add(new Vector2(0.5f, 1f));

            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                tris.Add(baseStart + s);
                tris.Add(tipIdx);
                tris.Add(baseStart + next);
            }
        }

        private static void AppendTubeAlongSpine(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3[] spine, float radius, int sides)
        {
            int ringStart = verts.Count;
            for (int i = 0; i < spine.Length; i++)
            {
                float t = i / (float)(spine.Length - 1);
                Vector3 fwd = i < spine.Length - 1 ? (spine[i + 1] - spine[i]).normalized : (spine[i] - spine[i - 1]).normalized;
                Vector3 right = Vector3.Cross(fwd, Mathf.Abs(fwd.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 up = Vector3.Cross(right, fwd).normalized;
                float r = radius * (1f - t * 0.35f);

                for (int s = 0; s <= sides; s++)
                {
                    float a = (s / (float)sides) * Mathf.PI * 2f;
                    verts.Add(spine[i] + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r);
                    uvs.Add(new Vector2(s / (float)sides, t));
                }
            }

            int stride = sides + 1;
            for (int i = 0; i < spine.Length - 1; i++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int i0 = ringStart + i * stride + s;
                    int i1 = i0 + 1;
                    int i2 = ringStart + (i + 1) * stride + s;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }
        }

        private static void AppendTaperedPrism(List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            Vector3 baseCenter, float bw, float bd, float tw, float td, float h)
        {
            float bhw = bw * 0.5f, bhd = bd * 0.5f;
            float thw = tw * 0.5f, thd = td * 0.5f;

            Vector3 b0 = baseCenter + new Vector3(-bhw, 0f, -bhd);
            Vector3 b1 = baseCenter + new Vector3( bhw, 0f, -bhd);
            Vector3 b2 = baseCenter + new Vector3( bhw, 0f,  bhd);
            Vector3 b3 = baseCenter + new Vector3(-bhw, 0f,  bhd);

            Vector3 t0 = baseCenter + new Vector3(-thw, h, -thd);
            Vector3 t1 = baseCenter + new Vector3( thw, h, -thd);
            Vector3 t2 = baseCenter + new Vector3( thw, h,  thd);
            Vector3 t3 = baseCenter + new Vector3(-thw, h,  thd);

            AddQuad(verts, uvs, tris, b0, b1, t1, t0); // Front
            AddQuad(verts, uvs, tris, b1, b2, t2, t1); // Right
            AddQuad(verts, uvs, tris, b2, b3, t3, t2); // Back
            AddQuad(verts, uvs, tris, b3, b0, t0, t3); // Left
            AddQuad(verts, uvs, tris, t0, t1, t2, t3); // Top
        }

        private static void AddQuad(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int start = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
            tris.Add(start); tris.Add(start + 2); tris.Add(start + 1);
            tris.Add(start); tris.Add(start + 3); tris.Add(start + 2);
        }
    }
}
