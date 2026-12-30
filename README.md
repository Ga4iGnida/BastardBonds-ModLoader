# Bastard Bonds ModLoader

Открытый мод-лоадер и менеджер модов для **Bastard Bonds** (Windows, Steam `1.2.9`, Unity `4.7.2`, CLR `v2.0.50727`).

## Возможности
- **Чистый управляемый бутстрап** через `Mono.Cecil` — без C++ DLL-прокси, без ложных срабатываний антивирусов и со **100% откатом** на оригинальный `Assembly-CSharp.dll`.
- **Графический менеджер `BBModManager.exe`** — автопоиск игры, установка/обновление/удаление, включение и порядок загрузки модов, лог ошибок.
- **Оверлей в игре (`F10`)** — список активных модов, версий и ошибок.
- **Авто-миграция** с монолитного `BastardBonds-RU v1.0.x` без потери сохранений.
- **4 готовых мода из коробки:**
  1. **`ru-localization`** — полный русский перевод `v1.0.3` (шрифт, HD-справка `H`/`F1`, карта Лукатта, атласы, переключение **`F2`** в главном меню).
  2. **`borderless`** — настоящий безрамочный полноэкранный режим (Win32, мгновенный `Alt+Tab`, multi-monitor, **`F11`** и синхронизация с `Options`).
  3. **`background`** — не ставить игру на паузу при потере фокуса (`Application.runInBackground = true`).
  4. **`hd-remaster`** — локальный **4K (`3840×2160`)** нейро-апскейл (Real-ESRGAN) фонов, логотипа, суда, карты и 71 сюжетной сцены + **3 гладких 4× HD-шрифта** (`palatino` / `georgia` / `segoe` / `off`), чёткий `Point` для пиксель-арта и ленивый LRU-кеш под 32-битную Unity `4.7.2`. *Никаких оригинальных текстур в архиве — генерируется локально через `BuildHD.cmd`.*
- **Открытый API для моддеров** — см. [MODDING.md](MODDING.md) и рабочий пример `examples/HelloMod/`.

## Установка (для игроков)
1. Закройте игру.
2. Скачайте последний архив `BastardBonds-ModLoader-*.zip` из [Releases](../../releases/latest) и **распакуйте целиком**.
3. Запустите **`BBModManager.exe`**.
4. Убедитесь, что найдена папка с `BB.exe`, и нажмите **«Установить лоадер»** (или **«Мигрировать на ModLoader»**, если стоял `BastardBonds-RU v1.0.x`).
5. Отметьте нужные моды, нажмите **«Сохранить порядок и выбор»** и запускайте игру!

> **Удаление:** в `BBModManager.exe` нажмите **«Удалить лоадер (оригинал)»** или запустите `Uninstall.cmd`. Сохранения игрока никогда не затрагиваются.

## Горячие клавиши
| Клавиша | Действие |
| :--- | :--- |
| **`F10`** | Открыть/закрыть список загруженных модов и ошибок |
| **`F11`** | Переключить Borderless ↔ Окно (мод `borderless`) |
| **`F9`** | Переключить HD 4K ↔ Оригинал (мод `hd-remaster`) |
| **`F8`** | Сменить шрифт: `palatino` → `georgia` → `segoe` → пиксельный (мод `hd-remaster`) |
| **`F2`** | Переключить язык RU ↔ EN в главном меню (мод `ru-localization`) |

## Генерация локального 4K HD-кеша (`hd-remaster`)
```cmd
BuildHD.cmd "C:\Program Files (x86)\Steam\steamapps\common\Bastard Bonds" --size 4k
```
Требуется Python 3 + `UnityPy` + `Pillow` + `numpy` (и опционально `realesrgan-ncnn-vulkan.exe` в `tools\realesrgan\` для GPU-апскейла; иначе сработает `Lanczos + UnsharpMask`). Создаёт 4K PNG и 3 гладких HD-шрифта прямо в `<Игра>\Mods\hd-remaster\cache\`. Для быстрой сборки только шрифтов: `--fonts-only`.

## Структура после установки
```text
Bastard Bonds/
├── BBModManager.exe
├── BBSetup.exe
├── Mono.Cecil.dll
├── BB_Data/Managed/
│   ├── Assembly-CSharp.dll
│   ├── Assembly-CSharp.dll.bbml-original
│   └── BBModLoader.dll
└── Mods/
    ├── mods.txt
    ├── modloader.log
    ├── ru-localization/
    ├── borderless/
    └── background/
```

## Сборка из исходников
```cmd
Build.cmd
```
Автоматически собирает `BBModLoader.dll`, все 3 мода, `HelloMod`, `BBSetup.exe` и `BBModManager.exe` против заглушек `ci/UnityApi.cs` (без оригинальных файлов игры). Для сборки против установленной игры передайте путь: `Build.cmd "C:\...\Bastard Bonds"`.

## Лицензия
Исходный код лоадера и модов распространяется свободно. В архив не входят оригинальные ресурсы игры, бинарники Unity или сохранения. `Mono.Cecil.dll` — см. `Cecil-LICENSE.txt`.
