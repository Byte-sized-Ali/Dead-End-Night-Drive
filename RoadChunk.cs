using UnityEngine;

public class RoadChunk : MonoBehaviour
{
    public Transform exit;
    [HideInInspector] public Vector3[] generatedCenterline;
    [HideInInspector] public float[] generatedDistanceAlong;
    [HideInInspector] public float generatedStartDistance;
}
