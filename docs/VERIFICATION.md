# Проверка: сборка, тесты, UI и сетевые сценарии

Дата проверки: 28.12.2026, Windows 10 x64 (19045), DPI 125%, рабочий стол 1920×1080, .NET SDK
11.0.101, runtime .NET 8.0.30. Системный прокси на момент проверки: WinINET
`127.0.0.1:10808`, WinHTTP — Direct.

## 1. Сборка

```powershell
dotnet build CDiezMusic.sln -c Release -v:minimal --nologo
```

Результат:

```
CDiezMusic.Core -> ...\src\CDiezMusic.Core\bin\Release\net8.0\CDiezMusic.Core.dll
CDiezMusic.Core.Tests -> ...\tests\CDiezMusic.Core.Tests\bin\Release\net8.0\CDiezMusic.Core.Tests.dll
CDiezMusic.Wpf -> ...\src\CDiezMusic.Wpf\bin\Release\net8.0-windows\CDiezMusic.dll
Build succeeded. 0 warnings, 0 errors
```

WPF-проект использует только in-box .NET 8 / WindowsDesktop (WPF), без NuGet-пакетов; это позволяет
собирать и запускать его без доступа к nuget.org. Пакет для запуска: `dist/CDiezMusic/`
(`CDiezMusic.dll` + `CDiezMusic.Core.dll` + runtimeconfig/deps + apphost exe + `Run-CDiezMusic.cmd`).

## 2. Core self-tests

```powershell
dotnet run --project tests\CDiezMusic.Core.Tests\CDiezMusic.Core.Tests.csproj -c Release
```

Результат: **37 passed, 0 failed, 0 skipped** (28 offline + 9 live; полный лог —
`tests/CDiezMusic.Core.Tests/last-run.log`). Что покрыто:

> **После переноса в `C:\Users\user\source\repos\YandexMusic` и добавления opt-in функций**: сборка
> Release — 0 ошибок; полный прогон с включённым системным прокси — **37 passed, 0 failed**.
> В один из промежутков между запусками `ProxyEnable` был 0: live-проверки корректно пропускались
> (`25 passed, 1 skipped`), затем после возврата прокси — снова 35/35. `last-run.log` хранит
> последний полный прогон.

| Блок | Проверки |
|---|---|
| Allowlist / privacy | разрешённые/запрещённые пути и методы, fail-closed для неизвестного URL, заголовки, отсутствие токена на медиа/картинках, аудит без query/секретов |
| Proxy | парсинг WinINET/`http=`/`https=`/`socks=`/bypass, Direct/Custom, fail-closed, недоступный прокси **не** fallback-ится напрямую |
| Models / stream | толерантный разбор sample JSON, MD5-вектор `859833f1c45c356ca713594a5fdf3f34`, fake-transport цепочка потока |
| Local | `LocalLibrary`, `SettingsStore`, DPAPI/AES-GCM token store, tamper-отказ, роундтрипы |
| OAuth | device-code/pending/token/ошибки на fake transport, коды не логируются; публичная OAuth-пара и env override |
| Client | аудит, минимальные заголовки, 401 → очистка токена и один анонимный retry, partial home/demo fallback, изображения, поток, текст |
| Optional / opt-in | политика каждого расширенного пути только при своём переключателе; настройки по умолчанию off и зависимости; полный серверный sync с push/pull/заменой избранного и сохранением локальных аудио; server-first like/save + отказ без изменения локального состояния; composite id трека/плейлиста; header gating; anonymous vs personal `/feed`; `/tracks/{id}/similar`; `/play-audio`; отсутствие сети при выключенном switch |

Живые проверки через системный прокси (в том же прогоне):

| Запрос | Результат |
|---|---|
| `GET /account/status` | 200, 258 мс, anonymous |
| `/feed` + `/landing3/chart` + `/chart/albums` | 4 полки, 100 треков чарта, 88 альбомов, 0 warnings |
| `GET /search?type=all&text=test` | tracks 20, albums 10, artists 10, playlists 4 |
| `GET /albums/9282967/with-tracks` | «Test & Recognise», 4 трека, 1 артист |
| `download-info` → XML → MD5 → MP3 | preview, mp3 128 kbps, 30 000 мс (полный трек 304 070 мс), 481 115 байт, 31 progress-report, первые байты `49 44 33` (ID3) |
| Обложка | 61 520 байт с `avatars.yandex.net`, без Authorization |
| OAuth device flow | `device/code` 200 (`https://ya.ru/device`, 300 с, interval 5); один poll → `authorization_pending`; вход **не** завершался |
| Аудит live-прогона | 16 записей; хосты `api.music.yandex.net`, `strm-*.strm.yandex.net`, `avatars.yandex.net`, `oauth.yandex.ru`; все allowed; query-free |

## 3. Проверка через UI Automation (WPF)

Проводилась на запущенном WPF-приложении через CUA/UIA: нажатия Invoke/клики, чтение accessibility
tree, скриншоты окна. Оригинальное UWP-приложение при этом не изменялось (только чтение/навигация).

| Сценарий | Наблюдаемый результат |
|---|---|
| Запуск Debug-сборки через `dotnet CDiezMusic.dll` | окно «Yandex Music — Privacy-first WPF reconstruction», 1420×830 DIP; Home загрузился |
| Home | заголовок, hero «Yandex Music Chart», «New releases» (8 альбомов), «Chart albums», чарт; 0 ошибок; аудит: `/feed`, `/landing3/chart`, `/chart/albums` — 200 |
| Поиск «test» | Enter в поле → вкладки All/Tracks/Albums/Artists/Playlists/Podcasts; 54 результата; секции Tracks/Albums/Artists/Playlists; переключение вкладок доступно кнопками |
| Карточка альбома «Test & Recognise» | открылась AlbumView: SINGLE, 2014 · 4 tracks · Future Classic, 4 трека; кнопки Play album/Shuffle/Save |
| Play album | превью загружено и заиграло (0:06/0:30, PREVIEW, обложка); кнопка Play меняется на Pause; через 30 с автопереход на следующий трек («Test & Recognise (Flume Edit)»); кнопка Next работает; очередь 4 трека |
| Save альбом | кнопка стала «Saved»; альбом появился в My Music → Albums; состояние сохраняется в `library.json` |
| Лайк трека | сердечко в плеере/строке/Now Playing стало заполненным; трек появился в My Music → Tracks («1 saved track · stored locally») |
| Queue | страница «Playback queue», 4 трека, текущий подсвечен, «local queue only, never synced» |
| Now Playing | большая обложка, название/артист, ссылки Go to album/My Music, seek, shuffle/prev/play/next/repeat/queue, 30-SECOND PREVIEW |
| Stations | 8 локальных миксов (Pop, Rock, Hip-hop, Electronic, Chill, Jazz, Indie, Russian hits); Pop → поиск → очередь 20 треков, shuffle включён, заиграло «Soda Pop»; баннер про отказ от Rotor feedback |
| Podcasts and books | каталог загрузился: полки «Подкасты для летних радостей», «Чарт подкастов», «Чарт аудиокниг» и др.; карточки открываются |
| Account (anonymous) | две формы входа: Device Flow и существующий токен; список «What never leaves this device» |
| Device Flow UI | «Get sign-in code» → панель с одноразовым кодом; **Copy code** и **Cancel** активны; Cancel скрыл панель, вернулась кнопка получения кода; вход не завершался; код не сохранён в отчётах/скриншотах |
| Settings → Test connection | `Connection OK · 200 · 64 ms · anonymous. Proxy: System: via http://127.0.0.1:10808` (ещё один прогон — 193 ms) |
| Settings → тема | System → Light: интерфейс мгновенно переключился (светлый фон, тёмный текст), тост «Light theme applied»; Dark → снова тёмная; перезапуск не требовался |
| Settings → Custom | введён `http://127.0.0.1:1`, выбран Custom: текущий транспорт «Custom proxy», через ~5 с `Connection failed: Network error calling GET /account/status: … (127.0.0.1:1)`; приложение осталось работоспособным, **прямого fallback не произошло** |
| Возврат на System | «System proxy» → `Connection OK · 200 · 193 ms · anonymous. Proxy: System: via http://127.0.0.1:10808`; системный прокси снова используется |
| Разворачивание / панель задач | экран 1920×1080, рабочая область 1920×1030: исходное окно `1775×1000` (73, 15); Maximize → `1920×1030` (0, 0); Restore → `1775×1000` (73, 15). Нижние 50 px (панель задач) не перекрываются; повторный цикл даёт те же границы |
| Privacy & network | 8 allowed / 0 blocked; строки: `account/status`, `oauth.yandex.ru/device/code` (POST), `non-music/catalogue`, `albums/…/with-tracks`, `search`, `landing3/chart`, `feed`; только время/метод/хост/путь/статус/мс; allowlist и «Never sent» отображаются; лог очищается кнопкой |
| My Music: Albums / Playlists | Albums: 1 сохранённый альбом; Playlists: empty state; вкладки работают |
| My files | «Add music» → стандартный OpenFileDialog → выбран `tests/fixtures/hello-tone.wav` → строка `hello-tone / Local file`, «1 local file · played from disk»; Play all → заиграл локальный WAV (0:01/0:01); тост «1 local file added — nothing is uploaded» |
| Закрытие | кнопка Close → процесс завершился, `dotnet` job exit code 0; error.log отсутствует |
| Release из `dist/` | отдельный запуск `dotnet dist\CDiezMusic\CDiezMusic.dll` → Home загрузился; Close → exit 0 |
| Settings → Optional server features (anonymous) | карточка «Optional server features», бейдж `SIGN-IN REQUIRED`, `ALL OFF · STRICT MODE`, 3 переключателя `OFF` и disabled, подсказка «Sign in from Profile…»; экран `settings-optional-features.webp` |

