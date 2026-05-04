using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

[BurstCompile]
public struct FlowFieldJob : IJob
{
    [ReadOnly] public NativeArray<GridCell> grid;

    public int width;
    public int height;
    public int targetIndex;

    // OUTPUT
    public NativeArray<int>    integrationField;
    public NativeArray<float2> flowField;
    // 8 neighbours: N, S, E, W, NE, NW, SE, SW
    // Cardinal = 10, diagonal = 14 (approx sqrt(2) * 10)
    static readonly int2[] Dirs = new int2[]
    {
        new int2( 0,  1),
        new int2( 0, -1),
        new int2( 1,  0),
        new int2(-1,  0),
        new int2( 1,  1),
        new int2(-1,  1),
        new int2( 1, -1),
        new int2(-1, -1),
    };

    static readonly int[] DirCosts = new int[] { 10, 10, 10, 10, 14, 14, 14, 14 };

    public void Execute()
    {
        int size = width * height;

        // ---- INTEGRATION FIELD ----
        for (int i = 0; i < size; i++)
            integrationField[i] = int.MaxValue;

        NativeArray<int>  queue   = new NativeArray<int>(size * 8, Allocator.Temp);
        NativeArray<byte> settled = new NativeArray<byte>(size,    Allocator.Temp);

        int head = 0, tail = 0;

        integrationField[targetIndex] = 0;
        queue[tail++]                 = targetIndex;

        while (head < tail)
        {
            int current = queue[head++];

            if (settled[current] == 1)
                continue;

            settled[current] = 1;

            int currentCost = integrationField[current];
            int cx          = current % width;
            int cy          = current / width;

            for (int d = 0; d < 8; d++)
            {
                int nx = cx + Dirs[d].x;
                int ny = cy + Dirs[d].y;

                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    continue;

                int neighbour = nx + ny * width;

                if (settled[neighbour] == 1)
                    continue;

                if (grid[neighbour].walkable == 0)
                    continue;

                // Block diagonal moves that cut through wall corners
                if (d >= 4)
                {
                    int cardinalA = (cx + Dirs[d].x) + cy * width;
                    int cardinalB = cx + (cy + Dirs[d].y) * width;

                    if (grid[cardinalA].walkable == 0 || grid[cardinalB].walkable == 0)
                        continue;
                }

                int newCost = currentCost + math.max(1, (int)(grid[neighbour].cost * DirCosts[d]));

                if (newCost < integrationField[neighbour])
                {
                    integrationField[neighbour] = newCost;
                    queue[tail++] = neighbour;
                }
            }
        }

        queue.Dispose();
        settled.Dispose();

        // ---- FLOW FIELD ----
        for (int i = 0; i < size; i++)
        {
            if (grid[i].walkable == 0)
            {
                flowField[i] = float2.zero;
                continue;
            }

            int    cx       = i % width;
            int    cy       = i / width;
            int    bestCost = integrationField[i];
            float2 bestDir  = float2.zero;

            for (int d = 0; d < 8; d++)
            {
                int nx = cx + Dirs[d].x;
                int ny = cy + Dirs[d].y;

                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    continue;

                int neighbour = nx + ny * width;

                // Same corner check here — don't assign a diagonal flow direction
                // if either adjacent cardinal is a wall. This is what causes agents
                // to get a diagonal vector pointing into a corner and getting stuck.
                if (d >= 4)
                {
                    int cardinalA = (cx + Dirs[d].x) + cy * width;
                    int cardinalB = cx + (cy + Dirs[d].y) * width;

                    if (grid[cardinalA].walkable == 0 || grid[cardinalB].walkable == 0)
                        continue;
                }

                if (integrationField[neighbour] < bestCost)
                {
                    bestCost = integrationField[neighbour];
                    bestDir  = new float2(Dirs[d].x, Dirs[d].y);
                }
            }

            float len = math.length(bestDir);
            flowField[i] = len > 0f ? bestDir / len : float2.zero;
        }
    }
}