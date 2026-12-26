using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Gerador estático de meshes procedurais com cache único em memória (zero alocação em runtime)
    /// para os arquétipos visuais de Penta + Flux (Vortex, Singularity, Eruption).
    /// </summary>
    public static class ProceduralSpellMeshCache
    {
        private static Mesh _invertedFunnelMesh;
        private static Mesh _accretionDiskMesh;
        private static Mesh _crystalSpikeMesh;
        private static Mesh _crescentSlashMesh;
        private static Mesh _tidalWaveMesh;
        private static Mesh _serpentHeadMesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _invertedFunnelMesh = null;
            _accretionDiskMesh = null;
            _crystalSpikeMesh = null;
            _crescentSlashMesh = null;
            _tidalWaveMesh = null;
            _serpentHeadMesh = null;
        }

        /// <summary>
        /// Cone invertido aberto (sem tampas): raio base 0.35f alargando exponencialmente até 2.6f no topo,
        /// altura 12f, 28 segmentos radiais x 10 segmentos verticais, UVs contínuos (u=0..1, v=0..1).
        /// </summary>
        public static Mesh GetInvertedFunnelMesh()
        {
            if (_invertedFunnelMesh != null) return _invertedFunnelMesh;

            const int radialSegments = 28;
            const int verticalSegments = 10;
            const float baseRadius = 0.35f;
            const float topRadius = 2.6f;
            const float height = 12f;

            int vertCount = (radialSegments + 1) * (verticalSegments + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            int[] tris = new int[radialSegments * verticalSegments * 6];

            int idx = 0;
            for (int y = 0; y <= verticalSegments; y++)
            {
                float v = y / (float)verticalSegments;
                float radius = Mathf.Lerp(baseRadius, topRadius, Mathf.Pow(v, 1.55f));
                float posY = v * height;

                for (int x = 0; x <= radialSegments; x++)
                {
                    float u = x / (float)radialSegments;
                    float angle = u * Mathf.PI * 2f;
                    verts[idx] = new Vector3(Mathf.Cos(angle) * radius, posY, Mathf.Sin(angle) * radius);
                    uvs[idx] = new Vector2(u, v);
                    idx++;
                }
            }

            int ti = 0;
            int stride = radialSegments + 1;
            for (int y = 0; y < verticalSegments; y++)
            {
                for (int x = 0; x < radialSegments; x++)
                {
                    int a = y * stride + x;
                    int b = a + stride;
                    int c = a + 1;
                    int d = b + 1;

                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                    tris[ti++] = c; tris[ti++] = b; tris[ti++] = d;
                }
            }

            Mesh mesh = new Mesh { name = "Procedural_InvertedFunnel" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _invertedFunnelMesh = mesh;
            return mesh;
        }

        /// <summary>
        /// Anel/disco plano com furo central (raio interno 1.05f, raio externo 3.4f, 36 segmentos)
        /// com UVs polares mapeados para rotação contínua.
        /// </summary>
        public static Mesh GetAccretionDiskMesh()
        {
            if (_accretionDiskMesh != null) return _accretionDiskMesh;

            const int segments = 36;
            const float innerRadius = 1.05f;
            const float outerRadius = 3.4f;

            Vector3[] verts = new Vector3[(segments + 1) * 2];
            Vector2[] uvs = new Vector2[(segments + 1) * 2];
            int[] tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float angle = u * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                verts[i * 2] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
                verts[i * 2 + 1] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);

                // UVs polares: u ao redor (rotação contínua), v de 0.05 (borda interna) a 0.95 (borda externa)
                uvs[i * 2] = new Vector2(u * 2f, 0.05f);
                uvs[i * 2 + 1] = new Vector2(u * 2f, 0.95f);
            }

            int ti = 0;
            for (int i = 0; i < segments; i++)
            {
                int i0 = i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;

                tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
            }

            Mesh mesh = new Mesh { name = "Procedural_AccretionDisk" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _accretionDiskMesh = mesh;
            return mesh;
        }

        /// <summary>
        /// Cone/prisma facetado irregular (6 lados, ponta afiada) para erupções de rocha, magma e cristal.
        /// Base em y=0, ponta em y=1.
        /// </summary>
        public static Mesh GetCrystalSpikeMesh()
        {
            if (_crystalSpikeMesh != null) return _crystalSpikeMesh;

            const int sides = 6;
            float[] irregularRadii = { 0.42f, 0.34f, 0.46f, 0.31f, 0.44f, 0.36f };

            Vector3[] verts = new Vector3[sides * 3];
            Vector2[] uvs = new Vector2[sides * 3];
            int[] tris = new int[sides * 3];
            Vector3 tip = new Vector3(0.03f, 1.0f, -0.02f);

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                float a0 = (i / (float)sides) * Mathf.PI * 2f;
                float a1 = (next / (float)sides) * Mathf.PI * 2f;

                Vector3 p0 = new Vector3(Mathf.Cos(a0) * irregularRadii[i], 0f, Mathf.Sin(a0) * irregularRadii[i]);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * irregularRadii[next], 0f, Mathf.Sin(a1) * irregularRadii[next]);

                int idx = i * 3;
                verts[idx] = p0;
                verts[idx + 1] = tip;
                verts[idx + 2] = p1;

                uvs[idx] = new Vector2(0f, 0.08f);
                uvs[idx + 1] = new Vector2(0.5f, 0.96f);
                uvs[idx + 2] = new Vector2(1f, 0.08f);

                tris[idx] = idx;
                tris[idx + 1] = idx + 1;
                tris[idx + 2] = idx + 2;
            }

            Mesh mesh = new Mesh { name = "Procedural_CrystalSpike" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _crystalSpikeMesh = mesh;
            return mesh;
        }

        /// <summary>
        /// Lâmina curva em Meia-Lua estilo anime (Getsuga Tensho / Corte de Vento ou Luz Negra).
        /// Aponta para +Z, largura em X (-1.6..+1.6), dupla-face com espessura leve.
        /// </summary>
        public static Mesh GetCrescentSlashMesh()
        {
            if (_crescentSlashMesh != null) return _crescentSlashMesh;

            const int segs = 20;
            Vector3[] verts = new Vector3[(segs + 1) * 2];
            Vector2[] uvs = new Vector2[(segs + 1) * 2];
            int[] tris = new int[segs * 12]; // frente + verso

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs; // 0..1 ao longo do arco
                float ang = Mathf.Lerp(-72f, 72f, t) * Mathf.Deg2Rad;
                float edgeTaper = Mathf.Sin(t * Mathf.PI); // 0 nas pontas afiadas, 1 no centro

                float outerR = 1.65f;
                float innerR = outerR - (0.72f * Mathf.Pow(edgeTaper, 0.75f));

                float sx = Mathf.Sin(ang);
                float cz = Mathf.Cos(ang) - 0.55f;

                verts[i * 2] = new Vector3(sx * outerR, 0f, cz * outerR);
                verts[i * 2 + 1] = new Vector3(sx * innerR, 0f, cz * innerR);

                uvs[i * 2] = new Vector2(t, 1f);
                uvs[i * 2 + 1] = new Vector2(t, 0f);
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int a = i * 2;
                int b = a + 1;
                int c = a + 2;
                int d = a + 3;

                // Topo
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                // Baixo
                tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
            }

            Mesh mesh = new Mesh { name = "Procedural_CrescentSlash" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _crescentSlashMesh = mesh;
            return mesh;
        }

        /// <summary>
        /// Onda/Tsunami estilizado curvando para frente (+Z), largura em X (-1.8..+1.8), altura ~2.1m.
        /// </summary>
        public static Mesh GetTidalWaveMesh()
        {
            if (_tidalWaveMesh != null) return _tidalWaveMesh;

            const int widthSegs = 12;
            const int curlSegs = 10;
            Vector3[] verts = new Vector3[(widthSegs + 1) * (curlSegs + 1)];
            Vector2[] uvs = new Vector2[(widthSegs + 1) * (curlSegs + 1)];
            int[] tris = new int[widthSegs * curlSegs * 12];

            int idx = 0;
            for (int y = 0; y <= curlSegs; y++)
            {
                float v = y / (float)curlSegs; // 0 = base atrás, 1 = crista curvada na frente
                // Perfil de onda quebrando em arco
                float angle = v * Mathf.PI * 1.12f;
                float zBase = Mathf.Lerp(-1.1f, 0.85f, v) + Mathf.Sin(angle) * 0.42f;
                float yBase = Mathf.Sin(v * Mathf.PI * 0.78f) * 2.15f;
                if (v > 0.72f)
                {
                    float tip = (v - 0.72f) / 0.28f;
                    zBase += tip * 0.55f;
                    yBase -= tip * tip * 0.55f;
                }

                for (int x = 0; x <= widthSegs; x++)
                {
                    float u = x / (float)widthSegs;
                    float nx = (u - 0.5f) * 2f; // -1..+1
                    float arch = 1f - nx * nx * 0.38f;
                    float px = nx * 1.95f;
                    float py = Mathf.Max(0f, yBase * arch);
                    float pz = zBase * arch + Mathf.Cos(u * Mathf.PI * 3f) * 0.08f;

                    verts[idx] = new Vector3(px, py, pz);
                    uvs[idx] = new Vector2(u, v);
                    idx++;
                }
            }

            int ti = 0;
            int stride = widthSegs + 1;
            for (int y = 0; y < curlSegs; y++)
            {
                for (int x = 0; x < widthSegs; x++)
                {
                    int a = y * stride + x;
                    int b = a + stride;
                    int c = a + 1;
                    int d = b + 1;

                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                    tris[ti++] = c; tris[ti++] = b; tris[ti++] = d;
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = c; tris[ti++] = d; tris[ti++] = b;
                }
            }

            Mesh mesh = new Mesh { name = "Procedural_TidalWave" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _tidalWaveMesh = mesh;
            return mesh;
        }

        /// <summary>
        /// Cabeça estilizada de Dragão / Serpente Elemental com chifres apontando para +Z.
        /// </summary>
        public static Mesh GetSerpentHeadMesh()
        {
            if (_serpentHeadMesh != null) return _serpentHeadMesh;

            Vector3[] verts =
            {
                new Vector3(0f, 0.05f, 1.45f),     // 0: ponta do focinho
                new Vector3(-0.48f, 0.28f, 0.15f), // 1: bochecha superior esq
                new Vector3(0.48f, 0.28f, 0.15f),  // 2: bochecha superior dir
                new Vector3(0f, 0.56f, -0.15f),    // 3: crista central
                new Vector3(-0.34f, -0.26f, 0.25f),// 4: mandíbula esq
                new Vector3(0.34f, -0.26f, 0.25f), // 5: mandíbula dir
                new Vector3(0f, -0.18f, -0.55f),   // 6: base garganta
                new Vector3(-0.82f, 0.72f, -1.10f),// 7: chifre esq
                new Vector3(0.82f, 0.72f, -1.10f), // 8: chifre dir
                new Vector3(0f, 0.18f, -0.78f)     // 9: nuca
            };

            int[] tris =
            {
                0, 3, 1,  0, 2, 3,
                0, 1, 4,  0, 5, 2,  0, 4, 5,
                1, 3, 7,  3, 2, 8,
                1, 7, 9,  2, 9, 8,  3, 9, 7,  3, 8, 9,
                1, 9, 6,  1, 6, 4,  2, 6, 9,  2, 5, 6,
                4, 6, 5
            };

            Vector2[] uvs = new Vector2[verts.Length];
            for (int i = 0; i < verts.Length; i++)
                uvs[i] = new Vector2(verts[i].x * 0.5f + 0.5f, Mathf.InverseLerp(-1.1f, 1.45f, verts[i].z));

            Mesh mesh = new Mesh { name = "Procedural_SerpentHead" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _serpentHeadMesh = mesh;
            return mesh;
        }
    }
}
