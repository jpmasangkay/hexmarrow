using UnityEngine;

/// <summary>
/// DynamicYSort — Dynamically updates SpriteRenderer.sortingOrder based on world Y position
/// so game objects, wall items, characters, and props layer correctly relative to each other.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class DynamicYSort : MonoBehaviour
{
    [Tooltip("Sorting order multiplier relative to Y position (default 100).")]
    public int precision = 100;

    [Tooltip("Manual sorting order offset (e.g. +10 for wall torches mounted higher up).")]
    public int sortingOffset = 0;

    [Tooltip("If true, only calculates sorting order once on Start (for static props).")]
    public bool isStatic = false;

    private SpriteRenderer _sr;

    private void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        UpdateSortingOrder();
    }

    private void Start()
    {
        UpdateSortingOrder();
        if (isStatic)
            enabled = false;
    }

    private void LateUpdate()
    {
        if (!isStatic)
        {
            UpdateSortingOrder();
        }
    }

    public void UpdateSortingOrder()
    {
        if (_sr != null)
        {
            _sr.sortingOrder = -(int)(transform.position.y * precision) + sortingOffset;
        }
    }
}
