using System;
using System.Collections;
using System.Collections.Concurrent;
using UnityEngine;

/// <summary>Android TextToSpeech and SpeechRecognizer bridge used only by Quiz Mode.</summary>
public sealed class AndroidQuizVoice : MonoBehaviour
{
    /// <summary>All recognition candidates, best first.</summary>
    public event Action<string[]> AnswerRecognized;
    public event Action<string> RecognitionFailed;
    /// <summary>Fired when the mic is really open (safe to tell the user "speak now").</summary>
    public event Action ReadyForSpeech;

    public bool IsSpeaking { get; private set; }
    public bool IsListening { get; private set; }

#if UNITY_ANDROID && !UNITY_EDITOR
    private AndroidJavaObject _activity, _tts, _recognizer; // _recognizer is ONLY touched on the Android UI thread
    private TtsListener _ttsListener;
    private RecognitionListener _recognitionListener;
    private bool _ttsReady, _speakRequested;
    private string _pendingSpeech;
    private float _pendingTime, _speakStartTime;
    private Coroutine _listenRoutine, _listenTimeout;
    private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

    // ---------------------------------------------------------------- listeners
    private sealed class TtsListener : AndroidJavaProxy
    {
        private readonly AndroidQuizVoice _owner;
        public TtsListener(AndroidQuizVoice owner) : base("android.speech.tts.TextToSpeech$OnInitListener") { _owner = owner; }
        public void onInit(int status) => _owner._mainThreadActions.Enqueue(() => _owner.HandleTtsInitialized(status));
    }

    private sealed class RecognitionListener : AndroidJavaProxy
    {
        private readonly AndroidQuizVoice _owner;
        public RecognitionListener(AndroidQuizVoice owner) : base("android.speech.RecognitionListener") { _owner = owner; }
        public void onReadyForSpeech(AndroidJavaObject bundle) => _owner._mainThreadActions.Enqueue(() => { if (_owner.IsListening) _owner.ReadyForSpeech?.Invoke(); });
        public void onBeginningOfSpeech() { }
        public void onRmsChanged(float rms) { }
        public void onBufferReceived(byte[] buffer) { }
        public void onEndOfSpeech() { }
        public void onError(int error) => _owner._mainThreadActions.Enqueue(() => _owner.HandleError(error));
        public void onResults(AndroidJavaObject bundle)
        {
            // Read the bundle HERE (inside the callback) - not later on another thread.
            var results = ExtractResults(bundle);
            _owner._mainThreadActions.Enqueue(() => _owner.HandleResults(results));
        }
        public void onPartialResults(AndroidJavaObject bundle) { }
        public void onEvent(int eventType, AndroidJavaObject bundle) { }
    }

    // ---------------------------------------------------------------- lifecycle
    private void Awake()
    {
        using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            _activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        _ttsListener = new TtsListener(this);
        _tts = new AndroidJavaObject("android.speech.tts.TextToSpeech", _activity, _ttsListener);
        _recognitionListener = new RecognitionListener(this);
    }

    private void Update()
    {
        while (_mainThreadActions.TryDequeue(out var action))
        {
            try { action?.Invoke(); }
            catch (Exception exception) { Debug.LogException(exception); Fail("Speech recognition failed. Tap Try Answer to retry."); }
        }

        // Real speaking state from the TTS engine (instead of a guessed timer).
        if (_speakRequested && Time.unscaledTime - _speakStartTime > 0.5f)
        {
            bool still = false;
            try { still = _tts != null && _tts.Call<bool>("isSpeaking"); } catch { }
            if (!still || Time.unscaledTime - _speakStartTime > 40f) _speakRequested = false;
        }
        if (_pendingSpeech != null && Time.unscaledTime - _pendingTime > 6f) _pendingSpeech = null;
        IsSpeaking = _speakRequested || _pendingSpeech != null;
    }

    private void OnDestroy()
    {
        var recognizer = _recognizer;
        _recognizer = null;
        if (recognizer != null)
            RunOnUi(() => { try { recognizer.Call("destroy"); recognizer.Dispose(); } catch { } });
        if (_tts != null)
        {
            try { _tts.Call<int>("stop"); _tts.Call<int>("shutdown"); _tts.Dispose(); } catch { }
            _tts = null;
        }
    }

