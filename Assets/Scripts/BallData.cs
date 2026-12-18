using UnityEngine;

/// <summary>
/// Konfiguracja TYPU kulki (designer edytuje tylko to).
/// Assety tworzysz: PPM w Project -> Create -> Core Clash -> Ball Data.
/// Wartości fizyczne są kopiowane do Rigidbody2D/Collidera przez BallMovement.ApplyData().
/// </summary>
[CreateAssetMenu(menuName = "Core Clash/Ball Data", fileName = "BallData")]
public class BallData : ScriptableObject
{
    [Header("Opis")]
    public string displayName = "Standard";
    public Sprite icon;

    [Header("Zdrowie")]
    [Min(1)] public int maxHp = 20;

    [Header("Fizyka (kopiowane do Rigidbody2D)")]
    [Min(0.01f)] public float mass = 1f;

    [Tooltip("Opór powietrza = Linear Damping. Im większy, tym szybciej kulka wytraca prędkość.")]
    [Min(0f)] public float airDrag = 1.5f;

    [Min(0f)] public float angularDrag = 5f;

    [Tooltip("Zablokuj obrót (ikony na kulkach zwykle nie powinny się kręcić).")]
    public bool freezeRotation = true;

    [Tooltip("Tarcie i odbijalność. W 2D najlepiej Friction = 0, Bounciness 0.6-1.")]
    public PhysicsMaterial2D material;

    [Header("Strzał")]
    [Tooltip("Prędkość startowa (jednostki/s) przy pełnym naciągu.")]
    [Min(0.1f)] public float maxShotSpeed = 12f;

    [Tooltip("Prędkość startowa przy minimalnym naciągu.")]
    [Min(0f)] public float minShotSpeed = 2f;

    [Header("Zatrzymywanie")]
    [Tooltip("Poniżej tej prędkości kulka jest uznawana za wolną.")]
    [Min(0.01f)] public float stopSpeed = 0.15f;

    [Tooltip("Jak długo (s) prędkość musi być poniżej progu, zanim kulka zostanie zatrzymana.")]
    [Min(0f)] public float stopDelay = 0.2f;

    [Header("Obrażenia ze zderzeń")]
    [Tooltip("Poniżej tej prędkości względnej zderzenie nie rani.")]
    [Min(0f)] public float minImpactSpeed = 2f;

    [Tooltip("Obrażenia = (prędkość względna - próg) * ten mnożnik, zaokrąglone w górę.")]
    [Min(0f)] public float damagePerSpeed = 1f;

    [Tooltip("Górny limit obrażeń z jednego zderzenia.")]
    [Min(1)] public int maxImpactDamage = 10;
}
