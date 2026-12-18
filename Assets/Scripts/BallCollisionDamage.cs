using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Ball))]
public class BallCollisionDamage : NetworkBehaviour
{
    [Tooltip("Whether balls of the same player damage each other.")]
    [SerializeField] bool damageAllies = false;

    [Tooltip("Minimum interval (s) between two collisions of the same pair that count as damage.")]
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

        GameManager gm = GameManager.Instance;
        if (gm == null || gm.State.Value != MatchState.Simulating) return;

        Ball other = collision.collider.GetComponentInParent<Ball>();
        if (other == null || other == ball || !other.IsSpawned) return;

        if (NetworkObjectId > other.NetworkObjectId) return;

        if (!damageAllies && ball.OwnerPlayer.Value == other.OwnerPlayer.Value) return;

        if (lastHit.TryGetValue(other.NetworkObjectId, out float t) && Time.time - t < pairCooldown) return;

        float relativeSpeed = collision.relativeVelocity.magnitude;
        int damageToOther = CalculateDamage(ball.Data, relativeSpeed);
        int damageToSelf = CalculateDamage(other.Data, relativeSpeed);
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
