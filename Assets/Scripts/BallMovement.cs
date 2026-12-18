using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Ruch pojedynczej kulki.
/// - Fizykę liczy WYŁĄCZNIE host (serwer). Na klientach Rigidbody2D jest Kinematic,
///   a pozycję ustawia NetworkTransform (nie dodawaj NetworkRigidbody2D).
/// - Wartości fizyczne pochodzą z BallData (zmieniaj je tam, nie w inspektorze Rigidbody).
/// - Nie trzymamy własnej kopii prędkości: źródłem prawdy jest Rigidbody2D.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class BallMovement : NetworkBehaviour
{
    Rigidbody2D rb;
    Collider2D col;
    Ball ball;
    float stopSpeedSqr;
    float belowTimer;

    /// <summary>Tylko na serwerze: czy kulka jest w ruchu.</summary>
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

    /// <summary>Jedyne miejsce, które kopiuje wartości z BallData do komponentów fizyki.</summary>
    void ApplyData()
    {
        BallData d = ball != null ? ball.Data : null;
        if (d == null)
        {
            Debug.LogError($"{name}: brak BallData w komponencie Ball.", this);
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
            // Klient tylko odtwarza ruch: pozycję ustawia NetworkTransform.
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.interpolation = RigidbodyInterpolation2D.None;
        }
    }

    /// <summary>
    /// Serwer: wystrzał. Prędkość startowa zależy od naciągu (0..1) i nie zależy od masy.
    /// </summary>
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
            // Szybka kulka = w ruchu (także gdy ktoś ją popchnął, gdy leżała).
            IsMoving = true;
            belowTimer = 0f;
        }
        else if (IsMoving)
        {
            // Opóźnienie chroni przed zatrzymaniem tuż przed kolejnym zderzeniem.
            belowTimer += Time.fixedDeltaTime;
            if (belowTimer >= ball.Data.stopDelay) Stop();
        }
    }

    /// <summary>Serwer: natychmiast zeruje ruch (też awaryjnie, np. po limicie czasu symulacji).</summary>
    public void Stop()
    {
        if (!IsServer) return;
        Velocity = Vector2.zero;
        rb.angularVelocity = 0f;
        IsMoving = false;
        belowTimer = 0f;
    }
}
