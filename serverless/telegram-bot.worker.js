// Telegram-бот «Project Wardens» — Cloudflare Worker (раніше тут жила «Хоругва»).
// Ролі:
//  1) /webhook ← Telegram:
//     - /start → вступ: картинка + текст + кнопка «Грати» (відкриває гру як Mini App);
//     - /start room_<код> (посилання-запрошення від друга) → кнопка «Приєднатись» прямо в його кімнату;
//     - будь-яке інше повідомлення → та сама кнопка «Грати».
//  2) /room/<код> ← гра (WebSocket): кімната до трьох гравців (Durable Object WardensRoom).
//     Сервер нічого не рахує: він лише пересилає повідомлення кожного гравця решті
//     (уся гра рахується в хоста, див. ArcherNet.cs у гілці rigulite-archer).
//
// ТЕКСТИ/КАРТИНКА — у public/bot-config.json (деплоїться на Pages разом із грою).
// ДЕПЛОЙ: push у main зі зміною serverless/* → GitHub Actions → wrangler deploy (deploy-worker.yml).
// Секрет BOT_TOKEN живе в дашборді Cloudflare, у репо його немає.

import { DurableObject } from 'cloudflare:workers';

const DEFAULT_CONFIG_URL = 'https://ostapkutniak.github.io/zagaltsi/bot-config.json';
const FALLBACK = {
  intro: { photo: '', text: 'Project Wardens. Збирай загін і рушай у підземелля.' },
  menuText: 'Project Wardens',
  playButton: 'Грати',
  inviteText: 'Тебе кличуть у загін Project Wardens! Натисни, щоб приєднатись до гри.',
  joinButton: 'Приєднатись',
};

async function loadConfig(env) {
  try {
    const r = await fetch((env.CONFIG_URL || DEFAULT_CONFIG_URL) + '?t=' + Date.now());
    if (r.ok) { const c = await r.json(); return { ...FALLBACK, ...c }; }
  } catch { /* Pages недоступний → вбудований запас */ }
  return FALLBACK;
}

function gameUrl(env, startParam) {
  const base = (env.GAME_URL || 'https://ostapkutniak.github.io/zagaltsi/wardens/').replace(/\/?$/, '/');
  return startParam ? `${base}?startapp=${encodeURIComponent(startParam)}` : base;
}

// Постійна клавіатура під рядком вводу: одна кнопка, що відкриває гру.
function playKeyboard(env, cfg) {
  return { keyboard: [[{ text: cfg.playButton, web_app: { url: gameUrl(env) } }]], resize_keyboard: true, is_persistent: true };
}

async function tg(env, method, body) {
  const r = await fetch(`https://api.telegram.org/bot${env.BOT_TOKEN}/${method}`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  return r.json();
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);

    // ── Кімната гри: wss://<worker>/room/<КОД>?role=host|guest&name=<ім'я>&id=<id клієнта> ─
    const m = url.pathname.match(/^\/room\/([A-Za-z0-9]{4,8})$/);
    if (m) {
      const id = env.ROOMS.idFromName(m[1].toUpperCase());
      return env.ROOMS.get(id).fetch(request);
    }

    // ── Telegram webhook ─────────────────────────────────────────────────────
    if (url.pathname === '/webhook' && request.method === 'POST') {
      const update = await request.json().catch(() => null);
      const msg = update?.message;
      if (msg?.chat?.id) {
        const cfg = await loadConfig(env);
        const text = typeof msg.text === 'string' ? msg.text.trim() : '';
        const startArg = text.startsWith('/start') ? text.slice(6).trim() : '';
        const room = /^room_([A-Za-z0-9]{4,8})$/.exec(startArg);
        if (room) {
          // запрошення: кнопка відкриває гру одразу в кімнаті друга
          await tg(env, 'sendMessage', {
            chat_id: msg.chat.id,
            text: cfg.inviteText,
            reply_markup: { inline_keyboard: [[{ text: cfg.joinButton, web_app: { url: gameUrl(env, 'room_' + room[1].toUpperCase()) } }]] },
          });
          await tg(env, 'sendMessage', { chat_id: msg.chat.id, text: cfg.menuText, reply_markup: playKeyboard(env, cfg) });
        } else if (text.startsWith('/start') && cfg.intro?.photo) {
          await tg(env, 'sendPhoto', { chat_id: msg.chat.id, photo: cfg.intro.photo, caption: cfg.intro.text, reply_markup: playKeyboard(env, cfg) });
        } else {
          await tg(env, 'sendMessage', { chat_id: msg.chat.id, text: cfg.intro?.text || cfg.menuText, reply_markup: playKeyboard(env, cfg) });
        }
      }
      return new Response('ok');
    }

    return new Response('Project Wardens bot worker', { status: 200 });
  },
};