### 3.1. Opt-in серверные функции: живая проверка

Проверка выполнялась на **изолированной копии** данных существующей сессии владельца (`YM_DATA_DIR`
указывал на временный каталог; исходный `%LocalAppData%\CDiezMusic` не изменялся). Копия удалена
после теста; логин/код не вводились, аккаунт не менялся.

| Сценарий | Наблюдаемый результат |
|---|---|
| Signed-in Settings, все выключено | переключатели активны, `ALL OFF · STRICT MODE`; `Server sync` = OFF, `Recommendations` = OFF, `Listening activity` = OFF (disabled, «enable recommendations first») |
| Включить «Personalized recommendations» | `1 OF 3 ENABLED`, бейдж в шапке `Opt-in features ON`, статус «On · personal Home feed and 'More like this' suggestions…», Listening activity стала доступна, Server sync остался OFF; тост/сообщение показаны |
| Home после включения рекомендаций | `Personalized for you` (вместо `Shared discovery feed`), персональные полки загрузились; запрос `/feed` ушёл с токеном |
| Воспроизведение трека из чарта | полноценный трек (FULL TRACK, 2:48), кнопка Pause, автопереход; в Now Playing появилась секция `More like this` / `OPT-IN RECOMMENDATIONS` и 6 похожих треков (`GET /tracks/{id}/similar` вернул 200); скриншот `now-playing-similar.webp` (боковая панель с именем аккаунта обрезана) |
| Включить «Server library & playlist sync» при **пустой** локальной библиотеке | локальный `library.json` отсутствовал → первичный push пуст (0 элементов); выполнены read-only GET/batch; статус `On · last sync 16:29 · … liked tracks, 0 albums, 0 artists, 0 saved playlists, 1 own playlists`, счётчик аудита `26 requests · 0 blocked`; like-мутации не отправлялись |
| My Music → Playlists после sync | `1 own · synced with Yandex`, секция «Your playlists on Yandex» с карточкой собственного плейлиста; владельческая запись не лайкается |
| Listening activity | **не включалась** на реальном аккаунте; `/play-audio` в этом UI-прогоне не отправлялся; проверен только оффлайн |
| Privacy (strict) | `FIREWALL ACTIVE`, `Strict`, «Allowed API calls this session», обновлённый список «Never sent to Yandex»; статический текст «No playback reporting» показывается только при выключенных опциях |
| Account | обновлённые «Privacy guardrails» и «What sign-in unlocks»; `account.webp`, `settings-optional-features.webp`, `privacy.webp` пересняты на финальной сборке |

Скриншоты (сняты с работающего WPF-приложения через CUA; это не макеты):

- [home-dark.webp](screenshots/home-dark.webp), [home-light.webp](screenshots/home-light.webp)
- [home-maximized.webp](screenshots/home-maximized.webp) — окно после исправленного разворачивания (1920×1030)
- [search-all.webp](screenshots/search-all.webp)
- [album-detail.webp](screenshots/album-detail.webp), [album-playing.webp](screenshots/album-playing.webp)
- [now-playing.webp](screenshots/now-playing.webp), [now-playing-similar.webp](screenshots/now-playing-similar.webp) — «More like this» (opt-in; боковая панель обрезана)
- [stations.webp](screenshots/stations.webp), [podcasts.webp](screenshots/podcasts.webp)
- [settings-optional-features.webp](screenshots/settings-optional-features.webp), [settings-dark.webp](screenshots/settings-dark.webp), [privacy.webp](screenshots/privacy.webp)
- [account.webp](screenshots/account.webp), [my-files.webp](screenshots/my-files.webp)

## 4. Наблюдение оригинала (для сравнения)

1. Оригинальное UWP-приложение запущено в том же профиле с тем же прокси. На всех посещённых страницах
   (Main, Stations, Podcasts and books, Tracks, Albums, Artists, Playlists, My files, Settings,
   Account) — `Connection problems` / `Check your internet connection` / `Repeat`.
2. При этом:
   - `ProxyEnable=1`, `ProxyServer=127.0.0.1:10808`;
   - Python urllib через прокси получает API и сайт;
   - WPF-реконструкция через тот же прокси получает 200 и играет превью.
3. Это исключает неверную настройку прокси/отсутствие интернета и подтверждает, что проблема
   специфична для UWP-оригинала. Точная причина (loopback isolation) — ведущая гипотеза, см.
   [REVERSE-ENGINEERING.md](REVERSE-ENGINEERING.md#3-прокси-баг-что-доказано-что-выведено).

## 5. Что не проверено

- OAuth Device Flow до успешного получения токена не проверялся: проверены запрос кода, ожидание,
  отмена и обработка pending. Вход выполнил владелец; на изолированной копии его сессии проверены
  полный трек, персональная лента и similar. Для нового токена полный трек не проверялся.
- **Запись в аккаунт не проверялась живьём**: like/save/remove, `/play-audio`, первичный push локальных
  избранных и sync-запись проверены только оффлайн (fake transport). На реальном аккаунте выполнялись
  только read-only рекомендации и чтение библиотеки (push был пуст, т.к. локальная библиотека
  отсутствовала). Перед использованием на «боевом» аккаунте см. чек-лист в
  [optional-sync-research.md](../reverse-engineering/api/optional-sync-research.md).
- `Direct`-режим: в данной сети прямое подключение к Yandex, вероятно, недоступно; отдельно не
  тестировался, чтобы не менять сетевые настройки. Проверены System и заведомо недоступный Custom
  (fail-closed). Ошибка unreachable proxy без direct-fallback покрыта Core-тестом.
- PAC/AutoConfigURL не исполняется; в этом профиле PAC отсутствует.
- Официальные станции/радио, `/landing3`, rotor/My Wave, лирика, эквалайзер, оплата/Plus,
  HLS/офлайн-загрузка полных треков, подсказки поиска — вне объёма реализации (осознанно).
  Создание/редактирование/удаление собственных плейлистов и изменение их треков не входили в объём
  v1.2.0; они добавлены в v2.1.0 (см. раздел выше).
- Исходный loopback-баг не подтверждён через `CheckNetIsolation` (требует admin).
- Ошибки отдельных экранов оригинала не проверялись, т.к. все они были закрыты общим error state;
  их структура восстановлена по XAML/ресурсам.

### Регрессия: разворачивание и панель задач

Причина: `WindowStyle=None` в WPF при `WindowState=Maximized` разворачивает borderless-окно на весь
монитор (`rcMonitor`), а не на рабочую область (`rcWork`). Исправление — обработчик `WM_GETMINMAXINFO`
в [WindowMaximizeFix.cs](../src/CDiezMusic.Wpf/Helpers/WindowMaximizeFix.cs), плюс ограничение
начального размера по `SystemParameters.WorkArea`. Проверка выполнена на Release-сборке через UIA:

| Состояние | Границы окна (физ. px, DPI 125%) | Рабочая область |
|---|---|---|
| Исходное | x=73, y=15, w=1775, h=1000 | 1920×1030, taskbar 50 px снизу |
| Maximize | x=0, y=0, w=1920, h=1030 | панель задач остаётся видимой |
| Restore | x=73, y=15, w=1775, h=1000 | — |
| Maximize повторно | x=0, y=0, w=1920, h=1030 | — |

`home-maximized.webp` — снимок окна после Maximize; CUA захватывает только окно приложения, поэтому
панель задач на нём не видна, но граница `h=1030` при экране `1080` и `y=0` оставляет её 50 px.

### Персонализация главной страницы (v1.2.0)

**Симптом:** при включённых рекомендациях и валидной авторизации главная показывала общий чарт и
«New releases»; персональные плейлисты не появлялись.

**Причина (подтверждена живым ответом `/feed` с OAuth, read-only):**

- в аутентифицированном `/feed` есть массив `generatedPlaylists` из 4 обёрток
  `{type, ready, notify, data:{playlist…}}` — «Премьера», «Дежавю», «Мой 2026», «Плейлист дня».
  Модель `FeedResult.GeneratedPlaylists` была `List<Playlist>`, поэтому обёртки терялись (`Title` пустые);
  `HomeData`/`HomeViewModel` их вообще не отображали;
- `title` событий ленты — rich-text массивы `[{type,text}, {type:"genre",text:"…",name:"dance"}, …]`;
  `TolerantStringConverter` склеивал и `text`, и технический `name`, получая
  «Нравится danceтанцевальная музыка?…»;
- `HomeViewModel` брал только первую трековую и первую альбомную полку и подписывал их жёстко
  «New releases» / «TOP 10», из-за чего персонализированные подборки выглядели общими; блок `Playlists`
  в HomeView отсутствовал.

**Исправлено:**

- добавлен `GeneratedPlaylistEntry` (`Type/Ready/Notify/Data`), `HomeData.GeneratedPlaylists` заполняется
  только `ready != false` и непустыми `data.title`;
- rich-text конвертер выбирает одно приоритетное поле (`text` → `title` → `name` → `value`) вместо
  конкатенации, поэтому заголовки чистые: «Электроника: новые поступления», «Ария: вы ещё не слушали эти
  треки», «Нравится танцевальная музыка? А это слышали?»;
- Home получил секцию **Made for you** с карточками персональных плейлистов, привязку реальных заголовков
  трек/альбом-полок, подзаголовок «Picked for you from your listening» и бейдж **FOR YOU**;
- добавлен тест `models: authenticated feed rich titles + generatedPlaylists personalization`;
  полный прогон — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live).

