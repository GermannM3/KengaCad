# AI CAD (text → деталь в ячейку)

Inspired by [CADAM](https://adam.new/cadam) / [Adam-CAD/CADAM](https://github.com/Adam-CAD/CADAM) workflow.  
**Исходники CADAM в продукт не включены** (GPLv3). Свой OpenAI-compatible клиент + offline-шаблоны.

## Где в UI

Лента **AI CAD**:

1. **Настройки AI…** — Base URL, API Key, Model, путь к `openscad.exe`
2. **Сгенерировать…** — текст → OpenSCAD → (OpenSCAD CLI) STL → workcell
3. **Шаблоны** — offline без ключа: куб, цилиндр, фланец, L-кронштейн

Ключ хранится только локально: `%AppData%\KengaCAD\ai_settings.json`.

## Примеры endpoint

| Провайдер | Base URL | Model (пример) |
|-----------|----------|----------------|
| OpenAI | `https://api.openai.com/v1` | `gpt-4o-mini` |
| OpenRouter | `https://openrouter.ai/api/v1` | `anthropic/claude-sonnet-4` |
| Ollama (локально) | `http://127.0.0.1:11434/v1` | имя модели в Ollama |

Кнопка **Проверить связь** шлёт короткий запрос `cube`.

## OpenSCAD

Для LLM-кода нужен [OpenSCAD](https://openscad.org/) в PATH или путь в настройках.  
Без OpenSCAD: шаблоны всё равно встают как mesh; `.scad` от модели сохраняется в `Документы\KengaCAD\`.

## Цепочка в цех

AI/шаблон → объект в ячейке → траектория → **На флешку** (см. [SHOP_FLOOR.md](SHOP_FLOOR.md)).
