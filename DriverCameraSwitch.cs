using UnityEngine;
using UnityEngine.Rendering.Universal;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Outside cinematic camera at the start, then first person inside the car.
///
/// 1) At the start the game shows the OUTSIDE camera (the cool camera that moves around the car).
///    Nothing in your existing setup is changed.
/// 2) When the player presses W (or Up arrow, or the right trigger on a controller), the view zooms
///    from where the outside camera is, into the car, to the driver's head.
/// 3) From then on the game is in first person, inside the car.
///
/// Put this on ONE empty GameObject (for example "CameraSwitcher").
/// </summary>
public class DriverCameraSwitch : MonoBehaviour
{
    [Header("Cameras")]
    [Tooltip("The outside camera that plays the intro. Leave empty to use the camera that is the Main Camera when the game starts.")]
    public Camera cinematicCamera;

    [Tooltip("The camera inside the car. It must be a child of the DriverView object (the empty object at the driver's head).")]
    public Camera driverCamera;

    [Tooltip("The empty object at the driver's head. Leave empty to use the parent of the Driver Camera.")]
    public Transform driverView;

    [Header("The zoom")]
    [Tooltip("Seconds the zoom into the car takes.")]
    public float zoomTime = 1.6f;

    [Tooltip("How the zoom speeds up and slows down.")]
    public AnimationCurve ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Testing")]
    [Tooltip("Tick to skip the intro and start inside the car at once (handy for testing the jumpscare).")]
    public bool skipIntro = false;

    // Set by CinematicTitleMenu while its title screen is waiting for Play.
    [HideInInspector] public bool waitForMenuPlay;
    // Set by the VR button. If true, the screen splits into two eyes after the zoom.
    [HideInInspector] public bool vrMode;

    enum Mode { Outside, Zooming, Inside }
    Mode mode = Mode.Outside;

    Vector3 startPos;
    Quaternion startRot;
    float startFov, insideFov, insideNear;
    float t;

    AudioListener outsideListener, insideListener;

    void Start()
    {
        if (driverCamera == null)
        {
            Debug.LogError("[DriverCameraSwitch] Please drag the camera inside the car into the Driver Camera slot.");
            enabled = false;
            return;
        }
        if (driverView == null) driverView = driverCamera.transform.parent;

        // the inside camera waits, switched off
        insideFov = driverCamera.fieldOfView;
        insideNear = driverCamera.nearClipPlane;
        driverCamera.enabled = false;
        insideListener = driverCamera.GetComponent<AudioListener>();
        if (insideListener == null) insideListener = driverCamera.gameObject.AddComponent<AudioListener>();
        insideListener.enabled = false;

        if (cinematicCamera == null) cinematicCamera = Camera.main;
        if (cinematicCamera == null || cinematicCamera == driverCamera)
        {
            Debug.LogError("[DriverCameraSwitch] Could not find the outside camera. Drag it into the Cinematic Camera slot.");
            enabled = false;
            return;
        }
        outsideListener = cinematicCamera.GetComponent<AudioListener>();

        if (skipIntro)
        {
            zoomTime = 0.05f;
            BeginZoom();
        }
    }

    void Update()
    {
        if (mode == Mode.Outside && !waitForMenuPlay && PressedGo()) BeginZoom();
    }

    // runs after the car has moved this frame, so the camera sticks to the car
    void LateUpdate()
    {
        if (mode != Mode.Zooming) return;

        t += Time.deltaTime / Mathf.Max(0.05f, zoomTime);
        float k = ease.Evaluate(Mathf.Clamp01(t));

        Vector3 targetPos = driverView.position;
        Quaternion targetRot = driverView.rotation;

        driverCamera.transform.SetPositionAndRotation(
            Vector3.Lerp(startPos, targetPos, k),
            Quaternion.Slerp(startRot, targetRot, k));
        driverCamera.fieldOfView = Mathf.Lerp(startFov, insideFov, k);

        if (t >= 1f)
        {
            // VR: now that we are in the seat, split the screen
            if (vrMode)
            {
                VRMode vr = driverCamera.GetComponent<VRMode>();
                if (vr != null) vr.EnterVR();
                else Debug.LogError("[DriverCameraSwitch] Add the VRMode script to the Driver Camera.");
            }
            // arrived: lock the camera to the driver's head
            driverCamera.transform.localPosition = Vector3.zero;
            driverCamera.transform.localRotation = Quaternion.identity;
            driverCamera.fieldOfView = insideFov;
            mode = Mode.Inside;
            Debug.Log("[DriverCameraSwitch] Now in first person.");
        }
    }

    public void StartFromMenu()
    {
        if (mode != Mode.Outside) return;
        waitForMenuPlay = false;
        BeginZoom();
    }

    // called by the VR button (PLAY keeps calling StartFromMenu for PC mode)
    public void StartFromMenuVR()
    {
        vrMode = true;
        StartFromMenu();
    }

    void BeginZoom()
    {
        // remember where the outside camera is right now, so the view does not jump
        startPos = cinematicCamera.transform.position;
        startRot = cinematicCamera.transform.rotation;
        startFov = cinematicCamera.fieldOfView;

        // the inside camera takes over the look of the outside one (clear colour, culling, post effects)
        driverCamera.CopyFrom(cinematicCamera);
        driverCamera.nearClipPlane = insideNear;
        driverCamera.fieldOfView = startFov;
        CopyUrpSettings();
        driverCamera.gameObject.tag = "MainCamera";   // the jumpscare script finds the camera by this tag

        driverCamera.transform.SetPositionAndRotation(startPos, startRot);
        driverCamera.enabled = true;
        cinematicCamera.enabled = false;

        if (outsideListener != null) outsideListener.enabled = false;
        if (insideListener != null) insideListener.enabled = true;

        t = 0f;
        mode = Mode.Zooming;
        Debug.Log("[DriverCameraSwitch] Zooming into the car.");
    }

    // so the fog, bloom and other effects look the same inside the car
    void CopyUrpSettings()
    {
        UniversalAdditionalCameraData src = cinematicCamera.GetUniversalAdditionalCameraData();
        UniversalAdditionalCameraData dst = driverCamera.GetUniversalAdditionalCameraData();
        if (src == null || dst == null) return;

        dst.renderPostProcessing = src.renderPostProcessing;
        dst.antialiasing = src.antialiasing;
        dst.volumeLayerMask = src.volumeLayerMask;
        dst.renderShadows = src.renderShadows;
    }

    static bool PressedGo()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame)) return true;

        Gamepad gp = Gamepad.current;
        if (gp != null && gp.rightTrigger.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) return true;
#endif
        return false;
    }
}
