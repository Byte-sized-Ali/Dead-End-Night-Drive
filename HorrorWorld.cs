using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Turns the procedural road into a foggy, moonlit horror forest road:
/// tall dark pines and bare trunks, ferns hugging the road edge, rocks, ground that follows the
/// road, street lamps (some broken, some flickering) and car headlights.
///
/// HOW TO USE: add this script to ONE empty GameObject in the scene (for example "HorrorWorld").
/// It watches for road chunks (objects whose name starts with "Chunk_") and decorates every new
/// chunk. Everything it builds for a chunk is removed again when the road spawner deletes the chunk.
/// No art assets are needed: everything is generated from code.
///
/// After replacing an older version of this script, right-click the "Horror World (Script)" header
/// in the Inspector and choose Reset, so the new default values are used.
/// </summary>
public class HorrorWorld : MonoBehaviour
{
    // ------------------------------------------------------------------ settings
    [Header("Target (the car)")]
    [Tooltip("Leave empty to find the car by name below (falls back to the main camera).")]
    public Transform target;
    public string carObjectName = "2019 VW Golf MK7 GTI";

    [Header("Night and fog")]
    public bool applyNight = true;
    public Color fogColor = new Color(0.06f, 0.085f, 0.12f);
    [Range(0f, 0.2f)] public float fogDensity = 0.022f;
    public Color moonColor = new Color(0.45f, 0.6f, 1f);
    [Range(0f, 3f)] public float moonIntensity = 0.5f;
    public Vector3 moonRotation = new Vector3(38f, -30f, 0f);
    [Tooltip("Ambient light from above (sky). Raise these three if the night is too dark.")]
    public Color ambientSky = new Color(0.07f, 0.09f, 0.15f);
    public Color ambientEquator = new Color(0.045f, 0.06f, 0.095f);
    public Color ambientGround = new Color(0.02f, 0.025f, 0.03f);

    [Header("Post processing")]
    public bool applyPostProcessing = true;
    [Tooltip("Overall brightness. Raise it if the picture is too dark, lower it if too bright.")]
    [Range(-2f, 3f)] public float postExposure = 0.6f;
    [Range(0f, 1f)] public float vignette = 0.4f;
    [Range(0f, 1f)] public float filmGrain = 0.25f;
    [Range(0f, 1f)] public float chromaticAberration = 0.1f;

    [Header("Ground mist (drifting fog)")]
    [Tooltip("Soft fog banks that drift low over the road and forest floor around the car.")]
    public bool groundMist = true;
    [Tooltip("0 = barely there, 1 = thick.")]
    [Range(0f, 1f)] public float mistAmount = 0.6f;
    public Color mistColor = new Color(0.5f, 0.6f, 0.75f);
    [Tooltip("Fog puff size. Each puff is about twice this wide and much lower than wide, like a drifting fog bank.")]
    public float mistPuffSize = 9f;
    [Tooltip("Puffs fade away within this distance of the camera, so you never see a blob up close.")]
    public float mistNearFade = 6f;
    [Tooltip("How thick the mist layer is, in metres.")]
    public float mistHeight = 2.5f;

    [Header("Ground")]
    [Tooltip("Dark forest floor that is built under every road chunk and follows the road height.")]
    public bool createGround = true;
    public Color groundColor = new Color(0.045f, 0.05f, 0.04f);
    [Tooltip("How far the ground sits below the road surface (metres).")]
    public float groundDepthBelowRoad = 0.25f;
    [Tooltip("How far the ground reaches beyond the props.")]
    public float groundExtraMargin = 6f;

    [Header("Road chunks")]
    [Tooltip("Road pieces are found by this name prefix (Chunk_Left(Clone), Chunk_Up(Clone), ...).")]
    public string chunkNamePrefix = "Chunk_";
    public float scanInterval = 0.3f;
    public int maxChunksPerScan = 2;

    [Header("Forest")]
    public int worldSeed = 1234;
    [Tooltip("How many random spots are tried per 100 square metres. More = denser forest.")]
    public float attemptsPer100Sqm = 5f;
    public int maxAttemptsPerChunk = 1500;
    [Tooltip("How far outside the chunk bounds props may appear.")]
    public float sideMargin = 26f;
    [Tooltip("Trees stay at least this far from the road. Ferns and rocks may come closer.")]
    public float minRoadDistance = 3.2f;
    [Tooltip("Ferns and rocks start this far from the road edge.")]
    public float undergrowthMinRoadDistance = 0.8f;
    [Tooltip("Props stop this far from the road.")]
    public float maxRoadDistance = 26f;
    [Tooltip("Minimum gap between two props (metres).")]
    public float propSpacing = 2f;
    [Tooltip("Share of trees among the props that are far enough from the road.")]
    [Range(0f, 1f)] public float treeShare = 0.6f;
    [Range(0f, 1f)] public float rockShare = 0.07f;
    public Vector2 treeScale = new Vector2(0.85f, 1.3f);
    public Vector2 undergrowthScale = new Vector2(0.8f, 1.5f);
    public Vector2 rockScale = new Vector2(0.6f, 1.6f);
    public bool treeColliders = true;
    [Tooltip("Optional. If you add your own prefabs here they are used instead of the generated ones.")]
    public GameObject[] treePrefabs;
    public GameObject[] undergrowthPrefabs;
    public GameObject[] rockPrefabs;
    [Tooltip("Tick this once you have assigned your own prefabs: any kind without prefabs is then not spawned at all (no more clay-looking generated props).")]
    public bool onlyUsePrefabs = false;

    [Header("Street lamps")]
    public GameObject[] lampPrefabs;
    public int lampAttemptsPerChunk = 60;
    public int maxLampsPerChunk = 2;
    public float lampSpacing = 32f;
    [Tooltip("How far from the road edge the lamp pole stands.")]
    public float lampSideOffset = 1.6f;
    [Tooltip("Lamp must be at least this far from the road surface...")]
    public float lampMinRoadDistance = 0.9f;
    [Tooltip("...and at most this far.")]
    public float lampMaxRoadDistance = 3.5f;
    [Tooltip("Widest road (metres from centre to edge) the lamp search will handle.")]
    public float lampSearchWidth = 14f;
    public float lampHeight = 5.5f;
    [Range(0f, 1f)] public float brokenLampChance = 0.2f;
    [Range(0f, 1f)] public float flickerLampChance = 0.35f;
    public Color lampColor = new Color(1f, 0.72f, 0.4f);
    public float lampIntensity = 40f;
    public float lampRange = 20f;
    public float bulbEmission = 3f;
    [Tooltip("Only the nearest lamps get a real light. Keeps the game fast (important for VR).")]
    public int maxActiveLampLights = 4;

    [Header("Car headlights")]
    [Tooltip("Turn this off if your car already has working headlights.")]
    public bool addHeadlights = true;
    [Tooltip("Tick this if the lights shine out of the BACK of the car.")]
    public bool flipHeadlights = false;
    public float headlightIntensity = 350f;
    public float headlightRange = 60f;
    public float headlightAngle = 70f;

    // ------------------------------------------------------------------ internals
    class Entry
    {
        public Transform chunk;
        public GameObject container;
        public Vector3 pos;
        public readonly List<Vector2Int> cells = new List<Vector2Int>();
    }

