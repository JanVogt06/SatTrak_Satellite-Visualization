using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace TimeSlider
{
    public class TimeSlider : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private const float MaxSpeed = 100000f;
        private const float SpeedCurve = 4f;

        [Header("UI References")] public Slider dateSlider;
        public TMP_Text minDateText;
        public TMP_Text maxDateText;
        public TMP_Text currentDateText;
        public TMP_Text zoomLevelText;
        public TMP_InputField TimeMultiplicatorInput;
        public Slider timeMultiplierSlider;

        [Header("Simulation Time Settings")] public float timeMultiplier = 1f;

        public DateTime CurrentSimulatedTime { get; private set; }
        public DateTime CurrentSimulatedTimeUtc => CurrentSimulatedTime.ToUniversalTime();
        private DateTime _simulationStartTime;
        private double _simulationTimeSeconds;

        private List<SliderStep> _sliderSteps = new List<SliderStep>
        {
            new(1, 12, SliderStep.Types.Month),
            new(1, 31, SliderStep.Types.Day),
            new(0, 23, SliderStep.Types.Hour),
            new(0, 59, SliderStep.Types.Minute),
            new(0, 59, SliderStep.Types.Second)
        };

        private SliderStep _currentZoom;
        private bool _isHovered;
        private bool _isDragging;
        private string _stepName = string.Empty;

        private void Awake()
        {
            LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        }

        private void OnDestroy() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

        private void OnLocaleChanged(Locale locale) => ShowStepName();

        private void Start()
        {
            ChangeZoom(0);
            var eventTrigger = dateSlider.gameObject.AddComponent<EventTrigger>();

            var pressEntry = new EventTrigger.Entry();
            pressEntry.eventID = EventTriggerType.PointerDown;
            pressEntry.callback.AddListener((data) => { OnPress(); });
            eventTrigger.triggers.Add(pressEntry);

            var releaseEntry = new EventTrigger.Entry();
            releaseEntry.eventID = EventTriggerType.PointerUp;
            releaseEntry.callback.AddListener((data) => { OnRelease(); });
            eventTrigger.triggers.Add(releaseEntry);
            _simulationStartTime = DateTime.Now;
            CurrentSimulatedTime = _simulationStartTime;

            SetSpeed(timeMultiplier);
        }

        private void OnPress()
        {
            _isDragging = true;
        }

        private void OnRelease()
        {
            var newDate = _currentZoom.SetDate(CurrentSimulatedTime, (int)dateSlider.value);
            SetDate(newDate);
            _isDragging = false;
        }

        public void ResetDate()
        {
            SetDate(DateTime.Now);
            EventSystem.current.SetSelectedGameObject(null);
        }

        public void JumpTo(DateTime utc)
        {
            SetDate(utc.ToLocalTime());
            SetSpeed(1f);
        }

        private void SetDate(DateTime date)
        {
            CurrentSimulatedTime = date;
            _simulationStartTime = CurrentSimulatedTime;
            _simulationTimeSeconds = 0.0;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
        }

        public void OnTimeMultiplierValueChanged(float position)
        {
            float speed = Mathf.Pow(position, SpeedCurve) * MaxSpeed;
            timeMultiplier = speed < 1f ? Mathf.Round(speed * 10f) / 10f : Mathf.Round(speed);
            ShowSpeed();
        }

        public void OnTimeMultiplierInputValueChanged(string value)
        {
            float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var speed);
            timeMultiplier = Mathf.Clamp(speed, 0f, MaxSpeed);
            PlaceSpeedHandle();
        }

        private void SetSpeed(float speed)
        {
            timeMultiplier = speed;
            ShowSpeed();
            PlaceSpeedHandle();
        }

        private void ShowSpeed() =>
            TimeMultiplicatorInput.SetTextWithoutNotify(timeMultiplier.ToString(CultureInfo.InvariantCulture));

        private void PlaceSpeedHandle() =>
            timeMultiplierSlider.SetValueWithoutNotify(Mathf.Pow(timeMultiplier / MaxSpeed, 1f / SpeedCurve));

        private void Update()
        {
            float scroll = Input.mouseScrollDelta.y;

            if (_isHovered && scroll != 0f)
            {
                OnScroll(scroll);
            }

            _simulationTimeSeconds += (double)Time.deltaTime * timeMultiplier;
            CurrentSimulatedTime = _simulationStartTime.AddSeconds(_simulationTimeSeconds);

            if (!_isDragging)
                dateSlider.value = _currentZoom.ToSliderValue(CurrentSimulatedTime);

            UpdateTexts();
        }

        private void OnScroll(float scrollDelta)
        {
            int currentIndex = _sliderSteps.IndexOf(_currentZoom);
            currentIndex -= (int)Mathf.Sign(scrollDelta);

            currentIndex = Mathf.Clamp(currentIndex, 0, _sliderSteps.Count - 1);
            ChangeZoom(currentIndex);
        }

        public void ChangeZoomButton(int val)
        {
            int currentIndex = _sliderSteps.IndexOf(_currentZoom);
            currentIndex += val;
            currentIndex = Math.Clamp(currentIndex, 0, _sliderSteps.Count - 1);
            ChangeZoom(currentIndex);
        }

        private void ChangeZoom(int index)
        {
            _currentZoom = _sliderSteps[index];
            dateSlider.minValue = _currentZoom.Min;
            dateSlider.maxValue = _currentZoom.Max;
            dateSlider.value = _currentZoom.ToSliderValue(CurrentSimulatedTime);
            ShowStepName();
            EventSystem.current.SetSelectedGameObject(null);
        }

        private void UpdateTexts()
        {
            minDateText.text = _currentZoom.ToMinDateString(CurrentSimulatedTime);
            maxDateText.text = _currentZoom.ToMaxDateString(CurrentSimulatedTime);
            currentDateText.text = CurrentSimulatedTime.ToString("dd.MM.yyyy   HH:mm:ss");
            zoomLevelText.text = $"{_stepName} {dateSlider.value}";
        }

        public void SetPause()
        {
            SetSpeed(0f);
            EventSystem.current.SetSelectedGameObject(null);
        }

        public void SetPlay()
        {
            SetSpeed(1f);
            EventSystem.current.SetSelectedGameObject(null);
        }

        private void ShowStepName() =>
            StartCoroutine(GameText.Load($"Step_{_currentZoom.Type}", text => _stepName = text));
    }
}
