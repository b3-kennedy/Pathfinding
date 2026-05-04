using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider))]
public class CustomCube : MonoBehaviour
{
    private Mesh mesh;
    private BoxCollider boxCollider;

    private int sizeX, sizeY, sizeZ;

    public Vector3Int buildSize;
    public Vector2Int gridOrigin;

    void Awake()
    {
        mesh = new Mesh();
        mesh.name = "VoxelCube";

        GetComponent<MeshFilter>().mesh = mesh;
        boxCollider = GetComponent<BoxCollider>();

        EnsureMaterial();
    }

    void EnsureMaterial()
    {
        var renderer = GetComponent<MeshRenderer>();

        if (renderer.sharedMaterial == null)
        {
            Shader shader =
                Shader.Find("Universal Render Pipeline/Lit") ??
                Shader.Find("Standard");

            renderer.sharedMaterial = new Material(shader);
        }
    }

    // =========================================================
    // BUILD
    // =========================================================
    public void Build(Vector3Int size, Vector2Int origin,
        HashSet<int> hideRightAt,
        HashSet<int> hideLeftAt,
        HashSet<int> hideForwardAt,
        HashSet<int> hideBackAt)
    {
        buildSize = size;
        gridOrigin = origin;

        sizeX = Mathf.Max(1, size.x);
        sizeY = Mathf.Max(1, size.y);
        sizeZ = Mathf.Max(1, size.z);

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var normals = new List<Vector3>();

        for (int x = 0; x < sizeX; x++)
            for (int y = 0; y < sizeY; y++)
                for (int z = 0; z < sizeZ; z++)
                {
                    AddCell(x, y, z, vertices, triangles, normals,
                        hideRightAt != null && x == sizeX - 1 && hideRightAt.Contains(z),
                        hideLeftAt != null && x == 0 && hideLeftAt.Contains(z),
                        hideForwardAt != null && z == sizeZ - 1 && hideForwardAt.Contains(x),
                        hideBackAt != null && z == 0 && hideBackAt.Contains(x));
                }

        Vector3 offset = new Vector3(0.5f, 0f, 0.5f);
        for (int i = 0; i < vertices.Count; i++)
            vertices[i] -= offset;

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.SetNormals(normals);
        mesh.RecalculateBounds();

        boxCollider.size = new Vector3(sizeX, sizeY, sizeZ);
        boxCollider.center = new Vector3(
            (sizeX * 0.5f) - 0.5f,
            sizeY * 0.5f,
            (sizeZ * 0.5f) - 0.5f
        );
    }

    // =========================================================
    // CELL
    // =========================================================
    void AddCell(int x, int y, int z,
        List<Vector3> v,
        List<int> t,
        List<Vector3> n,
        bool hideRight,
        bool hideLeft,
        bool hideForward,
        bool hideBack)
    {
        if (x == sizeX - 1 && !hideRight) AddFace_PosX(x, y, z, v, t, n);
        if (x == 0 && !hideLeft) AddFace_NegX(x, y, z, v, t, n);

        if (y == sizeY - 1) AddFace_PosY(x, y, z, v, t, n);
        if (y == 0) AddFace_NegY(x, y, z, v, t, n);

        if (z == sizeZ - 1 && !hideForward) AddFace_PosZ(x, y, z, v, t, n);
        if (z == 0 && !hideBack) AddFace_NegZ(x, y, z, v, t, n);
    }

    // =========================================================
    // FACES
    // =========================================================
    void AddFace_PosX(int x, int y, int z,
        List<Vector3> v, List<int> t, List<Vector3> n)
    {
        float X = x + 1;
        Vector3 a = new(X, y, z);
        Vector3 b = new(X, y + 1, z);
        Vector3 c = new(X, y + 1, z + 1);
        Vector3 d = new(X, y, z + 1);
        AddQuad(a, b, c, d, Vector3.right, v, t, n);
    }

    void AddFace_NegX(int x, int y, int z,
        List<Vector3> v, List<int> t, List<Vector3> n)
    {
        float X = x;
        Vector3 a = new(X, y, z + 1);
        Vector3 b = new(X, y + 1, z + 1);
        Vector3 c = new(X, y + 1, z);
        Vector3 d = new(X, y, z);
        AddQuad(a, b, c, d, Vector3.left, v, t, n);
    }

    void AddFace_PosY(int x, int y, int z,
        List<Vector3> v, List<int> t, List<Vector3> n)
    {
        float Y = y + 1;
        Vector3 a = new(x, Y, z);
        Vector3 b = new(x, Y, z + 1);
        Vector3 c = new(x + 1, Y, z + 1);
        Vector3 d = new(x + 1, Y, z);
        AddQuad(a, b, c, d, Vector3.up, v, t, n);
    }

    void AddFace_NegY(int x, int y, int z,
        List<Vector3> v, List<int> t, List<Vector3> n)
    {
        float Y = y;
        Vector3 a = new(x, Y, z + 1);
        Vector3 b = new(x, Y, z);
        Vector3 c = new(x + 1, Y, z);
        Vector3 d = new(x + 1, Y, z + 1);
        AddQuad(a, b, c, d, Vector3.down, v, t, n);
    }

    void AddFace_PosZ(int x, int y, int z,
        List<Vector3> v, List<int> t, List<Vector3> n)
    {
        float Z = z + 1;
        Vector3 a = new(x, y, Z);
        Vector3 b = new(x + 1, y, Z);
        Vector3 c = new(x + 1, y + 1, Z);
        Vector3 d = new(x, y + 1, Z);
        AddQuad(a, b, c, d, Vector3.forward, v, t, n);
    }

    void AddFace_NegZ(int x, int y, int z,
        List<Vector3> v, List<int> t, List<Vector3> n)
    {
        float Z = z;
        Vector3 a = new(x, y, Z);
        Vector3 b = new(x, y + 1, Z);
        Vector3 c = new(x + 1, y + 1, Z);
        Vector3 d = new(x + 1, y, Z);
        AddQuad(a, b, c, d, Vector3.back, v, t, n);
    }

    // =========================================================
    // QUAD
    // =========================================================
    void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 normal,
        List<Vector3> v, List<int> t, List<Vector3> n)
    {
        int start = v.Count;

        v.Add(a); v.Add(b); v.Add(c); v.Add(d);

        n.Add(normal); n.Add(normal); n.Add(normal); n.Add(normal);

        t.Add(start); t.Add(start + 1); t.Add(start + 2);
        t.Add(start); t.Add(start + 2); t.Add(start + 3);
    }
}