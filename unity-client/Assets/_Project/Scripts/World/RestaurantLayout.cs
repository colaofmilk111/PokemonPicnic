using System;
using System.Collections.Generic;
using PokemonPicnic.Grid_;
using UnityEngine;

namespace PokemonPicnic.World
{
    public enum RestaurantArea
    {
        Bar = 0,
        ExpansionA = 1,
        ExpansionB = 2,
    }

    [Serializable]
    public sealed class SeatAnchorDefinition
    {
        [SerializeField, Min(0)] private int seatIndex;
        [SerializeField] private RestaurantArea area;
        [SerializeField] private Vector2Int gridPosition;
        [SerializeField] private Vector2Int approachGridPosition;
        [SerializeField] private int sortingOrderBase;

        public int SeatIndex => seatIndex;
        public RestaurantArea Area => area;
        public Vector2Int GridPosition => gridPosition;
        public Vector2Int ApproachGridPosition => approachGridPosition;
        public int SortingOrderBase => sortingOrderBase;
        public Vector3 WorldPosition => IsometricGrid.GridToWorld(gridPosition);
        public Vector3 ApproachWorldPosition => IsometricGrid.GridToWorld(approachGridPosition);

        public SeatAnchorDefinition(
            int seatIndex,
            RestaurantArea area,
            Vector2Int gridPosition,
            Vector2Int approachGridPosition,
            int sortingOrderBase = 0)
        {
            this.seatIndex = seatIndex;
            this.area = area;
            this.gridPosition = gridPosition;
            this.approachGridPosition = approachGridPosition;
            this.sortingOrderBase = sortingOrderBase;
        }

        public int GetSortingOrder(Vector3 worldPosition)
        {
            return IsometricGrid.GetSortOrder(worldPosition, sortingOrderBase);
        }
    }

    /// <summary>
    /// Shared layout asset. The default layout mirrors the current
    /// maximum logical capacity but does not grant seats or persist layout state.
    /// </summary>
    [CreateAssetMenu(fileName = "RestaurantLayout", menuName = "Pokemon Picnic/Restaurant Layout")]
    public sealed class RestaurantLayout : ScriptableObject
    {
        public const int DefaultSeatCount = 22;

        [SerializeField] private Vector2Int minimumGridCoordinate = new Vector2Int(-7, -7);
        [SerializeField] private Vector2Int maximumGridCoordinate = new Vector2Int(7, 7);
        [SerializeField] private Vector2Int entranceGridPosition = new Vector2Int(-6, -6);
        [SerializeField] private List<SeatAnchorDefinition> seats = CreateDefaultSeats();

        public Vector2Int MinimumGridCoordinate => minimumGridCoordinate;
        public Vector2Int MaximumGridCoordinate => maximumGridCoordinate;
        public Vector2Int EntranceGridPosition => entranceGridPosition;
        public IReadOnlyList<SeatAnchorDefinition> Seats => seats;
        public int SeatCount => seats != null ? seats.Count : 0;
        public Vector3 EntranceWorldPosition => IsometricGrid.GridToWorld(entranceGridPosition);

        public static RestaurantLayout CreateDefault()
        {
            RestaurantLayout layout = CreateInstance<RestaurantLayout>();
            layout.name = "DefaultRestaurantLayout";
            layout.ResetToDefault();
            return layout;
        }

        public void ResetToDefault()
        {
            minimumGridCoordinate = new Vector2Int(-7, -7);
            maximumGridCoordinate = new Vector2Int(7, 7);
            entranceGridPosition = new Vector2Int(-6, -6);
            seats = CreateDefaultSeats();
        }

        private static List<SeatAnchorDefinition> CreateDefaultSeats()
        {
            var defaultSeats = new List<SeatAnchorDefinition>(DefaultSeatCount);

            AddHorizontalRow(defaultSeats, 0, RestaurantArea.Bar, 0, 4, 5);

            AddHorizontalRow(defaultSeats, 5, RestaurantArea.ExpansionA, -3, 3, 2);
            AddHorizontalRow(defaultSeats, 7, RestaurantArea.ExpansionA, -4, 2, 2);
            AddHorizontalRow(defaultSeats, 9, RestaurantArea.ExpansionA, -5, 1, 2);
            AddHorizontalRow(defaultSeats, 11, RestaurantArea.ExpansionA, -6, 0, 2);

            AddHorizontalRow(defaultSeats, 13, RestaurantArea.ExpansionB, 2, -2, 3);
            AddHorizontalRow(defaultSeats, 16, RestaurantArea.ExpansionB, 1, -3, 3);
            AddHorizontalRow(defaultSeats, 19, RestaurantArea.ExpansionB, 0, -4, 3);

            return defaultSeats;
        }

