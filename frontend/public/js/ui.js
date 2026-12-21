// Общие элементы интерфейса
import { api } from "./api.js";

// Создаёт элемент. Текст пользователя всегда попадает как текст, а не как HTML (защита от XSS)
export function el(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key.startsWith("on")) node.addEventListener(key.slice(2), value);
    else if (key in node) node[key] = value;
    else node.setAttribute(key, value);
  }
  node.append(...children.flat().filter(c => c !== null && c !== undefined && c !== false));
  return node;
}

export const $ = (selector, root = document) => root.querySelector(selector);
export const param = (name) => new URLSearchParams(location.search).get(name);

export const STATUS = { open: "Идёт набор", full: "Набрано", closed: "Закрыто" };
export const APPLICATION_STATUS = {
  pending: "Ожидает", accepted: "Принята", rejected: "Отклонена", withdrawn: "Отозвана",
};
export const badge = (text, accent = false) => el("span", { className: accent ? "badge accent" : "badge" }, text);
export const date = (value) => new Date(value).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" });
export const profileLink = (user) => el("a", { href: `user.html?id=${user.id}` }, user.nickname);

// Сообщение под формой или вверху страницы
export function showMessage(container, text, type = "error") {
  container.className = text ? type : "";
  container.textContent = text ?? "";
  container.setAttribute("role", "alert");
}

export const pageError = (error) => {
  const box = $("#page-message");
  showMessage(box, error.message);
  box.scrollIntoView({ block: "nearest" });
};

// Выполняет действие по кнопке: блокирует её от двойного нажатия и показывает ошибку
export function action(text, run, { secondary = false, confirmText, disabled = false } = {}) {
  const button = el("button", { type: "button", className: secondary ? "secondary" : "", disabled }, text);
  button.addEventListener("click", async () => {
    if (confirmText && !confirm(confirmText)) return;
    button.disabled = true;
    try { await run(); } catch (e) { pageError(e); }
    button.disabled = false;
  });
  return button;
}

// Текущий пользователь или null для гостя
export async function currentUser() {
  try { return await api.get("/me"); }
  catch (e) { if (e.status === 401) return null; throw e; }
}

// Заполняет <select> записями справочника
export function fillSelect(select, items, placeholder) {
  select.replaceChildren(
    el("option", { value: "" }, placeholder),
    ...items.map(i => el("option", { value: String(i.id) }, i.name)));
}

// Список режимов зависит от выбранной игры
export async function fillModes(select, gameId, placeholder) {
  const modes = gameId ? await api.get(`/games/${gameId}/modes`) : [];
  fillSelect(select, modes, placeholder);
  select.disabled = !gameId;
}

// ── Навигационная панель на всех страницах ──
export async function initNav({ requireAuth = false } = {}) {
  const me = await currentUser();
  if (requireAuth && !me) {
    location.replace("login.html?next=" + encodeURIComponent(location.pathname.slice(1) + location.search));
    return new Promise(() => {});   // дальше страницу не выполняем
  }

  const links = me
    ? [
        el("a", { href: "create.html" }, "Создать объявление"),
        el("a", { href: "cabinet.html" }, `Личный кабинет (${me.nickname})`),
        action("Выйти", async () => {
          await api.post("/auth/logout");
          location.href = "index.html";
        }, { secondary: true }),
      ]
    : [el("a", { href: "login.html" }, "Войти"), el("a", { href: "register.html" }, "Регистрация")];

  $("#nav").replaceChildren(el("a", { href: "index.html", className: "logo" }, "GiveMeTeam"), ...links);
  return me;
}
