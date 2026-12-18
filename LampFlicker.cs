using UnityEngine;

/// <summary>
/// Added automatically to every street lamp by HorrorWorld.
/// Lets the lamp flicker in short random bursts (and now and then die for a couple of seconds)
/// and be switched on/off by the manager.
/// </summary>
public class LampFlicker : MonoBehaviour
{
    Light lamp;
    Renderer bulb;
    Color emission;
    float baseIntensity;
    bool flickers;
    bool allowed;
    bool blackout;
    System.Random rnd;
    MaterialPropertyBlock block;
    float nextBurst, burstEnd, nextStep;
    float current = 1f;
    float applied = -1f;
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    public void Init(Light l, Renderer b, Color emissionColor, bool canFlicker)
    {
        lamp = l;
        bulb = b;
        emission = emissionColor;
        flickers = canFlicker;
        baseIntensity = l != null ? l.intensity : 0f;
        rnd = new System.Random(GetEntityId().GetHashCode());
        block = new MaterialPropertyBlock();
        nextBurst = Time.time + 1f + (float)rnd.NextDouble() * 6f;
    }

    public void SetLightEnabled(bool on)
    {
        if (lamp == null) return;
        allowed = on;
        if (!on)
        {
            lamp.enabled = false;
            return;
        }
        Apply(current, true);
    }

    void Update()
    {
        if (!flickers || lamp == null || !allowed) return;

        float t = Time.time;
        if (t >= nextBurst)
        {
            // about 1 in 5 bursts is a long blackout with a few weak sparks
            blackout = rnd.NextDouble() < 0.2;
            float len = blackout
                ? 1.5f + (float)rnd.NextDouble() * 2f
                : 0.3f + (float)rnd.NextDouble() * 0.9f;
            burstEnd = t + len;
            nextBurst = burstEnd + 2f + (float)rnd.NextDouble() * 7f;
        }

        if (t < burstEnd)
        {
            if (t >= nextStep)
            {
                if (blackout)
                {
                    nextStep = t + 0.08f + (float)rnd.NextDouble() * 0.25f;
                    current = rnd.NextDouble() < 0.12 ? 0.25f + (float)rnd.NextDouble() * 0.5f : 0f;
                }
                else
                {
                    nextStep = t + 0.03f + (float)rnd.NextDouble() * 0.09f;
                    current = rnd.NextDouble() < 0.45 ? 0f : 0.3f + (float)rnd.NextDouble() * 0.7f;
                }
            }
        }
        else
        {
            current = 1f;
        }
        Apply(current, false);
    }

    void Apply(float k, bool force)
    {
        if (!force && Mathf.Approximately(k, applied)) return;
        applied = k;
        lamp.enabled = k > 0.02f;
        lamp.intensity = baseIntensity * k;
        if (bulb != null)
        {
            block.SetColor(EmissionId, emission * k);
            bulb.SetPropertyBlock(block);
        }
    }
}