**Живая проверка UI** (изолированная копия сессии владельца; `RecommendationsEnabled=true`,
`ServerSyncEnabled=false`, `ListeningActivityEnabled=false`): Home показал
`Personalized for you`, **Made for you** с «Премьера», «Дежавю», «Мой 2026», «Плейлист дня»;
заголовок «Электроника: новые поступления» + «Picked for you from your listening»; полку
«Нравится танцевальная музыка? А это слышали?» с бейджем **FOR YOU**. Карточка «Плейлист дня»
открылась: 60 треков, 3 ч 57 мин, Play playlist/Shuffle, список треков загружен; endpoint
`/playlist/ps.<uuid>` вернул 200 (55 312 символов). Скриншот:
[home-personalized.webp](screenshots/home-personalized.webp) (боковая панель с именем аккаунта обрезана).
Тестовая копия сессии и пробный каталог удалены; реальные данные не изменялись.

Ограничение: глобальный hero-блок и чарты остаются общими; персонализация находится в секции
**Made for you** и персональных полках сразу под hero. В текущем Home показывается первая трековая и
первая альбомная персональная полка (плюс 4 персональных плейлиста), а не все 14 полок ленты.

### Восстановление последней вкладки и места воспроизведения (v1.3.0)

**Что проверялось:** после перезапуска приложение должно вернуть последнюю вкладку сайдбара и последнее
место воспроизведения — очередь, текущий трек, позицию, shuffle/repeat и контекст; плеер должен быть на
паузе (без автозапуска), а восстановление — не обращаться к сети за аудио.

**Состав:** Core `AppStateStore` (`state.json`, атомарная запись, устойчивость к повреждению);
`MainViewModel` сохраняет/восстанавливает вкладку; `AudioPlayerService.RestorePausedAsync` открывает
локальный кэш на паузе, `PlayerViewModel` сохраняет снимок при смене трека/очереди, паузе/Play,
shuffle/repeat, автопереходе, раз в ~10 с во время игры и в `SaveOnClose()`.

**Core-тесты:** `state: last tab + playback snapshot roundtrip, atomic write, corrupt/normalization`
проверяет LastTab, очередь из двух треков, index/order/orderPosition, shuffle/repeat, context, позицию
42.5 с, отсутствие `.tmp`-файлов, повреждённый JSON → defaults, восстановление после последующего Save,
а также нормализацию некорректных index/order/repeat/NaN/бесконечности. Полный прогон —
**37 passed, 0 failed, 0 skipped** (28 offline + 9 live).

**E2E в UI** (свежий изолированный `YM_DATA_DIR`, анонимный режим, 30-секундные превью; реальные данные
не использовались):

1. Запуск → Home; нажата **Play chart**; трек «Нас укроет ночь» играл, очередь 12, UI `0:07 / 0:30`.
   Закрытие через кнопку окна → `state.json`: `LastTab=home`, `Queue=12`, `Index=0`, `OrderPosition=0`,
   `Context="Yandex Music Chart"`, `Position=14.39`, `Duration=30.07`, один файл аудио-кэша.
2. Повторный запуск с тем же каталогом → окно `Нас укроет ночь — Yandex Music`, нижний плеер:
   кнопка **Play** (не Pause), `0:14 / 0:30`, очередь 12. Нажатие **Play** → через ~2.8 с `0:18 / 0:30`:
   воспроизведение продолжилось с сохранённого места, а не с нуля.
3. Переход на вкладку **Playlists** во время игры; трек дошёл до конца и автопереходом сменился на
   «ДИНАСТИЯ»; закрытие. `state.json`: `LastTab=playlists`, `Queue=12`, `Index=1`, `OrderPosition=1`,
   `Position=3.13`.
4. Повторный запуск → открыта вкладка **Playlists** (выделена в сайдбаре, «Nothing here yet»), окно
   `ДИНАСТИЯ — Yandex Music`, нижний плеер на паузе: **Play**, `0:03 / 0:30`, очередь 12. Закрытие →
   `LastTab=playlists` и позиция 3.13 сохранены повторно.

Скриншот: [session-restore.webp](screenshots/session-restore.webp) (вкладка Playlists и трек на паузе
после перезапуска; аккаунт анонимный). Тестовый каталог `.tmp-session-test` и извлечённый single-file
кэш удалены; `%LOCALAPPDATA%\CDiezMusic` не изменялся.

**Ограничения проверки:** E2E выполнен на анонимных 30-секундных превью; полный трек и локальный файл
идут через тот же `AudioPlayerService`, но отдельно в этом прогоне не восстанавливались (локальный файл
сопоставляется по `local:`-id и пути из локальной библиотеки; для отсутствующего кэша плеер остаётся
пустым, снимок не затирается). Восстанавливаются только вкладки сайдбара, не глубокая навигация и не
поисковый запрос; радио-очереди и история не сохраняются.

### Окно и большие списки композиций (v1.4.0)

**Геометрия окна.** В `AppState` добавлен `WindowPlacement` (`Left/Top/Width/Height` в DIP,
`HasBounds`, `IsMaximized`); `MainWindow` сохраняет нормальные границы c debounce 450 мс на
`LocationChanged`/`SizeChanged`/`StateChanged` и синхронно в `Closing`, а восстанавливает их до первого
показа с проверкой `WorkArea`/виртуального экрана. Core-тест `state: last tab + playback snapshot...`
дополнительно проверяет roundtrip отрицательных координат (второй монитор), `IsMaximized`, отказ от
NaN/нулевой ширины и сброс флага разворота.

E2E на изолированном `YM_DATA_DIR` (125% DPI, экран 1920×1080, виртуальные координаты 1536×824):

| Шаг | Фактический результат |
|---|---|
| Первый запуск без `state.json` | окно центрируется, `1420×800`; сохраняется после закрытия |
| `state.json`: `Left=100, Top=60, Width=1300, Height=750` | после запуска `GetWindowRect` = `100,60,1300,750`; `Window` в state не изменился |
| Развернуть (Win32 `SW_MAXIMIZE`), закрыть, запустить снова | окно стартует развёрнутым (`0,0,1536,824`); в state `IsMaximized=true` и нормальные границы `100,60,1300,750.4` |
| «Восстановить» после этого запуска, закрыть | окно возвращается к `100,60,1300,750`; в state `IsMaximized=false` |
| `state.json`: `Left=5000, Top=5000, Width=1200, Height=700` | окно поднято в рабочую область: `336,124,1200,700` |
| Сохранённые `140,90.4,1500,824` (не помещается в 1536×824) | окно вписано в рабочую область: `36,16,1500,808` — проверка «монитор исчез/рабочая область меньше» |

**Виртуализация треков.** `Controls/VirtualizingTrackList` (WPF `ListView` +
`VirtualizingStackPanel`, recycling, page cache, pixel scroll, заголовок первым элементом) заменил
`ScrollViewer → StackPanel → ItemsControl` в `MyTracksView`, `PlaylistView`, `AlbumView`, `QueueView`.
Оригинал использует UWP `ListView`/`StickyHeaderListView` (`CurrentTracks`, `TrackTemplateSelector`),
т.е. UI-виртуализацию. Замеры — на изолированном временном каталоге с копией реальной библиотеки
(431 liked-трек) и публичным плейлистом на 465 треков; использован opt-in `YM_PERF_LOG=1`
(метки/мс в `perf.log`, без названий/токенов/URL).

| Метрика | До (ScrollViewer+ItemsControl) | После (ListView) |
|---|---|---|
| My Tracks, 431 трек: `nav-idle:tracks` (навигация → Dispatcher idle после первого layout) | **5 968.3 мс** | **418.9 мс** и **569.2 мс** в двух прогонах (~10–14×) |
| `my-tracks:reload` (создание 431 `TrackItemViewModel`) | — | 3.0–5.6 мс |
| UIA-дерево 431 трека: размер / чтение | 361 993 символа / 15.2 с | 23 230 символов / ~1.55 с |
| 465-трековый плейлист (`Плейлист выходного дня`): сеть / `playlist:apply` / `page-load` / `page-idle` | не замерялось | ~850 мс / 85.4 мс / 969.3 мс / 1 134.5 мс |
| Queue на 431 трек | — | UIA-дерево 24 193 символа; в кадре только видимые строки |

