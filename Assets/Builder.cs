using UnityEngine;
using System.Collections.Generic;

public class Builder : MonoBehaviour
{
    public GameObject cubePrefab;
    private CustomCube placeHolder;

    public LayerMask placeHolderLayer;

    private Vector3Int buildSize = new Vector3Int(1, 3, 1);
    
    public bool isInBuildMode = false;
    
    public void OnSwitchMode()
    {
        if(placeHolder == null) return;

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

        Vector2Int origin = GetGridPosition(hit);

        if (!IsValid(origin))
            return;

        Vector3 worldPos = GridManager.Instance.GridToWorld(origin.x, origin.y);

        // ---- CREATE PREVIEW ----
        if (placeHolder == null)
        {
            placeHolder = Instantiate(cubePrefab).GetComponent<CustomCube>();
            placeHolder.Build(buildSize, Vector2Int.zero, null, null, null, null);
            SetPreviewVisual(placeHolder, true);
        }

        placeHolder.transform.position = worldPos;

        // ---- PLACE ----
        if (Input.GetButtonDown("Fire2"))
        {
            TryPlaceCube(origin);
        }
        
        if(Input.GetButtonDown("Fire1"))
        {
            TryDestroyCube(ray);
        }
    }

    void TryDestroyCube(Ray ray)
    {
        if (!Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, ~placeHolderLayer))
            return;

        PathfindingSystem.Instance.CompleteJob();

        CustomCube cube = hit.collider.GetComponent<CustomCube>();
        if (cube == null) return;

        Vector2Int origin = cube.gridOrigin;
        Vector3Int size = cube.buildSize;
        int cubeId = cube.gameObject.GetInstanceID();

        // ---- FREE ALL OCCUPIED CELLS ----
        for (int x = 0; x < size.x; x++)
            for (int z = 0; z < size.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);
                int index = GridManager.Instance.GetIndex(p.x, p.y);

                GridCell cell = GridManager.Instance.GetCell(index);
                cell.walkable = 1;
                cell.hasWall = 0;
                cell.ownerId = -1;

