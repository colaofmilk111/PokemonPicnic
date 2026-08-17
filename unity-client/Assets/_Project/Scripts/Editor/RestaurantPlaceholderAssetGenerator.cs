using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PokemonPicnic.Editor
{
    /// <summary>Generates a small, deterministic placeholder art kit for the P6 restaurant world.</summary>
    public static class RestaurantPlaceholderAssetGenerator
    {
        public const string AssetRoot = "Assets/_Project/Art/Environment/P6Placeholder";

        public const string FloorPath = AssetRoot + "/tile_floor.png";
        public const string CounterPath = AssetRoot + "/bar_counter.png";
        public const string StoolPath = AssetRoot + "/bar_stool.png";
        public const string CushionPath = AssetRoot + "/seat_cushion.png";
        public const string ExpansionAPath = AssetRoot + "/expansion_a.png";
        public const string ExpansionBPath = AssetRoot + "/expansion_b.png";
        public const string EntrancePath = AssetRoot + "/entrance.png";
        public const string CustomerPath = AssetRoot + "/customer_placeholder.png";
        public const string BerryPilePath = AssetRoot + "/berry_pile.png";
        public const string ShinyPath = AssetRoot + "/shiny_marker.png";
        public const string WaitingPath = AssetRoot + "/status_waiting.png";
        public const string CookingPath = AssetRoot + "/status_cooking.png";
        public const string ServingPath = AssetRoot + "/status_serving.png";
        public const string EatingPath = AssetRoot + "/status_eating.png";
        public const string PaidPath = AssetRoot + "/status_paid.png";
        public const string ClearingPath = AssetRoot + "/status_clearing.png";

        private static readonly Color32 Transparent = new(0, 0, 0, 0);
        private static readonly Color32 Ink = new(48, 50, 54, 255);
        private static readonly Color32 GrassDark = new(54, 112, 83, 255);
        private static readonly Color32 Grass = new(93, 158, 101, 255);
        private static readonly Color32 GrassLight = new(142, 193, 116, 255);
        private static readonly Color32 WoodDark = new(92, 57, 42, 255);
        private static readonly Color32 Wood = new(153, 94, 55, 255);
        private static readonly Color32 WoodLight = new(211, 150, 76, 255);
        private static readonly Color32 TealDark = new(37, 105, 105, 255);
        private static readonly Color32 Teal = new(65, 153, 143, 255);
        private static readonly Color32 TealLight = new(139, 205, 173, 255);
        private static readonly Color32 CoralDark = new(155, 72, 76, 255);
        private static readonly Color32 Coral = new(220, 112, 91, 255);
        private static readonly Color32 CoralLight = new(248, 179, 117, 255);
        private static readonly Color32 Cream = new(246, 229, 174, 255);
        private static readonly Color32 Berry = new(187, 58, 91, 255);
        private static readonly Color32 Gold = new(239, 190, 73, 255);
        private static readonly Color32 Sky = new(153, 211, 218, 255);

        [MenuItem("PokemonPicnic/P6/Generate Placeholder Art")]
        public static void GenerateMenu()
        {
            Generate(overwrite: true);
            Debug.Log($"[P6 Art] Generated placeholder sprites in {AssetRoot}");
        }

        public static void EnsureAssets()
        {
            foreach (string path in AllPaths())
            {
                if (!File.Exists(ToAbsolutePath(path)))
                {
                    Generate(overwrite: false);
                    return;
                }
            }
        }

        public static Sprite LoadSprite(string path)
        {
            EnsureAssets();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void Generate(bool overwrite)
        {
            Directory.CreateDirectory(ToAbsolutePath(AssetRoot));

            Write(FloorPath, 64, 32, DrawFloor, overwrite);
            Write(CounterPath, 64, 64, DrawCounter, overwrite);
            Write(StoolPath, 32, 48, DrawStool, overwrite);
            Write(CushionPath, 32, 24, DrawCushion, overwrite);
            Write(ExpansionAPath, 192, 96, pixels => DrawCloth(pixels, 192, 96, TealDark, Teal, TealLight), overwrite);
            Write(ExpansionBPath, 192, 96, pixels => DrawCloth(pixels, 192, 96, CoralDark, Coral, CoralLight), overwrite);
            Write(EntrancePath, 64, 64, DrawEntrance, overwrite);
            Write(CustomerPath, 48, 48, DrawCustomer, overwrite);
            Write(BerryPilePath, 32, 24, DrawBerryPile, overwrite);
            Write(ShinyPath, 16, 16, DrawShiny, overwrite);
            Write(WaitingPath, 16, 16, DrawWaiting, overwrite);
            Write(CookingPath, 16, 16, DrawCooking, overwrite);
            Write(ServingPath, 16, 16, DrawServing, overwrite);
            Write(EatingPath, 16, 16, DrawEating, overwrite);
            Write(PaidPath, 16, 16, DrawPaid, overwrite);
            Write(ClearingPath, 16, 16, DrawClearing, overwrite);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string path in AllPaths()) ConfigureImporter(path);
            AssetDatabase.SaveAssets();
        }

        private static IEnumerable<string> AllPaths()
        {
            yield return FloorPath;
            yield return CounterPath;
            yield return StoolPath;
            yield return CushionPath;
            yield return ExpansionAPath;
            yield return ExpansionBPath;
            yield return EntrancePath;
            yield return CustomerPath;
            yield return BerryPilePath;
            yield return ShinyPath;
            yield return WaitingPath;
            yield return CookingPath;
            yield return ServingPath;
            yield return EatingPath;
            yield return PaidPath;
            yield return ClearingPath;
        }

        private static void Write(string assetPath, int width, int height, Action<Color32[]> draw, bool overwrite)
        {
            string absolutePath = ToAbsolutePath(assetPath);
            if (!overwrite && File.Exists(absolutePath)) return;

            var pixels = new Color32[width * height];
            Array.Fill(pixels, Transparent);
            draw(pixels);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            File.WriteAllBytes(absolutePath, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
        }

        private static void ConfigureImporter(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 32f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static string ToAbsolutePath(string assetPath)
        {
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? string.Empty;
            return Path.Combine(projectRoot, assetPath);
        }

        private static void DrawFloor(Color32[] pixels)
        {
            FillDiamond(pixels, 64, 32, 32, 15, 31, 15, GrassDark);
            FillDiamond(pixels, 64, 32, 32, 15, 28, 13, Grass);
            for (int y = 6; y < 26; y += 6)
                for (int x = (y % 12 == 0 ? 12 : 20); x < 56; x += 16)
                    SetPixel(pixels, 64, 32, x, y, GrassLight);
        }

        private static void DrawCounter(Color32[] pixels)
        {
            FillRect(pixels, 64, 64, 8, 13, 56, 31, WoodDark);
            FillDiamond(pixels, 64, 64, 32, 38, 29, 14, WoodDark);
            FillDiamond(pixels, 64, 64, 32, 40, 27, 12, Wood);
            FillDiamond(pixels, 64, 64, 32, 43, 23, 9, WoodLight);
            FillRect(pixels, 64, 64, 12, 16, 52, 29, Wood);
            FillRect(pixels, 64, 64, 18, 18, 22, 27, WoodLight);
            FillRect(pixels, 64, 64, 42, 18, 46, 27, WoodLight);
        }

        private static void DrawStool(Color32[] pixels)
        {
            FillRect(pixels, 32, 48, 9, 7, 12, 29, WoodDark);
            FillRect(pixels, 32, 48, 20, 7, 23, 29, WoodDark);
            FillDiamond(pixels, 32, 48, 16, 31, 13, 7, WoodDark);
            FillDiamond(pixels, 32, 48, 16, 33, 11, 5, WoodLight);
            FillRect(pixels, 32, 48, 9, 13, 23, 16, Wood);
        }

        private static void DrawCushion(Color32[] pixels)
        {
            FillDiamond(pixels, 32, 24, 16, 11, 13, 8, Ink);
            FillDiamond(pixels, 32, 24, 16, 13, 11, 6, Cream);
            FillDiamond(pixels, 32, 24, 16, 13, 3, 2, Coral);
        }

        private static void DrawCloth(Color32[] pixels, int width, int height, Color32 dark, Color32 mid, Color32 light)
        {
            FillDiamond(pixels, width, height, width / 2, height / 2 - 1, width / 2 - 2, height / 2 - 3, dark);
            FillDiamond(pixels, width, height, width / 2, height / 2 + 1, width / 2 - 8, height / 2 - 7, mid);
            for (int y = 12; y < height - 12; y += 12)
            {
                for (int x = 18; x < width - 18; x += 24)
                {
                    if (InsideDiamond(x, y, width / 2, height / 2 + 1, width / 2 - 10, height / 2 - 9))
                        FillRect(pixels, width, height, x, y, x + 3, y + 3, light);
                }
            }
        }

        private static void DrawEntrance(Color32[] pixels)
        {
            FillRect(pixels, 64, 64, 12, 7, 17, 43, WoodDark);
            FillRect(pixels, 64, 64, 47, 7, 52, 43, WoodDark);
            FillRect(pixels, 64, 64, 12, 38, 52, 47, WoodDark);
            FillRect(pixels, 64, 64, 16, 41, 48, 45, Gold);
            FillDiamond(pixels, 64, 64, 32, 8, 21, 6, GrassDark);
            FillDiamond(pixels, 64, 64, 32, 10, 17, 4, GrassLight);
        }

        private static void DrawCustomer(Color32[] pixels)
        {
            FillEllipse(pixels, 48, 48, 24, 9, 15, 5, new Color32(38, 54, 58, 120));
            FillTriangle(pixels, 48, 48, 10, 31, 17, 43, 21, 29, TealDark);
            FillTriangle(pixels, 48, 48, 38, 31, 31, 43, 27, 29, TealDark);
            FillEllipse(pixels, 48, 48, 24, 25, 15, 17, TealDark);
            FillEllipse(pixels, 48, 48, 24, 27, 12, 14, TealLight);
            FillRect(pixels, 48, 48, 17, 29, 20, 32, Ink);
            FillRect(pixels, 48, 48, 28, 29, 31, 32, Ink);
            SetPixel(pixels, 48, 48, 19, 31, Cream);
            SetPixel(pixels, 48, 48, 30, 31, Cream);
            FillRect(pixels, 48, 48, 22, 20, 26, 22, CoralDark);
        }

        private static void DrawBerryPile(Color32[] pixels)
        {
            FillEllipse(pixels, 32, 24, 10, 9, 6, 6, Berry);
            FillEllipse(pixels, 32, 24, 21, 9, 6, 6, Coral);
            FillEllipse(pixels, 32, 24, 16, 15, 7, 6, Gold);
            FillRect(pixels, 32, 24, 15, 20, 17, 23, GrassDark);
        }

        private static void DrawShiny(Color32[] pixels)
        {
            FillDiamond(pixels, 16, 16, 8, 8, 2, 7, Gold);
            FillDiamond(pixels, 16, 16, 8, 8, 7, 2, Gold);
            FillDiamond(pixels, 16, 16, 8, 8, 2, 2, Cream);
        }

        private static void DrawWaiting(Color32[] pixels)
        {
            FillEllipse(pixels, 16, 16, 7, 9, 6, 5, Cream);
            FillEllipse(pixels, 16, 16, 12, 4, 2, 2, Cream);
            SetPixel(pixels, 16, 16, 5, 9, Ink);
            SetPixel(pixels, 16, 16, 8, 9, Ink);
            SetPixel(pixels, 16, 16, 11, 9, Ink);
        }

        private static void DrawCooking(Color32[] pixels)
        {
            FillRect(pixels, 16, 16, 2, 4, 12, 8, WoodDark);
            FillRect(pixels, 16, 16, 4, 6, 14, 11, Coral);
            FillRect(pixels, 16, 16, 4, 3, 12, 5, Ink);
            SetPixel(pixels, 16, 16, 5, 14, Cream);
            SetPixel(pixels, 16, 16, 8, 12, Cream);
            SetPixel(pixels, 16, 16, 11, 14, Cream);
        }

        private static void DrawServing(Color32[] pixels)
        {
            FillEllipse(pixels, 16, 16, 8, 6, 7, 3, Ink);
            FillEllipse(pixels, 16, 16, 8, 7, 5, 2, Cream);
            FillRect(pixels, 16, 16, 7, 9, 9, 12, Gold);
            FillRect(pixels, 16, 16, 3, 3, 13, 4, WoodDark);
        }

        private static void DrawEating(Color32[] pixels)
        {
            FillEllipse(pixels, 16, 16, 8, 7, 6, 5, Cream);
            FillEllipse(pixels, 16, 16, 8, 8, 3, 2, Coral);
            FillRect(pixels, 16, 16, 2, 2, 13, 3, Ink);
            SetPixel(pixels, 16, 16, 13, 12, Gold);
        }

        private static void DrawPaid(Color32[] pixels)
        {
            FillEllipse(pixels, 16, 16, 6, 7, 4, 4, Berry);
            FillEllipse(pixels, 16, 16, 11, 7, 4, 4, Coral);
            FillEllipse(pixels, 16, 16, 8, 11, 4, 4, Gold);
            SetPixel(pixels, 16, 16, 8, 15, GrassDark);
        }

        private static void DrawClearing(Color32[] pixels)
        {
            DrawLine(pixels, 16, 16, 3, 14, 12, 3, WoodDark, 2);
            FillTriangle(pixels, 16, 16, 1, 5, 7, 1, 8, 8, Teal);
        }

        private static void FillRect(Color32[] pixels, int width, int height, int xMin, int yMin, int xMax, int yMax, Color32 color)
        {
            for (int y = yMin; y <= yMax; y++)
                for (int x = xMin; x <= xMax; x++)
                    SetPixel(pixels, width, height, x, y, color);
        }

        private static void FillDiamond(Color32[] pixels, int width, int height, int cx, int cy, int rx, int ry, Color32 color)
        {
            if (rx <= 0 || ry <= 0) return;
            for (int y = cy - ry; y <= cy + ry; y++)
                for (int x = cx - rx; x <= cx + rx; x++)
                    if (InsideDiamond(x, y, cx, cy, rx, ry)) SetPixel(pixels, width, height, x, y, color);
        }

        private static bool InsideDiamond(int x, int y, int cx, int cy, int rx, int ry)
        {
            return Math.Abs(x - cx) * ry + Math.Abs(y - cy) * rx <= rx * ry;
        }

        private static void FillEllipse(Color32[] pixels, int width, int height, int cx, int cy, int rx, int ry, Color32 color)
        {
            for (int y = cy - ry; y <= cy + ry; y++)
                for (int x = cx - rx; x <= cx + rx; x++)
                    if ((x - cx) * (x - cx) * ry * ry + (y - cy) * (y - cy) * rx * rx <= rx * rx * ry * ry)
                        SetPixel(pixels, width, height, x, y, color);
        }

        private static void FillTriangle(Color32[] pixels, int width, int height, int x1, int y1, int x2, int y2, int x3, int y3, Color32 color)
        {
            int minX = Math.Min(x1, Math.Min(x2, x3));
            int maxX = Math.Max(x1, Math.Max(x2, x3));
            int minY = Math.Min(y1, Math.Min(y2, y3));
            int maxY = Math.Max(y1, Math.Max(y2, y3));
            int area = Edge(x1, y1, x2, y2, x3, y3);
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int w1 = Edge(x2, y2, x3, y3, x, y);
                    int w2 = Edge(x3, y3, x1, y1, x, y);
                    int w3 = Edge(x1, y1, x2, y2, x, y);
                    if (area >= 0 ? w1 >= 0 && w2 >= 0 && w3 >= 0 : w1 <= 0 && w2 <= 0 && w3 <= 0)
                        SetPixel(pixels, width, height, x, y, color);
                }
            }
        }

        private static int Edge(int ax, int ay, int bx, int by, int px, int py)
        {
            return (px - ax) * (by - ay) - (py - ay) * (bx - ax);
        }

        private static void DrawLine(Color32[] pixels, int width, int height, int x0, int y0, int x1, int y1, Color32 color, int thickness)
        {
            int dx = Math.Abs(x1 - x0);
            int sx = x0 < x1 ? 1 : -1;
            int dy = -Math.Abs(y1 - y0);
            int sy = y0 < y1 ? 1 : -1;
            int error = dx + dy;
            while (true)
            {
                FillRect(pixels, width, height, x0, y0, x0 + thickness - 1, y0 + thickness - 1, color);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * error;
                if (e2 >= dy) { error += dy; x0 += sx; }
                if (e2 <= dx) { error += dx; y0 += sy; }
            }
        }

        private static void SetPixel(Color32[] pixels, int width, int height, int x, int y, Color32 color)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            pixels[y * width + x] = color;
        }
    }
}
