// Клиентская валидация. Правила те же, что на сервере (InputRules, *Rules.cs).
// Каждая функция возвращает текст ошибки или null.

export function emailError(email) {
  if (!email || email.length > 255 || !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email)
      || email !== email.toLowerCase())
    return "Неверный формат почты (буквы должны быть строчными)";
  return null;
}

export function passwordError(password) {
  // специальный символ: не буква, не цифра и не пробел
  if (!password || password.length < 8 || !/[^\p{L}\p{Nd}\s]/u.test(password))
    return "Пароль: минимум 8 символов и хотя бы один специальный символ";
  return null;
}

export function registerError(f, today = new Date().toISOString().slice(0, 10)) {
  if (!f.nickname?.trim() || f.nickname.trim().length > 50)
    return "Никнейм обязателен и не длиннее 50 символов";
  const email = emailError(f.email);
  if (email) return email;
  if (!f.birth_date || f.birth_date > today) return "Укажите корректную дату рождения";
  const password = passwordError(f.password);
  if (password) return password;
  if (f.password !== f.password_repeat) return "Пароли не совпадают";
  if (!f.country_id) return "Выберите страну";
  return null;
}

export function announcementError(a) {
  if (!a.game_id) return "Выберите игру";
  if (!a.game_mode_id) return "Выберите режим";
  if (!a.title?.trim()) return "Заголовок не может быть пустым";
  if (a.title.length > 150) return "Заголовок не длиннее 150 символов";
  if (!a.description?.trim()) return "Описание не может быть пустым";
  if (a.description.length > 2000) return "Описание не длиннее 2000 символов";
  if (!a.experience_level_id) return "Выберите уровень опыта";
  if (!a.age_category_id) return "Выберите возрастную категорию";
  if (!a.language_ids?.length) return "Укажите хотя бы один язык";
  if (!Number.isInteger(a.max_participants) || a.max_participants < 2 || a.max_participants > 10)
    return "Размер группы от 2 до 10";
  return null;
}

export function messageError(body) {
  if (!body?.trim()) return "Сообщение не может быть пустым";
  if (body.length > 2000) return "Сообщение не длиннее 2000 символов";
  return null;
}
