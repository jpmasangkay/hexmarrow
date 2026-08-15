using System.Collections;
using UnityEngine;

/// <summary>
/// SpikeTrap — Telegraphs prior to popping spikes, supports staggered timing,
/// transparent floor cutouts, and triggers camera shake on damage.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class SpikeTrap : MonoBehaviour
{
    [Header("Timings")]
    public float initialDelay = 0f;
    public float retractedDuration = 2.0f;
    public float warningDuration = 0.4f;
    public float extendedDuration = 1.2f;

    [Header("Telegraph Warning Decal")]
    public Sprite warningDecalSprite;
    public Color warningColor = new Color(1f, 0.3f, 0.2f, 0.7f);

    [Header("Damage")]
    public int damageAmount = 1;

    private Animator _animator;
    private Collider2D _triggerCollider;
    private SpriteRenderer _warningSR;
    private bool _isExtended = false;
    private static readonly int HashExtend = Animator.StringToHash("Extend");
    private static readonly int HashRetract = Animator.StringToHash("Retract");

    private bool HasParam(int hash)
    {
        if (_animator == null || _animator.runtimeAnimatorController == null) return false;
        foreach (AnimatorControllerParameter p in _animator.parameters)
            if (p.nameHash == hash) return true;
        return false;
    }

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _triggerCollider = GetComponent<Collider2D>();
        if (_triggerCollider != null)
            _triggerCollider.isTrigger = true;

        CreateWarningDecalObject();
    }

    private void Start()
    {
        StartCoroutine(SpikeCycleRoutine());
    }

    private void CreateWarningDecalObject()
    {
        var warningGO = new GameObject("SpikeWarningDecal");
        warningGO.transform.SetParent(transform, false);
        warningGO.transform.localPosition = Vector3.zero;

        _warningSR = warningGO.AddComponent<SpriteRenderer>();
        _warningSR.sortingLayerName = "Default";
        _warningSR.sortingOrder = -9; // Floor level under spikes
        _warningSR.color = new Color(warningColor.r, warningColor.g, warningColor.b, 0f);

        if (warningDecalSprite != null)
            _warningSR.sprite = warningDecalSprite;
    }

    private IEnumerator SpikeCycleRoutine()
    {
        if (initialDelay > 0f)
            yield return new WaitForSeconds(initialDelay);

        while (true)
        {
            // 1. Retracted state
            _isExtended = false;
            if (HasParam(HashRetract))
                _animator.SetTrigger(HashRetract);
            if (_warningSR != null)
                _warningSR.color = new Color(warningColor.r, warningColor.g, warningColor.b, 0f);

            yield return new WaitForSeconds(retractedDuration);

            // 2. Telegraph Warning (0.3–0.5s before popping)
            float warningTimer = 0f;
            while (warningTimer < warningDuration)
            {
                warningTimer += Time.deltaTime;
                float alpha = Mathf.PingPong(warningTimer * 8f, 1f) * warningColor.a;
                if (_warningSR != null)
                    _warningSR.color = new Color(warningColor.r, warningColor.g, warningColor.b, alpha);
                yield return null;
            }

            // 3. Spikes Pop / Extend
            _isExtended = true;
            if (HasParam(HashExtend))
                _animator.SetTrigger(HashExtend);
            if (_warningSR != null)
                _warningSR.color = new Color(warningColor.r, warningColor.g, warningColor.b, 0f);

            yield return new WaitForSeconds(extendedDuration);
        }
    }

    private float _lastDamageTime = 0f;

    private void OnTriggerStay2D(Collider2D collision)
    {
        if (!_isExtended) return;

        var player = collision.GetComponent<PlayerController>();
        if (player != null && Time.time >= _lastDamageTime + 0.8f)
        {
            _lastDamageTime = Time.time;
            player.TakeDamage(damageAmount);

            var camFollow = Object.FindAnyObjectByType<CameraFollow>();
            if (camFollow != null)
            {
                camFollow.TriggerShake(0.2f, 0.14f);
            }
        }
    }
}
