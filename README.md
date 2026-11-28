# War Strategy: Claude Fable 5.2 vs GPT 6.2 Astra

**[Русский](#русский) · [English](#english)**

| Claude Fable 5.2 | GPT 6.2 Astra |
|---|---|
| ![Claude Fable 5.2: coast](docs/images/fable_coast.jpg) | ![GPT 6.2 Astra: coast](docs/images/astra_coast.jpg) |
| ![Claude Fable 5.2: battle by the lake](docs/images/fable_battle.jpg) | ![GPT 6.2 Astra: the whole map](docs/images/astra_map.jpg) |

---

## Русский

Две нейросети получили одно и то же задание: сделать на Unity стратегию в реальном времени. В каждой игре есть наземные войска, авиация и флот, туман войны, экономика, противник под управлением ИИ и бенчмарк на десятки тысяч юнитов. Здесь лежат обе игры: готовые версии для Windows и исходные проекты Unity.

| | Claude Fable 5.2 | GPT 6.2 Astra |
|---|---|---|
| **Скачать игру для Windows** | [WarStrategy-ClaudeFable52-Windows.zip](https://github.com/Cryptopiy/Fable52-vs-GPT62Astra/releases/latest/download/WarStrategy-ClaudeFable52-Windows.zip) (39 МБ) | [WarStrategy-GPT62Astra-Windows.zip](https://github.com/Cryptopiy/Fable52-vs-GPT62Astra/releases/latest/download/WarStrategy-GPT62Astra-Windows.zip) (38 МБ) |
| **Файл, который запускает игру** | `WarStrategy.exe` | `War Strategy.exe` |
| **Исходный проект Unity** | папка [`Claude Fable 5.2`](Claude%20Fable%205.2) | папка [`GPT 6.2 Astra`](GPT%206.2%20Astra) |

**Промт.** Обе модели получили один и тот же текст: [MASTER_PROMPT.md](MASTER_PROMPT.md). Он на английском, именно в таком виде его и отправили моделям. Можете дать его своей нейросети и сравнить, что получится у неё.

### Как запустить игру, если вы никогда такого не делали

Unity и другие программы ставить не нужно. Каждая игра запускается одним файлом.

1. **Скачайте архив.** Нажмите на название архива в таблице выше. Файл сохранится в папку «Загрузки». Зелёную кнопку `Code` на этой странице нажимать не нужно: там исходники, а не готовая игра.
2. **Распакуйте его.** Откройте «Загрузки», нажмите на архив правой кнопкой мыши, выберите «Извлечь всё…» и затем «Извлечь». Появится обычная папка с тем же названием.
3. **Запустите игру.** Откройте эту папку, в ней будет ещё одна папка с игрой. Дважды щёлкните по файлу `WarStrategy` (у Astra он называется `War Strategy`). Если Windows не показывает расширения файлов, ищите файл, у которого в столбце «Тип» написано «Приложение».
4. **Если появилось синее окно «Система Windows защитила ваш компьютер»,** нажмите «Подробнее», а потом «Выполнить в любом случае». Windows так реагирует на любую программу без платной цифровой подписи, это нормально.
5. **Начните матч.** В главном меню выберите карту (5 × 5 или 10 × 10 км) и нажмите `START`, у Astra кнопка называется `Start operation`.

Выйти из игры: `Esc` открывает меню паузы, оттуда можно вернуться в главное меню и нажать `Quit`. Можно просто нажать `Alt+F4`.

Не открывайте игру прямо внутри архива, сначала распакуйте его, иначе она не найдёт свои файлы. Папку с игрой лучше держать на рабочем столе или в «Загрузках», а не в `Program Files`.

**Если что-то не работает**

- Окно не появляется или сразу закрывается: проверьте, что архив распакован целиком, и обновите драйвер видеокарты.
- Антивирус удалил или заблокировал файл: добавьте папку с игрой в исключения антивируса и распакуйте архив заново.
- Игра тормозит: в главном меню обеих игр есть графический пресет `Performance`, ещё помогает карта 5 × 5 км.

**Что нужно компьютеру:** Windows 10 или 11 (64 бит), видеокарта с поддержкой DirectX 12, лучше дискретная, 8 ГБ оперативной памяти и около 300 МБ свободного места.

### Как играть

Выделите своего синего Главного Робота и постройте наземный завод. На заводе закажите разведчика и отправьте его на поле с ресурсами: постояв рядом, он захватит поле. Поставьте на поле экстрактор, он приносит деньги. Дальше стройте армию, авиацию и флот. Матч выигрывает тот, кто уничтожит Главного Робота противника.

Войска устроены как «камень, ножницы, бумага»: танк сильнее бронетранспортёра, бронетранспортёр сильнее пехоты, пехота с гранатами сильнее танка. Истребители бьют только по воздуху, бомбардировщики по наземным целям, а от авиации на земле защищает мобильная ПВО.

### Управление

В обеих играх оно почти одинаковое.

| Клавиши | Что делают |
|---|---|
| `W A S D`, стрелки, мышь у края экрана, зажатое колесо | двигать камеру (`Shift` ускоряет) |
| Колесо мыши, `Q` / `E` | приблизить или отдалить, повернуть камеру |
| `Home` | показать Главного Робота |
| Левая кнопка мыши, рамка мышью | выбрать юнит или группу юнитов |
| Двойной щелчок / `Ctrl+A` | все такие юниты на экране / вся армия |
| `Ctrl+1`…`9`, потом `1`…`9` | запомнить группу и выбрать её |
| Правая кнопка мыши | ехать, атаковать цель, охранять своего |
| `A`, потом щелчок | атака в движении: бить всех по пути |
| `M` / `G` / `P`, потом щелчок | ехать / охранять / патрулировать |
| `S` / `H` | стоп / держать позицию |
| `Shift` + приказ | добавить точку маршрута |
| `Esc` | отменить действие или открыть паузу |
| `F1` | статистика кадров и производительности |
| `F2` | тестовая панель: создать любые юниты, скорость игры, открыть карту, бенчмарк |
| `F3` | включить или выключить ИИ противника |
| `F8` | спрятать весь интерфейс (удобно для скриншотов и видео) |
| `F12` | сохранить скриншот |

### Для разработчиков

Оба проекта открываются в **Unity 6000.6.0f1** (URP). В Unity Hub нажмите `Add` → `Add project from disk` и выберите папку `Claude Fable 5.2` или `GPT 6.2 Astra`. Затем откройте сцену и нажмите Play: у Fable это `Assets/Scenes/Main.unity`, у Astra `Assets/Scenes/SampleScene.unity`. Сцены почти пустые: карта, модели, текстуры и интерфейс создаются кодом при запуске. Папки `Library` в репозитории нет, при первом открытии Unity соберёт её сам, это занимает несколько минут.

---

## English

Two AI models got the same task: build a real-time strategy game in Unity. Each game has ground forces, aircraft and a navy, fog of war, an economy, an AI opponent and a benchmark with tens of thousands of units. This repository holds both games: ready-to-play Windows builds and the Unity source projects.

| | Claude Fable 5.2 | GPT 6.2 Astra |
|---|---|---|
| **Download the game for Windows** | [WarStrategy-ClaudeFable52-Windows.zip](https://github.com/Cryptopiy/Fable52-vs-GPT62Astra/releases/latest/download/WarStrategy-ClaudeFable52-Windows.zip) (39 MB) | [WarStrategy-GPT62Astra-Windows.zip](https://github.com/Cryptopiy/Fable52-vs-GPT62Astra/releases/latest/download/WarStrategy-GPT62Astra-Windows.zip) (38 MB) |
| **The file that starts the game** | `WarStrategy.exe` | `War Strategy.exe` |
| **Unity source project** | folder [`Claude Fable 5.2`](Claude%20Fable%205.2) | folder [`GPT 6.2 Astra`](GPT%206.2%20Astra) |

**The prompt.** Both models got the exact same text: [MASTER_PROMPT.md](MASTER_PROMPT.md). Feel free to give it to your own AI model and see what it builds.

### How to start a game if you have never done this before

You don't need Unity or any other program. Each game starts from a single file.

1. **Download the archive.** Click the archive name in the table above. It goes to your Downloads folder. You don't need the green `Code` button on this page: it gives you the source code, not the game.
2. **Unpack it.** Open Downloads, right-click the archive, choose "Extract All…" and then "Extract". A normal folder with the same name appears.
3. **Start the game.** Open that folder; inside it is one more folder with the game. Double-click `WarStrategy` (for Astra it is `War Strategy`). If Windows hides file extensions, look for the file whose "Type" says "Application".
4. **If a blue "Windows protected your PC" window appears,** click "More info" and then "Run anyway". Windows shows this for any program without a paid digital signature.
5. **Start a match.** In the main menu pick a map (5 × 5 or 10 × 10 km) and press `START`; in Astra the button is `Start operation`.

To quit: `Esc` opens the pause menu, go back to the main menu from there and press `Quit`. `Alt+F4` works too.

Don't run the game from inside the archive without unpacking it, or it won't find its files. Keep the game folder on the Desktop or in Downloads rather than in `Program Files`.

**If something doesn't work**

- No window, or it closes at once: make sure the whole archive is unpacked and update your graphics driver.
- Your antivirus removed or blocked a file: add the game folder to its exclusions and unpack the archive again.
- The game is slow: both main menus have a `Performance` graphics preset, and the 5 × 5 km map helps too.

**System requirements:** Windows 10 or 11 (64-bit), a DirectX 12 graphics card (a dedicated one is better), 8 GB of RAM and about 300 MB of free space.

### How to play

Select your blue Main Robot and build a Ground Factory. Order a Scout there and send it to a resource field: after it stays nearby for a moment, the field is yours. Build an Extractor on the field to earn money. Then build up your army, air force and navy. You win by destroying the enemy's Main Robot.

Units work like rock, paper, scissors: tanks beat APCs, APCs beat infantry, and infantry with grenades beats tanks. Fighters only hit aircraft, bombers hit ground targets, and mobile AA protects the ground from aircraft.

### Controls

Almost the same in both games.

| Keys | Action |
|---|---|
| `W A S D`, arrow keys, mouse at the screen edge, middle-button drag | move the camera (`Shift` is faster) |
| Mouse wheel, `Q` / `E` | zoom, rotate the camera |
| `Home` | show the Main Robot |
| Left click, left drag | select a unit or a group |
| Double click / `Ctrl+A` | all units of that type on screen / the whole army |
| `Ctrl+1`…`9`, then `1`…`9` | store a group and select it |
| Right click | move, attack a target, guard a friendly unit |
| `A`, then click | attack-move: fight everything on the way |
| `M` / `G` / `P`, then click | move / guard / patrol |
| `S` / `H` | stop / hold position |
| `Shift` + order | add a waypoint |
| `Esc` | cancel the current action or pause |
| `F1` | frame and performance statistics |
| `F2` | test panel: spawn any units, game speed, reveal the map, benchmark |
| `F3` | enemy AI on or off |
| `F8` | hide the whole UI (handy for screenshots and videos) |
| `F12` | save a screenshot |

### For developers

Both projects open in **Unity 6000.6.0f1** (URP). In Unity Hub click `Add` → `Add project from disk` and pick the `Claude Fable 5.2` or `GPT 6.2 Astra` folder. Then open the scene and press Play: `Assets/Scenes/Main.unity` for Fable, `Assets/Scenes/SampleScene.unity` for Astra. The scenes are almost empty on purpose: the map, models, textures and UI are created by code at startup. The `Library` folder is not in the repository; Unity rebuilds it the first time you open a project, which takes a few minutes.