    // ---------------------------------------------------------------- helpers
    /// <summary>SpeechRecognizer MUST be used on the Android UI thread. Unity's main thread is a different thread.</summary>
    private void RunOnUi(Action action)
    {
        if (_activity == null) return;
        _activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
        {
            try { action(); }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                _mainThreadActions.Enqueue(() => Fail("Couldn't start speech recognition. Tap Try Answer to retry."));
            }
        }));
    }

    private static string[] ExtractResults(AndroidJavaObject bundle)
    {
        if (bundle == null) return null;
        try
        {
            using (var list = bundle.Call<AndroidJavaObject>("getStringArrayList", "results_recognition"))
            {
                if (list == null) return null;
                int count = list.Call<int>("size");
                var results = new string[count];
                for (int i = 0; i < count; i++)
                    using (var item = list.Call<AndroidJavaObject>("get", i))
                        results[i] = item != null ? item.Call<string>("toString") : "";
                return results;
            }
        }
        catch (Exception exception) { Debug.LogException(exception); return null; }
    }

    private static void PutString(AndroidJavaObject intent, string key, string value) { using (intent.Call<AndroidJavaObject>("putExtra", key, value)) { } }
    private static void PutInt(AndroidJavaObject intent, string key, int value) { using (intent.Call<AndroidJavaObject>("putExtra", key, value)) { } }
    private static void PutLong(AndroidJavaObject intent, string key, long value) { using (intent.Call<AndroidJavaObject>("putExtra", key, value)) { } }
    private static void PutBool(AndroidJavaObject intent, string key, bool value) { using (intent.Call<AndroidJavaObject>("putExtra", key, value)) { } }

    // ---------------------------------------------------------------- speaking
    private void HandleTtsInitialized(int status)
    {
        _ttsReady = status == 0;
        if (_ttsReady)
        {
            try { using (var locale = new AndroidJavaObject("java.util.Locale", "en", "IN")) _tts.Call<int>("setLanguage", locale); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
        var queued = _pendingSpeech;
        _pendingSpeech = null;
        if (_ttsReady && !string.IsNullOrEmpty(queued)) Speak(queued);
    }

    public void Speak(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_tts == null || !_ttsReady) { _pendingSpeech = text; _pendingTime = Time.unscaledTime; IsSpeaking = true; return; }
        StopListening(); // never listen while the pet talks (it would hear itself)
        try
        {
            using (var bundle = new AndroidJavaObject("android.os.Bundle"))
                _tts.Call<int>("speak", text, 0, bundle, "quiz_speech");
            _speakRequested = true;
            _speakStartTime = Time.unscaledTime;
            IsSpeaking = true;
        }
        catch (Exception exception) { Debug.LogException(exception); _speakRequested = false; IsSpeaking = false; }
    }

    public void StopSpeaking()
    {
        _pendingSpeech = null;
        _speakRequested = false;
        IsSpeaking = false;
        try { _tts?.Call<int>("stop"); } catch { }
    }

    // ---------------------------------------------------------------- listening
    public void Listen()
    {
        if (IsListening) return;

        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
        {
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
            RecognitionFailed?.Invoke("Please allow microphone access, then tap Try Answer.");
            return;
        }

        IsListening = true;
        if (_listenRoutine != null) StopCoroutine(_listenRoutine);
        _listenRoutine = StartCoroutine(ListenRoutine());
    }

    private IEnumerator ListenRoutine()
    {
        // Wait until the pet has completely finished talking, then let audio focus settle.
        float waited = 0f;
        while (IsSpeaking && waited < 25f) { waited += Time.unscaledDeltaTime; yield return null; }
        yield return new WaitForSeconds(0.4f);
        if (!IsListening) yield break;

        _listenTimeout = StartCoroutine(ListenTimeout());
        RunOnUi(StartRecognitionOnUiThread);
        _listenRoutine = null;
    }

    private void StartRecognitionOnUiThread()
    {
        if (_recognizer == null)
        {
            using (var factory = new AndroidJavaClass("android.speech.SpeechRecognizer"))
            {
                if (!factory.CallStatic<bool>("isRecognitionAvailable", _activity))
                {
                    _mainThreadActions.Enqueue(() => Fail("Speech recognition is unavailable on this device."));
                    return;
                }
                _recognizer = factory.CallStatic<AndroidJavaObject>("createSpeechRecognizer", _activity);
            }
            _recognizer.Call("setRecognitionListener", _recognitionListener);
        }

        using (var intent = new AndroidJavaObject("android.content.Intent", "android.speech.action.RECOGNIZE_SPEECH"))
        {
            PutString(intent, "android.speech.extra.LANGUAGE_MODEL", "free_form");
            PutString(intent, "android.speech.extra.LANGUAGE", "en-IN");
            PutString(intent, "calling_package", _activity.Call<string>("getPackageName"));
            PutInt(intent, "android.speech.extra.MAX_RESULTS", 5);
            PutBool(intent, "android.speech.extra.PARTIAL_RESULTS", false);
            PutLong(intent, "android.speech.extras.SPEECH_INPUT_COMPLETE_SILENCE_LENGTH_MILLIS", 1500L);
            PutLong(intent, "android.speech.extras.SPEECH_INPUT_POSSIBLY_COMPLETE_SILENCE_LENGTH_MILLIS", 1500L);
            _recognizer.Call("startListening", intent);
        }
    }

    private IEnumerator ListenTimeout()
    {
        yield return new WaitForSeconds(12f);
        if (!IsListening) yield break;
        // Ask Android to finalize what it heard (cancel() would throw the result away).
        RunOnUi(() => { try { _recognizer?.Call("stopListening"); } catch { } });
        yield return new WaitForSeconds(3f);
        if (IsListening) Fail("I couldn't recognize that answer. Tap Try Answer and speak clearly.");
    }

    private void HandleResults(string[] results)
    {
        if (!IsListening) return;
        if (results == null || results.Length == 0) { Fail("I didn't catch that. Please try again."); return; }
        EndListeningState();
        AnswerRecognized?.Invoke(results);
    }

    private void HandleError(int error)
    {
        if (!IsListening) return; // errors caused by our own cancel() are ignored
        string message;
        switch (error)
        {
            case 6: // SPEECH_TIMEOUT
            case 7: // NO_MATCH
                message = "I didn't hear an answer. Tap Try Answer and speak clearly."; break;
            case 9: // INSUFFICIENT_PERMISSIONS
                message = "Please allow microphone access, then tap Try Answer."; break;
            case 1: // NETWORK_TIMEOUT
            case 2: // NETWORK
            case 12:
            case 13:
                message = "Speech recognition needs internet (or an offline English pack). Check connection and retry."; break;
            case 8: // RECOGNIZER_BUSY
            case 5: // CLIENT
                ResetRecognizer();
                message = "Microphone was busy. Tap Try Answer to retry."; break;
            default:
                message = "I didn't catch that. Please try again."; break;
        }
        Debug.LogWarning("SpeechRecognizer error code: " + error);
        Fail(message);
    }

    private void ResetRecognizer()
    {
        RunOnUi(() =>
        {
            if (_recognizer == null) return;
            try { _recognizer.Call("destroy"); _recognizer.Dispose(); } catch { }
            _recognizer = null;
        });
    }

    private void EndListeningState()
    {
        IsListening = false;
        if (_listenTimeout != null) { StopCoroutine(_listenTimeout); _listenTimeout = null; }
        if (_listenRoutine != null) { StopCoroutine(_listenRoutine); _listenRoutine = null; }
    }

    private void Fail(string message)
    {
        if (!IsListening) return;
        EndListeningState();
        RunOnUi(() => { try { _recognizer?.Call("cancel"); } catch { } });
        RecognitionFailed?.Invoke(message);
    }

    public void StopListening()
    {
        bool wasListening = IsListening;
        EndListeningState();
        if (wasListening) RunOnUi(() => { try { _recognizer?.Call("cancel"); } catch { } });
    }
#else
#pragma warning disable 0067
    public void Speak(string text) { Debug.Log("Quiz pet says: " + text); }
    public void StopSpeaking() { }
    public void Listen() { RecognitionFailed?.Invoke("Quiz speech recognition is available in the Android build."); }
    public void StopListening() { }
#pragma warning restore 0067
#endif
}