    enum Kind { Tree, Undergrowth, Rock }

    const int IgnoreRaycastLayer = 2;                 // props live here so our own queries skip them
    const int QueryMask = ~(1 << IgnoreRaycastLayer);
    const string PropsPrefix = "_HorrorProps";
    const float ArmLength = 1.6f;
    const float RayLength = 200f;

    Shader shader;
    Material treeMat, undergrowthMat, rockMat, lampMat, bulbOnMat, bulbOffMat, groundMat;
    Mesh[] treeMeshes, undergrowthMeshes, rockMeshes;
    Mesh lampPoleMesh, bulbMesh, unitQuad;

    readonly List<Entry> entries = new List<Entry>();
    readonly HashSet<EntityId> seen = new HashSet<EntityId>();
    readonly HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
    readonly List<LampFlicker> lamps = new List<LampFlicker>();
    readonly Collider[] overlapBuffer = new Collider[128];

    float nextScan, nextLampUpdate, startTime;
    int processedThisScan, logged;
    bool warnedNoChunks;
    ParticleSystem mist;
    Transform mistTf;
    Camera mistCam;
    ParticleSystem.Particle[] mistBuffer;

    // ------------------------------------------------------------------ unity events
    void Start()
    {
        startTime = Time.time;
        ResolveTarget();
        BuildMaterials();
        BuildMeshes();
        if (applyNight) ApplyNight();
        if (applyPostProcessing) ApplyPostProcessing();
        if (addHeadlights) AddHeadlights();
        if (groundMist) CreateMist();
        Debug.Log("[HorrorWorld] Ready. Looking for road chunks named '" + chunkNamePrefix + "...'");
    }

    void Update()
    {
        if (target == null) ResolveTarget();

        if (Time.time >= nextScan)
        {
            nextScan = Time.time + scanInterval;
            ScanChunks();
        }
        if (Time.time >= nextLampUpdate)
        {
            nextLampUpdate = Time.time + 0.4f;
            UpdateLampLights();
        }

        PlaceMist();

        if (!warnedNoChunks && Time.time - startTime > 4f && seen.Count == 0)
        {
            warnedNoChunks = true;
            Debug.LogWarning("[HorrorWorld] No objects named '" + chunkNamePrefix + "*' found yet. " +
                             "Check the 'Chunk Name Prefix' field matches your road pieces.");
        }
    }

