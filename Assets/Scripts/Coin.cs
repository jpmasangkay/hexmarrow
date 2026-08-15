using UnityEngine;

[RequireComponent(typeof(CircleCollider2D))]
public class Coin : MonoBehaviour
{
    private PickupFeedback _feedback;

    private void Start()
    {
        GetComponent<CircleCollider2D>().isTrigger = true;
        _feedback = GetComponent<PickupFeedback>();
        if (_feedback == null)
            _feedback = gameObject.AddComponent<PickupFeedback>();
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("Player") || collision.GetComponent<PlayerController>() != null)
        {
            Debug.Log("[Coin] Collected a Coin!");
            if (_feedback != null)
            {
                _feedback.SpawnSparkleBurst();
            }
            Destroy(gameObject);
        }
    }
}
