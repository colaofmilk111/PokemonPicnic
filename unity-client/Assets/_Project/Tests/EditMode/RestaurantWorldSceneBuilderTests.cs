using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PokemonPicnic.Editor;
using PokemonPicnic.World;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace PokemonPicnic.Tests.EditMode
{
    public sealed class RestaurantWorldSceneBuilderTests
    {
        [TestCase("0001", "0001")]
        [TestCase("poke_0001", "0001")]
        [TestCase("POKE_0025", "0025")]
        public void TryGetSpeciesId_AcceptsNumericRuntimeIds(string fileName, string expected)
        {
            Assert.That(RestaurantWorldSceneBuilder.TryGetSpeciesId(fileName, out string speciesId), Is.True);
            Assert.That(speciesId, Is.EqualTo(expected));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("poke_")]
        [TestCase("25")]
        [TestCase("pikachu")]
        [TestCase("poke_0001_walk_sheet")]
        public void TryGetSpeciesId_RejectsUnmappedOrSheetNames(string fileName)
        {
            Assert.That(RestaurantWorldSceneBuilder.TryGetSpeciesId(fileName, out _), Is.False);
        }

        [TestCase("001_0", "0001", false)]
        [TestCase("025_0", "0025", false)]
        [TestCase("001s_0", "0001", true)]
        [TestCase("151S_0", "0151", true)]
        [TestCase(" 151s_0 ", "0151", true)]
        public void TryGetMovementSheetInfo_MapsNormalAndShinySheets(
            string fileName,
            string expectedSpeciesId,
            bool expectedShiny)
        {
            bool parsed = RestaurantWorldSceneBuilder.TryGetMovementSheetInfo(
                fileName,
                out string speciesId,
                out bool isShiny);

            Assert.That(parsed, Is.True);
            Assert.That(speciesId, Is.EqualTo(expectedSpeciesId));
            Assert.That(isShiny, Is.EqualTo(expectedShiny));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("000_0")]
        [TestCase("152_0")]
        [TestCase("001_1")]
        [TestCase("001s_1")]
        [TestCase("01_0")]
        [TestCase("0001_0")]
        [TestCase("001ss_0")]
        [TestCase("Civilian001_0")]
        public void TryGetMovementSheetInfo_RejectsVariantsAndInvalidSpecies(string fileName)
        {
            Assert.That(
                RestaurantWorldSceneBuilder.TryGetMovementSheetInfo(fileName, out _, out _),
                Is.False);
        }

        [TestCase(false, "normal")]
        [TestCase(true, "shiny")]
        public void BuildMovementSpriteRects_UsesDirectionMajorFourByFourLayout(
            bool isShiny,
            string variantName)
        {
            SpriteRect[] rects = RestaurantWorldSceneBuilder.BuildMovementSpriteRects(
                "0001",
                isShiny,
                null);
            string[] directions = { "down", "left", "right", "up" };

            Assert.That(rects, Has.Length.EqualTo(SpeciesWorldSprite.TotalWalkFrames));
            for (int direction = 0; direction < SpeciesWorldSprite.DirectionCount; direction++)
            {
                for (int frame = 0; frame < SpeciesWorldSprite.FramesPerDirection; frame++)
                {
                    int index = direction * SpeciesWorldSprite.FramesPerDirection + frame;
                    SpriteRect rect = rects[index];

                    Assert.That(rect.name, Is.EqualTo($"0001_{variantName}_{directions[direction]}_{frame}"));
                    Assert.That(rect.rect, Is.EqualTo(new Rect(frame * 64f, 192f - direction * 64f, 64f, 64f)));
                    Assert.That(rect.alignment, Is.EqualTo(SpriteAlignment.Center));
                    Assert.That(rect.pivot, Is.EqualTo(new Vector2(0.5f, 0.5f)));
                    Assert.That(rect.border, Is.EqualTo(Vector4.zero));
                }
            }

            Assert.That(rects.Select(rect => rect.spriteID.ToString()).Distinct().Count(), Is.EqualTo(16));
        }

        [Test]
        public void BuildMovementSpriteRects_ReusesSpriteIdsByFrameName()
        {
            SpriteRect[] first = RestaurantWorldSceneBuilder.BuildMovementSpriteRects(
                "0025",
                false,
                null);
            SpriteRect[] rebuilt = RestaurantWorldSceneBuilder.BuildMovementSpriteRects(
                "0025",
                false,
                first.Reverse().ToArray());
            var firstIds = first.ToDictionary(rect => rect.name, rect => rect.spriteID.ToString());

            Assert.That(rebuilt, Has.Length.EqualTo(first.Length));
            foreach (SpriteRect rect in rebuilt)
                Assert.That(rect.spriteID.ToString(), Is.EqualTo(firstIds[rect.name]), rect.name);
        }

        [Test]
        public void SpeciesWorldSprite_ResolvesNormalAndShinyDirectionalFrames()
        {
            var texture = new Texture2D(4, 4);
            Sprite fallback = CreateSprite(texture, "fallback");
            Sprite[] normalFrames = CreateFrames(texture, "normal");
            Sprite[] shinyFrames = CreateFrames(texture, "shiny");
            try
            {
                var visual = new SpeciesWorldSprite("0001", fallback, normalFrames, shinyFrames);

                Assert.That(visual.HasDirectionalAnimation(false), Is.True);
                Assert.That(visual.HasDirectionalAnimation(true), Is.True);
                Assert.That(visual.ResolveIdleSprite(false), Is.SameAs(normalFrames[0]));
                Assert.That(visual.ResolveIdleSprite(true), Is.SameAs(shinyFrames[0]));
                Assert.That(
                    visual.ResolveWalkFrame(false, PokemonWalkDirection.Left, 2),
                    Is.SameAs(normalFrames[6]));
                Assert.That(
                    visual.ResolveWalkFrame(true, PokemonWalkDirection.Up, 3),
                    Is.SameAs(shinyFrames[15]));
                Assert.That(
                    visual.ResolveWalkFrame(false, PokemonWalkDirection.Down, -1),
                    Is.SameAs(normalFrames[3]));
            }
            finally
            {
                DestroySprites(normalFrames);
                DestroySprites(shinyFrames);
                UnityEngine.Object.DestroyImmediate(fallback);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void SpeciesWorldSprite_ShinyFallsBackToNormalAndStaticSpriteRemainsCompatible()
        {
            var texture = new Texture2D(4, 4);
            Sprite staticSprite = CreateSprite(texture, "static");
            Sprite[] normalFrames = CreateFrames(texture, "normal");
            try
            {
                var animated = new SpeciesWorldSprite(
                    "0004",
                    null,
                    normalFrames,
                    Array.Empty<Sprite>());
                var staticOnly = new SpeciesWorldSprite("0025", staticSprite);

                Assert.That(animated.HasDirectionalAnimation(true), Is.True);
                Assert.That(
                    animated.ResolveWalkFrame(true, PokemonWalkDirection.Right, 1),
                    Is.SameAs(normalFrames[9]));
                Assert.That(animated.ResolveIdleSprite(true), Is.SameAs(normalFrames[0]));
                Assert.That(animated.Sprite, Is.SameAs(normalFrames[0]));

                Assert.That(staticOnly.HasDirectionalAnimation(false), Is.False);
                Assert.That(staticOnly.HasDirectionalAnimation(true), Is.False);
                Assert.That(
                    staticOnly.ResolveWalkFrame(false, PokemonWalkDirection.Up, 3),
                    Is.SameAs(staticSprite));
                Assert.That(staticOnly.ResolveIdleSprite(true), Is.SameAs(staticSprite));
                Assert.That(staticOnly.Sprite, Is.SameAs(staticSprite));
                Assert.That(staticOnly.HasVisual, Is.True);
            }
            finally
            {
                DestroySprites(normalFrames);
                UnityEngine.Object.DestroyImmediate(staticSprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [TestCase(2f, 1f, PokemonWalkDirection.Right)]
        [TestCase(-2f, 1f, PokemonWalkDirection.Left)]
        [TestCase(1f, 2f, PokemonWalkDirection.Up)]
        [TestCase(1f, -2f, PokemonWalkDirection.Down)]
        [TestCase(1f, -1f, PokemonWalkDirection.Down)]
        public void ResolveWalkDirection_UsesDominantWorldAxis(
            float deltaX,
            float deltaY,
            PokemonWalkDirection expected)
        {
            Assert.That(
                CustomerActorView.ResolveWalkDirection(new Vector3(deltaX, deltaY, 0f)),
                Is.EqualTo(expected));
        }

        private static Sprite[] CreateFrames(Texture2D texture, string prefix)
        {
            var frames = new Sprite[SpeciesWorldSprite.TotalWalkFrames];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = CreateSprite(texture, $"{prefix}_{i}");
            return frames;
        }

        private static Sprite CreateSprite(Texture2D texture, string spriteName)
        {
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            sprite.name = spriteName;
            return sprite;
        }

        private static void DestroySprites(IEnumerable<Sprite> sprites)
        {
            foreach (Sprite sprite in sprites)
                UnityEngine.Object.DestroyImmediate(sprite);
        }
    }
}
