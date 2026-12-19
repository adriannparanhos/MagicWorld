using System.Collections.Generic;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Cortador literal de mundo para magias de Luz (Cutting):
    /// 1. Terreno Voxel (VoxelWorldManager): abre fendas/trincheiras físicas reais em rede (com detritos).
    /// 2. Unity Terrain (se houver): escava sulcos no heightmap.
    /// 3. Estruturas / Árvores / Pilares / Rochas / Objetos 3D: fatia literalmente a malha 3D ao longo
    ///    do plano do corte do feixe, separando a metade superior com Rigidbody (deslizando e caindo
    ///    com borda incandescente estilo corte laser de anime) e mantendo a base no chão!
    /// </summary>
    public static class LuxWorldCutter
    {
        private const int MaxSliceDepth = 2;
        private const float MinSliceBoundsSize = 0.45f;

        private static readonly Dictionary<int, float> _cooldownByObject = new Dictionary<int, float>();
        private static Material _sharedCutEdgeMat;

        public static int TerrainCutsExecuted { get; private set; }
        public static int StructuresSliced { get; private set; }

        /// <summary>
        /// Executa corte literal no objeto/terreno tocado pelo RaycastHit do feixe cortante.
        /// Retorna true se cortou terreno ou fatiou uma estrutura.
        /// </summary>
        public static bool TryCutWorldHit(RaycastHit hit, Vector3 beamDir, Vector3 sweepDir, Color beamColor, float cutRadius = 1.35f, bool isAuthoritativeCaster = true)
        {
            if (hit.collider == null) return false;
            GameObject hitGo = hit.collider.gameObject;

            // Nunca corta jogadores nem entidades de magia (estas são cortadas pelo SpellInteractionResolver)
            if (hitGo.GetComponentInParent<NetworkMagePlayer>() != null) return false;
            if (hitGo.GetComponentInParent<SpellEntity>() != null) return false;

            // 1. Terreno Voxel (VoxelChunk / VoxelWorldManager) -> Apenas o caster autoritativo envia RPC de escavação (evita duplicação!)
            if (hitGo.GetComponentInParent<VoxelChunk>() != null)
            {
                if (!isAuthoritativeCaster) return false;
                return CarveVoxelTrench(hit.point, beamDir, cutRadius);
            }

            // 2. Unity Terrain (caso a cena use Terrain nativo) -> Escava sulco no heightmap
            Terrain unityTerrain = hitGo.GetComponentInParent<Terrain>();
            if (unityTerrain != null && unityTerrain.terrainData != null)
            {
                return CarveUnityTerrainTrench(unityTerrain, hit.point, cutRadius);
            }

            // 3. Estrutura / Árvore / Pilar / Rocha / Parede 3D -> Fatia literalmente em duas metades!
            return TrySliceStructure(hit, beamDir, sweepDir, beamColor);
        }

        private static bool CarveVoxelTrench(Vector3 hitPoint, Vector3 beamDir, float cutRadius)
        {
            VoxelWorldManager vw = VoxelWorldManager.Instance;
            if (vw == null) return false;

            float r = Mathf.Clamp(cutRadius, 0.9f, 2.6f);
            // Escava no ponto exato do toque + levemente para dentro na direção do feixe para abrir fenda nítida
            int carved = vw.ExplodeRadius(hitPoint + beamDir * 0.35f, r, debrisChance: 0.45f);
            carved += vw.ExplodeRadius(hitPoint + Vector3.down * 0.85f, r * 0.85f, debrisChance: 0.30f);

            if (carved > 0)
            {
                TerrainCutsExecuted++;
                return true;
            }
            return false;
        }

        private static bool CarveUnityTerrainTrench(Terrain terrain, Vector3 worldPos, float radius)
        {
            TerrainData td = terrain.terrainData;
            Vector3 local = worldPos - terrain.transform.position;
            int hmRes = td.heightmapResolution;
            int cx = Mathf.RoundToInt((local.x / td.size.x) * (hmRes - 1));
            int cz = Mathf.RoundToInt((local.z / td.size.z) * (hmRes - 1));
            int rCells = Mathf.Clamp(Mathf.RoundToInt((radius / td.size.x) * hmRes), 1, 6);

            int x0 = Mathf.Clamp(cx - rCells, 0, hmRes - 1);
            int z0 = Mathf.Clamp(cz - rCells, 0, hmRes - 1);
            int w = Mathf.Clamp(cx + rCells, 0, hmRes - 1) - x0 + 1;
            int h = Mathf.Clamp(cz + rCells, 0, hmRes - 1) - z0 + 1;
            if (w <= 0 || h <= 0) return false;

            float[,] heights = td.GetHeights(x0, z0, w, h);
            float depthNorm = 1.15f / Mathf.Max(1f, td.size.y);
            bool modified = false;
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = (x0 + x - cx) / (float)Mathf.Max(1, rCells);
                    float dz = (z0 + z - cz) / (float)Mathf.Max(1, rCells);
                    float d2 = dx * dx + dz * dz;
                    if (d2 <= 1f)
                    {
                        float falloff = 1f - d2;
                        heights[z, x] = Mathf.Max(0f, heights[z, x] - depthNorm * falloff);
                        modified = true;
                    }
                }
            }

            if (modified)
            {
                td.SetHeights(x0, z0, heights);
                TerrainCutsExecuted++;
            }
            return modified;
        }

        private static bool TrySliceStructure(RaycastHit hit, Vector3 beamDir, Vector3 sweepDir, Color beamColor)
        {
            GameObject target = hit.collider.gameObject;
            MeshFilter mf = target.GetComponent<MeshFilter>();
            MeshRenderer mr = target.GetComponent<MeshRenderer>();

            if (mf == null || mr == null)
            {
                mf = target.GetComponentInChildren<MeshFilter>();
                mr = target.GetComponentInChildren<MeshRenderer>();
                if (mf != null) target = mf.gameObject;
            }
            if (mf == null || mr == null || mf.sharedMesh == null) return false;

            // Respeita limite de profundidade de corte e cooldown por pedaço
            SlicedStructurePiece piece = target.GetComponent<SlicedStructurePiece>();
            if (piece != null && piece.SliceDepth >= MaxSliceDepth) return false;

            int id = target.GetHashCode();
            float now = Time.time;
            if (_cooldownByObject.TryGetValue(id, out float nextAllowed) && now < nextAllowed)
                return false;

            Bounds wb = mr.bounds;
            if (wb.size.magnitude < MinSliceBoundsSize) return false;

            // Plano de corte: perpendicular ao feixe + direção da varredura (ou inclinado 14° estilo corte de espada/laser)
            Vector3 cutNormal = Vector3.Cross(beamDir.normalized, sweepDir.sqrMagnitude > 0.05f ? sweepDir.normalized : Vector3.right);
            if (cutNormal.sqrMagnitude < 0.05f) cutNormal = (Vector3.up + target.transform.right * 0.24f).normalized;
            else cutNormal.Normalize();
            if (cutNormal.y < 0f) cutNormal = -cutNormal; // Garante que "upper" seja sempre a metade de cima

            int nextDepth = (piece != null ? piece.SliceDepth : 0) + 1;
            Material origMat = mr.sharedMaterial;
            Material cutMat = GetCutEdgeMaterial(beamColor);

            GameObject upperHalf = null;
            GameObject lowerHalf = null;

            if (mf.sharedMesh.isReadable)
            {
                if (SliceReadableMesh(mf.sharedMesh, target.transform, hit.point, cutNormal, out Mesh upperMesh, out Mesh lowerMesh))
                {
                    lowerHalf = SpawnSlicedHalf(target.name + "_Base", target.transform, lowerMesh, origMat, cutMat, nextDepth, isDynamicUpper: false, cutNormal, beamDir);
                    upperHalf = SpawnSlicedHalf(target.name + "_SlicedTop", target.transform, upperMesh, origMat, cutMat, nextDepth, isDynamicUpper: true, cutNormal, beamDir);
                }
            }

            // Fallback limpo para malhas não-legíveis (isReadable == false) ou planos muito na borda: divide fisicamente em 2 blocos proporcionais
            if (upperHalf == null || lowerHalf == null)
            {
                SpawnFallbackSplitHalves(target, mr, origMat, cutMat, nextDepth, cutNormal, beamDir, out lowerHalf, out upperHalf);
            }

            // Desativa e remove o objeto original intacto
            target.SetActive(false);
            Object.Destroy(target);

            if (lowerHalf != null) _cooldownByObject[lowerHalf.GetHashCode()] = now + 0.50f;
            if (upperHalf != null) _cooldownByObject[upperHalf.GetHashCode()] = now + 0.50f;

            StructuresSliced++;
            Debug.Log($"[LuxWorldCutter] Estrutura '{hit.collider.gameObject.name}' CORTADA AO MEIO por feixe de Luz!");
            return true;
        }

        private static GameObject SpawnSlicedHalf(string name, Transform sourceTransform, Mesh mesh, Material mainMat, Material cutMat,
            int depth, bool isDynamicUpper, Vector3 cutNormal, Vector3 beamDir)
        {
            GameObject go = new GameObject(name);
            go.layer = sourceTransform.gameObject.layer;
            go.transform.position = sourceTransform.position + (isDynamicUpper ? cutNormal * 0.06f : Vector3.zero);
            go.transform.rotation = sourceTransform.rotation;
            go.transform.localScale = sourceTransform.localScale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mesh.subMeshCount > 1 ? new[] { mainMat, cutMat } : new[] { mainMat };

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = isDynamicUpper;

            SlicedStructurePiece tag = go.AddComponent<SlicedStructurePiece>();
            tag.SliceDepth = depth;

            if (isDynamicUpper)
            {
                Rigidbody rb = go.AddComponent<Rigidbody>();
                rb.mass = Mathf.Clamp(mesh.bounds.size.magnitude * 2.5f, 1.5f, 25f);
                Vector3 slideDir = (beamDir.normalized * 0.65f + Vector3.Cross(cutNormal, beamDir).normalized * 0.45f + cutNormal * 0.55f).normalized;
                rb.linearVelocity = slideDir * 4.8f + Vector3.up * 1.8f;
                rb.angularVelocity = Random.onUnitSphere * 2.4f;
                Object.Destroy(go, 14f); // Limpa pedaços caídos após 14s para manter performance PvP
            }

            return go;
        }

        private static void SpawnFallbackSplitHalves(GameObject original, MeshRenderer origMr, Material origMat, Material cutMat,
            int depth, Vector3 cutNormal, Vector3 beamDir, out GameObject lowerHalf, out GameObject upperHalf)
        {
            Bounds b = origMr.bounds;
            Vector3 halfExt = b.extents;
            float hHalf = Mathf.Max(0.25f, halfExt.y);

            lowerHalf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lowerHalf.name = original.name + "_Base";
            lowerHalf.layer = original.layer;
            lowerHalf.transform.position = new Vector3(b.center.x, b.min.y + hHalf * 0.5f, b.center.z);
            lowerHalf.transform.localScale = new Vector3(Mathf.Max(0.3f, b.size.x), hHalf, Mathf.Max(0.3f, b.size.z));
            lowerHalf.GetComponent<MeshRenderer>().sharedMaterial = origMat;
            lowerHalf.AddComponent<SlicedStructurePiece>().SliceDepth = depth;

            upperHalf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            upperHalf.name = original.name + "_SlicedTop";
            upperHalf.layer = original.layer;
            upperHalf.transform.position = new Vector3(b.center.x, b.center.y + hHalf * 0.5f + 0.08f, b.center.z);
            upperHalf.transform.localScale = new Vector3(Mathf.Max(0.3f, b.size.x), hHalf, Mathf.Max(0.3f, b.size.z));
            upperHalf.GetComponent<MeshRenderer>().sharedMaterial = origMat;
            upperHalf.AddComponent<SlicedStructurePiece>().SliceDepth = depth;

            Rigidbody rb = upperHalf.AddComponent<Rigidbody>();
            rb.mass = 4f;
            rb.linearVelocity = (beamDir.normalized * 3.8f + cutNormal * 2.5f + Vector3.up * 2.0f);
            rb.angularVelocity = Random.onUnitSphere * 2.8f;
            Object.Destroy(upperHalf, 14f);
        }

        /// <summary>Fatia matematicamente uma malha 3D ao longo de um plano em world space, separando em sub-malhas Upper e Lower com borda selada.</summary>
        private static bool SliceReadableMesh(Mesh source, Transform tr, Vector3 worldPlanePoint, Vector3 worldPlaneNormal, out Mesh upperMesh, out Mesh lowerMesh)
        {
            upperMesh = null;
            lowerMesh = null;

            Vector3 localPt = tr.InverseTransformPoint(worldPlanePoint);
            Vector3 localNormal = tr.InverseTransformDirection(worldPlaneNormal).normalized;
            Plane plane = new Plane(localNormal, localPt);

            Vector3[] srcVerts = source.vertices;
            Vector3[] srcNorms = source.normals != null && source.normals.Length == srcVerts.Length ? source.normals : null;
            Vector2[] srcUvs = source.uv != null && source.uv.Length == srcVerts.Length ? source.uv : null;
            int[] srcTris = source.triangles;

            List<Vector3> uV = new List<Vector3>(), lV = new List<Vector3>();
            List<Vector3> uN = new List<Vector3>(), lN = new List<Vector3>();
            List<Vector2> uU = new List<Vector2>(), lU = new List<Vector2>();
            List<int> uT = new List<int>(), lT = new List<int>();
            List<Vector3> cutEdgePoints = new List<Vector3>();

            for (int i = 0; i < srcTris.Length; i += 3)
            {
                int i0 = srcTris[i], i1 = srcTris[i + 1], i2 = srcTris[i + 2];
                Vector3 v0 = srcVerts[i0], v1 = srcVerts[i1], v2 = srcVerts[i2];
                Vector3 n0 = srcNorms != null ? srcNorms[i0] : Vector3.up;
                Vector3 n1 = srcNorms != null ? srcNorms[i1] : Vector3.up;
                Vector3 n2 = srcNorms != null ? srcNorms[i2] : Vector3.up;
                Vector2 uv0 = srcUvs != null ? srcUvs[i0] : Vector2.zero;
                Vector2 uv1 = srcUvs != null ? srcUvs[i1] : Vector2.zero;
                Vector2 uv2 = srcUvs != null ? srcUvs[i2] : Vector2.zero;

                bool s0 = plane.GetSide(v0);
                bool s1 = plane.GetSide(v1);
                bool s2 = plane.GetSide(v2);

                if (s0 && s1 && s2)
                {
                    AddTri(uV, uN, uU, uT, v0, v1, v2, n0, n1, n2, uv0, uv1, uv2);
                }
                else if (!s0 && !s1 && !s2)
                {
                    AddTri(lV, lN, lU, lT, v0, v1, v2, n0, n1, n2, uv0, uv1, uv2);
                }
                else
                {
                    // Triângulo cruza o plano: identifica o vértice isolado (a) e os dois do outro lado (b, c)
                    if (s0 != s1 && s0 != s2)
                        SplitTriangle(plane, s0, v0, v1, v2, n0, n1, n2, uv0, uv1, uv2, uV, uN, uU, uT, lV, lN, lU, lT, cutEdgePoints);
                    else if (s1 != s0 && s1 != s2)
                        SplitTriangle(plane, s1, v1, v2, v0, n1, n2, n0, uv1, uv2, uv0, uV, uN, uU, uT, lV, lN, lU, lT, cutEdgePoints);
                    else
                        SplitTriangle(plane, s2, v2, v0, v1, n2, n0, n1, uv2, uv0, uv1, uV, uN, uU, uT, lV, lN, lU, lT, cutEdgePoints);
                }
            }

            if (uT.Count < 3 || lT.Count < 3) return false;

            upperMesh = BuildHalfMesh("SlicedUpper", uV, uN, uU, uT, cutEdgePoints, -localNormal);
            lowerMesh = BuildHalfMesh("SlicedLower", lV, lN, lU, lT, cutEdgePoints, localNormal);
            return true;
        }

        private static void SplitTriangle(Plane plane, bool soloIsUpper,
            Vector3 va, Vector3 vb, Vector3 vc,
            Vector3 na, Vector3 nb, Vector3 nc,
            Vector2 uva, Vector2 uvb, Vector2 uvc,
            List<Vector3> uV, List<Vector3> uN, List<Vector2> uU, List<int> uT,
            List<Vector3> lV, List<Vector3> lN, List<Vector2> lU, List<int> lT,
            List<Vector3> cutPts)
        {
            IntersectEdge(plane, va, vb, na, nb, uva, uvb, out Vector3 pab, out Vector3 nab, out Vector2 uvab);
            IntersectEdge(plane, va, vc, na, nc, uva, uvc, out Vector3 pac, out Vector3 nac, out Vector2 uvac);
            cutPts.Add(pab);
            cutPts.Add(pac);

            if (soloIsUpper)
            {
                AddTri(uV, uN, uU, uT, va, pab, pac, na, nab, nac, uva, uvab, uvac);
                AddTri(lV, lN, lU, lT, pab, vb, vc, nab, nb, nc, uvab, uvb, uvc);
                AddTri(lV, lN, lU, lT, pab, vc, pac, nab, nc, nac, uvab, uvc, uvac);
            }
            else
            {
                AddTri(lV, lN, lU, lT, va, pab, pac, na, nab, nac, uva, uvab, uvac);
                AddTri(uV, uN, uU, uT, pab, vb, vc, nab, nb, nc, uvab, uvb, uvc);
                AddTri(uV, uN, uU, uT, pab, vc, pac, nab, nc, nac, uvab, uvc, uvac);
            }
        }

        private static void IntersectEdge(Plane plane, Vector3 a, Vector3 b, Vector3 na, Vector3 nb, Vector2 uva, Vector2 uvb,
            out Vector3 p, out Vector3 n, out Vector2 uv)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude;
            float t = 0.5f;
            if (len > 0.0001f && plane.Raycast(new Ray(a, dir / len), out float enter))
                t = Mathf.Clamp01(enter / len);
            p = Vector3.Lerp(a, b, t);
            n = Vector3.Lerp(na, nb, t).normalized;
            uv = Vector2.Lerp(uva, uvb, t);
        }

        private static void AddTri(List<Vector3> V, List<Vector3> N, List<Vector2> U, List<int> T,
            Vector3 v0, Vector3 v1, Vector3 v2, Vector3 n0, Vector3 n1, Vector3 n2, Vector2 uv0, Vector2 uv1, Vector2 uv2)
        {
            int s = V.Count;
            V.Add(v0); V.Add(v1); V.Add(v2);
            N.Add(n0); N.Add(n1); N.Add(n2);
            U.Add(uv0); U.Add(uv1); U.Add(uv2);
            T.Add(s); T.Add(s + 1); T.Add(s + 2);
        }

        private static Mesh BuildHalfMesh(string name, List<Vector3> V, List<Vector3> N, List<Vector2> U, List<int> mainTris, List<Vector3> cutPts, Vector3 capNormal)
        {
            Mesh m = new Mesh { name = name };
            List<int> capTris = new List<int>();

            // Fecha a face cortada (submesh 1 com material incandescente de corte laser!)
            if (cutPts.Count >= 4)
            {
                Vector3 center = Vector3.zero;
                for (int i = 0; i < cutPts.Count; i++) center += cutPts[i];
                center /= cutPts.Count;

                int centerIdx = V.Count;
                V.Add(center);
                N.Add(capNormal);
                U.Add(new Vector2(0.5f, 0.5f));

                for (int i = 0; i < cutPts.Count; i += 2)
                {
                    Vector3 p0 = cutPts[i];
                    Vector3 p1 = cutPts[i + 1];
                    int a = V.Count;
                    V.Add(p0); N.Add(capNormal); U.Add(new Vector2(0f, 0.5f));
                    V.Add(p1); N.Add(capNormal); U.Add(new Vector2(1f, 0.5f));

                    Vector3 triN = Vector3.Cross(p0 - center, p1 - center);
                    if (Vector3.Dot(triN, capNormal) >= 0f)
                    {
                        capTris.Add(centerIdx); capTris.Add(a); capTris.Add(a + 1);
                    }
                    else
                    {
                        capTris.Add(centerIdx); capTris.Add(a + 1); capTris.Add(a);
                    }
                }
            }

            m.SetVertices(V);
            m.SetNormals(N);
            m.SetUVs(0, U);
            if (capTris.Count > 0)
            {
                m.subMeshCount = 2;
                m.SetTriangles(mainTris, 0);
                m.SetTriangles(capTris, 1);
            }
            else
            {
                m.SetTriangles(mainTris, 0);
            }
            m.RecalculateBounds();
            return m;
        }

        private static Material GetCutEdgeMaterial(Color beamColor)
        {
            if (_sharedCutEdgeMat == null)
            {
                Shader sh = Shader.Find("MagicWorld/CuratedVFX/SG_EnergyBlade")
                         ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedCutEdgeMat = new Material(sh) { name = "MAT_Runtime_LuxSlicedEdge" };
                if (_sharedCutEdgeMat.HasProperty("_CoreColor"))
                    _sharedCutEdgeMat.SetColor("_CoreColor", new Color(5.2f, 4.5f, 2.2f, 1f));
                if (_sharedCutEdgeMat.HasProperty("_EdgeColor"))
                    _sharedCutEdgeMat.SetColor("_EdgeColor", new Color(3.6f, 1.8f, 0.25f, 1f));
            }
            return _sharedCutEdgeMat;
        }
    }

    /// <summary>Marca pedaços já cortados para limitar profundidade de fatiamento e evitar fragmentação infinita.</summary>
    public sealed class SlicedStructurePiece : MonoBehaviour
    {
        public int SliceDepth = 1;
    }
}
