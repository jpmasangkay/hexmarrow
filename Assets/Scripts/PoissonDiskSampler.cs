using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bridson's Poisson Disk Sampling algorithm.
/// Generates a set of points within a rectangle where each point is at least
/// minDist away from every other, creating natural-looking scatter patterns.
/// </summary>
public static class PoissonDiskSampler
{
    private const int K = 30; // max attempts before rejecting a candidate

    /// <summary>
    /// Sample points inside a world-space rectangle with a given minimum distance.
    /// </summary>
    /// <param name="origin">Bottom-left corner of the region in world units.</param>
    /// <param name="width">Width of the region in world units.</param>
    /// <param name="height">Height of the region in world units.</param>
    /// <param name="minDist">Minimum distance between any two sample points.</param>
    /// <param name="seed">Random seed for reproducibility.</param>
    /// <returns>List of Vector2 sample positions.</returns>
    public static List<Vector2> Sample(Vector2 origin, float width, float height, float minDist, int seed = 0)
    {
        var rng = new System.Random(seed);
        float cellSize = minDist / Mathf.Sqrt(2f);

        int cols = Mathf.CeilToInt(width / cellSize);
        int rows = Mathf.CeilToInt(height / cellSize);

        // Background grid: -1 = empty, otherwise index into points list
        int[,] grid = new int[cols, rows];
        for (int c = 0; c < cols; c++)
            for (int r = 0; r < rows; r++)
                grid[c, r] = -1;

        var points  = new List<Vector2>();
        var active  = new List<Vector2>();

        // Start with a random point
        var first = new Vector2(
            origin.x + (float)(rng.NextDouble() * width),
            origin.y + (float)(rng.NextDouble() * height));
        points.Add(first);
        active.Add(first);
        InsertToGrid(grid, first, origin, cellSize, points.Count - 1);

        while (active.Count > 0)
        {
            int idx = rng.Next(0, active.Count);
            Vector2 pt = active[idx];
            bool found = false;

            for (int attempt = 0; attempt < K; attempt++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float radius = minDist * (1f + (float)rng.NextDouble());
                var candidate = new Vector2(
                    pt.x + Mathf.Cos(angle) * radius,
                    pt.y + Mathf.Sin(angle) * radius);

                if (!InBounds(candidate, origin, width, height)) continue;
                if (IsTooClose(candidate, grid, points, origin, cellSize, cols, rows, minDist)) continue;

                points.Add(candidate);
                active.Add(candidate);
                InsertToGrid(grid, candidate, origin, cellSize, points.Count - 1);
                found = true;
                break;
            }

            if (!found)
                active.RemoveAt(idx);
        }

        return points;
    }

    private static void InsertToGrid(int[,] grid, Vector2 pt, Vector2 origin, float cellSize, int index)
    {
        int gx = Mathf.FloorToInt((pt.x - origin.x) / cellSize);
        int gy = Mathf.FloorToInt((pt.y - origin.y) / cellSize);
        gx = Mathf.Clamp(gx, 0, grid.GetLength(0) - 1);
        gy = Mathf.Clamp(gy, 0, grid.GetLength(1) - 1);
        grid[gx, gy] = index;
    }

    private static bool InBounds(Vector2 pt, Vector2 origin, float width, float height)
    {
        return pt.x >= origin.x && pt.x < origin.x + width
            && pt.y >= origin.y && pt.y < origin.y + height;
    }

    private static bool IsTooClose(Vector2 candidate, int[,] grid, List<Vector2> points,
        Vector2 origin, float cellSize, int cols, int rows, float minDist)
    {
        int gx = Mathf.FloorToInt((candidate.x - origin.x) / cellSize);
        int gy = Mathf.FloorToInt((candidate.y - origin.y) / cellSize);

        int startX = Mathf.Max(0, gx - 2);
        int endX   = Mathf.Min(cols - 1, gx + 2);
        int startY = Mathf.Max(0, gy - 2);
        int endY   = Mathf.Min(rows - 1, gy + 2);

        for (int cx = startX; cx <= endX; cx++)
            for (int cy = startY; cy <= endY; cy++)
                if (grid[cx, cy] >= 0)
                    if (Vector2.Distance(candidate, points[grid[cx, cy]]) < minDist)
                        return true;
        return false;
    }
}