`nav-idle` — время самого приложения до опустошения очереди Dispatcher после навигации (включает
layout/первый рендер; не включает UI Automation). UIA-время — замеры CUA и включает накладные расходы
автоматизации, поэтому приведено отдельно. Визуально и в UIA в кадре только ~8–9 строк; после прокрутки
появляются следующие. Проверено: прокрутка My Tracks до нижних треков, клик по строке запускает
«This 1 is for the Ravers» (0:01/0:30, Pause, подсветка строки), открытие 465-трекового плейлиста
(`Tracks 465`, `465 tracks · 23 h 46 min`, 4 видимые строки), открытие очереди на 431 трек. 

Скриншоты: [my-tracks-virtualized.webp](screenshots/my-tracks-virtualized.webp),
[playlist-465.webp](screenshots/playlist-465.webp). Временные каталоги и копия библиотеки удалены;
реальная библиотека/сессия не изменялись.

Ограничения: заголовок не sticky; Home/Artist/Search/My files не виртуализированы; сеть по-прежнему
получает весь плейлист одним ответом; UI Automation видит только реализованные строки. 

### Исправление выбора трека после восстановления и плашки в меню (v1.5.0)

**Симптом владельца:** после запуска приложение воспроизводит только запомненную композицию, несмотря
на выбор другой; в сайдбаре лишняя плашка «DATA MINIMISED».

**Что найдено:**

- В `%LocalAppData%\CDiezMusic\logs\error.log` при запуске v1.4.0 — три
  `System.ArgumentOutOfRangeException (Parameter 'index')`:
  `MS.Internal.Data.CompositeCollectionView.GetItemAt` → `VirtualizingStackPanel.MeasureOverrideImpl`
  → … → `VirtualizingStackPanel.InitializeViewport` (19:24:33). В `state.json` на тот момент —
  `LastTab=tracks`, очередь 431, `Index=31`; `library.json` менялся в 19:24:30 (фоновая
  синхронизация/перезагрузка). Причина: `CompositeCollection` + `CollectionContainer` в
  `VirtualizingTrackList` не выдерживает `Tracks.Clear()` + Add 431 элемента, пока виртуализированный
  `ListView` жив; индексы CompositeCollectionView расходятся, строки/команды начинают работать со
  старым DataContext — выбор другого трека не запускает его.
- В v1.4.0 восстановление из кэша и новый `PlayQueue` могли пересекаться в `AudioPlayerService`
  (отмена `OpenAndWaitAsync` и позднее `MediaOpened`), что усиливало эффект «играет только запомненный».
- Плашка «DATA MINIMISED» — отдельный `<Border>` в нижней части `ScrollViewer` сайдбара в
  `MainWindow.xaml` (заголовок + текст «No analytics, no device fingerprint…»).

**Исправлено:**

1. `VirtualizingTrackList` переведён на собственный `ObservableCollection<object>` (header + треки)
   вместо `CompositeCollection`: Reset-загрузка coalesce в один отложенный Reset, одиночные
   Add/Remove/Move/Replace зеркалируются; `CompositeCollectionView` больше не участвует.
2. `AudioPlayerService`: `SemaphoreSlim` + версия операции для `PlayAsync`/`RestorePausedAsync`;
   новый выбор отменяет восстановление до старта новой загрузки, поздние continuation/MediaOpened не
   могут перетереть новый трек.
3. Удалён весь информационный блок «DATA MINIMISED» из сайдбара; Privacy dashboard и документация
   сохранены. Обновлены `home-dark.webp` и `my-tracks-virtualized.webp` (скриншоты без плашки);
   остальные старые скриншоты могут показывать удалённый блок — это отмечено в README.

**Проверка на изолированной копии** (`library.json` + `state.json` + `cache/audio` владельца,
431 трек, `Index=31`, восстановленный трек «Баю-баюшки-баю (2024 Remastered)», анонимно):

- после старта: плеер на паузе `0:02 / 1:31`, кнопка Play; нажатие Play → `0:05 / 1:31`
  (продолжение с места, не с нуля);
- **Play all** → `Parallax`, `0:02 / 0:30`, очередь «My Music — Tracks (431)»;
- реальный клик по другой строке после восстановления → `Bone` (и `MR Shady Tape` после reload);
  быстрый клик через ~1.5 с после появления окна → `Bone`;
- like/unlike (библиотека 431 → 430) при открытом My Tracks и играющем `Parallax` — список
  перезагружается, `error.log` не создаётся; клик после reload запускает `MR Shady Tape`;
- `state.json` после выбора: `Index=0`, `Title=Parallax`, `Order=[0,1,2,…]`,
  `Context="My Music — Tracks"`, `Position≈14.3`; после закрытия — штатно сохранён;
- в UIA-дереве и на скриншоте нет `DATA MINIMISED` / «No analytics, no device fingerprint»;
  сайдбар заканчивается Settings и аккаунтом.

Старые записи `error.log` от v1.4.0 остались в каталоге (не удалялись); новых записей после
исправления нет. `dotnet build CDiezMusic.sln -c Release` — 0 warnings / 0 errors; тесты —
**37 passed, 0 failed, 0 skipped** (28 offline + 9 live). Временные копии удалены; реальные
`library.json`/`state.json`/кэш не изменялись.

### Автопрокрутка к текущему треку (v3.2.3)

**Что добавлено.** В `AppSettings` — `AutoScrollToCurrentTrack` (по умолчанию `true`; старые
`settings.json` без поля получают ON), в **Settings → Playback** — переключатель **Auto-scroll to the
current track** с сохранением в `settings.json`. `PlaybackStateBus` получил событие `CurrentTrackChanged`
(срабатывает только при смене ID трека, не при pause/resume), `VirtualizingTrackList` —
`AutoScrollToCurrentTrack` (DP, привязан к `MainViewModel.AutoScrollToCurrentTrack`) и логику:
на Loaded/IsVisibleChanged/изменение ItemsSource/смену текущего трека найти `TrackItemViewModel` с
`Id == CurrentId` в **своём** `ItemsSource` и вызвать `ItemsHost.ScrollIntoView(target)`. Список не
двигается, если трека нет в нём, если контрол не загружен/не виден или если опция OFF. Сценарии:
Playlist, Album, My Tracks, Downloads, Queue (все на `VirtualizingTrackList`; Home/Search/Artist/My files
используют другие контейнеры и не менялись). Команды плеера, очередь, `state.json` не менялись; сетевых
запросов и эндпоинтов не добавлено.

**Проверка.** Сборка — 0 warnings / 0 errors; тесты — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live).
В `settings: defaults, roundtrip, normalization, corrupt file` добавлены проверки: значение по умолчанию
ON, сохранение/чтение `false` и возврат ON после `Reset`. UI-прогон: изолированная анонимная копия `CDiez`
(`YM_DATA_DIR`, `session.dat` удалён, sync/recs/listening OFF), обычное окно 1420×800, плейлист
«Публичный» (306 треков загружены через API):

- В `settings.json` до запуска поля `AutoScrollToCurrentTrack` не было — открытый Settings → Playback
  показал **ON**. Shuffle в плейлисте → заиграл `Can't Help Falling in Love` (Elvis Presley), список из
  положения «шапка + строки 1–4» перескочил к строкам 183–192; строка 192 (текущий трек) видна и
  подсвечена. **Next** → заиграл `Enter Sandman` (Metallica), список перешёл к строкам 20–29 со строкой
  20 (текущей) вверху. То есть автопрокрутка работает и при смене трека, и при открытии списка.
- Переключатель в Settings → Playback: клик → `OFF`, статус `Off · track lists keep your current scroll
  position`, тост `Auto-scroll to current track is OFF`; в `settings.json` записалось
  `"AutoScrollToCurrentTrack": false`.
- С выключенной опцией: повторно открытый плейлист остался наверху (шапка + строки 1–4), хотя играл
  `Rebel Yell`; **Next** → `Time, forward March!`, список **не** сдвинулся.
- После включения ON обратно и повторного открытия плейлиста список сам прокрутился к строкам 267–276 —
  текущий `Time, forward March!` (строка 276) виден и подсвечен.
- Сценарий «трека нет в списке»: при играющем `Living on My Own` (Freddie Mercury) открыт альбом
  «ФОП» (5 треков, текущего трека в нём нет) — AlbumView остался наверху (шапка и строки 1–4),
  автопрокрутки не произошло. На финальной сборке 3.2.3 повторно проверено открытие плейлиста с
  сохранённым на паузе `Как молоды мы были` → список открылся на строках 66–75 с текущей строкой 75;
  **Next** → `Heart Of Glass` (Blondie), список перешёл к строкам 200–209. В Settings отображается
  `Version 3.2.3`.
- `error.log` отсутствует; реальные каталоги данных не изменялись. Скриншоты:
  [settings-autoscroll.webp](screenshots/settings-autoscroll.webp) (карточка Playback, ON) и
  [autoscroll-current.webp](screenshots/autoscroll-current.webp) (список после Next).

