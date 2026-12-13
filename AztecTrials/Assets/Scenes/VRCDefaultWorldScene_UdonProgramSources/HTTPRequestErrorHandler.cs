using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Data;
using VRC.SDK3.StringLoading;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

public class HTTPRequestErrorHandler : UdonSharpBehaviour
{
    public PaginatedRanksHandler leaderboard;

    [Header("Legacy standalone boards")]
    public GameObject m_LeaderboardObj1;
    public GameObject m_LeaderboardObj2;
    public GameObject m_LeaderboardObj3;
    public GameObject m_HTTPGeneralError;
    public TMP_Text m_HTTPGeneralErrorCodeText;
    public TMP_Text m_HTTPGeneralErrorText;
    public GameObject m_AllowUntrustedUrlsError;
    public TMP_Text m_AllowUntrustedUrlsErrorCodeText;
    public TMP_Text m_AllowUntrustedUrlsErrorText;
    public GameObject m_RanksServerError;
    public TMP_Text m_RanksServerErrorCodeText;
    public TMP_Text m_RanksServerErrorText;
    public Top10RankRequestHandler m_Top10Handler;

    [Header("Connectivity checks")]
    [SerializeField] private VRCUrl m_PastebinUrl;
    [SerializeField] private VRCUrl m_GoogleUrl;
    [Tooltip("The same read-only ranks URL as the spawn board, also usable while spawn is culled.")]
    [SerializeField] private VRCUrl ranksProbe;
    [Tooltip("Set on the finish tablet's independent instance.")]
    public SubmitTimeBtn submissionPanel;

    public const int Reachable = 0, ConnectionProblem = 1, UrlsBlocked = 2, ServerProblem = 3;
    private const float ProbeSpacing = 6f, ProbeTimeout = 25f;
    private int _step = -1, _originalCode, _lastCode;
    private bool _originalBlocked, _trustedReached, _externalReached, _externalBlocked, _externalForbidden;
    private VRCUrl _pending;
    private float _due, _deadline;

    private void OnEnable()
    {
        if (!submissionPanel && !leaderboard) StartChecks();
    }

    private void OnDisable() { CancelChecks(); }

    public void BeginDiagnostics(Top10RankRequestHandler source, int errorCode, string error)
    {
        m_Top10Handler = source;
        RememberError(errorCode, error);
        if (transform.parent && !transform.parent.gameObject.activeSelf) transform.parent.gameObject.SetActive(true);
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        if (_step < 0 && gameObject.activeInHierarchy) StartChecks();
    }

    public void CheckLeaderboard(int code, string error)
    {
        RememberError(code, error);
        StartChecks();
    }

    public void CheckSubmission(int code, string error)
    {
        RememberError(code, error);
        StartChecks();
    }

    private void RememberError(int code, string error)
    {
        _originalCode = code;
        _originalBlocked = PolicyError(error);
    }

    private void StartChecks()
    {
        _trustedReached = _externalReached = _externalBlocked = _externalForbidden = false;
        _lastCode = _originalCode;
        if (!submissionPanel && !leaderboard)
        {
            ShowBoard(false);
            if (m_HTTPGeneralError) m_HTTPGeneralError.SetActive(false);
            if (m_AllowUntrustedUrlsError) m_AllowUntrustedUrlsError.SetActive(false);
            if (m_RanksServerError) m_RanksServerError.SetActive(false);
        }
        QueueProbe(0);
    }

    public void CancelChecks()
    {
        _step = -1;
        _pending = null;
    }

    private void QueueProbe(int step)
    {
        _step = step;
        _pending = null;
        _due = Time.realtimeSinceStartup + ProbeSpacing;
        SendCustomEventDelayedSeconds(nameof(_DoStepRequest), ProbeSpacing + .05f);
    }

    public void _DoStepRequest()
    {
        if (_step < 0 || !VRCUrl.IsNullOrEmpty(_pending)) return;
        float wait = _due - Time.realtimeSinceStartup;
        // Udon schedules in frame time. A long frame can make the callback
        // arrive before the wall-clock spacing used for network requests.
        if (wait > 0f)
        {
            SendCustomEventDelayedSeconds(nameof(_DoStepRequest), wait + .05f);
            return;
        }
        if (submissionPanel) submissionPanel.ProbeStarted(_step);
        else if (leaderboard) leaderboard.ProbeStarted(_step);
        if (_step == 0) _pending = m_PastebinUrl;
        else if (_step == 1) _pending = m_GoogleUrl;
        else _pending = VRCUrl.IsNullOrEmpty(ranksProbe) && m_Top10Handler ? m_Top10Handler.GetTop10Url() : ranksProbe;

        if (VRCUrl.IsNullOrEmpty(_pending)) { Advance(false, 0, ""); return; }
        _deadline = Time.realtimeSinceStartup + ProbeTimeout;
        SendCustomEventDelayedSeconds(nameof(_CheckProbeTimeout), ProbeTimeout + .1f);
        VRCStringDownloader.LoadUrl(_pending, (IUdonEventReceiver)this);
    }

