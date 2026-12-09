using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.InputSystem;

// Attach this script to the XR Origin object in your scene
public class ARPetSpawner : MonoBehaviour
{
    // Drag your PetPlaceholder prefab into this slot in Inspector
    public GameObject petPrefab;

    // Unity fills this automatically - it's on the same XR Origin object
    private ARRaycastManager _raycastManager;

    // Tracks the pet we already spawned so we don't make duplicates
    private GameObject _spawnedPet;

    // Reusable list that AR raycast fills with results
    private List<ARRaycastHit> _hits = new List<ARRaycastHit>();

    private ARPlaneManager _planeManager;

    void Awake()
    {
        _raycastManager = GetComponent<ARRaycastManager>();
        _planeManager = GetComponent<ARPlaneManager>();
        if (_raycastManager == null)
            Debug.LogError("ARPetSpawner requires an ARRaycastManager on the same GameObject.", this);
        if (_planeManager == null)
            Debug.LogError("ARPetSpawner requires an ARPlaneManager on the same GameObject.", this);
        if (petPrefab == null)
            Debug.LogError("Assign a pet prefab to ARPetSpawner.", this);
    }

    void Update()
    {

        if (Input.GetMouseButtonDown(0)) // 0 = left click
        {
            Vector2 mousePos = Input.mousePosition;
            TrySpawnPet(mousePos);
        }
        // If no touchscreen exists (editor) do nothing
        if (Touchscreen.current == null) return;

        var touch = Touchscreen.current.primaryTouch;

        // Only fire on the exact frame the finger touches down
        if (touch.press.wasPressedThisFrame)
        {
            Vector2 touchPos = touch.position.ReadValue();
            TrySpawnPet(touchPos);
        }



     
    }

    void TrySpawnPet(Vector2 screenPosition)
    {
        // Don't allow multiple spawns
        if (_spawnedPet != null || petPrefab == null || _raycastManager == null) return;

        // First do raycast
        if (_raycastManager.Raycast(screenPosition, _hits,
            TrackableType.PlaneWithinPolygon))
        {
            // THEN get pose
            Pose hitPose = _hits[0].pose;

            // THEN spawn pet
            _spawnedPet = Instantiate(
                petPrefab,
                hitPose.position,
                hitPose.rotation
            );


            // Disable plane detection
            if (_planeManager == null) return;
            _planeManager.enabled = false;

            // Hide all planes
            foreach (var plane in _planeManager.trackables)
            {
                plane.gameObject.SetActive(false);
            }
        }
    }
    public GameObject GetSpawnedPet()
    {
        return _spawnedPet;
    }
}