    /// <summary>
    /// Removes already-generated roadside props from the straight route and left branch of a
    /// newly-created fork. Props placed beside the old road can overlap the new left branch.
    /// </summary>
    public int ClearPropsAlongFork(Transform fork, float length, float angleDegrees, float halfWidth, float margin)
    {
        if (fork == null) return 0;
        int cleared = 0;
        float angle = angleDegrees * Mathf.Deg2Rad;
        float corridor = halfWidth + Mathf.Max(0f, margin);

        foreach (Entry entry in entries)
        {
            if (entry.container == null || !entry.container.activeInHierarchy) continue;
            Transform parent = entry.container.transform;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform prop = parent.GetChild(i);
                if (!prop.gameObject.activeSelf) continue;
                Vector3 p = fork.InverseTransformPoint(prop.position);
                bool overlapsRoad = false;
                for (int branch = 0; branch < 2; branch++)
                {
                    float signedAngle = branch == 0 ? 0f : -angle;
                    Vector3 axis = new Vector3(Mathf.Sin(signedAngle), 0f, Mathf.Cos(signedAngle));
                    Vector3 across = new Vector3(Mathf.Cos(signedAngle), 0f, -Mathf.Sin(signedAngle));
                    Vector3 branchOffset = branch == 0
                        ? Vector3.zero
                        : Vector3.left * halfWidth + Vector3.forward * 12f;
                    Vector3 relative = p - branchOffset;
                    float along = Vector3.Dot(relative, axis);
                    float lateral = Mathf.Abs(Vector3.Dot(relative, across));
                    if (along >= -1f && along <= length && lateral <= corridor)
                    {
                        overlapsRoad = true;
                        break;
                    }
                }
                if (overlapsRoad)
                {
                    float cellSize = Mathf.Max(0.5f, propSpacing);
                    Vector2Int cell = new Vector2Int(
                        Mathf.FloorToInt(prop.position.x / cellSize),
                        Mathf.FloorToInt(prop.position.z / cellSize));
                    entry.cells.Remove(cell);
                    occupied.Remove(cell);
                    LampFlicker lamp = prop.GetComponentInChildren<LampFlicker>(true);
                    if (lamp != null) lamps.Remove(lamp);
                    prop.gameObject.SetActive(false);
                    cleared++;
                }
            }
        }
        if (cleared > 0) Debug.Log("[HorrorWorld] Cleared " + cleared + " environment props from the fork driving lanes.");
        return cleared;
    }

    // ------------------------------------------------------------------ setup
    void ResolveTarget()
    {
        if (target != null) return;
        GameObject car = GameObject.Find(carObjectName);
        if (car != null) target = car.transform;
        else if (Camera.main != null) target = Camera.main.transform;
    }

    void BuildMaterials()
    {
        shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        treeMat = MakeMat(new Color(0.09f, 0.085f, 0.08f), 0.08f, 0f, true, Color.black);
        undergrowthMat = MakeMat(new Color(0.045f, 0.075f, 0.04f), 0.1f, 0f, true, Color.black);
        rockMat = MakeMat(new Color(0.09f, 0.095f, 0.1f), 0.2f, 0f, true, Color.black);
        lampMat = MakeMat(new Color(0.05f, 0.05f, 0.055f), 0.5f, 0.8f, true, Color.black);
        bulbOnMat = MakeMat(lampColor, 0.2f, 0f, false, lampColor * bulbEmission);
        bulbOffMat = MakeMat(new Color(0.06f, 0.06f, 0.06f), 0.4f, 0f, false, Color.black);
        groundMat = MakeMat(groundColor, 0.05f, 0f, false, Color.black);
    }

    Material MakeMat(Color c, float smooth, float metal, bool doubleSided, Color emission)
    {
        var m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (doubleSided && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        if (emission.maxColorComponent > 0.001f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
        }
        m.enableInstancing = true;
        return m;
    }

    void BuildMeshes()
    {
        var rng = new System.Random(worldSeed);

        treeMeshes = new Mesh[7];
        for (int i = 0; i < treeMeshes.Length; i++) treeMeshes[i] = BuildTreeMesh(rng, i >= 3);   // 3 bare, 4 pines

        undergrowthMeshes = new Mesh[7];
        for (int i = 0; i < undergrowthMeshes.Length; i++)
            undergrowthMeshes[i] = i < 5 ? BuildFernMesh(rng) : BuildBushMesh(rng);

        rockMeshes = new Mesh[3];
        for (int i = 0; i < rockMeshes.Length; i++) rockMeshes[i] = BuildRockMesh(rng);

        lampPoleMesh = BuildLampPoleMesh();
        unitQuad = BuildQuad(1f);

        var mb = new MeshBuilder();
        mb.AddBlob(Vector3.zero, new Vector3(0.16f, 0.12f, 0.16f), 10, 6, null, 0f);
        bulbMesh = mb.ToMesh("LampBulb");
    }

    // ------------------------------------------------------------------ night, fog, post processing
    void ApplyNight()
    {
        Light sun = RenderSettings.sun;
        if (sun == null)
        {
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) { sun = l; break; }
            }
        }
        if (sun != null)
        {
            sun.color = moonColor;
            sun.intensity = moonIntensity;
            sun.transform.rotation = Quaternion.Euler(moonRotation);
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
        }

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSky;
        RenderSettings.ambientEquatorColor = ambientEquator;
        RenderSettings.ambientGroundColor = ambientGround;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = fogDensity;

        Camera cam = GetCamera();
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = fogColor;
        }
    }

    void ApplyPostProcessing()
    {
        Camera cam = GetCamera();
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }

        Volume vol = null;
        foreach (Volume v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (v.isGlobal) { vol = v; break; }
        }
        if (vol == null)
        {
            var go = new GameObject("HorrorVolume");
            vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        }
        vol.weight = 1f;

        VolumeProfile profile = vol.profile;   // runtime copy, your asset is not changed

        Vignette vg;
        if (!profile.TryGet(out vg)) vg = profile.Add<Vignette>(true);
        vg.active = true;
        vg.intensity.Override(vignette);
        vg.smoothness.Override(0.55f);
        vg.color.Override(Color.black);

        ColorAdjustments ca;
        if (!profile.TryGet(out ca)) ca = profile.Add<ColorAdjustments>(true);
        ca.active = true;
        ca.postExposure.Override(postExposure);
        ca.saturation.Override(-25f);
        ca.contrast.Override(15f);
        ca.colorFilter.Override(new Color(0.78f, 0.9f, 1f));

        Bloom bl;
        if (!profile.TryGet(out bl)) bl = profile.Add<Bloom>(true);
        bl.active = true;
        bl.threshold.Override(0.9f);
        bl.intensity.Override(0.8f);
        bl.scatter.Override(0.7f);

        FilmGrain fg;
        if (!profile.TryGet(out fg)) fg = profile.Add<FilmGrain>(true);
        fg.active = filmGrain > 0.001f;
        fg.intensity.Override(filmGrain);
        fg.response.Override(0.8f);

        ChromaticAberration cab;
        if (!profile.TryGet(out cab)) cab = profile.Add<ChromaticAberration>(true);
        cab.active = chromaticAberration > 0.001f;
        cab.intensity.Override(chromaticAberration);
    }

    void AddHeadlights()
    {
        if (target == null) return;
        Bounds b;
        if (!TryGetBounds(target, out b)) return;

        Vector3 lc = target.InverseTransformPoint(b.center);
        float halfLen = ExtentAlong(b, target.forward);
        float halfWid = ExtentAlong(b, target.right);
        float y = target.InverseTransformPoint(new Vector3(b.center.x, b.min.y + 0.7f, b.center.z)).y;
        float dirSign = flipHeadlights ? -1f : 1f;

        for (int side = -1; side <= 1; side += 2)
        {
            var go = new GameObject(side < 0 ? "Headlight_L" : "Headlight_R");
            go.transform.SetParent(target, false);
            go.transform.localPosition = new Vector3(lc.x + side * halfWid * 0.6f, y, lc.z + dirSign * halfLen * 0.95f);
            go.transform.localRotation = Quaternion.Euler(3f, flipHeadlights ? 180f : 0f, 0f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = new Color(1f, 0.95f, 0.85f);
            l.intensity = headlightIntensity;
            l.range = headlightRange;
            l.spotAngle = headlightAngle;
            l.innerSpotAngle = headlightAngle * 0.45f;
            l.shadows = LightShadows.None;
        }
    }

    // ------------------------------------------------------------------ camera and fog elements
    Camera GetCamera()
    {
        if (Camera.main != null) return Camera.main;
        foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (c.enabled && c.gameObject.activeInHierarchy) return c;
        }
        return null;
    }

    // Soft drifting fog puffs that surround the car and stay behind in the world as it drives on.
    void CreateMist()
    {
        var go = new GameObject("GroundMist");
        mistTf = go.transform;
        PlaceMist();

        mist = go.AddComponent<ParticleSystem>();
        mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = mist.main;
        main.loop = true;
        main.playOnAwake = false;
        main.prewarm = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1500;
        main.startLifetime = new ParticleSystem.MinMaxCurve(18f, 26f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);

        // wide, low fog banks instead of round blobs (no rotation, so they stay level)
        float wide = mistPuffSize * 2f;
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(wide * 0.7f, wide * 1.3f);
        main.startSizeY = new ParticleSystem.MinMaxCurve(wide * 0.25f, wide * 0.45f);
        main.startSizeZ = new ParticleSystem.MinMaxCurve(1f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f);
        main.startColor = new Color(mistColor.r, mistColor.g, mistColor.b, MistBaseAlpha());

        var emission = mist.emission;
        emission.rateOverTime = Mathf.Lerp(20f, 70f, mistAmount);

        var shape = mist.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(90f, mistHeight, 110f);

        // fade each puff in and out so nothing pops
        var colorLife = mist.colorOverLifetime;
        colorLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        colorLife.color = grad;

        // each puff picks one of four different cloud shapes from the texture
        var sheet = mist.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = 2;
        sheet.numTilesY = 2;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 1f);
        sheet.cycleCount = 1;

        var noise = mist.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.08f;
        noise.scrollSpeed = 0.1f;

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;
        Shader ps = Shader.Find("Sprites/Default");
        if (ps == null) ps = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var mat = new Material(ps);
        mat.mainTexture = BuildPuffTexture();
        pr.sharedMaterial = mat;

        mist.Play();
    }

    float MistBaseAlpha()
    {
        return Mathf.Lerp(0.02f, 0.12f, mistAmount);
    }

    // Fade out puffs that are close to the camera so you never see a soft blob up close.
    void LateUpdate()
    {
        if (mist == null) return;
        if (mistCam == null) mistCam = GetCamera();
        if (mistCam == null) return;

        int max = mist.main.maxParticles;
        if (mistBuffer == null || mistBuffer.Length != max) mistBuffer = new ParticleSystem.Particle[max];
        int n = mist.GetParticles(mistBuffer);
        Vector3 cp = mistCam.transform.position;
        float baseA = MistBaseAlpha();
        for (int i = 0; i < n; i++)
        {
            float d = Vector3.Distance(mistBuffer[i].position, cp);
            float k = Mathf.SmoothStep(0f, 1f, (d - mistNearFade) / 14f);
            mistBuffer[i].startColor = new Color(mistColor.r, mistColor.g, mistColor.b, baseA * k);
        }
        mist.SetParticles(mistBuffer, n);
    }

    void PlaceMist()
    {
        if (mistTf == null || target == null) return;
        Vector3 f = target.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        f.Normalize();
        mistTf.position = target.position + f * 60f + Vector3.up * (mistHeight * 0.4f);
        mistTf.rotation = Quaternion.LookRotation(f, Vector3.up);
    }

    // 2x2 atlas of four different irregular cloud wisps (cloudy noise, soft at the edges),
    // so the puffs are not round and no two look the same.
    static Texture2D BuildPuffTexture()
    {
        const int T = 256;     // one tile
        const int S = T * 2;   // whole atlas
        var r = new System.Random(321);
        var px = new Color32[S * S];

        for (int tile = 0; tile < 4; tile++)
        {
            var n1 = new SmoothNoise(5, r);
            var n2 = new SmoothNoise(11, r);
            var n3 = new SmoothNoise(23, r);
            int ox = (tile % 2) * T;
            int oy = (tile / 2) * T;
            for (int y = 0; y < T; y++)
            {
                for (int x = 0; x < T; x++)
                {
                    float u = (x + 0.5f) / T;
                    float v = (y + 0.5f) / T;
                    float fbm = 0.55f * n1.Get(u, v) + 0.3f * n2.Get(u, v) + 0.15f * n3.Get(u, v);
                    float du = u - 0.5f, dv = v - 0.5f;
                    float falloff = Mathf.Clamp01(1f - Mathf.Sqrt(du * du + dv * dv) / 0.5f);
                    falloff = falloff * falloff * (3f - 2f * falloff);
                    float a = Mathf.Clamp01((fbm - 0.28f) * 2.2f) * falloff;
                    px[(oy + y) * S + ox + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
        }

        var tex = new Texture2D(S, S, TextureFormat.RGBA32, true, false);
        tex.name = "GeneratedMistPuffs";
        tex.SetPixels32(px);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.Apply(true);
        return tex;
    }

    // Smooth random noise on a coarse grid.
    sealed class SmoothNoise
    {
        readonly float[,] g;
        readonly int n;

        public SmoothNoise(int n, System.Random r)
        {
            this.n = n;
            g = new float[n + 1, n + 1];
            for (int x = 0; x <= n; x++)
                for (int y = 0; y <= n; y++)
                    g[x, y] = (float)r.NextDouble();
        }

        public float Get(float u, float v)
        {
            float fx = Mathf.Clamp01(u) * n;
            float fy = Mathf.Clamp01(v) * n;
            int x0 = Mathf.Min((int)fx, n - 1);
            int y0 = Mathf.Min((int)fy, n - 1);
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float a = Mathf.Lerp(g[x0, y0], g[x0 + 1, y0], tx);
            float b = Mathf.Lerp(g[x0, y0 + 1], g[x0 + 1, y0 + 1], tx);
            return Mathf.Lerp(a, b, ty);
        }
    }

    // ------------------------------------------------------------------ ground (one patch per chunk)
    // The patch is a flat plate that follows the road's slope from the chunk entry to its exit, so it
    // stays just under the road even on ramps and is deleted together with the chunk.
    void CreateGroundPatch(Entry e, Bounds b)
    {
        if (!createGround) return;
        // Smooth fork chunks keep their ForestFloor meshes under each branch object.
        foreach (Transform child in e.chunk.GetComponentsInChildren<Transform>(true))
            if (child.name == "ForestFloor") return;

        Vector3 a = e.chunk.position;
        Vector3 d = Vector3.zero;
        RoadChunk rc = e.chunk.GetComponent<RoadChunk>();
        if (rc != null && rc.exit != null) d = rc.exit.position - a;

        float gx = 0f, gz = 0f;
        float flat = d.x * d.x + d.z * d.z;
        if (flat > 0.25f)
        {
            gx = d.x * d.y / flat;
            gz = d.z * d.y / flat;
        }
        float mx = a.x + d.x * 0.5f;
        float mz = a.z + d.z * 0.5f;

        // measure the real road surface by raycasting onto this chunk's own colliders
        var pts = new List<Vector3>();
        Collider[] cols = e.chunk.GetComponentsInChildren<Collider>();
        var r = new System.Random(7);
        for (int i = 0; i < 24; i++)
        {
            float x = Rand(r, b.min.x + b.size.x * 0.1f, b.max.x - b.size.x * 0.1f);
            float z = Rand(r, b.min.z + b.size.z * 0.1f, b.max.z - b.size.z * 0.1f);
            var ray = new Ray(new Vector3(x, b.max.y + 25f, z), Vector3.down);
            foreach (Collider c in cols)
            {
                if (c.isTrigger) continue;
                RaycastHit h;
                if (c.Raycast(ray, out h, RayLength)) pts.Add(h.point);
            }
        }

        float baseY;
        if (pts.Count > 0)
        {
            var ys = new List<float>(pts.Count);
            foreach (Vector3 q in pts) ys.Add(q.y - (gx * (q.x - mx) + gz * (q.z - mz)));
            ys.Sort();
            baseY = ys[ys.Count / 2];
        }
        else
        {
            baseY = a.y + d.y * 0.5f;
        }

        // never let the plate poke above the measured road
        float depth = groundDepthBelowRoad;
        foreach (Vector3 q in pts)
        {
            float plane = baseY + gx * (q.x - mx) + gz * (q.z - mz);
            depth = Mathf.Max(depth, plane - q.y + 0.05f);
        }
        depth = Mathf.Min(depth, 3f);

        float cx = b.center.x, cz = b.center.z;
        float cy = baseY + gx * (cx - mx) + gz * (cz - mz) - depth;
        float m = sideMargin + groundExtraMargin;
        Vector3 n = new Vector3(-gx, 1f, -gz).normalized;

        var go = new GameObject("GroundPatch");
        go.transform.SetParent(e.container.transform, false);
        go.transform.SetPositionAndRotation(new Vector3(cx, cy, cz), Quaternion.FromToRotation(Vector3.up, n));
        go.transform.localScale = new Vector3(b.size.x + 2f * m, 1f, b.size.z + 2f * m);
        go.AddComponent<MeshFilter>().sharedMesh = unitQuad;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = groundMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var bc = go.AddComponent<BoxCollider>();
        bc.size = new Vector3(1f, 0.5f, 1f);
        bc.center = new Vector3(0f, -0.25f, 0f);
    }

    static Mesh BuildQuad(float size)
    {
        float h = size * 0.5f;
        var m = new Mesh { name = "HorrorGroundQuad" };
        m.vertices = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) };
        m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateBounds();
        return m;
    }

    // ------------------------------------------------------------------ chunk scanning
    void ScanChunks()
    {
        processedThisScan = 0;
        bool synced = false;

        // 1) keep existing decorations in sync with their chunks
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry e = entries[i];
            if (e.chunk == null)
            {
                ReleaseCells(e);
                if (e.container != null) Destroy(e.container);
                entries.RemoveAt(i);
                continue;
            }
            bool active = e.chunk.gameObject.activeInHierarchy;
            if (e.container.activeSelf != active) e.container.SetActive(active);
            if (active && (e.chunk.position - e.pos).sqrMagnitude > 1f)
            {
                // chunk was moved (object pooling): rebuild its props
                ClearEntry(e);
                e.pos = e.chunk.position;
                if (!synced) { Physics.SyncTransforms(); synced = true; }
                Decorate(e);
            }
        }

        // 2) find new chunks
        GameObject[] roots = gameObject.scene.GetRootGameObjects();
        foreach (GameObject root in roots)
        {
            Transform rt = root.transform;
            if (IsChunkName(rt.name))
            {
                TryDecorate(rt, ref synced);
            }
            else
            {
                for (int c = 0; c < rt.childCount; c++)
                {
                    Transform child = rt.GetChild(c);
                    if (IsChunkName(child.name)) TryDecorate(child, ref synced);
                }
            }
        }
    }

    bool IsChunkName(string n)
    {
        return n.StartsWith(chunkNamePrefix, System.StringComparison.Ordinal);
    }

    void TryDecorate(Transform chunk, ref bool synced)
    {
        if (processedThisScan >= maxChunksPerScan) return;
        if (!seen.Add(chunk.GetEntityId())) return;
        processedThisScan++;
        if (!synced) { Physics.SyncTransforms(); synced = true; }

        var e = new Entry
        {
            chunk = chunk,
            container = new GameObject(PropsPrefix + "_" + chunk.name),
            pos = chunk.position
        };
        entries.Add(e);
        Decorate(e);
    }

    void ClearEntry(Entry e)
    {
        ReleaseCells(e);
        Transform ct = e.container.transform;
        for (int i = ct.childCount - 1; i >= 0; i--) Destroy(ct.GetChild(i).gameObject);
    }

    void ReleaseCells(Entry e)
    {
        foreach (Vector2Int c in e.cells) occupied.Remove(c);
        e.cells.Clear();
    }

    // ------------------------------------------------------------------ decorating one chunk
    void Decorate(Entry e)
    {
        Bounds b;
        if (!TryGetBounds(e.chunk, out b)) return;

        CreateGroundPatch(e, b);
        Physics.SyncTransforms();

        var rng = new System.Random(ChunkSeed(b));
        Vector3 min = b.min - new Vector3(sideMargin, 0f, sideMargin);
        Vector3 max = b.max + new Vector3(sideMargin, 0f, sideMargin);
        float topY = b.max.y + 25f;
        float area = (max.x - min.x) * (max.z - min.z);
        int attempts = Mathf.Clamp(Mathf.CeilToInt(area / 100f * attemptsPer100Sqm), 20, maxAttemptsPerChunk);
        Transform parent = e.container.transform;
        int lampCount = 0, treeCount = 0, plantCount = 0, rockCount = 0;

        // lamps first, so trees do not grow where a lamp stands
        for (int i = 0; i < lampAttemptsPerChunk && lampCount < maxLampsPerChunk; i++)
        {
            Vector3 p, away;
            if (!FindLampSpot(rng, b, topY, out p, out away)) continue;
            if (!LampSpacingOk(p)) continue;
            if (!TryOccupy(p, e)) continue;

            Vector3 toRoad = DirectionToRoad(p, -away);
            toRoad.y = 0f;
            Quaternion rot = toRoad.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(toRoad.normalized, Vector3.up)
                : Quaternion.identity;
            SpawnLamp(p, rot, rng, parent);
            lampCount++;
        }

        // trees, ferns and rocks
        for (int i = 0; i < attempts; i++)
        {
            Vector3 p;
            if (!SampleRoadside(Rand(rng, min.x, max.x), Rand(rng, min.z, max.z), topY,
                                undergrowthMinRoadDistance, maxRoadDistance, out p)) continue;

            bool nearRoad = RoadWithin(p, minRoadDistance); // road edge gets low plants, not trees
            Kind kind = PickKind(nearRoad, rng);
            if (!TryOccupy(p, e)) continue;

            SpawnProp(kind, p, rng, parent);
            if (kind == Kind.Tree) treeCount++;
            else if (kind == Kind.Rock) rockCount++;
            else plantCount++;
        }

        if (logged < 4)
        {
            logged++;
            Debug.Log("[HorrorWorld] " + e.chunk.name + ": " + treeCount + " trees, " + plantCount + " ferns/bushes, " +
                      rockCount + " rocks, " + lampCount + " lamps.");
            if (treeCount + plantCount + rockCount + lampCount == 0)
            {
                Debug.LogWarning("[HorrorWorld] Nothing was placed on this chunk. The road chunks need colliders, " +
                                 "and Max Road Distance must fit your road width.");
            }
        }
    }

    Kind PickKind(bool nearRoad, System.Random rng)
    {
        double r = rng.NextDouble();
        if (nearRoad) return r < 0.12 ? Kind.Rock : Kind.Undergrowth;   // road edge: ferns and a few rocks
        if (r < treeShare) return Kind.Tree;
        if (r < treeShare + rockShare) return Kind.Rock;
        return Kind.Undergrowth;
    }

    int ChunkSeed(Bounds b)
    {
        unchecked
        {
            int h = worldSeed;
            h = h * 31 + Mathf.RoundToInt(b.center.x);
            h = h * 31 + Mathf.RoundToInt(b.center.z);
            return h;
        }
    }

    // Ray straight down that ignores the props and the car itself.
    bool RayDown(Vector3 origin, out RaycastHit hit)
    {
        for (int i = 0; i < 4; i++)
        {
            if (!Physics.Raycast(origin, Vector3.down, out hit, RayLength, QueryMask, QueryTriggerInteraction.Ignore))
                return false;
            if (target == null || !hit.collider.transform.IsChildOf(target)) return true;
            origin = hit.point + Vector3.down * 0.02f;
        }
        hit = default(RaycastHit);
        return false;
    }

    // Finds a spot beside the road: not on the road, but near it.
    bool SampleRoadside(float x, float z, float topY, float minDist, float maxDist, out Vector3 point)
    {
        point = default(Vector3);
        RaycastHit hit;
        if (!RayDown(new Vector3(x, topY, z), out hit)) return false;
        if (IsRoadCollider(hit.collider)) return false;     // that is the road itself
        if (hit.normal.y < 0.7f) return false;              // too steep
        point = hit.point;
        if (!RoadWithin(point, maxDist)) return false;      // too far from the road
        if (RoadWithin(point, minDist)) return false;
        return true;
    }

    // Lamps: pick a random point ON the road, walk sideways until the road ends, stand just outside.
    bool FindLampSpot(System.Random rng, Bounds b, float topY, out Vector3 spot, out Vector3 awayDir)
    {
        spot = default(Vector3);
        awayDir = Vector3.forward;

        RaycastHit hit;
        var origin = new Vector3(Rand(rng, b.min.x, b.max.x), topY, Rand(rng, b.min.z, b.max.z));
        if (!RayDown(origin, out hit) || !IsRoadCollider(hit.collider)) return false;

        float ang = Rand(rng, 0f, Mathf.PI * 2f);
        Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));

        for (float dist = 0.5f; dist <= lampSearchWidth; dist += 0.5f)
        {
            Vector3 q = hit.point + dir * dist;
            RaycastHit h2;
            if (RayDown(new Vector3(q.x, topY, q.z), out h2) && IsRoadCollider(h2.collider)) continue;   // still road

            Vector3 s = hit.point + dir * (dist + lampSideOffset);
            RaycastHit h3;
            if (!RayDown(new Vector3(s.x, topY, s.z), out h3)) return false;
            if (IsRoadCollider(h3.collider) || h3.normal.y < 0.7f) return false;
            if (RoadWithin(h3.point, lampMinRoadDistance)) return false;
            if (!RoadWithin(h3.point, lampMaxRoadDistance)) return false;

            spot = h3.point;
            awayDir = dir;
            return true;
        }
        return false;
    }

    bool RoadWithin(Vector3 p, float radius)
    {
        int n = Physics.OverlapSphereNonAlloc(p, radius, overlapBuffer, QueryMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            if (IsRoadCollider(overlapBuffer[i])) return true;
        }
        return false;
    }

    bool IsRoadCollider(Collider c)
    {
        Transform t = c.transform;
        while (t != null)
        {
            if (t.name.StartsWith(PropsPrefix, System.StringComparison.Ordinal)) return false;
            if (t.name == "ForestFloor") return false;        // ground, not road
            if (IsChunkName(t.name)) return true;
            t = t.parent;
        }
        return false;
    }

    // Average direction from p towards nearby road (used to turn the lamp arm over the road).
    Vector3 DirectionToRoad(Vector3 p, Vector3 fallback)
    {
        Vector3 sum = Vector3.zero;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI * 0.25f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            if (RoadWithin(p + dir * 4f, 1.6f)) sum += dir;
        }
        return sum.sqrMagnitude > 0.01f ? sum.normalized : fallback;
    }

    bool LampSpacingOk(Vector3 p)
    {
        float sq = lampSpacing * lampSpacing;
        foreach (LampFlicker l in lamps)
        {
            if (l != null && (l.transform.position - p).sqrMagnitude < sq) return false;
        }
        return true;
    }

    bool TryOccupy(Vector3 p, Entry e)
    {
        float cs = Mathf.Max(0.5f, propSpacing);
        var cell = new Vector2Int(Mathf.FloorToInt(p.x / cs), Mathf.FloorToInt(p.z / cs));
        if (!occupied.Add(cell)) return false;
        e.cells.Add(cell);
        return true;
    }

    // ------------------------------------------------------------------ spawning props
    void SpawnProp(Kind kind, Vector3 p, System.Random rng, Transform parent)
    {
        GameObject[] prefabs = kind == Kind.Tree ? treePrefabs : (kind == Kind.Rock ? rockPrefabs : undergrowthPrefabs);
        Vector2 sr = kind == Kind.Tree ? treeScale : (kind == Kind.Rock ? rockScale : undergrowthScale);
        float s = Rand(rng, sr.x, sr.y);

        Quaternion rot = Quaternion.Euler(0f, Rand(rng, 0f, 360f), 0f);
        if (kind == Kind.Tree)
            rot = Quaternion.Euler(Rand(rng, -2.5f, 2.5f), Rand(rng, 0f, 360f), Rand(rng, -2.5f, 2.5f));

        // sink the base a little so nothing floats
        p.y -= kind == Kind.Rock ? 0.12f * s : (kind == Kind.Tree ? 0.08f : 0.02f);

        if (prefabs != null && prefabs.Length > 0)
        {
            GameObject pf = prefabs[rng.Next(prefabs.Length)];
            if (pf != null)
            {
                GameObject inst = Instantiate(pf, p, rot, parent);
                inst.transform.localScale = pf.transform.localScale * s;
                if (kind == Kind.Tree && treeColliders && inst.GetComponentInChildren<Collider>() == null)
                    AddTrunkCollider(inst);
                // Fern/grass prefabs may ship with mesh or box colliders. They are decoration,
                // so remove those at runtime to let the vehicle pass through into the woods.
                if (kind == Kind.Undergrowth)
                {
                    foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
                        Destroy(c);
                }
                SetLayerRecursive(inst, IgnoreRaycastLayer);
                return;
            }
        }

        if (onlyUsePrefabs) return;   // no prefab for this kind: leave it out instead of using the generated version

        Mesh[] set = kind == Kind.Tree ? treeMeshes : (kind == Kind.Rock ? rockMeshes : undergrowthMeshes);
        var go = new GameObject(kind == Kind.Tree ? "Tree" : (kind == Kind.Rock ? "Rock" : "Fern"));
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(p, rot);
        go.transform.localScale = Vector3.one * s;
        go.AddComponent<MeshFilter>().sharedMesh = set[rng.Next(set.Length)];
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = kind == Kind.Tree ? treeMat : (kind == Kind.Rock ? rockMat : undergrowthMat);
        mr.shadowCastingMode = kind == Kind.Tree ? ShadowCastingMode.On : ShadowCastingMode.Off;

        if (kind == Kind.Tree && treeColliders)
        {
            var cc = go.AddComponent<CapsuleCollider>();
            cc.radius = 0.3f;
            cc.height = 4f;
            cc.center = new Vector3(0f, 2f, 0f);
        }
        go.layer = IgnoreRaycastLayer;
    }

    // Tree prefabs from asset packs often have no collider. Give them a slim trunk collider.
    void AddTrunkCollider(GameObject inst)
    {
        Bounds b;
        if (!TryGetBounds(inst.transform, out b)) return;
        Vector3 ls = inst.transform.lossyScale;
        float sx = Mathf.Max(0.0001f, Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z)));
        float sy = Mathf.Max(0.0001f, Mathf.Abs(ls.y));
        float rWorld = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * 0.04f, 0.15f, 0.6f);
        float hWorld = Mathf.Min(b.size.y, 5f);
        var cc = inst.AddComponent<CapsuleCollider>();
        cc.radius = rWorld / sx;
        cc.height = hWorld / sy;
        cc.center = inst.transform.InverseTransformPoint(new Vector3(b.center.x, b.min.y + hWorld * 0.5f, b.center.z));
    }

    void SpawnLamp(Vector3 p, Quaternion rot, System.Random rng, Transform parent)
    {
        bool broken = rng.NextDouble() < brokenLampChance;
        bool flicker = !broken && rng.NextDouble() < flickerLampChance;

        if (lampPrefabs != null && lampPrefabs.Length > 0)
        {
            GameObject pf = lampPrefabs[rng.Next(lampPrefabs.Length)];
            if (pf != null)
            {
                GameObject inst = Instantiate(pf, p, rot, parent);
                SetLayerRecursive(inst, IgnoreRaycastLayer);
                Light pl = inst.GetComponentInChildren<Light>();
                if (pl != null)
                {
                    pl.enabled = false;
                    if (!broken)
                    {
                        var f = inst.AddComponent<LampFlicker>();
                        f.Init(pl, null, Color.black, flicker);
                        lamps.Add(f);
                    }
                }
                return;
            }
        }

        var root = new GameObject(broken ? "StreetLamp_Broken" : "StreetLamp");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(p, rot);

        var pole = new GameObject("Pole");
        pole.transform.SetParent(root.transform, false);
        pole.AddComponent<MeshFilter>().sharedMesh = lampPoleMesh;
        pole.AddComponent<MeshRenderer>().sharedMaterial = lampMat;

        var cap = root.AddComponent<CapsuleCollider>();
        cap.radius = 0.15f;
        cap.height = lampHeight;
        cap.center = new Vector3(0f, lampHeight * 0.5f, 0f);

        var bulb = new GameObject("Bulb");
        bulb.transform.SetParent(root.transform, false);
        bulb.transform.localPosition = new Vector3(0f, lampHeight + 0.2f, ArmLength);
        bulb.AddComponent<MeshFilter>().sharedMesh = bulbMesh;
        var br = bulb.AddComponent<MeshRenderer>();
        br.sharedMaterial = broken ? bulbOffMat : bulbOnMat;
        br.shadowCastingMode = ShadowCastingMode.Off;

        if (!broken)
        {
            var lg = new GameObject("LampLight");
            lg.transform.SetParent(root.transform, false);
            lg.transform.localPosition = new Vector3(0f, lampHeight + 0.15f, ArmLength);
            lg.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // point down
            var l = lg.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = 115f;
            l.innerSpotAngle = 50f;
            l.color = lampColor;
            l.intensity = lampIntensity;
            l.range = lampRange;
            l.shadows = LightShadows.None;
            l.enabled = false;   // the manager switches on the nearest few

            var f = root.AddComponent<LampFlicker>();
            f.Init(l, br, lampColor * bulbEmission, flicker);
            lamps.Add(f);
        }

        SetLayerRecursive(root, IgnoreRaycastLayer);
    }

    void UpdateLampLights()
    {
        lamps.RemoveAll(l => l == null);
        if (target == null || lamps.Count == 0) return;
        Vector3 tp = target.position;
        lamps.Sort((a, b) => (a.transform.position - tp).sqrMagnitude.CompareTo((b.transform.position - tp).sqrMagnitude));
        for (int i = 0; i < lamps.Count; i++) lamps[i].SetLightEnabled(i < maxActiveLampLights);
    }

    // ------------------------------------------------------------------ helpers
    static float Rand(System.Random r, float a, float b)
    {
        return a + (float)r.NextDouble() * (b - a);
    }

    static float ExtentAlong(Bounds b, Vector3 dir)
    {
        var a = new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z));
        return Vector3.Dot(b.extents, a);
    }

    static bool TryGetBounds(Transform t, out Bounds b)
    {
        b = default(Bounds);
        bool has = false;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
        {
            if (r.name == "ForestFloor") continue;             // the wide floor would blow up the chunk bounds
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        return has;
    }

    static void SetLayerRecursive(GameObject go, int layer)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    // ------------------------------------------------------------------ procedural meshes
    // Tall, slightly leaning trunk. Bare trees get a few thin dead branches high up,
    // pines get stacked, ragged cones of dark needles on the upper two thirds.
    Mesh BuildTreeMesh(System.Random rng, bool pine)
    {
        var mb = new MeshBuilder();
        float height = pine ? Rand(rng, 9f, 14f) : Rand(rng, 8f, 13f);
        float radius = Rand(rng, 0.22f, 0.36f);
        const int segs = 5;
        float segLen = height / segs;
        Vector3 pos = Vector3.zero;
        Vector3 dir = Vector3.up;
        var pts = new List<Vector3> { pos };

        for (int i = 0; i < segs; i++)
        {
            dir = (dir + new Vector3(Rand(rng, -0.04f, 0.04f), 0f, Rand(rng, -0.04f, 0.04f))).normalized;
            Vector3 end = pos + dir * segLen;
            float next = radius * 0.8f;
            mb.AddTube(pos, end, radius, next, 7);

            if (!pine && i >= 2)
            {
                int branches = rng.Next(1, 3);
                for (int k = 0; k < branches; k++)
                {
                    Vector3 bdir = Quaternion.AngleAxis(Rand(rng, 50f, 80f), RandomPerp(dir, rng)) * dir;
                    bdir = (bdir + Vector3.down * 0.1f).normalized;
                    Vector3 bstart = Vector3.Lerp(pos, end, Rand(rng, 0.2f, 0.9f));
                    AddBranch(mb, bstart, bdir, segLen * Rand(rng, 0.7f, 1.3f), next * 0.45f, 2, rng);
                }
            }
            pos = end;
            radius = next;
            pts.Add(pos);
        }

        if (pine)
        {
            int layers = rng.Next(8, 12);
            float yStart = height * 0.38f;
            for (int j = 0; j < layers; j++)
            {
                float t = (float)j / (layers - 1);
                float y = Mathf.Lerp(yStart, height * 0.96f, t);
                float r = Mathf.Lerp(Rand(rng, 1.7f, 2.2f), 0.3f, t);
                float ch = Mathf.Lerp(2.4f, 1.0f, t);
                Vector3 c = TrunkAt(pts, y);
                mb.AddCone(new Vector3(c.x, y - ch * 0.25f, c.z), r, ch, 9, rng);
            }
        }
        else
        {
            for (int k = 0; k < 3; k++)
            {
                Vector3 cdir = Quaternion.AngleAxis(Rand(rng, 20f, 50f), RandomPerp(dir, rng)) * dir;
                AddBranch(mb, pos, cdir, segLen * Rand(rng, 0.8f, 1.3f), radius * 0.8f, 2, rng);
            }
        }
        return mb.ToMesh(pine ? "HorrorPine" : "HorrorDeadTree");
    }

    static Vector3 TrunkAt(List<Vector3> pts, float y)
    {
        for (int i = 0; i < pts.Count - 1; i++)
        {
            if (y <= pts[i + 1].y)
            {
                float t = Mathf.InverseLerp(pts[i].y, pts[i + 1].y, y);
                return Vector3.Lerp(pts[i], pts[i + 1], t);
            }
        }
        return pts[pts.Count - 1];
    }

    void AddBranch(MeshBuilder mb, Vector3 start, Vector3 dir, float len, float rad, int depth, System.Random rng)
    {
        Vector3 end = start + dir * len;
        mb.AddTube(start, end, rad, rad * 0.6f, 5);
        if (depth <= 0 || rad < 0.015f) return;

        int kids = rng.Next(2, 4);
        for (int k = 0; k < kids; k++)
        {
            Vector3 nd = Quaternion.AngleAxis(Rand(rng, 25f, 65f), RandomPerp(dir, rng)) * dir;
            nd = (nd + Vector3.down * 0.08f).normalized;   // dead branches droop a little
            Vector3 s = Vector3.Lerp(start, end, Rand(rng, 0.55f, 1f));
            AddBranch(mb, s, nd, len * Rand(rng, 0.55f, 0.8f), rad * 0.6f, depth - 1, rng);
        }
    }

    static Vector3 RandomPerp(Vector3 dir, System.Random rng)
    {
        Vector3 r = new Vector3(Rand(rng, -1f, 1f), Rand(rng, -1f, 1f), Rand(rng, -1f, 1f));
        Vector3 c = Vector3.Cross(dir, r);
        if (c.sqrMagnitude < 1e-4f) c = Vector3.Cross(dir, Vector3.right);
        return c.normalized;
    }

    // A low fern: many arching leaf blades fanned out around the centre.
    Mesh BuildFernMesh(System.Random rng)
    {
        var mb = new MeshBuilder();
        int blades = rng.Next(12, 20);
        for (int i = 0; i < blades; i++)
        {
            float ang = ((i + Rand(rng, -0.3f, 0.3f)) / blades) * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            float len = Rand(rng, 0.8f, 1.5f);
            mb.AddBlade(dir * 0.05f + new Vector3(0f, 0.02f, 0f), dir, len, Rand(rng, 0.10f, 0.18f), 5);
        }
        return mb.ToMesh("HorrorFern");
    }

    Mesh BuildBushMesh(System.Random rng)
    {
        var mb = new MeshBuilder();
        int blobs = rng.Next(3, 6);
        for (int i = 0; i < blobs; i++)
        {
            Vector3 c = new Vector3(Rand(rng, -0.55f, 0.55f), Rand(rng, 0.25f, 0.5f), Rand(rng, -0.55f, 0.55f));
            Vector3 r = new Vector3(Rand(rng, 0.45f, 0.8f), Rand(rng, 0.35f, 0.6f), Rand(rng, 0.45f, 0.8f));
            mb.AddBlob(c, r, 9, 6, rng, 0.25f);
        }
        int twigs = rng.Next(5, 10);
        for (int i = 0; i < twigs; i++)
        {
            float ang = Rand(rng, 0f, Mathf.PI * 2f);
            Vector3 start = new Vector3(Mathf.Cos(ang) * 0.3f, 0.3f, Mathf.Sin(ang) * 0.3f);
            Vector3 dir = new Vector3(Mathf.Cos(ang) * 0.7f, Rand(rng, 0.5f, 1.1f), Mathf.Sin(ang) * 0.7f).normalized;
            mb.AddTube(start, start + dir * Rand(rng, 0.8f, 1.4f), 0.025f, 0.008f, 4);
        }
        return mb.ToMesh("HorrorBush");
    }

    Mesh BuildRockMesh(System.Random rng)
    {
        var mb = new MeshBuilder();
        int blobs = rng.Next(1, 4);
        for (int i = 0; i < blobs; i++)
        {
            Vector3 c = new Vector3(Rand(rng, -0.4f, 0.4f), Rand(rng, 0.15f, 0.35f), Rand(rng, -0.4f, 0.4f));
            Vector3 r = new Vector3(Rand(rng, 0.45f, 0.9f), Rand(rng, 0.3f, 0.55f), Rand(rng, 0.45f, 0.9f));
            mb.AddBlob(c, r, 8, 6, rng, 0.3f);
        }
        return mb.ToMesh("HorrorRock");
    }

    Mesh BuildLampPoleMesh()
    {
        var mb = new MeshBuilder();
        float H = lampHeight;
        mb.AddTube(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.35f, 0f), 0.17f, 0.12f, 8);                       // base
        mb.AddTube(new Vector3(0f, 0.3f, 0f), new Vector3(0f, H, 0f), 0.11f, 0.075f, 8);                         // pole
        mb.AddTube(new Vector3(0f, H, 0f), new Vector3(0f, H + 0.35f, 0.7f), 0.07f, 0.06f, 6);                   // arm, rising
        mb.AddTube(new Vector3(0f, H + 0.35f, 0.7f), new Vector3(0f, H + 0.3f, ArmLength), 0.06f, 0.05f, 6);     // arm, flat
        mb.AddBlob(new Vector3(0f, H + 0.3f, ArmLength), new Vector3(0.25f, 0.07f, 0.4f), 10, 4, null, 0f);      // lamp housing
        return mb.ToMesh("LampPole");
    }

    // Small helper that collects triangles from tubes, cones, blobs and leaf blades into one mesh.
    class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<int> t = new List<int>();

        public void AddTube(Vector3 a, Vector3 b, float r0, float r1, int sides)
        {
            Vector3 axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-4f) return;
            axis /= len;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(axis, u);

            int start = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = (float)i / sides * Mathf.PI * 2f;
                Vector3 d = u * Mathf.Cos(ang) + w * Mathf.Sin(ang);
                v.Add(a + d * r0); n.Add(d);
                v.Add(b + d * r1); n.Add(d);
            }
            for (int i = 0; i < sides; i++)
            {
                int a0 = start + i * 2;
                t.Add(a0); t.Add(a0 + 2); t.Add(a0 + 1);
                t.Add(a0 + 1); t.Add(a0 + 2); t.Add(a0 + 3);
            }

            int centre = v.Count;
            v.Add(b); n.Add(axis);
            int ring = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = (float)i / sides * Mathf.PI * 2f;
                Vector3 d = u * Mathf.Cos(ang) + w * Mathf.Sin(ang);
                v.Add(b + d * r1); n.Add(axis);
            }
            for (int i = 0; i < sides; i++)
            {
                t.Add(centre); t.Add(ring + i + 1); t.Add(ring + i);
            }
        }

        // Upright cone (pine needle layer). The rim is ragged when rng is given.
        public void AddCone(Vector3 baseCentre, float radius, float height, int sides, System.Random rng)
        {
            Vector3 apex = baseCentre + Vector3.up * height;
            int start = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = (float)i / sides * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                float rr = radius;
                if (rng != null && i < sides) rr *= 1f + ((float)rng.NextDouble() * 2f - 1f) * 0.18f;
                else if (rng != null) rr = radius;
                Vector3 nrm = (d * height + Vector3.up * radius).normalized;
                v.Add(baseCentre + d * rr); n.Add(nrm);
                v.Add(apex); n.Add(nrm);
            }
            for (int i = 0; i < sides; i++)
            {
                int a0 = start + i * 2;
                t.Add(a0); t.Add(a0 + 1); t.Add(a0 + 2);
            }
        }

        // Flat arching leaf blade (double sided material needed).
        public void AddBlade(Vector3 baseP, Vector3 dirH, float len, float width, int segs)
        {
            Vector3 side = Vector3.Cross(Vector3.up, dirH).normalized;
            int start = v.Count;
            for (int i = 0; i <= segs; i++)
            {
                float tt = (float)i / segs;
                Vector3 c = baseP + dirH * (len * 0.75f * tt) + Vector3.up * (len * (0.9f * tt - 0.8f * tt * tt));
                float w = width * 0.5f * (1f - tt * tt) + 0.004f;
                v.Add(c - side * w); n.Add(Vector3.up);
                v.Add(c + side * w); n.Add(Vector3.up);
            }
            for (int i = 0; i < segs; i++)
            {
                int a0 = start + i * 2;
                t.Add(a0); t.Add(a0 + 2); t.Add(a0 + 1);
                t.Add(a0 + 1); t.Add(a0 + 2); t.Add(a0 + 3);
            }
        }

        public void AddBlob(Vector3 centre, Vector3 radii, int lon, int lat, System.Random rng, float jitter)
        {
            float[] jit = new float[(lat + 1) * lon];
            for (int k = 0; k < jit.Length; k++)
                jit[k] = rng == null ? 1f : 1f + ((float)rng.NextDouble() * 2f - 1f) * jitter;

            int start = v.Count;
            for (int i = 0; i <= lat; i++)
            {
                float phi = Mathf.PI * i / lat;
                for (int j = 0; j <= lon; j++)
                {
                    float th = Mathf.PI * 2f * j / lon;
                    Vector3 dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float jf = (i == 0 || i == lat) ? 1f : jit[i * lon + (j % lon)];
                    v.Add(centre + new Vector3(dir.x * radii.x, dir.y * radii.y, dir.z * radii.z) * jf);
                    n.Add(new Vector3(dir.x / radii.x, dir.y / radii.y, dir.z / radii.z).normalized);
                }
            }
            for (int i = 0; i < lat; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int a = start + i * (lon + 1) + j;
                    int b = a + lon + 1;
                    t.Add(a); t.Add(b); t.Add(a + 1);
                    t.Add(a + 1); t.Add(b); t.Add(b + 1);
                }
            }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