Ограничение проверки: прямой клик по строке списка не использовался (CUA window-click не работает в
WPF); трек переключался через Shuffle/Next, которые проходят тот же `PlaybackStateBus`.

### Иконки групповых действий и подсветка Shuffle (v3.2.2)

**Что добавлено.** Групповые кнопки экспорта/загрузки получили иконки: **Export** / **Export all** —
дискета `IconSave`, **Download** / **Download all** — `IconDownload` (те же `OutlinePillButtonStyle`,
команды и подсказки). Иконки Play/Shuffle/Save уже были. Для подсветки добавлен
`Controls/ShuffleButton.cs` (`Button` с `IsActive` DP) и стили `ShufflePillButtonStyle`,
`ShuffleIconButtonStyle`, `ShuffleHeroButtonStyle`; все групповые Shuffle-кнопки в `MyTracksView`,
`DownloadsView`, `PlaylistView`, `AlbumView`, `ArtistView`, `QueueView`, `MyFilesView`, `HomeView`
(hero + popular + chart) и `SearchView` заменены на `ShuffleButton`, а `IsActive` привязан к
`Window.DataContext.Player.IsShuffleOn` (one-way). Сами Shuffle-команды, случайный выбор и порядок
очереди не менялись. В активном состоянии — `AccentSoftBrush` + `AccentBrush` для рамки и
иконки/текста; портретные `ToggleButton` в `PlayerControl`/`NowPlayingView` остались прежними.

**Проверка.** Сборка — 0 warnings / 0 errors; тесты — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live).
UI-прогон: изолированная анонимная копия `CDiez` (`YM_DATA_DIR`, `session.dat` удалён, sync/recs/listening
OFF, 431 трек и 1 свой плейлист), обычное окно 1420×800 DIP (не maximized; скриншоты 1708×962):

- **My Tracks:** в шапке Play all, Shuffle, Export all (дискета), Download all (стрелка загрузки). Групповой
  **Shuffle** (UIA Invoke) → плеер `Shuffle on`, кнопка получила акцентную рамку/текст/заливку, заиграл
  preview; затем **Play all** → `Shuffle off`, подсветка снята и у групповой кнопки, и у transport-переключателя.
- **Playlist «Публичный»:** Shuffle, Export (дискета), Download (стрелка), Save (сердце) — все с иконками;
  при переходе на плейлист с включённым shuffle его Shuffle-кнопка сразу подсвечена; запуск Shuffle в
  плейлисте → `Shuffle on`, заиграл preview из плейлиста. `Rename`/`Delete` не менялись и при sync OFF скрыты.
- **Home:** при возврате с включённым флагом hero-кнопка Shuffle подсвечена; **Play chart** → `Shuffle off`,
  подсветка hero и transport снята. Inactive-состояние hero-кнопки совпадает с прежним (белая иконка).
- `error.log` не создан; реальные каталоги данных не изменялись. Скриншоты: [shuffle-active.webp](screenshots/shuffle-active.webp)
  (активное состояние) и обновлённый [export-tracks.webp](screenshots/export-tracks.webp).

Прямой клик по transport-переключателю в этом прогоне не выполнялся (CUA `TogglePattern` у `ToggleButton`
меняет только `IsChecked` и не вызывает `Command`); переходы флага проверены через групповой Shuffle
(true) и Play all / Play chart (false). Подсветка привязана к тому же `IsShuffleOn`, на который уже
опираются `PlayerControl` и `NowPlayingView`.

### Значок дискеты для экспорта (v3.2.1)

**Что изменено.** В `Controls/TrackRow.xaml` нарисованная стрелка вниз заменена на ресурс `IconSave`
из `Styles/Icons.xaml` — контурную дискету (корпус со срезанным верхним углом, шторка и нижняя этикетка).
Размер 17×17, `StrokeThickness=1.8`, скруглённые концы/стыки; кисть по-прежнему берётся из `Foreground`
кнопки. Обработчик `OnExportClick`, подсказка «Export track to folder…» и текстовые кнопки **Export all** /
**Export** в шапках не менялись. Версия поднята до 3.2.1.

**Проверка.** Сборка — 0 warnings / 0 errors; тесты — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live).
UI-прогон на изолированной анонимной копии `CDiez` (`YM_DATA_DIR`, `library.json` сокращён до двух треков
Parallax/Bone, `session.dat` удалён, sync/recs/listening OFF): на экране 1792×961 обе строки показывают
дискету вместо стрелки, `error.log` не создан. Скриншот
[export-tracks.webp](screenshots/export-tracks.webp) переснят. Нажатие на дискету Parallax (UIA Invoke,
`YM_EXPORT_DIR` вместо диалога) дало тост `Exported preview → Nite Fleit, False Persona - Parallax.mp3` и
файл `Nite Fleit, False Persona - Parallax.mp3` (480 653 байт); то есть изменилась только иконка, экспорт
работает как раньше. Повторное нажатие на финальной сборке 3.2.1 создало `Nite Fleit, False Persona -
Parallax (2).mp3` (480 653 байт) — существующий файл не перезаписан; Settings показывает `Version 3.2.1`.
Реальные каталоги данных не изменялись; временные копии удалены.

### Массовое скачивание для offline (v3.2.0)

**Что добавлено.** App-managed offline-хранилище `%LocalAppData%\CDiezMusic\offline` (`index.json` +
`track-{id}.{ext}`), отдельно от evictable-кэша; `OfflineStore` (Core) и `OfflineDownloadService` (WPF:
полный `GetExportSourceAsync` → проверка `!preview` → атомарная копия → `RegisterLocalFile`);
`Download all` в My Tracks, `Download` в Playlist, иконка ↓/✓ в `TrackRow`; сайдбар **Downloads** с
`DownloadsViewModel/View` (список, размер, путь, Play all/Shuffle, удаление с подтверждением).
Загрузка разрешена только для входа с правом на полный трек; preview не сохраняется как offline.
`OfflineStore` не хранит токены/подписанные URL; путь файла всегда basename внутри offline-папки.

**Проверка.** Оффлайн-тест `offline: download index roundtrip, dedupe, removal, missing/corrupt fallbacks`
(всего **37 passed, 0 failed, 0 skipped** — 28 offline + 9 live): roundtrip индекса, дедупликация,
удаление, скрытие отсутствующих файлов, пустой store при повреждённом index. E2E на изолированной копии
(вход + Plus, 2 трека, full-кэш): **Download all** → в `offline` появились `track-39956343.mp3`
(10 261 942 байт) и `track-92314502.mp3` (12 001 698 байт) + `index.json`; страница **Downloads**:
`2 tracks · 21,2 MB · available offline`, Play all → `Bone — C-Diez Music`, `0:02 / 4:16`, Pause; иконки
строк стали ✓; `error.log` нет. Воспроизведение идёт через зарегистрированный локальный файл
(`_localFiles` проверяется до сети). Проверка с отключённой сетью (недоступный прокси) в этом прогоне не
выполнялась; код offline-пути не обращается к сети. Отдельно проверены `offline.json`/файлы, удаление
через UI не кликалось (подтверждение MessageBox); юнит-тесты покрывают Remove.

### Экспорт музыки в выбранную папку (v3.1.0)

**Что добавлено.** Кнопка экспорта (стрелка вниз) в каждой строке `TrackRow`; **Export all** в
My Tracks; **Export** в шапке Playlist/Album. Нативный `OpenFolderDialog`; последняя папка
сохраняется в `settings.json` → `ExportDirectory`. Для автоматизации папка задаётся `YM_EXPORT_DIR`.
Экспортируется доступное аудио: полный трек, если аккаунт может его играть, иначе ~30-секундный
превью (в тосте явно `preview`). Используется существующий путь `ResolveStreamAsync`/
`DownloadStreamAsync`; новых эндпоинтов нет. Имя — `Artist - Title.ext` (санитайзинг, очистка `..`,
лимит длины, известные расширения); существующие файлы не перезаписываются — ` (2)`, ` (3)`…;
`ExportNaming.CopyToUniqueFile` копирует байты без изменений и пишет только в выбранную папку.
Обложка/теги не встраиваются; экспортированные файлы не добавляются в My files; пакетный экспорт
последовательный, прогресс тостами, без отмены.

**Проверка:**

- Новый offline-тест `export: safe Artist - Title names, unique destination copy, no overwrite`:
  очистка `/\:*?"<>|`, `..`, fallback-имена, нормализация расширений, совпадение байтов, ` (2)`/` (3)`
  без перезаписи, защита от path traversal в переданном имени. Тесты — **37 passed, 0 failed,
  0 skipped** (28 offline + 9 live); сборка 0 warnings / 0 errors.
- **Анонимный E2E** (`YM_DATA_DIR`, 2 трека Parallax/Bone, `YM_EXPORT_DIR` = временная папка):
  Export all → `Exported 2 of 2 tracks to … · 2 previews`; созданы
  `Nite Fleit, False Persona - Parallax.mp3` и `SCB - Bone.mp3` по 480 653 байт (совпадают с
  preview-кэшем); затем кнопка экспорта строки → `Exported preview → Nite Fleit, False Persona -
  Parallax (2).mp3` (существующий файл не перезаписан). `error.log` нет.
