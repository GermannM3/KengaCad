# KengaCAD Professional

[![Release](https://img.shields.io/github/v/release/GermannM3/KengaCad?style=flat-square)](https://github.com/GermannM3/KengaCad/releases/latest)
[![CI](https://img.shields.io/github/actions/workflow/status/GermannM3/KengaCad/ci.yml?branch=main&style=flat-square&label=build)](https://github.com/GermannM3/KengaCad/actions/workflows/ci.yml)
[![Windows](https://img.shields.io/badge/Windows-Setup%20%2B%20ZIP-0078D4?style=flat-square&logo=windows)](https://github.com/GermannM3/KengaCad/releases/latest)
[![Linux](https://img.shields.io/badge/Linux-AppImage%20%2B%20portable-FCC624?style=flat-square&logo=linux)](https://github.com/GermannM3/KengaCad/releases/latest)
[![Android](https://img.shields.io/badge/Android-APK-3DDC84?style=flat-square&logo=android)](https://github.com/GermannM3/KengaCad/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-8%20%2B%209-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)

**Офлайн-программирование промышленных роботов — от точек в 3D до флешки в шкаф.**

![KengaCAD Professional — баннер](docs/assets/readme-banner.png)

KengaCAD — программа для офлайн-программирования промышленных роботов. Рисуешь траекторию, задаёшь точки, смотришь симуляцию в ячейке, выгружаешь код на USB.

Сейчас эталон end-to-end — **Yaskawa Motoman GP25** → INFORM `.jbi` → флешка → YRC1000. Остальные бренды (KUKA, ABB, Fanuc, UR) уже в экспорте, но расширяем после рабочего пути на одном роботе. План: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

| Платформа | Версия | Что это |
|-----------|--------|---------|
| **Windows (WPF)** | office / цех Win | Полный CAD, демо-ячейка GP25, «На флешку» |
| **Linux Astra / Ред ОС** | factory | Portable PyQt + док **«Цех»**: IP, впрыск, FTP |
| **Android (MAUI)** | companion | Jog, Экспорт+, FTP, UR Dashboard |

> **Скачать:** [github.com/GermannM3/KengaCad/releases](https://github.com/GermannM3/KengaCad/releases/latest)

---

## Скриншоты

### 3D-ячейка GP25 + стол + траектория

![3D: Motoman GP25, стол, waypoints](docs/assets/screenshot-3d-gp25.png)

### Цех — «На флешку» (Yaskawa / YRC1000)

![Панель Цех: На флешку](docs/assets/screenshot-shop-usb.png)

### Jog и программные точки

![Jog-пульт и сетка точек](docs/assets/screenshot-jog-points.png)

---

## Скачать

| Файл | Платформа | Описание |
|------|-----------|----------|
| `KengaCAD_Professional_*_Setup.exe` | Windows | Установщик, .NET ставить не нужно |
| `KengaCAD_Professional_*_win-x64.zip` | Windows | Portable: распаковал → `KengaCAD.exe` |
| `KengaCAD_Professional_*_linux-x64_portable.tar.gz` | Linux | PyQt-клиент, нужен Python 3 |
| `KengaCAD_Professional_*_linux-x64.AppImage` | Linux | Один файл (если собрался в CI) |
| `KengaCAD_Professional_*_macos_portable.tar.gz` | macOS | PyQt-клиент |
| `KengaCAD_Professional_*_android.apk` | Android | Jog + экспорт, не полный CAD |

Актуальная версия: **5.0.0**. Новый релиз — тег `v*` → GitHub Actions собирает все артефакты автоматически.

### v5.0.0 — «ещё 10%» сверх AutoCAD/RoboDK

- **2D-примитивы**: эллипсы (ELLIPSE), сплайны (SPLINE), штриховка (HATCH) — с кнопками в ленте
- **Аннотации**: MTEXT (многострочный текст) и размеры — линейный (DIMALIGNED), радиус (DIMRADIUS), диаметр (DIMDIAMETER), угловой (DIMANGULAR)
- **Блоки**: определение блока + вставка (INSERT) с резолвом + атрибуты (ATTDEF/ATTREF)
- **Слои**: менеджер слоёв + панель свойств (цвет, тип линии, толщина по слою)
- **Правка**: полный набор команд + PEDIT (JOIN/CLOSE/WIDTH) и три вида массивов
- **Листы и печать**: формат A0–A4, рамка + штамп (Title/М/Author/Формат/Number), PDF-экспорт листа
- **DXF/DWG**: DXF round-trip всех сущностей; DWG импорт/экспорт через ODA File Converter
- **EXTRUDE 3D**: прямоугольник, круг, полилиния, эллипс, сплайн → меш; STL/OBJ/glTF импорт
- **CAM по слоям**: диалог параметров, коррекция на радиус фрезы, направление обхода (climb)
- **Синхронный документ**: чертёж и программа движений — один файл `.kengacad` (v3.2.0)
- Проверка качества: 725 тестов ядра + 121 UI-тест + 4 smoke-консоли (exit=0)

### v2.6.0 — цеховой MVP на GP25

- Старт сразу с **Motoman GP25** + стол + 4 демо-точки (можно бить «На флешку» без ручной сборки)
- INFORM `.jbi`: MOVJ / MOVL, инвариантные десятичные (ru-RU)
- Teach по double-click: Z = верх стола / TCP, не пол
- Валидация reach/collision перед USB
- Чеклист в README на флешке: USB → Ex. Memory → Load → JOB
- Архитектура Yaskawa-first: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) · образец ячейки: [`docs/samples/gp25_demo.kengacell`](docs/samples/gp25_demo.kengacell)

**v2.5.0:** workspace **2D / 3D / Split**, **EXTRUDE**, вкладка **AI CAD**, USB shop path. Доки: [`docs/AI_CAD.md`](docs/AI_CAD.md), [`docs/WORKSPACE_2D3D.md`](docs/WORKSPACE_2D3D.md).

---

## С ноутбука в цехе (1 минута на GP25)

1. Запуск Windows-клиента → в сцене уже GP25, стол и точки.
2. При необходимости: jog справа → **Добавить текущую TCP**.
3. Слева **Цех** → бренд **Yaskawa** → **На флешку**.
4. Флешка в шкаф YRC1000 → Ex. Memory → Load → `.JBI` → JOB (сначала T1).

Подробнее: [`docs/SHOP_FLOOR.md`](docs/SHOP_FLOOR.md) · Linux: [`docs/LINUX.md`](docs/LINUX.md)

---

## Windows — установка

1. Скачай **`Setup.exe`** с [Releases](https://github.com/GermannM3/KengaCad/releases/latest).
2. Запусти. SmartScreen на неподписанном exe — «Подробнее» → «Выполнить в любом случае», или возьми ZIP.
3. В меню Пуск появится **KengaCAD Professional**.
4. При первом запуске — мастер; в 3D сразу эталон GP25 и демо-ячейка.

**Минимум:** Windows 10/11 x64 · 4 ГБ RAM · видеокарта с 3D

---

## Windows — первые шаги

| Действие | Где |
|----------|-----|
| Эталон GP25 (уже загружен) | Вкладка **Робот** / first-run |
| Движение TCP | Jog справа, ползунки или X/Y/Z |
| Точки P001… | «Добавить текущую TCP» или double-click по столу |
| Чертёж LINE, CIRCLE | Вкладка **Главная**, 2D-поле |
| Стол / конвейер | Вкладка **Симуляция** |
| **На флешку** (.jbi) | Лента **Экспорт** или блок **Цех** |
| Другие бренды | Лента Экспорт (KUKA / ABB / Fanuc / UR) |
| Сохранение проекта | `.kengacad`; ячейка — `.kengacell` |

Командная строка внизу: `LINE`, `CIRCLE`, `ZOOM`, `ESC` — отмена.

---

## Linux и macOS

Полноценный WPF — только Windows. На **Astra Linux / Ред ОС / Ubuntu** — portable из Releases.

См. подробно: [`docs/LINUX.md`](docs/LINUX.md).

**Linux (завод):**

```bash
tar xzf KengaCAD_Professional_*_linux-x64_portable.tar.gz
cd распакованная_папка
chmod +x install.sh run.sh && ./install.sh && ./run.sh
```

Откройте док **«Цех (Linux)»** — проверка IP, впрыск, FTP.

**macOS:**

```bash
tar xzf KengaCAD_Professional_*_macos_portable.tar.gz
chmod +x install.sh run.sh KengaCAD.command && ./install.sh && ./KengaCAD.command
```

---

## Android

APK в Releases: jog, TCP, точки, **Экспорт+** (с впрыском), FTP, UR Dashboard.

### Установка (если система блокирует)

1. Скачай `KengaCAD_Professional_*_android.apk` **с телефона** через браузер.
2. Настройки → Специальный доступ → **Установка неизвестных приложений** → разреши для браузера/файлов.
3. Play Защита можно временно отключить на установку.
4. APK подписан **release-keystore**.
5. Запасной путь: `adb install -r KengaCAD_Professional_*_android.apk`

### Связь с роботом в цехе

Телефон и контроллер в **одной Wi‑Fi/LAN**. Вкладка **Связь**: IP → «Проверить порт». На **Jog**: **Экспорт+** → **↑ FTP**.

---

## Матрица возможностей (v5.0.0)

| Функция | Windows WPF | Linux PyQt | Android |
|---------|:-----------:|:----------:|:-------:|
| Демо-ячейка GP25 → USB .jbi | ✅ | частично | — |
| 2D CAD: линии, дуги, полилинии, эллипсы, сплайны, штриховка | ✅ | ✅ | — |
| Аннотации: MTEXT, размеры (линейный, радиус, диаметр, угловой) | ✅ | — | — |
| Блоки: определение + вставка (INSERT) + атрибуты (ATTDEF/ATTREF) | ✅ | — | — |
| Слои: видимость/заморозка/блокировка + панель свойств (цвет/тип линии/толщина) | ✅ | — | — |
| Правка: MOVE/COPY/ROTATE/SCALE/MIRROR/TRIM/EXTEND/FILLET/OFFSET/CHAMFER/STRETCH | ✅ | — | — |
| Массивы: прямоугольный, круговой (POLARARRAY), по траектории (PATHARRAY); PEDIT JOIN/CLOSE/WIDTH | ✅ | — | — |
| Листы (A0–A4) + PDF со штампом | ✅ | — | — |
| DXF round-trip (геометрия, слои, блоки, атрибуты) | ✅ | — | — |
| DWG импорт/экспорт (через ODA File Converter) | ✅ | — | — |
| 3D: EXTRUDE (прямоуг./круг/полил./эллипс/сплайн) | ✅ | — | — |
| 3D-модели: STL/OBJ/glTF импорт, полигональный B-Rep (объём/площадь/объединение) | ✅ | — | — |
| CAM по слоям: диалог параметров, радиус фрезы, направление обхода | ✅ | — | — |
| Симуляция: ПЛК, конвейер, датчики, многороботность, время цикла | ✅ | — | — |
| Проверка reach/коллизий и оценка времени цикла | ✅ | — | — |
| Экспорт программ: Yaskawa/KUKA/ABB/Fanuc/UR; импорт .jbi/.krl/.mod/.ls/.urp | ✅ | ✅ | ✅ |
| 3D робот + jog | ✅ | ✅ | jog |
| Блок «Цех» (IP, FTP, флешка) | ✅ | ✅ | ✅ |
| Экспорт+ с IO (впрыск) | ✅ | ✅ | ✅ |
| OPC UA | ✅ | частично | — |
| First-run wizard | ✅ | — | — |

Паритет с OEM/RoboDK: [`docs/OEM_PARITY.md`](docs/OEM_PARITY.md) · подпись: [`docs/CODE_SIGNING_PRODUCTION.md`](docs/CODE_SIGNING_PRODUCTION.md)

---

## Сборка из исходников

```powershell
git clone https://github.com/GermannM3/KengaCad.git
cd KengaCad
dotnet build KengaCAD.slnx -c Release
.\build_installer_professional.ps1   # Setup + ZIP
```

Проверка эталона и smoke-консоли:

```powershell
dotnet test KengaCAD.Tests/KengaCAD.Tests.csproj -c Release
dotnet test KengaCAD.Cad.Tests/KengaCAD.Cad.Tests.csproj -c Release
dotnet run --project tools/YaskawaSmoke -c Release   # + OemSmoke, UxSmoke, MenuSmoke
```

Android APK: `.\scripts\sync_mobile_config.ps1` → `dotnet publish KengaCAD.Mobile\ ... -f net9.0-android`

Подробнее: [`docs/BUILD.md`](docs/BUILD.md) · [`docs/RELEASE_CHECKLIST.md`](docs/RELEASE_CHECKLIST.md)

---

## Настройки

Папка `config/` рядом с exe:

| Файл | Назначение |
|------|------------|
| `robots.json` | Модели роботов, DH-параметры (эталон `yaskawa_gp25`) |
| `postprocessors.json` | Шаблоны постпроцессоров |
| `templates/*.sbn` | INFORM, KRL, RAPID и др. |
| `settings.json` | Пути FreeCAD (STEP) и ODA (DWG) |

---

## OPC UA и I/O

Блок **Сигналы I/O** в левой панели · endpoint `opc.tcp://localhost:4840` · кнопка **OPC**

---

## Структура репозитория

```
KengaCAD/           WPF desktop (Windows)
KengaCAD.Core/      Ядро: модель чертежа, команды, роботы, постпроцессоры
KengaCAD.Tests/     Тесты ядра (725)
KengaCAD.Cad.Tests/ UI-тесты (121, STA)
KengaCAD.Mobile/    MAUI Android
_legacy/            PyQt для Linux/macOS
installers/         Inno Setup, AppImage
docs/               Документация + скриншоты + samples + учебник пользователя
tools/              Smoke-консоли: Yaskawa, Oem, Ux, Menu
```

---

## Проблемы

| Ситуация | Решение |
|----------|---------|
| Crash на Windows | `%LocalAppData%\KengaCAD\crash_log.txt` |
| Smart App Control | [`docs/WINDOWS_TRUST_AND_SIGNING.md`](docs/WINDOWS_TRUST_AND_SIGNING.md) |

---

## Лицензия

Проприетарное ПО · `LICENSE.txt` · KengaCAD Team, 2026
