// Используется на create.html и edit.html
import { api } from "./api.js";
import { $, el, fillSelect, fillModes, pageError } from "./ui.js";

export async function prepareForm(form) {
  const [games, levels, languages, ages] = await Promise.all(
    ["/games", "/experience-levels", "/languages", "/age-categories"].map(api.get));
  fillSelect(form.game_id, games, "Выберите игру");
  fillSelect(form.experience_level_id, levels, "Выберите опыт");
  fillSelect(form.age_category_id, ages, "Выберите категорию");
  await fillModes(form.game_mode_id, "", "Выберите режим");
  $("#languages").replaceChildren(...languages.map(l =>
    el("label", { className: "check" },
      el("input", { type: "checkbox", name: "language_ids", value: String(l.id) }), l.name)));
  form.game_id.addEventListener("change", () =>
    fillModes(form.game_mode_id, form.game_id.value, "Выберите режим").catch(pageError));
}

// Значения формы в том виде, в котором их ждёт API (snake_case)
export function readForm(form) {
  return {
    game_id: Number(form.game_id.value),
    game_mode_id: Number(form.game_mode_id.value),
    title: form.title.value.trim(),
    description: form.description.value.trim(),
    experience_level_id: Number(form.experience_level_id.value),
    language_ids: [...form.querySelectorAll("[name=language_ids]:checked")].map(i => Number(i.value)),
    age_category_id: Number(form.age_category_id.value),
    max_participants: Number(form.max_participants.value),
  };
}
