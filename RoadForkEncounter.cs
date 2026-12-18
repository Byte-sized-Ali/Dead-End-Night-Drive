using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

/// <summary>
/// Plays the post-doll radio warning, stops at a generated two-road fork, presents a short exterior
/// cinematic (desktop), and lets the player choose the SAFE left branch or keep driving straight on
/// the NOT SAFE main road.
/// </summary>
public class RoadForkEncounter : MonoBehaviour
{
    enum Phase { Idle, RadioDelay, Radio, JunctionDelay, Braking, Cinematic, AwaitingRoute, UnsafeDelay,
        ChaseCinematic, ChaseHeadStart, ChaseRunning, EndingCinematic, EndingCredits, Complete, SafeRoute }

    Phase phase;
    JumpscareDirector director;
    Transform car;
    Rigidbody carBody;
    RoadSpawner roadSpawner;
    Transform forkFrame, leftExit, rightExit;
    AudioClip voiceClip, staticClip, cinematicClip;
    AudioClip endingMusicClip, endingScreamClip, endingLaughClip, chaseProximityClip;
    string subtitle;
    float delayAfterEscape, delayAfterRadio;
    AudioSource voiceSource, staticSource, cinematicSource;
    AudioSource endingMusicSource, endingScreamSource, endingLaughSource, chaseProximitySource;
    Camera gameplayCamera;
    Transform cameraParent;
    Vector3 cameraLocalPosition, cameraShotPosition;
    Quaternion cameraLocalRotation, cameraShotRotation;
    float cameraLocalFov, cameraShotFov;
    RigidbodyConstraints savedCarConstraints;
    bool carWasStopped;
    bool movingCameraForCinematic;
    GameObject signsRoot;
    Transform chaseDoll;
    float chaseElapsed, chaseDistance = float.PositiveInfinity;
    float chaseDollSpeed = 11.5f, minimumEscapeSpeed = 15f, chaseProximityMaxVolume = 0.8f;
    float currentDollChaseSpeed = 11.5f;
    float creditsScrollY, endingCameraElapsed;
    bool creditsComplete, endingStingersPlayed;
    Transform endingVehicleTransform;
    Vector3 endingDriveForward;
    Quaternion endingDriveRotation;
    float endingCarHeightOffset, endingRoadDistance;
    bool endingAutopilotStarted;
    const float unsafeRouteDelay = 7.5f;
    const float unsafeChaseHeadStart = 3.5f;
    const float chaseSpeedCap = 26f;
    const float requiredEscapeSeconds = 15f;
    const float dollCatchDistance = 2.2f;
    const string chaseWarning = "RUNNNNNN!!!!!!!!!!!!! she is after you and wont stop DRIVEEEEEE!!!!!!! you have to outrun her to escape or she will kill you";
    static readonly string[] endingCredits = {
        "DEAD END", "A HORROR DRIVING EXPERIENCE", "", "STARRING", "THE DRIVER", "THE DOLL", "",
        "PRODUCED BY", "AYAAN AHMED", "MUHAMMAD ALI", "",
        "ROAD AND ENVIRONMENT", "VEHICLE SYSTEMS", "ANIMATION AND JUMPSCARES", "SOUND AND LIGHTING", "",
        "THANK YOU FOR PLAYING", "SHE IS STILL OUT THERE"
    };

    public void BeginAfterEscape(JumpscareDirector jumpscare, Transform vehicle, Rigidbody vehicleBody,
        AudioClip voice, AudioClip radioStatic, AudioClip cinematicCue, string subtitleText,
        float escapeDelay, float postRadioDelay, AudioClip endingMusic, AudioClip endingScream, AudioClip endingLaugh,
        AudioClip proximityLoop, float proximityVolume, float dollRunSpeed, float carEscapeSpeed)
    {
        if (phase != Phase.Idle || vehicle == null) return;
        director = jumpscare;
        car = vehicle;
        carBody = vehicleBody;
        voiceClip = voice;
        staticClip = radioStatic;
        cinematicClip = cinematicCue;
        endingMusicClip = endingMusic;
        endingScreamClip = endingScream;
        endingLaughClip = endingLaugh;
        chaseProximityClip = proximityLoop;
        chaseProximityMaxVolume = Mathf.Clamp01(proximityVolume);
        // Keep the route chase meaningfully fast even if the doll's normal animation run speed
        // was configured lower for the earlier windshield encounter.
        chaseDollSpeed = Mathf.Max(14f, dollRunSpeed);
        minimumEscapeSpeed = Mathf.Max(chaseDollSpeed + 0.5f, carEscapeSpeed);
        subtitle = subtitleText;
        delayAfterEscape = Mathf.Max(0f, escapeDelay);
        delayAfterRadio = Mathf.Max(0f, postRadioDelay);
        roadSpawner = FindFirstObjectByType<RoadSpawner>();

        voiceSource = Make2DSource("Radio voice");
        staticSource = Make2DSource("Radio static");
        cinematicSource = Make2DSource("Junction cinematic cue");
        endingMusicSource = Make2DSource("Escape ending music");
        endingScreamSource = Make2DSource("Escape ending scream");
        endingLaughSource = Make2DSource("Escape ending laugh");
        chaseProximitySource = Make2DSource("Doll chase proximity loop");
        phase = Phase.RadioDelay;
        StartCoroutine(PlaySequence());
    }

