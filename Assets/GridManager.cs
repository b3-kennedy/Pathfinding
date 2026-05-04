using UnityEngine;
using Unity.Collections;
using System.Collections.Generic;

public struct GridCell
{
    public float pressure;
    public float cost;
    public int walkable;

    public int hasWall;

    // NEW: which object owns this cell (-1 = empty)
    public int ownerId;
}

public class GridManager : MonoBehaviour
{
    public static GridManager Instance { get; private set; }

    public const int width = 200;
    public const int height = 200;
    public const float cellSize = 1f;

    // cube lookup now should be per OBJECT, not per cell
    public Dictionary<int, CustomCube> cubeLookup = new();

    public NativeArray<GridCell> grid;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        grid = new NativeArray<GridCell>(width * height, Allocator.Persistent);

        for (int i = 0; i < grid.Length; i++)
        {
            GridCell cell;
            cell.pressure = 0f;
            cell.cost = Random.value;
            cell.walkable = 1;
            cell.hasWall = 0;

            // NEW
            cell.ownerId = -1;

            grid[i] = cell;
        }
    }

    void OnDestroy()
    {
        if (grid.IsCreated)
            grid.Dispose();
    }

    // =========================================================
    // INDEXING
    // =========================================================
    public int GetIndex(int x, int y)
    {
        return x + y * width;
    }

    public Vector2Int GetCoord(int index)
    {
        return new Vector2Int(index % width, index / width);
    }

    // =========================================================
    // WORLD <-> GRID
    // =========================================================
    public Vector2Int WorldToGrid(Vector3 worldPos)
    {
        int x = Mathf.FloorToInt((worldPos.x + (width * cellSize * 0.5f)) / cellSize);
        int y = Mathf.FloorToInt((worldPos.z + (height * cellSize * 0.5f)) / cellSize);
        return new Vector2Int(x, y);
    }

    public Vector3 GridToWorld(int x, int y)
    {
        float worldX = (x - width * 0.5f + 0.5f) * cellSize;
        float worldZ = (y - height * 0.5f + 0.5f) * cellSize;

        return new Vector3(worldX, 0f, worldZ);
    }

    // =========================================================
    // CELL ACCESS
    // =========================================================
    public GridCell GetCell(int index)
    {
        return grid[index];
    }

    public void SetCell(int index, GridCell cell)
    {
        grid[index] = cell;
    }

    // =========================================================
    // OCCUPANCY HELPERS (NEW IMPORTANT PART)
    // =========================================================
    public bool IsOccupied(int index)
    {
        return grid[index].hasWall == 1;
    }

    public bool IsOwned(int index)
    {
        return grid[index].ownerId != -1;
    }

    public int GetOwner(int index)
    {
        return grid[index].ownerId;
    }

    // =========================================================
    // NEIGHBOUR (UNCHANGED)
    // =========================================================
    public bool TryGetNeighbour(int index, int dir, out int neighbourIndex)
    {
        int x = index % width;
        int y = index / width;

        switch (dir)
        {
            case 0: y += 1; break;
            case 1: y -= 1; break;
            case 2: x -= 1; break;
            case 3: x += 1; break;
        }

        if (x < 0 || y < 0 || x >= width || y >= height)
        {
            neighbourIndex = -1;
            return false;
        }

        neighbourIndex = x + y * width;
        return true;
    }

    // =========================================================
    // PATHFINDING HELPERS
    // =========================================================
    public bool IsWalkable(int index)
    {
        return grid[index].walkable == 1;
    }

    public float GetCost(int index)
    {
        return grid[index].cost;
    }

    public int Heuristic(int a, int b)
    {
        int ax = a % width;
        int ay = a / width;

        int bx = b % width;
        int by = b / width;

        return Mathf.Abs(ax - bx) + Mathf.Abs(ay - by);
    }
}