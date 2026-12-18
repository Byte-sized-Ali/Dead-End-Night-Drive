using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Endless road that follows the car.
///
/// SMOOTH MODE (default): every chunk is a generated mesh. Turns and hills blend in and out gradually,
/// so the road has smooth ramps and curves with no blocky joints. It has a cement/asphalt texture,
/// expansion joints, worn white edge lines, a dashed white centre line, gravel shoulders, a gentle
/// edge slope and a forest floor that is built together with the road (so trees only ever grow
/// on ground that belongs to a finished road chunk).
///
/// OLD MODE: untick "Use Smooth Road" to go back to your block prefabs (Chunk Prefabs).
///
/// Chunks are named "Chunk_Road" so HorrorWorld decorates them like before.
/// </summary>
public class RoadSpawner : MonoBehaviour
{
    [Header("Mode")]
    [Tooltip("Generated smooth road. Untick to use your old block prefabs below.")]
    public bool useSmoothRoad = true;
    [Tooltip("Only used when 'Use Smooth Road' is off.")]
    public RoadChunk[] chunkPrefabs;

    [Header("Follow the car")]
    public Transform car;             // the object the road follows
    public float spawnAhead = 150f;   // keep this much road in front of the car
    public float deleteBehind = 80f;  // delete chunks farther behind than this

    [Header("Smooth road: shape")]
    public float roadWidth = 8f;
    public float shoulderWidth = 1.2f;
    [Tooltip("Gentle slope from the shoulder down to the forest floor.")]
    public float edgeSlopeWidth = 1.2f;
    [Tooltip("How far the forest floor sits below the road surface.")]
    public float edgeSlopeDepth = 0.5f;
    [Tooltip("How far the forest floor reaches from the road edge (metres).")]
    public float forestReach = 30f;
    public float chunkLength = 24f;
    public float stepLength = 1.5f;
    [Tooltip("Largest bend per chunk, in degrees.")]
    public float maxTurnDegrees = 40f;
    [Range(0f, 1f)] public float turnChance = 0.55f;
    [Tooltip("Steepest hill in degrees.")]
    public float maxSlopeDegrees = 7f;
    [Range(0f, 1f)] public float slopeChance = 0.5f;
    [Tooltip("How far the road may climb or sink from the start height before it turns back.")]
    public float maxAltitude = 30f;
    [Tooltip("First chunks are flat and straight so the car starts on an easy runway.")]
    public int straightStartChunks = 3;
    [Tooltip("Start the road under the car, a bit behind it, pointing the way the car faces.")]
    public bool alignToCar = true;
    public float startBehindCar = 20f;
    [Tooltip("0 = different road every time.")]
    public int seed = 0;

    [Header("Smooth road: look")]
    public Color roadColor = new Color(0.30f, 0.30f, 0.31f);
    public Color lineColor = new Color(0.9f, 0.9f, 0.85f);
    public Color shoulderColor = new Color(0.16f, 0.145f, 0.12f);
    public Color floorColor = new Color(0.05f, 0.055f, 0.04f);
    [Tooltip("Length of one painted centre dash (metres).")]
    public float dashLength = 3f;
    [Tooltip("Distance from the start of one dash to the start of the next (metres).")]
    public float dashPeriod = 9f;
    [Range(0f, 1f)] public float roadSmoothness = 0.3f;

    private List<RoadChunk> chunks = new List<RoadChunk>();
    private Vector3 nextPos;          // where the next chunk will be placed
    private Quaternion nextRot;       // old mode only

    float nextYaw, nextPitch, phase, baseY, generatedRoadDistance;
    int chunkIndex;
    System.Random rng;
    Material roadMat, shoulderMat, floorMat;
    GameObject forkRoot, leftForkBranch;
    Transform leftForkExit, rightForkExit;
    const float forkBranchLength = 64f;
    const float forkAngleDegrees = 34f;

    void Start()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random();

        // first chunk goes where this spawner object sits
        nextPos = transform.position;
        nextRot = transform.rotation;

