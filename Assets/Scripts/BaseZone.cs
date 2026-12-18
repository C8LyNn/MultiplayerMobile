using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Strefa bazowa gracza (obiekt z Collider2D). Kulki wroga stojące w tej strefie
/// na koniec jego tury ranią bazę właściciela strefy (liczy GameManager na serwerze).
/// Nie śledzimy wejść/wyjść: stan sprawdzamy zapytaniem w chwili rozliczenia tury,
/// więc nie ma "starych" wpisów po zniszczeniu kulki.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class BaseZone : MonoBehaviour
{
    [Tooltip("Do którego gracza należy ta strefa: 0 = gracz 1, 1 = gracz 2.")]
    [SerializeField] int ownerPlayer;

    [Tooltip("Warstwa, na której leżą kulki.")]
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
        filter.useTriggers = false;   // ignoruj ewentualne triggery pomocnicze na kulkach
    }

    /// <summary>Ile żywych kulek danego gracza dotyka (lub zawiera się w) tej strefie.</summary>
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
