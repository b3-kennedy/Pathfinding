using UnityEngine;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

public class PathfindingSystem : MonoBehaviour
{
    public static PathfindingSystem Instance { get; private set; }

    [Header("References")]
    [SerializeField] private GridManager gridManager;

    // ── MULTI-PLAYER ────────────────────────────────────────────────────────
    [Header("Players")]
    [SerializeField] private Transform[] players;   // Assign all player Transforms here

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

    // ── PER-AGENT STATE ──────────────────────────────────────────────────────
    // Spawn position used for "closest player" assignment.
    private Vector3[] agentSpawnPositions;
    // Which player index each agent is currently targeting.
    private int[] assignedPlayerIndex;

    // ── PER-PLAYER FLOW FIELDS ────────────────────────────────────────────────
    // One integration field + flow field per player.
    private NativeArray<int>[] integrationFields;
    private NativeArray<float2>[] flowFields;
    private JobHandle[] handles;
    private bool[] jobPending;

    private float timer;
    private bool isRunning = false;

    static readonly int2[] Cardinals = new int2[]
    {
        new int2( 0,  1),
        new int2( 0, -1),
        new int2( 1,  0),
        new int2(-1,  0),
    };

    // =========================================================
    // LIFECYCLE
    // =========================================================
    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        int size = GridManager.width * GridManager.height;
        int playerCount = players.Length;

        integrationFields = new NativeArray<int>[playerCount];
        flowFields = new NativeArray<float2>[playerCount];
        handles = new JobHandle[playerCount];
        jobPending = new bool[playerCount];

