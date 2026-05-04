using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

public class PathLineRenderer : MonoBehaviour
{
    [SerializeField] private GridManager gridManager;
    [SerializeField] private LineRenderer lineRenderer;

    void Awake()
    {
        if (lineRenderer == null)
            lineRenderer = GetComponent<LineRenderer>();
    }

    public void DrawPath(NativeList<int> path)
    {
        if (path.Length == 0)
        {
            lineRenderer.positionCount = 0;
            return;
        }

        lineRenderer.positionCount = path.Length;

        for (int i = 0; i < path.Length; i++)
        {
            lineRenderer.SetPosition(i, GridIndexToWorld(path[i]));
        }
    }

    Vector3 GridIndexToWorld(int index)
    {
        int x = index % GridManager.width;
        int y = index / GridManager.width;

        float worldOffsetX = (GridManager.width * GridManager.cellSize) * 0.5f;
        float worldOffsetZ = (GridManager.height * GridManager.cellSize) * 0.5f;

        return new Vector3(
            (x * GridManager.cellSize) - worldOffsetX + (GridManager.cellSize * 0.5f),
            0.1f,
            (y * GridManager.cellSize) - worldOffsetZ + (GridManager.cellSize * 0.5f)
        );
    }
}