// Редактирование объявления
import { api } from "../api.js";
import { $, initNav, fillModes, showMessage, pageError, param } from "../ui.js";
import { prepareForm, readForm } from "../announcement-form.js";
import { announcementError } from "../validation.js";

const form = $("#announcement-form");
const id = Number(param("id"));

// Оставляем только изменённые поля: PATCH меняет то, что прислали
const changes = (before, after) => Object.fromEntries(
  Object.entries(after).filter(([key, value]) => key === "language_ids"
    ? [...value].sort().join() !== [...before[key]].sort().join()
    : value !== before[key]));

async function main() {
  const me = await initNav({ requireAuth: true });
  await prepareForm(form);
  const a = await api.get(`/announcements/${id}`);
  if (a.author.id !== me.id) throw new Error("Редактировать объявление может только автор");

  form.game_id.value = a.game.id;
  await fillModes(form.game_mode_id, a.game.id, "Выберите режим");
  form.game_mode_id.value = a.game_mode.id;
  form.title.value = a.title;
  form.description.value = a.description;
  form.experience_level_id.value = a.experience_level.id;
  form.age_category_id.value = a.age_category.id;
  form.max_participants.value = a.max_participants;
  form.max_participants.min = Math.max(2, a.participants_count);
  const languages = a.languages.map(l => String(l.id));
  form.querySelectorAll("[name=language_ids]").forEach(i => { i.checked = languages.includes(i.value); });
  const before = readForm(form);

  // Если есть хотя бы одна заявка, часть полей менять нельзя
  const applications = await api.get(`/announcements/${id}/applications`);
  if (applications.length) {
    [form.game_id, form.game_mode_id, form.age_category_id,
      ...form.querySelectorAll("[name=language_ids]")].forEach(i => { i.disabled = true; });
    showMessage($("#status-hint"), "Есть заявки: игру, режим, возрастную категорию и языки менять нельзя.", "info");
  }
  form.hidden = false;

  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const after = readForm(form);
    const error = announcementError(after)
      ?? (after.max_participants < a.participants_count
        ? "Размер группы не может быть меньше текущего числа участников" : null);
    if (error) return showMessage($("#form-message"), error);

    const body = changes(before, after);
    if (!Object.keys(body).length) return showMessage($("#form-message"), "Вы ничего не изменили");
    try {
      await api.patch(`/announcements/${id}`, body);
      location.href = `announcement.html?id=${id}`;
    } catch (e) { showMessage($("#form-message"), e.message); }
  });
}

main().catch(pageError);
