using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public class GrassMeshGeneratorWindow : EditorWindow
    {
        private string outputFolder = "Assets/_Project/Art/Meshes/Grass";
        private int randomSeed = 42;

        private int commonBlades = 6;
        private float commonHeight = 0.55f;
        private float commonWidth = 0.08f;
        private float commonBend = 0.18f;

        private int tallBlades = 5;
        private float tallHeight = 0.95f;
        private float tallWidth = 0.07f;
        private float tallBend = 0.35f;

        private int flowerBaseBlades = 5;
        private float flowerStemHeight = 0.65f;
        private float flowerHeadRadius = 0.11f;

        [MenuItem("MagicWorld/Tools/Grass Mesh Generator")]
        public static void ShowWindow()
        {
            GetWindow<GrassMeshGeneratorWindow>("Grass Mesh Generator");
        }

        private void OnGUI()
        {
            GUILayout.Label("Configurações Gerais", EditorStyles.boldLabel);
            outputFolder = EditorGUILayout.TextField("Pasta de Saída", outputFolder);
            randomSeed = EditorGUILayout.IntField("Seed Aleatória", randomSeed);

            EditorGUILayout.Space(8);
            GUILayout.Label("1. Grama Comum (Campina)", EditorStyles.boldLabel);
            commonBlades = EditorGUILayout.IntSlider("Lâminas", commonBlades, 3, 12);
            commonHeight = EditorGUILayout.Slider("Altura", commonHeight, 0.2f, 1.2f);
            commonWidth = EditorGUILayout.Slider("Largura Base", commonWidth, 0.03f, 0.2f);
            commonBend = EditorGUILayout.Slider("Curvatura", commonBend, 0.0f, 0.5f);

            EditorGUILayout.Space(8);
            GUILayout.Label("2. Grama Alta (Trigo / Capim)", EditorStyles.boldLabel);
            tallBlades = EditorGUILayout.IntSlider("Lâminas", tallBlades, 3, 10);
            tallHeight = EditorGUILayout.Slider("Altura", tallHeight, 0.5f, 1.8f);
            tallWidth = EditorGUILayout.Slider("Largura Base", tallWidth, 0.03f, 0.18f);
            tallBend = EditorGUILayout.Slider("Curvatura", tallBend, 0.0f, 0.8f);

            EditorGUILayout.Space(8);
            GUILayout.Label("3. Tufo com Flor", EditorStyles.boldLabel);
            flowerBaseBlades = EditorGUILayout.IntSlider("Lâminas Base", flowerBaseBlades, 3, 8);
            flowerStemHeight = EditorGUILayout.Slider("Altura da Flor", flowerStemHeight, 0.3f, 1.2f);
            flowerHeadRadius = EditorGUILayout.Slider("Raio das Pétalas", flowerHeadRadius, 0.05f, 0.25f);

            EditorGUILayout.Space(14);
            if (GUILayout.Button("Gerar 3 Malhas de Grama (.asset)", GUILayout.Height(36)))
            {
                GenerateAllMeshes();
            }
        }

        private void GenerateAllMeshes()
        {
            EnsureDirectoryExists(outputFolder);

            Random.InitState(randomSeed);
            Mesh commonMesh = BuildClumpMesh("Mesh_Grass_Common", commonBlades, commonHeight, commonWidth, commonBend, 3, 0.22f, false);
            SaveMeshAsset(commonMesh, Path.Combine(outputFolder, "Mesh_Grass_Common.asset"));

            Random.InitState(randomSeed + 101);
            Mesh tallMesh = BuildClumpMesh("Mesh_Grass_Tall", tallBlades, tallHeight, tallWidth, tallBend, 4, 0.20f, false);
            SaveMeshAsset(tallMesh, Path.Combine(outputFolder, "Mesh_Grass_Tall.asset"));

            Random.InitState(randomSeed + 202);
            Mesh flowerMesh = BuildClumpMesh("Mesh_Grass_Flower", flowerBaseBlades, commonHeight * 0.85f, commonWidth * 0.9f, commonBend * 0.9f, 3, 0.18f, true);
            SaveMeshAsset(flowerMesh, Path.Combine(outputFolder, "Mesh_Grass_Flower.asset"));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Malhas de grama geradas com sucesso em: " + outputFolder);
        }

        private Mesh BuildClumpMesh(string meshName, int bladeCount, float baseHeight, float baseWidth, float baseBend, int segments, float spreadRadius, bool includeFlower)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Color> colors = new List<Color>();
            List<int> triangles = new List<int>();

            for (int i = 0; i < bladeCount; i++)
            {
                float angle = (i / (float)bladeCount) * Mathf.PI * 2f + Random.Range(-0.35f, 0.35f);
                float dist = Random.Range(0.02f, spreadRadius);
                Vector3 rootPos = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);

                float yaw = angle + Random.Range(-0.5f, 0.5f);
                float height = baseHeight * Random.Range(0.75f, 1.25f);
                float width = baseWidth * Random.Range(0.85f, 1.15f);
                float bend = baseBend * Random.Range(0.7f, 1.3f);
                float bladeVariation = Random.value;

                AddBladeGeometry(vertices, normals, uvs, colors, triangles, rootPos, yaw, height, width, bend, segments, bladeVariation);
            }

            if (includeFlower)
            {
                AddFlowerGeometry(vertices, normals, uvs, colors, triangles, Vector3.zero, flowerStemHeight, flowerHeadRadius, Random.value);
            }

            Mesh mesh = new Mesh();
            mesh.name = meshName;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void AddBladeGeometry(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<Color> colors,
            List<int> triangles,
            Vector3 rootPos,
            float yawRad,
            float height,
            float width,
            float bend,
            int segments,
            float bladeVariation)
        {
            int startIndex = vertices.Count;
            Vector3 forward = new Vector3(Mathf.Cos(yawRad), 0f, Mathf.Sin(yawRad));
            Vector3 right = new Vector3(-forward.z, 0f, forward.x);

            for (int s = 0; s < segments; s++)
            {
                float t = s / (float)segments;
                float currentWidth = width * (1f - t * 0.78f);
                float y = height * t;
                float bendOffset = bend * (t * t);

                Vector3 center = rootPos + Vector3.up * y + forward * bendOffset;
                Vector3 leftVert = center - right * (currentWidth * 0.5f);
                Vector3 rightVert = center + right * (currentWidth * 0.5f);

                Color vertColor = new Color(t, 0f, bladeVariation, 1f);

                vertices.Add(leftVert);
                vertices.Add(rightVert);
                normals.Add(Vector3.up);
                normals.Add(Vector3.up);
                uvs.Add(new Vector2(0f, t));
                uvs.Add(new Vector2(1f, t));
                colors.Add(vertColor);
                colors.Add(vertColor);
            }

            Vector3 tipCenter = rootPos + Vector3.up * height + forward * bend;
            vertices.Add(tipCenter);
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 1f));
            colors.Add(new Color(1f, 0f, bladeVariation, 1f));

            for (int s = 0; s < segments - 1; s++)
            {
                int rowA = startIndex + s * 2;
                int rowB = startIndex + (s + 1) * 2;

                triangles.Add(rowA);
                triangles.Add(rowB);
                triangles.Add(rowA + 1);

                triangles.Add(rowA + 1);
                triangles.Add(rowB);
                triangles.Add(rowB + 1);
            }

            int lastRow = startIndex + (segments - 1) * 2;
            int tipIndex = startIndex + segments * 2;
            triangles.Add(lastRow);
            triangles.Add(tipIndex);
            triangles.Add(lastRow + 1);
        }

        private void AddFlowerGeometry(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<Color> colors,
            List<int> triangles,
            Vector3 rootPos,
            float stemHeight,
            float petalRadius,
            float variation)
        {
            AddBladeGeometry(vertices, normals, uvs, colors, triangles, rootPos, 0f, stemHeight, 0.03f, 0.08f, 3, variation);

            Vector3 headCenter = rootPos + Vector3.up * stemHeight + Vector3.right * 0.08f;
            int petalCount = 5;
            int centerIndex = vertices.Count;

            vertices.Add(headCenter);
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 1f));
            colors.Add(new Color(1f, 1f, variation, 1f));

            for (int p = 0; p < petalCount; p++)
            {
                float angle = (p / (float)petalCount) * Mathf.PI * 2f;
                float halfStep = (Mathf.PI / petalCount) * 0.65f;

                Vector3 leftDir = new Vector3(Mathf.Cos(angle - halfStep), 0.15f, Mathf.Sin(angle - halfStep));
                Vector3 rightDir = new Vector3(Mathf.Cos(angle + halfStep), 0.15f, Mathf.Sin(angle + halfStep));
                Vector3 tipDir = new Vector3(Mathf.Cos(angle), 0.25f, Mathf.Sin(angle));

                int baseIdx = vertices.Count;

                vertices.Add(headCenter + leftDir * (petalRadius * 0.55f));
                vertices.Add(headCenter + tipDir * petalRadius);
                vertices.Add(headCenter + rightDir * (petalRadius * 0.55f));

                for (int k = 0; k < 3; k++)
                {
                    normals.Add(Vector3.up);
                    uvs.Add(new Vector2(0.5f, 1f));
                    colors.Add(new Color(1f, 1f, variation, 1f));
                }

                triangles.Add(centerIndex);
                triangles.Add(baseIdx);
                triangles.Add(baseIdx + 1);

                triangles.Add(centerIndex);
                triangles.Add(baseIdx + 1);
                triangles.Add(baseIdx + 2);
            }
        }

        private void EnsureDirectoryExists(string folderPath)
        {
            if (!Directory.Exists(folderPath))
            {
                Directory.CreateDirectory(folderPath);
            }
        }

        private void SaveMeshAsset(Mesh mesh, string assetPath)
        {
            string normalizedPath = assetPath.Replace("\\", "/");
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(normalizedPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                DestroyImmediate(mesh);
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, normalizedPath);
            }
        }
    }
}