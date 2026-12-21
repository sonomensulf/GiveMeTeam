// Групповой чат: курсорная выдача (before_id / after_id), опрос новых сообщений
import { api, query } from "./api.js";
import { el, action, date, profileLink, showMessage } from "./ui.js";
import { messageError } from "./validation.js";
import { fromServer, onlyNewer } from "./chat-logic.js";

const POLL_MS = 4000;

export function createChat(root, { announcementId, me, isAuthor, onAccessLost }) {
  const url = `/announcements/${announcementId}/messages`;
  const box = el("div", { className: "chat-box" });
  const status = el("div");
  const input = el("textarea", { maxLength: 2000, placeholder: "Сообщение (Enter: отправить)", rows: 2 });
  const send = el("button", { type: "submit" }, "Отправить");
  const form = el("form", {}, el("div", { className: "field" }, input), send);
  root.replaceChildren(el("h2", {}, "Чат группы"), box, status, form);

  let newestId = 0;      // курсор after_id
  let oldestId = null;   // курсор before_id
  let hasOlder = false;
  let loadingOlder = false;
  let stopped = false;
  let timer = null;

  const render = (m) => {
    const node = el("div", { className: m.sender.id === me.id ? "msg own" : "msg" });
    const canDelete = isAuthor || m.sender.id === me.id;
    node.append(
      el("small", {}, profileLink(m.sender), date(m.created_at),
        canDelete && action("Удалить", async () => {
          await api.delete(`/messages/${m.id}`);
          node.remove();
        }, { secondary: true, confirmText: "Удалить сообщение?" })),
      el("div", { className: "pre" }, m.body));
    return node;
  };

  const atBottom = () => box.scrollHeight - box.scrollTop - box.clientHeight < 40;
  const toBottom = () => { box.scrollTop = box.scrollHeight; };

  // Потеряли доступ (403), чат закрыт (409) или объявление удалено (404)
  const fail = (e) => {
    if ([401, 403, 404].includes(e.status) || e.code === "chat_closed") {
      stopped = true;
      clearTimeout(timer);
      root.hidden = true;
      onAccessLost?.(e);
    } else {
      showMessage(status, e.message);
    }
  };

  // ── 1. Открытие чата: последние сообщения без курсоров ──
  async function open() {
    const page = await api.get(url);
    const items = fromServer(page.items);   // старые сверху, новые снизу
    box.append(...items.map(render));
    newestId = items.at(-1)?.id ?? 0;
    oldestId = items[0]?.id ?? null;
    hasOlder = page.has_more;
    toBottom();
    await loadOlderIfNeeded();
  }

  // ── 2. Прокрутка вверх: более старые сообщения ──
  async function loadOlderIfNeeded() {
    if (stopped || loadingOlder || !hasOlder || box.scrollTop > 40) return;
    loadingOlder = true;
    try {
      const page = await api.get(url + query({ before_id: oldestId }));
      const items = fromServer(page.items);
      const height = box.scrollHeight;
      box.prepend(...items.map(render));
      box.scrollTop += box.scrollHeight - height;   // остаёмся на том же месте
      oldestId = items[0]?.id ?? oldestId;
      hasOlder = page.has_more;
    } catch (e) { fail(e); }
    loadingOlder = false;
  }

  // ── 3. Опрос новых сообщений ──
  async function fetchNew() {
    let hasMore = true;
    while (hasMore && !stopped) {
      // если чат пуст, курсора ещё нет: просим последние сообщения
      const cursor = newestId || null;
      const page = await api.get(url + query({ after_id: cursor }));
      const items = onlyNewer(fromServer(page.items), newestId);
      const stick = atBottom();
      box.append(...items.map(render));
      newestId = items.at(-1)?.id ?? newestId;
      oldestId ??= items[0]?.id ?? null;
      if (!cursor) hasOlder = page.has_more;   // это был хвост чата, а не опрос
      if (stick && items.length) toBottom();
      hasMore = Boolean(cursor) && page.has_more && items.length > 0 && items.length === page.items.length;
    }
  }

  // Одновременно выполняется только один опрос, иначе сообщения задвоятся
  let queue = Promise.resolve();
  const refresh = () => (queue = queue.then(fetchNew).catch(fail));

  const schedule = () => {
    if (stopped) return;
    timer = setTimeout(async () => { await refresh(); schedule(); }, POLL_MS);
  };

  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const error = messageError(input.value);
    if (error) return showMessage(status, error);
    send.disabled = true;
    try {
      await api.post(url, { body: input.value });
      input.value = "";
      showMessage(status, null);
      await refresh();
      toBottom();
    } catch (e) { fail(e); }
    send.disabled = false;
  });
  input.addEventListener("keydown", (e) => {
    if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); if (!send.disabled) form.requestSubmit(); }
  });
  box.addEventListener("scroll", loadOlderIfNeeded);

  open().then(schedule).catch(fail);
}
