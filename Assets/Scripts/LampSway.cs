using UnityEngine;

/// <summary>
/// Gentle swing and flicker for the fishing-pole lamp (and anything else hanging off a line).
/// Put it on the pivot the line hangs from; the light can sit anywhere underneath.
/// </summary>
public class LampSway : MonoBehaviour
{
    [Tooltip("How far the line swings, in degrees.")]
    public float swingDegrees = 4f;
    [Tooltip("Seconds per full swing.")]
    public float swingPeriod = 3.4f;

    [Tooltip("Optional light to flicker a little, like a cheap salvaged bulb.")]
    public Light lamp;
    [Range(0f, 0.3f)] public float flicker = 0.04f;

    Quaternion baseRotation;
    float baseIntensity;
    float seed;

    void Awake()
    {
        baseRotation = transform.localRotation;
        if (lamp != null) baseIntensity = lamp.intensity;
        seed = Random.value * 100f;
    }

    void Update()
    {
        float t = Time.time * Mathf.PI * 2f / Mathf.Max(0.1f, swingPeriod);
        float x = Mathf.Sin(t) * swingDegrees;
        float z = Mathf.Sin(t * 0.63f + 1.3f) * swingDegrees * 0.5f;
        transform.localRotation = baseRotation * Quaternion.Euler(x, 0f, z);

        if (lamp != null && flicker > 0f)
        {
            float n = Mathf.PerlinNoise(seed, Time.time * 7f) - 0.5f;
            lamp.intensity = baseIntensity * (1f + n * 2f * flicker);
        }
    }
}
