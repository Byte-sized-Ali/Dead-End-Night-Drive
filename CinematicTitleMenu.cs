using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// A removable title screen over the existing MVC exterior camera orbit. Play hands control to
/// DriverCameraSwitch, which keeps its existing pan into the driver's seat.
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class CinematicTitleMenu : MonoBehaviour
{
    [Header("Title screen")]
    public string gameTitle = "DEAD END";
    public string subtitle = "NIGHT DRIVE";
    [Tooltip("Optional font. If empty, the menu tries the installed Chiller horror font, then falls back if it is unavailable.")]
    public Font titleFont;

    [Header("Menu-only audio")]
    [Tooltip("This loop plays only while the title menu is open. Assign it here in the Inspector.")]
    public AudioClip menuLoop;
    [Range(0f, 1f)] public float menuVolume = 0.65f;
    [Range(0f, 1f)] public float menuAudioFadeSeconds = 0.8f;

    [Header("Start flow")]
    [Tooltip("Freeze the car and mute its own audio until Play is clicked.")]
    public bool holdCarUntilPlay = true;

    bool menuOpen = true;
    bool initialized;
    Rigidbody carBody;
    RigidbodyConstraints savedConstraints;
    Vector3 savedVelocity, savedAngularVelocity;
    AudioSource[] carSources;
    float[] carSourceVolumes;
    AudioSource menuSource;
    float menuAudioLevel = 1f;
    DriverCameraSwitch cameraSwitch;
    GUIStyle titleStyle, subtitleStyle, buttonStyle, footerStyle;
    Font systemHorrorFont;

    void Awake()
    {
        menuOpen = true;
        HorrorAudio.SetTitleMenuActive(true);
        cameraSwitch = FindFirstObjectByType<DriverCameraSwitch>();
        if (cameraSwitch == null) cameraSwitch = gameObject.AddComponent<DriverCameraSwitch>();
        EnsureDriverCamera();
        if (cameraSwitch != null) cameraSwitch.waitForMenuPlay = true;
    }

    void EnsureDriverCamera()
    {
        if (cameraSwitch == null || cameraSwitch.driverCamera != null) return;

        GameObject car = GameObject.Find("2019 VW Golf MK7 GTI");
        if (car == null)
        {
            Debug.LogWarning("[CinematicTitleMenu] Could not find the car to create its driver camera.");
            return;
        }

        Transform view = car.transform.Find("DriverView");
        if (view == null)
        {
            GameObject viewObject = new GameObject("DriverView");
            view = viewObject.transform;
            view.SetParent(car.transform, false);
            view.localPosition = new Vector3(-0.26f, 1.11f, -0.08f);
            view.localRotation = Quaternion.identity;
        }

        GameObject cameraObject = new GameObject("DriverCamera");
        cameraObject.transform.SetParent(view, false);
        Camera cam = cameraObject.AddComponent<Camera>();
        cam.enabled = false;
        cameraObject.AddComponent<AudioListener>().enabled = false;
        cameraObject.AddComponent<UniversalAdditionalCameraData>();
        cameraSwitch.driverView = view;
        cameraSwitch.driverCamera = cam;
        cameraSwitch.cinematicCamera = Camera.main;
    }

    void Start()
    {
        menuSource = new GameObject("MenuAudio").AddComponent<AudioSource>();
        menuSource.transform.SetParent(transform, false);
        menuSource.playOnAwake = false;
        menuSource.loop = true;
        menuSource.spatialBlend = 0f;
        menuSource.volume = 0f;
        if (menuLoop != null)
        {
            menuSource.clip = menuLoop;
            menuSource.Play();
        }
        CacheAndHoldCar();
        initialized = true;
    }

    void Update()
    {
        if (!initialized) return;
        menuAudioLevel = Mathf.MoveTowards(menuAudioLevel, menuOpen ? 1f : 0f,
            Time.unscaledDeltaTime / Mathf.Max(0.05f, menuAudioFadeSeconds));
        if (menuSource != null) menuSource.volume = menuVolume * menuAudioLevel;
        if (menuSource != null && !menuOpen && menuAudioLevel <= 0f && menuSource.isPlaying)
            menuSource.Stop();
    }

    void CacheAndHoldCar()
    {
        GameObject car = GameObject.Find("2019 VW Golf MK7 GTI");
        if (car == null) return;
        carBody = car.GetComponentInParent<Rigidbody>();
        if (carBody == null) carBody = car.GetComponentInChildren<Rigidbody>();
        carSources = car.GetComponentsInChildren<AudioSource>(true);
        carSourceVolumes = new float[carSources.Length];
        for (int i = 0; i < carSources.Length; i++)
        {
            carSourceVolumes[i] = carSources[i] != null ? carSources[i].volume : 0f;
            if (holdCarUntilPlay && carSources[i] != null) carSources[i].volume = 0f;
        }

        if (!holdCarUntilPlay || carBody == null) return;
        savedConstraints = carBody.constraints;
        savedVelocity = carBody.linearVelocity;
        savedAngularVelocity = carBody.angularVelocity;
        carBody.linearVelocity = Vector3.zero;
        carBody.angularVelocity = Vector3.zero;
        carBody.constraints = RigidbodyConstraints.FreezeAll;
    }

    void BeginGame(bool vr = false)
    {
        if (!menuOpen) return;
        menuOpen = false;
        HorrorAudio.SetTitleMenuActive(false);
        if (carBody != null && holdCarUntilPlay)
        {
            carBody.constraints = savedConstraints;
            carBody.linearVelocity = savedVelocity;
            carBody.angularVelocity = savedAngularVelocity;
        }
        if (carSources != null)
        {
            for (int i = 0; i < carSources.Length; i++)
                if (carSources[i] != null) carSources[i].volume = carSourceVolumes[i];
        }

        // VR button: tell DriverCameraSwitch to split the screen after the zoom
        if (vr && cameraSwitch != null) cameraSwitch.vrMode = true;

        if (cameraSwitch != null) cameraSwitch.StartFromMenu();
        else Debug.LogWarning("[CinematicTitleMenu] No DriverCameraSwitch was found. The MVC camera will continue without the driver-seat transition.");
    }

    void OnGUI()
    {
        if (!menuOpen) return;
        EnsureStyles();
        // Keep the game view at its normal lighting. The title sits in a left column with a
        // small shadow for contrast, while MVC's camera showcases the car behind it.
        float left = Screen.width * 0.055f;
        float panelWidth = Mathf.Min(Screen.width * 0.36f, 520f);
        float titleY = Screen.height * 0.28f;
        Rect titleRect = new Rect(left, titleY, panelWidth, 118f);
        Rect subtitleRect = new Rect(left + 3f, titleY + 104f, panelWidth - 4f, 55f);
        DrawShadowLabel(titleRect, gameTitle, titleStyle);
        DrawShadowLabel(subtitleRect, subtitle, subtitleStyle);

        GUI.color = new Color(0.72f, 0.015f, 0.045f, 0.95f);
        GUI.DrawTexture(new Rect(left, titleY + 166f, Mathf.Min(panelWidth * 0.68f, 250f), 3f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float buttonWidth = Mathf.Clamp(Screen.width * 0.17f, 190f, 280f);
        float buttonHeight = Mathf.Clamp(Screen.height * 0.075f, 54f, 76f);
        Rect play = new Rect(left, titleY + 195f, buttonWidth, buttonHeight);
        if (GUI.Button(play, "PLAY", buttonStyle)) BeginGame();
        // second button, directly under PLAY
        Rect vrButton = new Rect(left, play.yMax + 12f, buttonWidth, buttonHeight);
        if (GUI.Button(vrButton, "PLAY VR", buttonStyle)) BeginGame(true);
        DrawShadowLabel(new Rect(left + 2f, vrButton.yMax + 14f, panelWidth, 34f), "A HORROR GAME", footerStyle);
        DrawShadowLabel(new Rect(left + 2f, Screen.height - 55f, panelWidth, 30f), "CLICK PLAY TO BEGIN", footerStyle);
        GUIStyle producerStyle = new GUIStyle(footerStyle) { alignment = TextAnchor.MiddleRight };
        DrawShadowLabel(new Rect(Screen.width * 0.57f, Screen.height - 55f, Screen.width * 0.38f, 30f),
            "Produced By: Ayaan Ahmed and Muhammad Ali", producerStyle);
    }

    static void DrawShadowLabel(Rect rect, string text, GUIStyle style)
    {
        GUIStyle shadow = new GUIStyle(style);
        shadow.normal.textColor = new Color(0f, 0f, 0f, 0.9f);
        GUI.Label(new Rect(rect.x + 3f, rect.y + 4f, rect.width, rect.height), text, shadow);
        GUI.Label(rect, text, style);
    }

    void EnsureStyles()
    {
        if (titleStyle != null) return;
        if (titleFont == null && systemHorrorFont == null)
            systemHorrorFont = Font.CreateDynamicFontFromOSFont(new[] { "Chiller", "Creepster", "Jokerman" }, 64);
        Font displayFont = titleFont != null ? titleFont : (systemHorrorFont != null ? systemHorrorFont : GUI.skin.font);
        titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            font = displayFont,
            fontSize = Mathf.Clamp(Screen.height / 8, 54, 112),
            fontStyle = FontStyle.Bold
        };
        titleStyle.normal.textColor = new Color(0.92f, 0.025f, 0.07f);
        titleStyle.wordWrap = false;
        subtitleStyle = new GUIStyle(titleStyle)
        {
            fontSize = Mathf.Clamp(Screen.height / 22, 24, 42)
        };
        subtitleStyle.normal.textColor = new Color(0.9f, 0.82f, 0.8f);
        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(28, 18, 8, 8),
            font = displayFont,
            fontSize = Mathf.Clamp(Screen.height / 24, 27, 42),
            fontStyle = FontStyle.Bold
        };
        buttonStyle.normal.textColor = new Color(0.96f, 0.84f, 0.82f);
        buttonStyle.hover.textColor = new Color(1f, 0.13f, 0.17f);
        buttonStyle.active.textColor = Color.white;
        buttonStyle.normal.background = MakeTexture(new Color(0.16f, 0.008f, 0.02f, 0.92f));
        buttonStyle.hover.background = MakeTexture(new Color(0.32f, 0.012f, 0.035f, 0.96f));
        buttonStyle.active.background = MakeTexture(new Color(0.5f, 0.015f, 0.045f, 1f));
        footerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            font = displayFont,
            fontSize = Mathf.Clamp(Screen.height / 48, 16, 24),
            fontStyle = FontStyle.Bold
        };
        footerStyle.normal.textColor = new Color(0.86f, 0.055f, 0.1f);
    }

    static Texture2D MakeTexture(Color color)
    {
        Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }

    void OnDisable()
    {
        if (menuOpen) LeaveMenuWithoutStarting();
    }

    void OnDestroy()
    {
        HorrorAudio.SetTitleMenuActive(false);
    }

    void LeaveMenuWithoutStarting()
    {
        menuOpen = false;
        HorrorAudio.SetTitleMenuActive(false);
        if (cameraSwitch != null) cameraSwitch.waitForMenuPlay = false;
        if (carBody != null && holdCarUntilPlay)
        {
            carBody.constraints = savedConstraints;
            carBody.linearVelocity = savedVelocity;
            carBody.angularVelocity = savedAngularVelocity;
        }
        if (carSources != null)
            for (int i = 0; i < carSources.Length; i++)
                if (carSources[i] != null) carSources[i].volume = carSourceVolumes[i];
        if (menuSource != null) menuSource.Stop();
    }
}
