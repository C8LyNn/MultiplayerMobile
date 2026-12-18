using UnityEngine;

[CreateAssetMenu(menuName = "Core Clash/Ball Data", fileName = "BallData")]
public class BallData : ScriptableObject
{
    [Header("Description")]
    public string displayName = "Standard";
    public Sprite icon;

    [Header("Health")]
    [Min(1)] public int maxHp = 20;

    [Header("Physics (copied to Rigidbody2D)")]
    [Min(0.01f)] public float mass = 1f;

    [Tooltip("Air drag (Linear Damping). The higher it is, the faster the ball loses speed.")]
    [Min(0f)] public float airDrag = 1.5f;

    [Min(0f)] public float angularDrag = 5f;

    [Tooltip("Lock rotation (icons on balls usually should not spin).")]
    public bool freezeRotation = true;

    [Tooltip("Friction and bounciness. In 2D, Friction = 0 and Bounciness 0.6-1 work best.")]
    public PhysicsMaterial2D material;

    [Header("Shot")]
    [Tooltip("Launch speed (units/s) at full pull.")]
    [Min(0.1f)] public float maxShotSpeed = 12f;

    [Tooltip("Launch speed at minimum pull.")]
    [Min(0f)] public float minShotSpeed = 2f;

    [Header("Stopping")]
    [Tooltip("Below this speed the ball is considered slow.")]
    [Min(0.01f)] public float stopSpeed = 0.15f;

    [Tooltip("How long (s) the speed must stay below the threshold before the ball is stopped.")]
    [Min(0f)] public float stopDelay = 0.2f;

    [Header("Collision damage")]
    [Tooltip("Below this relative speed a collision deals no damage.")]
    [Min(0f)] public float minImpactSpeed = 2f;

    [Tooltip("Damage = (relative speed - threshold) * this multiplier, rounded up.")]
    [Min(0f)] public float damagePerSpeed = 1f;

    [Tooltip("Maximum damage from a single collision.")]
    [Min(1)] public int maxImpactDamage = 10;
}
