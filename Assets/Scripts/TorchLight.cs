using UnityEngine;

/// <summary>
/// TorchLight — Compatibility wrapper for TorchFlicker.
/// Automatically forwards configuration to TorchFlicker to prevent dual-noise component conflict.
/// </summary>
public class TorchLight : MonoBehaviour
{
    private void Awake()
    {
        var flicker = GetComponent<TorchFlicker>();
        if (flicker == null)
        {
            gameObject.AddComponent<TorchFlicker>();
        }
        // Self-destruct helper wrapper so only single TorchFlicker runs on Update
        Destroy(this);
    }
}
