using UnityEngine;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

public class PathfindingSystem : MonoBehaviour
{
    public static PathfindingSystem Instance { get; private set; }
    
    [Header("References")]
    [SerializeField] private GridManager gridManager;
    [SerializeField] private Transform target;

    [Header("Agents")]
    private Transform[] agents;
    [SerializeField] private Transform agentParent;
    [SerializeField] private int activeAgentCount;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 3f;
    [SerializeField] private float reachThreshold = 0.2f;

    [Header("Separation")]
    [SerializeField] private float separationRadius = 1.2f;
    [SerializeField] private float separationWeight = 2f;
    [SerializeField] private float wallRepulsionWeight = 3f;

    [Header("Recalc")]
    [SerializeField] private float recalcInterval = 1f;

    [SerializeField] private bool isDebugMode = false;

    private float timer;
    private JobHandle handle;
    private bool jobPending;

    private NativeArray<int> integrationField;
    private NativeArray<float2> flowField;

    private bool isRunning = false;

    static readonly int2[] Cardinals = new int2[]
    {
        new int2( 0,  1),
        new int2( 0, -1),
        new int2( 1,  0),
        new int2(-1,  0),
    };

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        int size = GridManager.width * GridManager.height;
        integrationField = new NativeArray<int>(size, Allocator.Persistent);
        flowField = new NativeArray<float2>(size, Allocator.Persistent);
    }

    void Start()
    {
        agents = new Transform[agentParent.childCount];
        for(int i = 0; i < agentParent.childCount; i++)
        {
            agents[i] = agentParent.GetChild(i);
            agents[i].name = "Agent " + i;
            agents[i].gameObject.SetActive(false);
        }

        //OnActivateAgent();
    }

    public void OnActivateAgent()
    {
        for (int i = 0; i < activeAgentCount && i < agents.Length; i++)
        {
            agents[i].gameObject.SetActive(true);
        }
    }
    

    void Update()
    {
        if (!isRunning && Input.GetKeyDown(KeyCode.P))
        {
            isRunning = true;
            OnActivateAgent();
        }

        if (jobPending && handle.IsCompleted)
        {
            handle.Complete();
            jobPending = false;
        }

        if (!jobPending)
            MoveAgents();

        timer += Time.deltaTime;

        if (timer >= recalcInterval)
        {
            timer = 0f;
            Schedule();
        }
    }

    void Schedule()
    {
        if (jobPending)
        {
            handle.Complete();
            jobPending = false;
        }

        int targetIndex = GetIndex(target.position);

        if (targetIndex < 0 || targetIndex >= integrationField.Length)
            return;

        var job = new FlowFieldJob
        {
            grid = gridManager.grid,
            width = GridManager.width,
            height = GridManager.height,
            targetIndex = targetIndex,
            integrationField = integrationField,
            flowField = flowField
        };

        handle = job.Schedule();
        jobPending = true;
    }

    void MoveAgents()
    {
        Vector2Int targetGrid = gridManager.WorldToGrid(target.position);

        for (int i = 0; i < activeAgentCount; i++)
        {
            Transform agent = agents[i];
            if (agent.gameObject.activeSelf == false) continue;

            Vector2Int g = gridManager.WorldToGrid(agent.position);
            if (g.x < 0 || g.y < 0 || g.x >= GridManager.width || g.y >= GridManager.height)
                continue;

            int index = gridManager.GetIndex(g.x, g.y);
            if (index < 0 || index >= integrationField.Length)
                continue;

            if (integrationField[index] == int.MaxValue)
                continue;

            // ---- LINE OF SIGHT / FLOW DIRECTION ----
            Vector3 dirToTarget3D = target.position - agent.position;
            float distToTarget = dirToTarget3D.magnitude;

            if (distToTarget < reachThreshold)
                continue;

            float2 flowDir;

            if (HasLineOfSight(g, targetGrid))
            {
                // Clear path — walk straight to target
                flowDir = new float2(dirToTarget3D.x, dirToTarget3D.z);
                float len = math.length(flowDir);
                if (len > 0.0001f) flowDir /= len;
            }
            else
            {
                // Blocked — use bilinear sampled flow field
                flowDir = SampleFlowFieldBilinear(agent.position);
            }

            if (math.lengthsq(flowDir) < 0.0001f)
                continue;

            // ---- AGENT SEPARATION ----
            float2 separation = float2.zero;
            for (int j = 0; j < activeAgentCount; j++)
            {
                if (j == i) continue;
                if (agents[j].gameObject.activeSelf == false) continue;

                float dx = agent.position.x - agents[j].position.x;
                float dz = agent.position.z - agents[j].position.z;
                float distSq = dx * dx + dz * dz;

                if (distSq < separationRadius * separationRadius && distSq > 0.0001f)
                {
                    float dist = math.sqrt(distSq);
                    float push = 1f - (dist / separationRadius);
                    separation += new float2(dx, dz) / dist * push;
                }
            }

            // ---- WALL REPULSION ----
            float2 wallForce = float2.zero;
            int cx = g.x;
            int cy = g.y;

            for (int w = 0; w < 4; w++)
            {
                int nx = cx + Cardinals[w].x;
                int ny = cy + Cardinals[w].y;

                if (nx < 0 || ny < 0 || nx >= GridManager.width || ny >= GridManager.height)
                {
                    wallForce += new float2(-Cardinals[w].x, -Cardinals[w].y);
                    continue;
                }

                int ni = gridManager.GetIndex(nx, ny);
                if (gridManager.grid[ni].walkable == 0)
                    wallForce += new float2(-Cardinals[w].x, -Cardinals[w].y);
            }

            // ---- COMBINE ----
            float2 move = flowDir + separation * separationWeight + wallForce * wallRepulsionWeight;
            float moveLen = math.length(move);
            if (moveLen > 0.0001f)
                move /= moveLen;

            // ---- DESTINATION VALIDATION ----
            Vector3 nextPos = agent.position + new Vector3(move.x, 0f, move.y) * moveSpeed * Time.deltaTime;
            Vector2Int nextG = gridManager.WorldToGrid(nextPos);
            bool canMove = true;

            if (nextG.x < 0 || nextG.y < 0 || nextG.x >= GridManager.width || nextG.y >= GridManager.height)
            {
                canMove = false;
            }
            else
            {
                int nextIndex = gridManager.GetIndex(nextG.x, nextG.y);
                if (gridManager.grid[nextIndex].walkable == 0)
                    canMove = false;
            }

            if (!canMove)
                move = flowDir;

            agent.position += new Vector3(move.x, 0f, move.y) * moveSpeed * Time.deltaTime;
        }
    }

    bool HasLineOfSight(Vector2Int from, Vector2Int to)
    {
        int x0 = from.x, y0 = from.y;
        int x1 = to.x, y1 = to.y;

        int dx = Mathf.Abs(x1 - x0);
        int dy = Mathf.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int err = dx - dy;

        while (true)
        {
            int index = gridManager.GetIndex(x0, y0);
            if (index < 0 || index >= integrationField.Length) return false;
            if (gridManager.grid[index].walkable == 0) return false;

            if (x0 == x1 && y0 == y1) break;

            int e2 = err * 2;
            if (e2 > -dy) { err -= dy; x0 += sx; }
            if (e2 < dx) { err += dx; y0 += sy; }
        }

        return true;
    }

    // =========================================================
    // BILINEAR FLOW FIELD SAMPLING
    // Blends between the 4 surrounding cell vectors based on the
    // agent's exact sub-cell position, smoothing out the grid-snapping feel
    // =========================================================
    float2 SampleFlowFieldBilinear(Vector3 worldPos)
    {
        Vector2Int g = gridManager.WorldToGrid(worldPos);

        float offsetX = GridManager.width * GridManager.cellSize * 0.5f;
        float offsetZ = GridManager.height * GridManager.cellSize * 0.5f;

        // World position of current cell centre
        float cellCentreX = g.x * GridManager.cellSize - offsetX + GridManager.cellSize * 0.5f;
        float cellCentreZ = g.y * GridManager.cellSize - offsetZ + GridManager.cellSize * 0.5f;

        // How far through the cell the agent is, remapped to 0-1
        float tx = (worldPos.x - cellCentreX) / GridManager.cellSize + 0.5f;
        float tz = (worldPos.z - cellCentreZ) / GridManager.cellSize + 0.5f;

        // 4 surrounding cell coordinates
        int x0 = g.x;
        int z0 = g.y;
        int x1 = math.clamp(g.x + 1, 0, GridManager.width - 1);
        int z1 = math.clamp(g.y + 1, 0, GridManager.height - 1);

        float2 f00 = GetFlowAt(x0, z0);
        float2 f10 = GetFlowAt(x1, z0);
        float2 f01 = GetFlowAt(x0, z1);
        float2 f11 = GetFlowAt(x1, z1);

        // Bilinear blend
        float2 top = math.lerp(f00, f10, tx);
        float2 bottom = math.lerp(f01, f11, tx);
        float2 result = math.lerp(top, bottom, tz);

        float len = math.length(result);
        return len > 0.0001f ? result / len : float2.zero;
    }

    float2 GetFlowAt(int x, int y)
    {
        int index = gridManager.GetIndex(x, y);
        if (index < 0 || index >= flowField.Length) return float2.zero;
        if (integrationField[index] == int.MaxValue) return float2.zero;
        return flowField[index];
    }

    public void CompleteJob()
    {
        if (jobPending)
        {
            handle.Complete();
            jobPending = false;
        }
    }

    // =========================================================
    // HELPERS
    // =========================================================
    int GetIndex(Vector3 pos)
    {
        Vector2Int g = gridManager.WorldToGrid(pos);
        return gridManager.GetIndex(g.x, g.y);
    }
    

    void OnDestroy()
    {
        if (jobPending) handle.Complete();
        if (integrationField.IsCreated) integrationField.Dispose();
        if (flowField.IsCreated) flowField.Dispose();
    }

    void OnDrawGizmos()
    {
        if (!isDebugMode) return;

        if (!integrationField.IsCreated || !handle.IsCompleted) return;

        int size = GridManager.width * GridManager.height;
        for (int i = 0; i < size; i++)
        {
            int x = i % GridManager.width;
            int y = i / GridManager.width;

            float offsetX = GridManager.width * GridManager.cellSize * 0.5f;
            float offsetZ = GridManager.height * GridManager.cellSize * 0.5f;

            Vector3 pos = new Vector3(
                x * GridManager.cellSize - offsetX + GridManager.cellSize * 0.5f,
                0.1f,
                y * GridManager.cellSize - offsetZ + GridManager.cellSize * 0.5f
            );

            if (integrationField[i] == int.MaxValue)
                Gizmos.color = Color.red;
            else if (flowField[i].Equals(float2.zero) && gridManager.grid[i].walkable == 1)
                Gizmos.color = Color.magenta;
            else
                Gizmos.color = Color.green;

            Gizmos.DrawCube(pos, Vector3.one * GridManager.cellSize * 0.4f);
        }
    }
}