using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Obrażenia ze zderzeń kulka-kulka, zależne od prędkości względnej.
/// Liczy tylko serwer. Parę kulek obsługuje wyłącznie ta z niższym NetworkObjectId,
/// więc obie dostają obrażenia dokładnie raz (bez dublowania).
/// Obrażenia dla kulki X liczone są z parametrów kulki, która ją uderzyła (BallData.damagePerSpeed itd.).
/// </summary>
[RequireComponent(typeof(Ball))]
public class BallCollisionDamage : NetworkBehaviour
{
    [Tooltip("Czy kulki tego samego gracza ranią się nawzajem.")]
    [SerializeField] bool damageAllies = false;

    [Tooltip("Minimalny odstęp (s) między dwoma zderzeniami tej samej pary, które liczą się jako obrażenia.")]
    [SerializeField] float pairCooldown = 0.1f;

    Ball ball;
    readonly Dictionary<ulong, float> lastHit = new Dictionary<ulong, float>();

    void Awake()
    {
        ball = GetComponent<Ball>();
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        if (!IsServer || !IsSpawned) return;

        // Obrażenia tylko podczas ruchu kulek (nie przy ustawianiu planszy).
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.State.Value != MatchState.Simulating) return;

        Ball other = collision.collider.GetComponentInParent<Ball>();
        if (other == null || other == ball || !other.IsSpawned) return;

        // Parę obsługuje tylko kulka z niższym ID.
        if (NetworkObjectId > other.NetworkObjectId) return;

        if (!damageAllies && ball.OwnerPlayer.Value == other.OwnerPlayer.Value) return;

        if (lastHit.TryGetValue(other.NetworkObjectId, out float t) && Time.time - t < pairCooldown) return;

        float relativeSpeed = collision.relativeVelocity.magnitude;
        int damageToOther = CalculateDamage(ball.Data, relativeSpeed);   // zadaje ta kulka
        int damageToSelf = CalculateDamage(other.Data, relativeSpeed);   // zadaje tamta kulka
        if (damageToOther <= 0 && damageToSelf <= 0) return;

        lastHit[other.NetworkObjectId] = Time.time;
        other.TakeDamage(damageToOther);
        ball.TakeDamage(damageToSelf);
    }

    static int CalculateDamage(BallData attacker, float relativeSpeed)
    {
        if (attacker == null) return 0;
        float over = relativeSpeed - attacker.minImpactSpeed;
        if (over <= 0f) return 0;
        int dmg = Mathf.CeilToInt(over * attacker.damagePerSpeed);
        return Mathf.Clamp(dmg, 1, attacker.maxImpactDamage);
    }
}
