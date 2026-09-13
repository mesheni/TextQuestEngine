story the-lantern "Фонарь" by "TextQuestEngine Demo"
character whisper "Шёпот" color=purple
character devourer "Пожиратель" color=red
start start

start "Пробуждение":
    @theme mystery
    @art start
    @music main_theme
    Ты просыпаешься в холодной каменной комнате. На столе лежит старый [bold]фонарь[/] — он не зажжён. В углу тяжелая железная дверь с замочной скважиной. Из темноты коридора доносится скрежет.

    * Взять фонарь и зажечь -> hall:
        fear = 0
        take lantern
        lit_lantern = true
    * Идти в темноту без фонаря -> dark_hall:
        fear = 0
        fear += 2

dark_hall "Тёмный коридор":
    @theme danger
    @sound door_creak
    Ступая на ощупь, ты идёшь вдоль холодной стены. [italic]Что-то дышит впереди[/]. Страх сжимает сердце.

    * Вернуться за фонарём -> start:
        fear += 1
    * Идти на шёпот -> whispers:
        fear += 2
    * Прямо в темноту -> devourer:
        fear += 1

whispers "Шёпоты":
    @theme danger
    @sound whisper
    Голоса шепчут твоё имя из всех щелей. Они обещают, что дальше будет хуже.

    @say whisper "Ты слышишь нас?.. Мы слышим твоё сердце."
    @say whisper "Оставь фонарь. Иди на наш голос."

    * Прислушаться -> hall if fear < 3
    * Паника -> ending_lost if fear > 2:
        fear += 1
        ending = true
    * Зажать уши и бежать -> dark_hall:
        fear += 1

devourer "Пожиратель":
    @theme danger
    @art devourer
    Огромная тварь заслоняет проход. Её глаза горят в темноте, и она медленно приближается.

    @say devourer "Маленький огонёк пришёл сам. Как удобно."

    * Убежать -> dark_hall if fear < 4:
        fear += 1
    * Сдаться -> ending_devoured:
        ending = true

hall "Зал с колоннами":
    @theme calm
    @art hall
    Свет фонаря вырывает из тьмы ряды колонн. В центре стоит статуя с глазами из янтаря. В дальнем конце — железная дверь с замочной скважиной.

    * Осмотреть статую -> statue if lit_lantern
    * Толкнуть статую -> trap
    * Идти к железной двери -> iron_door

statue "Статуя":
    В приоткрытом каменном рту статуи лежит ржавый ключ. Глаза из янтаря будто следят за тобой.

    * Взять ключ -> hall:
        take old_key
    * Уйти -> hall

iron_door "Железная дверь":
    @sound door_creak
    Замок на двери старый, но крепкий. Ключ бы подошёл — если он у тебя есть.

    * Открыть дверь ключом -> ending_escape if has old_key:
        drop old_key
        ending = true
    * Вернуться в зал -> hall

trap "Ловушка":
    Пол уходит из-под ног! Ты падаешь в подвал и приземляешься на груду костей.

    * Встать и осмотреться -> cellar

cellar "Подвал":
    Подвал залит водой по щиколотку. В дальнем углу чернеет проход. Над головой — дыра, через которую ты упал.

    * Пройти через ручей -> hall:
        lit_lantern = false
    * Пойти вглубь -> ending_lost:
        fear += 2
        ending = true

ending_escape "Побег":
    @music stop
    @theme calm
    Замок щёлкает, и тяжёлая дверь открывается. Ночной воздух ударяет в лицо — ты на свободе. [bold]Побег![/]

ending_lost "Потерян во тьме":
    @music stop
    @theme danger
    Ты идёшь и идёшь, но коридоры повторяются. Огни фонаря давно погасли, и тьма стала домом. [bold]Ты потерян во тьме.[/]

ending_devoured "Пожран":
    @music stop
    @theme danger
    Тварь смыкает челюсти. Тьма поглощает тебя целиком. [bold]Ты пожран.[/]
