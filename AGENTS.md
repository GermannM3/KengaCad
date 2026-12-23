# KengaCAD — инструкции для AI-агента

Этот файл читается **первым** в каждой сессии. Если он расходится с фактическим
состоянием кода — прав код, файл нужно обновить.

## 1. Что это за проект

KengaCAD Professional — офлайн-платформа программирования промышленных роботов
и 2D-черчения. Целевая конфигурация: Windows WPF (основной клиент), .NET Core-ядро
(общее), Android-клиент (просмотр). Эталонный робот — Yaskawa GP25 → INFORM `.jbi`
→ USB → контроллер YRC1000.

- Репозиторий: https://github.com/GermannM3/KengaCad
- Ветка по умолчанию: `main`
- Текущая версия: **4.0.0** (см. `KengaCAD/KengaCAD.csproj`)

## 2. Структура решения (фактическая)

```text
KengaCAD.slnx                 — решение (.NET 8, а установлен SDK 10)
├── KengaCAD/                 — WPF-клиент, net8.0-windows (~4900 строк, UI-адаптер)
├── KengaCAD.Core/            — ядро без WPF, net8.0 (~7800 строк, модель документа + команды)
├── KengaCAD.Tests/           — xUnit, net8.0 (610 тестов)
├── KengaCAD.Cad.Tests/       — xUnit, net8.0-windows (99 тестов, идут последовательно)
└── KengaCAD.Mobile/          — .NET MAUI, Android
tools/                        — 4 smoke-консоли (YaskawaSmoke, OemSmoke, UxSmoke, MenuSmoke)
docs/                         — документация; docs/audit/ — аудит
_legacy/                      — старый Python-клиент (не удалять до паритета)
```

Ядро (`KengaCAD.Core`) не должно зависеть от WPF: туда идёт всё, что можно
проверить тестом без окна. Всё UI-зависимое живёт в `KengaCAD/`.

## 3. Команды

```powershell
# сборка
dotnet build KengaCAD.slnx -c Release

# тесты (оба проекта)
dotnet test KengaCAD.Tests/KengaCAD.Tests.csproj -c Release
dotnet test KengaCAD.Cad.Tests/KengaCAD.Cad.Tests.csproj -c Release

# smoke (все 4, exit=0)
dotnet run --project tools/YaskawaSmoke -c Release
dotnet run --project tools/OemSmoke -c Release
dotnet run --project tools/UxSmoke -c Release
dotnet run --project tools/MenuSmoke -c Release

# запуск exe с проверкой отклика
powershell -NoProfile -Command "$p = Start-Process 'D:\KengaCAD\KengaCAD\bin\Release\net8.0-windows\KengaCAD.exe' -PassThru; Start-Sleep 12; $p.Refresh(); $p.Responding; if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }"
```

## 4. Особенности среды (Windows, bash)

- Shell — `bash` (Git Bash). `del` не работает: `rm -f`.
- **Перед сборкой/запуском убивать висящий KengaCAD.exe**:
  `powershell -NoProfile -Command "Stop-Process -Name KengaCAD -Force -ErrorAction SilentlyContinue"`
  Иначе он держит `KengaCAD.Core.dll` (MSB3027/MSB3021).
- Python в этой среде отсутствует. Правки файлов — через `replace`/`write_file`.
- Скриншоты окна здесь не работают. UI проверяется через reflection-тесты в
  `KengaCAD.Cad.Tests` (STA-поток, `WpfTestApp.Ensure()`).
- Вывод `dotnet`/`grep` в консоли может быть в кракозябрах (кодировка). Это
  отображение, not файлов.

## 5. Железные правила

**Делай:**
- Сначала читай код, потом меняй. Факты из кода важнее README и памяти.
- Всё, что можно проверить без окна, — в `KengaCAD.Core` и в `KengaCAD.Tests`.
- Всё, что требует WPF, — тестом в `KengaCAD.Cad.Tests` на STA-потоке.
- После каждого законченного куска — сборка + тесты + smoke, затем commit/push.
- Comment in код — по-русски, если рядом уже русские комментарии (в этом проекте так).

**Нельзя:**
- Создавать кнопки без работающего функционала, выдавать заглушку за реализацию.
- Считать успешный экспорт доказательством совместимости с контроллером.
- Имитировать IK/коллизии/расчёты «разумными» числами.
- Удалять работающие модули ради упрощения.
- Автоматически отправлять команды на реального робота.
- Поднимать версию только за документацию или пару классов.
- Пушить релиз без прохождения проверок и разрешения владельца.

**Главное правило: одна полностью работающая функция важнее двадцати нарисованных кнопок.**

## 6. Что делать в каждой сессии

1. Прочитать `AGENTS.md` (этот файл), `ROADMAP.md`, `docs/development/CURRENT_SPRINT.md`,
   `docs/development/SESSION_HANDOFF.md`.
2. `git status` и `git log -5 --oneline` — что уже на диске.
3. Выбрать приоритетную незаблокированную задачу из CURRENT_SPRINT.
4. Сделать её целиком: код → тесты → сборка → smoke → документация → commit/push.
5. Обновить CURRENT_SPRINT, SESSION_HANDOFF и TASKS.
6. Если сессия прервана посреди шага — записать в SESSION_HANDOFF, что успело
   попасть на диск, чтобы не делать дважды.

## 7. Документы, которые надо держать актуальными

```text
ROADMAP.md                         — дорожная карта по версиям (кратко)
docs/MASTER_ROADMAP.md             — подробная дорожная карта и критерии
docs/audit/*                       — аудит состояния (см. docs/audit/CURRENT_STATE.md)
docs/development/CURRENT_SPRINT.md — текущий спринт и его задачи
docs/development/SESSION_HANDOFF.md— что сделано последним и с чего продолжать
docs/development/KNOWN_ISSUES.md   — известные ограничения и долги
```
