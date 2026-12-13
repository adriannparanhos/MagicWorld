using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    public enum BlockType : byte
    {
        Air = 0,
        Grass = 1,
        Dirt = 2,
        Stone = 3,
        DarkStone = 4,
        Wood = 5,
        Leaves = 6,
        Sand = 7,
        Bedrock = 8,
        ManaCrystal = 9,
        MagmaVolatile = 10,
        Ice = 11,
        Mud = 12,
        Water = 13
    }

    public static class VoxelBlockColors
    {
        // Paleta Anime vibrante + micro-variação determinística (±4% por coordenada)
        // faceDir: 0=+Y (Top), 1=-Y (Bottom), 2=+X, 3=-X, 4=+Z, 5=-Z
        public static Color GetFaceColor(BlockType type, int faceDir, int wx, int wy, int wz)
        {
            float hash = Mathf.Abs(Mathf.Sin(wx * 12.9898f + wy * 78.233f + wz * 37.719f) * 43758.5453f);
            float tint = 0.96f + (hash - Mathf.Floor(hash)) * 0.08f; // ±4%

            Color c;
            switch (type)
            {
                case BlockType.Grass:
                    if (faceDir == 0) c = new Color(0.24f, 0.80f, 0.36f);      // Verde-esmeralda anime vibrante
                    else if (faceDir == 1) c = new Color(0.48f, 0.31f, 0.20f); // Base terra
                    else c = new Color(0.56f, 0.38f, 0.24f);                   // Laterais terra quente
                    break;
                case BlockType.Dirt:
                    c = new Color(0.54f, 0.36f, 0.22f);
                    break;
                case BlockType.Stone:
                    c = new Color(0.56f, 0.62f, 0.72f);                        // Pedra cinza-azulada estilizada
                    break;
                case BlockType.DarkStone:
                    c = new Color(0.30f, 0.34f, 0.46f);
                    break;
                case BlockType.Wood:
                    c = faceDir <= 1 ? new Color(0.66f, 0.48f, 0.28f) : new Color(0.46f, 0.29f, 0.16f);
                    break;
                case BlockType.Leaves:
                    c = new Color(0.16f, 0.68f, 0.32f);
                    break;
                case BlockType.Sand:
                    c = new Color(0.95f, 0.84f, 0.52f);                        // Areia dourada
                    break;
                case BlockType.Bedrock:
                    c = new Color(0.16f, 0.17f, 0.24f);
                    break;
                case BlockType.ManaCrystal:
                    // Ciano/Azul arcano estilizado (#22E5FF no topo, azul arcano nas laterais)
                    c = faceDir == 0 ? new Color(0.133f, 0.898f, 1.0f) : new Color(0.08f, 0.72f, 0.94f);
                    break;
                case BlockType.MagmaVolatile:
                    c = faceDir == 0 ? new Color(1.0f, 0.42f, 0.10f) : new Color(0.88f, 0.18f, 0.08f);
                    break;
                case BlockType.Ice:
                    c = new Color(0.58f, 0.90f, 1.0f);                         // Gelo ciano claro
                    break;
                case BlockType.Mud:
                    c = new Color(0.28f, 0.19f, 0.13f);
                    break;
                case BlockType.Water:
                    c = new Color(0.18f, 0.80f, 0.88f);
                    break;
                default:
                    c = Color.magenta;
                    break;
            }

            return new Color(
                Mathf.Clamp01(c.r * tint),
                Mathf.Clamp01(c.g * tint),
                Mathf.Clamp01(c.b * tint),
                1f);
        }

        public static bool IsEmissive(BlockType type)
        {
            return type == BlockType.ManaCrystal || type == BlockType.MagmaVolatile;
        }

        public static bool IsSolid(BlockType type)
        {
            return type != BlockType.Air && type != BlockType.Water;
        }

        public static Color GetDebrisColor(BlockType type)
        {
            return GetFaceColor(type, 0, 0, 0, 0);
        }
    }
}
