// Project Wardens: the browser side of the network and of Telegram (WebGL builds only).
// C# polls this every frame (ArcherNetSocket): no callbacks into Unity, so nothing depends on SendMessage.
var WardensWeb = {
  $WW: { ws: null, queue: [], state: 0, code: 0 },

  WardensWsOpen: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    if (WW.ws) { try { WW.ws.close(); } catch (e) { } }
    WW.queue = []; WW.state = 1; WW.code = 0;
    var ws = new WebSocket(url);
    WW.ws = ws;
    ws.onopen = function () { if (WW.ws === ws) WW.state = 2; };
    ws.onmessage = function (e) { if (WW.ws === ws && typeof e.data === 'string') WW.queue.push(e.data); };
    ws.onclose = function (e) { if (WW.ws === ws) { WW.state = 3; WW.code = e.code; } };
    ws.onerror = function () { };
  },

  // 0 closed, 1 connecting, 2 open, 3 lost
  WardensWsState: function () { return WW.state; },
  WardensWsCloseCode: function () { return WW.code; },

  WardensWsSend: function (strPtr) {
    if (WW.ws && WW.state === 2) { try { WW.ws.send(UTF8ToString(strPtr)); } catch (e) { } }
  },

  WardensWsClose: function () {
    var ws = WW.ws;
    WW.ws = null; WW.state = 0; WW.queue = [];
    if (ws) { try { ws.close(1000, 'bye'); } catch (e) { } }
  },

  // the next message, or null
  WardensWsPoll: function () {
    if (WW.queue.length === 0) return 0;
    var s = WW.queue.shift();
    var n = lengthBytesUTF8(s) + 1;
    var p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },

  // ?startapp=room_XXXX (the invite link) or Telegram's start_param
  WardensStartParam: function () {
    var s = window.wardensStartParam || '';
    var n = lengthBytesUTF8(s) + 1;
    var p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },

  // the player's first name in Telegram ('' outside Telegram)
  WardensUserName: function () {
    var u = window.wardensUser;
    var s = u ? (u.first_name || u.username || '') : '';
    var n = lengthBytesUTF8(s) + 1;
    var p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },

  // Telegram's "share to a chat" sheet with the invite link; outside Telegram the link goes to the clipboard
  WardensShare: function (urlPtr, textPtr) {
    var url = UTF8ToString(urlPtr), text = UTF8ToString(textPtr);
    var share = 'https://t.me/share/url?url=' + encodeURIComponent(url) + '&text=' + encodeURIComponent(text);
    var tg = window.Telegram && window.Telegram.WebApp;
    try { if (navigator.clipboard) navigator.clipboard.writeText(url); } catch (e) { }
    if (tg && tg.initData && tg.openTelegramLink) tg.openTelegramLink(share);
    else window.open(share, '_blank');
  },

  WardensCopy: function (strPtr) {
    try { if (navigator.clipboard) navigator.clipboard.writeText(UTF8ToString(strPtr)); } catch (e) { }
  },
};
autoAddDeps(WardensWeb, '$WW');
mergeInto(LibraryManager.library, WardensWeb);
