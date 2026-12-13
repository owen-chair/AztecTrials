using System;
using System.Text;
using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDK3.Data;
using VRC.SDK3.StringLoading;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SubmitTimeBtn : UdonSharpBehaviour
{
    [SerializeField] private VRCUrl url;
    public string m_ClientKey = "REDACTED_CLIENT_KEY";
    public FINISHED m_Finished;
    public HTTPRequestErrorHandler diagnostics;
    public PyramidRespawnBtn returnButton;

    [Header("Submission pages in reading order")]
    public GameObject[] pages;
    public TMP_Text pageNumber, welcomeHeading, timeText, welcomeHelp;
    public TMP_InputField copyDataField;
    public VRCUrlInputField urlInputField;
    public GameObject pasteForm, requestPanel;
    public TMP_Text pasteFeedback, requestHeading, requestDetail, successDetail;
    public Button nextButton, backButton, resetButton, submitButton, spawnButton;
    public TMP_Text submitLabel, nextLabel, exactTime, requestAdvice, checkpointValue;
    public TMP_Text[] statValues;
    public TMP_Text riverFalls, lavaFalls;
    public Button statsLink;

    private const int Welcome = 0, CopyData = 1, PasteData = 2, Confirmed = 3, Stats = 4;
    private const int Editing = 0, Sending = 1, Checking = 2, Retryable = 3, Stopped = 4;
    private const int Valid = 0, BaseOnly = 1, Empty = 2, Partial = 3, Duplicate = 4, Overwritten = 5,
        InAddress = 6, BeforeAddress = 7, DamagedAddress = 8, Extra = 9, Foreign = 10, Space = 11;
    private const float RequestTimeout = 40f;

    private int _page, _activity, _outstanding, _failureCode;
    private float _deadline;
    private bool _openedField, _touched, _settingUrl, _showingStats;
    private string _base = "", _data = "", _expected = "";

    private void Start() { RefreshTime(); }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) RefreshTime();
    }

    private string ReadableTime(int ms)
    {
        int h = ms / 3600000, m = ms / 60000 % 60, sec = ms / 1000 % 60;
        string result = h > 0 ? h + (h == 1 ? " hour " : " hours ") : "";
        if (m > 0 || h > 0) result += m + (m == 1 ? " minute " : " minutes ");
        return result + sec + (sec == 1 ? " second" : " seconds");
    }

    public void RefreshTime()
    {
        int ms = m_Finished ? m_Finished.elapsedMilliseconds : 0;
        if (ms > 0 && ms <= 86400000 && m_Finished.qualified && _data == "") PrepareData(ms);
        timeText.text = ms > 0 ? ReadableTime(ms) : "No time recorded";
        exactTime.gameObject.SetActive(ms > 0);
        exactTime.text = ms > 0
            ? (ms / 3600000).ToString("00") + ":" + (ms / 60000 % 60).ToString("00") + ":"
              + (ms / 1000 % 60).ToString("00") + "." + (ms % 1000).ToString("000")
            : "";
        welcomeHeading.text = ms > 0 ? "Congratulations, you did it!" : "No ranked completion";
        if (ms <= 0) welcomeHelp.text = "Start in a truck and reach each checkpoint in order to record a ranked time.";
        else if (!m_Finished.qualified) welcomeHelp.text = "A checkpoint was missed. This time cannot enter the leaderboard.";
        else if (_data == "") welcomeHelp.text = "Your time was recorded, but its submission data is unavailable.";
        else welcomeHelp.text = "Follow the next steps to add your time to the leaderboard.";
        RestoreData();
        Display();
    }

    private void PrepareData(int ms)
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player) || string.IsNullOrEmpty(player.displayName) || VRCUrl.IsNullOrEmpty(url) || string.IsNullOrEmpty(m_ClientKey)) return;
        if (!Utilities.IsValid(player) || VRCUrl.IsNullOrEmpty(url)) return;
        string name = player.displayName.Trim();
        if (name.Length == 0 || Encoding.UTF8.GetBytes(name).Length > 64) return;
        DataDictionary entry = new DataDictionary();
        entry.Add("playername", name);
        entry.Add("completionseconds", ms / 1000d);
        entry.Add("clientkey", m_ClientKey);
        DataToken json;
        if (!VRCJson.TrySerializeToJson(entry, JsonExportType.Minify, out json)) return;
        string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json.String));
        // The endpoint expects its marker at character 15. Escape any path separator
        // in the copied data so even consecutive slashes survive HTTP routing.
        _data = (b64.Substring(0, 15) + "a" + b64.Substring(15)).Replace("/", "%2F");
        _base = url.Get();
        _expected = _base + _data;
    }

    public void RestoreData()
    {
        if (copyDataField.text != _data) copyDataField.text = _data;
    }

    public void NextPage()
    {
        if (_showingStats) return;
        if (StatsIsNext()) { ShowStats(); return; }
        if (_activity != Editing || _page >= PasteData || _data == "") return;
        _page++;
        Display();
        if (_page == PasteData && !_openedField)
        {
            _openedField = true;
            ResetAddress();
        }
    }

    public void PreviousPage()
    {
        if (_showingStats) { _showingStats = false; Display(); return; }
        if ((_page != CopyData && _page != PasteData) || (_activity != Editing && _activity != Retryable)) return;
        _activity = Editing;
        _page--;
        Display();
    }

    public void ResetAddress()
    {
        if (_showingStats || _page != PasteData || _activity != Editing) return;
        _settingUrl = true;
        urlInputField.SetUrl(url);
        _settingUrl = false;
        _touched = false;
        DisplayPaste();
    }

    private string InputText()
    {
        VRCUrl value = urlInputField.GetUrl();
        return VRCUrl.IsNullOrEmpty(value) ? "" : value.Get();
    }

    public void OnUrlInputChanged()
    {
        if (_showingStats || _settingUrl || _page != PasteData || _activity != Editing) return;
        _touched = true;
        DisplayPaste();
    }

    public void OnUrlInputEndEdit() { OnUrlInputChanged(); }

    private int PasteIssue(string input)
    {
        if (_data == "") return Foreign;
        if (input == _expected) return Valid;
        if (input == _base) return BaseOnly;
        if (input.Length == 0) return Empty;
        if (input != input.Trim()) return Space;
        if (!input.StartsWith(_base))
        {
            if (input == _data || _data.Contains(input)) return Overwritten;
            int insertion = input.IndexOf(_data);
            if (insertion >= 0 && input.Remove(insertion, _data.Length) == _base)
                return insertion == 0 ? BeforeAddress : InAddress;
            return DamagedAddress;
        }
        string suffix = input.Substring(_base.Length);
        if (suffix.StartsWith(_data))
        {
            string excess = suffix.Substring(_data.Length);
            return excess.StartsWith(_data) || _data.StartsWith(excess) ? Duplicate : Extra;
        }
        if (suffix.Contains(_data)) return Extra;
        if (_data.Contains(suffix)) return Partial;
        if (suffix.Contains(" ")) return Space;
        return Foreign;
    }

    private void DisplayPaste()
    {
        int issue = PasteIssue(InputText());
        bool error = issue != Valid && (_touched || issue != BaseOnly);
        string help = "";
        if (issue == Valid) help = "Your data matches. You can submit your time.";
        else if (error)
        {
            if (issue == Empty) help = "The box is empty. Restore the address and paste at its end.";
            else if (issue == BaseOnly) help = "Nothing was pasted. Go Back and copy your data.";
            else if (issue == Partial) help = "Only part was pasted. Go Back and copy all your data.";
            else if (issue == Duplicate) help = "Pasted more than once. Restore the address and paste once.";
            else if (issue == Overwritten) help = "Your data replaced the address. Restore it and paste at the end.";
            else if (issue == InAddress) help = "Your data is inside the address. Restore it and paste at the end.";
            else if (issue == BeforeAddress) help = "Your data is before the address. Restore it and paste at the end.";
            else if (issue == DamagedAddress) help = "The start of the address changed. Restore it and paste at the end.";
            else if (issue == Extra || issue == Space) help = "Extra text or a space was pasted. Restore the address and retry.";
            else help = "This data does not match your run. Go Back and copy it again.";
        }
        pasteFeedback.text = help;
        pasteFeedback.color = error ? new Color(1f, .78f, .48f) : new Color(.62f, .93f, .75f);
        resetButton.gameObject.SetActive(error && issue != BaseOnly);
        submitButton.gameObject.SetActive(issue == Valid);
    }

    private bool StatsIsNext()
    {
        return _page == Confirmed || (_page == Welcome && _data == "") || (_page == PasteData && _activity == Stopped);
    }

    public void ShowStats()
    {
        _showingStats = true;
        Display();
    }

    private void DisplayStats()
    {
        if (!m_Finished || !m_Finished.m_TimeStartTrigger) return;
        timestarttrigger clock = m_Finished.m_TimeStartTrigger;
        for (int i = 0; i < clock.respawns.Length; i++)
            statValues[i].text = clock.respawns[i] + " / " + clock.wrecks[i];
        for (int i = 0; i < clock.splits.Length; i++)
        {
            int ms = clock.splits[i];
            statValues[i + clock.respawns.Length].text = ms > 0
                ? (ms / 60000).ToString("00") + ":" + (ms / 1000 % 60).ToString("00") + "." + (ms % 1000).ToString("000")
                : "â€”";
        }
        statValues[statValues.Length - 1].text = clock.recoveries.ToString();
        riverFalls.text = clock.hazardFalls[0].ToString();
        lavaFalls.text = clock.hazardFalls[1].ToString();
        checkpointValue.text = m_Finished.ReachedCheckpoints() + " / " + m_Finished.checkpoints.Length;
    }

    private void Display()
    {
        int page = _showingStats ? Stats : _page;
        for (int i = 0; i < pages.Length; i++) pages[i].SetActive(i == page);
        pageNumber.text = (page + 1) + " / " + pages.Length;
        bool editing = _activity == Editing;
        bool paste = page == PasteData;
        bool statsNext = !_showingStats && StatsIsNext();
        nextButton.gameObject.SetActive(statsNext || (!_showingStats && (page == Welcome || page == CopyData)));
        nextLabel.text = statsNext ? "View run stats" : "Next";
        statsLink.gameObject.SetActive(!_showingStats && !statsNext);
        backButton.gameObject.SetActive(_showingStats || page == CopyData || (paste && (editing || _activity == Retryable)));
        spawnButton.gameObject.SetActive(_showingStats);
        pasteForm.SetActive(paste && editing);
        requestPanel.SetActive(paste && !editing);
        resetButton.gameObject.SetActive(false);
        submitButton.gameObject.SetActive(paste && _activity == Retryable && InputText() == _expected);
        submitLabel.text = _activity == Retryable ? "Retry submission" : "Submit";
        if (paste && editing) DisplayPaste();
        if (_showingStats) DisplayStats();
    }

    public void Fetch()
    {
        if (_showingStats || _page != PasteData || (_activity != Editing && _activity != Retryable) || _data == "") return;
        VRCUrl address = urlInputField.GetUrl();
        if (VRCUrl.IsNullOrEmpty(address) || address.Get() != _expected)
        {
            _activity = Editing;
            _touched = true;
            Display();
            return;
        }
        _outstanding++;
        _activity = Sending;
        _deadline = Time.realtimeSinceStartup + RequestTimeout;
        requestHeading.text = "Submitting your time...";
        requestDetail.text = "Waiting for the leaderboard to confirm your entry.";
        requestAdvice.text = "";
        Display();
        SendCustomEventDelayedSeconds(nameof(CheckRequest), RequestTimeout + .1f);
        VRCStringDownloader.LoadUrl(address, (IUdonEventReceiver)this);
    }

    public void CheckRequest()
    {
        if (_activity != Sending) return;
        float wait = _deadline - Time.realtimeSinceStartup;
        if (wait > 0f) SendCustomEventDelayedSeconds(nameof(CheckRequest), wait + .1f);
        else CheckFailure(0, "");
    }

    private bool AcceptReply(IVRCStringDownload result)
    {
        if (_outstanding == 0 || _page == Confirmed || result == null || VRCUrl.IsNullOrEmpty(result.Url)
            || result.Url.Get() != _expected) return false;
        _outstanding--;
        return true;
    }

    public override void OnStringLoadSuccess(IVRCStringDownload result)
    {
        if (!AcceptReply(result)) return;
        DataToken document, message;
        if (VRCJson.TryDeserializeFromJson(result.Result, out document) && document.TokenType == TokenType.DataDictionary
            && document.DataDictionary.TryGetValue("message", TokenType.String, out message))
        {
            string m = message.String;
            if (m == "Time added" || m == "Time improved" || m == "Time not improved")
            {
                diagnostics.CancelChecks();
                _outstanding = 0;
                _page = Confirmed;
                _activity = Editing;
                successDetail.text = "Thanks for playing";
                Display();
                return;
            }
        }
        CheckFailure(200, "");
    }

    public override void OnStringLoadError(IVRCStringDownload result)
    {
        if (AcceptReply(result)) CheckFailure(result.ErrorCode, result.Error);
    }

    private void CheckFailure(int code, string error)
    {
        // A timed-out request can still deliver a receipt. Only an active send
        // starts diagnostics. The read-only probes never resubmit a score.
        if (_activity != Sending) return;
        _failureCode = HTTPRequestErrorHandler.PolicyError(error) ? 0 : code;
        _activity = Checking;
        requestHeading.text = "Analysing error...";
        requestDetail.text = "Your time is saved while we check the connection.";
        requestAdvice.text = "";
        Display();
        diagnostics.CheckSubmission(code, error);
    }

    public void ProbeStarted(int step)
    {
        if (_activity != Checking) return;
        if (step == 0) requestHeading.text = "Testing internet access...";
        else if (step == 1) requestHeading.text = "Checking external URL access...";
        else requestHeading.text = "Testing server status...";
    }

    public void ProbeFinished(int outcome)
    {
        if (_activity != Checking) return;
        _activity = Retryable;
        requestAdvice.text = "";
        if (outcome == HTTPRequestErrorHandler.UrlsBlocked)
        {
            _activity = Stopped;
            requestHeading.text = "External URLs appear to be blocked";
            requestDetail.text = "Enable Allow Untrusted URLs in VRChat Settings.";
            requestAdvice.text = "You must rejoin to submit. Rejoining clears this run and its time.";
        }
        else if (_failureCode == 400 || _failureCode == 401 || _failureCode == 403)
        {
            _activity = Stopped;
            requestHeading.text = "The leaderboard refused this entry";
            requestDetail.text = "Please tell the world creator the server returned HTTP " + _failureCode + ".";
        }
        else if (outcome == HTTPRequestErrorHandler.ConnectionProblem)
        {
            requestHeading.text = "Connection interrupted";
            requestDetail.text = "Check your internet connection and retry here. Your time is saved.";
        }
        else if (_failureCode == 429 || outcome == HTTPRequestErrorHandler.ServerProblem)
        {
            requestHeading.text = _failureCode == 429 ? "The leaderboard is busy" : "The leaderboard is unavailable";
            requestDetail.text = "Give it a moment, then retry. Your time is saved.";
        }
        else
        {
            requestHeading.text = "Ready to try again";
            requestDetail.text = "The leaderboard is responding again. Retry to confirm your time.";
        }
        Display();
    }

    public void ReturnToSpawn()
    {
        if (returnButton) returnButton.Interact();
    }
}
