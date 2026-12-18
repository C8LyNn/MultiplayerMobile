using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class BaseZone : MonoBehaviour
{
    [Tooltip("Which player owns this zone: 0 = player 1, 1 = player 2.")]
    [SerializeField] int ownerPlayer;

    [Tooltip("Layer the balls are on.")]
    [SerializeField] LayerMask ballMask;

    Collider2D zone;
    ContactFilter2D filter;
    readonly List<Collider2D> results = new List<Collider2D>();
    readonly HashSet<Ball> seen = new HashSet<Ball>();

    public int OwnerPlayer => ownerPlayer;

    void Awake()
    {
        zone = GetComponent<Collider2D>();
        zone.isTrigger = true;

        filter = new ContactFilter2D();
        filter.SetLayerMask(ballMask);
        filter.useTriggers = false;
    }

    public int CountBallsOf(int player)
    {
        results.Clear();
        seen.Clear();
        Physics2D.OverlapCollider(zone, filter, results);

        foreach (Collider2D c in results)
        {
            Ball b = c.GetComponentInParent<Ball>();
            if (b != null && b.IsAlive && b.OwnerPlayer.Value == player) seen.Add(b);
        }
        return seen.Count;
    }
}
