using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.Spells.Lua
{
    public static class ProceduralShapeFactory
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static Mesh _cachedConeMesh;
        private static Mesh _cachedRingMesh;
        private static Material _cachedParticleMaterial;

        public static GameObject CreateShape(
            string shapeName,
            Vector3 position,
            Vector3 scale,
            Color color,
            bool useGravity,
            bool isSolid,
            Material baseUrpMaterial)
        {
            string key = string.IsNullOrWhiteSpace(shapeName) ? "sphere" : shapeName.Trim().ToLowerInvariant();
            GameObject go;

            switch (key)
            {
                case "cube":
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    break;
                case "cylinder":
                    go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    break;
                case "capsule":
                    go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    break;
                case "cone":
                    go = CreateCustomMeshObject("LuaCone", GetOrBuildConeMesh());
                    go.AddComponent<SphereCollider>();
                    break;
                case "ring":
                    go = CreateCustomMeshObject("LuaRing", GetOrBuildRingMesh());
                    go.AddComponent<SphereCollider>();
                    break;
                default:
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    break;
            }

            go.transform.position = position;
            go.transform.localScale = scale;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (baseUrpMaterial != null)
                {
                    mr.sharedMaterial = baseUrpMaterial;
                }
                else
                {
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    Material fallbackMat = new Material(lit);
                    fallbackMat.EnableKeyword("_EMISSION");
                    mr.sharedMaterial = fallbackMat;
                }

                MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                mpb.SetColor(BaseColorId, color);
                mpb.SetColor(EmissionColorId, color * 2.0f);
                mr.SetPropertyBlock(mpb);
            }

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = !isSolid;
            }

            Rigidbody rb = go.AddComponent<Rigidbody>();
            rb.useGravity = useGravity;
            rb.isKinematic = isSolid && !useGravity;
            rb.collisionDetectionMode = rb.isKinematic
                ? CollisionDetectionMode.Discrete
                : CollisionDetectionMode.ContinuousDynamic;

            return go;
        }

        public static void AttachProceduralVfx(GameObject target, string vfxType, Color color)
        {
            if (target == null) return;
            string type = string.IsNullOrWhiteSpace(vfxType) ? "sparks" : vfxType.Trim().ToLowerInvariant();

            GameObject vfxGo = new GameObject($"VFX_{type}");
            vfxGo.transform.SetParent(target.transform, false);
            vfxGo.transform.localPosition = Vector3.zero;

            ParticleSystem ps = vfxGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            ParticleSystem.EmissionModule emission = ps.emission;
            ParticleSystem.ShapeModule shape = ps.shape;

            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.35f));

            switch (type)
            {
                case "fire":
                    main.startLifetime = 0.55f;
                    main.startSpeed = 2.4f;
                    main.startSize = 0.35f;
                    main.gravityModifier = -0.35f;
                    emission.rateOverTime = 35f;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.35f;
                    break;

                case "vortex":
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.startLifetime = 1.1f;
                    main.startSpeed = -1.8f;
                    main.startSize = 0.25f;
                    emission.rateOverTime = 55f;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 2.2f;
                    ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
                    vel.enabled = true;
                    vel.orbitalY = 4.5f;
                    break;

                case "smoke":
                    main.startLifetime = 1.2f;
                    main.startSpeed = 1.1f;
                    main.startSize = 0.6f;
                    main.gravityModifier = -0.15f;
                    emission.rateOverTime = 22f;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.45f;
                    break;

                case "trail":
                    main.startLifetime = 0.4f;
                    main.startSpeed = 0.2f;
                    main.startSize = 0.28f;
                    emission.rateOverTime = 45f;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.15f;
                    break;

                default: // "sparks"
                    main.startLifetime = 0.45f;
                    main.startSpeed = 4.5f;
                    main.startSize = 0.14f;
                    main.gravityModifier = 0.4f;
                    emission.rateOverTime = 40f;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.25f;
                    break;
            }

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ParticleSystemRenderer psr = vfxGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = GetOrBuildParticleMaterial();
            ps.Play();
        }

        private static GameObject CreateCustomMeshObject(string name, Mesh mesh)
        {
            GameObject go = new GameObject(name);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        private static Material GetOrBuildParticleMaterial()
        {
            if (_cachedParticleMaterial != null) return _cachedParticleMaterial;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Sprites/Default");
            _cachedParticleMaterial = new Material(shader);
            _cachedParticleMaterial.color = Color.white;
            return _cachedParticleMaterial;
        }

        private static Mesh GetOrBuildConeMesh()
        {
            if (_cachedConeMesh != null) return _cachedConeMesh;

            const int segments = 16;
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            verts.Add(new Vector3(0f, 0.5f, 0f)); // tip (0)
            verts.Add(new Vector3(0f, -0.5f, 0f)); // base center (1)

            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(angle) * 0.5f, -0.5f, Mathf.Sin(angle) * 0.5f));
            }

            for (int i = 0; i < segments; i++)
            {
                int current = 2 + i;
                int next = 2 + ((i + 1) % segments);
                // Side face
                tris.Add(0);
                tris.Add(next);
                tris.Add(current);
                // Base cap
                tris.Add(1);
                tris.Add(current);
                tris.Add(next);
            }

            Mesh mesh = new Mesh { name = "ProceduralCone" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _cachedConeMesh = mesh;
            return _cachedConeMesh;
        }

        private static Mesh GetOrBuildRingMesh()
        {
            if (_cachedRingMesh != null) return _cachedRingMesh;

            const int majorSegs = 24;
            const int minorSegs = 10;
            const float majorRadius = 0.5f;
            const float minorRadius = 0.08f;

            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int i = 0; i < majorSegs; i++)
            {
                float theta = (i / (float)majorSegs) * Mathf.PI * 2f;
                Vector3 center = new Vector3(Mathf.Cos(theta) * majorRadius, 0f, Mathf.Sin(theta) * majorRadius);
                Vector3 radial = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));

                for (int j = 0; j < minorSegs; j++)
                {
                    float phi = (j / (float)minorSegs) * Mathf.PI * 2f;
                    Vector3 offset = radial * (Mathf.Cos(phi) * minorRadius) + Vector3.up * (Mathf.Sin(phi) * minorRadius);
                    verts.Add(center + offset);
                }
            }

            for (int i = 0; i < majorSegs; i++)
            {
                int nextI = (i + 1) % majorSegs;
                for (int j = 0; j < minorSegs; j++)
                {
                    int nextJ = (j + 1) % minorSegs;
                    int a = i * minorSegs + j;
                    int b = nextI * minorSegs + j;
                    int c = nextI * minorSegs + nextJ;
                    int d = i * minorSegs + nextJ;

                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            }

            Mesh mesh = new Mesh { name = "ProceduralRing" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _cachedRingMesh = mesh;
            return _cachedRingMesh;
        }
    }
}
