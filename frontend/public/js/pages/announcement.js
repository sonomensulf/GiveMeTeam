// Страница объявления: сведения, состав, заявки, действия, чат
import { api } from "../api.js";
import { $, el, initNav, action, badge, date, profileLink, pageError, param, STATUS, APPLICATION_STATUS } from "../ui.js";
import { userState, applyBlockReason, activateBlockReason } from "../rules.js";
import { createChat } from "../chat.js";

const id = Number(param("id"));
let me = null;
let chatOpened = false;

const reason = (text) => text && el("div", { className: "info" }, text);

async function load() {
  const a = await api.get(`/announcements/${id}`);
  const isAuthor = me?.id === a.author.id;

  // Что известно о самом пользователе
  let mine = [], applications = [], incoming = [];
  if (me) [mine, applications] = await Promise.all([api.get("/me/announcements"), api.get("/me/applications")]);
  if (isAuthor) incoming = await api.get(`/announcements/${id}/applications`);
  const state = userState(mine, applications);

  // Заявка пользователя на это объявление, которую ещё можно отозвать
  const myApplication = applications.find(x =>
    x.announcement.id === id && (x.status === "pending" || x.status === "accepted"));
  const isMember = myApplication?.status === "accepted";

  const post = (url) => async () => { await api.post(url); await load(); };

  // ── 1. Описание и требования ──
  document.title = `${a.title} | GiveMeTeam`;
  $("#info").replaceChildren(
    el("div", { className: "row" }, badge(a.game.name, true), badge(STATUS[a.status])),
    el("h1", {}, a.title),
    el("div", {}, "Автор: ", profileLink(a.author), `, возраст: ${a.author.age}`),
    el("p", { className: "pre" }, a.description),
    el("div", { className: "info" },
      el("div", {}, `Режим: ${a.game_mode.name}`),
      el("div", {}, `Требуемый опыт: ${a.experience_level.name}`),
      el("div", {}, `Языки: ${a.languages.map(l => l.name).join(", ")}`),
      el("div", {}, `Возрастная категория: ${a.age_category.name}`),
      el("div", {}, `Размер группы: ${a.max_participants}`),
      el("div", {}, `Создано: ${date(a.created_at)}`)));

  // ── 2. Действия ──
  const actions = [];
  if (isAuthor) {
    actions.push(el("a", { href: `edit.html?id=${id}`, className: "btn" }, "Редактировать"));
    if (a.status !== "closed") {
      actions.push(action("Закрыть", post(`/announcements/${id}/close`), {
        secondary: true,
        confirmText: "Закрыть объявление? Группа распустится, чат очистится.",
      }));
    } else {
      const blocked = activateBlockReason(state);
      actions.push(
        action("Активировать", post(`/announcements/${id}/activate`), { disabled: Boolean(blocked) }),
        action("Удалить", async () => {
          await api.delete(`/announcements/${id}`);
          location.href = "cabinet.html";
        }, { secondary: true, confirmText: "Удалить объявление навсегда?" }),
        reason(blocked));
    }
  } else if (!me) {
    actions.push(el("a", { href: `login.html?next=${encodeURIComponent(`announcement.html?id=${id}`)}`, className: "btn" },
      "Войти, чтобы подать заявку"));
  } else if (myApplication) {
    actions.push(
      badge(`Ваша заявка: ${APPLICATION_STATUS[myApplication.status]}`),
      action(isMember ? "Выйти из группы" : "Отозвать заявку",
        post(`/applications/${myApplication.id}/withdraw`),
        { secondary: true, confirmText: isMember ? "Выйти из группы?" : "Отозвать заявку?" }));
  } else {
    const blocked = applyBlockReason(state, a, applications);
    actions.push(
      action("Подать заявку", post(`/announcements/${id}/applications`), { disabled: Boolean(blocked) }),
      reason(blocked));
  }
  $("#actions").replaceChildren(...actions.filter(Boolean));

  // ── 3. Состав группы ──
  $("#members").replaceChildren(
    el("h2", {}, "Состав группы"),
    el("div", {}, `${a.participants_count} из ${a.max_participants}, свободных мест: ${a.free_slots}`),
    ...a.members.map(m => {
      const application = incoming.find(x => x.applicant.id === m.id && x.status === "accepted");
      return el("div", { className: "info row spread" },
        el("span", {}, profileLink(m), `, возраст: ${m.age} `, m.is_author && badge("Автор", true)),
        application && action("Исключить", post(`/applications/${application.id}/reject`), {
          secondary: true,
          confirmText: `Исключить ${m.nickname}? Повторно подать заявку будет нельзя.`,
        }));
    }));

  // ── 4. Заявки (только автору) ──
  const pending = incoming.filter(x => x.status === "pending");
  $("#applications").hidden = !isAuthor;
  $("#applications").replaceChildren(
    el("h2", {}, "Заявки в ожидании"),
    ...(pending.length ? pending.map(x => el("div", { className: "info row spread" },
      el("span", {}, profileLink(x.applicant), `, возраст: ${x.applicant.age}, ${date(x.created_at)}`),
      el("span", { className: "row" },
        action("Принять", post(`/applications/${x.id}/accept`), { disabled: a.status !== "open" }),
        action("Отклонить", post(`/applications/${x.id}/reject`), { secondary: true })))) : ["Новых заявок нет"]));

  // ── 5. Чат: только автору и принятым участникам активного объявления ──
  const hasChat = a.status !== "closed" && (isAuthor || isMember);
  $("#chat").hidden = !hasChat;
  if (hasChat && !chatOpened) {
    chatOpened = true;
    createChat($("#chat"), {
      announcementId: id, me, isAuthor,
      onAccessLost: (e) => { pageError(e); load().catch(pageError); },
    });
  } else if (!hasChat && chatOpened) {
    location.reload();   // доступ к чату пропал: перезагружаем, чтобы остановить опрос
  }
}

async function main() {
  me = await initNav();
  if (!Number.isInteger(id) || id < 1) throw new Error("Объявление не найдено");
  await load();
  $("#content").hidden = false;
}

main().catch(pageError);
