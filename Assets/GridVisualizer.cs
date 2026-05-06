using UnityEngine;

public class GridVisualizer : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GridManager gridManager;
    [SerializeField] private PathfindingSystem pathfinding;
    [SerializeField] private Renderer targetRenderer;
    [SerializeField] private bool visualize = false;

    public enum ShowFloor { FLOOR_0, FLOOR_1 };
    public ShowFloor showFloor = ShowFloor.FLOOR_0;

    private Texture2D texture;

    void Start()
    {
        texture = new Texture2D(GridManager.width, GridManager.height, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;

        targetRenderer.material.mainTexture = texture;
        targetRenderer.transform.localScale = new Vector3(GridManager.width, GridManager.height, 1f);

        if (visualize)
        {
            RebuildAll();
            texture.Apply();
        }
    }

    void Update()
    {
        // if (Input.GetButtonDown("Fire1"))
        // {
        //     Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        //     if (Physics.Raycast(ray, out RaycastHit hit))
        //     {
        //         Vector2Int gridPos = gridManager.WorldToGrid(hit.point);
        //         int index = gridPos.x + gridPos.y * GridManager.width;
        //         if (index >= 0 && index < gridManager.grid.Length)
        //         {
        //             pathfinding.CompleteJob();
        //             GridCell cell = gridManager.grid[index];
        //             cell.walkable = 1;
        //             gridManager.grid[index] = cell;
        //         }
        //     }
        // }
        // else if (Input.GetButton("Fire2"))
        // {
        //     Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        //     if (Physics.Raycast(ray, out RaycastHit hit))
        //     {
        //         Vector2Int gridPos = gridManager.WorldToGrid(hit.point);
        //         int index = gridPos.x + gridPos.y * GridManager.width;
        //         if (index >= 0 && index < gridManager.grid.Length)
        //         {
        //             pathfinding.CompleteJob();
        //             GridCell cell = gridManager.grid[index];
        //             cell.walkable = 0;
        //             gridManager.grid[index] = cell;
        //         }
        //     }
        // }

        if (visualize)
        {
            RebuildAll();
            texture.Apply();
        }
    }

    void RebuildAll()
    {
        for (int i = 0; i < gridManager.grids[(int)showFloor].Length; i++)
        {
            int x = i % GridManager.width;
            int y = i / GridManager.width;
            float p = gridManager.grids[(int)showFloor][i].pressure;
            Color c = gridManager.grids[(int)showFloor][i].walkable == 0
                ? Color.black
                : new Color(p, 0f, 1f - p, 1f);
            texture.SetPixel(x, y, c);
        }
    }
}