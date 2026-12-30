# Руководство моддера (Bastard Bonds ModLoader SDK)

Создать свой мод для **Bastard Bonds (Steam 1.2.9, Unity 4.7.2, CLR `v2.0.50727`)** можно за 5 минут на обычном C# — без копания в IL и без перекомпиляции игры.

## 1. Структура мода
Каждый мод — это обычная папка внутри `<Игра>\Mods\<mod-id>\`:
```text
Mods/hello-mod/
├── mod.json       # Метаданные мода
├── HelloMod.dll   # Скомпилированная сборка под CLR v2.0.50727
└── config.ini     # (опционально) создаётся автоматически через ctx.Config
```

## 2. Манифест `mod.json`
```json
{
  "id": "hello-mod",
  "name": "HelloMod Example",
  "version": "1.0.0",
  "author": "YourName",
  "description": "Краткое описание мода.",
  "entry": "HelloMod.dll",
  "entryType": "HelloMod.Main",
  "gameVersion": "1.2.9",
  "requires": [],
  "loadAfter": []
}
```
- `id` — уникальный идентификатор (латиница, цифры, `-`).
- `entry` — имя DLL относительно папки мода.
- `entryType` — полное имя класса, реализующего `BBModAPI.IBBMod`.
- `requires` — обязательные зависимости (если отсутствуют/выключены, мод пропускается с записью в лог).
- `loadAfter` — желаемый порядок загрузки (топологическая сортировка).
- `patcher` *(опционально, для продвинутых)* — путь к pre-launch `.NET` DLL с методом `public static void Apply(Mono.Cecil.ModuleDefinition module)`. Выполняется `BBModManager.exe` / `BBSetup.exe` поверх чистого `Assembly-CSharp.dll` при сохранении списка модов.

## 3. Код мода (`HelloMod.cs`)
```csharp
using BBModAPI;
using UnityEngine;

namespace HelloMod {
    public sealed class Main : IBBMod {
        ModContext ctx;

        public void OnLoad(ModContext context) {
            ctx = context;
            ctx.Log.Info("Loaded!");
            ctx.RegisterHotkey(KeyCode.F8, delegate {
                ctx.Log.Info("F8 pressed!");
            });
            ModEvents.OnSceneLoaded += OnScene;
        }

        public void OnUnload() {
            ModEvents.OnSceneLoaded -= OnScene;
        }

        void OnScene(int level, string name) {
            ctx.Log.Info("Scene: " + level + " (" + name + ")");
        }
    }
}
```

## 4. Сборка мода (CLR `v2.0.50727`)
Важно компилировать против `mscorlib.dll` **2.0**, `UnityEngine.dll` и `BBModLoader.dll` из папки игры:
```cmd
%windir%\Microsoft.NET\Framework\v4.0.30319\csc.exe /nologo /codepage:65001 /noconfig /nostdlib /target:library ^
  /out:HelloMod.dll ^
  /r:"<Game>\BB_Data\Managed\mscorlib.dll" ^
  /r:"<Game>\BB_Data\Managed\UnityEngine.dll" ^
  /r:"<Game>\BB_Data\Managed\BBModLoader.dll" ^
  HelloMod.cs
```
*(Не используйте LINQ / `HashSet` / `async` / интерполяцию строк — игра работает на Mono `2.6` / C# `3.0`–`5.0` под CLR `v2.0.50727`.)*
Готовый пример и скрипт сборки лежат в `examples/HelloMod/`.

## 5. Доступные возможности `ModContext`
- `ctx.ModId`, `ctx.ModDir`, `ctx.GameDir`, `ctx.SaveDir`
- `ctx.Log.Info / Warn / Error(msg[, ex])` → пишет в `Mods/modloader.log`
- `ctx.Config.GetString / GetInt / GetBool / Set / Save()` → `config.ini`
- `ctx.Assets.Exists / ReadText / LoadTexture(relPath, filter, wrap)`
- `ctx.RegisterHotkey(KeyCode, ModAction)`

## 6. Доступные хуки `BBModAPI.ModEvents`
Каждый обработчик обёрнут в `try/catch` — ошибка в одном моде не уронит игру.

| Событие | Назначение |
| :--- | :--- |
| `OnUpdate` / `OnLateUpdate` / `OnGUI` | Игровой цикл и свой UI |
| `OnSceneLoaded(int level, string name)` | Переход между сценами |
| `OnTitleGUI()` | Рисование/кнопки в главном меню (например `F2`) |
| `OnTextTranslate(ref string text)` | Переводы на любой язык и правки текстов `PixelGUI` |
| `OnTextMeshSet(TextMesh, string)` / `OnTextMeshGet(TextMesh, ref string)` | Перехват `TextMesh.text` |
| `OnNameCharRegex(ref string pattern)` | Расширение допустимых символов в имени персонажа |
| `OnHelpMaterial(ref Material m)` | Подмена экранов справки (`H`/`F1`) |
| `OnOverworldMapCreated(MeshFilter mf)` | Оверлеи и правки карты мира |
| `OnOverworldButtonRect(int which, ref Rect r)` | Хитбоксы верхних кнопок карты мира |
| `OnOverworldButtonX(string name, ref float x)` | Позиция кнопок `Save`/`Party` на карте мира |
| `OnResolutionRequest(ref int w, ref int h, ref bool full, ref bool handled)` | Управление окном / безрамочным режимом / разрешением |
| `OnQueryFullScreen(ref bool full)` | Синхронизация переключателя «Полный экран» в `Options` |

## 7. Quick English Summary
Drop any folder containing `mod.json` and a CLR `v2.0.50727` DLL implementing `BBModAPI.IBBMod` into `<Game>/Mods/`, then enable it in `BBModManager.exe`. See `examples/HelloMod/` for a minimal working template and `Build.cmd`. Never redistribute original game assets inside your mod ZIP.
