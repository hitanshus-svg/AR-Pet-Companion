using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Separate quiz interaction; disables push-to-talk repeat only while the quiz is active.</summary>
public sealed class QuizModeManager : MonoBehaviour
{
    [System.Serializable]
    private class Question
    {
        public string question;
        public string answer;
        public string[] alternatives;
        public string hint;
    }

    private readonly Question[] _questions = {
        new Question { question="What is the capital of India?", answer="New Delhi", alternatives=new[]{"Delhi"}, hint="It starts with New." },
        new Question { question="How many legs does a spider have?", answer="eight", alternatives=new[]{"8"}, hint="It is one more than seven." },
        new Question { question="Which planet do we live on?", answer="Earth", alternatives=new[]{"planet Earth"}, hint="It is also called the Blue Planet." },
        new Question { question="What is five plus five?", answer="ten", alternatives=new[]{"10"}, hint="It is double five." },
        new Question { question="Which animal is known as the king of the jungle?", answer="lion", alternatives=new[]{"a lion"}, hint="It is a big cat." },
        new Question { question="How many days are there in a week?", answer="seven", alternatives=new[]{"7"}, hint="It is one more than six." },
        new Question { question="What color do you get by mixing red and blue?", answer="purple", alternatives=new[]{"violet"}, hint="It is a royal color." }
    };

    private static readonly string[] CorrectLines =
    {
        "Wow! That's absolutely correct!", "You're so smart!", "Yay! You got it right!", "Amazing!"
    };

    private AndroidQuizVoice _voice;
    private PushToTalk _repeatFeature;
    private bool _active;
    private bool _acceptAnswers;
    private int _questionIndex, _score, _asked, _attempts;
    private readonly HashSet<int> _askedIndices = new HashSet<int>();
    private Text _questionText, _stateText, _answerText, _scoreText;
    private Button _quizButton, _retryButton;
    private GameObject _panel;
    private Coroutine _questionFlow;

    private void Start()
    {
        _voice = gameObject.AddComponent<AndroidQuizVoice>();
        _voice.AnswerRecognized += OnAnswer;
        _voice.RecognitionFailed += OnRecognitionFailed;
        _voice.ReadyForSpeech += OnReadyForSpeech;
        _repeatFeature = FindFirstObjectByType<PushToTalk>();
        BuildUI();
    }