    public void _CheckProbeTimeout()
    {
        if (_step < 0 || VRCUrl.IsNullOrEmpty(_pending)) return;
        float wait = _deadline - Time.realtimeSinceStartup;
        if (wait > 0f) SendCustomEventDelayedSeconds(nameof(_CheckProbeTimeout), wait + .1f);
        else Advance(false, 0, "");
    }

    private bool Expected(IVRCStringDownload result)
    {
        return _step >= 0 && _pending != null && result != null && result.Url != null && result.Url.Get() == _pending.Get();
    }

    public override void OnStringLoadSuccess(IVRCStringDownload result)
    {
        if (!Expected(result)) return;
        bool healthy = true;
        if (_step == 2)
        {
            DataToken document;
            DataToken players;
            healthy = VRCJson.TryDeserializeFromJson(result.Result, out document)
                && document.TokenType == TokenType.DataDictionary
                && document.DataDictionary.TryGetValue("players", TokenType.DataList, out players);
        }
        Advance(healthy, 200, "");
    }

    public override void OnStringLoadError(IVRCStringDownload result)
    {
        if (Expected(result)) Advance(false, result.ErrorCode, result.Error);
    }

    public static bool PolicyError(string message)
    {
        if (string.IsNullOrEmpty(message)) return false;
        string s = message.ToLowerInvariant();
        return s.Contains("untrusted") || s.Contains("not trusted") || s.Contains("not allowlisted")
            || s.Contains("not whitelisted") || s.Contains("url is not allowed") || s.Contains("domain is not allowed");
    }

    private void Advance(bool success, int code, string message)
    {
        bool denied = PolicyError(message);
        // A real HTTP error still proves that this host could be reached.
        bool reached = success || (code >= 100 && code <= 599 && !denied);
        if (code != 0) _lastCode = code;
        if (_step == 0) { _trustedReached = reached; QueueProbe(1); return; }
        if (_step == 1)
        {
            _externalReached = reached;
            _externalBlocked = denied;
            _externalForbidden = code == 403;
            QueueProbe(2);
            return;
        }

        int outcome = ServerProblem;
        bool serverAnswered = reached || (_originalCode >= 100 && _originalCode <= 599 && !_originalBlocked);
        if (success) outcome = Reachable;
        else if (_trustedReached && _externalForbidden && _originalCode == 403 && code == 403) outcome = UrlsBlocked;
        else if (!serverAnswered && denied) outcome = UrlsBlocked;
        else if (!serverAnswered && !_externalReached)
        {
            if (_originalBlocked || (_trustedReached && _externalBlocked)) outcome = UrlsBlocked;
            else outcome = ConnectionProblem;
        }
        CancelChecks();
        if (submissionPanel) { submissionPanel.ProbeFinished(outcome); return; }
        if (leaderboard) { leaderboard.ProbeFinished(outcome); return; }
        if (outcome == Reachable)
        {
            ShowBoard(true);
            gameObject.SetActive(false);
            return;
        }
        if (outcome == UrlsBlocked)
            ShowError(m_AllowUntrustedUrlsError, m_AllowUntrustedUrlsErrorCodeText, m_AllowUntrustedUrlsErrorText,
                "VRChat appears to be blocking external addresses. Check Allow Untrusted URLs in Settings.");
        else if (outcome == ConnectionProblem)
            ShowError(m_HTTPGeneralError, m_HTTPGeneralErrorCodeText, m_HTTPGeneralErrorText,
                "The connection check could not finish. Check your internet connection and try again.");
        else ShowError(m_RanksServerError, m_RanksServerErrorCodeText, m_RanksServerErrorText,
                "The leaderboard is unavailable. Please try again in a moment.");
    }

    private void ShowBoard(bool show)
    {
        if (m_LeaderboardObj1) m_LeaderboardObj1.SetActive(show);
        if (m_LeaderboardObj2) m_LeaderboardObj2.SetActive(show);
        if (m_LeaderboardObj3) m_LeaderboardObj3.SetActive(show);
    }

    private void ShowError(GameObject panel, TMP_Text code, TMP_Text detail, string message)
    {
        if (panel) panel.SetActive(true);
        if (code) code.text = _lastCode >= 400 ? "HTTP " + _lastCode : "";
        if (detail) detail.text = message;
    }
}
