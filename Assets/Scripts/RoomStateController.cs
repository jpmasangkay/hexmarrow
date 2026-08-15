using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// RoomStateController — Manages room entry detection, dynamic lighting color blending,
/// persistent torch state, secret room lever gating, vignette updates, and camera zoom.
/// </summary>
public class RoomStateController : MonoBehaviour
{
    public RoomLightProfile currentProfile;
    public float blendDuration = 1.2f;

    private static readonly HashSet<int> s_ClearedRoomIndices = new HashSet<int>();
    private Light2D _globalLight;
    private Volume _volume;
    private Vignette _vignette;
    private CameraFollow _camFollow;
    private Transform _playerTransform;
    private Coroutine _blendRoutine;

    private void Start()
    {
        var player = GameObject.FindWithTag("Player");
        if (player != null)
            _playerTransform = player.transform;

        _camFollow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        FindLightingComponents();
    }

    private void FindLightingComponents()
    {
        var lights = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include);
        foreach (var l in lights)
        {
            if (l.lightType == Light2D.LightType.Global)
            {
                _globalLight = l;
                break;
            }
        }

        _volume = Object.FindAnyObjectByType<Volume>();
        if (_volume != null && _volume.profile != null)
        {
            _volume.profile.TryGet<Vignette>(out _vignette);
        }
    }

    public void OnEnterRoom(int roomIndex, RoomType roomType, BoundsInt roomBounds)
    {
        bool wasVisited = s_ClearedRoomIndices.Contains(roomIndex);
        s_ClearedRoomIndices.Add(roomIndex);

        var profile = RoomLightProfile.CreateDefault(roomType);
        ApplyRoomProfile(profile);

        // Camera zoom on boss/shrine rooms
        if (_camFollow != null)
        {
            if (roomType == RoomType.Boss || roomType == RoomType.Shrine)
                _camFollow.SetTargetZoom(_camFollow.defaultOrthoSize * 0.92f); // 8% zoom in
            else
                _camFollow.ResetZoom();
        }

        // Persist torch states if visited
        if (wasVisited)
        {
            SetRoomTorchesLit(roomBounds, true);
        }
    }

    public void ApplyRoomProfile(RoomLightProfile newProfile)
    {
        if (newProfile == null) return;
        if (_blendRoutine != null)
            StopCoroutine(_blendRoutine);

        _blendRoutine = StartCoroutine(BlendLightingProfileRoutine(newProfile));
    }

    private IEnumerator BlendLightingProfileRoutine(RoomLightProfile targetProfile)
    {
        if (_globalLight == null) FindLightingComponents();

        Color startColor = _globalLight != null ? _globalLight.color : Color.gray;
        float startIntensity = _globalLight != null ? _globalLight.intensity : 0.28f;
        float startVignette = _vignette != null ? _vignette.intensity.value : 0.2f;

        float elapsed = 0f;
        while (elapsed < blendDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / blendDuration);

            if (_globalLight != null)
            {
                _globalLight.color = Color.Lerp(startColor, targetProfile.globalLightColor, t);
                _globalLight.intensity = Mathf.Lerp(startIntensity, targetProfile.globalLightIntensity, t);
            }

            if (_vignette != null)
            {
                _vignette.intensity.value = Mathf.Lerp(startVignette, targetProfile.vignetteIntensity, t);
            }

            yield return null;
        }

        currentProfile = targetProfile;
    }

    private void SetRoomTorchesLit(BoundsInt bounds, bool lit)
    {
        var flickers = Object.FindObjectsByType<TorchFlicker>(FindObjectsInactive.Include);
        foreach (var tf in flickers)
        {
            Vector3 pos = tf.transform.position;
            if (bounds.Contains(new Vector3Int(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y), 0)))
            {
                tf.gameObject.SetActive(lit);
            }
        }
    }
}