    private void BuildUI()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) return;
        float scale = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
        float canvasWidth = Screen.width / scale;
        float canvasHeight = Screen.height / scale;
        float panelWidth = Mathf.Min(650f, canvasWidth * 0.92f);
        float panelHeight = Mathf.Min(370f, canvasHeight * 0.62f);
        _quizButton = MakeButton(transform, "Quiz Mode", new Vector2(0.82f, 0.88f), new Vector2(170, 62), StartQuiz);
        _panel = new GameObject("QuizPanel", typeof(RectTransform), typeof(Image));
        _panel.transform.SetParent(transform, false);
        var panelRect = _panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.78f);
        panelRect.pivot = new Vector2(0.5f, 1);
        panelRect.sizeDelta = new Vector2(panelWidth, panelHeight);
        _panel.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.18f, 0.88f);
        _questionText = MakeText(_panel.transform, "Question", new Vector2(0, -25), 22);
        _questionText.rectTransform.sizeDelta = new Vector2(panelWidth - 36, 88);
        _stateText = MakeText(_panel.transform, "Listening indicator", new Vector2(0, -118), 18);
        _stateText.rectTransform.sizeDelta = new Vector2(panelWidth - 36, 54);
        _answerText = MakeText(_panel.transform, "Recognized answer", new Vector2(0, -174), 17);
        _answerText.rectTransform.sizeDelta = new Vector2(panelWidth - 36, 42);
        _scoreText = MakeText(_panel.transform, "Score", new Vector2(0, -218), 17);
        _scoreText.rectTransform.sizeDelta = new Vector2(panelWidth - 36, 32);
        float buttonY = Mathf.Max(0.08f, 1f - (panelHeight - 34f) / panelHeight);
        float buttonWidth = Mathf.Min(160f, panelWidth * 0.28f);
        MakeButton(_panel.transform, "Skip", new Vector2(0.20f, buttonY), new Vector2(buttonWidth, 48), SkipQuestion);
        _retryButton = MakeButton(_panel.transform, "Try Answer", new Vector2(0.50f, buttonY), new Vector2(buttonWidth, 48), ListenAgain);
        MakeButton(_panel.transform, "Exit", new Vector2(0.80f, buttonY), new Vector2(buttonWidth, 48), ExitQuiz);
        _panel.SetActive(false);
    }

    private Text MakeText(Transform parent, string label, Vector2 anchoredPosition, int size)
    {
        var obj = new GameObject(label, typeof(RectTransform), typeof(Text));
        obj.transform.SetParent(parent, false);
        var rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
        rect.pivot = new Vector2(0.5f, 1);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = new Vector2(600, 45);
        var text = obj.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = size;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = label;
        return text;
    }

    private Button MakeButton(Transform parent, string label, Vector2 anchor, Vector2 size, UnityEngine.Events.UnityAction action)
    {
        var obj = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
        obj.transform.SetParent(parent, false);
        var rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;
        obj.GetComponent<Image>().color = new Color(0.2f, 0.52f, 0.75f, 0.96f);
        var button = obj.GetComponent<Button>();
        button.onClick.AddListener(action);
        var caption = MakeText(obj.transform, label, Vector2.zero, 20);
        caption.rectTransform.anchorMin = Vector2.zero;
        caption.rectTransform.anchorMax = Vector2.one;
        caption.rectTransform.offsetMin = Vector2.zero;
        caption.rectTransform.offsetMax = Vector2.zero;
        caption.fontSize = Mathf.Min(18, Mathf.RoundToInt(size.y * 0.38f));
        return button;
    }

    // ------------------------------------------------------------------ flow
    private void StartQuiz()
    {
        if (_active) return;
        if (FindFirstObjectByType<ARPetSpawner>()?.GetSpawnedPet() == null)
        { _panel.SetActive(true); _stateText.text = "Place your pet first, then start the quiz."; return; }
        _active = true;
        if (_repeatFeature != null) _repeatFeature.enabled = false;
        _panel.SetActive(true);
        _askedIndices.Clear(); _score = 0; _asked = 0;
        _stateText.text = "Your pet is ready!";
        _answerText.text = "";
        _voice.Speak("Hey! Let's play a little quiz. Are you ready?");
        RestartFlow(AskNextQuestion(0.3f));
    }

    private void RestartFlow(IEnumerator routine)
    {
        if (_questionFlow != null) StopCoroutine(_questionFlow);
        _questionFlow = StartCoroutine(routine);
    }

    private IEnumerator WaitWhileSpeaking()
    {
        yield return null; // let the voice update its speaking state
        while (_active && _voice.IsSpeaking) yield return null;
    }

    private IEnumerator AskNextQuestion(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        yield return WaitWhileSpeaking();
        if (!_active) yield break;

        if (_askedIndices.Count == _questions.Length) _askedIndices.Clear();
        do { _questionIndex = Random.Range(0, _questions.Length); } while (_askedIndices.Contains(_questionIndex));
        _askedIndices.Add(_questionIndex);
        _asked++;
        _attempts = 0;
        _questionText.text = _questions[_questionIndex].question;
        _scoreText.text = "Score: " + _score + "/" + _asked;
        _answerText.text = "";
        _stateText.text = "Pet is asking…";
        _voice.Speak(_questions[_questionIndex].question);
        yield return WaitWhileSpeaking();
        if (!_active) yield break;
        ListenAgain();
    }

    private IEnumerator ListenAfterSpeech()
    {
        yield return WaitWhileSpeaking();
        if (_active) ListenAgain();
    }

    private void ListenAgain()
    {
        if (!_active || _acceptAnswers) return;
        if (_voice.IsSpeaking)
        {
            _stateText.text = "Pet is speaking…";
            RestartFlow(ListenAfterSpeech());
            return;
        }
        _answerText.text = "";
        _stateText.text = "Getting the microphone ready…";
        _acceptAnswers = true;
        _voice.Listen();
    }

    private void OnReadyForSpeech()
    {
        if (_active && _acceptAnswers) _stateText.text = "Listening… speak your answer now.";
    }

    private void OnAnswer(string[] candidates)
    {
        if (!_active || !_acceptAnswers) return;
        _acceptAnswers = false;
        _answerText.text = "You said: " + candidates[0];
        var question = _questions[_questionIndex];

        if (IsCorrect(candidates, question))
        {
            _score++;
            var pet = FindFirstObjectByType<ARPetSpawner>()?.GetSpawnedPet();
            if (pet != null) pet.GetComponentInChildren<PetAnimator>()?.TriggerWave();
            _stateText.text = "Correct! 🎉";
            _scoreText.text = "Score: " + _score + "/" + _asked;
            _voice.Speak(CorrectLines[Random.Range(0, CorrectLines.Length)]);
            RestartFlow(AskNextQuestion(0.3f));
        }
        else if (_attempts == 0)
        {
            _attempts = 1; // one more chance after the hint
            _stateText.text = "Nice try! Here's a hint: " + question.hint;
            _voice.Speak("Oops, nice try! Here's a hint. " + question.hint + " Try again!");
            RestartFlow(ListenAfterSpeech());
        }
        else
        {
            _stateText.text = "The answer was: " + question.answer;
            _voice.Speak("Not this time. The answer is " + question.answer + ". Let's try another one!");
            RestartFlow(AskNextQuestion(0.3f));
        }
    }

    // ------------------------------------------------------------------ answer checking
    private bool IsCorrect(string[] candidates, Question question)
    {
        foreach (var candidate in candidates)
        {
            if (Matches(candidate, question.answer)) return true;
            foreach (var alternative in question.alternatives)
                if (Matches(candidate, alternative)) return true;
        }
        return false;
    }

    /// <summary>Whole-word match, so "it is Earth" is accepted but "often" doesn't match "ten".</summary>
    private static bool Matches(string spoken, string expected)
    {
        string heard = " " + Tokenize(spoken) + " ";
        string wanted = " " + Tokenize(expected) + " ";
        return heard.Contains(wanted);
    }

    private static string Tokenize(string value) =>
        Regex.Replace((value ?? "").ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();

    // ------------------------------------------------------------------ failures / buttons
    private void OnRecognitionFailed(string message)
    {
        if (!_active) return;
        _stateText.text = message;
        _acceptAnswers = false;
        if (_retryButton != null) _retryButton.interactable = true;
    }

    private void SkipQuestion()
    {
        if (!_active) return;
        _acceptAnswers = false;
        _voice.StopListening();
        RestartFlow(AskNextQuestion(0.1f));
    }

    private void ExitQuiz()
    {
        _active = false;
        _acceptAnswers = false;
        StopAllCoroutines();
        _questionFlow = null;
        _voice.StopListening();
        _voice.StopSpeaking();
        if (_repeatFeature != null) _repeatFeature.enabled = true;
        _panel.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_voice != null)
        {
            _voice.AnswerRecognized -= OnAnswer;
            _voice.RecognitionFailed -= OnRecognitionFailed;
            _voice.ReadyForSpeech -= OnReadyForSpeech;
        }
        if (_repeatFeature != null) _repeatFeature.enabled = true;
    }
}