    AudioSource Make2DSource(string sourceName)
    {
        GameObject child = new GameObject(sourceName);
        child.transform.SetParent(transform, false);
        AudioSource source = child.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 1f;
        return source;
    }

    IEnumerator PlaySequence()
    {
        yield return new WaitForSecondsRealtime(delayAfterEscape);
        phase = Phase.Radio;
        if (staticClip != null) staticSource.PlayOneShot(staticClip, 0.45f);
        if (voiceClip != null) voiceSource.PlayOneShot(voiceClip, 1f);
        float radioDuration = Mathf.Max(voiceClip != null ? voiceClip.length : 0f,
            staticClip != null ? staticClip.length : 0f);
        if (radioDuration < 0.1f) radioDuration = 8f;
        yield return new WaitForSecondsRealtime(radioDuration);

        phase = Phase.JunctionDelay;
        yield return new WaitForSecondsRealtime(delayAfterRadio);
        if (roadSpawner == null) roadSpawner = FindFirstObjectByType<RoadSpawner>();
        if (roadSpawner == null || !roadSpawner.useSmoothRoad)
        {
            Debug.LogError("[RoadFork] A RoadSpawner using Smooth Road is required to create the physical fork.");
            phase = Phase.Complete;
            yield break;
        }

        float speed = carBody != null ? carBody.linearVelocity.magnitude : 0f;
        float stoppingDistance = speed * speed / 36f + 10f;
        float minAhead = Mathf.Max(16f, stoppingDistance);
        float maxAhead = minAhead + 48f;
        if (!roadSpawner.TryCreateChoiceFork(car, minAhead, maxAhead, out forkFrame, out leftExit, out rightExit))
        {
            Debug.LogError("[RoadFork] Could not find a generated road section ahead for the fork.");
            phase = Phase.Complete;
            yield break;
        }

        BuildRouteSigns();
        phase = Phase.Braking;
        if (carBody != null)
        {
            savedCarConstraints = carBody.constraints;
            carWasStopped = true;
        }
        float stopTimer = 0f;
        while (carBody != null && carBody.linearVelocity.sqrMagnitude > 0.12f && stopTimer < 8f)
        {
            carBody.linearVelocity = Vector3.MoveTowards(carBody.linearVelocity, Vector3.zero, 20f * Time.unscaledDeltaTime);
            carBody.angularVelocity = Vector3.MoveTowards(carBody.angularVelocity, Vector3.zero, 5f * Time.unscaledDeltaTime);
            stopTimer += Time.unscaledDeltaTime;
            yield return null;
        }
        if (carBody != null)
        {
            carBody.linearVelocity = Vector3.zero;
            carBody.angularVelocity = Vector3.zero;
            carBody.constraints = RigidbodyConstraints.FreezeAll;
        }

        if (cinematicClip != null) cinematicSource.PlayOneShot(cinematicClip, 1f);
        yield return PlayJunctionCinematic();
        phase = Phase.AwaitingRoute;
        Debug.Log("[RoadFork] Choose a route: take the left SAFE branch or keep straight on NOT SAFE.");
    }

    IEnumerator PlayJunctionCinematic()
    {
        gameplayCamera = Camera.main;
        movingCameraForCinematic = gameplayCamera != null && !XRSettings.isDeviceActive;
        if (movingCameraForCinematic)
        {
            cameraParent = gameplayCamera.transform.parent;
            cameraLocalPosition = gameplayCamera.transform.localPosition;
            cameraLocalRotation = gameplayCamera.transform.localRotation;
            cameraLocalFov = gameplayCamera.fieldOfView;
            Vector3 forward = forkFrame.forward;
            Vector3 target = forkFrame.position + forward * 19f - forkFrame.right * 8f + Vector3.up * 1.2f;
            cameraShotPosition = car.position - forward * 8f + Vector3.up * 4.2f;
            cameraShotRotation = Quaternion.LookRotation(target - cameraShotPosition, Vector3.up);
            cameraShotFov = Mathf.Clamp(cameraLocalFov + 3f, 50f, 75f);
            gameplayCamera.transform.SetParent(null, true);

            Vector3 fromPosition = gameplayCamera.transform.position;
            Quaternion fromRotation = gameplayCamera.transform.rotation;
            float elapsed = 0f;
            while (elapsed < 1.15f)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / 1.15f);
                gameplayCamera.transform.SetPositionAndRotation(Vector3.Lerp(fromPosition, cameraShotPosition, t),
                    Quaternion.Slerp(fromRotation, cameraShotRotation, t));
                gameplayCamera.fieldOfView = Mathf.Lerp(cameraLocalFov, cameraShotFov, t);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            gameplayCamera.transform.SetPositionAndRotation(cameraShotPosition, cameraShotRotation);
            gameplayCamera.fieldOfView = cameraShotFov;
        }

