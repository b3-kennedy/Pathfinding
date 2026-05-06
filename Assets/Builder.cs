using UnityEngine;
using System.Collections.Generic;

public class Builder : MonoBehaviour
{
    public GameObject cubePrefab;
    private CustomCube placeHolder;

    public LayerMask placeHolderLayer;

    private Vector3Int buildSize = new Vector3Int(1, 3, 1);

    public bool isInBuildMode = false;

    public int wallHeight = 5;

    public void OnSwitchMode()
    {
        if (placeHolder == null) return;

        Destroy(placeHolder.gameObject);
        placeHolder = null;
    }

    void Update()
    {
        if (!isInBuildMode) return;
        if (Camera.main == null) return;

        BuildSelection();

        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);

        if (!Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, ~placeHolderLayer))
            return;

        Vector2Int baseOrigin = GetGridPosition(hit);
        CustomCube hitCube = hit.collider.GetComponent<CustomCube>();

        Vector2Int snappedOrigin = GetSnappedOrigin(hit, baseOrigin, buildSize);

        if (!IsValid(snappedOrigin))
            return;

        Vector3 worldPos = GridManager.Instance.GridToWorld(snappedOrigin.x, snappedOrigin.y);

        // height logic
        if (hitCube != null)
        {
            if (hitCube.buildSize.y == buildSize.y)
                worldPos.y = hitCube.transform.position.y + hitCube.buildSize.y;
            else
                worldPos.y = hitCube.transform.position.y + hitCube.buildSize.y - 1;
        }

        // PREVIEW
        if (placeHolder == null)
        {
            placeHolder = Instantiate(cubePrefab).GetComponent<CustomCube>();
            placeHolder.Build(buildSize, Vector2Int.zero, null, null, null, null);
            SetPreviewVisual(placeHolder, true);
        }

        placeHolder.transform.position = worldPos;

        // PLACE
        if (Input.GetButtonDown("Fire2"))
            TryPlaceCube(snappedOrigin, worldPos.y);

        // DESTROY
        if (Input.GetButtonDown("Fire1"))
            TryDestroyCube(ray);
    }

    // =========================================================
    // FIXED SNAP (no +Z drift)
    // =========================================================
    Vector2Int GetSnappedOrigin(RaycastHit hit, Vector2Int baseOrigin, Vector3Int size)
    {
        CustomCube cube = hit.collider.GetComponent<CustomCube>();
        if (cube == null) return baseOrigin;

        Vector2Int offset = Vector2Int.zero;

        if (hit.normal.x > 0.5f)
            offset = new Vector2Int(0, 0);
        else if (hit.normal.x < -0.5f)
            offset = new Vector2Int(-size.x, 0);
        else if (hit.normal.z > 0.5f)
            offset = new Vector2Int(0, 0);
        else if (hit.normal.z < -0.5f)
            offset = new Vector2Int(0, -size.z);

        return baseOrigin + offset;
    }

    // =========================================================
    // BUILD SELECTION (RESTORED)
    // =========================================================
    void BuildSelection()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
            buildSize = new Vector3Int(1, wallHeight, 1);

        else if (Input.GetKeyDown(KeyCode.Alpha2))
            buildSize = new Vector3Int(2, wallHeight, 2);

        else if (Input.GetKeyDown(KeyCode.Alpha3))
            buildSize = new Vector3Int(3, wallHeight, 1);

        else if (Input.GetKeyDown(KeyCode.Alpha4))
            buildSize = new Vector3Int(1, wallHeight, 3);

        else if (Input.GetKeyDown(KeyCode.Alpha5))
            buildSize = new Vector3Int(3, 1, 3);

        else if (Input.GetKeyDown(KeyCode.Alpha6))
            buildSize = new Vector3Int(1, 1, 1);

        if (placeHolder != null)
        {
            Destroy(placeHolder.gameObject);
            placeHolder = null;
        }
    }

    // =========================================================
    // GRID
    // =========================================================
    Vector2Int GetGridPosition(RaycastHit hit)
    {
        Vector3 point = hit.point;
        point.y = 0f;
        return GridManager.Instance.WorldToGrid(point);
    }

    // =========================================================
    // PLACE
    // =========================================================
    void TryPlaceCube(Vector2Int origin, float yPos)
    {
        if (!CanPlace(origin, buildSize, yPos))
            return;

        PathfindingSystem.Instance.CompleteJob();
        PlaceCube(origin, yPos);
    }

    bool CanPlace(Vector2Int origin, Vector3Int size, float yPos)
    {
        for (int x = 0; x < size.x; x++)
            for (int z = 0; z < size.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);

                if (!IsValid(p)) return false;

                int index = GridManager.Instance.GetIndex(p.x, p.y);
                if (GridManager.Instance.GetCell(GetFloor(yPos), index).hasWall == 1)
                    return false;
            }

        return true;
    }

    int GetFloor(float yPos)
    {
        return (int)Mathf.Round(yPos / wallHeight);
    }

    void PlaceCube(Vector2Int origin, float yPos)
    {
        Vector3 worldPos = GridManager.Instance.GridToWorld(origin.x, origin.y);
        worldPos.y = yPos;

        GameObject obj = Instantiate(cubePrefab, worldPos, Quaternion.identity);
        obj.layer = 0;

        CustomCube cube = obj.GetComponent<CustomCube>();
        cube.Build(buildSize, origin, null, null, null, null);

        int cubeId = obj.GetInstanceID();
        GridManager.Instance.cubeLookup[cubeId] = cube;
        Debug.Log(yPos);
        int floor = GetFloor(yPos);
        Debug.Log($"Placing cube at floor {floor} with origin {origin} and size {buildSize}");
        for (int x = 0; x < buildSize.x; x++)
        {
            for (int z = 0; z < buildSize.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);
                int index = GridManager.Instance.GetIndex(p.x, p.y);
                var cell = GridManager.Instance.GetCell(floor,index);
                

                if (floor == 0)
                {
                    cell.walkable = 0;
                    cell.hasWall = 1;
                    cell.ownerId = cubeId;
                    if(yPos == wallHeight-1 || buildSize.y == wallHeight)
                    {
                        UpdateFloorAbove(floor, index, false);
                    }
                    
                }
                else if (floor == 1)
                {
                    if(buildSize.y == wallHeight)
                    {
                        cell.hasWall = 1;
                        cell.walkable = 0;
                    }
                    else
                    {
                        cell.walkable = 1;
                        cell.hasWall = 0;

                    }
                    cell.ownerId = cubeId;
                    if (yPos == wallHeight-1 || buildSize.y == wallHeight)
                    {
                        UpdateFloorAbove(floor, index, false);
                    }
                }

                GridManager.Instance.SetCell(floor, index, cell);
            }
        }

        UpdateFootprint(origin, buildSize, floor);
    }
    
    void UpdateFloorAbove(int floor, int index, bool destroying)
    {
        if(floor == GridManager.Instance.grids.Length-1) return;
        if (GridManager.Instance.grids[floor + 1] != null)
        {
            var nextFloorCell = GridManager.Instance.GetCell(floor + 1, index);
            if(destroying)
            {
                nextFloorCell.walkable = 0;
            }
            else
            {
                nextFloorCell.walkable = 1;
            }
            GridManager.Instance.SetCell(floor + 1, index, nextFloorCell);
        }
    }
    
    void UpdateFloorBelow(int floor, int index, bool destroying)
    {   
        if(floor == 0) return;
        if (GridManager.Instance.grids[floor - 1] != null)
        {
            var belowFloorCell = GridManager.Instance.GetCell(floor - 1, index);
            if (destroying)
            {
                belowFloorCell.walkable = 0;
            }
            else
            {
                belowFloorCell.walkable = 1;
            }
            GridManager.Instance.SetCell(floor - 1, index, belowFloorCell);
        }
    }

    // =========================================================
    // DESTROY
    // =========================================================
    void TryDestroyCube(Ray ray)
    {
        if (!Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, ~placeHolderLayer))
            return;

        CustomCube cube = hit.collider.GetComponent<CustomCube>();
        if (cube == null) return;

        Vector2Int origin = cube.gridOrigin;
        Vector3Int size = cube.buildSize;
        int cubeId = cube.gameObject.GetInstanceID();
        int floor = GetFloor(cube.transform.position.y);

        for (int x = 0; x < size.x; x++)
            for (int z = 0; z < size.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);
                int index = GridManager.Instance.GetIndex(p.x, p.y);

                GridCell cell = GridManager.Instance.GetCell(floor, index);
                if (cube.buildSize.y == wallHeight)
                {
                    cell.walkable = 1;
                    cell.hasWall = 0;
                    cell.ownerId = -1;
                }
                else
                {
                    cell.walkable = 0;
                    cell.hasWall = 0;
                    cell.ownerId = -1;
                }


                UpdateFloorAbove(floor, index, true);
                UpdateFloorBelow(floor, index, false);
                GridManager.Instance.SetCell(floor, index, cell);
            }

        GridManager.Instance.cubeLookup.Remove(cubeId);
        Destroy(cube.gameObject);

        UpdateFootprint(origin, size, floor);
    }

    // =========================================================
    // FOOTPRINT (unchanged)
    // =========================================================
    void UpdateFootprint(Vector2Int origin, Vector3Int size, int floor)
    {
        HashSet<int> rebuilt = new HashSet<int>();

        for (int x = -1; x <= size.x; x++)
            for (int z = -1; z <= size.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);

                if (!IsValid(p)) continue;

                int index = GridManager.Instance.GetIndex(p.x, p.y);
                var cell = GridManager.Instance.GetCell(floor, index);

                if (cell.ownerId == -1) continue;
                if (!rebuilt.Add(cell.ownerId)) continue;

                UpdateCubeById(cell.ownerId, floor);
            }
    }
        
    void UpdateCubeById(int ownerId, int floor)
    {
        if (!GridManager.Instance.cubeLookup.TryGetValue(ownerId, out CustomCube cube))
            return;

        Vector2Int origin = cube.gridOrigin;
        Vector3Int size = cube.buildSize;

        cube.Build(size, origin,
            GetHiddenEdgeCells(origin, size, Direction.Right, floor),
            GetHiddenEdgeCells(origin, size, Direction.Left, floor),
            GetHiddenEdgeCells(origin, size, Direction.Forward, floor),
            GetHiddenEdgeCells(origin, size, Direction.Back, floor));
    }

    enum Direction { Right, Left, Forward, Back }

    HashSet<int> GetHiddenEdgeCells(Vector2Int origin, Vector3Int size, Direction dir, int floor)
    {
        HashSet<int> hidden = new HashSet<int>();

        switch (dir)
        {
            case Direction.Right:
                {
                    int neighborX = origin.x + size.x;

                    for (int z = 0; z < size.z; z++)
                    {
                        Vector2Int p = new Vector2Int(neighborX, origin.y + z);
                        if (HasWall(p, floor))
                            hidden.Add(z);
                    }
                    break;
                }

            case Direction.Left:
                {
                    int neighborX = origin.x - 1;

                    for (int z = 0; z < size.z; z++)
                    {
                        Vector2Int p = new Vector2Int(neighborX, origin.y + z);
                        if (HasWall(p, floor))
                            hidden.Add(z);
                    }
                    break;
                }

            case Direction.Forward:
                {
                    int neighborZ = origin.y + size.z;

                    for (int x = 0; x < size.x; x++)
                    {
                        Vector2Int p = new Vector2Int(origin.x + x, neighborZ);
                        if (HasWall(p, floor))
                            hidden.Add(x);
                    }
                    break;
                }

            case Direction.Back:
                {
                    int neighborZ = origin.y - 1;

                    for (int x = 0; x < size.x; x++)
                    {
                        Vector2Int p = new Vector2Int(origin.x + x, neighborZ);
                        if (HasWall(p, floor))
                            hidden.Add(x);
                    }
                    break;
                }
        }

        return hidden.Count > 0 ? hidden : null;
    }

    // =========================================================
    // WALL CHECK
    // =========================================================
    bool HasWall(Vector2Int p, int floor)
    {
        if (!IsValid(p)) return false;

        int index = GridManager.Instance.GetIndex(p.x, p.y);
        return GridManager.Instance.GetCell(floor, index).hasWall == 1;
    }

    // =========================================================
    // UTIL
    // =========================================================
    void SetPreviewVisual(CustomCube cube, bool isPreview)
    {
        var renderers = cube.GetComponentsInChildren<Renderer>();

        foreach (var r in renderers)
            foreach (var mat in r.materials)
            {
                Color c = mat.color;
                c.a = isPreview ? 0.3f : 1f;
                mat.color = c;
            }
    }

    bool IsValid(Vector2Int p)
    {
        return p.x >= 0 && p.x < GridManager.width &&
               p.y >= 0 && p.y < GridManager.height;
    }
}