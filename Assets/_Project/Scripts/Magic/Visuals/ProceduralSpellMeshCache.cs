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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _invertedFunnelMesh = null;
            _accretionDiskMesh = null;
            _crystalSpikeMesh = null;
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
    }
}
