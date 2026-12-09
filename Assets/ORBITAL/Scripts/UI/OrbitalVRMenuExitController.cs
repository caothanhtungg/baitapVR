using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Decoupled exit-orchestration contract consumed by <see cref="OrbitalVRMenuExitController"/> inside
    /// <c>ORBITAL.Runtime</c> so VR menu UI remains independent of Cardboard/XR assemblies while routing
    /// strictly through the single centralized exit coordinator (<c>OrbitalVRExitCoordinator</c>).
    /// </summary>
    public interface IOrbitalVRExitHandler
    {
        bool IsExitInProgress { get; }
        bool HasTriggeredPreFlightLoad { get; }
        bool IsExitFailed { get; }
        string CurrentStatusMessage { get; }

        /// <summary>
        /// Raised whenever exit status changes:
        /// <c>(isBusyOrLeaving, vietnameseStatusMessage, isError)</c>.
        /// </summary>
        event Action<bool, string, bool> OnExitStatusChanged;

        bool RequestExitToPreFlight();
    }

    /// <summary>
    /// Connects the <c>THOÁT VR</c> button in <c>MainVRScene</c> (<c>VRMenuCanvas</c>)
    /// strictly to the centralized exit coordinator without duplicating XR shutdown logic.
    /// Locks the exit button and other VR menu controls during exit, displays Vietnamese
    /// progress/failure feedback, and restores normal menu interaction if shutdown fails.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalVRMenuExitController : MonoBehaviour
    {
        public const string DefaultExitButtonText = "THOÁT VR";
        public const string ExitingButtonText = "ĐANG THOÁT VR...";

        private const string MsgStartingExit =
            "Đang tắt chế độ VR và chuẩn bị quay lại...";
        private const string MsgMissingHandler =
            "Không tìm thấy bộ điều phối thoát VR (OrbitalVRExitCoordinator).";
        private const string MsgExitFailedFallback =
            "Không thể tắt an toàn chế độ VR. Đã giữ nguyên cảnh VR để bạn thử lại.";

        private static readonly Color StatusFeedbackColor = new Color(1f, 0.85f, 0.45f, 1f);
        private static readonly Color ErrorFeedbackColor = new Color(1f, 0.48f, 0.48f, 1f);
        private static readonly Color NeutralFeedbackColor = Color.white;

        [Header("Exit Coordinator & Controls")]
        [SerializeField] private MonoBehaviour exitHandler;
        [SerializeField] private Button exitButton;
        [SerializeField] private TMP_Text exitButtonLabel;
        [SerializeField] private TMP_Text exitFeedbackText;
        [SerializeField] private GameObject menuPanelRoot;
        [SerializeField] private List<Button> otherMenuButtons = new List<Button>();
        [SerializeField] private EventSystem eventSystem;

        private readonly Dictionary<Button, bool> _savedOtherButtonStates = new Dictionary<Button, bool>();
        private readonly List<Button> _runtimeDiscoveredButtons = new List<Button>();

        private IOrbitalVRExitHandler _injectedHandler;
        private IOrbitalVRExitHandler _subscribedHandler;
        private Button _subscribedExitButton;

        private bool _isProcessingExitClick;
        private bool _hasSavedExitButtonInteractable;
        private bool _savedExitButtonInteractable = true;
        private bool _hasSavedEventSystemNav;
        private bool _savedEventSystemNav = true;

        public bool IsMenuLockedForExit { get; private set; }
        public bool IsSubscribedToExitButton => _subscribedExitButton != null;
        public bool IsSubscribedToHandler => _subscribedHandler != null;
        public int ExitAttemptCount { get; private set; }
        public string LastFeedbackMessage { get; private set; } = string.Empty;
        public bool LastFeedbackWasError { get; private set; }

        public Button ExitButton => exitButton;
        public TMP_Text ExitFeedbackText => exitFeedbackText;

        public bool AreAllOtherMenuButtonsLocked
        {
            get
            {
                CollectMenuButtons(_runtimeDiscoveredButtons);
                for (int i = 0; i < _runtimeDiscoveredButtons.Count; i++)
                {
                    Button btn = _runtimeDiscoveredButtons[i];
                    if (btn != null && btn.interactable)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public event Action OnMenuExitRequested;
        public event Action<string> OnMenuExitFailed;

        private void Awake()
        {
            ResolveDependencies();
            if (exitButtonLabel != null && string.IsNullOrEmpty(exitButtonLabel.text))
            {
                exitButtonLabel.text = DefaultExitButtonText;
            }
        }

        private void OnEnable()
        {
            ResolveDependencies();
            Subscribe();
            SyncFromHandlerState();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            OnMenuExitRequested = null;
            OnMenuExitFailed = null;
        }

        /// <summary>
        /// Explicitly wires scene or test dependencies without creating duplicate managers.
        /// </summary>
        public void Configure(
            IOrbitalVRExitHandler handler,
            Button exitBtn,
            TMP_Text buttonLabel = null,
            TMP_Text feedbackText = null,
            GameObject panelRoot = null,
            IReadOnlyList<Button> menuButtons = null,
            EventSystem targetEventSystem = null)
        {
            Unsubscribe();

            _injectedHandler = handler;
            exitHandler = handler as MonoBehaviour;
            exitButton = exitBtn;
            exitButtonLabel = buttonLabel;
            exitFeedbackText = feedbackText;
            menuPanelRoot = panelRoot;
            eventSystem = targetEventSystem;

            otherMenuButtons.Clear();
            if (menuButtons != null)
            {
                for (int i = 0; i < menuButtons.Count; i++)
                {
                    Button btn = menuButtons[i];
                    if (btn != null && btn != exitButton && !otherMenuButtons.Contains(btn))
                    {
                        otherMenuButtons.Add(btn);
                    }
                }
            }

            if (IsMenuLockedForExit)
            {
                RestoreMenuButtonsState(clearError: false);
            }

            if (isActiveAndEnabled)
            {
                ResolveDependencies();
                Subscribe();
                SyncFromHandlerState();
            }
        }

        /// <summary>
        /// Programmatic / UI click entry bound to <see cref="Button.onClick"/> on <c>BtnExitVR</c>.
        /// Guards against re-entry and repeated clicks, locks menu controls, and delegates strictly
        /// to <see cref="IOrbitalVRExitHandler.RequestExitToPreFlight"/>.
        /// </summary>
        public void HandleExitButtonClicked()
        {
            if (!isActiveAndEnabled || _isProcessingExitClick || IsMenuLockedForExit)
            {
                return;
            }

            ResolveDependencies();
            IOrbitalVRExitHandler handler = ResolveExitHandler();
            if (handler == null)
            {
                SetFeedback(MsgMissingHandler, isError: true);
                OnMenuExitFailed?.Invoke(MsgMissingHandler);
                Debug.LogError("[OrbitalVRMenuExitController] " + MsgMissingHandler, this);
                return;
            }

            SubscribeToHandler(handler);

            if (handler.IsExitInProgress || handler.HasTriggeredPreFlightLoad)
            {
                string status = string.IsNullOrEmpty(handler.CurrentStatusMessage)
                    ? MsgStartingExit
                    : handler.CurrentStatusMessage;
                LockMenuForExit(status);
                return;
            }

            _isProcessingExitClick = true;
            ExitAttemptCount++;
            LockMenuForExit(MsgStartingExit);
            OnMenuExitRequested?.Invoke();

            bool requestAccepted;
            try
            {
                requestAccepted = handler.RequestExitToPreFlight();
            }
            catch (Exception ex)
            {
                _isProcessingExitClick = false;
                string err = $"{MsgExitFailedFallback} ({ex.Message})";
                RestoreMenuAfterFailure(MsgExitFailedFallback);
                Debug.LogError($"[OrbitalVRMenuExitController] RequestExitToPreFlight threw exception: {err}", this);
                return;
            }
            finally
            {
                _isProcessingExitClick = false;
            }

            if (handler.IsExitFailed)
            {
                RestoreMenuAfterFailure(handler.CurrentStatusMessage);
                return;
            }

            if (!requestAccepted && !handler.IsExitInProgress && !handler.HasTriggeredPreFlightLoad)
            {
                RestoreMenuButtonsState(clearError: true);
            }
        }

        private void HandleHandlerStatusChanged(bool isBusyOrLeaving, string vietnameseMessage, bool isError)
        {
            if (isBusyOrLeaving)
            {
                string status = string.IsNullOrEmpty(vietnameseMessage) ? MsgStartingExit : vietnameseMessage;
                LockMenuForExit(status);
                return;
            }

            if (isError)
            {
                RestoreMenuAfterFailure(vietnameseMessage);
                return;
            }

            IOrbitalVRExitHandler handler = ResolveExitHandler();
            if (handler != null && (handler.IsExitInProgress || handler.HasTriggeredPreFlightLoad))
            {
                return;
            }

            if (IsMenuLockedForExit)
            {
                RestoreMenuButtonsState(clearError: true);
            }
        }

        private void SyncFromHandlerState()
        {
            IOrbitalVRExitHandler handler = ResolveExitHandler();
            if (handler == null)
            {
                return;
            }

            if (handler.IsExitInProgress || handler.HasTriggeredPreFlightLoad)
            {
                string status = string.IsNullOrEmpty(handler.CurrentStatusMessage)
                    ? MsgStartingExit
                    : handler.CurrentStatusMessage;
                LockMenuForExit(status);
                return;
            }

            if (handler.IsExitFailed)
            {
                RestoreMenuAfterFailure(handler.CurrentStatusMessage);
                return;
            }

            if (IsMenuLockedForExit)
            {
                RestoreMenuButtonsState(clearError: false);
            }
        }

        private void LockMenuForExit(string statusMessage)
        {
            if (!IsMenuLockedForExit)
            {
                _savedOtherButtonStates.Clear();
                if (exitButton != null)
                {
                    _savedExitButtonInteractable = exitButton.interactable;
                    _hasSavedExitButtonInteractable = true;
                    exitButton.interactable = false;
                }

                CollectMenuButtons(_runtimeDiscoveredButtons);
                for (int i = 0; i < _runtimeDiscoveredButtons.Count; i++)
                {
                    Button btn = _runtimeDiscoveredButtons[i];
                    if (btn != null)
                    {
                        _savedOtherButtonStates[btn] = btn.interactable;
                        btn.interactable = false;
                    }
                }

                SuppressMenuSelectionIfOwned();
                IsMenuLockedForExit = true;
            }

            if (exitButtonLabel != null)
            {
                exitButtonLabel.text = ExitingButtonText;
            }

            if (!string.IsNullOrEmpty(statusMessage))
            {
                SetFeedback(statusMessage, isError: false);
            }
        }

        private void RestoreMenuAfterFailure(string vietnameseErrorMessage)
        {
            string safeError = string.IsNullOrEmpty(vietnameseErrorMessage)
                ? MsgExitFailedFallback
                : vietnameseErrorMessage;

            RestoreMenuButtonsState(clearError: false);
            SetFeedback(safeError, isError: true);
            OnMenuExitFailed?.Invoke(safeError);
        }

        private void RestoreMenuButtonsState(bool clearError)
        {
            if (exitButton != null)
            {
                exitButton.interactable = _hasSavedExitButtonInteractable ? _savedExitButtonInteractable : true;
            }

            _hasSavedExitButtonInteractable = false;
            _savedExitButtonInteractable = true;

            foreach (KeyValuePair<Button, bool> pair in _savedOtherButtonStates)
            {
                if (pair.Key != null)
                {
                    pair.Key.interactable = pair.Value;
                }
            }

            // Safety fallback ONLY for external buttons not captured in _savedOtherButtonStates
            // when unlocking from an externally pending lock (evaluated BEFORE Clear()).
            if (IsMenuLockedForExit)
            {
                CollectMenuButtons(_runtimeDiscoveredButtons);
                for (int i = 0; i < _runtimeDiscoveredButtons.Count; i++)
                {
                    Button btn = _runtimeDiscoveredButtons[i];
                    if (btn != null && !_savedOtherButtonStates.ContainsKey(btn) && !btn.interactable)
                    {
                        btn.interactable = true;
                    }
                }
            }

            _savedOtherButtonStates.Clear();

            if (exitButtonLabel != null)
            {
                exitButtonLabel.text = DefaultExitButtonText;
            }

            IsMenuLockedForExit = false;
            RestoreEventSystemNavigationOnUnlock();

            if (clearError)
            {
                SetFeedback(string.Empty, isError: false);
            }
        }

        private void SuppressMenuSelectionIfOwned()
        {
            EventSystem es = ResolveEventSystem();
            if (es == null)
            {
                return;
            }

            if (!_hasSavedEventSystemNav)
            {
                _savedEventSystemNav = es.sendNavigationEvents;
                _hasSavedEventSystemNav = true;
            }

            es.sendNavigationEvents = false;

            GameObject selected = es.currentSelectedGameObject;
            if (selected != null && IsOwnedMenuButtonObject(selected))
            {
                es.SetSelectedGameObject(null);
            }
        }

        private void RestoreEventSystemNavigationOnUnlock()
        {
            EventSystem es = ResolveEventSystem();
            if (es == null)
            {
                _hasSavedEventSystemNav = false;
                return;
            }

            if (_hasSavedEventSystemNav)
            {
                es.sendNavigationEvents = _savedEventSystemNav;
                _hasSavedEventSystemNav = false;
            }

            if (es.sendNavigationEvents &&
                es.currentSelectedGameObject == null &&
                exitButton != null &&
                exitButton.gameObject.activeInHierarchy &&
                exitButton.interactable)
            {
                es.SetSelectedGameObject(exitButton.gameObject);
            }
        }

        private bool IsOwnedMenuButtonObject(GameObject target)
        {
            if (target == null)
            {
                return false;
            }

            if (exitButton != null && target == exitButton.gameObject)
            {
                return true;
            }

            CollectMenuButtons(_runtimeDiscoveredButtons);
            for (int i = 0; i < _runtimeDiscoveredButtons.Count; i++)
            {
                Button btn = _runtimeDiscoveredButtons[i];
                if (btn != null && target == btn.gameObject)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetFeedback(string message, bool isError)
        {
            LastFeedbackMessage = message ?? string.Empty;
            LastFeedbackWasError = isError;

            if (exitFeedbackText == null)
            {
                return;
            }

            exitFeedbackText.text = LastFeedbackMessage;
            if (isError)
            {
                exitFeedbackText.color = ErrorFeedbackColor;
            }
            else if (!string.IsNullOrEmpty(LastFeedbackMessage))
            {
                exitFeedbackText.color = StatusFeedbackColor;
            }
            else
            {
                exitFeedbackText.color = NeutralFeedbackColor;
            }
        }

        private void CollectMenuButtons(List<Button> results)
        {
            results.Clear();
            for (int i = 0; i < otherMenuButtons.Count; i++)
            {
                Button btn = otherMenuButtons[i];
                if (btn != null && btn != exitButton && !results.Contains(btn))
                {
                    results.Add(btn);
                }
            }

            if (menuPanelRoot != null)
            {
                Button[] childButtons = menuPanelRoot.GetComponentsInChildren<Button>(includeInactive: true);
                for (int i = 0; i < childButtons.Length; i++)
                {
                    Button btn = childButtons[i];
                    if (btn != null && btn != exitButton && !results.Contains(btn))
                    {
                        results.Add(btn);
                    }
                }
            }
        }

        private void ResolveDependencies()
        {
            if (exitButton == null)
            {
                Button[] buttons = GetComponentsInChildren<Button>(includeInactive: true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null &&
                        (buttons[i].gameObject.name == "NutThoatVR" || buttons[i].gameObject.name == "BtnExitVR"))
                    {
                        exitButton = buttons[i];
                        break;
                    }
                }
            }

            if (exitButtonLabel == null && exitButton != null)
            {
                exitButtonLabel = exitButton.GetComponentInChildren<TMP_Text>(includeInactive: true);
            }

            if (menuPanelRoot == null && exitButton != null && exitButton.transform.parent != null)
            {
                menuPanelRoot = exitButton.transform.parent.gameObject;
            }

            ResolveExitHandler();
            ResolveEventSystem();
        }

        private IOrbitalVRExitHandler ResolveExitHandler()
        {
            if (_injectedHandler != null)
            {
                if (_injectedHandler is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedHandler = null;
                }
                else
                {
                    return _injectedHandler;
                }
            }

            if (exitHandler != null && exitHandler is IOrbitalVRExitHandler serializedHandler)
            {
                return serializedHandler;
            }

            MonoBehaviour[] candidates = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] is IOrbitalVRExitHandler found)
                {
                    exitHandler = candidates[i];
                    return found;
                }
            }

            return null;
        }

        private EventSystem ResolveEventSystem()
        {
            if (eventSystem == null)
            {
                eventSystem = EventSystem.current;
                if (eventSystem == null)
                {
                    eventSystem = FindFirstObjectByType<EventSystem>();
                }
            }

            return eventSystem;
        }

        private void Subscribe()
        {
            if (exitButton != null && !ReferenceEquals(_subscribedExitButton, exitButton))
            {
                UnsubscribeExitButton();
                exitButton.onClick.AddListener(HandleExitButtonClicked);
                _subscribedExitButton = exitButton;
            }

            SubscribeToHandler(ResolveExitHandler());
        }

        private void SubscribeToHandler(IOrbitalVRExitHandler handler)
        {
            if (handler == null || ReferenceEquals(_subscribedHandler, handler))
            {
                return;
            }

            UnsubscribeHandler();
            handler.OnExitStatusChanged += HandleHandlerStatusChanged;
            _subscribedHandler = handler;
        }

        private void Unsubscribe()
        {
            UnsubscribeExitButton();
            UnsubscribeHandler();
        }

        private void UnsubscribeExitButton()
        {
            if (_subscribedExitButton != null)
            {
                _subscribedExitButton.onClick.RemoveListener(HandleExitButtonClicked);
                _subscribedExitButton = null;
            }
        }

        private void UnsubscribeHandler()
        {
            if (_subscribedHandler != null)
            {
                if (!(_subscribedHandler is UnityEngine.Object unityObj && unityObj == null))
                {
                    _subscribedHandler.OnExitStatusChanged -= HandleHandlerStatusChanged;
                }

                _subscribedHandler = null;
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
