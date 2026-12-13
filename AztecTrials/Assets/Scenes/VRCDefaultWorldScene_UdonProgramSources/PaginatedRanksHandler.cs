using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Data;
using VRC.SDK3.StringLoading;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class PaginatedRanksHandler : UdonSharpBehaviour
{
    [Tooltip("Read-only /data/page/ addresses, in server page order.")]
    public VRCUrl[] pageUrls;
    public HTTPRequestErrorHandler diagnostics;
    public TMP_Text title, pageNumber, status, advice, refreshLabel;
    public GameObject columnHeadings;
    public RectTransform notice;
    public GameObject[] rows;
    public TMP_Text[] ranks, names, times;
    public Button previous, next, refresh;

    private const int Rows = 10, BatchSize = 100, WindowsPerBatch = BatchSize / Rows;
    private const float ReadSpacing = 6f, Timeout = 35f;
    // Two neighbouring server pages cover both directions across a 100-place boundary.
    private DataList[] _cache = new DataList[2];
    private int[] _batches = { -1, -1 };
    private int _shown, _target, _lastPage = -1, _failureCode;
    private bool _queued, _checking, _retry, _refreshing, _timeoutScheduled;
    private VRCUrl _pending;
    private float _readAfter, _due, _deadline;

    private void OnEnable()
    {
        _shown = 0;
        Request(0, true);
    }

    private void OnDisable()
    {
        _queued = _checking = _retry = _timeoutScheduled = false;
        _pending = null;
        if (diagnostics) diagnostics.CancelChecks();
    }

    private int Slot(int batch)
    {
        if (_batches[0] == batch) return 0;
        if (_batches[1] == batch) return 1;
        return -1;
    }

    private bool Busy() { return _queued || !VRCUrl.IsNullOrEmpty(_pending) || _checking; }

    public void NextPage()
    {
        if (!Busy() && next.interactable) Request(_shown + 1, false);
    }

    public void PrevPage()
    {
        if (!Busy() && _shown > 0) Request(_shown - 1, false);
    }

    public void Refresh()
    {
        if (!Busy()) Request(_retry ? _target : _shown, true);
    }

    private void Request(int page, bool force)
    {
        _target = page;
        _retry = false;
        _refreshing = force && page / WindowsPerBatch == _shown / WindowsPerBatch;
        status.text = "";
        advice.text = "";
        if (!force && Slot(page / WindowsPerBatch) >= 0)
        {
            _shown = page;
            Render();
            return;
        }
        int batch = page / WindowsPerBatch;
        if (pageUrls == null || batch < 0 || batch >= pageUrls.Length || VRCUrl.IsNullOrEmpty(pageUrls[batch]))
        {
            status.text = "This leaderboard page is unavailable.";
            advice.text = "Please let the world creator know.";
            Render();
            return;
        }
        _queued = true;
        status.text = force && Slot(batch) >= 0 ? "Refreshing times..." : "Loading times...";
        _due = Mathf.Max(_readAfter, Time.realtimeSinceStartup + .2f);
        SendCustomEventDelayedSeconds(nameof(_Read), _due - Time.realtimeSinceStartup + .05f);
        Render();
    }

    public void _Read()
    {
        if (!_queued || !gameObject.activeInHierarchy) return;
        float wait = _due - Time.realtimeSinceStartup;
        if (wait > 0f) { SendCustomEventDelayedSeconds(nameof(_Read), wait + .05f); return; }
        _queued = false;
        _pending = pageUrls[_target / WindowsPerBatch];
        _readAfter = Time.realtimeSinceStartup + ReadSpacing;
        _deadline = Time.realtimeSinceStartup + Timeout;
        if (!_timeoutScheduled)
        {
            _timeoutScheduled = true;
            SendCustomEventDelayedSeconds(nameof(_CheckTimeout), Timeout + .1f);
        }
        VRCStringDownloader.LoadUrl(_pending, (IUdonEventReceiver)this);
    }

    public void _CheckTimeout()
    {
        _timeoutScheduled = false;
        if (VRCUrl.IsNullOrEmpty(_pending)) return;
        float wait = _deadline - Time.realtimeSinceStartup;
        if (wait > 0f)
        {
            _timeoutScheduled = true;
            SendCustomEventDelayedSeconds(nameof(_CheckTimeout), wait + .1f);
        }
        else Fail(0, "timeout");
    }

    private bool Expected(IVRCStringDownload reply)
    {
        return gameObject.activeInHierarchy && !VRCUrl.IsNullOrEmpty(_pending) && reply != null
            && !VRCUrl.IsNullOrEmpty(reply.Url) && reply.Url.Get() == _pending.Get();
    }

    public override void OnStringLoadSuccess(IVRCStringDownload reply)
    {
        if (!Expected(reply)) return;
        DataToken root, players;
        if (string.IsNullOrEmpty(reply.Result) || !VRCJson.TryDeserializeFromJson(reply.Result, out root)
            || root.TokenType != TokenType.DataDictionary || !root.DataDictionary.TryGetValue("players", TokenType.DataList, out players)
            || !ValidRows(players.DataList)) { Fail(200, ""); return; }

        _pending = null;
        status.text = "";
        advice.text = "";
        int batch = _target / WindowsPerBatch;
        DataList list = players.DataList;
        int slot = Slot(batch);
        if (slot < 0) slot = _batches[0] == _shown / WindowsPerBatch ? 1 : 0;
        if (_refreshing && list.Count > 0)
        {
            _cache[1 - slot] = null;
            _batches[1 - slot] = -1;
            _lastPage = -1;
        }
        if (list.Count == 0 && batch > 0)
        {
            _lastPage = batch * WindowsPerBatch - 1;
            if (Slot(batch) >= 0) { _cache[slot] = null; _batches[slot] = -1; }
            if (Slot(_shown / WindowsPerBatch) < 0) { _shown = 0; Request(0, true); return; }
            status.text = "You have reached the last recorded time.";
            Render();
            return;
        }
        _cache[slot] = list;
        _batches[slot] = batch;
        if (list.Count < BatchSize) _lastPage = batch * WindowsPerBatch + Mathf.Max(0, list.Count - 1) / Rows;
        _shown = _lastPage < 0 ? _target : Mathf.Min(_target, _lastPage);
        Render();
    }

    // Validate before replacing the displayed batch. A malformed response must never renumber the standings.
    private bool ValidRows(DataList list)
    {
        if (list.Count > BatchSize) return false;
        for (int i = 0; i < list.Count; i++)
        {
            DataToken row, name, seconds;
            if (!list.TryGetValue(i, TokenType.DataDictionary, out row)
                || !row.DataDictionary.TryGetValue("playername", TokenType.String, out name)
                || string.IsNullOrEmpty(name.String)
                || !row.DataDictionary.TryGetValue("completionseconds", TokenType.Double, out seconds)
                || !(seconds.Double >= 0d && seconds.Double <= 2147483d)) return false;
        }
        return true;
    }

    public override void OnStringLoadError(IVRCStringDownload reply)
    {
        if (Expected(reply)) Fail(reply.ErrorCode, reply.Error);
    }

    private void Fail(int code, string message)
    {
        _pending = null;
        _failureCode = code;
        _checking = true;
        status.text = "Checking the connection...";
        advice.text = Slot(_shown / WindowsPerBatch) >= 0 ? "Your last loaded times are still shown." : "Please wait while the connection is checked.";
        Render();
        diagnostics.CheckLeaderboard(code, message);
    }

    public void ProbeStarted(int step)
    {
        if (!_checking) return;
        status.text = step == 0 ? "Testing internet access..." : step == 1 ? "Testing external URL access..." : "Testing the leaderboard server...";
        advice.text = "Connection check " + (step + 1) + " of 3";
    }

    public void ProbeFinished(int outcome)
    {
        if (!_checking) return;
        _checking = false;
        _retry = true;
        if (outcome == HTTPRequestErrorHandler.UrlsBlocked)
        {
            status.text = "VRChat may be blocking external URLs.";
            advice.text = "Enable Allow Untrusted URLs in Settings, then rejoin the world.";
        }
        else if (outcome == HTTPRequestErrorHandler.ConnectionProblem)
        {
            status.text = "The internet connection was interrupted.";
            advice.text = "Check your connection, then select Retry.";
        }
        else if (_failureCode == 429)
        {
            status.text = "The leaderboard is receiving too many requests.";
            advice.text = "Wait a moment, then select Retry.";
        }
        else if (_failureCode == 401 || _failureCode == 403 || _failureCode == 400 || _failureCode == 404)
        {
            status.text = "The server refused this page (HTTP " + _failureCode + ").";
            advice.text = "Try again later. If this continues, tell the world creator.";
        }
        else if (_failureCode == 200 || outcome == HTTPRequestErrorHandler.ServerProblem)
        {
            status.text = _failureCode == 200 ? "The server sent unreadable standings." : "The leaderboard server is unavailable.";
            advice.text = "Give it a moment, then select Retry.";
        }
        else
        {
            status.text = "The leaderboard is responding again.";
            advice.text = "Select Retry to load the page you requested.";
        }
        Render();
    }

    private void Render()
    {
        int slot = Slot(_shown / WindowsPerBatch);
        int start = (_shown % WindowsPerBatch) * Rows;
        int count = slot < 0 ? 0 : Mathf.Clamp(_cache[slot].Count - start, 0, Rows);
        int first = _shown * Rows + 1;
        title.text = _shown == 0 ? "Top 10" : "Ranks " + first + "–" + (first + count - 1);
        pageNumber.text = "Page " + (_shown + 1) + (_lastPage < 0 ? "" : " of " + (_lastPage + 1));
        columnHeadings.SetActive(count > 0);
        for (int i = 0; i < Rows; i++)
        {
            bool visible = i < count;
            rows[i].SetActive(visible);
            if (!visible) continue;
            DataDictionary row = _cache[slot][start + i].DataDictionary;
            ranks[i].text = (first + i).ToString("00");
            names[i].text = row["playername"].String.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            int ms = (int)(row["completionseconds"].Double * 1000d + .5d);
            times[i].text = (ms / 3600000).ToString("00") + ":" + (ms / 60000 % 60).ToString("00") + ":"
                + (ms / 1000 % 60).ToString("00") + "." + (ms % 1000).ToString("000");
        }
        bool ready = !Busy();
        if (ready && !_retry && slot >= 0 && count == 0)
        {
            status.text = "No times have been recorded yet.";
            advice.text = "Finish the course and submit your time to set the first mark.";
        }
        notice.gameObject.SetActive(status.text != "");
        notice.anchoredPosition = new Vector2(32f, count == 0 ? -239f : -455f);
        previous.interactable = ready && _shown > 0;
        next.interactable = ready && count == Rows && (_lastPage < 0 || _shown < _lastPage)
            && pageUrls != null && _shown + 1 < pageUrls.Length * WindowsPerBatch;
        refresh.interactable = ready;
        refreshLabel.text = _retry ? "Retry" : "Refresh";
    }
}
