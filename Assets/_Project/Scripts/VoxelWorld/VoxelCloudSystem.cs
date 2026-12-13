using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Gera proceduralmente agrupamentos de nuvens em blocos achatados flutuando alto acima das montanhas
    /// (Y = 38..46) e deslizando suavemente pelo céu em loop contínuo.
    /// </summary>
    public sealed class VoxelCloudSystem : MonoBehaviour
    {
        [Header("Cloud Settings")]
        [SerializeField] private int cloudClusterCount = 26;
        [SerializeField] private float minHeightY = 40f;
        [SerializeField] private float maxHeightY = 50f;
        [SerializeField] private float areaHalfExtent = 135f;
        [SerializeField] private float driftSpeed = 1.6f;

        private readonly List<Transform> _clouds = new List<Transform>();
        private Material _cloudMat;

        private void Start()
        {
            GenerateClouds();
        }

        private void Update()
        {
            float dx = driftSpeed * Time.deltaTime;
            for (int i = 0; i < _clouds.Count; i++)
            {
                Transform c = _clouds[i];
                if (c == null) continue;
                Vector3 p = c.position;
                p.x += dx;
                if (p.x > areaHalfExtent) p.x = -areaHalfExtent;
                c.position = p;
            }
        }

        private void GenerateClouds()
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
            _cloudMat = new Material(sh);
            Color cloudColor = new Color(0.96f, 0.98f, 1.0f, 0.88f);
            _cloudMat.color = cloudColor;
            if (_cloudMat.HasProperty("_BaseColor")) _cloudMat.SetColor("_BaseColor", cloudColor);

            System.Random rng = new System.Random(2026);
            GameObject container = new GameObject("VoxelClouds");
            container.transform.SetParent(transform, false);

            for (int i = 0; i < cloudClusterCount; i++)
            {
                GameObject cluster = new GameObject($"CloudCluster_{i}");
                cluster.transform.SetParent(container.transform, false);

                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * areaHalfExtent;
                float y = Mathf.Lerp(minHeightY, maxHeightY, (float)rng.NextDouble());
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * areaHalfExtent;
                cluster.transform.position = new Vector3(x, y, z);

                int puffs = rng.Next(3, 6);
                for (int p = 0; p < puffs; p++)
                {
                    GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    block.name = $"CloudBlock_{p}";
                    block.transform.SetParent(cluster.transform, false);
                    block.transform.localPosition = new Vector3(
                        (float)(rng.NextDouble() * 2.0 - 1.0) * 4.2f,
                        (float)(rng.NextDouble() * 2.0 - 1.0) * 0.5f,
                        (float)(rng.NextDouble() * 2.0 - 1.0) * 3.0f);
                    block.transform.localScale = new Vector3(
                        (float)(4.5 + rng.NextDouble() * 5.0),
                        (float)(1.1 + rng.NextDouble() * 0.8),
                        (float)(3.5 + rng.NextDouble() * 4.0));

                    Collider col = block.GetComponent<Collider>();
                    if (col != null) Destroy(col);

                    MeshRenderer mr = block.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        mr.sharedMaterial = _cloudMat;
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                    }
                }

                _clouds.Add(cluster.transform);
            }
        }
    }
}
