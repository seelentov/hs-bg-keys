# HSKeys — управление Полями сражений с клавиатуры

BepInEx-плагин для Hearthstone: вся партия в Полях сражений с клавиатуры. Мышь работает как обычно, способы можно смешивать.
Справа сверху — колонка подсказок, над картами — номера, когда цифры что-то выбирают.

| Клавиша | Что делает |
|---|---|
| Пробел | карта под курсором: в таверне — купить; существо в руке — в правый конец стола; заклинание — применить; существо на столе — продать |
| Shift+Пробел | Magnetic-существо в руке: выбрать меха цифрой или E (без мехов — как Пробел) |
| S | существо в руке: разыграть (сначала Choose One / цель) и сразу продать; на столе — продать |
| E | цель / вариант под курсором (как клик); в таверне — активировать своё существо |
| R / F / Q | обновить / заморозить / улучшить таверну |
| 1–8 | выбор героя, раскопка, вариант Choose One, цель (своё существо слева направо), мех для Magnetic |
| Esc | отмена |

Работает только в Полях сражений; в меню и других режимах ничего не делает.

## Установка

Нужен BepInEx 5. Скачать `HSKeys.dll` — в [Releases](../../releases).

### Windows

1. Поставить BepInEx — проще всего пакетом [HSFast](https://github.com/AgitoReiKen/hearthstone-speedhack/releases)
   (ускорение анимаций, F2/F3): распаковать .zip в папку Hearthstone.
2. Положить `HSKeys.dll` в `Hearthstone\BepInEx\plugins\`.
3. Запускать как обычно из Battle.net.

> На Windows не проверялось — только на Mac.

### macOS (Apple Silicon и Intel)

Пакет рассчитан на игру в `/Applications/Hearthstone`.

1. Скачать `HSKeys-mac.zip` из Releases и распаковать **в `/Applications/Hearthstone`**
   (появятся `BepInEx/`, `libdoorstop.dylib`, `run_bepinex.sh`, `install-mac.sh`).
2. По желанию — ускорение: взять `BepInEx/plugins/HSFast.dll` из zip [HSFast](https://github.com/AgitoReiKen/hearthstone-speedhack/releases)
   и положить в `/Applications/Hearthstone/BepInEx/plugins/`.
3. В Терминале:
   ```sh
   xattr -dr com.apple.quarantine /Applications/Hearthstone/BepInEx /Applications/Hearthstone/libdoorstop.dylib
   chmod +x /Applications/Hearthstone/run_bepinex.sh /Applications/Hearthstone/install-mac.sh
   /Applications/Hearthstone/install-mac.sh
   ```
4. Запускать **только из Battle.net** («Играть»). Напрямую игра не авторизуется.

**После каждого обновления Hearthstone** Battle.net возвращает оригинальный файл игры, и мод пропадает:
закрыть игру, снова выполнить `/Applications/Hearthstone/install-mac.sh`, запустить из Battle.net.
Удалить: `/Applications/Hearthstone/install-mac.sh uninstall`.

Как это устроено: `install-mac.sh` подменяет `Hearthstone.app/Contents/MacOS/Hearthstone` скриптом, который запускает
оригинал (`Hearthstone.real`) через BepInEx (`run_bepinex.sh`, doorstop). В `BepInEx/unstripped_corlib` — полные
библиотеки Mono для macOS (у игры они урезаны).

Лог: `/Applications/Hearthstone/BepInEx/LogOutput.log`.

## Сборка

```sh
dotnet build -c Release                       # macOS, игра в /Applications/Hearthstone
dotnet build -c Release -p:HSDir="C:\Program Files (x86)\Hearthstone" -p:Managed="C:\Program Files (x86)\Hearthstone\Hearthstone_Data\Managed"
```

## Предупреждение

Это модификация клиента; правила Blizzard её не разрешают. Используйте на свой риск.
После патчей Hearthstone внутренние методы игры могут поменяться — тогда плагин придётся обновить.
