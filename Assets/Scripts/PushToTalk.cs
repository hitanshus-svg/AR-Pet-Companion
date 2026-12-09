using UnityEngine;
using UnityEngine.EventSystems;

public class PushToTalk : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public ARPetSpawner spawner;

    private string micName;
    private AudioClip recordedClip;
    private bool isRecording = false;

    public void OnPointerDown(PointerEventData eventData)
    {
        Debug.Log("Pressed");

        if (isRecording) return;

        if (Microphone.devices.Length > 0)
        {
            micName = Microphone.devices[0];
            recordedClip = Microphone.Start(micName, false, 10, 44100);
            isRecording = recordedClip != null;
        }
        else
        {
            Debug.Log("No mic found");
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Debug.Log("Released");

        if (!isRecording) return;

        if (Microphone.IsRecording(micName))
        {
            Microphone.End(micName);
        }

        isRecording = false;
        if (recordedClip == null || spawner == null) return;

        GameObject pet = spawner.GetSpawnedPet();
        if (pet == null) return;

        AudioSource audio = pet.GetComponent<AudioSource>();
        if (audio == null) audio = pet.AddComponent<AudioSource>();
        audio.Stop();
        audio.clip = recordedClip;
        audio.pitch = Random.Range(1.3f, 2f); // funny voice
        audio.Play();
    }

    private void OnDisable()
    {
        // Quiz Mode can take over while the repeat button is held.
        if (isRecording && Microphone.IsRecording(micName))
            Microphone.End(micName);
        isRecording = false;
    }
}
