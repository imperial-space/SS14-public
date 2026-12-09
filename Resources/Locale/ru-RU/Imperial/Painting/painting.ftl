imperial-painting-untitled = Без названия
imperial-painting-anonymous = Аноним
imperial-painting-name = картина — {$title}
imperial-painting-too-far = Слишком далеко!

imperial-painting-medium-oil = Масло на холсте
imperial-painting-medium-crayon = Мелки на холсте
imperial-painting-medium-ink = Чернила на холсте
imperial-painting-medium-mixed = Смешанная техника
imperial-painting-medium-unknown = Неизвестная техника

imperial-painting-wont-fit = {CAPITALIZE(THE($canvas))} не влезает в эту рамку.
imperial-painting-framed = Вы вставляете в рамку {$canvas}.
imperial-painting-unframed = Вы вынимаете картину из рамки.
imperial-painting-large-needs-wall = Справа от этой стены нужна ещё одна стена, чтобы повесить большую рамку!
imperial-painting-occupied = Здесь уже висит рамка.
imperial-painting-easel-placed = {CAPITALIZE(THE($user))} ставит {$canvas} на {$easel}.
imperial-painting-examine-archived = [color=lightblue]Картина в этой рамке попадёт в архив в конце смены.[/color]
imperial-painting-examine-cut = Кусачками можно вынуть картину, отвёрткой — снять рамку со стены.
imperial-painting-examine-patron = Вы меценат этой картины: рамку можно сменить в её окне.

imperial-painting-patron-no-id = У вас даже нет ID-карты, а вы хотите стать меценатом?
imperial-painting-patron-too-low = Нужно предложить больше {$value} кр.
imperial-painting-patron-poor = Вам это не по карману.
imperial-painting-patron-reason = Картина: меценатство «{$title}»
imperial-painting-patron-cut-reason = Картина: доля от меценатства
imperial-painting-patron-cut = Получена доля от меценатства, на счёте {$balance} кр.
imperial-painting-patron-thanks = Фонд искусств «Нанотрейзен» благодарит вас за вклад. Теперь вы официальный меценат этой картины.
imperial-painting-frame-set = Рамка: {$frame}

imperial-painting-frame-simple = простая
imperial-painting-frame-iron = железная
imperial-painting-frame-bamboo = бамбуковая
imperial-painting-frame-bones = костяная
imperial-painting-frame-bronze = бронзовая
imperial-painting-frame-clown = клоунская
imperial-painting-frame-frog = лягушачья
imperial-painting-frame-silver = серебряная
imperial-painting-frame-necropolis = некропольская
imperial-painting-frame-gold = золотая
imperial-painting-frame-diamond = алмазная
imperial-painting-frame-rainbow = радужная
imperial-painting-frame-supermatter = суперматериевая

imperial-painting-desc-library = Произведение искусства (или «искусства»). Повесить его мог кто угодно.
imperial-painting-desc-library-secure = Шедевр, лично отобранный куратором. Предположительно.
imperial-painting-desc-library-private = Картина, спрятанная от недалёких умов.
imperial-painting-desc-library-large = Большая работа, отобранная куратором. Надеюсь, холст того стоил.
imperial-painting-desc-library-large-private = Картина, которую не стоит показывать менее широким взглядам.

imperial-canvas-window-title = Холст
imperial-canvas-pencil = Карандаш
imperial-canvas-bucket = Заливка
imperial-canvas-add-color = Добавить текущий цвет на палитру
imperial-canvas-palette-tip = ЛКМ — выбрать цвет, ПКМ — убрать с палитры
imperial-canvas-no-tool = Возьмите в руку палитру, мелок или ручку, чтобы рисовать; мыло или тряпку — чтобы стирать.
imperial-canvas-title-placeholder = Название картины
imperial-canvas-finalize-signed = Закончить и подписать
imperial-canvas-finalize-anonymous = Закончить анонимно
imperial-canvas-amount = Сумма, кр.
imperial-canvas-patron = Стать меценатом
imperial-canvas-frame = Рамка:
imperial-canvas-rename = Назвать
imperial-canvas-plaque = «{$title}» — {$author}, {$date}. {$medium}.
imperial-canvas-plaque-patron = Меценат: {$patron} ({$value} кр.)

imperial-art-appraise-start = Вы начинаете оценивать {$art}...
imperial-art-appraise-others = {CAPITALIZE(THE($user))} останавливается и внимательно рассматривает {$art}.
imperial-art-great = Вы оцениваете {$art}... Какой {$word ->
    [1] шедевр
    [2] chef-d'oeuvre
    [3] шедевр
   *[other] шедевр
}! Так {$word ->
    [1] возвышенно
    [2] вдохновляюще
    [3] завораживающе
   *[other] безупречно
}!
imperial-art-good = Вы оцениваете {$art}... {$word ->
    [1] Достойное
    [2] Похвальное
   *[other] Заслуживающее одобрения
} произведение, радует взыскательный глаз.
imperial-art-ok = Вы оцениваете {$art}... Средненько, но назвать это «объектом искусства» можно.
imperial-art-bad = Вы оцениваете {$art}... Ну и отстой.
imperial-art-rev-great = Вы оцениваете {$art}, вглядываясь в тонкую работу пролетариата... Какой шедевр! Так {$word ->
    [1] подрывно
    [2] революционно
    [3] сплачивающе
   *[other] эгалитарно
}!
imperial-art-commoner-great = Вы оцениваете {$art}, вглядываясь в тонкую работу пролетариата... Какой шедевр! Так {$word ->
    [1] близко
    [2] приземлённо
    [3] правдиво
   *[other] по-настоящему
}!

cmd-paintings-desc = Архив картин между сменами.
cmd-paintings-help = paintings list | delete <md5> | spawn <md5>
cmd-paintings-deleted = Картина удалена из архива.
cmd-paintings-not-found = Картина не найдена.