- **Вход + Plus, изолированная копия** сессии (`sync/recs/listening` OFF; только чтение
  account/status): Export all → `Parallax.mp3` 12 001 698 байт и `Bone.mp3` 10 261 942 байт — полные
  треки из full-кэша, без `preview`; `ExportDirectory` сохранён в `settings.json`; `error.log` нет;
  записи в аккаунт не было.
- UI-проверка: в My Tracks видны кнопка **Export all** и иконки экспорта в строках; в Playlist/Album —
  кнопка **Export**. Путь с нативным диалогом выбора папки вручную не кликался (использован
  `YM_EXPORT_DIR`); сам диалог — стандартный `Microsoft.Win32.OpenFolderDialog`.

**Ограничения:** полный трек только при доступном полном потоке (вход/Plus), иначе превью; нет выбора
качества/формата, обложек/тегов, отмены пакета; при сбое отдельного трека пакет продолжает работу и
показывает число ошибок. Экспортируются только байты, которые клиент вправе воспроизвести; права на
использование — на пользователе.

### CDiezMusic: возвращение Music в название (v3.0.0)

**Что изменено.** Приложение — **C-Diez Music** / «Си-Диез Music»; решение — `CDiezMusic.sln`,
проекты — `CDiezMusic.Core`, `CDiezMusic.Wpf`, `CDiezMusic.Core.Tests`; сборки — `CDiezMusic.exe`,
`CDiezMusic.dll`, `CDiezMusic.Core.dll`; пространства имён — `CDiezMusic.*`; скрипты/профиль/лаунчер —
`Run-CDiezMusic.cmd`, `dist\CDiezMusic\`, `dist\CDiezMusic-singlefile\`. Title bar/окно/Settings —
«C-Diez Music» + бейдж `C#`; слоган *Music in C#*; баннер перегенерирован (wordmark «C-Diez Music»,
подпись «Си-Диез Music»); знак логотипа не менялся. `User-Agent` — `CDiezMusic/3.0`, OAuth
`device_name` — `CDiezMusic`.

**Миграция данных.** Новый каталог — `%LocalAppData%\CDiezMusic`. Источник: `%LocalAppData%\CDiez`
(v2.x), при его отсутствии — `%LocalAppData%\YandexMusicWpf`. Копируются `settings.json`,
`library.json`, `session.dat`, `state.json`, `cache`; логи не копируются; оба старых каталога не
изменяются/не удаляются. Если `CDiezMusic` уже непуст — миграция пропускается (без merge).
`YM_DATA_DIR` отключает миграцию, `YM_LEGACY_DATA_DIR`+`YM_DATA_DIR` задают каталоги для теста.
Unit-тест `brand: legacy CDiez / YandexMusicWpf data copied once to CDiezMusic (migration)` проверяет
перенос из `CDiez`, fallback из `YandexMusicWpf`, отсутствие логов, неизменность источника, пропуск
при непустой цели и имена папок.

**Проверка.** Изолированная копия текущих реальных данных `CDiez` (431 трек, сессия, state, кэш;
sync/recs/listening в тесте OFF) → запуск `CDiezMusic.dll` с `YM_DATA_DIR`+`YM_LEGACY_DATA_DIR`:
в новом каталоге появились 5 элементов и 554 файла кэша; заголовок окна —
`LOUD BOYZ (feat. ЛАУД) — C-Diez Music` (восстановленное состояние перенесено); title bar —
«C-Diez Music» + `C#`; Settings — `C-Diez Music`, `Music in C# · Си-Диез Music`, `Version 3.0.0`,
путь токена `%LocalAppData%\CDiezMusic\session.dat`; `error.log` нет. Single-file **3.0.0** с
аналогичной legacy-копией: миграция, 554 файла кэша, окно `LOUD BOYZ (feat. ЛАУД) — C-Diez Music`,
чистое закрытие, `error.log` нет. Реальные `%LocalAppData%\CDiez` (558 файлов) и
`%LocalAppData%\YandexMusicWpf` (549) не изменялись. Реальный `%LocalAppData%\CDiezMusic` уже
существовал (558 файлов, создан вне этой проверки — по-видимому, вашим запуском) и не изменялся;
экспортные тесты использовали только `YM_DATA_DIR`. После смены `device_name` существующая сессия работает;
новый device появится только при новом входе.

Сборка — 0 warnings / 0 errors; полный прогон — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live).
Во время одного промежуточного прогона живой `/search` вернул временный HTTP 429; после паузы полный
прогон прошёл 35/35. Скриншот миграции — [my-tracks-migrated.webp](screenshots/my-tracks-migrated.webp);
остальные скриншоты в README сняты до v3.0.0 (в title bar ещё «C-Diez»).

### Тексты следуют за фактическим режимом синхронизации (v2.1.1)

**Проблема:** баннер на My Tracks всегда показывал «Local favorites · stored only on this computer
· never uploaded or synced to Yandex», даже когда opt-in «Server library & playlist sync» включён
и лайки/плейлисты уже синхронизируются; счётчики My Tracks/Albums/Artists и карточка в Account
также утверждали «stored locally / stay local» при включённом sync.

**Что изменено:** `MyMusicPageViewModel` подписан на `ServerFeaturesChanged`, поэтому тексты
обновляются сразу при переключении настроек. `MyTracksViewModel.FavoritesBannerText` выбирает
зелёный локальный баннер (иконка замка) только при `ServerSyncActive == false`; при включённом sync
показывается жёлтый баннер с иконкой обновления: «Server sync is ON · favorites, saved playlists and
your own playlists are synced with Yandex», а счётчик — `N saved tracks · synced with Yandex`.
Аналогично: пустое состояние My Tracks, счётчики My Albums/My Artists. `AccountViewModel` отдаёт
динамические `FavoritesCardTitle`/`FavoritesCardText` («Local favorites stay local» ↔ «Favorites are
synced with Yandex»), подписи Storage & cache и список «Good to know» в Settings обновлены под
двустороннюю синхронизацию (включая редактирование своих плейлистов).

**Проверка UI:**

- **sync OFF** (анонимный запуск, изолированный `YM_DATA_DIR`, `LastTab=tracks`): UIA —
  `431 saved tracks · stored locally` и точный старый текст баннера «Local favorites · stored only
  on this computer · never uploaded or synced to Yandex»; зелёная иконка замка.
- **sync ON** (изолированная копия сессии, `ServerSyncEnabled=true`, `ServerSyncInitialized=true`,
  recommendations/listening OFF): после автосинхронизации (только GET; без записи) UIA —
  `431 saved tracks · synced with Yandex` и «Server sync is ON · favorites, saved playlists and your
  own playlists are synced with Yandex»; жёлтый баннер с иконкой обновления; `error.log` нет.
- **Динамика без перезапуска**: в Settings переключатель sync переведён ON→OFF (отключение не
  отправляет запросов) → при возврате в My Tracks сразу снова
  `431 saved tracks · stored locally` + локальный зелёный баннер; верхний бейдж сменился на
  `Strict privacy`. Повторное включение в тесте не выполнялось (оно вызвало бы push в аккаунт).
- **Account** (sync ON): карточка «Favorites are synced with Yandex» и текст о зеркалировании
  библиотеки/своих плейлистов при включённом sync; при OFF — «Local favorites stay local» и текст
  о локальном хранении.
- **Settings** (sync ON): «Good to know» описывает likes/saved/own playlists и server-first
  редактирование; подписи Storage & cache упоминают зеркалирование при opt-in.

Сборка — 0 warnings / 0 errors; тесты — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live).
Временные `.tmp-*` копии и `YM_DATA_DIR`-каталоги удалены; реальный аккаунт не изменялся.

### Двусторонняя синхронизация своих плейлистов (v2.1.0)

**Что добавлено.** При включённом opt-in «Server library & playlist sync» и входе в аккаунт
My Music → Playlists теперь позволяет **создать** плейлист (private по умолчанию; чекбокс Public →
public), **переименовать**, **удалить**, **добавить трек** через «+» в строке любого трека (меню
своих плейлистов) и **убрать трек** через «−» в открытом своём плейлисте. Лайки треков/альбомов/
артистов, сохранённые плейлисты и первичный push локальных избранных работают как раньше.

**Контракт и безопасность.** Только при `ServerSync=true` политика разрешает `POST
/users/{uid}/playlists/create`, `/{kind}/name`, `/{kind}/visibility`, `/{kind}/delete`,
`/{kind}/change` (в строгом режиме и при recommendations-only они по-прежнему запрещены). Все
мутации идут через `SendApiMutationAsync`: OAuth-токен, фиксированный `X-Yandex-Music-Client`, без
анонимного повтора и без device-заголовка. Формы: create `title`+`visibility`; name `value`; delete
без тела; change `kind`+`revision`+`diff` (JSON: `insert at/tracks[{id, albumId}]` или `delete
from/to`). Перед add/remove читается свежий `GET /users/{uid}/playlists/{kind}`, при HTTP 412 —
один повтор после перечитывания и пересчёта индекса. Локальная библиотека меняется только после
успеха сервера; own-only guard не даёт редактировать чужой/сохранённый плейлист.