                GridManager.Instance.SetCell(index, cell);
            }

        // ---- REMOVE FROM LOOKUP ----
        GridManager.Instance.cubeLookup.Remove(cubeId);

        // ---- DESTROY OBJECT ----
        Destroy(cube.gameObject);

        // ---- UPDATE NEIGHBOURS ----
        UpdateFootprint(origin, size);
    }

    // =========================================================
    // BUILD SELECTION
    // =========================================================
    void BuildSelection()
    {
        bool changed = false;

        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            buildSize = new Vector3Int(1, 3, 1);
            changed = true;
        }
        else if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            buildSize = new Vector3Int(2, 3, 2);
            changed = true;
        }
        else if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            buildSize = new Vector3Int(3, 3, 1);
            changed = true;
        }
        else if (Input.GetKeyDown(KeyCode.Alpha4))
        {
            buildSize = new Vector3Int(1, 3, 3);
            changed = true;
        }

        if (changed && placeHolder != null)
        {
            Destroy(placeHolder.gameObject);
            placeHolder = null;
        }
    }

    void SetPreviewVisual(CustomCube cube, bool isPreview)
    {
        var renderers = cube.GetComponentsInChildren<Renderer>();

        foreach (var r in renderers)
        {
            foreach (var mat in r.materials)
            {
                Color c = mat.color;
                c.a = isPreview ? 0.3f : 1f;
                mat.color = c;
            }
        }
    }

    // =========================================================
    // GRID POSITION
    // =========================================================
    Vector2Int GetGridPosition(RaycastHit hit)
    {
        Vector3 point = hit.point;
        point.y = 0f;
        return GridManager.Instance.WorldToGrid(point);
    }

    // =========================================================
    // TRY PLACE (FOOTPRINT VALIDATION)
    // =========================================================
    void TryPlaceCube(Vector2Int origin)
    {
        if (!CanPlace(origin, buildSize))
            return;

        PathfindingSystem.Instance.CompleteJob();

        PlaceCube(origin);
    }

    bool CanPlace(Vector2Int origin, Vector3Int size)
    {
        for (int x = 0; x < size.x; x++)
            for (int z = 0; z < size.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);

                if (!IsValid(p))
                    return false;

                int index = GridManager.Instance.GetIndex(p.x, p.y);
                GridCell cell = GridManager.Instance.GetCell(index);

                if (cell.walkable == 0)
                    return false;
            }

        return true;
    }

    // =========================================================
    // PLACE CUBE (FOOTPRINT SYSTEM)
    // =========================================================
    void PlaceCube(Vector2Int origin)
    {
        Vector3 worldPos = GridManager.Instance.GridToWorld(origin.x, origin.y);

        GameObject obj = Instantiate(cubePrefab, worldPos, Quaternion.identity);
        obj.layer = 0;
        CustomCube cube = obj.GetComponent<CustomCube>();

        cube.Build(buildSize, origin, null, null, null, null);

        int cubeId = obj.GetInstanceID();

        // ---- MARK ALL OCCUPIED CELLS ----
        for (int x = 0; x < buildSize.x; x++)
            for (int z = 0; z < buildSize.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);

                int index = GridManager.Instance.GetIndex(p.x, p.y);

                GridCell cell = GridManager.Instance.GetCell(index);
                cell.walkable = 0;
                cell.hasWall = 1;
                cell.ownerId = cubeId;

                GridManager.Instance.SetCell(index, cell);
            }

        GridManager.Instance.cubeLookup[cubeId] = cube;

        // ---- UPDATE ONLY BOUNDARY CELLS ----
        UpdateFootprint(origin, buildSize);
    }

    // =========================================================
    // UPDATE FOOTPRINT (ONLY SURFACE CELLS)
    // =========================================================
    void UpdateFootprint(Vector2Int origin, Vector3Int size)
    {
        HashSet<int> rebuilt = new HashSet<int>();

        for (int x = -1; x <= size.x; x++)
            for (int z = -1; z <= size.z; z++)
            {
                Vector2Int p = new Vector2Int(origin.x + x, origin.y + z);

                if (!IsValid(p)) continue;

                int index = GridManager.Instance.GetIndex(p.x, p.y);
                GridCell cell = GridManager.Instance.GetCell(index);

                if (cell.ownerId == -1) continue;

                if (!rebuilt.Add(cell.ownerId)) continue;

                UpdateCubeById(cell.ownerId);
            }
    }

    // =========================================================
    // REBUILD CUBE BY ID
    // =========================================================
    void UpdateCubeById(int ownerId)
    {
        if (!GridManager.Instance.cubeLookup.TryGetValue(ownerId, out CustomCube cube))
            return;

        Vector2Int origin = cube.gridOrigin;
        Vector3Int size = cube.buildSize;

        cube.Build(size, origin,
            GetHiddenEdgeCells(origin, size, Direction.Right),
            GetHiddenEdgeCells(origin, size, Direction.Left),
            GetHiddenEdgeCells(origin, size, Direction.Forward),
            GetHiddenEdgeCells(origin, size, Direction.Back));
    }

    // =========================================================
    // EDGE WALL CHECK
    // =========================================================
    enum Direction { Right, Left, Forward, Back }

    HashSet<int> GetHiddenEdgeCells(Vector2Int origin, Vector3Int size, Direction dir)
    {
        HashSet<int> hidden = new HashSet<int>();

        switch (dir)
        {
            case Direction.Right:
                for (int z = 0; z < size.z; z++)
                    if (HasWall(new Vector2Int(origin.x + size.x, origin.y + z)))
                        hidden.Add(z);
                break;

            case Direction.Left:
                for (int z = 0; z < size.z; z++)
                    if (HasWall(new Vector2Int(origin.x - 1, origin.y + z)))
                        hidden.Add(z);
                break;

            case Direction.Forward:
                for (int x = 0; x < size.x; x++)
                    if (HasWall(new Vector2Int(origin.x + x, origin.y + size.z)))
                        hidden.Add(x);
                break;

            case Direction.Back:
                for (int x = 0; x < size.x; x++)
                    if (HasWall(new Vector2Int(origin.x + x, origin.y - 1)))
                        hidden.Add(x);
                break;
        }

        return hidden.Count > 0 ? hidden : null;
    }

    // =========================================================
    // WALL CHECK
    // =========================================================
    bool HasWall(Vector2Int p)
    {
        if (!IsValid(p)) return false;

        int index = GridManager.Instance.GetIndex(p.x, p.y);
        return GridManager.Instance.GetCell(index).hasWall == 1;
    }

    // =========================================================
    // VALIDATION
    // =========================================================
    bool IsValid(Vector2Int p)
    {
        return p.x >= 0 && p.x < GridManager.width &&
               p.y >= 0 && p.y < GridManager.height;
    }
}