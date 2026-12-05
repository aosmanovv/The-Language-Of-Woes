# The Language of Woes: чужие ассеты и ассеты, сделанные с ИИ

Состояние на 5 декабря 2026. В этой папке лежат **копии для отчётности**. Игра использует оригиналы из `Assets/` (пути указаны ниже). Папка `Credits/` в Unity не импортируется.

## 1. Чужие ассеты (скачанные)

| Ассет | Автор | Откуда | Лицензия | Где в проекте | Где используется |
|---|---|---|---|---|---|
| Kaushan Script | Pablo Impallari, Igino Marini | Google Fonts (через @fontsource/kaushan-script), https://fonts.google.com/specimen/Kaushan+Script | SIL Open Font License 1.1 | `Assets/ThirdParty/Fonts/KaushanScript/` | рукописный текст в игре |
| Lora SemiBold | The Lora Project Authors | https://github.com/cyrealtype/Lora-Cyrillic (адрес из метаданных шрифта) | SIL Open Font License 1.1 | `Assets/ThirdParty/Fonts/Lora/` | главное меню |

Копии с файлами лицензий: `Credits/ThirdParty/`.

## 2. Чужие ассеты, пришедшие вместе с Unity и TextMesh Pro

| Ассет | Автор / откуда | Лицензия | Где в проекте |
|---|---|---|---|
| Liberation Sans (стандартный шрифт TextMesh Pro) | Google, Red Hat; пакет TextMesh Pro | SIL OFL 1.1 | `Assets/TextMesh Pro/Fonts/` |
| Шейдеры и ресурсы TextMesh Pro | Unity Technologies | поставляются с пакетом | `Assets/TextMesh Pro/` |
| Настройки URP и шаблон сцены | Unity Technologies (шаблон 2D-проекта) | поставляются с Unity | `Assets/Settings/` |
| Пакеты Unity (URP, Input System, uGUI и другие) | Unity Technologies | лицензии Unity | список в `Packages/manifest.json` |

В `Credits/ThirdParty/` из этой таблицы скопирован только Liberation Sans.

## 3. Ассеты, сделанные с помощью ИИ (Claude, Anthropic)

| Ассет | Как сделан | Где в проекте | Копия |
|---|---|---|---|
| Эмбиент и звуки: `amb_room`, `sfx_*` | синтезированы кодом на Python (numpy, scipy), без чужих записей. Скрипт `Tools/synth_audio.py`; `sfx_wind` сделан отдельным фрагментом кода, которого в этом скрипте нет | `Assets/_Project/Resources/Audio/` | `MadeWithAI/Audio/` |
| Фоновая музыка `music_loop.wav` | синтезирована кодом на Python (numpy), скрипт `Tools/synth_music.py` | там же | `MadeWithAI/Audio/` |
| Эффекты `soft_dot.png`, `vignette.png` | сгенерированы кодом | `Assets/_Project/Resources/Polish/` | `MadeWithAI/Effects/` |
| Вырезки `hud_*.png` (сейчас не используются) | обрезаны ИИ из рисунков команды | `Assets/_Project/Resources/Hud/` | `MadeWithAI/HudCrops/` |
| Базы слов `words.json` | сгенерированы ИИ и проверены командой | `Assets/_Project/Data/` | `MadeWithAI/Texts/` |
| Реплики и тексты `dialogues.json` | написаны с помощью ИИ, правились командой | `Assets/_Project/Resources/Texts/` | `MadeWithAI/Texts/` |
| Названия и описания предметов, титры | входят в `dialogues.json` | там же | там же |
| Шрифт Cursed (`Cursedfont-Regular.ttf`) | **буквы нарисованы командой** по шаблону, файл TTF собран ИИ | `Assets/_Project/Fonts/` | `MadeWithAI/CursedFont/` |
| C#-код игры и редакторские скрипты | написаны с помощью ИИ | `Assets/_Project/Scripts/` | не копировался |

## 4. Своё (не чужое)

- Рисунки в `Assets/_Project/Art/GameScene/`: меню, стол, пергаменты, записи, свечи, мониторы, ковёр (Амаль).
- Дизайн игры и лор (команда).

## Перед сдачей проверить

- EmojiOne и примеры TextMesh Pro игра не использует, поэтому в таблицах их нет. До сдачи удалить: `Assets/TextMesh Pro/Examples & Extras/`, `Assets/TextMesh Pro/Sprites/`, `Assets/TextMesh Pro/Resources/Sprite Assets/`, `Credits/ThirdParty/EmojiOne/`. После удаления проверить сборку.
- Если правила джема требуют раскрывать использование ИИ, перенести раздел 3 на страницу игры.
- При изменении `dialogues.json` копия в `Credits/` сама не обновляется.
