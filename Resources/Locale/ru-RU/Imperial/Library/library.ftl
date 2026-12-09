imperial-library-unknown-author = неизвестный автор
imperial-library-book-name = Книга: {$title}
imperial-library-print-job = Задание печати №{$number}
imperial-library-strange-book = Странная книга
imperial-library-strange-book-text = Жила-была книжка из Нантакета,
    Но база упала, и нет в ней ответа.
    Я старалась как лучше,
    Так что вот вам расписка,
    А если вам мало — ну что ж, и не ждите привета!

imperial-library-category-any = Любая
imperial-library-category-fiction = Художественная
imperial-library-category-non-fiction = Научно-популярная
imperial-library-category-adult = Для взрослых
imperial-library-category-reference = Справочник
imperial-library-category-religion = Религия

imperial-library-visitor-title = Консоль посетителя библиотеки
imperial-library-console-title = Консоль учёта книг
imperial-library-archive = Архив книг
imperial-library-search-title = Название
imperial-library-search-author = Автор
imperial-library-search = Искать
imperial-library-clear = Сбросить
imperial-library-nothing-found = Ничего не найдено.
imperial-library-page = Страница {$page} из {$count}
imperial-library-print = Печать

imperial-library-screen-inventory = Инвентарь
imperial-library-screen-checkout = Выдача
imperial-library-screen-archive = Архив
imperial-library-screen-upload = Загрузка
imperial-library-screen-print = Печать
imperial-library-screen-forbidden = Запретное знание

imperial-library-inventory-empty = Инвентарь пуст. Добавляйте книги сканером штрихкодов в режиме инвентаря.
imperial-library-checkout-pick = — книга из инвентаря —
imperial-library-checkout-to = Кому выдать
imperial-library-minutes = мин.
imperial-library-checkout = Выдать
imperial-library-checkin = Вернуть
imperial-library-overdue = ПРОСРОЧЕНО
imperial-library-due = через {$minutes} мин.

imperial-library-no-scanner-ui = Рядом нет сканера книг.
imperial-library-no-cache-ui = В сканере нет отсканированной книги.
imperial-library-cache-title = Название:
imperial-library-cache-author = Автор:
imperial-library-upload = Загрузить в архив
imperial-library-news = Опубликовать в газете
imperial-library-news-cooldown = Газета: ещё {$seconds} с
imperial-library-print-hint = Книги из архива печатаются на вкладке «Архив».
imperial-library-print-bible = Напечатать Библию

imperial-library-lore-text = Среди файлов архива вы находите вкладку, которой здесь быть не должно. От одного взгляда на неё по спине бегут мурашки. Открыть?
imperial-library-lore-accept = Открыть
imperial-library-lore-decline = Закрыть вкладку
imperial-library-lore-user = Ваш рассудок едва выдерживает секунды, проведённые в хранилище. Напоминает о них лишь зловещий кинжал на столе — вы даже не помните, откуда он взялся...
imperial-library-lore-others = {CAPITALIZE(THE($user))} несколько мгновений смотрит в пустой экран, застыв от страха.
imperial-library-lore-deny = Вы в спешке закрываете страницу, и машина снова мирно гудит. Вкладка исчезла...
imperial-library-emagged = Запретное знание открыто

imperial-library-no-scanner = Сканер книг рядом не обнаружен.
imperial-library-no-cache = В кеше сканера нет книги. Загрузка отменена.
imperial-library-upload-incomplete = У книги нет названия, автора или текста. Загрузка отменена.
imperial-library-upload-done = Загрузка завершена. Книга скоро будет доступна для печати.
imperial-library-news-wait = С прошлой публикации прошло слишком мало времени. Подождите.
imperial-library-news-author = Библиотека
imperial-library-news-desc = Официальный книжный клуб станции!
imperial-library-news-done = Загрузка завершена. Книга опубликована на новостных терминалах станции.
imperial-library-printer-busy = Принтер занят, подождите немного.
imperial-library-print-error = ОШИБКА ПРИНТЕРА! Не удалось напечатать документ (0x0000000F)
imperial-library-printed = Принтер {$console} гудит и выдаёт полностью переплетённую книгу. Как он это сделал?

imperial-library-scanner-title = Сканер книг
imperial-library-scanner-cache = В кеше: «{$title}» — {$author}
imperial-library-scanner-empty-cache = Кеш пуст.
imperial-library-scanner-scan = Сканировать
imperial-library-scanner-clear = Очистить кеш
imperial-library-scanner-eject = Извлечь книгу
imperial-library-scanner-no-book = Вставьте книгу в сканер.
imperial-library-scanner-cached = Эта книга уже в моём кеше.

imperial-library-binder-scanned = ID-карта отсканирована
imperial-library-binder-busy = Переплётчик занят. Дождитесь окончания предыдущей работы.
imperial-library-binder-no-id = ID не обнаружен. Приложите ID-карту, чтобы стать автором книги. Или вставьте бумагу ещё раз.
imperial-library-binder-loaded = {CAPITALIZE(THE($user))} закладывает бумагу в переплётчик.
imperial-library-binder-done = {CAPITALIZE(THE($binder))} жужжит, печатая и переплетая новую книгу.

imperial-barcode-connect = Подключите сканер к консоли учёта книг!
imperial-barcode-mode-checkin = Режим: сдача
imperial-barcode-mode-checkout = Режим: выдача
imperial-barcode-mode-inventory = Режим: добавление в инвентарь
imperial-barcode-already = Уже подключён!
imperial-barcode-connected = Сканер подключён
imperial-barcode-not-connected = Не подключён к консоли!
imperial-barcode-not-out = Эта книга не выдана!
imperial-barcode-checked-in = Книга сдана
imperial-barcode-already-out = Эта книга уже выдана!
imperial-barcode-not-inventory = Этой книги нет в инвентаре!
imperial-barcode-set-checkout = Книга выбрана для выдачи
imperial-barcode-added = Добавлено в инвентарь

cmd-library-desc = Архив книг библиотеки между сменами.
cmd-library-help = library list | delete <id> | restore <id> | spawn <id>
cmd-library-done = Готово.
cmd-library-not-found = Книга не найдена.

imperial-library-posters = Плакаты
imperial-library-print-poster = Напечатать плакат
imperial-library-poster-rolled-name = свёрнутый плакат ({$poster})
imperial-library-poster-placing = Вы вешаете плакат...
