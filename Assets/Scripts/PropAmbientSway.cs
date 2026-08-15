using UnityEngine;

/// <summary>
/// PropAmbientSway — Provides subtle, organic ambient motion for decor props
/// such as sways on cobwebs, wall banners, or breathing dust motes.
/// </summary>
public class PropAmbientSway : MonoBehaviour
{
    [Header("Sway Settings")]
    public float swayAngle = 3.5f;
    public float swaySpeed = 1.2f;
    public float scalePulse = 0.03f;

    private float _timeOffset;
    private Quaternion _initialRotation;
    private Vector3 _initialScale;

    private void Awake()
    {
        _timeOffset = Random.Range(0f, 100f);
        _initialRotation = transform.localRotation;
        _initialScale = transform.localScale;
    }

    private void Update()
    {
        float t = Time.time * swaySpeed + _timeOffset;
        
        // Gentle rotation sway (Z-axis)
        float angle = Mathf.Sin(t) * swayAngle;
        transform.localRotation = _initialRotation * Quaternion.Euler(0f, 0f, angle);

        // Micro scale pulse
        if (scalePulse > 0f)
        {
            float pulse = Mathf.Sin(t * 1.5f) * scalePulse;
            transform.localScale = _initialScale * (1f + pulse);
        }
    }
}
