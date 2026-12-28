# C-Diez Music — независимый музыкальный клиент для Yandex Music на C# / WPF

![C-Diez Music — Music in C#](docs/brand/banner.webp)

**C-Diez Music** (читается «Си-Диез Music») — независимый музыкальный клиент для Yandex Music, написанный на
**C# / .NET 8 WPF**. Название обыгрывает C# как C Sharp → диез: **C** + **♯** = C#. Логотип — толстая
незамкнутая жёлтая окружность (буква «C») и крупный красный диез, перекрывающий её в центре и справа, —
продолжает тёплую жёлто-красную стилистику оригинала, но не повторяет его ноту. Подробнее —
[docs/brand/README.md](docs/brand/README.md).

Проект вырос из независимой реконструкции установленного **Yandex.Music 4.54.8517.0 (UWP, .NET Native)**:
восстановлены оболочка, основные страницы, плеер и сценарии прослушивания; исправлена
неработоспособность через системный прокси; встроен строгий privacy-firewall, который не даёт клиенту
обращаться к телеметрии, рекламе и отчётности оригинала. C-Diez Music — неофициальный клиент, не связанный
с Yandex и не одобренный Yandex.

**Версия 3.2.3 — автопрокрутка к текущему треку.** В **Settings → Playback** появился переключатель **Auto-scroll to the current track** (по умолчанию **ON**, хранится в `settings.json` → `AutoScrollToCurrentTrack`). Когда текущий трек меняется или список открывается заново, виртуализированный список (Playlist, Album, My Tracks, Downloads, Queue) прокручивается к подсвеченной строке — но только если этот трек есть в открытом списке. Выключенный переключатель сохраняет текущую позицию прокрутки; для старых `settings.json` без поля действует ON. Автопрокрутка не меняет очередь, `state.json` и не делает сетевых запросов. Скриншоты: `settings-autoscroll.webp` и `autoscroll-current.webp`.

**Версия 3.2.2 — иконки групповых действий и подсветка Shuffle.** Групповые кнопки экспорта и загрузки получили иконки: **Export** / **Export all** — дискета, **Download** / **Download all** — стрелка загрузки; **Play** / **Shuffle** / **Save** и раньше были с иконками. Все групповые Shuffle-кнопки (My Tracks, Playlist, Album, Artist, Downloads, Queue, My files, Home и Search) теперь подсвечиваются, пока у плеера включён флаг shuffle: акцентная рамка, мягкая акцентная заливка, акцентные иконка и текст. Подсветка синхронизирована с флагом `Player.IsShuffleOn` — включается после Shuffle, снимается после Play all / нового контекста и следует за переключателем в нижнем плеере; логика перемешивания и команды не менялись. Скриншоты: `shuffle-active.webp` и обновлённый `export-tracks.webp`.

**Версия 3.2.1 — значок дискеты для экспорта.** Кнопка экспорта в строке трека теперь показывает контурную дискету (`IconSave` в `Styles/Icons.xaml`) вместо стрелки вниз; действие, подсказка «Export track to folder…» и текстовые на тот момент кнопки **Export all** / **Export** в шапках не изменились (иконки на них добавились в v3.2.2). Скриншот `export-tracks.webp` переснят на v3.2.1.

**Версия 3.2.0 — массовое скачивание для offline.** Новый раздел сайдбара **Downloads**: полные треки хранятся в `%LocalAppData%\CDiezMusic\offline` (отдельно от evictable-кэша), регистрируются как локальный источник плеера и играют без сети. **Download all** в My Tracks, **Download** в Playlist и кнопка загрузки (иконка ↓ в строке) ставят треки в очередь; повторное нажатие на скачанный трек (✓) предлагает удалить offline-копию. Полные треки доступны только при входе в аккаунт с правом на полное воспроизведение; превью не сохраняются как offline (для превью/любой папки остаётся Export). Очередь последовательная, прогресс — тостами; итог `Offline: saved N, already M, failed K of T`. Занятое место и папка показаны на странице Downloads.

**Версия 3.1.0 — экспорт музыки в выбранную папку.** На каждой строке трека появилась кнопка
экспорта (в 3.1.0–3.2.0 — стрелка вниз, с 3.2.1 — значок дискеты); в шапке My Tracks — **Export all**, в шапке плейлиста — **Export**.
Приложение открывает выбор папки (последняя запоминается в `settings.json` → `ExportDirectory`),
затем копирует доступное аудио: полный трек, если аккаунт может его играть (вход/Plus), иначе
30-секундный превью — с честным уведомлением «preview». Файлы называются
`Artist - Title.ext` (недопустимые символы очищаются, расширение исходного потока сохраняется),
существующие файлы **не перезаписываются** — при совпадении добавляется ` (2)`, ` (3)`… Байты аудио
копируются без изменений; обложки/теги не встраиваются. Новых сетевых эндпоинтов нет — используется
тот же путь `download-info`/signed stream, что и для воспроизведения. Экспорт не добавляет файлы в
My files. Пакетная выгрузка последовательная, прогресс — тостами; без отмены.

**Версия 3.0.0 — C-Diez Music и проект CDiezMusic.** В название вернулось слово **Music** для
благозвучия: приложение — **C-Diez Music** / «Си-Диез Music» (слоган *Music in C#*), решение —
`CDiezMusic.sln`, проекты — `CDiezMusic.Core`, `CDiezMusic.Wpf`, `CDiezMusic.Core.Tests`, сборки —
`CDiezMusic.exe` / `CDiezMusic.dll`, пространства имён — `CDiezMusic.*`. Данные переезжают из
`%LocalAppData%\CDiez` (v2.x) в `%LocalAppData%\CDiezMusic`; если каталога `CDiez` нет — из
`%LocalAppData%\YandexMusicWpf`. Оба источника остаются нетронутыми, логи не копируются. Баннер,
title bar, Settings, Account, документация и пакеты обновлены; логотип-знак прежний.

**Проверка v3.0.0:** изолированная копия реальных данных `CDiez` мигрирована в `CDiezMusic` (5
элементов + 554 файла кэша, окно `LOUD BOYZ (feat. ЛАУД) — C-Diez Music`); title bar — «C-Diez Music»
+ `C#`, Settings — `Version 3.0.0`, `Music in C# · Си-Диез Music`, токен в
`%LocalAppData%\CDiezMusic\session.dat`. Single-file 3.0.0 прошёл ту же миграцию. Сборка — 0 warnings /
0 errors; тесты — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live). Подробности — в
[VERIFICATION.md](docs/VERIFICATION.md).

**Версия 2.1.1 — тексты следуют за фактическим режимом синхронизации.** На My Tracks зелёный баннер
«Local favorites · stored only on this computer · never uploaded or synced to Yandex» теперь
показывается **только при выключенном** sync. При включённом «Server library & playlist sync» и
входе вместо него — жёлтый баннер с иконкой обновления «Server sync is ON · favorites, saved playlists
and your own playlists are synced with Yandex», а счётчик показывает `· synced with Yandex` вместо
`· stored locally`. Тексты обновляются **сразу при переключении** настроек, без перезапуска. Также
синхронизированы с фактическим режимом: счётчики My Albums/Artists, пустое состояние My Tracks,
карточка в Account («Local favorites stay local» → «Favorites are synced with Yandex»), подписи
Storage & cache и список «Good to know» в Settings.

**Версия 2.1.0 — редактирование своих плейлистов в opt-in синхронизации.** При включённом
«Server library & playlist sync» My Music → Playlists позволяет **создать** плейлист (private по
умолчанию или public), **переименовать**, **удалить**, **добавить трек** через «+» в строке и
**убрать трек** через «−» в своём плейлисте. Всё идёт server-first через
`/users/{uid}/playlists/{create|kind/name|kind/delete|kind/change}` со свежей `revision` и одним
повтором при HTTP 412; без включённой синхронизации редактирование скрыто. Лайки/сохранённые
плейлисты синхронизируются как раньше. Подробности и проверка — ниже и в
[VERIFICATION.md](docs/VERIFICATION.md).

**Версия 2.0.1** уточняет логотип: буквой «C» стала сама **незамкнутая внешняя жёлтая окружность**,
сделанная толще (штрих 62 вместо 44); её концы в центре и справа перекрывает крупный **красный диез
«#»**. Тёмный диск и отдельная кремовая «C» убраны, фон прозрачный. Обновлены `logo.svg`, `logo.png`,
`app.ico`, баннер и скриншоты.

**Версия 2.0.0 — ребрендинг.** Приложение, решение и проекты переименованы: `CDiezMusic.sln`,
`CDiezMusic.Core`, `CDiezMusic.Wpf`, `CDiezMusic.Core.Tests`, исполняемый файл `CDiezMusic.exe`; данные из
`%LocalAppData%\YandexMusicWpf` при первом запуске **однократно и без удаления** копируются в
`%LocalAppData%\CDiezMusic` (сессия, библиотека, настройки, `state.json`, кэш). Подробности — в разделе
[«Ребрендинг v2.0.0»](#ребрендинг-v200-c-diez--си-диез) и [VERIFICATION.md](docs/VERIFICATION.md).

**Версия 1.6.0** настраивает автовоспроизведение по клику, как в оригинале: **одиночный левый клик
по строке композиции** (обложке, названию, номеру, пустому месту) сразу запускает её. Повторный клик
или двойной клик по играющей строке не ставит паузу — пауза остаётся на кнопке плеера и `Space`.
Кнопки лайка и перехода к артисту работают отдельно и трек не запускают.

**Версия 1.5.0** убрала плашку «DATA MINIMISED» из нижней части сайдбара (принципы минимизации
остаются в Privacy dashboard и документации) и исправляет выбор трека после восстановления сессии:
перезагрузка My Tracks при синхронизации/лайке больше не ломает виртуализированный список
(`ArgumentOutOfRangeException` в `CompositeCollectionView`), а восстановление последнего трека не
конкурирует с новым выбором. Проверка — ниже.

**Версия 1.4.0** добавила сохранение позиции/размера окна и ускорение больших списков композиций:
окно восстанавливается в последнем нормальном положении или развёрнутым (с проверкой границ текущего
экрана), а **My Tracks, плейлист, альбом и очередь** теперь рисуются через виртуализированный
`ListView` — как `ListView`-списки треков в оригинале. На 431 треке время до первого кадра упало с
~5,97 с до ~0,42–0,57 с; подробности и замеры — ниже.

**Версия 1.3.0** добавила восстановление последней сессии: приложение запоминает последнюю открытую
вкладку и место последнего воспроизведения — очередь, текущий трек, позицию, shuffle/repeat и контекст —
и при следующем запуске возвращает их. Плеер восстанавливается **на паузе** с той же позиции, без
автозапуска и без сетевых запросов для восстановления (аудио берётся из локального кэша).

**Версия 1.2.0** добавила три явных opt-in переключателя: серверную синхронизацию избранного и
плейлистов, персональные рекомендации и компактную отчётность о прослушивании для рекомендаций. Все они
**выключены по умолчанию**; без явного согласия действует прежний строгий режим. В 1.2.0 исправлена
персонализация главной: персональные плейлисты из `generatedPlaylists` (`Плейлист дня`, `Премьера`,
`Дежавю`, `Мой 2026`) теперь отображаются в блоке **Made for you**, а заголовки персональных подборок
треков/альбомов и rich-text заголовки разбираются без потерь.

> Это неофициальный third-party клиент. Он не связан с Yandex и не одобрен Yandex. «Yandex Music» —
> товарный знак Yandex LLC. Используется неофициальный HTTP API; он может измениться.

## Скриншоты

> `home-dark.webp` и `settings-optional-features.webp` обновлены в **v2.0.1**; `playlists-sync.webp`,
> `playlist-edit.webp`, `playlist-rename.webp` добавлены в **v2.1.0**; `my-tracks-virtualized.webp`
> переснят в **v2.1.1** (sync OFF), `my-tracks-synced.webp` добавлен (sync ON, изолированная копия
> сессии; без записи в аккаунт). C-Diez Music, обновлённый логотип и title bar,
> сайдбар без плашки «DATA MINIMISED».
> Остальные скриншоты сняты до ребрендинга v2.0.0
> и показывают прежнее имя/логотип (и удалённую плашку); актуальный бренд — баннер выше,
> [docs/brand/README.md](docs/brand/README.md) и новые скриншоты.
>
> **v3.0.0:** скриншоты в таблицах сняты до переименования и показывают в title bar прежнее «C-Diez»;
> новый заголовок «C-Diez Music» — в [my-tracks-migrated.webp](docs/screenshots/my-tracks-migrated.webp)
> и в собранном приложении. `export-tracks.webp` добавлен в v3.1.0 и переснят в v3.2.1 и v3.2.2
> (иконки на групповых Export all/Download all и дискета в строках); `shuffle-active.webp` добавлен в
> v3.2.2 — активная подсветка Shuffle на My Tracks; `settings-autoscroll.webp` и
> `autoscroll-current.webp` добавлены в v3.2.3 (опция Playback и автопрокрутка плейлиста).

| Главная (тёмная тема) | Privacy & network |
|---|---|
| ![Главная](docs/screenshots/home-dark.webp) | ![Privacy](docs/screenshots/privacy.webp) |

| Home: «Made for you» (opt-in) | Now Playing + «More like this» (opt-in) |
|---|---|
| ![Personalized Home](docs/screenshots/home-personalized.webp) | ![Now Playing](docs/screenshots/now-playing-similar.webp) |

| Optional server features | Настройки прокси |
|---|---|
| ![Optional server features](docs/screenshots/settings-optional-features.webp) | ![Настройки](docs/screenshots/settings-dark.webp) |

| Playlists: sync и создание | Свой плейлист: Rename/Delete, «+»/«−» |
|---|---|
| ![Playlists sync](docs/screenshots/playlists-sync.webp) | ![Playlist editing](docs/screenshots/playlist-edit.webp) |

| My Tracks: sync OFF — локально | My Tracks: sync ON — синхронизировано |
|---|---|
| ![My Tracks local](docs/screenshots/my-tracks-virtualized.webp) | ![My Tracks synced](docs/screenshots/my-tracks-synced.webp) |

Дополнительно: [светлая тема](docs/screenshots/home-light.webp), [поиск](docs/screenshots/search-all.webp),
[альбом](docs/screenshots/album-detail.webp), [Stations](docs/screenshots/stations.webp),
[подкасты](docs/screenshots/podcasts.webp), [профиль](docs/screenshots/account.webp),
[My files](docs/screenshots/my-files.webp), [Now Playing без рекомендаций](docs/screenshots/now-playing.webp),
[настройки прокси](docs/screenshots/settings-dark.webp),
[My Tracks: 431 трек на виртуализированном списке](docs/screenshots/my-tracks-virtualized.webp),
[плейлист на 465 треков](docs/screenshots/playlist-465.webp),
[переименование плейлиста](docs/screenshots/playlist-rename.webp).

## Быстрый запуск

Требования для framework-dependent сборки: Windows 10/11 x64, .NET 8 Desktop Runtime (на машине
разработки установлен .NET 8.0.30 + SDK 11). Для **self-contained single-file** версии установленный
.NET не нужен. Внешние NuGet-пакеты не используются.

```powershell
# рекомендуемый способ — не запускает unsigned exe напрямую, поэтому SmartScreen не мешает
.\dist\CDiezMusic\Run-CDiezMusic.cmd

# self-contained single-file: один EXE, установленный .NET Runtime не требуется
.\dist\CDiezMusic-singlefile\CDiezMusic.exe

# либо из исходников
dotnet run --project .\src\CDiezMusic.Wpf\CDiezMusic.Wpf.csproj -c Release

# сборка и тесты
.\scripts\build.ps1
.\scripts\test.ps1
```

Готовый framework-dependent пакет лежит в [dist/CDiezMusic](dist/CDiezMusic). `CDiezMusic.exe`
там тоже есть, но он не подписан: при запуске двойным кликом Windows может показать предупреждение
«Не удаётся проверить издателя». `Run-CDiezMusic.cmd` запускает тот же билд через `dotnet` и этого
предупреждения не вызывает.

### Публикация single-file, self-contained

Публикация настроена в Visual Studio publish profile
[SingleFile-win-x64.pubxml](src/CDiezMusic.Wpf/Properties/PublishProfiles/SingleFile-win-x64.pubxml) и
в скрипте [publish-singlefile.ps1](scripts/publish-singlefile.ps1). Проще всего:

```powershell
# обёртка для систем с Restricted execution policy (не меняет политику системы)
.\scripts\Publish-SingleFile.cmd

# либо напрямую PowerShell, если разрешено выполнение скриптов
.\scripts\publish-singlefile.ps1

# из Visual Studio: правый клик по CDiezMusic.Wpf -> Publish -> SingleFile-win-x64
```

Что делает профиль:

- `SelfContained=true`, `RuntimeIdentifier=win-x64`, `PublishSingleFile=true` — в один EXE входит
  .NET 8 runtime, WPF и все зависимости; **установленный .NET 8 Desktop Runtime не требуется**;
- `IncludeNativeLibrariesForSelfExtract=true` — нативные WPF-библиотеки (`wpfgfx`, `PresentationNative`,
  `D3DCompiler`, `PenImc`, `vcruntime`) тоже упаковываются в EXE; при первом запуске они извлекаются в
  `%TEMP%\.net\CDiezMusic\<hash>` (это штатное поведение single-file WPF) и переиспользуются;
- `EnableCompressionInSingleFile=true` — EXE весит ~63 МБ вместо ~150 МБ; распаковка добавляет немного
  времени к старту и памяти;
- `PublishTrimmed=false` — WPF не поддерживает trimming, поэтому не включён;
- `DebugType=embedded` в WPF и Core — отдельных PDB рядом нет; в папке публикации остаётся
  **ровно один файл** `CDiezMusic.exe`.

Результат публикации на этой машине: `dist\CDiezMusic-singlefile\CDiezMusic.exe` — **66 639 493
байт (~63.6 МБ)**, в папке больше ничего нет. Архив
[CDiezMusic-singlefile-3.2.3-win-x64.zip](dist/CDiezMusic-singlefile-3.2.3-win-x64.zip)
содержит только этот EXE (~58 МБ). Запуск:

```powershell
.\dist\CDiezMusic-singlefile\CDiezMusic.exe
.\scripts\Run-SingleFile.cmd     # рекомендуемый запуск: start/CreateProcess без удержания консоли
```

Проверка: single-file EXE запускался с `DOTNET_ROOT`, указывающим на несуществующий каталог, и отдельным
`YM_DATA_DIR`; окно WPF появилось, Home загрузился (30 кэшированных обложек), нативные WPF DLL
загрузились из `%TEMP%\.net\CDiezMusic\…`, процесс отвечал и закрылся штатно. Framework-dependent
пакет и single-file остаются двумя вариантами поставки; оба имеют одну и ту же версию 3.2.3.
Для локального запуска используйте `Run-SingleFile.cmd`: он стартует EXE напрямую через `start`
(CreateProcess, без ShellExecute-пути SmartScreen и без удержания консоли). Обычный двойной клик по EXE
из локальной папки также должен работать, если на файле нет MOTW. `scripts\run.ps1 -SingleFile` —
альтернатива для тех, у кого разрешено выполнение `.ps1`.

> Single-file EXE **не подписан**. SmartScreen зависит от MOTW/репутации, а не от формата публикации:
> локально собранный файл из `dist` предупреждений не даёт, а скачанная/переданная копия может получить
> предупреждение до накопления репутации. Для личного запуска без MOTW ничего подписывать не нужно;
> для распространения — см. раздел о подписи/SmartScreen в ответах или [SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation).

Приложение стартует **анонимно**: живая лента, чарт, поиск, альбомы, артисты, плейлисты, подкасты и
30-секундные превью работают без входа. Вход в Яндекс-аккаунт опционален.

## Что реализовано

- **Оболочка как в оригинале**: тёмная тема по умолчанию, кастомный title bar с логотипом, боковая
  навигация (Home, Stations, Podcasts and books, My Music: Tracks / Albums / Artists / Playlists /
  My files, Settings, аккаунт), верхний поиск, нижний плеер. Токены дизайна и геометрия иконок взяты из
  декомпилированных XBF и `resources.pri` оригинала (см. [ui-spec.md](reverse-engineering/ui/ui-spec.md)).
  Светлая тема переключается на лету. Разворачивание учитывает рабочую область монитора и **не
  перекрывает панель задач**: для borderless-окна обрабатывается `WM_GETMINMAXINFO`, поэтому максимум
  ограничивается `rcWork` активного монитора (см. ниже).
- **Главная**: общая анонимная лента `/feed`, чарт `/landing3/chart`, альбомный чарт `/chart/albums`,
  обложки, hero-блок, полки «New releases», «Chart albums» и списки треков. Персональная лента —
  только при включённой опции «Personalized recommendations» (см. ниже); по умолчанию даже после входа
  используется общая лента. При включённых рекомендациях на главной появляются **Made for you**
  (персональные `generatedPlaylists`: «Плейлист дня», «Премьера», «Дежавю», «Мой 2026»), персональные
  заголовки подборок (например, «Электроника: новые поступления», «Нравится танцевальная музыка?
  А это слышали?»), бейдж **FOR YOU**, а карточки открываются в полноценный плейлист с треками.
- **Поиск**: вкладки All / Tracks / Albums / Artists / Playlists / Podcasts; живые запросы
  `/search?type=…`; карточки, строки треков, пустые/ошибочные состояния.
- **Детальные страницы**: альбом (`/albums/{id}/with-tracks`), артист (`/artists/{id}/brief-info`),
  плейлист/чарт (`/playlist/{uuid}`); обложки, метаданные, треклист, play/shuffle, сохранение в My Music.
- **Плеер**: 30-секундные превью для анонимного режима; полный трек — при наличии действующего токена и
  права доступа (проверено на существующей сессии владельца; OAuth Device Flow до получения нового токена
  не доводился). Очередь, следующий/
  предыдущий, shuffle, repeat off/all/one, seek, громкость/mute, автопереход, Now Playing, страница
  очереди. Shuffle-кнопки групповых действий подсвечиваются, пока включён флаг shuffle у плеера
  (`IsShuffleOn`). Открытые списки треков могут автоматически следовать за текущим треком
  (Settings → Playback → Auto-scroll to the current track). Аудио скачивается через тот же proxy/allowlist в локальный кэш и проигрывается с диска;
  подписанные URL не логируются и не сохраняются. Последняя очередь, трек, позиция и shuffle/repeat
  восстанавливаются после перезапуска на паузе (см. раздел ниже).
- **My Music**: по умолчанию локальные избранные треки, сохранённые альбомы, артисты и плейлисты в
  `%LocalAppData%\CDiezMusic\library.json` — без синхронизации. При включённой опции «Server library &
  playlist sync» набор отражается с аккаунтом Яндекса, а собственные плейлисты аккаунта показываются в
  разделе «Your playlists on Yandex» (только чтение).
- **My files**: добавление локальных аудиофайлов, проигрывание с диска, очистка локального списка без
  удаления файлов. Проверено на тестовом WAV.
- **Stations**: локальные тематические миксы, которые собираются по запросу из анонимного поиска и
  перемешиваются. Официальные Rotor-сессии и stream-feedback не вызываются (осознанное решение).
- **Podcasts and books**: каталог `/non-music/catalogue` (плейлисты, подкасты, аудиокниги).
- **Профиль**: OAuth Device Flow (код на `ya.ru/device`), отмена, копирование кода, fallback по
  существующему токену, выход. Токен хранится через DPAPI (`session.dat`), не пишется в логи.
- **Настройки**: системный прокси / Direct / Custom, проверка соединения, светлая/тёмная/системная тема,
  кэш аудио и обложек, открытие папки данных, Privacy dashboard, а также блок **Optional server features**
  с тремя явными opt-in переключателями (все выключены по умолчанию).
- **Privacy & network**: локальный журнал исходящих запросов (только время, метод, хост, путь, статус,
  длительность), счётчики, allowlist хостов, динамический список «что никогда не отправляется» и
  «opt-in exceptions», проверка соединения.

Скриншоты и подробный чек-лист проверки — в [docs/VERIFICATION.md](docs/VERIFICATION.md).

## Восстановление последней вкладки и места воспроизведения (v1.3.0)

В оригинале плеер умеет возвращать последнюю очередь и позицию: в строках приложения есть
`Restore playback queue. Keeping current. Queue context: {0}`, `PlayNextTrack(..., LastPlayingPosition, ...)`,
`PlayTrackWithPosition`, а сохраняемое состояние плеера включает `PlayingEntityId`, `PlayingEntityType`,
`PlayingEntityDisplayName`, `PlayMode`, `ShuffleTracks`, `SubContext` (см.
[docs/REVERSE-ENGINEERING.md](docs/REVERSE-ENGINEERING.md), §4.5). Реконструкция воспроизводит это
поведение в WPF-клиенте.

Что запоминается в `state.json` (локально, `%LocalAppData%\CDiezMusic\state.json` или `YM_DATA_DIR`;
атомарная запись, секретов внутри нет):

- **Последняя вкладка** — `home`, `stations`, `podcasts`, `tracks`, `albums`, `artists`, `playlists`,
  `files`, `settings` или `account`. При следующем запуске открывается именно она; вкладка в сайдбаре
  остаётся выделенной. Если последней была вторичная страница (альбом, плейлист, артист, Now Playing,
  Queue, Privacy), восстанавливается её родительская вкладка — так сохраняется ожидаемый раздел, а не
  устаревшая ссылка на конкретный объект.
- **Очередь и текущий трек** — все треки очереди (метаданные, без подписанных URL и токенов), индекс
  текущего трека, контекст очереди (`Yandex Music Chart`, название плейлиста и т.п.).
- **Порядок и режимы** — shuffle on/off, перемешанный порядок и позиция в нём, repeat off/all/one.
- **Место воспроизведения** — позиция в секундах и длительность. Сохраняется при смене трека/очереди,
  паузе/возобновлении, переключении shuffle/repeat, автопереходе, раз в ~10 секунд во время игры и при
  закрытии окна.

Как восстанавливается:

- при старте сначала показывается последняя вкладка, затем в фоне поднимается последняя сессия;
- трек открывается из **локального аудио-кэша без сети**, на паузе, с сохранённой позицией; кнопка Play
  продолжает с этого места, а не с нуля. Если трек был уже дослушан до конца, Play начнёт его сначала;
- автозапуска при старте нет. Если кэш-файл отсутствует или повреждён, плеер остаётся пустым, а
  сохранённый снимок не затирается — следующая попытка возможна при следующем запуске (или после
  появления кэша);
- локальные файлы из My files тоже восстанавливаются: сопоставление `local:`-id с путём строится по
  локальной библиотеке, сам файл читается с диска; ничего не загружается в сеть;
- повреждённый или отсутствующий `state.json` безопасно сбрасывается к Home и пустому плееру.

Экран после перезапуска: восстановленная вкладка **Playlists** и трек на паузе с позиции 0:03.

![Восстановление последней вкладки и позиции](docs/screenshots/session-restore.webp)

Ограничения: восстанавливаются только вкладки сайдбара, а не глубокая навигация/поисковый запрос;
очередь радио-станций и история прослушиваний не сохраняются; состояние относится к последнему
устройству/каталогу данных, облачной синхронизации этого снимка нет.

## Окно и большие списки композиций (v1.4.0)

### Позиция, размер и развёрнутость окна

Геометрия хранится в том же `state.json` (`WindowPlacement`: `Left`, `Top`, `Width`, `Height` в
device-independent pixels, `HasBounds`, `IsMaximized`):

- сохраняется при перемещении/изменении размера (debounce ~450 мс), при сворачивании/разворачивании и
  синхронно при закрытии; для развёрнутого/свёрнутого окна записываются нормальные (`RestoreBounds`), а
  развёрнутость — отдельным флагом;
- при старте окно получает сохранённые координаты **до первого показа**: нормальное окно возвращается
  ровно туда же, развёрнутое — открывается развёрнутым, а после «восстановить» возвращается к своим
  нормальным границам;
- координаты проверяются по текущей рабочей области и виртуальному экрану: на одном мониторе окно
  вписывается в `WorkArea` (не уезжает под панель задач и не теряется за краем), на нескольких —
  остаётся видимая полоса/заголовок; окно с исчезнувшего монитора переносится в видимую область;
- первый запуск без `state.json` сохраняет прежнее поведение: окно центрируется и ограничивается
  рабочей областью;
- изменения подхватываемого размера окна не меняют сохранённые нормальные границы; `state.json` не
  содержит токенов и существует только локально.

Проверено на изолированном `YM_DATA_DIR` (125% DPI, экран 1920×1080, рабочая область 1536×824 DIP):

| Сценарий | Результат |
|---|---|
| Сохранено `Left=100, Top=60, Width=1300, Height=750` | после запуска окно ровно `100,60,1300,750` (1625×938 физ. px) |
| Развернуть, закрыть, запустить снова | окно стартует развёрнутым (`0,0,1536,824`), в `state.json` сохранены нормальные границы и `IsMaximized=true` |
| «Восстановить» окно после этого запуска | возврат к `100,60,1300,750`; после закрытия `IsMaximized=false` |
| Сохранено вне экрана: `Left=5000, Top=5000, Width=1200, Height=700` | окно поднято в рабочую область: `336,124,1200,700` |

Ограничение: запоминается одна геометрия (не отдельная позиция для каждого монитора); на
многомониторной конфигурации проверяется только попадание в виртуальный экран, а не `WorkArea`
конкретного монитора. В оригинале UWP-приложение управляет окном через `ApplicationView` /
`PreferredLaunchViewSize`; явный алгоритм сохранения в строках не подтверждён, поэтому это наша
реализация того же ожидаемого поведения.

### Виртуализация больших списков треков

В оригинале списки треков — это UWP `ListView` (`StickyHeaderListView` в `PlaylistDetailsPage` и
`ArtistTracksPage` с `ItemsSource="{Binding CurrentTracks}"`, `TrackTemplateSelector`): UWP виртуализирует
элементы и переиспользует контейнеры, а строки создаются по мере показа. В реконструкции раньше
использовался `ScrollViewer → StackPanel → ItemsControl`: при 431 треке WPF создавал **все** `TrackRow`
одновременно, и открытие My Tracks занимало секунды.

Сделано по образцу оригинала: `Controls/VirtualizingTrackList` — `ListView` с
`VirtualizingStackPanel`, `IsVirtualizing=True`, `VirtualizationMode=Recycling`, `CacheLength=1,1 Page`,
пиксельным скроллом и заголовком-первым элементом (герой прокручивается вместе со списком, как в
`ListView`). Строка остаётся прежним `TrackRow`; сохранены клик по строке, лайк, переход к артисту,
подсветка текущего трека, контекстное меню очереди. Переведены:

- **My Tracks** (431 трек);
- **Playlist** (465 треков в тесте);
- **Album**;
- **Queue** (431 трек в тесте).

Не переведены (небольшие/иные списки): Home-полки, Search (до 20 треков), ArtistView (популярные треки
+ блоки альбомов/похожих артистов), My files; для них осталось прежнее поведение. Асинхронная
подгрузка данных не понадобилась: API всё равно отдаёт весь плейлист, а создание 431 `TrackItemViewModel`
занимает 3–5 мс — узкое место было в создании 431 визуальной строки, которое устраняет UI-виртуализация.
Она же сохраняет полную очередь для «Play all»/shuffle и не ломает `state.json`-восстановление.

Замеры (тот же изолированный каталог, 125% DPI; время с момента навигации до `Dispatcher` idle после
первого layout, т.е. без учёта UI Automation):

| Сценарий | Было (ScrollViewer+ItemsControl) | Стало (ListView-виртуализация) |
|---|---|---|
| My Tracks, 431 трек, первый кадр `nav-idle:tracks` | **5 968.3 мс** | **418.9 мс / 569.2 мс** (два прогона; ускорение ~10–14×) |
| Создание 431 VM (`my-tracks:reload`) | — | 3–5 мс |
| UIA-дерево 431 трека (для сравнения) | 361 993 символа, чтение 15.2 с | 23 230 символов, чтение ~1.55 с |
| 465-трековый публичный плейлист | не замерялось отдельно | сеть ~850 мс; `playlist:apply` 85.4 мс; `page-load` 969.3 мс; `page-idle` 1 134.5 мс |
| Queue на 431 трек | — | UIA-дерево ~24 193 символа; видны и созданы только строки в viewport |

UI Automation видит только реально созданные строки (в кадре — около 8–9 треков; после прокрутки
появляются следующие), поэтому его дерево и время чтения резко уменьшились. Проверено: прокрутка
My Tracks до нижних треков, клик по строке запускает трек, кнопка Play/Pause и лайк работают; открытие
465-трекового плейлиста и 431-трековой очереди, возврат назад, `Play all`/`Shuffle`. 

Для повторяемых замеров есть opt-in диагностика: `YM_PERF_LOG=1` пишет только метки/миллисекунды в
`perf.log` в каталоге данных (без названий, токенов и URL); по умолчанию всё выключено. 

Скриншоты: [My Tracks, 431 трек](docs/screenshots/my-tracks-virtualized.webp),
[плейлист на 465 треков](docs/screenshots/playlist-465.webp).

Ограничения: виртуализация включена только в перечисленных видах; заголовок прокручивается вместе со
списком и не «прилипает» (sticky-заголовок оригинала не воспроизводился); доступность через UI
Automation ограничена видимыми строками (стандартное поведение виртуализированного списка); API
по-прежнему загружает весь плейлист целиком, без постраничной сети.

## Исправление v1.5.0: выбор трека после восстановления и плашка в меню

### Плашка «DATA MINIMISED» в сайдбаре

Информационный блок с заголовком **DATA MINIMISED** и текстом «No analytics, no device fingerprint,
no ads…» полностью убран из нижней части бокового меню (`MainWindow.xaml`). Остались только разделы
My Music, Settings и аккаунт. Сами принципы никуда не делись: они по-прежнему описаны в Privacy
dashboard, [README](README.md) и [VERIFICATION.md](docs/VERIFICATION.md); изменилось только
дублирующее оформление в меню.

### Почему после восстановления выбор другого трека не срабатывал

В журнале ошибок владельца (`%LocalAppData%\CDiezMusic\logs\error.log`) при запуске v1.4.0 было
три `System.ArgumentOutOfRangeException` из
`MS.Internal.Data.CompositeCollectionView.GetItemAt` → `VirtualizingStackPanel.MeasureOverrideImpl`
(19:24:33). Это происходило, когда открыт My Tracks и библиотека перезагружается
(`Library.Changed`: серверная синхронизация при старте или like/unlike) — `Tracks.Clear()` + заполнение
431 элемента перестраивали `CompositeCollection`/`CollectionContainer` «на лету», виртуализированный
`ListView` оказывался с рассогласованными индексами. После такого сбоя строки списка могли работать
со старым DataContext: выбор другой композиции фактически не запускал её (плеер оставался на
восстановленном треке), а `state.json` сохранял прежний индекс.

Что изменено:

1. `VirtualizingTrackList` больше не использует `CompositeCollection`. Контрол ведёт собственный
   `ObservableCollection<object>` (заголовок + треки); `Reset` (Clear+Add при reload) объединяется в
   один отложенный Reset, одиночные Add/Remove/Move/Replace зеркалируются в owned-коллекцию.
   `CompositeCollectionView` с его небезопасными индексами полностью исключён.
2. `AudioPlayerService` сериализует загрузки через `SemaphoreSlim` + версию операции: позднее
   восстановление из кэша и его `MediaOpened` не могут завершиться поверх нового `PlayQueue`/`Play all`.
   При новом выборе restore отменяется до начала новой загрузки.
3. `MyTracksViewModel.Reload()` при `Library.Changed` обновляет список одним Reset без падения;
   выбор трека/Play all сохраняет новый индекс/контекст в `state.json`.

Проверено на изолированной копии реальных `library.json`/`state.json`/аудио-кэша (431 трек, сохранённый
индекс 31 — «Баю-баюшки-баю (2024 Remastered)»):

- после запуска плеер на паузе `0:02 / 1:31`; **Play** продолжает с `0:05 / 1:31`, а не с нуля;
- **Play all** переключает на `Parallax` (`0:02 / 0:30`, очередь «My Music — Tracks (431)»);
- реальный клик по другой строке после восстановления запускает именно её (`Bone`/`MR Shady Tape`);
  быстрый клик через ~1.5 с после появления окна — тоже выбранный трек;
- like/unlike при открытом My Tracks перезагружает список (431 → 430) во время воспроизведения,
  `error.log` не создаётся; после reload клик по строке запускает новый трек;
- `state.json` после выбора: `Index=0`, `Title=Parallax`, `Order=[0,1,2,…]`, `Context="My Music — Tracks"`.

Старые записи `error.log` (до исправления) остаются в каталоге данных; новых исключений после v1.5.0
нет. Тесты: **37 passed, 0 failed, 0 skipped** (28 offline + 9 live); сборка — 0 warnings / 0 errors.

## Переименование v3.0.0: C-Diez Music / CDiezMusic

В v3.0.0 в название возвращено слово **Music** для благозвучия: приложение — **C-Diez Music**
(кириллицей «Си-Диез Music»), слоган *Music in C#*. Логотип-знак не изменился; обновлены wordmark в
баннере, подписи и title bar.

| Было (v2.x) | Стало (v3.0.0) |
|---|---|
| `CDiez.sln` | `CDiezMusic.sln` |
| `src\CDiez.Core\CDiez.Core.csproj` | `src\CDiezMusic.Core\CDiezMusic.Core.csproj` |
| `src\CDiez.Wpf\CDiez.Wpf.csproj` | `src\CDiezMusic.Wpf\CDiezMusic.Wpf.csproj` |
| `tests\CDiez.Core.Tests\CDiez.Core.Tests.csproj` | `tests\CDiezMusic.Core.Tests\CDiezMusic.Core.Tests.csproj` |
| `CDiez.exe`, `CDiez.dll` | `CDiezMusic.exe`, `CDiezMusic.dll` |
| пространства имён `CDiez.*` | `CDiezMusic.*` |
| данные `%LocalAppData%\CDiez` | `%LocalAppData%\CDiezMusic` |
| title bar/окно «C-Diez» | «C-Diez Music» |
| `User-Agent` / OAuth `device_name`: `CDiez/2.0` / `CDiez` | `CDiezMusic/3.0` / `CDiezMusic` |
| архивы `CDiez-3.0.0-win-x64.zip`, `CDiez-singlefile-3.0.0-win-x64.zip` | `CDiezMusic-3.2.3-win-x64.zip`, `CDiezMusic-singlefile-3.2.3-win-x64.zip` |

**Данные.** При первом запуске создаётся `%LocalAppData%\CDiezMusic`. Источник — `%LocalAppData%\CDiez`
(v2.x), а если его нет — `%LocalAppData%\YandexMusicWpf`. Копируются `settings.json`, `library.json`,
`session.dat`, `state.json` и `cache`; логи не копируются, оба старых каталога **не изменяются и не
удаляются**. Если новый каталог уже существует и непуст — миграция пропускается (без объединения).
`YM_DATA_DIR` отключает миграцию; `YM_LEGACY_DATA_DIR` + `YM_DATA_DIR` задают источник/цель для теста.
DPAPI-сессия и AES-fallback совместимы; `User-Agent`/`device_name` меняются только для новых запросов
и новых входов. 

## Ребрендинг v2.0.0: C-Diez / Си-Диез (история)

**Название.** C-Diez (кириллицей «Си-Диез») — C# читается как C Sharp, «диез» и есть sharp; C + ♯ =
C#. Слоган — *Music in C#*. Название не использует Yandex как имя приложения и не выдаёт клиент за
официальный.

**Логотип (v2.0.1).** Толстая **незамкнутая жёлтая окружность** `#FFCC00` — это буква «C»; она
разомкнута справа (штрих 62 вместо прежних 44). Крупный **красный диез** `#FF3B30` расположен в
центре и справа: его высокие вертикальные и наклонные штрихи перекрывают разомкнутые концы «C» и
выходят за правую границу. Тёмный диск и отдельная кремовая «C» убраны; фон прозрачный. Тёплый
красно-жёлтый дуэт перекликается с оригинальной нотой, но знак другой — это именно диез.
Исходник — [docs/brand/logo.svg](docs/brand/logo.svg),
растры — [logo-512.png](docs/brand/logo-512.png), баннер — [banner.webp](docs/brand/banner.webp);
в приложении обновлены `Assets/logo.png` (title bar 24 px, Settings 42 px) и `Assets/app.ico`
(16–256 px). Подробности и палитра — [docs/brand/README.md](docs/brand/README.md).

**Что переименовано:**

| Было | Стало |
|---|---|
| `YandexMusic.sln` | `CDiez.sln` |
| `src\YandexMusic.Core\YandexMusic.Core.csproj` | `src\CDiez.Core\CDiez.Core.csproj` |
| `src\YandexMusic.Wpf\YandexMusic.Wpf.csproj` | `src\CDiez.Wpf\CDiez.Wpf.csproj` |
| `tests\YandexMusic.Core.Tests\YandexMusic.Core.Tests.csproj` | `tests\CDiez.Core.Tests\CDiez.Core.Tests.csproj` |
| сборка/EXE `YandexMusic.exe`, `YandexMusic.dll` | `CDiez.exe`, `CDiez.dll` |
| пространства имён `YandexMusic.Core` / `YandexMusic.Wpf` / `YandexMusic.Core.Tests` | `CDiez.Core` / `CDiez.Wpf` / `CDiez.Core.Tests` |
| данные `%LocalAppData%\YandexMusicWpf` | `%LocalAppData%\CDiez` |
| архивы `YandexMusic-Wpf-...zip` | `CDiez-2.0.0-win-x64.zip`, `CDiez-singlefile-2.0.0-win-x64.zip` |
| title bar «Yandex Music» + WPF, окно `... — Yandex Music` | «C-Diez» + бейдж `C#`, окно `... — C-Diez` / `C-Diez — Music in C#` |

Пользовательские данные переносятся автоматически при первом запуске: `settings.json`, `library.json`,
`session.dat` (DPAPI-токен), `state.json` и `cache` копируются из `%LocalAppData%\YandexMusicWpf` в
`%LocalAppData%\CDiez`. Копия одноразовая, в новую папку, **старая папка не удаляется**; `logs` не
копируются. Если включён `YM_DATA_DIR` (изолированный/portable-запуск), миграция не выполняется; для
теста можно задать `YM_LEGACY_DATA_DIR=<старый каталог>` вместе с `YM_DATA_DIR=<новый>`. Формат
`session.dat` и DPAPI-энтропия сохранены, поэтому существующая сессия и библиотека продолжают
работать; в v2.0.0 `User-Agent` и OAuth `device_name` стали `CDiez/2.0` и `CDiez` (для новых входов).

Интеграция с сервисом осталась прежней: API-хосты и класс `YandexMusicClient`, путь `X-Yandex-Music-*`,
название контентного чарта «Yandex Music Chart» и упоминания сервиса в UI — это интеграция/контент
Yandex Music, а не имя приложения. C-Diez Music — независимый клиент, не связанный с Yandex.

**Проверка v2.0.1:** миграция проверена на изолированной копии реальных данных (431 трек, сессия,
`state.json`, аудио-кэш): при первом запуске в новом каталоге появились `settings.json`,
`library.json`, `session.dat`, `state.json` и 544 файла кэша; окно открылось с заголовком
`Баю-баюшки-баю (2024 Remastered) — C-Diez Music`, сессия и восстановленная очередь сохранились; в title
bar — новый логотип, **C-Diez Music** и бейдж **C#**; Settings показывает `C-Diez Music`, `Version 2.0.1`,
`Music in C# · Си-Диез`. Старый каталог не изменялся. Тесты: **37 passed, 0 failed, 0 skipped**
(28 offline + 9 live); сборка — 0 warnings / 0 errors.

## Иконки групповых действий и подсветка Shuffle (v3.2.2)

![Shuffle подсвечен на My Tracks](docs/screenshots/shuffle-active.webp)

- **Иконки:** **Export** / **Export all** получили дискету, **Download** / **Download all** — стрелку
  загрузки; это те же кнопки, что и раньше (шапки My Tracks, Playlist, Album, Downloads и др.), с прежними
  командами и подсказками. **Play all** / **Play album** / **Play playlist**, **Shuffle** и **Save** уже
  имели иконки; строки треков не менялись.
- **Подсветка Shuffle:** активный флаг плеера (`Player.IsShuffleOn`) включает у групповых Shuffle-кнопок
  акцентную рамку, мягкую акцентную заливку и акцентные иконку с текстом. Это видно на My Tracks, в
  Playlist, Album, Artist, Downloads, Queue, My files, Home (hero и секции) и Search. Отдельного
  «включённого» состояния у кнопки нет: она только отражает флаг и по-прежнему запускает перемешанный
  контекст; **Play all** / **Play** / запуск нового контекста сбрасывают shuffle, как и раньше.
- **Синхронизация:** подсветка следует за тем же `_shuffle`, что и нижний плеер/Now Playing; после
  перезапуска она восстанавливается вместе с сохранённым `state.json` (`Playback.Shuffle`). В
  `Controls/ShuffleButton.cs` добавлен `ShuffleButton.IsActive`, а в `Styles/Controls.xaml` —
  `ShufflePillButtonStyle`, `ShuffleIconButtonStyle` и `ShuffleHeroButtonStyle`.

## Автопрокрутка к текущему треку (v3.2.3)

| Settings → Playback | Playlist следует за текущим треком |
|---|---|
| ![Auto-scroll option](docs/screenshots/settings-autoscroll.webp) | ![Playlist auto-scrolled to current track](docs/screenshots/autoscroll-current.webp) |

- **Опция:** **Settings → Playback → Auto-scroll to the current track**, по умолчанию **ON**; значение
  сохраняется в `settings.json` → `AutoScrollToCurrentTrack`. Отключение мгновенно перестаёт двигать
  открытые списки; включение снова разрешает следование (и прокручивает список при следующем
  открытии/смене трека).
- **Что делает:** когда текущий трек меняется или список открывается с уже играющим треком,
  `VirtualizingTrackList` (Playlist, Album, My Tracks, Downloads, Queue) прокручивается к подсвеченной
  строке текущего трека. Список двигается, **только если этот трек есть в его `ItemsSource`** — текущий
  трек из другого плейлиста/альбома/поиска не заставит открытый список прыгнуть. Цель может быть
  виртуализирована (вне текущего viewport/cache): `ScrollIntoView` реализует строку и прокручивает к ней.
- **Когда не двигает:** при выключенном переключателе; если текущего трека нет в открытом списке; если
  сам контрол не загружен/не видим; при паузе/продолжении того же трека (событие только при смене ID).
  Ручная прокрутка не блокирует автопрокрутку: при следующей смене трека список снова подстроится, если
  трек в нём есть.
- **Реализация:** `PlaybackStateBus.CurrentTrackChanged` (событие только при смене ID),
  `VirtualizingTrackList.AutoScrollToCurrentTrack` (DP, привязан к `MainViewModel.AutoScrollToCurrentTrack`)
  и `ScrollIntoView(target)`. Сетевых запросов, новых эндпоинтов и изменений `state.json` нет.

## Офлайн-загрузки (v3.2.0)

![Downloads: офлайн-музыка](docs/screenshots/downloads-offline.webp)

- **Скачать:** **Download all** в My Tracks, **Download** в шапке плейлиста, либо иконка загрузки в любой строке трека (все `TrackRow`). Повторное нажатие на ✓ (или кнопку в строке) спрашивает подтверждение и удаляет offline-копию.
- **Где хранится:** `%LocalAppData%\CDiezMusic\offline` — аудиофайлы `track-{id}.{ext}` и `index.json` с метаданными трека/размером. Это **не** evictable-кэш: файлы не удаляются политикой `CacheLimitMb`; плеер получает их через `RegisterLocalFile` и играет локально, без сетевых запросов.
- **Что скачивается:** только **полный трек**, если аккаунт вправе его играть (вход/Plus); иначе — ошибка/пропуск с итогом `failed` (превью для offline не считается). Для превью и экспорта в произвольную папку остаётся **Export**.
- **Страница Downloads:** список, `N tracks · X MB · available offline`, путь хранения, Play all/Shuffle; используется тот же виртуализированный список и строки с ✓/удалением.
- **Ограничения:** массовая загрузка последовательная, без паузы/отмены и без прогресса по байтам; качество — то, что отдаёт полный поток; нет автоматической синхронизации между устройствами; удаление файла может быть отклонено, пока он проигрывается. Требуется сеть при первичной загрузке; после — воспроизведение и список доступны без сети.

## Экспорт музыки в выбранную папку (v3.1.0; с v3.2.1 — значок дискеты)

![Экспорт на My Tracks](docs/screenshots/export-tracks.webp)

- **Один трек:** кнопка со значком дискеты в строке (рядом с «+» и сердцем; в v3.1.0–3.2.0 была стрелка вниз) — на My Tracks, в плейлистах,
  альбомах, поиске, очереди и т.д. (все списки на `TrackRow`).
- **Много треков:** **Export all** в шапке My Tracks и **Export** в шапке плейлиста/альбома. Экспорт
  последовательный; прогресс показывается тостами, итог — «Exported N of M tracks to …».
- **Куда:** нативный выбор папки Windows (`OpenFolderDialog`); последняя папка запоминается
  (`settings.json` → `ExportDirectory`). Для автоматизации/тестов папку можно задать
  `YM_EXPORT_DIR` — тогда диалог не открывается.
- **Что экспортируется:** то же аудио, которое клиент может воспроизвести: полный трек при
  подходящем входе/Plus, иначе ~30-секундный превью из потока (в уведомлении явно указано
  `preview`). Для уже закэшированного аудио сеть не нужна; иначе используется существующий
  `ResolveStreamAsync`/`DownloadStreamAsync` (никаких новых эндпоинтов и обходов ограничений).
- **Имена и сохранность:** `Artist - Title.ext` (расширение исходного файла: `.mp3`/`.m4a`/`.flac`…),
  недопустимые для Windows символы и `..` очищаются, имя ограничено по длине; существующие файлы
  **не перезаписываются** — второй экспорт получает ` (2)`, затем ` (3)`…; байты аудио копируются
  без изменений. Обложка/теги не встраиваются, экспортированные файлы не добавляются в My files.
- **Ограничения:** превью вместо полного трека для анонимного/без Plus; нет выбора качества/формата и
  папки по правилам; нет отмены пакетной выгрузки; при ошибке отдельного трека пакет продолжает работу
  и итог показывает число ошибок. Ответственность за соблюдение прав на загружаемое аудио — на
  пользователе; приложение лишь сохраняет то, что ему разрешено воспроизводить.

## Автовоспроизведение по клику на композицию (v1.6.0)

В оригинале строка трека — это кликабельный `TrackButton` (`Y.Music.Controls.TrackButton`,
`TrackButtonContext`, `TrackDataTemplate`/`TrackTemplate`), а списки используют `IsItemClickEnabled`/
`ItemClickCommand`: клик по композиции запускает воспроизведение, а не только выделяет строку.
В реконструкции это поведение теперь закреплено явно:

- `TrackRow` обрабатывает `PreviewMouseLeftButtonDown` на строке: клик по обложке, названию, номеру
  или пустому месту сразу вызывает `PlayFromRow`; событие туннелируется до `ListViewItem`/`Selection`,
  поэтому выбор строки или захват мыши не могут «съесть» клик;
- клики, чей `OriginalSource` находится внутри `ButtonBase` (лайк, кнопка артиста), пропускаются —
  у этих кнопок свои действия; проверено, что лайк не запускает строку, а кнопка артиста открывает
  артиста без смены трека;
- `PlayFromRow` (вместо прежнего toggle-поведения): другой трек — сразу новая очередь и play; тот же
  трек на паузе — resume с текущей позиции; тот же трек уже играет/загружается — ничего не делает
  (поэтому двойной клик и клик по играющей строке не ставят паузу). Пауза — только transport-кнопка
  или `Space`;
- поведение едино для всех списков на `TrackRow`: My Tracks, Playlist, Album, Artist, Search, Home,
  Queue, Now Playing (similar), My files; в виртуализированных списках ListView-контейнер больше не
  перехватывает клик.

Проверено на изолированной копии реальных library/state/аудио-кэша (431 трек, восстановленный
«Баю-баюшки-баю», пауза 0:02/1:31), клики — реальной DPI-aware мышью:

| Действие | Результат |
|---|---|
| клик по названию «Parallax» | играет `Parallax`, кнопка Pause, `0:05 / 0:30` |
| клик по уже играющей строке `Parallax` | продолжает играть (`Pause`, `0:17 / 0:30`) — не пауза |
| клик по названию `Bone` | сразу играет `Bone`, `Pause`, `0:05 / 0:30` |
| двойной клик по `MR Shady Tape` | играет `MR Shady Tape`, остаётся `Pause` (не пауза) |
| клик по лайку `Parallax` при играющем `MR Shady Tape` | лайк снят (431→430), `MR Shady Tape` продолжает играть (`0:16 / 0:30`); `error.log` нет |
| клик по кнопке артиста `SCB` | открыта страница артиста `SCB`, `MR Shady Tape` продолжает играть |

После клика выбранный трек сохраняется в `state.json` (`Index`, `Order`, `Context`, позиция).
Сборка — 0 warnings / 0 errors; тесты — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live).

## Исправление бага с системным прокси

### Что наблюдалось у оригинала

- На машине включён системный прокси WinINET: `ProxyEnable=1`, `ProxyServer=127.0.0.1:10808`,
  `ProxyOverride=<local>;localhost;127.*;…`. WinHTTP при этом настроен на Direct.
- Оригинальное UWP-приложение, запущенное с этим прокси, показывает на всех страницах
  **«Connection problems / Check your internet connection»**, хотя Python-клиент через тот же
  `127.0.0.1:10808` успешно получает и `api.music.yandex.net`, и `music.yandex.ru`.
- Статический разбор `Y.Music.dll` (42 МБ, .NET Native) показывает `Windows.Web.Http.HttpClient` /
  `HttpBaseProtocolFilter`, `System.Net.Http.HttpClient`, `UseProxy` и отсутствие собственного
  `WebProxy`/`CheckNetIsolation` в строках приложения. В манифесте нет `uap4:LoopbackAccessRules`.
- **Ведущая версия**: UWP AppContainer не пускает приложение к системному прокси, слушающему на
  loopback (`127.0.0.1:10808`), т.к. это unpackaged-процесс на localhost; для такого доступа нужен
  `CheckNetIsolation LoopbackExempt` (admin). Это соответствует картине «обычные процессы работают через
  прокси, а UWP — нет». Степень уверенности — **средне-высокая**: состояние loopback-исключения и
  атрибутированный трафик приложения проверить без admin/ETW не удалось. Полный разбор и альтернативные
  гипотезы — в [static-analysis.md](reverse-engineering/static-analysis.md).

### Как исправлено в WPF

WPF-приложение — обычный desktop-процесс, не AppContainer. Транспорт в
[src/CDiezMusic.Core/Proxy](src/CDiezMusic.Core/Proxy) и
[src/CDiezMusic.Core/YandexMusicClient.cs](src/CDiezMusic.Core/YandexMusicClient.cs):

1. `SystemProxyReader` читает `HKCU\…\Internet Settings` (`ProxyEnable`, `ProxyServer`, `ProxyOverride`,
   `AutoConfigURL`).
2. `ProxyResolver` поддерживает `System` (по умолчанию), `Direct`, `Custom`, форматы `host:port`,
   `http=…;https=…;socks=…`, bypass-правила (`<local>`, `*`, CIDR-подобные шаблоны/исключения).
3. `SocketsHttpHandler` получает **явный** `IWebProxy`; `UseCookies=false`; cookie не сохраняются;
   `Authorization` не уходит на медиа/картинки/OAuth-хосты.
4. **Fail-closed**: если системный прокси включён, но недоступен, запросы завершаются ошибкой с понятным
   сообщением; тихого fallback на прямое соединение нет. Это важно и для приватности: трафик не должен
   обходить выбранный пользователем прокси.
5. Тот же транспорт используется для API, OAuth, обложек и аудио.

### Проверено в UI

- `Settings → Test connection` через системный прокси: **`Connection OK · 200 · ~60–200 ms · anonymous ·
  System: via http://127.0.0.1:10808`**.
- Превью реально загружаются и играют через системный прокси (MP3, ~481 КБ, 30 с), обложки грузятся с
  `avatars.yandex.net`.
- Временное переключение на заведомо недоступный `Custom`-прокси `http://127.0.0.1:1` дало быструю
  ошибку `Connection failed…` **и не привело к прямому соединению**; после возврата на System прокси
  соединение снова `OK`. Скриншот этого состояния не сохранялся, но ответ проверялся по accessibility
  tree; логика покрыта тестом Core `proxy unreachable → no direct fallback`.
- Ограничение: PAC/AutoConfigURL читается, но не исполняется; при PAC-only конфигурации приложение
  честно падает fail-closed с подсказкой задать статический прокси или Custom/Direct.

### Разворачивание и панель задач

Исправлено отдельно по регрессии: `WindowStyle=None` в WPF по умолчанию разворачивает окно на весь
монитор, включая область панели задач. В [WindowMaximizeFix.cs](src/CDiezMusic.Wpf/Helpers/WindowMaximizeFix.cs)
перехватывается `WM_GETMINMAXINFO`: `ptMaxPosition`/`ptMaxSize`/`ptMaxTrackSize` рассчитываются из
`rcWork` монитора, к которому относится окно (`MonitorFromWindow` + `GetMonitorInfo`). Это работает для
кнопки разворачивания, двойного клика по title bar, `Win+↑` и системного меню, а также для нескольких
мониторов и разного DPI. Начальный размер окна дополнительно ограничивается `SystemParameters.WorkArea`,
чтобы даже в обычном состоянии не залезать на панель задач.

Проверено на экране 1920×1080 (рабочая область 1920×1030): исходное окно `1775×1000` (y=15),
после разворачивания — `1920×1030` (y=0), после восстановления — снова `1775×1000` (73, 15). Нижние
50 px экрана остаются под панель задач. Скриншот окна: [home-maximized.webp](docs/screenshots/home-maximized.webp)
(CUA снимает только клиентскую область окна; отсутствие перекрытия подтверждается границами
окна/рабочей области).

## Минимизация отправки данных в Яндекс

### Что найдено в оригинале

В `Y.Music.dll` статически слинкованы **Yandex.Metrica UWP 3.6.0** и **AppMetrica Push 0.3.1**:
`startup.mobile.yandex.net`, `/report`, `analytics/startup`, `Yandex.Metrica.*` state-файлы,
`account/app-metrica-events` и `account/mark-received-app-metrica-events`, поле `limit_ad_tracking`,
рекламный идентификатор, `device_type`, `analytics_sdk_*`, `model`, `manufacturer`, `os_version`,
`screen_*`, `locale`; события `ApplicationStart`, статистика локальной библиотеки, purchase funnel,
login/experiments, push и сетевые счётчики. Кроме того:

- заголовки `X-Yandex-Music-Client` / `X-Yandex-Music-Device` с фрагментами `os_version`,
  `manufacturer`, `model`, `device_id`, `uuid`; `HardwareIdentification`;
- отчётность о воспроизведении (`play-audio`, `plays`, `streams/progress`), поисковая/радио-
  обратная связь, `queues`, `music-history`, реклама (`ads/save-ads`, `after-track`), A/B-эксперименты;
- `account/feedback` с логами/устройством и загрузка логов на Yandex.Disk WebDAV;
- VK и Facebook SDK (Facebook scopes включают birthday/likes/email).

Подробный инвентарь с офсетами строк — в [privacy-evidence.md](reverse-engineering/static/evidence/privacy-evidence.md)
и [static-analysis.md](reverse-engineering/static-analysis.md).

### Что делает реконструкция

| Контроль | Реализация |
|---|---|
| Нет телеметрии/SDK | Ни AppMetrica, ни иных analytics/crash/push SDK; в проекте нет соответствующих зависимостей |
| Host allowlist | Разрешены только `api.music.yandex.net`, `oauth.yandex.ru`, `avatars.yandex.net`, `avatars.mds.yandex.net`, `*.strm.yandex.net` |
| Endpoint allowlist | Базово — только необходимые read-only пути + OAuth device-flow + batch `/tracks`. Расширенные пути недоступны, пока не включён соответствующий opt-in; всё остальное блокируется **до** сокета (`EndpointPolicy`, `PrivacyHandler`) |
| Запрещено всегда | `/plays`, `/streams/progress/*`, `/music-history*`, `/queues*`, `/search/feedback`, rotor feedback, `/ads/*`, `/account/experiments*`, `/account/app-metrica-events*`, promo/dynamic-pages, `/landing3`, lyrics и т.п. — в любом режиме |
| Opt-in исключения | `/users/{uid}/likes/*/add-multiple|remove`, batch `/albums`,`/artists`, `GET /users/{uid}/playlists/list` — только при Server sync; `GET /tracks/{id}/similar` — только при Recommendations; `POST /play-audio` — только при Listening activity. Каждый переключатель можно выключить |
| Минимальные заголовки | `User-Agent`, `Accept`, при наличии токена — `Authorization: OAuth …`; без `X-Yandex-Music-Device`, без рекламного/hardware ID, без cookies. Только при включённом opt-in и только на write-запросы добавляется фиксированный `X-Yandex-Music-Client: YandexMusicAndroid/24023621` (константа версии, не идентификатор устройства) |
| Отчётность о прослушивании | По умолчанию — никакой: плеер не вызывает play-count/progress/history, очередь и история не синхронизируются. При включённом Listening activity — один компактный `POST /play-audio` на завершённый или пропущенный трек |
| Локальная библиотека | По умолчанию избранное/сохранённые сущности и локальные файлы — только `library.json`, like-мутации на сервер не отправляются. При включённом Server sync лайки и сохранённые плейлисты отражаются в аккаунте; локальные аудиофайлы и очередь не загружаются никогда |
| Токен | Только к `api.music.yandex.net`; DPAPI-шифрование; не пишется в логи; удаляется при выходе |
| Секреты оригинала | Не используются. OAuth Device Flow использует публичную пару client id/secret из open-source `MarshalX/yandex-music-api` (или override через `YM_OAUTH_CLIENT_ID`/`YM_OAUTH_CLIENT_SECRET`) |
| Аудит | Локальный in-memory журнал: время, метод, хост, путь, статус, длительность; **без query string, тел, заголовков, токенов и подписанных URL** |
| Кэш | Обложки и аудио кэшируются на диск, чтобы повторное воспроизведение не делало лишних запросов; очистка — в настройках |

**Что всё же отправляется** (необходимый минимум для работы API): поисковые запросы (текст, который вы
вводите), идентификаторы треков/альбомов/артистов/плейлистов, запросы обложек и аудио, OAuth-запросы при
входе (включая случайный `device_id`, генерируемый Core для Device Flow), `User-Agent` и — после входа —
`Authorization` к API. По умолчанию никакой дополнительной аналитики, идентификаторов устройства или
отчётов о прослушивании не отправляется. Это подтверждается allowlist-политикой, тестами и живым журналом
[Privacy & network](docs/screenshots/privacy.webp).

## Опциональные серверные функции (все выключены по умолчанию)

Раздел **Settings → Optional server features** содержит три независимых переключателя. Пока они выключены,
действует прежний строгий режим: расширенные эндпоинты не разрешены на уровне политики, а не просто не
вызываются UI. Переключатели требуют входа и **автоматически выключаются при выходе/истечении сессии**;
после выхода локальные избранные остаются на диске. В шапке вместо `Strict privacy` появляется
`Opt-in features ON`, а Privacy-страница показывает добавленные пути и «opt-in exceptions».

### 1. Server library & playlist sync

- Двусторонняя синхронизация избранного: лайкнутые треки, альбомы, артисты, сохранённые плейлисты,
  а также **собственные плейлисты** (создание, переименование, удаление, добавление/удаление треков).
- **Первое включение**: локальные избранные один раз добавляются на сервер (`add-multiple`), затем
  скачивается серверный снимок и заменяет локальные наборы избранного. Ничего локального при этом не
  теряется; локальные аудиофайлы не затрагиваются.
- **Дальше**: каждый like/save/unsave сначала отправляется на сервер и только после успеха меняет
  локальную библиотеку; при ошибке локальное состояние остаётся прежним. `Sync now` (и автоматический
  pull при запуске с включённой опцией) забирает удалённые изменения.
- **Свои плейлисты** (`GET /users/{uid}/playlists/list`) показываются в My Music → Playlists и
  **редактируются при включённой синхронизации**: создать (private по умолчанию или public через
  чекбокс Public), переименовать, удалить, добавить трек через «+» в строке любого трека, убрать трек
  через «−» в открытом своём плейлисте. Все изменения **server-first**: `POST
  /users/{uid}/playlists/create`, `/{kind}/name`, `/{kind}/delete`, `/{kind}/change` (форма `kind`,
  `revision`, `diff`); перед add/remove читается свежий плейлист, при HTTP 412 (конкурентное изменение)
  выполняется один повтор после перечитывания. Локальная библиотека/детали обновляются только после
  успеха; при выключенной синхронизации собственные плейлисты read-only, а элементы создания/редактирования
  скрыты. Поддержаны create (private/public), rename, delete, add/remove; reorder, описание/обложка и
  смена visibility после создания не реализованы. Список `/playlists/list` тяжёлый и без пагинации —
  запрашивается только при включённой синхронизации.
- Собственные плейлисты в лайки не записываются; like-мутации применяются только к пользовательским
  действиям Like/Save. Очередь, история и локальные файлы не синхронизируются.
- Для write-запросов отправляется OAuth-токен и фиксированный заголовок
  `X-Yandex-Music-Client: YandexMusicAndroid/24023621` (рекомендация публичного reference-клиента;
  не идентификатор устройства). В строгом режиме этот заголовок вырезается.
- Если сервер недоступен, включение откатывается; при последующих ошибках показывается сообщение, а
  локальное состояние не меняется.

### 2. Personalized recommendations

- Включает персональную ленту `/feed` с токеном (раньше при входе она уже могла быть персональной; теперь
  это явный выбор). При выключенной опции `/feed` отправляется **без** `Authorization`, то есть остаётся
  общей.
- На Home отображаются персональные `generatedPlaylists` в секции **Made for you** и персональные
  трек/альбом-подборки из событий ленты (`new-tracks-of-favorite-genre`, `new-albums-of-favorite-genre`,
  `recommended-tracks-by-artist-from-history` и др.) с их реальными rich-text заголовками; глобальные
  чарты остаются ниже как общий контент.
- В Now Playing появляется секция **«More like this»**: `GET /tracks/{id}/similar` для текущего трека,
  до 6 похожих треков, которые можно сразу поставить в очередь. Запросы кэшируются в памяти на сессию.
- Другие рекомендательные механизмы (`/landing3`, rotor/My Wave, `/artists/{id}/similar`, рекомендации
  плейлистов) в этой версии не включены.

### 3. Share listening activity for recommendations

- Требует включённых персонализированных рекомендаций и входа. По умолчанию выключено.
- Отправляет **один** компактный `POST /play-audio`, когда удалённый трек завершился или был пропущен:
  `track-id`, `album-id`, `track-length-seconds`, `total-played-seconds`, `end-position-seconds`,
  `from-cache`, `uid`, `play-id`, `timestamp`, `client-now`, `from`, опционально `playlist-id`.
- Не отправляются: непрерывный прогресс, `/plays`, `/streams/progress/*`, история, очереди, поисковая
  обратная связь, rotor feedback, реклама, device fingerprint. `total-played-seconds` — позиция
  воспроизведения на момент завершения/пропуска; при перемотке это не суммарное «чистое» время.
- Локальные файлы и треки без альбома не отчитываются. При выключенном переключателе
  `ReportPlaybackAsync` возвращает `false` без сетевого вызова.

### Что остаётся заблокированным даже при всех включённых опциях

AppMetrica и любые analytics/crash/push SDK; `account/app-metrica-events*`; `/plays`; `/streams/progress/*`;
`/music-history*`; `/queues*`; `/search/feedback`; `/search/suggestions/q2v/feedback`; rotor feedback;
`/ads/*`; `/after-track`; `/account/experiments*`; promo/dynamic-pages/wheel/words feedback;
`/landing3`; lyrics; создание/изменение плейлистов; `X-Yandex-Music-Device`, рекламный/hardware ID и
cookies. Host allowlist остаётся тем же.

### Что проверено для opt-in функций

- **Core (оффлайн, fake transport)**: политика разрешает каждый расширенный путь только при своём
  переключателе; строгий режим и always-blocked набор остаются закрыты; начальный merge, pull, замена
  избранного, сохранение локальных аудиофайлов, server-first успешные like/save/unlike и отказ при ошибке
  сервера, `trackId:albumId` и `ownerUid:kind`, `X-Yandex-Music-Client` только в opt-in, `anonymous` `/feed` при
  выключенных рекомендациях, `/tracks/{id}/similar`, `/play-audio` только при listening-опции, отсутствие
  сетевого вызова при выключенном переключателе.
- **Live, read-only**: на изолированной копии существующей сессии включены рекомендации — Home показал
  `Personalized for you`, **Made for you** (4 персональных плейлиста), персональные заголовки подборок
  и бейдж **FOR YOU**; карточка «Плейлист дня» открылась с 60 треками; Now Playing загрузил «More like this»;
  включён Server sync при пустом локальном
  избранном — выполнены только чтения (лайки, сохранённые и собственные плейлисты загрузились, ни одной
  like-мутации не отправлено), My Music показал «Your playlists on Yandex». Listening activity **не
  включалась** на реальном аккаунте; live-проверка записи `/play-audio`, like-мутаций и создания
  плейлистов не выполнялась.
- **UI**: карточка Optional server features, выключенные/недоступные переключатели, состояние
  `SIGN-IN REQUIRED`/`ALL OFF · STRICT MODE`, переход в `Opt-in features ON`, обновление Privacy-страницы,
  `Good to know`, Account guardrails.

## Архитектура

```
src/CDiezMusic.Core/        .NET 8 class library, без WPF и без NuGet-зависимостей
  Models/                    толерантные DTO для Track/Album/Artist/Playlist/Home/Search/...
  Json/                      конвертеры (id как число/строка, title как строка/массив)
  Proxy/                     чтение WinINET, ProxyResolver, IWebProxy, fail-closed
  Privacy/                   EndpointPolicy, PrivacyHandler, AuditLog
                             ServerFeatureAccess (opt-in permissions; передан в PrivacyHandler)
  Local/                     LocalLibrary, SettingsStore, TokenStore + DPAPI,
                             AppStateStore (state.json: последняя вкладка + снимок плеера)
  Demo/                      встроенный offline-demo набор (JSON-ресурсы)
  YandexMusicClient*.cs      API, OAuth Device Flow, медиа, demo-fallback
  YandexMusicClient.Optional.cs  likes/playlists sync, similar tracks, /play-audio (opt-in)
  ServerSyncService.cs       первичный merge, pull-замена избранного, server-first like/save
  OAuthDefaults.g.cs         публичная OAuth-пара из open-source (не секреты оригинала)
src/CDiezMusic.Wpf/         WPF UI (net8.0-windows, UseWPF, только in-box библиотеки)
  Themes/ Styles/ Controls/  тёмная/светлая темы, стили, иконки из XBF, переиспользуемые контролы
                             + VirtualizingTrackList (ListView + VirtualizingStackPanel, owned rows)
  Views/ ViewModels/         страницы и MVVM-логика
  Services/                  AppServices (composition root), AudioPlayerService, ImageService, ThemeService
  Helpers/                   PerfLog (opt-in YM_PERF_LOG=1), WindowMaximizeFix, команды/форматирование
tests/CDiezMusic.Core.Tests/ консольный self-test runner (35 проверок)
reverse-engineering/         отчёты и evidence по оригиналу (UI/API/static/core)
docs/                        отчёт, проверка, скриншоты
dist/CDiezMusic/        готовый Release-пакет
```

Ключевые точки: [MainViewModel.cs](src/CDiezMusic.Wpf/ViewModels/MainViewModel.cs) (навигация + shell),
[PlayerViewModel.cs](src/CDiezMusic.Wpf/ViewModels/PlayerViewModel.cs) (очередь/транспорт),
[AudioPlayerService.cs](src/CDiezMusic.Wpf/Services/AudioPlayerService.cs) (резолв/кэш/MediaPlayer),
[AppStateStore.cs](src/CDiezMusic.Core/Local/AppStateStore.cs) (последняя вкладка + снимок воспроизведения),
[YandexMusicClient.cs](src/CDiezMusic.Core/YandexMusicClient.cs),
[ServerSyncService.cs](src/CDiezMusic.Core/ServerSyncService.cs),
[ServerFeatureAccess.cs](src/CDiezMusic.Core/Privacy/ServerFeatureAccess.cs),
[EndpointPolicy.cs](src/CDiezMusic.Core/Privacy/EndpointPolicy.cs),
[ProxyResolver.cs](src/CDiezMusic.Core/Proxy/ProxyResolver.cs).

Подробное описание обратной разработки — [docs/REVERSE-ENGINEERING.md](docs/REVERSE-ENGINEERING.md).
Контракт API (наблюдаемые ответы, ограничения, OAuth) — [api-contract.md](reverse-engineering/api/api-contract.md).

## Проверка

- `dotnet build CDiezMusic.sln -c Release` → **0 warnings, 0 errors**.
- v3.2.3 (UI, изолированная анонимная копия `CDiez`, 431 трек и плейлист «Публичный» на 306 треков,
  sync OFF, окно 1420×800): Settings → Playback показывает **Auto-scroll to the current track** = ON.
  Shuffle плейлиста → список прокрутился к текущему треку; Next → список перешёл к следующему треку
  (Enter Sandman); повторное открытие плейлиста с играющим треком → прокрутка к нему (Time, forward March!).
  После выключения переключателя (OFF, сохранилось в `settings.json`) те же действия оставляют список на
  верху; после включения ON автопрокрутка снова работает. `error.log` отсутствует. Подробности — в
  [VERIFICATION.md](docs/VERIFICATION.md).
- v3.2.2 (UI, изолированная анонимная копия `CDiez`, 431 трек + свой плейлист, sync OFF, окно 1420×800):
  в My Tracks у групповых Export all/Download all появились дискета и стрелка загрузки; Shuffle →
  `Shuffle on` + акцентная подсветка, Play all → `Shuffle off` и подсветка снята; в Playlist и Home
  подсветка сохраняется при переходе с включённым флагом, Export/Download в Playlist с иконками;
  `error.log` отсутствует. Подробности и скриншоты — в [VERIFICATION.md](docs/VERIFICATION.md).
- `dotnet run --project tests\CDiezMusic.Core.Tests -c Release` → **37 passed, 0 failed, 0 skipped**
  (28 offline + 9 live-проверок через системный прокси). Покрыты allowlist/запреты, proxy-парсинг,
  fail-closed и отсутствие fallback при недоступном прокси, парсинг моделей, MD5-цепочка потока,
  локальная библиотека/настройки/DPAPI, `state.json` (последняя вкладка, снимок плеера и геометрия окна:
  roundtrip, атомарная запись, повреждённый файл, нормализация некорректных индексов/порядка/времени,
  NaN и нулевых размеров окна),
  OAuth pending/token/ошибки, 401-очистка токена, demo-fallback,
  live `account/status`, home, search, album, preview-поток (~481 КБ, ID3), обложка, device-code;
  opt-in политика, настройки по умолчанию, серверный sync + плейлисты, server-first like/save,
  anonymous/personal `/feed`, богатые заголовки и `generatedPlaylists` персональной ленты,
  `/tracks/{id}/similar`, `/play-audio`, header gating.
  Live-проверки требуют включённого системного прокси: если `ProxyEnable=0`, они корректно
  пропускаются (25 passed, 1 skipped), оффлайн-часть остаётся полностью работоспособной.
- UI проверен через Windows UI Automation / CUA: запуск, Home, поиск, альбом, превью и автопереход,
  очередь, Now Playing, лайк/сохранение, My Music, локальный WAV, Stations, Podcasts, профиль
  (device-code запрос и отмена), настройки, смена темы, системный/недоступный Custom-прокси,
  Privacy dashboard, чистое закрытие; дополнительно — opt-in переключатели, `SIGN-IN REQUIRED`,
  `Opt-in features ON`, персональная лента, «More like this», server sync и редактирование своих
  плейлистов (create/Public, Rename/Cancel, Delete, «+»-меню, «−» в своём плейлисте; без записи в
  аккаунт); персональная главная с **Made for you** (4 плейлиста), персональными
  заголовками подборок и открытием «Плейлист дня» (60 треков); восстановление сессии: последняя вкладка
  Playlists после перезапуска и плеер на паузе с сохранённой позиции; геометрия окна: восстановление
  `100,60,1300,750`, разворот/возврат нормальных границ, подъём окна с координат `5000,5000`; большие
  списки: 431 трек — первый кадр ~0.42–0.57 с вместо ~5.97 с, 465-трековый плейлист и 431-трековая
  очередь открываются с виртуализацией; после восстановления сессии Play/Play all/клик по другой
  строке переключают трек, like/unlike при открытом My Tracks перезагружает список без `error.log`,
  плашки «DATA MINIMISED» в сайдбаре нет; автовоспроизведение: клик по названию/строке запускает
  трек, повторный и двойной клик не ставят паузу, лайк и кнопка артиста работают отдельно.
  Хронология и результаты — в
  [docs/VERIFICATION.md](docs/VERIFICATION.md).
- Release-пакет и single-file из `dist/` запущены отдельно; главная загрузилась, закрытие штатное,
  error.log пуст.

## Ограничения и честные оговорки

- **OAuth Device Flow до успешного получения токена не проверялся**: проверены запрос device-code,
  `authorization_pending`, отмена и обработка токена на fake transport. Вход в аккаунт выполнил сам
  владелец; на изолированной копии существующей сессии проверены полный трек, персональная лента и
  «More like this». Для нового токена полный трек не проверялся. Неподтверждённые части помечены в
  [api-contract.md](reverse-engineering/api/api-contract.md).
- **Причина прокси-бага** — ведущая гипотеза (loopback-изоляция UWP), не доказанная административным
  тестом `CheckNetIsolation`. Исправление WPF проверено независимо и работает.
- **Официальные Stations/Rotor** не поддерживаются: генерация станций требует авторизованной сессии и
  feedback-эндпоинтов. Вместо них — локальные миксы из анонимного поиска; это явно указано в UI.
- Нет лирикса, эквалайзера, оплаты/Plus-подписок, поисковых подсказок, HLS/оффлайн-загрузок полных
  треков. My Music по умолчанию локальная; серверная синхронизация избранного/плейлистов —
  opt-in. **С v2.1.0** при включённой синхронизации свои плейлисты можно создавать (private/public),
  переименовывать, удалять, добавлять и убирать треки; редактирование доступно только при server sync
  ON и требует входа. Не реализованы: reorder треков, изменение описания/обложки, смена visibility
  после создания, локальные (не серверные) плейлисты, импорт. `/landing3`, rotor/My Wave,
  `/artists/{id}/similar` и рекомендации плейлистов не включены.
- **Live-проверка записи в аккаунт не выполнялась**: like/save/remove, `/play-audio`, создание,
  переименование, удаление своих плейлистов и добавление/удаление треков проверены оффлайн на fake
  transport; на реальном аккаунте выполнялись лишь read-only рекомендации, чтение библиотеки и
  собственных плейлистов. UI-редактирование проверено на изолированной копии сессии без выполнения
  мутаций (проверялись кнопки, валидация пустого имени, редактор Rename/Cancel и меню «+»). Перед
  продакшн-использованием стоит проверить запись на тестовом аккаунте (чек-лист — в
  [optional-sync-research.md](reverse-engineering/api/optional-sync-research.md)).
- PAC/AutoConfigURL не исполняется (fail-closed); Windows Store-версия не подписывалась.
- **Восстановление сессии**: сохраняются только вкладки сайдбара (не глубокая навигация и не поисковый
  запрос); плеер восстанавливается на паузе и только если аудио есть в локальном кэше — иначе плеер
  остаётся пустым, а снимок сохраняется для следующей попытки. Автозапуск при старте отключён.
  Очередь радио-станций и история прослушиваний не сохраняются; `state.json` не синхронизируется между
  устройствами. Полный трек (не превью) в E2E-проверке восстановления не участвовал — проверен тот же
  путь `AudioPlayerService` на анонимном 30-секундном превью; локальные файлы восстанавливаются по
  локальной библиотеке.
- **Геометрия окна**: запоминается одна позиция/размер (без отдельной геометрии для каждого монитора);
  на нескольких мониторах окно гарантированно остаётся видимым, но не обязательно вписывается в
  `WorkArea` конкретного монитора; при `MinWidth`/`MinHeight` больше текущей рабочей области размер
  ограничивается минимумом. Закрытое свёрнутым окно восстанавливается в нормальном/развёрнутом
  состоянии, а не свёрнутым.
- **Виртуализация**: только My Tracks, Playlist, Album и Queue; Home, Search, ArtistView и My files
  остаются на `ItemsControl`; заголовок списка не sticky; API-постраничной подгрузки нет — весь
  плейлист по-прежнему приходит одним ответом. В виртуализированном списке UI Automation/скринридеры
  видят только созданные (видимые) строки — стандартное поведение WPF `ListView`.
- **Автовоспроизведение**: клик — левая кнопка мыши (касание работает как мышь); активация строки
  клавишей Enter не добавлялась. Клик по кнопке лайка или имени артиста не запускает трек; пауза —
  transport-кнопка или `Space`.
- **Ребрендинг и миграция**: копирование из `%LocalAppData%\YandexMusicWpf` в `%LocalAppData%\CDiezMusic`
  выполняется только если новый каталог отсутствует или пуст; существующий непустой каталог не
  перезаписывается и не объединяется. Старые `logs` не копируются, исходный каталог сохраняется.
  Скриншоты, кроме обновлённых в v2.0.1 (`home-dark`, `my-tracks-virtualized`,
  `settings-optional-features`) и добавленных в v2.1.0 (`playlists-sync`, `playlist-edit`,
  `playlist-rename`), сняты до v2.0.0 и показывают прежний бренд. Название `Yandex Music Chart`,
  API-хосты, `X-Yandex-Music-*` и класс
  `YandexMusicClient` оставлены как интеграция/контент сервиса.
- API неофициальный; лента/поиск зависят от доступности Yandex и текущего каталога. В оффлайне
  показывается встроенный demo-набор (без аудио) с явным баннером.

## Юридические и этические примечания

Работа выполнена по запросу владельца машины для обратной разработки и совместимости. Использованы
только публично установленные файлы, UI Automation и запросы к API; вход в чужой аккаунт не
выполнялся, платёжные/социальные сценарии не затрагивались. Для проверки opt-in рекомендаций и
read-only синхронизации и UI-редактирования плейлистов использовалась изолированная копия сессии
владельца; запись в аккаунт (like-мутации, `/play-audio`, create/rename/delete/add/remove плейлистов)
не выполнялась. Встроенные в оригинал секреты не
используются и не публикуются; OAuth-пара взята из открытого проекта `MarshalX/yandex-music-api`
(MIT) и может быть переопределена. Логотип и иконка из установленного пакета используются для
идентификации реконструируемого приложения; при распространении учитывайте права Yandex. См.
[reverse-engineering/README.md](reverse-engineering/README.md).
