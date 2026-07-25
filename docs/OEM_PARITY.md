# KengaCAD vs OEM / RoboDK (честный паритет)

Цель продукта: **мультивендорный offline + shop floor**, класс RoboDK (средняя глубина по всем брендам), не «лучше RobotStudio по ABB».

| Возможность | KengaCAD v2.5+ | RoboDK | RobotStudio / KUKA.Sim |
|-------------|----------------|--------|-------------------------|
| 2D CAD → программа | да | да | ограничено |
| Workspace 2D / 3D / Split | да | да | да |
| EXTRUDE 2D → mesh в ячейку | да | через CAD | да |
| AI text→CAD (свой API) | да (OpenAI-compat) | плагины | — |
| 3D робот (parametric links) | да | CAD модели OEM | OEM CAD |
| Workcell JSON twin | да (`.kengacell`) | да | да |
| Reach / singularity | да (Core) | да | да |
| Collision AABB/OBB links | да | mesh exact | mesh exact |
| RRT collision-free MoveJ | да | да | да |
| Multi-robot sync Motoman/ABB | нет (instances only) | частично | да (OEM) |
| Export KRL/RAPID/TP/UR/Yaskawa + IO | да (+ blend APO/z50/CNT) | да | бренд |
| Export blocked on validation fail | warn (Yes/No) | да | да |
| FTP upload / list / download | да | плагины | FTP/tool |
| UR Dashboard / Primary probe | да | да | — |
| OPC UA I/O | да (Windows) | плагины | — |
| Real-time RSI/RMI | нет | частично | да |
| Native STEP BREP | FreeCAD external | да | да |
| Linux Astra/Ред ОС | PyQt legacy | Wine/нет | нет |
| Android companion | да | нет | нет |

## Что сознательно не обещаем сейчас

- Avalonia rewrite (после стабилизации WPF OEM-ядра)
- Streaming motion RSI/EKI
- Проприетарные CAD-модели OEM в репозитории

## Как проверять

```powershell
dotnet run --project tools/OemSmoke/OemSmoke.csproj -c Release
dotnet run --project tools/UxSmoke/UxSmoke.csproj -c Release
dotnet run --project tools/MenuSmoke/MenuSmoke.csproj -c Release
```

В UI: **Вид → 2D/3D/EXTRUDE**, **AI CAD**, **Симуляция → Проверка/Обойти**, **Цех → На флешку**.
