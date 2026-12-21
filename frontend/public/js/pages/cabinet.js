// Личный кабинет
import { api } from "../api.js";
import { $, el, initNav, action, badge, date, profileLink, fillSelect, showMessage, pageError, STATUS, APPLICATION_STATUS } from "../ui.js";
import { emailError, passwordError } from "../validation.js";
import { userState, activateBlockReason } from "../rules.js";

const profile = $("#profile-form");
const password = $("#password-form");
const link = (a) => el("a", { href: `announcement.html?id=${a.id}` }, a.title);
const empty = (items, text) => items.length ? items : [el("p", {}, text)];
const post = (url) => async () => { await api.post(url); await loadLists(); };

async function loadLists() {
  const [mine, sent, incoming] = await Promise.all([
    api.get("/me/announcements"), api.get("/me/applications"), api.get("/me/announcements/applications")]);
  const state = userState(mine, sent);
  const blocked = activateBlockReason(state);

  // ── 1. Мои объявления ──
  $("#mine").replaceChildren(...empty(mine.map(a => el("div", { className: "info" },
    el("div", { className: "row" }, link(a), badge(STATUS[a.status], a.status !== "closed"),
      `${a.participants_count} из ${a.max_participants}`),
    el("div", { className: "row" },
      el("a", { href: `edit.html?id=${a.id}`, className: "btn secondary" }, "Редактировать"),
      a.status !== "closed"
        ? action("Закрыть", post(`/announcements/${a.id}/close`),
            { secondary: true, confirmText: "Закрыть объявление? Группа распустится, чат очистится." })
        : [
            action("Активировать", post(`/announcements/${a.id}/activate`), { disabled: Boolean(blocked) }),
            action("Удалить", async () => { await api.delete(`/announcements/${a.id}`); await loadLists(); },
              { secondary: true, confirmText: "Удалить объявление навсегда?" }),
          ]),
    a.status === "closed" && blocked && el("small", {}, blocked))), "Объявлений пока нет"));

  // ── 2. Мои заявки ──
  $("#sent").replaceChildren(
    el("p", {}, `В ожидании: ${state.pendingCount} из 5`),
    ...empty(sent.map(x => el("div", { className: "info row spread" },
      el("span", { className: "row" }, link(x.announcement), badge(APPLICATION_STATUS[x.status]),
        `${x.announcement.game.name}, ${date(x.created_at)}`),
      (x.status === "pending" || x.status === "accepted") && action(
        x.status === "accepted" ? "Выйти из группы" : "Отозвать",
        post(`/applications/${x.id}/withdraw`), { secondary: true, confirmText: "Подтвердить?" }))),
      "Вы ещё не подавали заявок"));

  // ── 3. Входящие заявки ──
  $("#incoming").replaceChildren(...empty(incoming.map(x => el("div", { className: "info row spread" },
    el("span", { className: "row" }, profileLink(x.applicant), `возраст: ${x.applicant.age}`,
      link(x.announcement), badge(APPLICATION_STATUS[x.status])),
    el("span", { className: "row" },
      x.status === "pending" && action("Принять", post(`/applications/${x.id}/accept`),
        { disabled: x.announcement.status !== "open" }),
      x.status === "pending" && action("Отклонить", post(`/applications/${x.id}/reject`), { secondary: true }),
      x.status === "accepted" && action("Исключить", post(`/applications/${x.id}/reject`),
        { secondary: true, confirmText: "Исключить участника?" })))), "Входящих заявок нет"));
}

async function main() {
  const me = await initNav({ requireAuth: true });

  // ── Профиль ──
  fillSelect(profile.country_id, await api.get("/countries"), "Выберите страну");
  profile.email.value = me.email;
  profile.country_id.value = me.country.id;
  $("#me-info").textContent = `${me.nickname} · дата рождения: ${new Date(me.birth_date).toLocaleDateString("ru-RU", { timeZone: "UTC" })}`;
  $("#public-link").href = `user.html?id=${me.id}`;

  profile.addEventListener("submit", async (event) => {
    event.preventDefault();
    const box = $("#profile-message");
    const email = profile.email.value.trim();
    const error = emailError(email) ?? (profile.country_id.value ? null : "Выберите страну");
    if (error) return showMessage(box, error);
    try {
      await api.patch("/me", { email, country_id: Number(profile.country_id.value) });
      showMessage(box, "Сохранено", "success");
    } catch (e) { showMessage(box, e.message); }
  });

  password.addEventListener("submit", async (event) => {
    event.preventDefault();
    const box = $("#password-message");
    const current = password.current_password.value;
    const next = password.new_password.value;
    const error = (current ? null : "Укажите текущий пароль") ?? passwordError(next)
      ?? (next === password.repeat.value ? null : "Пароли не совпадают");
    if (error) return showMessage(box, error);
    try {
      await api.patch("/me/password", { current_password: current, new_password: next });
      password.reset();
      showMessage(box, "Пароль изменён", "success");
    } catch (e) { showMessage(box, e.message); }
  });

  await loadLists();
}

main().catch(pageError);
