## Команда

cmd-centcomtemplates-desc = Открывает шаблоны оповещений и документов Центрального Командования.
cmd-centcomtemplates-help = Использование: {$command} [Announcement|Paper]
cmd-centcomtemplates-hint-kind = что показать: оповещения или документы

## Окно

centcom-templates-open = Шаблоны ЦК
centcom-templates-title = Шаблоны Центрального Командования
centcom-templates-announcements = Оповещения ({$count})
centcom-templates-papers = Документы ({$count})
centcom-templates-search = Поиск по названию
centcom-templates-manual-count = впишите полей: {$count}
centcom-templates-new = Новый шаблон
centcom-templates-pick = Выберите шаблон слева
centcom-templates-pick-new = или нажмите «Новый шаблон», чтобы добавить свой
centcom-templates-no-station = Станции нет

## Отправка

centcom-templates-edit = Изменить
centcom-templates-author = Последняя правка: {$name}
centcom-templates-author-none = Стартовый шаблон
centcom-templates-once = Текст на один раз, в общий список не сохранён
centcom-templates-step-station = Данные какой станции
centcom-templates-step-fax = На какой факс
centcom-templates-step-manual = Впишите сами
centcom-templates-step-operator = Ваш оператор ЦК
centcom-templates-auto = Подставится само
centcom-templates-auto-none = нет данных
centcom-templates-preview = Так это увидит станция
centcom-templates-announcement-heading = Объявление {$sender}:
centcom-templates-refresh = Обновить данные
centcom-templates-refresh-tooltip = Заново получить факсы, станции, имена глав и время
centcom-templates-random = Придумать имя
centcom-templates-position-default = обычный оператор
centcom-templates-send-announcement = Отправить оповещение
centcom-templates-send-paper = Отправить на факс

## Правка

centcom-templates-name = Название шаблона
centcom-templates-text = Текст
centcom-templates-text-placeholder = Напишите или вставьте текст…
centcom-templates-save = Сохранить
centcom-templates-save-tooltip = Шаблон появится у всех администраторов этого сервера
centcom-templates-save-copy = Сохранить как новый
centcom-templates-save-copy-tooltip = Сохранить отдельным шаблоном, прежний не менять
centcom-templates-use-once = Отправить один раз
centcom-templates-use-once-tooltip = Перейти к отправке, не меняя общий шаблон
centcom-templates-cancel = Отмена
centcom-templates-delete = Удалить
centcom-templates-delete-confirm = Точно удалить?
centcom-templates-fields = Автозаполнение
centcom-templates-fields-help = Выделите кусок текста и нажмите поле — на его место при отправке встанет нужное значение.
centcom-templates-manual = Своё поле
centcom-templates-manual-example = например, Решение
centcom-templates-manual-add = Вставить
centcom-templates-find = Найти поля в тексте
centcom-templates-find-tooltip = Заменить полями номера станций, даты, время смены, название станции и имена глав
centcom-templates-look = Оформление
centcom-templates-section = Раздел списка
centcom-templates-section-none = Без раздела
centcom-templates-sender = Отправитель
centcom-templates-color = Цвет оповещения
centcom-templates-stamp = Печать
centcom-templates-stamp-name = Подпись печати
centcom-templates-stamp-color = Цвет печати
centcom-templates-no-stamp = без печати
centcom-templates-locked = Запретить правку

## Сообщения

centcom-templates-status-saved = Шаблон сохранён.
centcom-templates-status-deleted = Шаблон удалён.
centcom-templates-status-sent = Отправлено.
centcom-templates-error-empty = Нужны название и текст.
centcom-templates-error-long-name = Название, раздел, отправитель и печать — не длиннее {$max} знаков.
centcom-templates-error-long-text = Текст — не длиннее {$max} знаков.
centcom-templates-error-long-field = Вписанное поле — не длиннее {$max} знаков.
centcom-templates-error-too-many = Шаблонов слишком много, удалите лишние.
centcom-templates-error-changed = Пока вы правили, шаблон сохранил {$name}. Нажмите «Сохранить как новый», чтобы не потерять свой текст.
centcom-templates-error-missing = Такого шаблона уже нет.
centcom-templates-error-file = Не удалось записать файл шаблонов, подробности в журнале сервера.
centcom-templates-error-fax = Выберите факс.
centcom-templates-error-unfilled = Не заполнено: {$fields}

## Поля автозаполнения

centcom-field-station-code = номер станции
centcom-field-station-name = название станции
centcom-field-date = дата
centcom-field-time = время
centcom-field-shift-time = время смены
centcom-field-fax = факс
centcom-field-operator-full-name = фамилия и имя
centcom-field-operator-surname = фамилия
centcom-field-operator-name = имя
centcom-field-operator-position = должность
centcom-field-operator-department = номер отдела
centcom-field-captain = капитан
centcom-field-head-of-personnel = глава персонала
centcom-field-head-of-security = глава СБ
centcom-field-chief-engineer = старший инженер
centcom-field-chief-medical-officer = главный врач
centcom-field-research-director = научный руководитель
centcom-field-quartermaster = квартирмейстер
centcom-field-decision = Решение

centcom-operator-default-position = Оператор Центрального Командования
centcom-acting-head = временно исполняющий обязанности

## Разделы стартового набора

centcom-section-contact = Связь с ЦК
centcom-section-goal = Цель смены
centcom-section-reports = Отчёты
centcom-section-captain = ВрИО капитана
centcom-section-shuttle = Шаттл и смена экипажа

## Группы полей

centcom-field-group-station = Станция и время
centcom-field-group-operator = Оператор ЦК
centcom-field-group-heads = Главы станции