// ── Кімната до трьох гравців: хост (той, хто створив, місце 0) і два гості (місця 1 і 2) ──
// WebSocket Hibernation API: поки ніхто нічого не шле, об'єкт спить і нічого не коштує.
// Повідомлення гравця (JSON-об'єкт) йде всім іншим, сервер лише дописує, від кого: {"p":<місце>, ...}.
// Свої повідомлення сервера:
//   {"t":"hello","you":<місце>,"peers":[{"p":<місце>,"name":...}]}  — щойно під'єднався: хто вже тут
//   {"t":"peer","p":<місце>,"on":true|false,"name":...}           — гравець прийшов / пішов
//   {"t":"nohost"} + close 4004                                    — гість прийшов у кімнату, якої немає
//   {"t":"full"} + close 4005                                      — у кімнаті вже троє
// Гість, що перепід'єднався з тим самим id, займає своє старе місце.
const MAX_GUESTS = 2;

export class WardensRoom extends DurableObject {
  async fetch(request) {
    if (request.headers.get('Upgrade') !== 'websocket') return new Response('expected websocket', { status: 426 });
    const url = new URL(request.url);
    const isHost = url.searchParams.get('role') === 'host';
    const name = (url.searchParams.get('name') || '').slice(0, 32);
    const id = (url.searchParams.get('id') || '').slice(0, 40);

    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    const refuse = (t, code) => {
      server.accept();
      server.send(JSON.stringify({ t }));
      server.close(code, t);
      return new Response(null, { status: 101, webSocket: client });
    };

    let slot;
    if (isHost) slot = 0;
    else {
      if (this.live(0).length === 0) return refuse('nohost', 4004);
      // the same guest again (a reconnect): his old place
      for (let s = 1; s <= MAX_GUESTS && slot === undefined; s++)
        if (id && this.live(s).some((ws) => (ws.deserializeAttachment() || {}).id === id)) slot = s;
      for (let s = 1; s <= MAX_GUESTS && slot === undefined; s++)
        if (this.live(s).length === 0) slot = s;
      if (slot === undefined) return refuse('full', 4005);
    }

    // the same place again = a reconnect (or a second tab): the old socket goes
    for (const old of this.live(slot)) {
      old.serializeAttachment({ ...(old.deserializeAttachment() || {}), replaced: true });
      try { old.close(4000, 'replaced'); } catch { /* already gone */ }
    }

    this.ctx.acceptWebSocket(server, ['p' + slot]);
    server.serializeAttachment({ slot, name, id });
    const peers = [];
    for (const ws of this.others(slot)) {
      const a = ws.deserializeAttachment() || {};
      peers.push({ p: a.slot, name: a.name || '' });
      try { ws.send(JSON.stringify({ t: 'peer', p: slot, on: true, name })); } catch { /* going */ }
    }
    server.send(JSON.stringify({ t: 'hello', you: slot, peers }));
    return new Response(null, { status: 101, webSocket: client });
  }

  /// the open sockets of a place (not the replaced or closing ones)
  live(slot) {
    return this.ctx.getWebSockets('p' + slot).filter((ws) => {
      const a = ws.deserializeAttachment() || {};
      return !a.replaced && !a.gone;
    });
  }

  /// the open sockets of every other place
  others(slot) {
    const out = [];
    for (let s = 0; s <= MAX_GUESTS; s++) if (s !== slot) out.push(...this.live(s));
    return out;
  }

  async webSocketMessage(ws, message) {
    const a = ws.deserializeAttachment() || {};
    if (a.replaced || a.gone || typeof message !== 'string' || message[0] !== '{') return;
    const rest = message.slice(1).trim();
    const signed = '{"p":' + a.slot + (rest === '}' ? '' : ',') + rest;
    for (const p of this.others(a.slot)) {
      try { p.send(signed); } catch { /* that one is going */ }
    }
  }

  async webSocketClose(ws, code) {
    this.left(ws);
    try { ws.close(code === 1005 || code === 1006 ? 1000 : code, 'bye'); } catch { /* closed */ }
  }

  async webSocketError(ws) {
    this.left(ws);
  }

  left(ws) {
    const a = ws.deserializeAttachment() || {};
    if (a.replaced || a.gone) return;
    ws.serializeAttachment({ ...a, gone: true });
    if (this.live(a.slot).length > 0) return;   // a newer socket of the same place is here
    for (const p of this.others(a.slot)) {
      try { p.send(JSON.stringify({ t: 'peer', p: a.slot, on: false, name: a.name || '' })); } catch { /* gone */ }
    }
  }
}
