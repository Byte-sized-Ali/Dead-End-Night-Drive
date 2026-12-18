using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Goes on the DRIVER camera (the one inside the car).
// DriverCameraSwitch calls EnterVR() when the zoom into the car is finished.
// Trinus CBVR already splits the screen into two eyes, so this script does NOT split anything.
// It only turns the camera when you move your head (Trinus sends head movement as mouse movement).
public class VRMode : MonoBehaviour
{
    public float lookSpeed = 0.1f;         // head look sensitivity, tune this

    bool active;
    float yaw, pitch;

    public bool IsActive { get { return active; } }

    public void EnterVR()
    {
        if (active) return;
        active = true;
        Cursor.lockState = CursorLockMode.Locked;   // mouse can't hit the screen edge
    }

    void Update()
    {
        if (!active) return;

        // head look from mouse movement
        Vector2 d = GetMouseDelta();
        yaw += d.x * lookSpeed;
        pitch -= d.y * lookSpeed;
        pitch = Mathf.Clamp(pitch, -60f, 60f);
        yaw = Mathf.Clamp(yaw, -120f, 120f);   // you are sitting in a seat
        transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    Vector2 GetMouseDelta()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null) return Mouse.current.delta.ReadValue();
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
#else
        return Vector2.zero;
#endif
    }
}