**Тесты (in-memory fake transport; реальный аккаунт не затрагивался):**
`optional: own playlist create/rename/delete + add/remove tracks, revision retry, own-only guard`
проверяет: create (private + title/visibility/auth/client-header), rename (`value`), add (свежая
revision, `insert` в конец, обновление локального detail), duplicate add без change-запроса, remove
(`delete` [0,0], свежая revision), 412 → ровно один retry с перечитыванием, ошибку 500 при rename
(локальный title не меняется), запрет редактирования не-своего плейлиста до сетевого вызова, delete
(сервер → локально). Политика: create/name/visibility/delete/change разрешены только с sync,
запрещены по умолчанию и при recommendations-only; `DELETE` и cover-пути не разрешены. Полный
прогон — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live); сборка — 0 warnings / 0 errors.

**UI-проверка на изолированной копии сессии** (`YM_DATA_DIR`, sync ON + `ServerSyncInitialized`,
recommendations/listening OFF, `LastTab=playlists`; автосинхронизация выполнила только чтение
библиотеки/своих плейлистов; ни одной мутации не отправлялось):

- Playlists: `1 own · synced with Yandex`; поле имени, кнопка **Create playlist**, чекбокс **Public**;
  карточка своего плейлиста `Публичный` (311 треков); в tree — Edit, Create playlist, Public.
- пустое имя + Create playlist → тост `Enter a playlist name first.`, плейлист не создан, запроса нет;
- открыт `Публичный`: кнопки **Rename** и **Delete**, у строк — «+» (`Add to playlist (server sync)`)
  и «−» (`Remove from this playlist`), лайк; счётчик `311 tracks`;
- Rename → inline-редактор с `Публичный`, кнопками `Save name`/`Cancel`; Cancel возвращает Rename/Delete;
- «+» → меню с пунктом `Публичный`; меню закрыто Escape **без выбора** (мутации нет);
- `error.log` не создан; временная копия удалена.

**Не проверено live:** реальная запись в аккаунт (create/rename/delete/add/remove) — только
in-memory fake transport; на реальном аккаунте выполнялось лишь чтение (лайки/playlists) и UI без
мутаций. Для production-проверки нужен тестовый аккаунт или явное согласие владельца. Не реализованы:
reorder, изменение описания/обложки, смена visibility после создания, локальные (не серверные)
плейлисты, импорт.

### Ребрендинг v2.0.0–2.0.1: C-Diez Music / Си-Диез

**Что сделано:** приложение, решение и проекты переименованы в C-Diez Music / `CDiezMusic`; добавлены название,
логотип, иконка и брендированный title bar в жёлто-тёмной стилистике оригинала. 

- `CDiezMusic.sln`; проекты `src/CDiezMusic.Core/CDiezMusic.Core.csproj`, `src/CDiezMusic.Wpf/CDiezMusic.Wpf.csproj`,
  `tests/CDiezMusic.Core.Tests/CDiezMusic.Core.Tests.csproj`; сборки `CDiezMusic.dll`, `CDiezMusic.Core.dll`,
  EXE `CDiezMusic.exe`; namespace `CDiezMusic.*`; publish-профиль и скрипты обновлены.
- Логотип (v2.0.1): толстая **незамкнутая жёлтая окружность** — буква «C» (штрих 62 вместо 44),
  её разомкнутые концы в центре и справа перекрывает **красный диез** `#FF3B30`; тёмный диск и
  отдельная кремовая «C» убраны, фон прозрачный. Исходник
  [brand/logo.svg](brand/logo.svg), растры [brand/logo-512.png](brand/logo-512.png),
  баннер [brand/banner.webp](brand/banner.webp), описание — [brand/README.md](brand/README.md).
  В приложении: `Assets/logo.png` и `Assets/app.ico` (16–256). Title bar: логотип 24 px, `C-Diez Music`,
  бейдж `C#`; Settings: логотип 42 px, `C-Diez Music`, `Music in C# · Си-Диез`, `Version 2.0.1`.
- Данные: `%LocalAppData%\CDiezMusic` вместо `%LocalAppData%\YandexMusicWpf`. При первом запуске
  `AppPaths.MigrateLegacyDataIfNeeded()` (вызывается до создания каталогов, в `AppServices`) копирует
  `settings.json`, `library.json`, `session.dat`, `state.json` и `cache`; логи не копируются, старый
  каталог не удаляется. При `YM_DATA_DIR` миграция пропускается; для теста есть
  `YM_LEGACY_DATA_DIR` + `YM_DATA_DIR`. DPAPI-формат и fallback-энтропия совместимы со старыми
  токенами; `User-Agent` — `CDiezMusic/3.0`, OAuth `device_name` — `CDiezMusic`.
- Обновлены скриншоты `home-dark.webp`, `my-tracks-virtualized.webp` и
  `settings-optional-features.webp` (новый бренд, title bar и логотип v2.0.1, без плашки
  «DATA MINIMISED»); остальные старые скриншоты помечены в README как снятые до v2.0.0.

**Проверка миграции и UI** (изолированные каталоги; реальные каталоги на момент финальной проверки не
изменены — см. примечание ниже):

- legacy-копия: реальные `library.json`, `session.dat`, `settings.json`, `state.json`, `cache/audio`
  (431 трек, сохранённый индекс 31) + `cache/images`; настройки sync/recs/listening принудительно OFF
  в тестовой копии, чтобы не писать в аккаунт; 
- запуск `CDiezMusic.dll` с `YM_DATA_DIR=<новый>` и `YM_LEGACY_DATA_DIR=<legacy>`: в новом каталоге
  появились все 4 файла и 544 файла кэша; `logs/error.log` не копировался; заголовок окна —
  `Баю-баюшки-баю (2024 Remastered) — C-Diez Music`, восстановленная очередь/сессия работают; в UIA —
  `C-Diez Music`, `C#`, `Yandex Plus active` (сессия перенесена); Settings — `C-Diez Music`, `Version 2.0.1`,
  `Music in C# · Си-Диез`, `%LocalAppData%\CDiezMusic\session.dat`; 
- отдельный unit-тест `brand: legacy YandexMusicWpf data copied once to CDiezMusic (migration)` проверяет
  копирование файлов/кэша, отсутствие логов, неизменность старого каталога, повторный запуск без
  перезаписи и явные имена папок;
- сборка `dotnet build CDiezMusic.sln -c Release` — 0 warnings / 0 errors; тесты — **37 passed, 0 failed,
  0 skipped** (28 offline + 9 live). 

> **Примечание о ходе проверки.** Запуски без `YM_DATA_DIR`/`YM_LEGACY_DATA_DIR` (фоновые и, вероятно,
> пользовательские) создавали реальный `%LocalAppData%\CDiezMusic` (штатная миграция) и выполняли
> auto-sync библиотеки: `ServerSyncInitialized=true`, поэтому `pushLocalFirst=false` — только чтение
> сервера и замена локальных наборов, без записи в аккаунт; состав 431 трека и порядок совпали,
> обновились метаданные. В ходе отладки я удалял такие копии, приняв их за тестовые; старый каталог
> `%LocalAppData%\YandexMusicWpf` не изменялся (549 файлов). На момент сдачи реальный
> `%LocalAppData%\CDiezMusic` может присутствовать — это рабочие данные приложения; текущий каталог не
> удалялся. UI-проверки v2.1.0/v2.1.1 выполнялись только с `YM_DATA_DIR` (временные копии); реальный
> аккаунт не изменялся.

Ограничения: миграция одноразовая и не-merges при уже существующем непустом `%LocalAppData%\CDiezMusic`;
старые скриншоты v1.x показывают прежний бренд; класс `YandexMusicClient`, API-хосты и контентный
«Yandex Music Chart» оставлены как интеграция/контент сервиса. C-Diez Music не связан с Yandex.

### Автовоспроизведение по клику на композицию (v1.6.0)

**Что проверялось:** одиночный левый клик по строке трека должен сразу запускать именно его (как
кликабельный `TrackButton`/`IsItemClickEnabled` в оригинале), а не только выделять строку; повторный
или двойной клик по играющей строке не должен ставить паузу; кнопки лайка/артиста должны сохранять
свои действия.

**Реализация:** `TrackRow` слушает `PreviewMouseLeftButtonDown` (туннелирование до `ListViewItem`,
поэтому selection/захват мыши не перехватывают клик); клики внутри `ButtonBase` пропускаются.
`TrackItemViewModel.PlayCommand` → `IShell.PlayFromRow` → `PlayerViewModel.PlayFromRow`: другой трек —
`PlayQueue` (автозапуск), тот же на паузе — `Resume`, тот же играет/загружается — no-op. Прежний
`PlayOrToggle` (пауза по клику на строку) удалён; пауза — transport-кнопка/Space.

**Проверка на изолированной копии** (`library.json`/`state.json`/`cache/audio` владельца, 431 трек,
восстановленный «Баю-баюшки-баю (2024 Remastered)», пауза `0:02 / 1:31`; клики — реальной
DPI-aware мышью, координаты из UIA bounds):

