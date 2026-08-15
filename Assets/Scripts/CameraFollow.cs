using UnityEngine;

/// <summary>
/// Smooth camera follow for a 2D top-down game with bounds clamping, pixel snapping,
/// screen shake support, and smooth orthographic zoom transitions.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("The transform to follow. Auto-finds 'Player' tag if left empty.")]
    public Transform target;

    [Header("Follow Settings")]
    [Tooltip("How quickly the camera catches up to the target. Higher = snappier.")]
    [Range(1f, 20f)]
    public float smoothSpeed = 6f;

    [Tooltip("World-space offset applied to the camera relative to the target.")]
    public Vector3 offset = new Vector3(0f, 0f, -10f);

    [Header("Room Bounds Clamping")]
    [Tooltip("Enable to prevent the camera from showing outside the room.")]
    public bool useBounds = true;

    public Vector2 boundsMin = new Vector2(-28f, -28f);
    public Vector2 boundsMax = new Vector2(28f, 28f);

    [Header("Zoom & Shake")]
    public float defaultOrthoSize = 5f;
    public float zoomSpeed = 2.5f;

    private Camera _cam;
    private float _targetOrthoSize;
    private float _shakeDuration;
    private float _shakeAmplitude;

    private void Awake()
    {
        _cam = GetComponent<Camera>();
        if (_cam != null)
        {
            defaultOrthoSize = _cam.orthographicSize;
            _targetOrthoSize = defaultOrthoSize;
        }

        var player = GameObject.FindWithTag("Player");
        if (player != null)
            transform.position = ClampedPosition(player.transform.position + offset);
    }

    private void Start()
    {
        if (target == null)
        {
            var player = GameObject.FindWithTag("Player");
            if (player != null)
                target = player.transform;
        }

        if (target != null)
            transform.position = ClampedPosition(target.position + offset);
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // Smooth Orthographic Zoom
        if (_cam != null && Mathf.Abs(_cam.orthographicSize - _targetOrthoSize) > 0.01f)
        {
            _cam.orthographicSize = Mathf.Lerp(_cam.orthographicSize, _targetOrthoSize, Time.deltaTime * zoomSpeed);
        }

        Vector3 desiredPosition = target.position + offset;

        // Smooth position follow
        Vector3 smoothed = Vector3.Lerp(
            transform.position,
            desiredPosition,
            1f - Mathf.Exp(-smoothSpeed * Time.deltaTime));

        Vector3 clamped = ClampedPosition(smoothed);

        // Screen Shake offset calculation
        if (_shakeDuration > 0f)
        {
            _shakeDuration -= Time.deltaTime;
            Vector3 shakeOffset = Random.insideUnitCircle * _shakeAmplitude;
            clamped += shakeOffset;
        }

        transform.position = PixelSnap(clamped);
    }

    /// <summary>Triggers a short camera screen shake.</summary>
    public void TriggerShake(float duration = 0.15f, float amplitude = 0.08f)
    {
        _shakeDuration = duration;
        _shakeAmplitude = amplitude;
    }

    /// <summary>Sets a target orthographic zoom (e.g. 5–10% zoom-in for boss/shrine rooms).</summary>
    public void SetTargetZoom(float targetSize)
    {
        _targetOrthoSize = targetSize;
    }

    public void ResetZoom()
    {
        _targetOrthoSize = defaultOrthoSize;
    }

    private Vector3 ClampedPosition(Vector3 pos)
    {
        if (!useBounds || _cam == null) return pos;

        float halfH = _cam.orthographicSize;
        float halfW = halfH * _cam.aspect;

        float x = Mathf.Clamp(pos.x, boundsMin.x + halfW, boundsMax.x - halfW);
        float y = Mathf.Clamp(pos.y, boundsMin.y + halfH, boundsMax.y - halfH);
        return new Vector3(x, y, pos.z);
    }

    private Vector3 PixelSnap(Vector3 pos)
    {
        if (_cam == null) return pos;
        float ppu = Screen.height / (2f * _cam.orthographicSize);
        float x = Mathf.Round(pos.x * ppu) / ppu;
        float y = Mathf.Round(pos.y * ppu) / ppu;
        return new Vector3(x, y, pos.z);
    }
}
