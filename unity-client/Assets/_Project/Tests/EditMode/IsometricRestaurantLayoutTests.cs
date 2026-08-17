using System.Collections.Generic;
using NUnit.Framework;
using PokemonPicnic.Grid_;
using PokemonPicnic.World;
using UnityEngine;

namespace PokemonPicnic.Tests.EditMode
{
    public sealed class IsometricRestaurantLayoutTests
    {
        private static readonly Vector2Int[] RoundTripCoordinates =
        {
            new Vector2Int(0, 0),
            new Vector2Int(1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(-7, -7),
            new Vector2Int(7, 7),
            new Vector2Int(-4, 6),
            new Vector2Int(5, -3),
        };

        [Test]
        public void GridToWorld_RoundTripsRepresentativeCoordinates()
        {
            foreach (Vector2Int coordinate in RoundTripCoordinates)
            {
                Vector3 world = IsometricGrid.GridToWorld(coordinate);
                Vector2 fractional = IsometricGrid.WorldToGridPosition(world);

                Assert.That(fractional.x, Is.EqualTo(coordinate.x).Within(0.0001f), coordinate.ToString());
                Assert.That(fractional.y, Is.EqualTo(coordinate.y).Within(0.0001f), coordinate.ToString());
                Assert.That(IsometricGrid.WorldToGrid(world), Is.EqualTo(coordinate), coordinate.ToString());
            }
        }

        [Test]
        public void SortingOrder_LowerWorldPositionRendersInFront()
        {
            Vector3 lower = IsometricGrid.GridToWorld(-2, -2);
            Vector3 higher = IsometricGrid.GridToWorld(2, 2);

            int lowerOrder = IsometricGrid.GetSortOrder(lower);
            int higherOrder = IsometricGrid.GetSortOrder(higher);

            Assert.That(lower.y, Is.LessThan(higher.y));
            Assert.That(lowerOrder, Is.GreaterThan(higherOrder));
            Assert.That(IsometricGrid.GetSortOrder(lower, 37), Is.EqualTo(lowerOrder + 37));
        }

        [Test]
        public void DefaultLayout_HasExactlyTwentyTwoUniqueContiguousSeats()
        {
            RestaurantLayout layout = RestaurantLayout.CreateDefault();
            try
            {
                Assert.That(layout.Validate(out string error), Is.True, error);
                Assert.That(layout.SeatCount, Is.EqualTo(RestaurantLayout.DefaultSeatCount));

                var indices = new HashSet<int>();
                foreach (SeatAnchorDefinition seat in layout.Seats)
                {
                    Assert.That(seat, Is.Not.Null);
                    Assert.That(indices.Add(seat.SeatIndex), Is.True, $"duplicate seat {seat.SeatIndex}");
                }

                for (int seatIndex = 0; seatIndex < RestaurantLayout.DefaultSeatCount; seatIndex++)
                {
                    Assert.That(indices.Contains(seatIndex), Is.True, $"missing seat {seatIndex}");
                    Assert.That(layout.TryGetSeat(seatIndex, out SeatAnchorDefinition seat), Is.True);
                    Assert.That(seat.SeatIndex, Is.EqualTo(seatIndex));
                    Assert.That(seat.Area, Is.EqualTo(seatIndex < 5
                        ? RestaurantArea.Bar
                        : seatIndex < 13 ? RestaurantArea.ExpansionA : RestaurantArea.ExpansionB));
                }
            }
            finally
            {
                Object.DestroyImmediate(layout);
            }
        }

        [TestCase(5)]
        [TestCase(17)]
        [TestCase(22)]
        public void SeatVisibility_MirrorsLogicalCapacity(int capacity)
        {
            RestaurantLayout layout = RestaurantLayout.CreateDefault();
            try
            {
                int visibleCount = 0;
                for (int seatIndex = 0; seatIndex < RestaurantLayout.DefaultSeatCount; seatIndex++)
                {
                    bool visible = layout.ShouldDisplaySeat(seatIndex, capacity, isOccupied: false);
                    Assert.That(visible, Is.EqualTo(seatIndex < capacity), $"seat {seatIndex}");
                    if (visible) visibleCount++;
                }

                Assert.That(visibleCount, Is.EqualTo(capacity));
            }
            finally
            {
                Object.DestroyImmediate(layout);
            }
        }

        [Test]
        public void SeatVisibility_KeepsOccupiedSeatAboveCapacityVisible()
        {
            RestaurantLayout layout = RestaurantLayout.CreateDefault();
            try
            {
                Assert.That(layout.ShouldDisplaySeat(21, 5, isOccupied: false), Is.False);
                Assert.That(layout.ShouldDisplaySeat(21, 5, isOccupied: true), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(layout);
            }
        }
    }
}
