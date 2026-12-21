-- Пользователи
INSERT INTO users (nickname, email, password_hash, birth_date, country_id)
SELECT t.nickname, t.email, 'PLACEHOLDER_HASH', t.birth_date::date, c.id
FROM (VALUES
    ('tester1', 'tester1@example.com', '1998-05-10', 'ru'),
    ('tester2', 'tester2@example.com', '2001-03-22', 'ru'),
    ('tester3', 'tester3@example.com', '1999-11-02', 'kz'),
    ('tester4', 'tester4@example.com', '1995-07-15', 'by'),
    ('tester5', 'tester5@example.com', '2003-01-30', 'ua'),
    ('tester6', 'tester6@example.com', '1992-09-09', 'us'),
    ('tester7', 'tester7@example.com', '1997-12-12', 'de'),
    ('tester8', 'tester8@example.com', '2002-04-18', 'gb')
) AS t(nickname, email, birth_date, country_code)
JOIN countries c ON c.code = t.country_code;

-- Объявления
INSERT INTO announcements
    (author_id, game_id, game_mode_id, title, description,
     experience_level_id, age_category_id, max_participants, status)
SELECT u.id, g.id, m.id, t.title, t.descr, e.id, a.id, t.max_p, t.status
FROM (VALUES
    ('tester1','cs2','Premier','Ищу команду на Premier','Играем вечером, нужен микрофон','intermediate','all',5,'open'),
    ('tester4','dota2','Ranked All Pick','Ищу дуо','Рейтинговые игры','experienced','all',2,'full'),
    ('tester6','lol','Ранговая очередь','Старое объявление','Набор окончен','student','all',5,'closed'),
    ('tester7','apex','Рейтинговый','Трио на Apex','Только 18+','newbie','18plus',3,'open')
) AS t(nick, game_code, mode_name, title, descr, exp_code, age_code, max_p, status)
JOIN users u ON u.nickname = t.nick
JOIN games g ON g.code = t.game_code
JOIN game_modes m ON m.game_id = g.id AND m.name = t.mode_name
JOIN experience_levels e ON e.code = t.exp_code
JOIN age_categories a ON a.code = t.age_code;

-- Языки объявлений
INSERT INTO announcement_languages (announcement_id, language_id)
SELECT an.id, l.id
FROM (VALUES
    ('tester1','ru'), ('tester1','en'),
    ('tester4','ru'),
    ('tester6','en'),
    ('tester7','en'), ('tester7','ru')
) AS t(nick, lang_code)
JOIN users u ON u.nickname = t.nick
JOIN announcements an ON an.author_id = u.id
JOIN languages l ON l.code = t.lang_code;

-- Заявки во всех статусах
INSERT INTO applications (announcement_id, applicant_id, status)
SELECT an.id, ap.id, t.status
FROM (VALUES
    ('tester1','tester2','accepted'),
    ('tester1','tester3','pending'),
    ('tester4','tester5','accepted'),
    ('tester7','tester8','rejected'),
    ('tester7','tester3','withdrawn')
) AS t(author_nick, applicant_nick, status)
JOIN users au ON au.nickname = t.author_nick
JOIN announcements an ON an.author_id = au.id
JOIN users ap ON ap.nickname = t.applicant_nick;

-- Сообщения чата (в открытом объявлении tester1)
INSERT INTO messages (announcement_id, sender_id, body, deleted_at)
SELECT an.id, u.id, t.body, t.deleted_at::timestamptz
FROM (VALUES
    ('tester1','Привет всем!', NULL),
    ('tester2','Привет, во сколько играем?', NULL),
    ('tester2','Это сообщение удалено', '2026-11-15 12:00:00+03')
) AS t(nick, body, deleted_at)
JOIN users u ON u.nickname = t.nick
JOIN announcements an ON an.author_id = (SELECT id FROM users WHERE nickname = 'tester1');