        public bool TryGetSeat(int seatIndex, out SeatAnchorDefinition seat)
        {
            if (seats != null)
            {
                for (int i = 0; i < seats.Count; i++)
                {
                    SeatAnchorDefinition candidate = seats[i];
                    if (candidate != null && candidate.SeatIndex == seatIndex)
                    {
                        seat = candidate;
                        return true;
                    }
                }
            }

            seat = null;
            return false;
        }

        /// <summary>
        /// Capacity controls normally-visible seats; occupied seats remain visible while
        /// capacity changes so an in-flight business session cannot lose its world anchor.
        /// </summary>
        public bool ShouldDisplaySeat(int seatIndex, int seatCapacity, bool isOccupied)
        {
            return isOccupied || (seatIndex >= 0 && seatIndex < Mathf.Max(0, seatCapacity));
        }

        public bool Validate(out string error)
        {
            if (minimumGridCoordinate.x > maximumGridCoordinate.x ||
                minimumGridCoordinate.y > maximumGridCoordinate.y)
            {
                error = "Restaurant layout grid bounds are inverted.";
                return false;
            }

            if (seats == null)
            {
                error = "Restaurant layout seat collection is null.";
                return false;
            }

            var indices = new HashSet<int>();
            for (int i = 0; i < seats.Count; i++)
            {
                SeatAnchorDefinition seat = seats[i];
                if (seat == null)
                {
                    error = $"Restaurant layout seat at list position {i} is null.";
                    return false;
                }

                if (seat.SeatIndex < 0)
                {
                    error = $"Restaurant layout seat index {seat.SeatIndex} is negative.";
                    return false;
                }

                if (!indices.Add(seat.SeatIndex))
                {
                    error = $"Restaurant layout contains duplicate seat index {seat.SeatIndex}.";
                    return false;
                }

                if (!ContainsGridPoint(seat.GridPosition) || !ContainsGridPoint(seat.ApproachGridPosition))
                {
                    error = $"Restaurant layout seat {seat.SeatIndex} lies outside the grid bounds.";
                    return false;
                }
            }

            if (!ContainsGridPoint(entranceGridPosition))
            {
                error = "Restaurant layout entrance lies outside the grid bounds.";
                return false;
            }

            error = null;
            return true;
        }

        public void ValidateOrThrow()
        {
            if (!Validate(out string error))
            {
                throw new InvalidOperationException(error);
            }
        }

        public Bounds GetWorldBounds(float z = 0f)
        {
            Vector3 first = IsometricGrid.GridToWorld(minimumGridCoordinate.x, minimumGridCoordinate.y, z);
            var bounds = new Bounds(first, Vector3.zero);
            bounds.Encapsulate(IsometricGrid.GridToWorld(minimumGridCoordinate.x, maximumGridCoordinate.y, z));
            bounds.Encapsulate(IsometricGrid.GridToWorld(maximumGridCoordinate.x, minimumGridCoordinate.y, z));
            bounds.Encapsulate(IsometricGrid.GridToWorld(maximumGridCoordinate.x, maximumGridCoordinate.y, z));

            // Include the full diamonds at the edge, not only their centre points.
            bounds.Expand(new Vector3(IsometricGrid.TileWidth, IsometricGrid.TileHeight, 0f));
            return bounds;
        }

        private bool ContainsGridPoint(Vector2Int gridPoint)
        {
            return gridPoint.x >= minimumGridCoordinate.x && gridPoint.x <= maximumGridCoordinate.x &&
                   gridPoint.y >= minimumGridCoordinate.y && gridPoint.y <= maximumGridCoordinate.y;
        }

        private static void AddHorizontalRow(
            List<SeatAnchorDefinition> destination,
            int firstSeatIndex,
            RestaurantArea area,
            int firstGridX,
            int firstGridY,
            int count)
        {
            for (int i = 0; i < count; i++)
            {
                // Increasing X while decreasing Y keeps all anchors on a world-space row.
                var grid = new Vector2Int(firstGridX + i, firstGridY - i);
                var approach = new Vector2Int(grid.x - 1, grid.y - 1);
                destination.Add(new SeatAnchorDefinition(firstSeatIndex + i, area, grid, approach));
            }
        }
    }
}