| Действие | Результат |
|---|---|
| клик по названию `Parallax` | `Parallax — Yandex Music`, Pause, `0:05 / 0:30` (играет) |
| повторный клик по играющей строке `Parallax` | остаётся Pause, `0:17 / 0:30` — не пауза |
| клик по названию `Bone` | `Bone — Yandex Music`, Pause, `0:05 / 0:30` |
| двойной клик по `MR Shady Tape` | `MR Shady Tape — Yandex Music`, Pause, `0:05 / 0:30` (не пауза) |
| клик по лайку `Parallax` при играющем `MR Shady Tape` | список 431→430, `MR Shady Tape` играет `0:16 / 0:30`; `error.log` не создан |
| клик по кнопке артиста `SCB` | открыта страница `SCB` (Popular tracks/Albums), `MR Shady Tape` продолжает играть |

После клика `state.json` сохраняет выбранный трек (`Index/Order/Context`); `dotnet build` —
0 warnings / 0 errors, тесты — **37 passed, 0 failed, 0 skipped** (28 offline + 9 live). Временный
каталог удалён после проверки; реальные данные не изменялись.

Ограничение: активация строки клавишей Enter не добавлялась; клик — левая кнопка мыши (касание — как
мышь). Клик по имени артиста/лайку намеренно не запускает трек.

### Публикация single-file, self-contained

Добавлены publish profile `src/CDiezMusic.Wpf/Properties/PublishProfiles/SingleFile-win-x64.pubxml` и
скрипт `scripts/publish-singlefile.ps1` (+ `.cmd`-обёртка `Publish-SingleFile.cmd` для систем с
Restricted execution policy). Профиль: `SelfContained=true`, `RuntimeIdentifier=win-x64`,
`PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`,
`EnableCompressionInSingleFile=true`, `PublishTrimmed=false`, `DebugType=embedded`. `PublishReadyToRun`
не включён.

Результат:

| Что | Значение |
|---|---|
| `dist\CDiezMusic-singlefile\CDiezMusic.exe` | 66 639 493 байта (~63.6 МБ), **единственный файл** в папке |
| `dist\CDiezMusic-singlefile-3.2.3-win-x64.zip` | 61 062 148 байт (~58.2 МБ), содержит только `CDiezMusic.exe` |
| SHA-256 single-file zip | `5d8118d138ce43798dd7afab48648b18b3bff38e45f807af8c2e6dcd62ff8bc9` |
| `dist\CDiezMusic-3.2.3-win-x64.zip` | 859 079 байт (~839 КБ), 7 файлов внутри `CDiezMusic\` |
| SHA-256 framework-dependent zip | `434b078c96603fc4a2ebc708232bb76375502d1d5617aa31fcaeafff0acaf69a` |

**Пересборка v3.2.3 (автопрокрутка).** Framework-dependent пакет пересобран и проверен через CUA: см.
раздел v3.2.3 выше (Settings → Playback, `Version 3.2.3` в Settings, Playlist после Shuffle/Next и
повторного открытия, альбом без текущего трека). Single-file собран из того же исходника и запущен
напрямую с `DOTNET_ROOT=C:\nonexistent-dotnet` и `DOTNET_MULTILEVEL_LOOKUP=0` на отдельной копии
изолированных данных: процесс `CDiezMusic` ответил, окно
`Living on My Own (Single Edit) — C-Diez Music` появилось, `error.log` не создан, `CloseMainWindow`
завершил процесс штатно. CUA-доступ к single-file не запрашивался (внешний вид проверен на
framework-сборке). `dist\SHA256SUMS.txt` содержит актуальные хеши всех восьми архивов в `dist`
(3.2.0, 3.2.1, 3.2.2 и 3.2.3).

**Пересборка v3.2.2 (иконки и подсветка Shuffle).** Framework-dependent пакет пересобран и проверен
через CUA: см. раздел v3.2.2 выше (My Tracks, Playlist, Home, `Version 3.2.2` в Settings). Single-file
собран из того же исходника и запущен напрямую с `DOTNET_ROOT=C:\nonexistent-dotnet` и
`DOTNET_MULTILEVEL_LOOKUP=0` на отдельной копии изолированных данных: процесс `CDiezMusic` ответил,
окно `Нас укроет ночь — C-Diez Music` появилось, `error.log` не создан, `CloseMainWindow` завершил
процесс штатно. CUA-доступ к single-file не запрашивался (внешний вид проверен на framework-сборке).
`dist\SHA256SUMS.txt` содержал актуальные хеши шести архивов в `dist` (3.2.0–3.2.2).

**Пересборка v3.2.1 (значок дискеты).** Framework-dependent пакет пересобран и проверен через CUA:
окно с двумя треками (анонимная изолированная копия), в строках — дискета, нажатие на неё экспортирует
preview (см. раздел v3.2.1 выше). Single-file пересобран из того же исходника и запущен напрямую с
`DOTNET_ROOT=C:\nonexistent-dotnet` и `DOTNET_MULTILEVEL_LOOKUP=0` на отдельной копии тех же данных:
процесс `CDiezMusic` ответил, окно `C-Diez Music — Music in C#` появилось, `error.log` не создан,
`CloseMainWindow` завершил процесс штатно. CUA-доступ к single-file процессу не выдался (таймаут
одобрения), поэтому его внешний вид отдельно не снимался; иконка проверена в framework-dependent
сборке. `dist\SHA256SUMS.txt` содержал хеши архивов 3.2.0 и 3.2.1 в `dist` (текущий список — выше).

Проверки предыдущих версий (история): `CDiezMusic.exe` запущен напрямую (CreateProcess) с `YM_DATA_DIR` во временном
каталоге и `DOTNET_ROOT=C:\nonexistent-dotnet-runtime`, `DOTNET_MULTILEVEL_LOOKUP=0` — то есть без
использования установленного .NET. Процесс `YandexMusic` ответил, окно
`Yandex Music — Privacy-first WPF reconstruction` появилось, Home загрузился (`cache\images` — 30
файлов), нативные WPF DLL загружены из `%TEMP%\.net\CDiezMusic\AFiV54VDNpNg\` (PresentationNative,
wpfgfx, D3DCompiler), закрытие через `CloseMainWindow` штатное, процесс завершился. Тестовый
`YM_DATA_DIR` и пробный publish-каталог удалены.

Дополнительно single-file 3.0.0 (`dist\CDiezMusic-singlefile\CDiezMusic.exe`) проверен с изолированной
legacy-копией владельца через `YM_DATA_DIR` + `YM_LEGACY_DATA_DIR` и `DOTNET_ROOT` на несуществующий
каталог: миграция создала `settings.json`/`library.json`/`session.dat`/`state.json` + 544 файла кэша;
окно — `Баю-баюшки-баю (2024 Remastered) — C-Diez Music` (сессия и восстановленная очередь перенесены);
закрытие штатное, `error.log` не создан. В 1.6.0 single-file проверялись клик-автовоспроизведение
(`Parallax`/`Bone`), в 1.5.0 — выбор после восстановления и reload, в 1.4.0 — геометрия окна
(`100,60,1300,750` → тот же rect), в 1.3.0 — вкладка/позиция. CUA к single-file не применялся
(проверка по процессу/заголовку/`state.json`/реальному клику).

Попутно исправлено: `UiPaths.DataDirectory` теперь использует `AppPaths.ResolvedDataDirectory`, поэтому
`YM_DATA_DIR` действительно изолирует не только настройки/библиотеку/токен, но и кэши обложек/аудио и
UI-пути. Core `DebugType=embedded`, поэтому в single-file больше нет отдельного `CDiezMusic.Core.pdb`.
После изменений `dotnet build CDiezMusic.sln -c Release` — 0 warnings/0 errors, тесты — **37 passed,
0 failed, 0 skipped**. Framework-dependent `dist\CDiezMusic` и его zip пересобраны; оба архива и
`dist\SHA256SUMS.txt` актуальны.

Ограничения single-file: WPF-нативные библиотеки извлекаются в `%TEMP%\.net` при первом запуске;
сжатие увеличивает время старта/потребление памяти; trimming и R2R не включены; EXE остаётся
неподписанным (SmartScreen зависит от MOTW/репутации, а не от формы публикации).

## 6. Воспроизведение проверки

```powershell
.\scripts\build.ps1
.\scripts\test.ps1             # живые тесты идут через системный прокси
.\scripts\test.ps1 --offline   # только оффлайн-проверки
.\scripts\run.ps1              # запуск dist-сборки
```

Локальные данные приложения (настройки, библиотека, кэш, зашифрованная сессия) находятся в
`%LocalAppData%\CDiezMusic`. Для чистого первого запуска их можно удалить; приложение создаст их
заново. Ранние UI-проверки создавали там тестовые данные, которые были очищены; текущие данные
пользователя не удалялись. Проверки opt-in функций выполнялись с `YM_DATA_DIR` во временных каталогах
(включая копию сессии для read-only сценариев), которые удалены после теста.