        for (int p = 0; p < playerCount; p++)
        {
            integrationFields[p] = new NativeArray<int>(size, Allocator.Persistent);
            flowFields[p] = new NativeArray<float2>(size, Allocator.Persistent);
        }
    }

    void Start()
    {
        int count = agentParent.childCount;
        agents = new Transform[count];
        agentSpawnPositions = new Vector3[count];
        assignedPlayerIndex = new int[count];

        for (int i = 0; i < count; i++)
        {
            agents[i] = agentParent.GetChild(i);
            agents[i].name = "Agent " + i;
            agents[i].gameObject.SetActive(false);
            agentSpawnPositions[i] = agents[i].position;   // Record spawn
            assignedPlayerIndex[i] = 0;
        }
    }

    public void OnActivateAgent()
    {
        for (int i = 0; i < activeAgentCount && i < agents.Length; i++)
            agents[i].gameObject.SetActive(true);

        // Assign each agent to its closest player immediately on spawn.
        AssignAgentsToPlayers();
    }

    void Update()
    {
        if (!isRunning && Input.GetKeyDown(KeyCode.P))
        {
            isRunning = true;
            OnActivateAgent();
        }

        // Complete any finished jobs.
        for (int p = 0; p < players.Length; p++)
        {
            if (jobPending[p] && handles[p].IsCompleted)
            {
                handles[p].Complete();
                jobPending[p] = false;
            }
        }

        // Only move when no jobs are in flight (same as original).
        bool anyPending = false;
        for (int p = 0; p < players.Length; p++)
            if (jobPending[p]) { anyPending = true; break; }

        if (!anyPending)
            MoveAgents();

        timer += Time.deltaTime;
        if (timer >= recalcInterval)
        {
            timer = 0f;
            // Re-evaluate which player each zombie should target,
            // then rebuild all affected flow fields.
            AssignAgentsToPlayers();
            ScheduleAll();
        }
    }

    // =========================================================
    // ASSIGNMENT  —  each agent targets the player closest to
    //                its original SPAWN position.
    // =========================================================
    void AssignAgentsToPlayers()
    {
        if (players == null || players.Length == 0) return;

        for (int i = 0; i < activeAgentCount; i++)
        {
            if (agents[i] == null || !agents[i].gameObject.activeSelf) continue;

            float bestDist = float.MaxValue;
            int bestIndex = 0;

            for (int p = 0; p < players.Length; p++)
            {
                if (players[p] == null) continue;
                float dist = Vector3.SqrMagnitude(agentSpawnPositions[i] - players[p].position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIndex = p;
                }
            }

            assignedPlayerIndex[i] = bestIndex;
        }
    }

    // =========================================================
    // SCHEDULING  —  one job per player (only for players that
    //                have at least one zombie targeting them).
    // =========================================================
    void ScheduleAll()
    {
        // Determine which player indices are actually needed this frame.
        bool[] needed = new bool[players.Length];
        for (int i = 0; i < activeAgentCount; i++)
        {
            if (agents[i] != null && agents[i].gameObject.activeSelf)
                needed[assignedPlayerIndex[i]] = true;
        }

        for (int p = 0; p < players.Length; p++)
        {
            if (!needed[p]) continue;
            if (players[p] == null) continue;

            // Force-complete any still-running job for this player.
            if (jobPending[p])
            {
                handles[p].Complete();
                jobPending[p] = false;
            }

            int targetIndex = GetIndex(players[p].position);
            if (targetIndex < 0 || targetIndex >= integrationFields[p].Length) continue;

            var job = new FlowFieldJob
            {
                grid = gridManager.grids[0],
                width = GridManager.width,
                height = GridManager.height,
                targetIndex = targetIndex,
                integrationField = integrationFields[p],
                flowField = flowFields[p]
            };

            handles[p] = job.Schedule();
            jobPending[p] = true;
        }
    }

    // =========================================================
    // MOVEMENT  —  identical logic to original, but each agent
    //              reads from its assigned player's flow field.
    // =========================================================
    void MoveAgents()
    {
        for (int i = 0; i < activeAgentCount; i++)
        {
            Transform agent = agents[i];
            if (agent == null || !agent.gameObject.activeSelf) continue;

            int pi = assignedPlayerIndex[i];
            if (players[pi] == null) continue;

            Transform targetPlayer = players[pi];
            NativeArray<int> iField = integrationFields[pi];
            NativeArray<float2> fField = flowFields[pi];

            Vector2Int g = gridManager.WorldToGrid(agent.position);
            if (g.x < 0 || g.y < 0 || g.x >= GridManager.width || g.y >= GridManager.height) continue;

            int index = gridManager.GetIndex(g.x, g.y);
            if (index < 0 || index >= iField.Length) continue;
            if (iField[index] == int.MaxValue) continue;

            // ---- LINE OF SIGHT / FLOW DIRECTION ----
            Vector3 dirToTarget3D = targetPlayer.position - agent.position;
            float distToTarget = dirToTarget3D.magnitude;
            if (distToTarget < reachThreshold) continue;

            Vector2Int targetGrid = gridManager.WorldToGrid(targetPlayer.position);
            float2 flowDir;

            if (HasLineOfSight(g, targetGrid))
            {
                flowDir = new float2(dirToTarget3D.x, dirToTarget3D.z);
                float len = math.length(flowDir);
                if (len > 0.0001f) flowDir /= len;
            }
            else
            {
                flowDir = SampleFlowFieldBilinear(agent.position, pi);
            }

            if (math.lengthsq(flowDir) < 0.0001f) continue;

            // ---- AGENT SEPARATION ----
            float2 separation = float2.zero;
            for (int j = 0; j < activeAgentCount; j++)
            {
                if (j == i || agents[j] == null || !agents[j].gameObject.activeSelf) continue;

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
            int cx = g.x, cy = g.y;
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
                if (gridManager.grids[0][ni].walkable == 0)
                    wallForce += new float2(-Cardinals[w].x, -Cardinals[w].y);
            }

            // ---- COMBINE ----
            float2 move = flowDir + separation * separationWeight + wallForce * wallRepulsionWeight;
            float moveLen = math.length(move);
            if (moveLen > 0.0001f) move /= moveLen;

            // ---- DESTINATION VALIDATION ----
            Vector3 nextPos = agent.position + new Vector3(move.x, 0f, move.y) * moveSpeed * Time.deltaTime;
            Vector2Int nextG = gridManager.WorldToGrid(nextPos);
            bool canMove = true;

            if (nextG.x < 0 || nextG.y < 0 || nextG.x >= GridManager.width || nextG.y >= GridManager.height)
                canMove = false;
            else
            {
                int nextIndex = gridManager.GetIndex(nextG.x, nextG.y);
                if (gridManager.grids[0][nextIndex].walkable == 0) canMove = false;
            }

            if (!canMove) move = flowDir;

            agent.position += new Vector3(move.x, 0f, move.y) * moveSpeed * Time.deltaTime;
        }
    }

    // =========================================================
    // HELPERS
    // =========================================================
    bool HasLineOfSight(Vector2Int from, Vector2Int to)
    {
        int x0 = from.x, y0 = from.y;
        int x1 = to.x, y1 = to.y;
        int dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        int err = dx - dy;

        while (true)
        {
            int index = gridManager.GetIndex(x0, y0);
            if (index < 0 || index >= integrationFields[0].Length) return false;
            if (gridManager.grids[0][index].walkable == 0) return false;
            if (x0 == x1 && y0 == y1) break;

            int e2 = err * 2;
            if (e2 > -dy) { err -= dy; x0 += sx; }
            if (e2 < dx) { err += dx; y0 += sy; }
        }
        return true;
    }

    float2 SampleFlowFieldBilinear(Vector3 worldPos, int playerIndex)
    {
        Vector2Int g = gridManager.WorldToGrid(worldPos);

        float offsetX = GridManager.width * GridManager.cellSize * 0.5f;
        float offsetZ = GridManager.height * GridManager.cellSize * 0.5f;
        float cellCentreX = g.x * GridManager.cellSize - offsetX + GridManager.cellSize * 0.5f;
        float cellCentreZ = g.y * GridManager.cellSize - offsetZ + GridManager.cellSize * 0.5f;

        float tx = (worldPos.x - cellCentreX) / GridManager.cellSize + 0.5f;
        float tz = (worldPos.z - cellCentreZ) / GridManager.cellSize + 0.5f;

        int x0 = g.x;
        int z0 = g.y;
        int x1 = math.clamp(g.x + 1, 0, GridManager.width - 1);
        int z1 = math.clamp(g.y + 1, 0, GridManager.height - 1);

        float2 f00 = GetFlowAt(x0, z0, playerIndex);
        float2 f10 = GetFlowAt(x1, z0, playerIndex);
        float2 f01 = GetFlowAt(x0, z1, playerIndex);
        float2 f11 = GetFlowAt(x1, z1, playerIndex);

        float2 top = math.lerp(f00, f10, tx);
        float2 bottom = math.lerp(f01, f11, tx);
        float2 result = math.lerp(top, bottom, tz);

        float len = math.length(result);
        return len > 0.0001f ? result / len : float2.zero;
    }

    float2 GetFlowAt(int x, int y, int playerIndex)
    {
        int index = gridManager.GetIndex(x, y);
        if (index < 0 || index >= flowFields[playerIndex].Length) return float2.zero;
        if (integrationFields[playerIndex][index] == int.MaxValue) return float2.zero;
        return flowFields[playerIndex][index];
    }

    int GetIndex(Vector3 pos)
    {
        Vector2Int g = gridManager.WorldToGrid(pos);
        return gridManager.GetIndex(g.x, g.y);
    }

    public void CompleteJob()
    {
        for (int p = 0; p < players.Length; p++)
        {
            if (jobPending[p]) { handles[p].Complete(); jobPending[p] = false; }
        }
    }

    void OnDestroy()
    {
        for (int p = 0; p < players.Length; p++)
        {
            if (jobPending[p]) handles[p].Complete();
            if (integrationFields[p].IsCreated) integrationFields[p].Dispose();
            if (flowFields[p].IsCreated) flowFields[p].Dispose();
        }
    }

    // =========================================================
    // DEBUG GIZMOS  —  draws the flow field for player 0
    // =========================================================
    void OnDrawGizmos()
    {
        if (!isDebugMode) return;
        if (integrationFields == null || integrationFields.Length == 0) return;
        if (!integrationFields[0].IsCreated || !handles[0].IsCompleted) return;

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

            if (integrationFields[0][i] == int.MaxValue) Gizmos.color = Color.red;
            else if (flowFields[0][i].Equals(float2.zero) && gridManager.grids[0][i].walkable == 1) Gizmos.color = Color.magenta;
            else Gizmos.color = Color.green;

            Gizmos.DrawCube(pos, Vector3.one * GridManager.cellSize * 0.4f);
        }
    }
}