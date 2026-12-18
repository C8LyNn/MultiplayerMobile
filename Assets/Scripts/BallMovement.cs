using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class BallMovement : NetworkBehaviour
{
    Rigidbody2D rb;
    Collider2D col;
    Ball ball;
    float stopSpeedSqr;
    float belowTimer;

    public bool IsMoving { get; private set; }

    Vector2 Velocity
    {
#if UNITY_6000_0_OR_NEWER
        get => rb.linearVelocity;
        set => rb.linearVelocity = value;
#else
        get => rb.velocity;
        set => rb.velocity = value;
#endif
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<Collider2D>();
        ball = GetComponent<Ball>();
    }

    public override void OnNetworkSpawn()
    {
        ApplyData();
    }

    void ApplyData()
    {
        BallData d = ball != null ? ball.Data : null;
        if (d == null)
        {
            Debug.LogError($"{name}: missing BallData in the Ball component.", this);
            return;
        }

        rb.gravityScale = 0f;
        rb.mass = d.mass;
        rb.constraints = d.freezeRotation ? RigidbodyConstraints2D.FreezeRotation : RigidbodyConstraints2D.None;
#if UNITY_6000_0_OR_NEWER
        rb.linearDamping = d.airDrag;
        rb.angularDamping = d.angularDrag;
#else
        rb.drag = d.airDrag;
        rb.angularDrag = d.angularDrag;
#endif
        if (d.material != null && col != null) col.sharedMaterial = d.material;

        stopSpeedSqr = d.stopSpeed * d.stopSpeed;

        if (IsServer)
        {
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        }
        else
        {
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.interpolation = RigidbodyInterpolation2D.None;
        }
    }

    public bool Launch(Vector2 direction, float power01)
    {
        if (!IsServer || ball.Data == null || direction.sqrMagnitude < 1e-6f) return false;

        float speed = Mathf.Lerp(ball.Data.minShotSpeed, ball.Data.maxShotSpeed, Mathf.Clamp01(power01));
        Velocity = direction.normalized * speed;
        IsMoving = true;
        belowTimer = 0f;
        return true;
    }

    void FixedUpdate()
    {
        if (!IsServer || !IsSpawned || ball.Data == null) return;

        float speedSqr = Velocity.sqrMagnitude;

        if (speedSqr >= stopSpeedSqr)
        {
            IsMoving = true;
            belowTimer = 0f;
        }
        else if (IsMoving)
        {
            belowTimer += Time.fixedDeltaTime;
            if (belowTimer >= ball.Data.stopDelay) Stop();
        }
    }

    public void Stop()
    {
        if (!IsServer) return;
        Velocity = Vector2.zero;
        rb.angularVelocity = 0f;
        IsMoving = false;
        belowTimer = 0f;
    }
}
