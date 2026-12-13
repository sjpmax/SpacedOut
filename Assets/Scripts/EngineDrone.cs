using UnityEngine;

/// <summary>
/// Low engine drone / hull rumble, generated live so it loops forever with no seams and needs
/// no audio file. It adds itself to the scene automatically when you press Play; to tweak it,
/// select "Engine Drone" in the Hierarchy while playing, or add this component to any object
/// yourself (then the automatic one isn't created).
///
/// The pitch follows WorldScroller.travelSpeed, so faster engines will sound faster.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class EngineDrone : MonoBehaviour
{
    [Tooltip("Turn the drone on or off.")]
    public bool playDrone = true;

    [Range(0f, 1f)] public float volume = 0.35f;

    [Tooltip("Base engine note (Hz). Lower = deeper.")]
    [Range(20f, 120f)] public float baseFrequency = 41f;

    [Tooltip("How much the two engines drift out of tune with each other (Hz). Creates the slow wub-wub beat.")]
    [Range(0f, 2f)] public float beatFrequency = 0.35f;

    [Tooltip("How much deep noise rumble sits under the tone.")]
    [Range(0f, 1f)] public float rumbleAmount = 0.6f;

    [Tooltip("Speed of the slow swell in volume (Hz).")]
    [Range(0f, 1f)] public float swellRate = 0.08f;

    [Tooltip("Travel speed that plays the drone at its base pitch.")]
    public float referenceSpeed = 20f;

    // Audio thread state. OnAudioFilterRead runs on the audio thread, so it may only read
    // these plain fields, never the Unity API.
    private int sampleRate = 48000;
    private volatile float speedPitch = 1f;
    private volatile float targetGain;
    private float gain;
    private double phaseA, phaseB, phaseC, phaseSwell;
    private float brown;
    private float lowpass;
    private uint noiseSeed = 22222;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfMissing()
    {
        if (FindFirstObjectByType<EngineDrone>() != null) return;
        new GameObject("Engine Drone").AddComponent<EngineDrone>();
    }

    void Awake()
    {
        sampleRate = AudioSettings.outputSampleRate;

        var source = GetComponent<AudioSource>();
        source.clip = null;          // no file: the sound is generated in OnAudioFilterRead
        source.loop = true;
        source.playOnAwake = true;
        source.spatialBlend = 0f;    // 2D: you're standing on the engines
        source.priority = 0;
        source.Play();
    }

    void Update()
    {
        targetGain = playDrone ? volume : 0f;

        var scroller = FindScroller();
        if (scroller != null && referenceSpeed > 0.01f)
            speedPitch = Mathf.Clamp(scroller.travelSpeed / referenceSpeed, 0.25f, 3f);
    }

    private WorldScroller cachedScroller;
    private WorldScroller FindScroller()
    {
        if (cachedScroller == null) cachedScroller = FindFirstObjectByType<WorldScroller>();
        return cachedScroller;
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        double twoPi = System.Math.PI * 2.0;
        double dt = 1.0 / sampleRate;
        double fA = baseFrequency * speedPitch;
        double fB = fA + beatFrequency;   // second engine, slightly out of tune
        double fC = fA * 0.5;             // sub-octave for weight
        float rumble = rumbleAmount;
        float tg = targetGain;

        for (int i = 0; i < data.Length; i += channels)
        {
            // Smooth volume changes so toggling never clicks.
            gain += (tg - gain) * 0.0005f;

            phaseA += fA * dt; if (phaseA >= 1.0) phaseA -= 1.0;
            phaseB += fB * dt; if (phaseB >= 1.0) phaseB -= 1.0;
            phaseC += fC * dt; if (phaseC >= 1.0) phaseC -= 1.0;
            phaseSwell += swellRate * dt; if (phaseSwell >= 1.0) phaseSwell -= 1.0;

            // Tone: two detuned engines plus a few soft harmonics and a sub.
            float a = (float)System.Math.Sin(twoPi * phaseA);
            float b = (float)System.Math.Sin(twoPi * phaseB);
            float tone = 0.45f * a + 0.45f * b
                       + 0.18f * (float)System.Math.Sin(twoPi * phaseA * 2.0)
                       + 0.08f * (float)System.Math.Sin(twoPi * phaseB * 3.0)
                       + 0.35f * (float)System.Math.Sin(twoPi * phaseC);

            // Rumble: brown noise through a gentle low-pass.
            noiseSeed = noiseSeed * 1664525u + 1013904223u;
            float white = (noiseSeed >> 9) * (1f / 8388608f) * 2f - 1f;
            brown = Mathf.Clamp(brown + white * 0.02f, -1f, 1f) * 0.999f;
            lowpass += (brown - lowpass) * 0.02f;

            float swell = 0.85f + 0.15f * (float)System.Math.Sin(twoPi * phaseSwell);
            float sample = (tone * 0.35f + lowpass * 2.5f * rumble) * swell * gain;
            sample = sample / (1f + Mathf.Abs(sample)); // soft clip, keeps it warm

            for (int c = 0; c < channels; c++)
                data[i + c] = sample;
        }
    }
}
