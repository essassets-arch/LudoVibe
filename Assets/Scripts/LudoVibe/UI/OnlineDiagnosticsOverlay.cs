#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Text;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Developer-only Multiplayer Diagnostics HUD (MP-016).
    /// Compiled strictly out of Release builds (#if UNITY_EDITOR || DEVELOPMENT_BUILD).
    /// Surfaces live NGO/Relay state, PlayerId, Seat, Role, RTT, Sequence, StateVersion, StateHash,
    /// ReconnectAttempts, SnapshotSync status, LastError, and a QA-MP-12 "SIM DROP" trigger.
    /// </summary>
    public sealed class OnlineDiagnosticsOverlay : MonoBehaviour
    {
        private OnlineMatchCoordinator _online;
        private GameObject _panelGo;
        private TextMeshProUGUI _metricsText;
        private TextMeshProUGUI _toggleLabel;
        private bool _expanded;
        private float _refreshTimer;
        private readonly StringBuilder _sb = new StringBuilder(384);

        public bool IsExpanded => _expanded;
        public string LatestReadout => _metricsText != null ? _metricsText.text : string.Empty;

        public void Build(RectTransform portraitViewport, OnlineMatchCoordinator online)
        {
            _online = online;

            // Compact non-intrusive top-center pill button (avoids Back button & Profile avatar on left and Coin pill on right)
            var toggleImg = UiKit.CreateImage("OnlineDiagToggle", portraitViewport, null, new Color(0.03f, 0.08f, 0.20f, 0.85f), true);
            UiKit.SetAnchor(toggleImg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(136f, 36f));
            var btn = toggleImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = toggleImg;
            btn.onClick.AddListener(ToggleExpanded);

            _toggleLabel = UiKit.CreateText("Lbl", toggleImg.transform, "NET DBG", 18f, Palette.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.StretchFill(_toggleLabel.rectTransform, 6f, 6f, 2f, 2f);

            // Expandable translucent telemetry card
            var panelImg = UiKit.CreateImage("OnlineDiagPanel", portraitViewport, null, new Color(0.02f, 0.05f, 0.14f, 0.92f), true);
            UiKit.SetAnchor(panelImg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(560f, 380f));
            _panelGo = panelImg.gameObject;

            _metricsText = UiKit.CreateText("DiagMetrics", panelImg.transform, "Initializing diagnostics...", 20f, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Normal, TextStroke.None);
            UiKit.StretchFill(_metricsText.rectTransform, 14f, 14f, 12f, 68f);

            // QA-MP-12 deterministic transport drop trigger button
            var dropImg = UiKit.CreateImage("SimDropBtn", panelImg.transform, null, new Color(0.75f, 0.14f, 0.18f, 0.95f), true);
            UiKit.SetAnchor(dropImg.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 12f), new Vector2(210f, 46f));
            var dropBtn = dropImg.gameObject.AddComponent<Button>();
            dropBtn.targetGraphic = dropImg;
            dropBtn.onClick.AddListener(() => _online?.SimulateTransportDropForQa());
            var dropTxt = UiKit.CreateText("Txt", dropImg.transform, "SIM DROP (QA-12)", 18f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, TextStroke.None);
            UiKit.StretchFill(dropTxt.rectTransform, 4f, 4f, 2f, 2f);

            _panelGo.SetActive(false);
            RefreshReadout();
        }

        public void ToggleExpanded()
        {
            _expanded = !_expanded;
            if (_panelGo != null)
            {
                _panelGo.SetActive(_expanded);
                if (_expanded) _panelGo.transform.SetAsLastSibling();
            }
            if (_toggleLabel != null)
                _toggleLabel.text = _expanded ? "NET DBG ▲" : "NET DBG ▼";
            if (_expanded) RefreshReadout();
        }

        private void Update()
        {
            if (!_expanded) return;
            _refreshTimer += Time.unscaledDeltaTime;
            if (_refreshTimer >= 0.25f)
            {
                _refreshTimer = 0f;
                RefreshReadout();
            }
        }

        public void RefreshReadout()
        {
            if (_metricsText == null) return;
            _sb.Clear();

            var nm = MultiplayerBootstrap.ActiveNetworkManager;
            var utp = nm != null ? nm.GetComponent<UnityTransport>() : null;
            ulong rttMs = 0;
            if (nm != null && nm.IsListening && utp != null && !nm.IsHost)
            {
                try { rttMs = utp.GetCurrentRtt(NetworkManager.ServerClientId); }
                catch { rttMs = 0; }
            }

            string connState = _online != null ? $"{_online.State} / {_online.NetManager.Recovery.State}" : "NoCoordinator";
            string pid = _online?.Auth?.PlayerId ?? string.Empty;
            if (string.IsNullOrEmpty(pid)) pid = "unauthenticated";
            string seat = _online != null && _online.LocalSeatColor.HasValue ? _online.LocalSeatColor.Value.ToString() : "None";
            string role = _online != null && _online.Sessions.IsInSession ? (_online.Sessions.IsHost ? "HOST" : "GUEST") : "OFFLINE";
            string relay = (nm != null && nm.IsListening) ? $"Listening ({(nm.IsHost ? "Host" : (nm.IsConnectedClient ? "Client" : "Connecting"))})" : "Stopped";
            int seq = _online != null ? _online.NetManager.LastAppliedSequence : 0;
            int ver = _online != null ? _online.NetManager.LocalMirror.StateVersion : 0;
            uint hash = _online != null ? _online.NetManager.LastVerifiedStateHash : 0u;
            int hashErrs = _online != null ? _online.NetManager.StateHashMismatchCount : 0;
            int retries = _online != null ? _online.NetManager.Recovery.ReconnectAttempts : 0;
            bool synced = _online != null && _online.NetManager.HasSyncedSnapshot;
            int resyncs = _online != null ? _online.NetManager.SnapshotResyncCount : 0;
            string err = _online != null
                ? (!string.IsNullOrEmpty(_online.LastStatusMessage) ? _online.LastStatusMessage : _online.NetManager.LastRejectionReason)
                : string.Empty;
            if (string.IsNullOrEmpty(err)) err = "None";

            _sb.AppendLine($"State: {connState}");
            _sb.AppendLine($"PlayerId: {pid}  |  Seat: {seat}  |  Role: {role}");
            _sb.AppendLine($"Relay/NGO: {relay}  |  RTT: {rttMs} ms");
            _sb.AppendLine($"Seq: {seq}  |  StateVer: {ver}  |  Hash: 0x{hash:X8} (err:{hashErrs})");
            _sb.AppendLine($"Reconnects: {retries}  |  Snapshot: {(synced ? "SYNCED" : "PENDING")} (#{resyncs})");
            _sb.Append($"LastErr: {err}");

            _metricsText.text = _sb.ToString();
        }
    }
}
#endif
