// Чистые функции чата (без страницы и сети), поэтому их удобно тестировать

// Сервер отдаёт новые первыми, а в окне чата старые должны быть сверху
export const fromServer = (items) => [...items].reverse();

// Защита от дублей: только сообщения новее последнего показанного
export const onlyNewer = (items, newestId) => items.filter(m => m.id > newestId);
