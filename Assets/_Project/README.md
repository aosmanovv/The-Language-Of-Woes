# The Language of Woes — структура проекта

Правила, где что лежит и как называть файлы. Прочитать перед первым коммитом.

## Структура папок

```
Assets/
├── _Project/                 всё, что делаем мы
│   ├── Scenes/
│   │   ├── Menu.unity
│   │   └── Game.unity
│   ├── Scripts/
│   │   ├── Core/             GameManager, DayManager, таймер, жизни
│   │   ├── Cipher/           генератор текста, шрифт, блокнот, проверка вердикта
│   │   ├── UI/               панели, пергамент, отчёт дня, меню
│   │   ├── Tutorial/         коллега и его реплики
│   │   └── Audio/            SoundManager
│   ├── Data/
│   │   ├── words.json        базы слов
│   │   ├── Days/             ScriptableObject на каждый день
│   │   └── Items/            ScriptableObject предметов
│   ├── Art/
│   │   ├── Backgrounds/      рабочий стол, меню
│   │   ├── Characters/       коллега
│   │   ├── Items/            предметы
│   │   ├── UI/               кнопки, пергамент, свечи-жизни
│   │   └── Cutscenes/        кадры увольнения и победы
│   ├── Fonts/
│   │   └── Cursed/           .ttf и TextMeshPro Font Asset
│   ├── Audio/
│   │   ├── Music/            .ogg
│   │   └── SFX/              .wav
│   ├── Prefabs/
│   │   ├── UI/
│   │   └── Tutorial/
│   └── Animations/
└── ThirdParty/               всё скачанное (не наше)
```

Новую папку верхнего уровня без договорённости не создаём.

## Имена файлов

- Только латиница, без пробелов и кириллицы: `item_queen_cup.png`, а не `Кубок королевы.png`.
- Слова через `_`, всё строчными буквами (кроме скриптов).
- Скрипты называются как класс, в PascalCase: `DayManager.cs`, `CipherGenerator.cs`.

| Тип | Префикс | Пример |
| --- | --- | --- |
| Фон | `bg_` | `bg_desk.png` |
| Персонаж | `char_` | `char_colleague.png` |
| Предмет | `item_` | `item_queen_cup.png` |
| Интерфейс | `ui_` | `ui_parchment.png`, `ui_candle.png` |
| Кадр катсцены | `cut_` | `cut_fired_01.png`, `cut_best_01.png` |
| Музыка | `mus_` | `mus_desk_loop.ogg` |
| Звуковой эффект | `sfx_` | `sfx_fax.wav`, `sfx_whisper.wav` |
| Префаб | `pf_` | `pf_word_button.prefab` |
| Данные дня | `day_` | `day_01.asset` |
| Данные предмета | `itemdata_` | `itemdata_queen_cup.asset` |

## Форматы

- **Графика:** PNG. Пиксель-арт импортируется с Filter Mode = Point, Compression = None. Pixels Per Unit одинаковый у всех спрайтов.
- **Музыка:** OGG, бесшовный луп. Load Type = Streaming.
- **Звуки:** WAV, короткие. Load Type = Decompress On Load.
- **Шрифты:** TTF, из него — TextMeshPro Font Asset в той же папке.

## Чужие ассеты

- Всё скачанное кладём только в `Assets/ThirdParty/<источник>/`, например `ThirdParty/Kenney/`.
- Рядом с ассетом обязательно лежит `LICENSE.txt` или файл со ссылкой на источник.
- Подходят только лицензии, разрешающие **коммерческое** использование (CC0, CC-BY). CC-BY-NC — нельзя.
- Каждый чужой ассет сразу записываем в `CREDITS.md` в корне: что, откуда, автор, лицензия.
- Сгенерированное нейросетью (музыка, картинки, базы слов) тоже записываем в `CREDITS.md` с названием сервиса.

## Git

- Перед началом работы — **Pull**, после — **Commit** и **Push**. Коммитим часто, маленькими порциями.
- **Одна сцена — один человек:** `Menu.unity` и `Game.unity` одновременно не редактируем вдвоём.
- Амаль коммитит арт, звук и данные в `Art/`, `Audio/`, `Fonts/`, `Data/`. Сцены и префабы трогает Мансур.
- Папки `Library/`, `Temp/`, `Logs/`, `UserSettings/` в Git не попадают (это уже настроено в `.gitignore`).
- Файлы больше 100 МБ GitHub не принимает.
- Секреты (API-ключи) в репозиторий не коммитим.

## Версия Unity

Unity **6000.3.29f1** (6.3 LTS) у всех. Не обновляемся до конца джема.
