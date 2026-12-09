using UnityEngine;
using System.Collections;

// Attach this to the root of the Pet prefab
public class PetAnimator : MonoBehaviour
{
    private Animator _animator;

    // Hash the parameter names once at start
    // Faster than passing a string every frame
    private static readonly int IsMoving = Animator.StringToHash("isMoving");
    private static readonly int IsEating = Animator.StringToHash("isEating");
    private static readonly int IsWave = Animator.StringToHash("isWave");

    [Header("Wave Animation Settings")]
    [SerializeField] private float waveDuration = 2f; // Duration of wave animation in seconds

    private bool isWaving = false;
    private Coroutine waveCoroutine;

    void Awake()
    {
        // Search this object AND its children for Animator
        // Needed because Animator is sometimes on a child mesh
        _animator = GetComponentInChildren<Animator>();
        if (_animator == null)
            Debug.LogError("PetAnimator: No Animator found on " + gameObject.name);
    }

    // Called by PetController when joystick moves
    public void SetMoving(bool moving)
    {
        if (_animator == null) return;
        // Don't allow movement during wave animation
        if (isWaving) return;
        _animator.SetBool(IsMoving, moving);
    }

    // Called when pet reaches a food or water item
    public void SetEating(bool eating)
    {
        if (_animator == null) return;
        // Stop moving animation when eating starts
        if (eating) _animator.SetBool(IsMoving, false);
        _animator.SetBool(IsEating, eating);
    }

    // Call this method when wave button is pressed
    public void TriggerWave()
    {
        if (_animator == null) return;
        if (isWaving) return; // Prevent multiple waves at once

        // Stop any existing wave coroutine
        if (waveCoroutine != null)
            StopCoroutine(waveCoroutine);

        // Start new wave animation
        waveCoroutine = StartCoroutine(WaveCoroutine());
    }

    private IEnumerator WaveCoroutine()
    {
        isWaving = true;

        // Stop other animations
        _animator.SetBool(IsMoving, false);
        _animator.SetBool(IsEating, false);

        // Start wave animation
        _animator.SetBool(IsWave, true);

        // Wait for the specified duration
        yield return new WaitForSeconds(waveDuration);

        // Stop wave animation
        _animator.SetBool(IsWave, false);
        isWaving = false;
        waveCoroutine = null;
    }

    // Called externally to check current state
    public bool IsCurrentlyEating()
    {
        if (_animator == null) return false;
        return _animator.GetBool(IsEating);
    }

    public bool IsCurrentlyWaving()
    {
        return isWaving;
    }
}