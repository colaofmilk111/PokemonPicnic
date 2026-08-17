using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PokemonPicnic.Core;
using PokemonPicnic.Gameplay;
using PokemonPicnic.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PokemonPicnic.Editor
{
    /// <summary>Idempotently adds or refreshes the P6 restaurant world in an existing scene.</summary>
    public static class RestaurantWorldSceneBuilder
    {
        private const string MenuPath = "PokemonPicnic/P6/Build or Update Restaurant World";
        private const string TestScenePath = "Assets/test2.unity";
        private const string LayoutAssetPath = "Assets/_Project/Config/DefaultRestaurantLayout.asset";
        private const string PokemonArtRoot = "Assets/_Project/Art/Pokemon";
        private const int MovementSheetSize = 256;
        private const int MovementGridSize = 4;
        private static readonly string[] DirectionNames = { "down", "left", "right", "up" };

        private sealed class SpeciesArtPaths
        {
            public string StaticPath;
            public string NormalSheetPath;
            public string ShinySheetPath;
        }

        [MenuItem(MenuPath)]
        public static void BuildCurrentScene()
        {
            BuildOrUpdate();
            Scene scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[P6 World] Updated scene {scene.path}");
        }

        /// <summary>Batchmode entry point used by build and CI verification.</summary>
        public static void BuildTestScene()
        {
            Scene scene = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Single);
            BuildOrUpdate();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException($"Could not save {TestScenePath}");
            AssetDatabase.SaveAssets();
            Debug.Log($"[P6 World] Updated and saved {TestScenePath}");
        }

        public static GameObject BuildOrUpdate(
            GameObject gameUiRoot = null,
            GameFlow flow = null,
            CustomerManager customerManager = null,
            DayCycle dayCycle = null)
        {
            RestaurantPlaceholderAssetGenerator.EnsureAssets();
            RestaurantLayout layout = EnsureLayoutAsset();

            flow ??= UnityEngine.Object.FindObjectOfType<GameFlow>(true);
            customerManager ??= UnityEngine.Object.FindObjectOfType<CustomerManager>(true);
            dayCycle ??= UnityEngine.Object.FindObjectOfType<DayCycle>(true);
            gameUiRoot ??= FindGameUiRoot(flow);

            GameObject worldRoot = FindSceneRoot("RestaurantWorldRoot");
            if (worldRoot == null) worldRoot = new GameObject("RestaurantWorldRoot");
            worldRoot.transform.SetParent(null, false);
            worldRoot.transform.position = Vector3.zero;

            var presenter = worldRoot.GetComponent<RestaurantWorldPresenter>() ??
                            worldRoot.AddComponent<RestaurantWorldPresenter>();
            Camera camera = ConfigureCamera(layout);
            List<SpeciesWorldSprite> speciesSprites = CollectSpeciesSprites();
            presenter.ClearActorsImmediate();
            presenter.Configure(
                customerManager,
                dayCycle,
                layout,
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.FloorPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.CounterPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.StoolPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.CushionPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.ExpansionAPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.ExpansionBPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.EntrancePath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.CustomerPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.BerryPilePath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.ShinyPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.WaitingPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.CookingPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.ServingPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.EatingPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.PaidPath),
                RestaurantPlaceholderAssetGenerator.LoadSprite(RestaurantPlaceholderAssetGenerator.ClearingPath),
                speciesSprites);

            if (flow != null) SetObjectReference(flow, "gameWorldRoot", worldRoot);

            if (!Application.isPlaying) presenter.RemoveGeneratedObjectsForSceneSave();
            bool shouldShowWorld = Application.isPlaying && flow != null && flow.Current == GameFlow.Phase.InGame;
            worldRoot.SetActive(shouldShowWorld);
            if (gameUiRoot != null && !Application.isPlaying) gameUiRoot.SetActive(false);

            EditorUtility.SetDirty(presenter);
            if (flow != null) EditorUtility.SetDirty(flow);
            EditorUtility.SetDirty(camera);
            return worldRoot;
        }

        private static RestaurantLayout EnsureLayoutAsset()
        {
            RestaurantLayout layout = AssetDatabase.LoadAssetAtPath<RestaurantLayout>(LayoutAssetPath);
            if (layout != null)
            {
                layout.ValidateOrThrow();
                return layout;
            }

            string directory = Path.GetDirectoryName(LayoutAssetPath);
            if (!string.IsNullOrEmpty(directory) && !AssetDatabase.IsValidFolder(directory))
            {
                Directory.CreateDirectory(Path.Combine(Directory.GetParent(Application.dataPath)?.FullName ?? string.Empty, directory));
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            layout = RestaurantLayout.CreateDefault();
            layout.ValidateOrThrow();
            AssetDatabase.CreateAsset(layout, LayoutAssetPath);
            AssetDatabase.SaveAssets();
            return layout;
        }

        private static Camera ConfigureCamera(RestaurantLayout layout)
        {
            Camera camera = Camera.main ?? UnityEngine.Object.FindObjectOfType<Camera>(true);
            if (camera == null)
            {
                var cameraObject = new GameObject("Main Camera");
                camera = cameraObject.AddComponent<Camera>();
                cameraObject.tag = "MainCamera";
            }

            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.09f, 0.13f, 0.15f, 1f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            camera.transform.rotation = Quaternion.identity;
            Vector3 cameraPosition = camera.transform.position;
            cameraPosition.z = -10f;
            camera.transform.position = cameraPosition;

            var framing = camera.GetComponent<ResponsiveOrthographicCamera>() ??
                          camera.gameObject.AddComponent<ResponsiveOrthographicCamera>();
            framing.Configure(layout, new Vector2(0.8f, 0.8f), new Vector4(0.12f, 0.05f, 0.18f, 0.15f));
            EditorUtility.SetDirty(framing);
            return camera;
        }

        private static List<SpeciesWorldSprite> CollectSpeciesSprites()
        {
            var result = new List<SpeciesWorldSprite>();
            if (!AssetDatabase.IsValidFolder(PokemonArtRoot)) return result;

            var selectedPaths = new Dictionary<string, SpeciesArtPaths>(StringComparer.Ordinal);
            string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { PokemonArtRoot });
            foreach (string guid in textureGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileNameWithoutExtension(path);
                if (TryGetMovementSheetInfo(fileName, out string movementSpeciesId, out bool isShiny))
                {
                    SpeciesArtPaths movementPaths = GetOrCreatePaths(selectedPaths, movementSpeciesId);
                    if (isShiny) movementPaths.ShinySheetPath = path;
                    else movementPaths.NormalSheetPath = path;
                    continue;
                }
                if (!TryGetSpeciesId(fileName, out string speciesId)) continue;

                SpeciesArtPaths paths = GetOrCreatePaths(selectedPaths, speciesId);
                if (string.IsNullOrEmpty(paths.StaticPath) || ShouldPreferSpeciesPath(path, paths.StaticPath))
                    paths.StaticPath = path;
            }

            var speciesIds = new List<string>(selectedPaths.Keys);
            speciesIds.Sort(StringComparer.Ordinal);
            foreach (string speciesId in speciesIds)
            {
                SpeciesArtPaths paths = selectedPaths[speciesId];
                Sprite fallback = LoadStaticSpeciesSprite(paths.StaticPath);
                Sprite[] normalFrames = LoadMovementFrames(paths.NormalSheetPath, speciesId, isShiny: false);
                Sprite[] shinyFrames = LoadMovementFrames(paths.ShinySheetPath, speciesId, isShiny: true);
                if (fallback == null && normalFrames.Length == 0) continue;
                result.Add(new SpeciesWorldSprite(speciesId, fallback, normalFrames, shinyFrames));
            }
            return result;
        }

        private static SpeciesArtPaths GetOrCreatePaths(
            Dictionary<string, SpeciesArtPaths> selectedPaths,
            string speciesId)
        {
            if (!selectedPaths.TryGetValue(speciesId, out SpeciesArtPaths paths))
            {
                paths = new SpeciesArtPaths();
                selectedPaths.Add(speciesId, paths);
            }
            return paths;
        }

        private static Sprite LoadStaticSpeciesSprite(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ConfigurePokemonImporter(path);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static Sprite[] LoadMovementFrames(string path, string speciesId, bool isShiny)
        {
            if (string.IsNullOrEmpty(path)) return Array.Empty<Sprite>();
            if (!ConfigureMovementSheetImporter(path, speciesId, isShiny)) return Array.Empty<Sprite>();

            var spritesByName = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            foreach (Sprite sprite in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>())
                spritesByName[sprite.name] = sprite;

            var frames = new Sprite[SpeciesWorldSprite.TotalWalkFrames];
            for (int direction = 0; direction < SpeciesWorldSprite.DirectionCount; direction++)
            {
                for (int frame = 0; frame < SpeciesWorldSprite.FramesPerDirection; frame++)
                {
                    string frameName = MovementFrameName(speciesId, isShiny, direction, frame);
                    if (!spritesByName.TryGetValue(frameName, out Sprite sprite))
                    {
                        Debug.LogWarning($"[P6 World] Missing movement frame {frameName} in {path}");
                        return Array.Empty<Sprite>();
                    }
                    frames[direction * SpeciesWorldSprite.FramesPerDirection + frame] = sprite;
                }
            }
            return frames;
        }

        private static bool ShouldPreferSpeciesPath(string candidatePath, string currentPath)
        {
            bool candidateCanonical = Path.GetFileNameWithoutExtension(candidatePath)
                .StartsWith("poke_", StringComparison.OrdinalIgnoreCase);
            bool currentCanonical = Path.GetFileNameWithoutExtension(currentPath)
                .StartsWith("poke_", StringComparison.OrdinalIgnoreCase);
            if (candidateCanonical != currentCanonical) return candidateCanonical;
            return string.CompareOrdinal(candidatePath, currentPath) < 0;
        }

        public static bool TryGetSpeciesId(string fileName, out string speciesId)
        {
            speciesId = fileName?.Trim();
            if (string.IsNullOrEmpty(speciesId)) return false;
            if (speciesId.StartsWith("poke_", StringComparison.OrdinalIgnoreCase))
                speciesId = speciesId.Substring("poke_".Length).Trim();
            if (speciesId == null || speciesId.Length != 4) return false;

            for (int i = 0; i < speciesId.Length; i++)
                if (!char.IsDigit(speciesId[i])) return false;
            return true;
        }

        public static bool TryGetMovementSheetInfo(string fileName, out string speciesId, out bool isShiny)
        {
            speciesId = null;
            isShiny = false;
            string value = fileName?.Trim();
            if (string.IsNullOrEmpty(value) || !value.EndsWith("_0", StringComparison.OrdinalIgnoreCase))
                return false;

            value = value.Substring(0, value.Length - "_0".Length);
            if (value.EndsWith("s", StringComparison.OrdinalIgnoreCase))
            {
                isShiny = true;
                value = value.Substring(0, value.Length - 1);
            }
            if (value.Length != 3) return false;
            for (int i = 0; i < value.Length; i++)
                if (!char.IsDigit(value[i])) return false;
            if (!int.TryParse(value, out int numericId) || numericId < 1 || numericId > 151) return false;
            speciesId = numericId.ToString("D4");
            return true;
        }

        public static string MovementFrameName(string speciesId, bool isShiny, int direction, int frame)
        {
            if (direction < 0 || direction >= DirectionNames.Length)
                throw new ArgumentOutOfRangeException(nameof(direction));
            if (frame < 0 || frame >= SpeciesWorldSprite.FramesPerDirection)
                throw new ArgumentOutOfRangeException(nameof(frame));
            return $"{speciesId}_{(isShiny ? "shiny" : "normal")}_{DirectionNames[direction]}_{frame}";
        }

        private static bool ConfigureMovementSheetImporter(string path, string speciesId, bool isShiny)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return false;
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null || texture.width != MovementSheetSize || texture.height != MovementSheetSize)
            {
                Debug.LogWarning($"[P6 World] Movement sheet must be 256x256: {path}");
                return false;
            }

            bool importerChanged = ApplyMovementImporterSettings(importer);
            var factory = new SpriteDataProviderFactories();
            factory.Init();
            ISpriteEditorDataProvider dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            if (dataProvider == null)
            {
                Debug.LogWarning($"[P6 World] Could not open sprite data provider: {path}");
                return false;
            }
            dataProvider.InitSpriteEditorDataProvider();

            SpriteRect[] existingRects = dataProvider.GetSpriteRects() ?? Array.Empty<SpriteRect>();
            SpriteRect[] desiredRects = BuildMovementSpriteRects(speciesId, isShiny, existingRects);
            bool rectsChanged = !SpriteRectsMatch(existingRects, desiredRects);
            ISpriteNameFileIdDataProvider nameProvider =
                dataProvider.GetDataProvider<ISpriteNameFileIdDataProvider>();
            if (nameProvider == null)
            {
                Debug.LogWarning($"[P6 World] Sprite name/fileID provider is unavailable: {path}");
                return false;
            }

            SpriteNameFileIdPair[] desiredNamePairs = desiredRects
                .Select(rect => new SpriteNameFileIdPair(rect.name, rect.spriteID))
                .ToArray();
            bool namePairsChanged = !NameFileIdPairsMatch(
                nameProvider.GetNameFileIdPairs(),
                desiredNamePairs);
            if (rectsChanged)
                dataProvider.SetSpriteRects(desiredRects);
            if (namePairsChanged)
                nameProvider.SetNameFileIdPairs(desiredNamePairs);
            if (rectsChanged || namePairsChanged)
                dataProvider.Apply();

            if (importerChanged || rectsChanged || namePairsChanged) importer.SaveAndReimport();
            return true;
        }

        public static SpriteRect[] BuildMovementSpriteRects(
            string speciesId,
            bool isShiny,
            IReadOnlyList<SpriteRect> existingRects)
        {
            var existingIds = new Dictionary<string, GUID>(StringComparer.Ordinal);
            if (existingRects != null)
            {
                foreach (SpriteRect existing in existingRects)
                    if (existing != null && !string.IsNullOrEmpty(existing.name))
                        existingIds[existing.name] = existing.spriteID;
            }

            int frameSize = MovementSheetSize / MovementGridSize;
            var result = new SpriteRect[SpeciesWorldSprite.TotalWalkFrames];
            for (int direction = 0; direction < SpeciesWorldSprite.DirectionCount; direction++)
            {
                for (int frame = 0; frame < SpeciesWorldSprite.FramesPerDirection; frame++)
                {
                    string name = MovementFrameName(speciesId, isShiny, direction, frame);
                    var rect = new SpriteRect
                    {
                        name = name,
                        rect = new Rect(frame * frameSize, MovementSheetSize - (direction + 1) * frameSize, frameSize, frameSize),
                        alignment = SpriteAlignment.Center,
                        pivot = new Vector2(0.5f, 0.5f),
                        border = Vector4.zero,
                        spriteID = existingIds.TryGetValue(name, out GUID existingId) && !existingId.Empty()
                            ? existingId
                            : GUID.Generate(),
                    };
                    result[direction * SpeciesWorldSprite.FramesPerDirection + frame] = rect;
                }
            }
            return result;
        }

        private static bool ApplyMovementImporterSettings(TextureImporter importer)
        {
            bool changed = importer.textureType != TextureImporterType.Sprite ||
                           importer.spriteImportMode != SpriteImportMode.Multiple ||
                           importer.spritePixelsPerUnit != 32f ||
                           importer.filterMode != FilterMode.Point ||
                           importer.wrapMode != TextureWrapMode.Clamp ||
                           importer.textureCompression != TextureImporterCompression.Uncompressed ||
                           importer.mipmapEnabled ||
                           !importer.alphaIsTransparency;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 32f;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (settings.spriteMeshType != SpriteMeshType.FullRect)
            {
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                changed = true;
            }
            return changed;
        }

        private static bool SpriteRectsMatch(IReadOnlyList<SpriteRect> actual, IReadOnlyList<SpriteRect> expected)
        {
            if (actual == null || expected == null || actual.Count != expected.Count) return false;
            var actualByName = new Dictionary<string, SpriteRect>(StringComparer.Ordinal);
            foreach (SpriteRect rect in actual)
                if (rect != null && !string.IsNullOrEmpty(rect.name)) actualByName[rect.name] = rect;
            foreach (SpriteRect expectedRect in expected)
            {
                if (!actualByName.TryGetValue(expectedRect.name, out SpriteRect actualRect)) return false;
                if (actualRect.rect != expectedRect.rect || actualRect.pivot != expectedRect.pivot ||
                    actualRect.alignment != expectedRect.alignment || actualRect.border != expectedRect.border ||
                    actualRect.spriteID.ToString() != expectedRect.spriteID.ToString())
                    return false;
            }
            return true;
        }

        private static bool NameFileIdPairsMatch(
            IEnumerable<SpriteNameFileIdPair> actual,
            IReadOnlyList<SpriteNameFileIdPair> expected)
        {
            if (actual == null || expected == null) return false;
            var actualByName = new Dictionary<string, GUID>(StringComparer.Ordinal);
            foreach (SpriteNameFileIdPair pair in actual)
            {
                if (pair != null && !string.IsNullOrEmpty(pair.name))
                    actualByName[pair.name] = pair.GetFileGUID();
            }
            if (actualByName.Count != expected.Count) return false;
            foreach (SpriteNameFileIdPair expectedPair in expected)
            {
                if (!actualByName.TryGetValue(expectedPair.name, out GUID actualId) ||
                    actualId != expectedPair.GetFileGUID())
                    return false;
            }
            return true;
        }

        private static void ConfigurePokemonImporter(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
            bool changed = importer.textureType != TextureImporterType.Sprite ||
                           importer.spritePixelsPerUnit != 32f ||
                           importer.filterMode != FilterMode.Point ||
                           importer.textureCompression != TextureImporterCompression.Uncompressed ||
                           importer.mipmapEnabled;
            if (!changed) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 32f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }

        private static GameObject FindSceneRoot(string objectName)
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.name == objectName) return root;
            return null;
        }

        private static GameObject FindGameUiRoot(GameFlow flow)
        {
            if (flow != null)
            {
                var serialized = new SerializedObject(flow);
                SerializedProperty property = serialized.FindProperty("gameRoot");
                if (property?.objectReferenceValue is GameObject configured) return configured;
            }

            GameObject candidate = GameObject.Find("GameRoot");
            if (candidate != null) return candidate;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                Transform nested = root.transform.Find("GameRoot");
                if (nested != null) return nested.gameObject;
            }
            return null;
        }

        private static void SetObjectReference(UnityEngine.Object target, string propertyName, UnityEngine.Object value)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null) throw new MissingFieldException(target.GetType().Name, propertyName);
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