        if (useSmoothRoad)
        {
            BuildMaterials();
            AlignStart();
        }
    }

    void Update()
    {
        if (car == null) return;
        if (!useSmoothRoad && (chunkPrefabs == null || chunkPrefabs.Length == 0)) return;

        // add chunks until there is enough road ahead of the car
        int safety = 0; // stops Unity freezing if something goes wrong
        while ((chunks.Count == 0 ||
                Vector3.Distance(car.position, nextPos) < spawnAhead) && safety < 20)
        {
            if (useSmoothRoad) SpawnSmoothChunk();
            else SpawnPrefabChunk();
            safety++;
        }

        // delete the oldest chunk once it is far behind the car
        if (chunks.Count > 0 && Vector3.Distance(car.position, chunks[0].exit.position) > deleteBehind)
        {
            RemoveChunk(chunks[0]);
            chunks.RemoveAt(0);
        }
    }

    /// <summary>
    /// Keeps the normal generated road running straight and adds one optional left branch.
    /// The straight route remains the existing procedural road; the branch is only the SAFE choice.
    /// </summary>
    public bool TryCreateChoiceFork(Transform vehicle, float minAhead, float maxAhead,
                                    out Transform forkFrame, out Transform leftExit, out Transform rightExit)
    {
        forkFrame = null;
        leftExit = null;
        rightExit = null;
        if (vehicle == null || !useSmoothRoad || chunks.Count == 0) return false;

        int selectedIndex = -1;
        float selectedScore = float.MaxValue;
        float target = minAhead + Mathf.Min(8f, (maxAhead - minAhead) * 0.25f);
        for (int i = 0; i < chunks.Count; i++)
        {
            RoadChunk chunk = chunks[i];
            if (chunk == null || chunk.exit == null) continue;
            Vector3 offset = chunk.exit.position - vehicle.position;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance < minAhead || distance > maxAhead || distance < 0.01f) continue;
            if (Vector3.Dot(offset / distance, vehicle.forward) < 0.35f) continue;
            float score = Mathf.Abs(distance - target);
            if (score < selectedScore) { selectedScore = score; selectedIndex = i; }
        }
        if (selectedIndex < 0) return false;

        Transform roadEnd = chunks[selectedIndex].exit;
        // Deliberately do not use the Chunk_Road prefix: HorrorWorld should keep decorating
        // the actual generated straight road normally, not sample the wide fork meshes as road.
        forkRoot = new GameObject("Safe_Left_Road_Visual");
        forkRoot.transform.SetPositionAndRotation(roadEnd.position, roadEnd.rotation);
        leftForkBranch = BuildForkBranch("Safe_Left_Branch", -1);
        leftForkBranch.SetActive(true);
        forkFrame = forkRoot.transform;
        leftExit = leftForkExit;
        rightExit = roadEnd;
        return true;
    }

    /// <summary>Selects the optional left spur or the normal generated straight road.</summary>
    public void CommitChoiceFork(bool chooseSafeLeft)
    {
        if (leftForkBranch != null) leftForkBranch.SetActive(chooseSafeLeft);
    }

    /// <summary>Projects a position onto the road and returns its monotonically increasing distance.</summary>
    public bool TryFindRoadDistance(Vector3 near, Vector3 forwardHint, out float distanceAlong,
                                    out Vector3 roadPoint, out Vector3 roadForward)
    {
        distanceAlong = 0f;
        roadPoint = Vector3.zero;
        roadForward = Vector3.zero;
        float bestDistance = float.PositiveInfinity;
        Vector3 flatHint = forwardHint;
        flatHint.y = 0f;
        if (flatHint.sqrMagnitude > 0.001f) flatHint.Normalize();

        foreach (RoadChunk chunk in chunks)
        {
            if (chunk == null || chunk.generatedCenterline == null || chunk.generatedDistanceAlong == null ||
                chunk.generatedCenterline.Length < 2 || chunk.generatedDistanceAlong.Length < 2) continue;
            Vector3[] points = chunk.generatedCenterline;
            float[] distances = chunk.generatedDistanceAlong;
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector3 a = points[i], b = points[i + 1];
                Vector3 tangent = b - a;
                tangent.y = 0f;
                if (tangent.sqrMagnitude < 0.0001f) continue;
                tangent.Normalize();
                if (flatHint.sqrMagnitude > 0.001f && Vector3.Dot(tangent, flatHint) < -0.2f) continue;

                Vector2 flatA = new Vector2(a.x, a.z), flatB = new Vector2(b.x, b.z);
                Vector2 flatNear = new Vector2(near.x, near.z), delta = flatB - flatA;
                float t = delta.sqrMagnitude > 0.0001f
                    ? Mathf.Clamp01(Vector2.Dot(flatNear - flatA, delta) / delta.sqrMagnitude) : 0f;
                Vector3 candidate = Vector3.Lerp(a, b, t);
                float sqrDistance = new Vector2(candidate.x - near.x, candidate.z - near.z).sqrMagnitude;
                if (sqrDistance >= bestDistance) continue;
                bestDistance = sqrDistance;
                roadPoint = candidate;
                roadForward = tangent;
                distanceAlong = Mathf.Lerp(distances[i], distances[i + 1], t);
            }
        }
        return !float.IsPositiveInfinity(bestDistance);
    }

    /// <summary>Gets a point on the road at an absolute forward distance from the run start.</summary>
    public bool TryGetRoadPoseAtDistance(float distanceAlong, out Vector3 roadPoint, out Vector3 roadForward)
    {
        roadPoint = Vector3.zero;
        roadForward = Vector3.zero;
        foreach (RoadChunk chunk in chunks)
        {
            if (chunk == null || chunk.generatedCenterline == null || chunk.generatedDistanceAlong == null ||
                chunk.generatedCenterline.Length < 2 || chunk.generatedDistanceAlong.Length < 2) continue;
            Vector3[] points = chunk.generatedCenterline;
            float[] distances = chunk.generatedDistanceAlong;
            if (distanceAlong < distances[0] - 0.01f || distanceAlong > distances[distances.Length - 1] + 0.01f)
                continue;
            for (int i = 0; i < distances.Length - 1; i++)
            {
                if (distanceAlong > distances[i + 1] + 0.01f) continue;
                float span = distances[i + 1] - distances[i];
                float t = span > 0.0001f ? Mathf.Clamp01((distanceAlong - distances[i]) / span) : 0f;
                roadPoint = Vector3.Lerp(points[i], points[i + 1], t);
                roadForward = points[i + 1] - points[i];
                roadForward.y = 0f;
                if (roadForward.sqrMagnitude > 0.0001f) roadForward.Normalize();
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds the closest point and forward direction on the live generated road.</summary>
    public bool TryGetRoadPose(Vector3 near, Vector3 forwardHint, out Vector3 roadPoint, out Vector3 roadForward)
    {
        roadPoint = Vector3.zero;
        roadForward = Vector3.zero;
        float bestDistance = float.PositiveInfinity;
        Vector3 flatHint = forwardHint;
        flatHint.y = 0f;
        if (flatHint.sqrMagnitude > 0.001f) flatHint.Normalize();

        foreach (RoadChunk chunk in chunks)
        {
            if (chunk == null || chunk.generatedCenterline == null || chunk.generatedCenterline.Length < 2)
                continue;
            Vector3[] points = chunk.generatedCenterline;
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector3 a = points[i];
                Vector3 b = points[i + 1];
                Vector3 segment = b - a;
                Vector3 flatSegment = segment;
                flatSegment.y = 0f;
                if (flatSegment.sqrMagnitude < 0.0001f) continue;
                Vector3 tangent = flatSegment.normalized;
                if (flatHint.sqrMagnitude > 0.001f && Vector3.Dot(tangent, flatHint) < -0.2f) continue;

                Vector2 flatA = new Vector2(a.x, a.z);
                Vector2 flatB = new Vector2(b.x, b.z);
                Vector2 flatNear = new Vector2(near.x, near.z);
                Vector2 flatDelta = flatB - flatA;
                float t = flatDelta.sqrMagnitude > 0.0001f
                    ? Mathf.Clamp01(Vector2.Dot(flatNear - flatA, flatDelta) / flatDelta.sqrMagnitude)
                    : 0f;
                Vector3 candidate = Vector3.Lerp(a, b, t);
                float distance = (new Vector2(candidate.x - near.x, candidate.z - near.z)).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                roadPoint = candidate;
                roadForward = tangent;
            }
        }
        return !float.IsPositiveInfinity(bestDistance);
    }

    GameObject BuildForkBranch(string branchName, int side)
    {
        float angle = forkAngleDegrees * Mathf.Deg2Rad;
        Vector3 axis = new Vector3(side * Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        Vector3 across = new Vector3(Mathf.Cos(angle), 0f, -side * Mathf.Sin(angle));
        // Make the SAFE branch peel off the left edge of the existing road. The straight branch
        // starts at the original road exit, so the player's current road remains uninterrupted.
        Vector3 branchOffset = side < 0
            ? Vector3.left * (roadWidth * 0.5f) + Vector3.forward * 12f
            : Vector3.zero;
        int steps = Mathf.Max(8, Mathf.CeilToInt(forkBranchLength / Mathf.Max(0.5f, stepLength)));
        int count = steps + 1;
        var centres = new Vector3[count];
        var rights = new Vector3[count];
        var distances = new float[count];
        for (int i = 0; i < count; i++)
        {
            float distance = forkBranchLength * i / steps;
            centres[i] = branchOffset + axis * distance;
            rights[i] = across;
            distances[i] = distance;
        }

        float half = roadWidth * 0.5f;
        const float drop = 0.04f;
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var roadTriangles = new List<int>();
        var shoulderTriangles = new List<int>();
        float v0 = phase / Mathf.Max(1f, dashPeriod);
        AddStrip(vertices, uvs, roadTriangles, centres, rights, distances,
            -half, 0f, half, 0f, 0f, 1f, 1f / Mathf.Max(1f, dashPeriod), v0);
        AddStrip(vertices, uvs, shoulderTriangles, centres, rights, distances,
            -(half + shoulderWidth), -drop, -half, 0f,
            -(half + shoulderWidth) * 0.5f, -half * 0.5f, 0.5f, 0f);
        AddStrip(vertices, uvs, shoulderTriangles, centres, rights, distances,
            half, 0f, half + shoulderWidth, -drop,
            half * 0.5f, (half + shoulderWidth) * 0.5f, 0.5f, 0f);

        var roadMesh = new Mesh { name = branchName + " Road Mesh" };
        roadMesh.SetVertices(vertices);
        roadMesh.SetUVs(0, uvs);
        roadMesh.subMeshCount = 2;
        roadMesh.SetTriangles(roadTriangles, 0);
        roadMesh.SetTriangles(shoulderTriangles, 1);
        roadMesh.RecalculateNormals();
        roadMesh.RecalculateBounds();

        float slope = edgeSlopeWidth;
        float depth = edgeSlopeDepth;
        var skirtV = new List<Vector3>();
        var skirtUv = new List<Vector2>();
        var skirtT = new List<int>();
        AddStrip(skirtV, skirtUv, skirtT, centres, rights, distances,
            -(half + shoulderWidth + slope), -drop - depth,
            -(half + shoulderWidth), -drop,
            -(half + shoulderWidth + slope) * 0.5f,
            -(half + shoulderWidth) * 0.5f, 0.5f, 0f);
        AddStrip(skirtV, skirtUv, skirtT, centres, rights, distances,
            half + shoulderWidth, -drop,
            half + shoulderWidth + slope, -drop - depth,
            (half + shoulderWidth) * 0.5f,
            (half + shoulderWidth + slope) * 0.5f, 0.5f, 0f);
        var skirtMesh = new Mesh { name = branchName + " Embankment Mesh" };
        skirtMesh.SetVertices(skirtV);
        skirtMesh.SetUVs(0, skirtUv);
        skirtMesh.SetTriangles(skirtT, 0);
        skirtMesh.RecalculateNormals();
        skirtMesh.RecalculateBounds();

        float xIn = half + shoulderWidth + slope * 0.5f;
        float xFar = half + shoulderWidth + forestReach;
        var reach = new float[count];
        for (int i = 0; i < count; i++) reach[i] = xFar;
        var floorV = new List<Vector3>();
        var floorUv = new List<Vector2>();
        var floorT = new List<int>();
        // A little below the existing road's floor ribbon prevents coplanar flicker where the
        // left spur overlaps the original approach road.
        float floorY = -drop - depth + 0.03f;
        AddFloorStrip(floorV, floorUv, floorT, centres, rights, distances, reach, xIn, floorY, false);
        AddFloorStrip(floorV, floorUv, floorT, centres, rights, distances, reach, xIn, floorY, true);
        var floorMesh = new Mesh { name = branchName + " Forest Floor Mesh" };
        floorMesh.SetVertices(floorV);
        floorMesh.SetUVs(0, floorUv);
        floorMesh.SetTriangles(floorT, 0);
        floorMesh.RecalculateNormals();
        floorMesh.RecalculateBounds();

        GameObject branch = new GameObject(branchName);
        branch.transform.SetParent(forkRoot.transform, false);
        branch.AddComponent<MeshFilter>().sharedMesh = roadMesh;
        MeshRenderer renderer = branch.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { roadMat, shoulderMat };
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        branch.AddComponent<MeshCollider>().sharedMesh = roadMesh;

        GameObject embankment = new GameObject("Embankment");
        embankment.transform.SetParent(branch.transform, false);
        embankment.AddComponent<MeshFilter>().sharedMesh = skirtMesh;
        MeshRenderer embankmentRenderer = embankment.AddComponent<MeshRenderer>();
        embankmentRenderer.sharedMaterial = shoulderMat;
        embankmentRenderer.shadowCastingMode = ShadowCastingMode.Off;
        embankment.AddComponent<MeshCollider>().sharedMesh = skirtMesh;

        GameObject forest = new GameObject("ForestFloor");
        forest.transform.SetParent(branch.transform, false);
        forest.AddComponent<MeshFilter>().sharedMesh = floorMesh;
        MeshRenderer forestRenderer = forest.AddComponent<MeshRenderer>();
        forestRenderer.sharedMaterial = floorMat;
        forestRenderer.shadowCastingMode = ShadowCastingMode.Off;
        forest.AddComponent<MeshCollider>().sharedMesh = floorMesh;

        GameObject exit = new GameObject("Exit");
        exit.transform.SetParent(forkRoot.transform, false);
        exit.transform.localPosition = branchOffset + axis * forkBranchLength;
        exit.transform.localRotation = Quaternion.Euler(0f, side * forkAngleDegrees, 0f);
        if (side < 0) leftForkExit = exit.transform;
        else rightForkExit = exit.transform;
        return branch;
    }

    // ------------------------------------------------------------------ old prefab mode
    void SpawnPrefabChunk()
    {
        // pick a random chunk type
        RoadChunk prefab = chunkPrefabs[Random.Range(0, chunkPrefabs.Length)];
        RoadChunk chunk = Instantiate(prefab, nextPos, nextRot);
        chunks.Add(chunk);

        // the next chunk starts at this chunk's Exit
        nextPos = chunk.exit.position;
        nextRot = chunk.exit.rotation;
    }

    void RemoveChunk(RoadChunk c)
    {
        if (c == null) return;
        if (useSmoothRoad)
        {
            foreach (MeshFilter mf in c.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
        }
        Destroy(c.gameObject);
    }

    // ------------------------------------------------------------------ smooth road
    void AlignStart()
    {
        nextPitch = 0f;
        nextYaw = transform.eulerAngles.y;
        nextPos = transform.position;

        if (alignToCar && car != null)
        {
            Vector3 f = car.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.01f) f = transform.forward;
            f.y = 0f;
            f.Normalize();
            nextYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;

            Vector3 centre = car.position;
            float minY = car.position.y;
            Bounds b;
            if (TryGetBounds(car, out b)) { centre = b.center; minY = b.min.y; }
            nextPos = new Vector3(centre.x, minY - 0.02f, centre.z) - f * startBehindCar;
        }
        baseY = nextPos.y;
    }

    void SpawnSmoothChunk()
    {
        float yawTotal = 0f;
        float p0 = nextPitch;
        float p1 = nextPitch;

        if (chunkIndex >= straightStartChunks)
        {
            if (rng.NextDouble() < turnChance)
            {
                float mag = Mathf.Lerp(12f, Mathf.Max(12f, maxTurnDegrees), (float)rng.NextDouble());
                yawTotal = rng.NextDouble() < 0.5 ? -mag : mag;
            }
            if (rng.NextDouble() < slopeChance)
                p1 = Mathf.Lerp(-maxSlopeDegrees, maxSlopeDegrees, (float)rng.NextDouble());

            // keep the hills inside a sane height band
            float alt = nextPos.y - baseY;
            if (alt > maxAltitude && p1 > 0f) p1 = -p1;
            else if (alt < -maxAltitude && p1 < 0f) p1 = -p1;
        }
        else
        {
            p1 = 0f;
        }

        chunkIndex++;
        BuildChunk(yawTotal, p0, p1);
    }

    static float Smooth(float t)
    {
        return t * t * (3f - 2f * t);   // starts and ends with zero rate of change => no kinks at joints
    }

    void BuildChunk(float yawTotal, float p0, float p1)
    {
        int steps = Mathf.Max(4, Mathf.RoundToInt(chunkLength / Mathf.Max(0.5f, stepLength)));
        float ds = chunkLength / steps;
        int n = steps + 1;

        // centre line (local space, chunk starts at the origin heading along +Z)
        var P = new Vector3[n];
        var R = new Vector3[n];
        var S = new float[n];
        var Y = new float[n];   // heading in radians (+ = turning right)
        for (int i = 0; i < n; i++)
        {
            float k = Smooth((float)i / steps);
            float yaw = yawTotal * k * Mathf.Deg2Rad;
            Y[i] = yaw;
            R[i] = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
            S[i] = i * ds;
            if (i > 0)
            {
                float km = Smooth((i - 0.5f) / steps);
                float ym = yawTotal * km * Mathf.Deg2Rad;
                float pm = Mathf.Lerp(p0, p1, km) * Mathf.Deg2Rad;
                Vector3 dm = new Vector3(Mathf.Sin(ym) * Mathf.Cos(pm), Mathf.Sin(pm), Mathf.Cos(ym) * Mathf.Cos(pm));
                P[i] = P[i - 1] + dm * ds;
            }
        }

        float hw = roadWidth * 0.5f;
        float sw = shoulderWidth;
        float eb = edgeSlopeWidth;
        float ed = edgeSlopeDepth;
        const float drop = 0.04f;

        // main mesh: submesh 0 = road surface, submesh 1 = shoulders
        var V = new List<Vector3>();
        var UV = new List<Vector2>();
        var roadT = new List<int>();
        var shoulderT = new List<int>();
        float v0 = phase / dashPeriod;
        AddStrip(V, UV, roadT, P, R, S, -hw, 0f, hw, 0f, 0f, 1f, 1f / dashPeriod, v0);
        AddStrip(V, UV, shoulderT, P, R, S, -(hw + sw), -drop, -hw, 0f, -(hw + sw) * 0.5f, -hw * 0.5f, 0.5f, 0f);
        AddStrip(V, UV, shoulderT, P, R, S, hw, 0f, hw + sw, -drop, hw * 0.5f, (hw + sw) * 0.5f, 0.5f, 0f);

        var mesh = new Mesh { name = "RoadChunkMesh" };
        if (V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(V);
        mesh.SetUVs(0, UV);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(roadT, 0);
        mesh.SetTriangles(shoulderT, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        // edge slope: leads gently down from the shoulder to the forest floor
        var V2 = new List<Vector3>();
        var UV2 = new List<Vector2>();
        var T2 = new List<int>();
        AddStrip(V2, UV2, T2, P, R, S, -(hw + sw + eb), -drop - ed, -(hw + sw), -drop, -(hw + sw + eb) * 0.5f, -(hw + sw) * 0.5f, 0.5f, 0f);
        AddStrip(V2, UV2, T2, P, R, S, hw + sw, -drop, hw + sw + eb, -drop - ed, (hw + sw) * 0.5f, (hw + sw + eb) * 0.5f, 0.5f, 0f);

        var skirt = new Mesh { name = "RoadEdgeSlopeMesh" };
        skirt.SetVertices(V2);
        skirt.SetUVs(0, UV2);
        skirt.SetTriangles(T2, 0);
        skirt.RecalculateNormals();
        skirt.RecalculateBounds();

        // forest floor: a ribbon on each side that follows the road height exactly.
        // On the inside of a bend it gets narrower so it never folds over itself.
        float xIn = hw + sw + eb * 0.5f;
        float xFar = hw + sw + forestReach;
        var reachR = new float[n];
        var reachL = new float[n];
        for (int i = 0; i < n; i++)
        {
            int i0 = Mathf.Max(0, i - 1), i1 = Mathf.Min(n - 1, i + 1);
            float kappa = (Y[i1] - Y[i0]) / (S[i1] - S[i0]);          // radians per metre
            float lim = Mathf.Abs(kappa) > 1e-4f ? 0.7f / Mathf.Abs(kappa) : float.MaxValue;
            float inner = Mathf.Clamp(lim, xIn + 1f, xFar);
            reachR[i] = kappa > 0f ? inner : xFar;
            reachL[i] = kappa < 0f ? inner : xFar;
        }
        float floorY = -drop - ed + 0.03f;

        var V3 = new List<Vector3>();
        var UV3 = new List<Vector2>();
        var T3 = new List<int>();
        AddFloorStrip(V3, UV3, T3, P, R, S, reachR, xIn, floorY, false);
        AddFloorStrip(V3, UV3, T3, P, R, S, reachL, xIn, floorY, true);

        var floor = new Mesh { name = "RoadForestFloorMesh" };
        if (V3.Count > 65000) floor.indexFormat = IndexFormat.UInt32;
        floor.SetVertices(V3);
        floor.SetUVs(0, UV3);
        floor.SetTriangles(T3, 0);
        floor.RecalculateNormals();
        floor.RecalculateBounds();

        // game objects
        Vector3 startPos = nextPos;
        float startYaw = nextYaw;

        var go = new GameObject("Chunk_Road");
        go.transform.SetPositionAndRotation(startPos, Quaternion.Euler(0f, startYaw, 0f));
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { roadMat, shoulderMat };
        mr.shadowCastingMode = ShadowCastingMode.Off;
        go.AddComponent<MeshCollider>().sharedMesh = mesh;

        var sk = new GameObject("Embankment");
        sk.transform.SetParent(go.transform, false);
        sk.AddComponent<MeshFilter>().sharedMesh = skirt;
        var smr = sk.AddComponent<MeshRenderer>();
        smr.sharedMaterial = shoulderMat;
        smr.shadowCastingMode = ShadowCastingMode.Off;
        sk.AddComponent<MeshCollider>().sharedMesh = skirt;

        var fl = new GameObject("ForestFloor");   // HorrorWorld looks for this exact name
        fl.transform.SetParent(go.transform, false);
        fl.AddComponent<MeshFilter>().sharedMesh = floor;
        var fmr = fl.AddComponent<MeshRenderer>();
        fmr.sharedMaterial = floorMat;
        fmr.shadowCastingMode = ShadowCastingMode.Off;
        fl.AddComponent<MeshCollider>().sharedMesh = floor;

        var ex = new GameObject("Exit");
        ex.transform.SetParent(go.transform, false);
        ex.transform.localPosition = P[steps];
        ex.transform.localRotation = Quaternion.Euler(-p1, yawTotal, 0f);

        RoadChunk rc = go.AddComponent<RoadChunk>();
        rc.exit = ex.transform;
        rc.generatedStartDistance = generatedRoadDistance;
        rc.generatedCenterline = new Vector3[P.Length];
        rc.generatedDistanceAlong = new float[P.Length];
        for (int i = 0; i < P.Length; i++)
        {
            rc.generatedCenterline[i] = go.transform.TransformPoint(P[i]);
            if (i > 0)
                rc.generatedDistanceAlong[i] = rc.generatedDistanceAlong[i - 1] +
                    Vector3.Distance(rc.generatedCenterline[i - 1], rc.generatedCenterline[i]);
        }
        for (int i = 0; i < rc.generatedDistanceAlong.Length; i++)
            rc.generatedDistanceAlong[i] += generatedRoadDistance;
        generatedRoadDistance = rc.generatedDistanceAlong[rc.generatedDistanceAlong.Length - 1];
        chunks.Add(rc);

        // the next chunk continues exactly where this one ends
        nextPos = go.transform.TransformPoint(P[steps]);
        nextYaw = Mathf.Repeat(startYaw + yawTotal, 360f);
        nextPitch = p1;
        phase = Mathf.Repeat(phase + chunkLength, dashPeriod);
    }

    // Adds one ribbon along the road between two sideways offsets (A = lower x, B = higher x).
    static void AddStrip(List<Vector3> V, List<Vector2> UV, List<int> T, Vector3[] P, Vector3[] R, float[] S,
                         float xA, float yA, float xB, float yB, float uA, float uB, float vScale, float vOffset)
    {
        int start = V.Count;
        for (int i = 0; i < P.Length; i++)
        {
            float vv = vOffset + S[i] * vScale;
            V.Add(P[i] + R[i] * xA + Vector3.up * yA);
            UV.Add(new Vector2(uA, vv));
            V.Add(P[i] + R[i] * xB + Vector3.up * yB);
            UV.Add(new Vector2(uB, vv));
        }
        for (int i = 0; i < P.Length - 1; i++)
        {
            int a = start + i * 2;
            T.Add(a); T.Add(a + 2); T.Add(a + 1);
            T.Add(a + 1); T.Add(a + 2); T.Add(a + 3);
        }
    }

    // Flat forest floor ribbon whose outer edge can change from section to section.
    static void AddFloorStrip(List<Vector3> V, List<Vector2> UV, List<int> T, Vector3[] P, Vector3[] R, float[] S,
                              float[] xOut, float xIn, float y, bool left)
    {
        const float uvScale = 0.25f;   // one texture tile = 4 m
        int start = V.Count;
        for (int i = 0; i < P.Length; i++)
        {
            float xa = left ? -xOut[i] : xIn;    // A = lower x
            float xb = left ? -xIn : xOut[i];    // B = higher x
            float vv = S[i] * uvScale;
            V.Add(P[i] + R[i] * xa + Vector3.up * y);
            UV.Add(new Vector2(xa * uvScale, vv));
            V.Add(P[i] + R[i] * xb + Vector3.up * y);
            UV.Add(new Vector2(xb * uvScale, vv));
        }
        for (int i = 0; i < P.Length - 1; i++)
        {
            int a = start + i * 2;
            T.Add(a); T.Add(a + 2); T.Add(a + 1);
            T.Add(a + 1); T.Add(a + 2); T.Add(a + 3);
        }
    }

    // ------------------------------------------------------------------ textures and materials
    void BuildMaterials()
    {
        Texture2D roadTex = BuildRoadTexture();
        Texture2D gravelTex = BuildNoiseTexture(shoulderColor, 99);
        Texture2D floorTex = BuildNoiseTexture(floorColor, 7);

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        roadMat = MakeMat(sh, roadTex, roadSmoothness);
        shoulderMat = MakeMat(sh, gravelTex, 0.08f);
        floorMat = MakeMat(sh, floorTex, 0.05f);
    }

    static Material MakeMat(Shader sh, Texture2D tex, float smooth)
    {
        var m = new Material(sh);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        return m;
    }

    // One texture tile = one dash period of road, full road width.
    Texture2D BuildRoadTexture()
    {
        const int W = 512, H = 512;
        var r = new System.Random(4242);
        var coarse = new TileNoise(6, 6, r);
        var medium = new TileNoise(24, 24, r);
        var fine = new TileNoise(96, 96, r);
        var px = new Color32[W * H];

        const float edgeIn = 0.30f, edgeOut = 0.45f;   // edge line position, metres from the road edge
        const float halfDash = 0.08f;                  // centre dash is 16 cm wide

        for (int y = 0; y < H; y++)
        {
            float v = (y + 0.5f) / H;
            float vM = v * dashPeriod;
            float jd = Mathf.Min(Mathf.Abs(vM), Mathf.Min(Mathf.Abs(vM - dashPeriod * 0.5f), Mathf.Abs(vM - dashPeriod)));

            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W;
                float uM = u * roadWidth;

                float n1 = coarse.Get(u, v);
                float n2 = medium.Get(u, v);
                float n3 = fine.Get(u, v);
                float shade = 0.80f + 0.30f * n1 + 0.15f * (n2 - 0.5f) + ((float)r.NextDouble() - 0.5f) * 0.10f;

                // slightly darker wheel tracks in both lanes
                float tracks = 0f;
                for (int lane = 0; lane < 2; lane++)
                {
                    float centre = roadWidth * (lane == 0 ? 0.25f : 0.75f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float d = uM - (centre + side * 0.85f);
                        tracks += Mathf.Exp(-(d * d) / 0.125f);
                    }
                }
                shade *= 1f - 0.12f * Mathf.Min(1f, tracks);

                // thin cement expansion joints across the road
                if (jd < 0.012f) shade *= 0.55f;

                Color c = roadColor * shade;
                c.a = 1f;

                bool edge = (uM > edgeIn && uM < edgeOut) || (uM > roadWidth - edgeOut && uM < roadWidth - edgeIn);
                bool dash = Mathf.Abs(uM - roadWidth * 0.5f) < halfDash && vM < dashLength;
                if ((edge || dash) && n3 > 0.2f)   // n3 gives worn, chipped paint
                {
                    c = Color.Lerp(c, lineColor * (0.85f + 0.15f * n2), 0.92f);
                    c.a = 1f;
                }
                px[y * W + x] = c;
            }
        }

        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true, false);
        tex.name = "GeneratedRoad";
        tex.SetPixels32(px);
        tex.wrapModeU = TextureWrapMode.Clamp;
        tex.wrapModeV = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 8;
        tex.Apply(true);
        return tex;
    }

    // Tileable speckled texture (gravel shoulders, forest floor).
    Texture2D BuildNoiseTexture(Color tint, int seedValue)
    {
        const int S = 128;
        var r = new System.Random(seedValue);
        var big = new TileNoise(8, 8, r);
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S;
                float v = (y + 0.5f) / S;
                float s = 0.6f + 0.5f * big.Get(u, v) + ((float)r.NextDouble() - 0.5f) * 0.45f;
                Color c = tint * s;
                c.a = 1f;
                px[y * S + x] = c;
            }
        }
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, true, false);
        tex.name = "GeneratedNoise";
        tex.SetPixels32(px);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 4;
        tex.Apply(true);
        return tex;
    }

    // Smooth random noise that tiles seamlessly (so the texture has no visible seam).
    class TileNoise
    {
        readonly float[,] g;
        readonly int w, h;

        public TileNoise(int w, int h, System.Random r)
        {
            this.w = w;
            this.h = h;
            g = new float[w, h];
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                    g[x, y] = (float)r.NextDouble();
        }

        public float Get(float u, float v)
        {
            float fx = u * w, fy = v * h;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            int xa = Wrap(x0, w), xb = Wrap(x0 + 1, w), ya = Wrap(y0, h), yb = Wrap(y0 + 1, h);
            float a = Mathf.Lerp(g[xa, ya], g[xb, ya], tx);
            float b = Mathf.Lerp(g[xa, yb], g[xb, yb], tx);
            return Mathf.Lerp(a, b, ty);
        }

        static int Wrap(int i, int m)
        {
            i %= m;
            return i < 0 ? i + m : i;
        }
    }

    static bool TryGetBounds(Transform t, out Bounds b)
    {
        b = default(Bounds);
        bool has = false;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
        {
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        return has;
    }
}
