// Публичный профиль
import { api } from "../api.js";
import { $, el, initNav, badge, pageError, param, STATUS } from "../ui.js";

async function main() {
  await initNav();
  const u = await api.get(`/users/${Number(param("id"))}`);
  const a = u.active_announcement;
  document.title = `${u.nickname} | GiveMeTeam`;
  $("#profile").replaceChildren(
    el("h1", {}, u.nickname),
    el("div", {}, `Возраст: ${u.age}`),
    el("div", {}, `Страна: ${u.country.name}`),
    el("div", {}, `Зарегистрирован: ${new Date(u.created_at).toLocaleDateString("ru-RU")}`),
    el("h2", {}, "Активное объявление"),
    a ? el("div", { className: "info" },
          el("a", { href: `announcement.html?id=${a.id}` }, a.title),
          el("div", {}, `${a.game} · ${a.game_mode} `, badge(STATUS[a.status])))
      : el("p", {}, "Сейчас нет"));
}

main().catch(pageError);
