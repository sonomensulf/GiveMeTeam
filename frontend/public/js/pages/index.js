// Страница поиска
import { api, query } from "../api.js";
import { $, el, initNav, fillSelect, fillModes, badge, profileLink, pageError, param } from "../ui.js";

const form = $("#filters");
const FIELDS = ["game_id", "game_mode_id", "experience_level_id", "language_id", "age_category_id"];

function card(a) {
  return el("article", { className: "card" },
    el("div", { className: "row spread" },
      badge(a.game.name, true), a.is_full ? badge("Набрано") : badge("Идёт набор")),
    el("h3", {}, el("a", { href: `announcement.html?id=${a.id}` }, a.title)),
    el("div", {}, "Автор: ", profileLink(a.author), `, возраст: ${a.author.age}`),
    el("div", {}, `Режим: ${a.game_mode.name} · ${a.experience_level.name}`),
    el("div", {}, `Языки: ${a.languages.map(l => l.name).join(", ")} · ${a.age_category.name}`),
    el("p", { className: "pre" }, a.description_preview + (a.description_preview.length >= 200 ? "…" : "")),
    el("div", {}, `Участников: ${a.participants_count} из ${a.max_participants}`),
    el("a", { href: `announcement.html?id=${a.id}`, className: "btn" }, "Подробнее"));
}

const markActive = () => FIELDS.forEach(n => form[n].classList.toggle("active", form[n].value !== ""));

async function load(page) {
  markActive();
  const filters = Object.fromEntries(FIELDS.map(n => [n, form[n].value]));
  // фильтры сохраняются в адресе страницы: ссылкой можно поделиться
  history.replaceState(null, "", location.pathname + query({ ...filters, page: page > 1 ? page : null }));

  const data = await api.get("/announcements" + query({ ...filters, page, page_size: 12 }));
  const pages = Math.max(1, Math.ceil(data.total / data.page_size));
  if (page > pages) return load(pages);

  $("#list").replaceChildren(...data.items.map(card));
  $("#empty").hidden = data.total > 0;

  const step = (text, target) => el("button", {
    type: "button", className: "secondary", disabled: target < 1 || target > pages,
    onclick: () => load(target).catch(pageError),
  }, text);
  $("#pager").replaceChildren(step("← Назад", page - 1), `Страница ${page} из ${pages}`, step("Вперёд →", page + 1));
}

async function main() {
  await initNav();
  const [games, levels, languages, ages] = await Promise.all(
    ["/games", "/experience-levels", "/languages", "/age-categories"].map(api.get));
  fillSelect(form.game_id, games, "Любая игра");
  fillSelect(form.experience_level_id, levels, "Любой опыт");
  fillSelect(form.language_id, languages, "Любой язык");
  fillSelect(form.age_category_id, ages, "Любая категория");

  form.game_id.value = param("game_id") ?? "";
  await fillModes(form.game_mode_id, form.game_id.value, "Любой режим");
  for (const name of FIELDS.slice(1)) form[name].value = param(name) ?? "";
  $("#more").open = Boolean(form.language_id.value || form.age_category_id.value);

  form.addEventListener("change", async (event) => {
    try {
      if (event.target === form.game_id)
        await fillModes(form.game_mode_id, form.game_id.value, "Любой режим");
      await load(1);
    } catch (e) { pageError(e); }
  });
  form.addEventListener("submit", e => e.preventDefault());
  $("#reset").addEventListener("click", async () => {
    form.reset();
    await fillModes(form.game_mode_id, "", "Любой режим");
    load(1).catch(pageError);
  });

  await load(Math.max(1, Number(param("page")) || 1));
}

main().catch(pageError);
