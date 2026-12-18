using UnityEngine;
using UnityEngine.EventSystems;

public class BallMovementTest : MonoBehaviour
{
    #region Physics Data

    [Header("Physics Data")]
    public float maxBallSpeed;
    public float maxBallDragLineDistance;

    public float ballFriction; //it's called "linearDamping" in RigidBody2D

    #endregion

    #region Local Physics Data

    private float currentBallSpeed;
    private float currentBallDragDistance;

    #endregion

    #region References

    //private GameObject

    #endregion


    private void Start()
    {
        BallVelocityTester();
    }
    private void BallVelocityTester()
    {
        gameObject.GetComponent<Rigidbody2D>().AddForce(new Vector2(0, maxBallSpeed));
    }
}