        phase = Phase.Cinematic;
        yield return new WaitForSecondsRealtime(2.8f);

        if (movingCameraForCinematic && gameplayCamera != null)
        {
            Vector3 fromPosition = gameplayCamera.transform.position;
            Quaternion fromRotation = gameplayCamera.transform.rotation;
            Vector3 seatPosition = cameraParent != null
                ? cameraParent.TransformPoint(cameraLocalPosition)
                : cameraLocalPosition;
            Quaternion seatRotation = cameraParent != null
                ? cameraParent.rotation * cameraLocalRotation
                : cameraLocalRotation;
            float elapsed = 0f;
            while (elapsed < 1.35f)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / 1.35f);
                gameplayCamera.transform.SetPositionAndRotation(Vector3.Lerp(fromPosition, seatPosition, t),
                    Quaternion.Slerp(fromRotation, seatRotation, t));
                gameplayCamera.fieldOfView = Mathf.Lerp(cameraShotFov, cameraLocalFov, t);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            gameplayCamera.transform.SetParent(cameraParent, false);
            gameplayCamera.transform.localPosition = cameraLocalPosition;
            gameplayCamera.transform.localRotation = cameraLocalRotation;
            gameplayCamera.fieldOfView = cameraLocalFov;
        }
        if (carBody != null) carBody.constraints = savedCarConstraints;
    }

    void BuildRouteSigns()
    {
        signsRoot = new GameObject("Junction Route Signs");
        signsRoot.transform.SetParent(forkFrame, false);
        AddSign("SAFE", -1, new Color(0.72f, 0.035f, 0.045f));
        AddStraightSign("NOT SAFE", new Color(0.78f, 0.43f, 0.04f));
    }

    void AddStraightSign(string label, Color boardColor)
    {
        Vector3 position = Vector3.right * 6.2f + Vector3.forward * 10f + Vector3.up * 1.8f;
        Quaternion face = Quaternion.LookRotation(Vector3.back, Vector3.up);
        GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        post.name = label + " post";
        post.transform.SetParent(signsRoot.transform, false);
        post.transform.localPosition = position - Vector3.up * 0.9f;
        post.transform.localScale = new Vector3(0.12f, 1.1f, 0.12f);
        SetColor(post, new Color(0.18f, 0.18f, 0.18f));

        GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = label + " sign";
        board.transform.SetParent(signsRoot.transform, false);
        board.transform.localPosition = position;
        board.transform.localRotation = face;
        board.transform.localScale = new Vector3(2.5f, 1.0f, 0.16f);
        SetColor(board, boardColor);

        GameObject lettering = new GameObject(label + " lettering");
        lettering.transform.SetParent(signsRoot.transform, false);
        lettering.transform.localPosition = position - Vector3.forward * 0.1f;
        lettering.transform.localRotation = face;
        TextMesh text = lettering.AddComponent<TextMesh>();
        text.text = label;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontSize = 64;
        text.characterSize = 0.035f;
        text.color = Color.white;
    }

    void AddSign(string label, int side, Color boardColor)
    {
        const float angle = 34f * Mathf.Deg2Rad;
        Vector3 axis = new Vector3(side * Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        Vector3 across = new Vector3(Mathf.Cos(angle), 0f, -side * Mathf.Sin(angle));
        Vector3 position = side < 0
            ? Vector3.left * 9f + Vector3.forward * 8f + Vector3.up * 1.8f
            : axis * 5.5f + across * (side * 5.1f) + Vector3.up * 1.8f;
        Quaternion face = side < 0
            ? Quaternion.LookRotation(Vector3.back, Vector3.up)
            : Quaternion.LookRotation(-axis, Vector3.up);
        GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        post.name = label + " post";
        post.transform.SetParent(signsRoot.transform, false);
        post.transform.localPosition = position - Vector3.up * 0.9f;
        post.transform.localScale = new Vector3(0.12f, 1.1f, 0.12f);
        SetColor(post, new Color(0.18f, 0.18f, 0.18f));

        GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = label + " sign";
        board.transform.SetParent(signsRoot.transform, false);
        board.transform.localPosition = position;
        board.transform.localRotation = face;
        board.transform.localScale = new Vector3(2.5f, 1.0f, 0.16f);
        SetColor(board, boardColor);

        GameObject lettering = new GameObject(label + " lettering");
        lettering.transform.SetParent(signsRoot.transform, false);
        lettering.transform.localPosition = position - axis * 0.1f;
        lettering.transform.localRotation = face;
        TextMesh text = lettering.AddComponent<TextMesh>();
        text.text = label;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontSize = 64;
        text.characterSize = label == "SAFE" ? 0.045f : 0.035f;
        text.color = Color.white;
    }

    static void SetColor(GameObject target, Color color)
    {
        Renderer renderer = target.GetComponent<Renderer>();
        if (renderer == null) return;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        renderer.sharedMaterial = material;
    }

    void Update()
    {
        if (phase == Phase.AwaitingRoute && forkFrame != null && car != null)
        {
            Vector3 local = forkFrame.InverseTransformPoint(car.position);
            bool safePath = local.z >= 12f && local.x <= -4.4f;
            bool straightPath = local.z >= 24f && local.x > -4.4f;
            bool routeCommitted = safePath || straightPath;
            if (routeCommitted)
            {
                roadSpawner.CommitChoiceFork(safePath);
                phase = safePath ? Phase.SafeRoute : Phase.UnsafeDelay;
                if (safePath) StartCoroutine(TriggerSafeRouteDeath());
                else
                {
                    if (carBody != null) carBody.constraints = savedCarConstraints;
                    Debug.Log("[RoadFork] NOT SAFE selected. The chase sequence begins in 7.5 seconds.");
                    StartCoroutine(UnsafeRouteChaseSequence());
                }
            }
        }

        if (phase == Phase.ChaseRunning && car != null)
        {
            float dt = Time.deltaTime;
            if (carBody != null && carBody.constraints == RigidbodyConstraints.FreezeAll)
                carBody.constraints = savedCarConstraints;

            Vector3 forward = car.forward;
            forward.y = 0f;
            forward.Normalize();
            float forwardSpeed = carBody != null ? Vector3.Dot(carBody.linearVelocity, forward) : 0f;
            chaseElapsed = forwardSpeed >= minimumEscapeSpeed ? chaseElapsed + dt : 0f;

            if (chaseDoll != null)
            {
                Vector3 target = car.position - forward * 1.3f;
                float targetDollSpeed = Mathf.Clamp(
                    Mathf.Max(chaseDollSpeed, forwardSpeed * 0.9f), chaseDollSpeed, chaseSpeedCap);
                currentDollChaseSpeed = Mathf.MoveTowards(currentDollChaseSpeed, targetDollSpeed, 8f * dt);
                if (director != null) director.UpdateRouteChaseDoll(target, currentDollChaseSpeed);
                chaseDistance = HorizontalDistance(chaseDoll.position, car.position);
                float closeness = Mathf.Clamp01((55f - chaseDistance) / 49f);
                if (chaseProximitySource != null && chaseProximityClip != null)
                {
                    if (!chaseProximitySource.isPlaying)
                    {
                        chaseProximitySource.clip = chaseProximityClip;
                        chaseProximitySource.loop = true;
                        chaseProximitySource.Play();
                    }
                    chaseProximitySource.volume = chaseProximityMaxVolume * closeness;
                    chaseProximitySource.pitch = Mathf.Lerp(0.9f, 1.2f, closeness);
                }
                HorrorAudio.Tension = closeness;
                if (chaseDistance <= dollCatchDistance)
                {
                    StopProximitySound();
                    phase = Phase.SafeRoute;
                    if (director != null)
                    {
                        director.BeginForcedRouteDeath();
                        StartCoroutine(EnsureCaughtDeathScreen());
                    }
                    return;
                }
            }

            if (chaseElapsed >= requiredEscapeSeconds)
            {
                phase = Phase.EndingCinematic;
                StartCoroutine(PlayEscapeEnding());
            }
        }

        if (phase == Phase.EndingCredits)
        {
            KeepCarRolling();
            HorrorAudio.Tension = 0f;
            creditsScrollY -= 38f * Time.unscaledDeltaTime;
            float scale = Mathf.Clamp(Screen.height / 900f, 0.75f, 1.35f);
            if (!creditsComplete && creditsScrollY + endingCredits.Length * 54f * scale < -20f)
            {
                creditsComplete = true;
                if (!endingStingersPlayed)
                {
                    if (endingScreamClip != null) endingScreamSource.PlayOneShot(endingScreamClip);
                    if (endingLaughClip != null) endingLaughSource.PlayOneShot(endingLaughClip);
                    endingStingersPlayed = true;
                }
            }

            // Keep the unparented desktop camera following the moving car for the whole credits roll.
            // In XR the tracked camera stays untouched while the vehicle continues forward.
            if (!creditsComplete && movingCameraForCinematic && gameplayCamera != null && car != null)
            {
                endingCameraElapsed += Time.unscaledDeltaTime;
                Vector3 forward = car.forward;
                forward.y = 0f;
                forward.Normalize();
                float rearDistance = 9f + Mathf.Min(endingCameraElapsed * 0.45f, 20f);
                float height = 4.5f + Mathf.Min(endingCameraElapsed * 0.12f, 3f);
                Vector3 wantedPosition = car.position - forward * rearDistance + Vector3.up * height;
                Quaternion wantedRotation = Quaternion.LookRotation(
                    car.position + Vector3.up * 1.1f - wantedPosition, Vector3.up);
                float follow = Mathf.Clamp01(Time.unscaledDeltaTime * 2.5f);
                gameplayCamera.transform.position = Vector3.Lerp(gameplayCamera.transform.position, wantedPosition, follow);
                gameplayCamera.transform.rotation = Quaternion.Slerp(gameplayCamera.transform.rotation, wantedRotation, follow);
                gameplayCamera.fieldOfView = Mathf.Lerp(gameplayCamera.fieldOfView, 66f,
                    Mathf.Clamp01(Time.unscaledDeltaTime * 0.25f));
            }
        }
    }

    static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    void StopProximitySound()
    {
        if (chaseProximitySource != null) chaseProximitySource.Stop();
        HorrorAudio.Tension = 0f;
    }

    IEnumerator EnsureCaughtDeathScreen()
    {
        // The regular attack/cutscene should finish first. If it gets interrupted or stalls, still
        // give the player the promised restart screen instead of leaving the game on a black fade.
        yield return new WaitForSecondsRealtime(18f);
        if (director != null && !director.IsShowingDeathScreen)
            director.ForceRouteDeathScreen();
    }

    IEnumerator UnsafeRouteChaseSequence()
    {
        phase = Phase.UnsafeDelay;
        yield return new WaitForSecondsRealtime(unsafeRouteDelay);
        if (car == null || director == null) yield break;

        // Brake smoothly, then stage the doll behind the stationary car.
        if (carBody != null)
        {
            savedCarConstraints = carBody.constraints;
            float elapsed = 0f;
            while (carBody != null && carBody.linearVelocity.magnitude > 0.25f && elapsed < 4f)
            {
                carBody.linearVelocity = Vector3.MoveTowards(carBody.linearVelocity, Vector3.zero,
                    24f * Time.unscaledDeltaTime);
                carBody.angularVelocity = Vector3.MoveTowards(carBody.angularVelocity, Vector3.zero,
                    8f * Time.unscaledDeltaTime);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            carBody.linearVelocity = Vector3.zero;
            carBody.angularVelocity = Vector3.zero;
            carBody.constraints = RigidbodyConstraints.FreezeAll;
        }

        chaseDoll = director.SpawnRouteChaseDoll(19f);
        if (chaseDoll == null)
        {
            Debug.LogError("[RoadFork] Could not spawn the doll for the NOT SAFE route chase.");
            phase = Phase.Complete;
            if (carBody != null) carBody.constraints = savedCarConstraints;
            yield break;
        }
        director.PlayRouteDollScream();
        chaseDistance = HorizontalDistance(chaseDoll.position, car.position);
        phase = Phase.ChaseCinematic;
        yield return PlayChaseCinematic();
        if (carBody != null) carBody.constraints = savedCarConstraints;
        // Give the player a short window to accelerate after the chase shot before she starts moving.
        phase = Phase.ChaseHeadStart;
        yield return new WaitForSecondsRealtime(unsafeChaseHeadStart);
        if (car == null || director == null || chaseDoll == null) yield break;
        director.PlayRouteDollRun();
        chaseElapsed = 0f;
        currentDollChaseSpeed = chaseDollSpeed;
        chaseDistance = HorizontalDistance(chaseDoll.position, car.position);
        if (chaseProximitySource != null && chaseProximityClip != null)
        {
            chaseProximitySource.clip = chaseProximityClip;
            chaseProximitySource.loop = true;
            chaseProximitySource.volume = 0f;
            chaseProximitySource.Play();
        }
        phase = Phase.ChaseRunning;
        Debug.Log("[RoadFork] Chase started. Keep driving above " + minimumEscapeSpeed.ToString("F1") +
                  " m/s continuously for 15 seconds to escape.");
    }

    IEnumerator PlayChaseCinematic()
    {
        gameplayCamera = Camera.main;
        movingCameraForCinematic = gameplayCamera != null && !XRSettings.isDeviceActive;
        if (!movingCameraForCinematic)
        {
            yield return new WaitForSecondsRealtime(2.6f);
            yield break;
        }

        CacheAndDetachCamera();
        Vector3 forward = car.forward;
        forward.y = 0f;
        forward.Normalize();
        Vector3 shotPosition = car.position - forward * 3.5f + Vector3.up * 3.2f + car.right * 7f;
        Vector3 target = chaseDoll.position + Vector3.up * 1.15f;
        Quaternion shotRotation = Quaternion.LookRotation(target - shotPosition, Vector3.up);
        yield return MoveCameraTo(shotPosition, shotRotation, 1.0f, cameraLocalFov);
        yield return new WaitForSecondsRealtime(1.2f);
        yield return RestoreCamera(0.9f);
    }

    IEnumerator PlayEscapeEnding()
    {
        Debug.Log("[RoadFork] The player outran the doll. Playing the escape ending.");
        StopProximitySound();
        BeginEndingAutopilot();
        if (endingMusicClip != null)
        {
            endingMusicSource.clip = endingMusicClip;
            endingMusicSource.loop = true;
            endingMusicSource.Play();
        }
        if (director != null) director.PlayRouteDollGiveUp();

        gameplayCamera = Camera.main;
        movingCameraForCinematic = gameplayCamera != null && !XRSettings.isDeviceActive;
        if (movingCameraForCinematic && car != null)
        {
            CacheAndDetachCamera();
            Vector3 forward = car.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 dollPosition = chaseDoll != null ? chaseDoll.position : car.position - forward * 35f;
            Vector3 firstShot = dollPosition + forward * 3.2f + Vector3.up * 2f;
            Quaternion firstRotation = Quaternion.LookRotation(
                (dollPosition + Vector3.up * 1.1f) - firstShot, Vector3.up);
            yield return MoveCameraTo(firstShot, firstRotation, 1.0f, cameraLocalFov);
            float screamShotTime = 0f;
            while (screamShotTime < 2.5f)
            {
                KeepCarRolling();
                screamShotTime += Time.unscaledDeltaTime;
                yield return null;
            }

            float elapsed = 0f;
            const float followDuration = 4.2f;
            Vector3 startPosition = gameplayCamera.transform.position;
            Quaternion startRotation = gameplayCamera.transform.rotation;
            while (elapsed < followDuration && gameplayCamera != null && car != null)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / followDuration);
                Vector3 carForward = car.forward;
                carForward.y = 0f;
                carForward.Normalize();
                Vector3 followPosition = car.position - carForward * 8f + Vector3.up * 4.5f;
                Quaternion followRotation = Quaternion.LookRotation(car.position + Vector3.up * 1.2f - followPosition,
                    Vector3.up);
                gameplayCamera.transform.SetPositionAndRotation(Vector3.Lerp(startPosition, followPosition, t),
                    Quaternion.Slerp(startRotation, followRotation, t));
                gameplayCamera.fieldOfView = Mathf.Lerp(cameraShotFov, 58f, t);
                KeepCarRolling();
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        else
        {
            // Keep the vehicle moving in XR; never move the tracked headset camera.
            float elapsed = 0f;
            while (elapsed < 3.5f)
            {
                KeepCarRolling();
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // Leave the cinematic camera detached and following the moving car while the credits roll.
        creditsScrollY = Screen.height + 40f;
        creditsComplete = false;
        endingStingersPlayed = false;
        endingCameraElapsed = 0f;
        phase = Phase.EndingCredits;
    }

    void KeepCarRolling()
    {
        if (!endingAutopilotStarted || endingVehicleTransform == null) return;

        // Advance monotonically along the generated centerline. Re-projecting to the nearest
        // segment every frame can jump to a nearby segment on a bend and make the car reverse.
        // Kinematic movement prevents MVC steering, suspension impulses, and collisions during credits.
        if (roadSpawner == null) roadSpawner = FindFirstObjectByType<RoadSpawner>();
        Vector3 roadPoint = Vector3.zero, roadForward = Vector3.zero;
        endingRoadDistance += 8f * Time.unscaledDeltaTime;
        bool hasRoad = roadSpawner != null && roadSpawner.TryGetRoadPoseAtDistance(
            endingRoadDistance, out roadPoint, out roadForward);
        if (hasRoad)
            endingDriveForward = Vector3.Slerp(endingDriveForward, roadForward,
                Mathf.Clamp01(Time.unscaledDeltaTime * 2f)).normalized;

        endingDriveRotation = Quaternion.LookRotation(endingDriveForward, Vector3.up);
        Vector3 nextPosition;
        if (hasRoad)
        {
            nextPosition = roadPoint + Vector3.up * endingCarHeightOffset;
        }
        else
        {
            nextPosition = endingVehicleTransform.position + endingDriveForward * (8f * Time.unscaledDeltaTime);
        }
        endingVehicleTransform.SetPositionAndRotation(nextPosition, endingDriveRotation);
    }

    void BeginEndingAutopilot()
    {
        if (endingAutopilotStarted || car == null) return;
        endingAutopilotStarted = true;
        endingDriveForward = car.forward;
        endingDriveForward.y = 0f;
        if (endingDriveForward.sqrMagnitude < 0.001f) endingDriveForward = Vector3.forward;
        endingDriveForward.Normalize();
        Vector3 startRoadPoint = Vector3.zero, startRoadForward = Vector3.zero;
        if (roadSpawner == null) roadSpawner = FindFirstObjectByType<RoadSpawner>();
        bool foundStartingRoad = roadSpawner != null && roadSpawner.TryFindRoadDistance(
            car.position, endingDriveForward, out endingRoadDistance, out startRoadPoint, out startRoadForward);
        if (foundStartingRoad)
        {
            endingDriveForward = startRoadForward;
            endingCarHeightOffset = car.position.y - startRoadPoint.y;
        }
        else endingCarHeightOffset = 0f;

        endingVehicleTransform = carBody != null && carBody.transform.IsChildOf(car)
            ? car
            : carBody != null && car.IsChildOf(carBody.transform) ? carBody.transform : car;
        endingDriveRotation = Quaternion.LookRotation(endingDriveForward, Vector3.up);
        endingVehicleTransform.rotation = endingDriveRotation;

        if (carBody != null)
        {
            carBody.linearVelocity = Vector3.zero;
            carBody.angularVelocity = Vector3.zero;
            carBody.isKinematic = true;
        }

        // Keep MVC's scene-level VehicleManager enabled. Its UI and vehicle-light systems rely
        // on it even while the rigidbody is kinematic for this non-interactive cinematic.
    }

    void CacheAndDetachCamera()
    {
        if (gameplayCamera == null) return;
        cameraParent = gameplayCamera.transform.parent;
        cameraLocalPosition = gameplayCamera.transform.localPosition;
        cameraLocalRotation = gameplayCamera.transform.localRotation;
        cameraLocalFov = gameplayCamera.fieldOfView;
        cameraShotFov = Mathf.Clamp(cameraLocalFov + 2f, 50f, 75f);
        gameplayCamera.transform.SetParent(null, true);
    }

    IEnumerator MoveCameraTo(Vector3 position, Quaternion rotation, float duration, float targetFov)
    {
        if (gameplayCamera == null) yield break;
        Vector3 fromPosition = gameplayCamera.transform.position;
        Quaternion fromRotation = gameplayCamera.transform.rotation;
        float fromFov = gameplayCamera.fieldOfView;
        float elapsed = 0f;
        while (elapsed < duration && gameplayCamera != null)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / Mathf.Max(0.01f, duration));
            gameplayCamera.transform.SetPositionAndRotation(Vector3.Lerp(fromPosition, position, t),
                Quaternion.Slerp(fromRotation, rotation, t));
            gameplayCamera.fieldOfView = Mathf.Lerp(fromFov, targetFov, t);
            if (phase == Phase.EndingCinematic) KeepCarRolling();
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        if (gameplayCamera != null)
            gameplayCamera.transform.SetPositionAndRotation(position, rotation);
    }

    IEnumerator RestoreCamera(float duration)
    {
        if (gameplayCamera == null) yield break;
        Vector3 fromPosition = gameplayCamera.transform.position;
        Quaternion fromRotation = gameplayCamera.transform.rotation;
        Vector3 seatPosition = cameraParent != null ? cameraParent.TransformPoint(cameraLocalPosition) : cameraLocalPosition;
        Quaternion seatRotation = cameraParent != null ? cameraParent.rotation * cameraLocalRotation : cameraLocalRotation;
        float fromFov = gameplayCamera.fieldOfView;
        float elapsed = 0f;
        while (elapsed < duration && gameplayCamera != null)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / Mathf.Max(0.01f, duration));
            gameplayCamera.transform.SetPositionAndRotation(Vector3.Lerp(fromPosition, seatPosition, t),
                Quaternion.Slerp(fromRotation, seatRotation, t));
            gameplayCamera.fieldOfView = Mathf.Lerp(fromFov, cameraLocalFov, t);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        if (gameplayCamera != null)
        {
            gameplayCamera.transform.SetParent(cameraParent, false);
            gameplayCamera.transform.localPosition = cameraLocalPosition;
            gameplayCamera.transform.localRotation = cameraLocalRotation;
            gameplayCamera.fieldOfView = cameraLocalFov;
        }
        movingCameraForCinematic = false;
    }

    IEnumerator TriggerSafeRouteDeath()
    {
        // Let the car enter the branch before the forced attack begins.
        yield return new WaitForSecondsRealtime(0.4f);
        if (director != null) director.BeginForcedRouteDeath();
    }

    void OnGUI()
    {
        bool showChaseWarning = phase == Phase.ChaseCinematic || phase == Phase.ChaseHeadStart ||
                                phase == Phase.ChaseRunning;
        if (phase != Phase.Radio && phase != Phase.Cinematic && phase != Phase.AwaitingRoute &&
            !showChaseWarning && phase != Phase.EndingCredits) return;
        float scale = Mathf.Clamp(Screen.height / 900f, 0.75f, 1.35f);
        GUIStyle style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(22f * scale),
            fontStyle = FontStyle.Bold,
            wordWrap = true,
            normal = { textColor = Color.white }
        };

        if (phase == Phase.Radio)
        {
            Rect panel = new Rect(Screen.width * 0.06f, Screen.height * 0.75f, Screen.width * 0.88f, Screen.height * 0.18f);
            GUI.Box(panel, GUIContent.none);
            GUI.Label(panel, subtitle, style);
        }
        else if (phase == Phase.Cinematic)
        {
            Rect panel = new Rect(Screen.width * 0.12f, Screen.height * 0.78f, Screen.width * 0.76f, 70f * scale);
            GUI.Box(panel, GUIContent.none);
            GUI.Label(panel, "Make Your Choice, Your Life May Depend On It", style);
        }
        else if (phase == Phase.AwaitingRoute)
        {
            GUI.Label(new Rect(Screen.width * 0.12f, Screen.height * 0.08f, Screen.width * 0.76f, 52f * scale),
                "LEFT ROAD: SAFE     •     KEEP STRAIGHT: NOT SAFE", style);
        }
        else if (showChaseWarning)
        {
            Rect panel = new Rect(Screen.width * 0.08f, Screen.height * 0.06f, Screen.width * 0.84f,
                Screen.height * 0.22f);
            GUI.Box(panel, GUIContent.none);
            GUI.Label(new Rect(panel.x + 14f, panel.y + 8f, panel.width - 28f, panel.height * 0.62f),
                chaseWarning, style);
            string distance = float.IsInfinity(chaseDistance) ? "?" : Mathf.CeilToInt(chaseDistance).ToString();
            string status = phase == Phase.ChaseHeadStart ? "HEAD START — DRIVE NOW!" :
                chaseDistance < 9f ? "SHE IS RIGHT BEHIND YOU — DRIVE!" :
                chaseDistance < 18f ? "SHE IS CLOSING IN — KEEP GOING!" : "KEEP DRIVING — SHE IS STILL CHASING";
            GUIStyle distanceStyle = new GUIStyle(style)
            {
                fontSize = Mathf.RoundToInt(20f * scale),
                normal = { textColor = chaseDistance < 12f ? new Color(1f, 0.25f, 0.2f) : Color.white }
            };
            GUI.Label(new Rect(panel.x + 10f, panel.y + panel.height * 0.65f, panel.width - 20f,
                panel.height * 0.28f), status + "     •     " + distance + " m", distanceStyle);
        }
        else if (phase == Phase.EndingCredits)
        {
            float rowHeight = 54f * scale;
            for (int i = 0; i < endingCredits.Length; i++)
            {
                float y = creditsScrollY + i * rowHeight;
                if (y < -rowHeight || y > Screen.height) continue;
                bool title = i == 0;
                bool section = i == 3;
                GUIStyle creditStyle = new GUIStyle(style)
                {
                    fontSize = Mathf.RoundToInt((title ? 38f : section ? 25f : 21f) * scale),
                    normal = { textColor = title ? new Color(1f, 0.22f, 0.18f) : Color.white }
                };
                GUI.Label(new Rect(Screen.width * 0.15f, y, Screen.width * 0.7f, rowHeight),
                    endingCredits[i], creditStyle);
            }

            if (creditsComplete)
            {
                GUIStyle messageStyle = new GUIStyle(style)
                {
                    fontSize = Mathf.RoundToInt(26f * scale),
                    normal = { textColor = new Color(1f, 0.88f, 0.7f) }
                };
                Rect panel = new Rect(Screen.width * 0.15f, Screen.height * 0.29f,
                    Screen.width * 0.7f, Screen.height * 0.3f);
                GUI.Box(panel, GUIContent.none);
                GUI.Label(new Rect(panel.x + 20f, panel.y + 20f, panel.width - 40f, panel.height * 0.62f),
                    "You beat her! But Dont Forget She wont ever stop coming for You!!!", messageStyle);
                if (GUI.Button(new Rect(Screen.width * 0.38f, Screen.height * 0.62f,
                    Screen.width * 0.24f, 56f * scale), "PLAY AGAIN"))
                {
                    Time.timeScale = 1f;
                    SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                }
            }
        }
    }

    void OnDestroy()
    {
        if (carWasStopped && carBody != null && phase != Phase.Complete && phase != Phase.SafeRoute)
            carBody.constraints = savedCarConstraints;
        if (gameplayCamera != null && movingCameraForCinematic && cameraParent != null && gameplayCamera.transform.parent == null)
        {
            gameplayCamera.transform.SetParent(cameraParent, false);
            gameplayCamera.transform.localPosition = cameraLocalPosition;
            gameplayCamera.transform.localRotation = cameraLocalRotation;
            gameplayCamera.fieldOfView = cameraLocalFov;
        }
        if (endingMusicSource != null) endingMusicSource.Stop();
    }
}
