using System.Collections;
using UnityEngine;

/// <summary>
/// EnemyAwareness — Displays Bubbles.png '?' (suspicion) and '!' (full aggro) status icons
/// above the enemy's head with scale-in (~0.2s), hold, and fade out (~1s).
/// </summary>
public class EnemyAwareness : MonoBehaviour
{
    [Header("Bubble Icon Sprites (from Bubbles.png)")]
    public Sprite questionMarkSprite; // ? icon
    public Sprite exclamationMarkSprite; // ! icon

    private GameObject _bubbleGO;
    private SpriteRenderer _bubbleSR;
    private Coroutine _animateRoutine;

    public enum DetectionState
    {
        Idle,
        Suspicious, // '?'
        Aggro       // '!'
    }

    private DetectionState _currentState = DetectionState.Idle;

    private void Awake()
    {
        CreateBubbleObject();
    }

    private void CreateBubbleObject()
    {
        _bubbleGO = new GameObject("AwarenessBubble");
        _bubbleGO.transform.SetParent(transform, false);
        _bubbleGO.transform.localPosition = new Vector3(0f, 0.75f, 0f);

        _bubbleSR = _bubbleGO.AddComponent<SpriteRenderer>();
        _bubbleSR.sortingLayerName = "Default";
        _bubbleSR.sortingOrder = 10;
        _bubbleGO.SetActive(false);
    }

    public void SetState(DetectionState newState)
    {
        if (_currentState == newState) return;
        _currentState = newState;

        if (_animateRoutine != null)
            StopCoroutine(_animateRoutine);

        if (newState == DetectionState.Idle)
        {
            _bubbleGO.SetActive(false);
            return;
        }

        Sprite spriteToUse = (newState == DetectionState.Suspicious) ? questionMarkSprite : exclamationMarkSprite;
        if (spriteToUse != null)
        {
            _bubbleSR.sprite = spriteToUse;
            _animateRoutine = StartCoroutine(AnimateBubbleRoutine());
        }
    }

    private IEnumerator AnimateBubbleRoutine()
    {
        _bubbleGO.SetActive(true);
        _bubbleGO.transform.localScale = Vector3.zero;

        // 1. Scale in (~0.2s)
        float elapsed = 0f;
        float popDuration = 0.2f;
        while (elapsed < popDuration)
        {
            elapsed += Time.deltaTime;
            float scale = Mathf.SmoothStep(0f, 1.2f, elapsed / popDuration);
            _bubbleGO.transform.localScale = new Vector3(scale, scale, 1f);
            yield return null;
        }

        // Bounce back to 1.0 scale
        _bubbleGO.transform.localScale = Vector3.one;

        // 2. Hold (~0.8s)
        yield return new WaitForSeconds(0.8f);

        // 3. Fade out (~0.3s)
        elapsed = 0f;
        float fadeDuration = 0.3f;
        Color startCol = _bubbleSR.color;
        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            float alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);
            _bubbleSR.color = new Color(startCol.r, startCol.g, startCol.b, alpha);
            yield return null;
        }

        _bubbleSR.color = startCol;
        _bubbleGO.SetActive(false);
    }
}
