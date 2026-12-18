using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class AimController : MonoBehaviour
{
    [SerializeField] Camera cam;
    [Tooltip("Ball layer (same as in the ball prefabs).")]
    [SerializeField] LayerMask ballMask;

    [Tooltip("Margin (world units) around the touch point in which a ball is searched for. Makes it easier to hit with a finger.")]
    [SerializeField] float pickRadius = 0.2f;

    [Tooltip("Drag length (world units) corresponding to 100% power.")]
    [SerializeField] float maxDragDistance = 3f;

    [Tooltip("Shorter drags cancel the shot (prevents accidental clicks).")]
    [SerializeField] float minDragDistance = 0.3f;

    [Tooltip("false: ball flies in the drag direction (per the game rules). true: slingshot style (flies the opposite way).")]
    [SerializeField] bool slingshotMode = false;

    [Header("Preview (optional)")]
    [SerializeField] LineRenderer aimLine;
    [SerializeField] float maxLineLength = 3f;

    Ball selected;
    bool wasPressed;

    void Awake()
    {
        if (cam == null) cam = Camera.main;
        if (aimLine != null)
        {
            aimLine.useWorldSpace = true;
            aimLine.positionCount = 2;
            aimLine.enabled = false;
        }
    }

    void Update()
    {
        ReadPointer(out Vector2 screenPos, out bool pressed);
        bool down = pressed && !wasPressed;
        bool up = !pressed && wasPressed;
        wasPressed = pressed;

        GameManager gm = GameManager.Instance;
        if (gm == null || PlayerNet.Local == null)
        {
            Cancel();
            return;
        }

        if (down && !IsPointerOverUi()) TrySelect(screenPos, gm);

        if (selected == null) return;

        if (!gm.CanLocalShoot(selected))
        {
            Cancel();
            return;
        }

        Vector2 origin = selected.transform.position;
        Vector2 pointerWorld = cam.ScreenToWorldPoint(screenPos);
        Vector2 drag = pointerWorld - origin;
        if (slingshotMode) drag = -drag;

        float distance = drag.magnitude;
        float power01 = Mathf.Clamp01(distance / maxDragDistance);
        Vector2 direction = distance > 0.0001f ? drag / distance : Vector2.zero;

        UpdateLine(origin, direction, power01, distance >= minDragDistance);

        if (up)
        {
            if (distance >= minDragDistance) Fire(direction, power01);
            Cancel();
        }
    }

    void TrySelect(Vector2 screenPos, GameManager gm)
    {
        Vector2 world = cam.ScreenToWorldPoint(screenPos);
        Collider2D[] hits = Physics2D.OverlapCircleAll(world, pickRadius, ballMask);

        Ball best = null;
        float bestDistSqr = float.MaxValue;
        foreach (Collider2D h in hits)
        {
            Ball b = h.GetComponentInParent<Ball>();
            if (b == null || !gm.CanLocalShoot(b)) continue;

            float d = ((Vector2)b.transform.position - world).sqrMagnitude;
            if (d < bestDistSqr)
            {
                best = b;
                bestDistSqr = d;
            }
        }
        selected = best;
    }

    void Fire(Vector2 direction, float power01)
    {
        PlayerNet.Local.SubmitShotRpc(new NetworkObjectReference(selected.NetworkObject), direction, power01);
    }

    void Cancel()
    {
        selected = null;
        if (aimLine != null) aimLine.enabled = false;
    }

    void UpdateLine(Vector2 origin, Vector2 direction, float power01, bool valid)
    {
        if (aimLine == null) return;
        aimLine.enabled = true;
        aimLine.SetPosition(0, origin);
        aimLine.SetPosition(1, origin + direction * (maxLineLength * power01));
        Color c = aimLine.startColor;
        c.a = valid ? 1f : 0.35f;
        aimLine.startColor = c;
        aimLine.endColor = c;
    }

    static bool IsPointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    static void ReadPointer(out Vector2 position, out bool pressed)
    {
#if ENABLE_INPUT_SYSTEM
        Pointer p = Pointer.current;
        if (p == null)
        {
            position = default;
            pressed = false;
            return;
        }
        position = p.position.ReadValue();
        pressed = p.press.isPressed;
#else
        position = Input.mousePosition;
        pressed = Input.GetMouseButton(0);
#endif
    }
}
