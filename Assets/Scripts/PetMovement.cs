using UnityEngine;

public class PetMovement : MonoBehaviour
{
    public float moveSpeed = 0.5f;
    public JoystickController joystick;

    private PetAnimator petAnimator;

    void Start()
    {
        petAnimator = GetComponent<PetAnimator>();

        // Keep a scene reference when assigned; otherwise find the on-screen joystick.
        if (joystick == null)
            joystick = FindFirstObjectByType<JoystickController>();
        if (petAnimator == null)
            petAnimator = GetComponentInChildren<PetAnimator>();
    }

    void Update()
    {
        if (joystick == null) return;
        Vector2 input = joystick.InputDirection;

        Vector3 move = new Vector3(input.x, 0, input.y);

        if (move.magnitude > 0.1f)
        {
            // Move pet
            transform.Translate(move * moveSpeed * Time.deltaTime, Space.World);

            // Rotate pet towards movement
            transform.forward = move.normalized;

            // Play walk animation
            if (petAnimator != null) petAnimator.SetMoving(true);
        }
        else
        {
            // Stop animation
            if (petAnimator != null) petAnimator.SetMoving(false);
        }
    }
}
