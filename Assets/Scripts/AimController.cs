using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Celowanie i strzał: kliknij własną kulkę, przytrzymaj, przeciągnij i puść.
/// Jeden centralny kontroler (bez handlerów na każdej kulce). Działa lokalnie;
/// na koniec wysyła JEDEN RPC do serwera: którą kulką, w którą stronę, z jaką mocą (0..1).
/// Serwer waliduje i wylicza prędkość z BallData, więc klient nie może jej podrobić.
///
/// Umieść na pustym obiekcie w scenie gry. Wymaga kamery ortograficznej (2D).
/// </summary>
public class AimController : MonoBehaviour
{
    [SerializeField] Camera cam;
    [Tooltip("Warstwa kulek (ta sama, co w prefabach kulek).")]
    [SerializeField] LayerMask ballMask;

    [Tooltip("Zapas (jedn. świata) wokół punktu dotyku, w którym szukamy kulki. Ułatwia trafienie palcem.")]
    [SerializeField] float pickRadius = 0.2f;

    [Tooltip("Długość przeciągnięcia (jedn. świata) odpowiadająca 100% mocy.")]
    [SerializeField] float maxDragDistance = 3f;

    [Tooltip("Krótsze przeciągnięcie anuluje strzał (zapobiega przypadkowym kliknięciom).")]
    [SerializeField] float minDragDistance = 0.3f;

    [Tooltip("false: kulka leci w stronę przeciągnięcia (wg instrukcji gry). true: styl procy (leci w przeciwną).")]
    [SerializeField] bool slingshotMode = false;

    [Header("Podgląd (opcjonalnie)")]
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

        // Tura mogła się zmienić w trakcie przeciągania (limit czasu, rozłączenie).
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
        selected = best;   // wybór robimy raz, na początku przeciągnięcia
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
        // Prosty sygnał "strzał zostanie anulowany": linia półprzezroczysta.
        Color c = aimLine.startColor;
        c.a = valid ? 1f : 0.35f;
        aimLine.startColor = c;
        aimLine.endColor = c;
    }

    static bool IsPointerOverUi()
    {
        // Uwaga (dotyk + nowy Input System): w razie problemów użyj IsPointerOverGameObject(touchId).
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    static void ReadPointer(out Vector2 position, out bool pressed)
    {
#if ENABLE_INPUT_SYSTEM
        // Pointer = mysz, rysik albo ekran dotykowy.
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
