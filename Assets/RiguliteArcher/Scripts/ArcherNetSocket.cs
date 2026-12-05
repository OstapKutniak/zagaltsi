using System;
using System.Collections.Concurrent;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace Art.RiguliteArcher {
    /// One WebSocket to the room server, text messages only. In the WebGL build it is the browser's WebSocket
    /// (Plugins/WardensWeb.jslib, polled every frame); in the editor and on Windows .NET's ClientWebSocket, so the
    /// editor can play against the browser. Everything is read on the main thread through TryReceive.
    public class ArcherNetSocket {
        public enum Status { Closed, Connecting, Open, Lost }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void WardensWsOpen(string url);
        [DllImport("__Internal")] private static extern int WardensWsState();
        [DllImport("__Internal")] private static extern int WardensWsCloseCode();
        [DllImport("__Internal")] private static extern void WardensWsSend(string text);
        [DllImport("__Internal")] private static extern void WardensWsClose();
        [DllImport("__Internal")] private static extern string WardensWsPoll();

        public Status State => (Status)WardensWsState();
        public int CloseCode => WardensWsCloseCode();
        public void Open(string url) => WardensWsOpen(url);
        public void Send(string text) => WardensWsSend(text);
        public void Close() => WardensWsClose();

        public bool TryReceive(out string text) {
            text = WardensWsPoll();
            return text != null;
        }
#else
        private ClientWebSocket _ws;
        private CancellationTokenSource _cts;
        private readonly ConcurrentQueue<string> _in = new();
        private readonly ConcurrentQueue<string> _out = new();
        private volatile Status _status = Status.Closed;
        private volatile int _closeCode;
        private int _generation;

        public Status State => _status;
        public int CloseCode => _closeCode;

        public void Open(string url) {
            Close();
            int gen = ++_generation;
            _cts = new CancellationTokenSource();
            _ws = new ClientWebSocket();
            _status = Status.Connecting;
            _closeCode = 0;
            ClientWebSocket ws = _ws;
            CancellationToken ct = _cts.Token;
            Task.Run(async () => {
                try {
                    await ws.ConnectAsync(new Uri(url), ct);
                    if (gen != _generation) return;
                    _status = Status.Open;
                    _ = Task.Run(() => SendLoop(ws, ct, gen));
                    var buf = new byte[64 * 1024];
                    var sb = new StringBuilder();
                    while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested) {
                        WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                        if (r.MessageType == WebSocketMessageType.Close) {
                            _closeCode = (int)(r.CloseStatus ?? WebSocketCloseStatus.Empty);
                            break;
                        }
                        sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                        if (r.EndOfMessage) {
                            _in.Enqueue(sb.ToString());
                            sb.Clear();
                        }
                    }
                } catch (Exception e) {
                    if (gen == _generation && !(e is OperationCanceledException)) Debug.Log("[ArcherNet] socket: " + e.Message);
                }
                if (gen == _generation && _status != Status.Closed) _status = Status.Lost;
            });
        }

        private async Task SendLoop(ClientWebSocket ws, CancellationToken ct, int gen) {
            try {
                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested && gen == _generation) {
                    while (_out.TryDequeue(out string text)) {
                        byte[] bytes = Encoding.UTF8.GetBytes(text);
                        await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct);
                    }
                    await Task.Delay(5, ct);
                }
            } catch (Exception) { /* the receive loop reports the loss */ }
        }

        public void Send(string text) {
            if (_status == Status.Open) _out.Enqueue(text);
        }

        public bool TryReceive(out string text) => _in.TryDequeue(out text);

        public void Close() {
            _generation++;
            _status = Status.Closed;
            try { _cts?.Cancel(); } catch (Exception) { }
            ClientWebSocket ws = _ws;
            _ws = null;
            if (ws != null) {
                try { _ = ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch (Exception) { }
            }
            while (_in.TryDequeue(out _)) { }
            while (_out.TryDequeue(out _)) { }
        }
#endif
    }
}
