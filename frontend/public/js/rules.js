// Что пользователю сейчас доступно. Сервер всё равно проверяет это сам,
// здесь мы только заранее блокируем кнопки и объясняем причину.

export function userState(myAnnouncements, myApplications) {
  return {
    hasActiveAnnouncement: myAnnouncements.some(a => a.status === "open" || a.status === "full"),
    inGroup: myApplications.some(a => a.status === "accepted"),
    pendingCount: myApplications.filter(a => a.status === "pending").length,
  };
}

// Причина, по которой нельзя подать заявку, или null
export function applyBlockReason(state, announcement, myApplications) {
  const own = myApplications.filter(a => a.announcement.id === announcement.id);
  if (own.some(a => a.status === "rejected"))
    return "Вашу заявку отклонили, повторная подача запрещена";
  if (own.some(a => a.status === "pending")) return "Вы уже подали заявку на это объявление";
  if (announcement.status !== "open") return "Набор закрыт: заявки не принимаются";
  if (state.inGroup) return "Вы состоите в группе и не можете подавать заявки";
  if (state.hasActiveAnnouncement) return "У вас есть активное объявление, поэтому подавать заявки нельзя";
  if (state.pendingCount >= 5) return "Уже 5 заявок в ожидании: это максимум";
  return null;
}

// Причина, по которой нельзя активировать объявление, или null
export function activateBlockReason(state) {
  if (state.inGroup) return "Вы состоите в группе и не можете активировать объявление";
  if (state.hasActiveAnnouncement) return "У вас уже есть активное объявление";
  return null;
}
