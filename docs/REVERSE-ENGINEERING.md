# Обратная разработка Yandex.Music 4.54.8517.0 и карта реконструкции

> Реконструкция теперь называется **C-Diez Music / «Си-Диез»** (C# → C Sharp → диез); решение и проекты —
> `CDiezMusic.sln`, `CDiezMusic.Core`, `CDiezMusic.Wpf`, `CDiezMusic.Core.Tests`, EXE — `CDiezMusic.exe`. Имя выбрано в v2.0.0;
> бренд и логотип описаны в [brand/README.md](brand/README.md), а история переименования и миграции
> данных — в [VERIFICATION.md](VERIFICATION.md) и корневом README. Ниже «Yandex Music» / «оригинал» —
> предмет реверс-инжиниринга, если явно не сказано иное.

Документ объясняет, что именно было установлено об оригинале, где это подтверждено, а где остаются
неизвестные, и как находки отображены в WPF-реконструкцию. Полные доказательства и цитаты строк —
в [reverse-engineering/](../reverse-engineering).

## 1. Объект и метод

| Параметр | Значение |
|---|---|
| Пакет | `A025C540.Yandex.Music_4.54.8517.0_x64__vfvw9svesycw6` |
| Технология | UWP / WinUI 2.5, .NET Native, x64 |
| Основной бинарь | `Y.Music.dll`, 42 438 144 байта, SHA-256 `ED9213B0…B339A6` |
| Ресурсы | `resources.pri` (1.27 МБ), `AppxManifest.xml`, `Y.Music.xr.xml`, каталог `Assets` |
| UI-язык наблюдаемого запуска | английский (Windows — русская) |
| Наблюдаемое состояние | вход выполнен; WinINET proxy `127.0.0.1:10808`; все страницы показывают `Connection problems` |

Методы: чтение PE-секций и импортов, извлечение ASCII/UTF-16 строк и пула метаданных, разбор
`resources.pri`, декомпиляция XBF→XAML (161 файл), UI Automation, чтение WinINET/WinHTTP и сетевых
состояний, анонимные запросы к API через системный прокси. ILSpy к `Y.Music.dll` неприменим: .NET Native
не содержит управляемых метаданных; дизассемблирование control flow не выполнялось, поэтому выводы о
поведении, которое нельзя наблюдать строкой/интерфейсом, помечены как **Inferred/Unknown**.

## 2. Архитектура оригинала (наблюдения)

- UWP-приложение с WinUI 2.5 (`Microsoft.UI.Xaml`), .NET Native; основной код — `Y.Music.dll`.
- Сетевой стек: `Windows.Web.Http.HttpClient` / `HttpBaseProtocolFilter` (WinINet-backed), а также
  `System.Net.Http.HttpClient`/`HttpClientHandler`; QI/`IWebProxy`; явных строк собственного
  `WebProxy`/`BypassProxyOnLocal`/`CheckNetIsolation` в строках приложения нет.
- Манифест: `internetClient`, `privateNetworkClientServer`, `musicLibrary`,
  `backgroundMediaPlayback`; **нет** `uap4:LoopbackAccessRules`, `runFullTrust`, `location`.
- В составе: AppMetrica UWP 3.6.0 + AppMetrica Push 0.3.1; VK SDK и `winsdkfb`; Serilog/Seq-заготовки;
  SQLite (`e_sqlite3`, `musicdb_{0}.sqlite`); HLS (`index.m3u8`, `#EXT-X-KEY`), AudioGraph-эквалайзер;
  локальные файлы и фоновая загрузка.
- Страницы (XAML): Main, Radio, NonMusicCatalog, Fonoteca (Tracks/Albums/Artists/Playlists), MyFiles,
  Search, Album/Artist/Playlist/Chart, Player/Queue/Overlay, Account, Settings, диалоги оплаты,
  авторизации, диагностики сети и т.д. Всего обнаружено 108 XAML-представлений.
- Пользовательские данные/настройки: `MusicAppSettings.txt`, `MusicAppSettings.bak`,
  `BackgroundAgentSettings.txt`, SQLite-база музыки, AppMetrica-файлы, шифрованные cookie/token-ы
  (последние не извлекались и не использовались).

## 3. Прокси-баг: что доказано, что выведено

### 3.1 Наблюдения

1. `HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings`: `ProxyEnable=1`,
   `ProxyServer=127.0.0.1:10808`, `ProxyOverride=<local>;localhost;127.*;…`, без AutoConfigURL.
2. `netsh winhttp show proxy` — `Direct access (no proxy server)`.
3. Python 3.14 через `http://127.0.0.1:10808` успешно обращается к `api.music.yandex.net`,
   `oauth.yandex.ru`, `music.yandex.ru`.
4. Оригинальное приложение при этом показывает «Connection problems / Check your internet connection»
   на Main, Stations, Podcasts, Tracks, Albums, Artists, Playlists, My files, Settings, Account.
5. В строках приложения нет собственного прокси-кода и loopback-исключений; в манифесте нет
   `LoopbackAccessRules`; в XAML/ресурсах есть диагностика сети, но она не выполняется успешно.

### 3.2 Ведущая причина

**UWP AppContainer loopback isolation.** Упакованные UWP-приложения по умолчанию не могут подключаться к
loopback-адресам (`127.0.0.1`) процессов вне своего пакета. Системный прокси в этом профиле слушает
именно `127.0.0.1:10808` и принадлежит desktop-процессу; для доступа к нему нужно исключение
`CheckNetIsolation.exe LoopbackExempt -a -n=<PFN>` (требует admin). `privateNetworkClientServer` не
снимает это ограничение для loopback; `<local>`/`127.*` в `ProxyOverride` исключают *цели*, а не
localhost-прокси.

Согласуется с наблюдениями: WinINet-настройка читается обоими HttpClient по умолчанию, но соединение с
локальным прокси блокируется; обычные процессы (Python) работают. Ограничения доказательства: состояние
`LoopbackExempt` и атрибутированный трафик приложения не удалось получить без admin/ETW; проверка
`CheckNetIsolation` не выполнялась. Уверенность — **средне-высокая**. Альтернативы (например, иная
политика Windows Firewall для пакета или особенности TLS) не подтверждены; WinHTTP здесь ни при чём,
т.к. WinRT/System.Net в UWP используют WinINet.

### 3.3 Как это исправлено

WPF-приложение не является UWP/AppContainer и не наследует loopback-изоляцию. Дополнительно транспорт
сделан явным и проверяемым:

- `SystemProxyReader.Read()` → `ProxyInfo` (mode, UseProxy, Http/Https/Socks, bypass, PAC URL).
- `ProxyResolver.Resolve()` + `ExplicitWebProxy : IWebProxy`; `GetProxy` для не-bypass хоста всегда
  возвращает прокси и **никогда** null/прямое соединение; при неразрешимой конфигурации — fail-closed
  `ProxyConfigurationException`.
- `SocketsHttpHandler`: `Proxy = …`, `UseProxy = …`, `UseCookies = false`, автоматическая декомпрессия,
  таймауты; `Authorization` снимается на не-API хостах.
- Все запросы (API, OAuth, XML download-info, MP3, обложки) идут через один `PrivacyHandler` с
  аудитом и allowlist.
- Режимы: System (по умолчанию), Direct (осознанный обход), Custom (`http(s)://`, `socks5://`).
  Fail-closed и проверка соединения видны в UI.

**Проверка**: WPF `Test connection` → `Connection OK · 200` через `System: via http://127.0.0.1:10808`;
превью 30 с скачано и проиграно; обложки загружены; при Custom `http://127.0.0.1:1` — ошибка без
fallback; после возврата на System — снова OK. Детали — [VERIFICATION.md](VERIFICATION.md).

## 4. Телеметрия и приватность

### 4.1 Инвентарь оригинала

AppMetrica UWP 3.6.0 статически включена в `Y.Music.dll`; в строках присутствуют:

- `startup.mobile.yandex.net` и `analytics/startup?query_hosts=1&…uuid=…/deviceid=…`, `/report`;
- persisted state: `Yandex.Metrica.{0}.json`, `.b.json`, `.Config`, `.Sessions`,
  `NetworkMetricaEvents.txt`, `appmetrica_push_version`;
- поля: `limit_ad_tracking`, `windows_aid`, `device_type`, `analytics_sdk_build_number/type/version`,
  `app_id`, `model`, `manufacturer`, `os_version`, `screen_*`, `locale`, `app_framework=native`, `uwp10`;
- `Windows.System.UserProfile.AdvertisingManager` / advertising ID; `HardwareIdentification`;
- события: `LocalMusicLibrary_Statistics_Collected` (размер библиотеки и распределение по типам),
  purchase funnel, `ApplicationStart`, login/experiments, cookie events, сетевые счётчики, push token;
- backend: `account/app-metrica-events`, `account/mark-received-app-metrica-events` (+ `eventIds`).

Дополнительно: заголовки `X-Yandex-Music-Client`, `X-Yandex-Music-Device`, `X-Yandex-Music-Client-Now`
с фрагментами `os_version=`, `manufacturer=`, `model=`, `clid=`, `device_id=`, `uuid=`; отчётность
прослушивания и обратной связи; реклама/эксперименты/промо; фидбек с `logs.zip`; загрузка логов в
WebDAV; VK/Facebook SDK. Точные офсеты и оговорки — в
[privacy-evidence.md](../reverse-engineering/static/evidence/privacy-evidence.md).

### 4.2 Что изменено

Реконструкция не содержит AppMetrica и любых analytics/crash/push SDK. В
[EndpointPolicy.cs](../src/CDiezMusic.Core/Privacy/EndpointPolicy.cs) задан явный allowlist методов и
путей; `PrivacyHandler` проверяет хост/IP и путь **до** отправки, редиректы обрабатываются вручную с
повторной проверкой, заголовки фильтруются, тело и query не попадают в аудит. В режиме по умолчанию
(все opt-in переключатели выключены) запрещены к вызову:
`account/app-metrica-events`, `account/mark-received-app-metrica-events`, `play-audio`, `plays`,
`streams/progress/*`, `music-history*`, `queues*`, `search/feedback`, `search/suggestions/q2v/feedback`,
rotor feedback/stream, `ads/save-ads`, `after-track`, `account/experiments`, dynamic-pages, promo/wheel/
words feedback, `/settings` и др.

Помимо запретов:

- исходящие заголовки минимальны: `User-Agent`, `Accept`, `Authorization` только на API при наличии
  токена; `Accept-Encoding` managed стеком; без cookies/устройства/рекламных ID. Только на opt-in
  write-запросы добавляется фиксированный `X-Yandex-Music-Client` (см. 4.4);
- по умолчанию локальные избранное/сохранённые сущности/локальные файлы — только `library.json`, без
  серверных like/sync-мутаций; при opt-in Server sync — см. 4.4;
- по умолчанию воспроизведение не порождает play-count/feedback/progress; при opt-in Listening
  activity отправляется один `/play-audio` на завершённый/пропущенный трек (см. 4.4);
- OAuth-токен — DPAPI-шифрование в `session.dat`, не логируется; OAuth-коды не пишутся в лог;
- публичная OAuth-пара взята из open-source `MarshalX/yandex-music-api` (MIT), а не из секретов
  оригинала; возможен override через `YM_OAUTH_CLIENT_ID`/`YM_OAUTH_CLIENT_SECRET`;
- локальный in-memory аудит показывает только `timestamp, method, host, path, status, duration`;
- обложки/аудио кэшируются, чтобы не делать повторных запросов; кэш можно очистить.

### 4.3 Что остаётся неизбежным

Сам API требует передавать текст поискового запроса, ID треков/альбомов/артистов/плейлистов, запросы
обложек/аудио, а при входе — OAuth-параметры (включая случайный `device_id`) и `Authorization`.
Это необходимый минимум для работы сервиса; перечень и примеры аудита — в
[VERIFICATION.md](VERIFICATION.md). Мы не заявляем, что трафик «нулевой»: минимизировано всё, что не
является необходимым для запрошенной функции.

### 4.4 Opt-in расширения (v1.2.0)

По запросу владельца добавлены три явных переключателя в Settings → Optional server features; все по
умолчанию выключены и требуют входа. Они не отменяют базовую минимизацию, а перечисляют ровно те
дополнительные данные, которые пользователь соглашается отправить:

1. **Server library & playlist sync** — лайки треков/альбомов/артистов, сохранённые плейлисты
   (`add-multiple`/`remove`), первичная загрузка локального избранного и последующее чтение серверной
   библиотеки; собственные плейлисты аккаунта (`GET /users/{uid}/playlists/list`) — с v2.1.0 также
   создание/переименование/удаление и добавление/удаление треков (см. 4.4.1).
2. **Personalized recommendations** — персональный `/feed` с токеном (в строгом режиме `/feed`
   отправляется анонимно) и `GET /tracks/{id}/similar` в Now Playing.
3. **Share listening activity** — один компактный `POST /play-audio` на завершённый/пропущенный трек;
   требует рекомендаций; без непрерывного прогресса, истории, очередей, рекламы и device fingerprint.

Детальный контракт и статусы проверки (reference vs live vs unverified) —
[optional-sync-research.md](../reverse-engineering/api/optional-sync-research.md). Важно: live-проверка
записи в аккаунт (like-мутации, `/play-audio`, первичный push) не выполнялась; на реальной сессии
выполнялись только read-only рекомендации и чтение библиотеки. `/landing3`, rotor/My Wave,
`/plays`, `/streams/progress`, `/music-history`, `/queues`, feedback и реклама остаются
заблокированными в любом режиме. Создание/редактирование своих плейлистов добавлено в v2.1.0 под
opt-in «Server library & playlist sync» (см. 4.4.1).

### 4.4.1 Двусторонняя синхронизация своих плейлистов (v2.1.0)

Публичный reference-клиент (`MarshalX/yandex-music-api`, `_client/playlists.py`,
`utils/difference.py`) задаёт формы mutation-запросов, которые реализованы в
`YandexMusicClient.Optional.cs` / `ServerSyncService.cs`:

- `POST /users/{uid}/playlists/create` — форма `title`, `visibility` (private|public);
- `POST /users/{uid}/playlists/{kind}/name` — форма `value`; `.../{kind}/visibility` — `value`;
- `POST /users/{uid}/playlists/{kind}/delete` — без тела;
- `POST /users/{uid}/playlists/{kind}/change` — форма `kind`, `revision`, `diff` (JSON-массив):
  `{"op":"insert","at":N,"tracks":[{"id":"…","albumId":"…"}]}` или
  `{"op":"delete","from":N,"to":N}`. Перед изменением читается свежий `GET
  /users/{uid}/playlists/{kind}` (`revision`, `tracks[]`); при HTTP 412 — одно перечитывание и
  повтор с пересчётом индекса. Все write-запросы идут с OAuth-токеном и фиксированным
  `X-Yandex-Music-Client`, без анонимного retry. Политика разрешает эти POST только при
  `ServerSync=true`; без opt-in они запрещены (см. `EndpointPolicy.ServerSyncPostPatterns`).

UI: My Music → Playlists — создание (private/public), Rename/Delete в шапке своего плейлиста,
«+» в строке трека (меню своих плейлистов), «−» в открытом своём плейлисте. Локализация: при
выключенном sync — read-only. Проверка — [VERIFICATION.md](VERIFICATION.md), раздел v2.1.0.

### 4.5 Восстановление последней сессии (v1.3.0)

В строках оригинального приложения (`reverse-engineering/strings-utf16.txt`) сохранились прямые
свидетельства восстановления очереди и позиции:

- `Restore playback queue. Keeping current. Queue context: {0}` и
  `Restore playback queue. Queue context: {0}`; ошибка `RestorePlaybackQueue failed`;
- `PlayNextTrack( {Track}, {LastPlayingPosition}, {IsTrackEnded}, {Dislike}` и `PlayTrackWithPosition`;
- поля состояния `PlayingEntityId`, `PlayingEntityType`, `PlayingEntityDisplayName`, `PlayMode`,
  `ShuffleTracks`, `SubContext`, `IsPlayButtonVisible`, `IsSeekAvailable`;
- `UpdatePositionInQueue` / `UpdateRemoteQueue` для удалённой очереди (не используется: `/queues` и
  remote feedback остаются заблокированными), `TrackStarted`/`TrackFinished` radio feedback.

Это строковые свидетельства, а не декомпилированная логика сохранения: точные ключи и формат
оригинального файла состояния не восстанавливались. Поведение реконструировано по смыслу: сохраняется
очередь, её контекст, текущая сущность, shuffle-порядок, repeat/режим и `LastPlayingPosition`; при
следующем запуске очередь и позиция восстанавливаются на паузе. В реконструкции это `state.json`
(`AppStateStore`): `LastTab`, `Playback.Queue`, `Index`, `Order`, `OrderPosition`, `Shuffle`,
`RepeatMode`, `ContextTitle`, `PositionSeconds`, `DurationSeconds`. В отличие от оригинала, remote
очередь/история не сохраняются; `PlayMode` сведён к shuffle + repeat, `SubContext` — к `ContextTitle`.

Восстановление последней вкладки в оригинале отдельными строками не подтверждается (в XBF встречается
`NavigationCacheMode="Enabled"` у части страниц); в реконструкции выбран явный `LastTab` только для
вкладок сайдбара с откатом вторичных страниц к родительской вкладке. Живая проверка —
[VERIFICATION.md](VERIFICATION.md), раздел «Восстановление последней вкладки и места воспроизведения».

### 4.6 Большие списки и геометрия окна (v1.4.0)

**Списки треков.** В декомпилированных XBF оригинал использует не `StackPanel`, а `ListView`:

- `_Files_Views_Fonoteca_PlaylistDetailsPage.xbf.xaml`: `StickyHeaderListView x:Name="ListView"` с
  `ItemsSource="{Binding CurrentTracks}"`, `ItemTemplateSelector="{StaticResource TrackTemplateSelector}"`,
  `ItemContainerStyle="{StaticResource ListViewItemStyle}"`;
- `_Files_Views_ArtistPages_ArtistTracksPage.xbf.xaml`: `StickyHeaderListView` с
  `ItemTemplate="{StaticResource CatalogTrackDataTemplate}"`;
- `_Files_Styles_Tracks.xbf.xaml`: шаблоны `WrappedTrackDataTemplate`/`TrackButton` с фиксированной
  высотой 60 и adaptive-состояниями; в строках UWP-приложения виртуализация `ListView`/`ItemsStackPanel`
  включена по умолчанию; в строках также встречаются `DataFetchSize`, `IncrementalLoadingThreshold`,
  `IncrementalLoadingTrigger`, `LoadMore` (часть — из фреймворка/других контролов; собственный
  постраничный загрузчик для треков по XBF не подтверждён).

Отсюда выбран вариант, соответствующий оригиналу: WPF `ListView` с `VirtualizingStackPanel`,
переиспользованием контейнеров и заголовком-первым элементом. `StickyHeaderListView` — собственный
контрол оригинала; его «прилипающий» заголовок в реконструкции не воспроизводился (заголовок
прокручивается со списком). Оригинальная виртуализация UWP подтверждается XBF/типом контрола, но не
профилировалась; наши метрики до/после — в [VERIFICATION.md](VERIFICATION.md).

**Геометрия окна.** В строках оригинала встречаются `ApplicationView`,
`PreferredLaunchViewSize`, `WindowSizeChanged`, `_windowBounds`, `OnCurrentWindowSizeChanged` (UWP
`ApplicationView`/`WindowSizeChanged` — в том числе из фреймворка). Это не доказывает наличие явного
сохранения позиции окна в оригинале; реконструкция реализует собственное явное сохранение
`WindowPlacement` (`Left/Top/Width/Height` в DIP, `IsMaximized`) в `state.json` с проверкой
`WorkArea`/виртуального экрана. Сценарии проверки — в [VERIFICATION.md](VERIFICATION.md).

### 4.7 Исправление выбора после восстановления (v1.5.0)

Плашка «DATA MINIMISED» в сайдбаре была добавлением реконструкции (не элементом оригинала) и удалена
целиком; принципы минимизации остаются в Privacy dashboard.

Ошибка выбора трека после восстановления — не поведение оригинала, а дефект нашей реализации
виртуализации v1.4.0. В журнале владельца зафиксированы три `ArgumentOutOfRangeException` из
`CompositeCollectionView.GetItemAt` в `VirtualizingStackPanel.MeasureOverrideImpl` при перезагрузке
библиотеки (`Library.Changed`, 431 трек): `CompositeCollection`/`CollectionContainer` не выдерживал
`Clear()` + массив Add при живом виртуализированном `ListView`. Строки могли сохранять старый
DataContext, поэтому выбор другого трека не запускал его. В v1.5.0 CompositeCollection заменён на
owned `ObservableCollection<object>` с coalesced Reset; загрузки `AudioPlayerService` сериализованы
(`SemaphoreSlim` + версия операции), чтобы восстановление не перекрывало новый выбор. Детали и
протокол — в [VERIFICATION.md](VERIFICATION.md).

### 4.8 Автовоспроизведение по клику (v1.6.0)

В оригинале строки треков — интерактивные `Y.Music.Controls.TrackButton` (в строках/metadata:
`TrackButtonContext`, `WrappedTrackDataTemplate`, `TrackTemplate`, `IsPlayable`, `Track`), а списки поиска
используют `IsItemClickEnabled="True"` / `ItemClickCommand`; клик по треку запускает воспроизведение,
а не только выделяет элемент. В реконструкции `TrackRow` теперь обрабатывает
`PreviewMouseLeftButtonDown` (туннелирование до `ListViewItem`), игнорирует клики внутри `ButtonBase`
и вызывает `PlayFromRow`: другой трек стартует сразу, текущий на паузе — продолжает, текущий играющий —
не ставит паузу. Детали и проверка — в [VERIFICATION.md](VERIFICATION.md).

## 5. API и воспроизведение

Живой контракт — [api-contract.md](../reverse-engineering/api/api-contract.md). Ключевое:

- Анонимно работают `/account/status`, `/feed`, `/landing3/chart`, `/chart/albums`, `/search`,
  `/albums/{id}/with-tracks`, `/artists/{id}/brief-info`, `/playlist/{uuid}`,
  `/users/{uid}/playlists/{kind}`, `/non-music/catalogue`, публичные likes, `/genres`,
  `/rotor/stations/dashboard`, `/tracks/{id}/download-info`.
- Анонимное воспроизведение — **30-секундное превью**: `download-info` (mp3 128 kbps, `preview:true`) →
  XML `<host><path><ts><s>` → `MD5("XGRlBW9FXlekgbPrRHuSiA" + path[1:] + s)` →
  `https://{host}/get-mp3/{md5}/{ts}{path}` → 30 с MP3 (≈481 КБ), редирект на `*.strm.yandex.net`.
- Заголовки для базового API не обязательны; `Authorization: OAuth <token>` используется только для
  распознавания аккаунта. `Bearer` не эквивалентен; невалидный OAuth-токен даёт 401 на части
  анонимных эндпоинтов, поэтому клиент очищает его и не повторяет запрос с ним.
- OAuth Device Flow: `POST https://oauth.yandex.ru/device/code` (client_id, device_id, device_name) →
  `user_code`, `verification_url=https://ya.ru/device`, `interval`, `expires_in`; опрос `POST /token`
  с `grant_type=device_code`, `code`, client_id/secret. Живой тест подтвердил выдачу кода и
  `authorization_pending`; успешный токен не получался (логин не завершался).
- Формы ответов неоднородны: ID бывают числом/строкой; `title` — строкой или массивом rich-text;
  некоторые эндпоинты возвращают `{result:…}`, некоторые — объект/массив без обёртки; ошибки — в
  `error.name` или `result.name`. Модели Core толерантны к этому.
- Ограничения: `/rotor/station/.../tracks`, `/landing3`, `/library/all-ids`, `/pins`, `/queues`,
  `/tracks/{id}/lyrics`, `/account/settings` требуют токен; `/get-file-info` для анонима также даёт
  только preview. Полный трек, lossless, лирика и генерация радио с реальным токеном **не проверены**.

## 6. UI-реконструкция

Источник — [ui-spec.md](../reverse-engineering/ui/ui-spec.md), [design-tokens.json](../reverse-engineering/ui/design-tokens.json),
[icons.json](../reverse-engineering/ui/icons.json), 161 декомпилированный XBF и скриншот-недоступность
живого оригинального контента (из-за той же сетевой ошибки). `getScreenshot()` оригинала стабильно
возвращал `WINDOW_CHANGED`, поэтому дизайн-токены/структура выведены из XAML, UIA и ассетов, а не из
пикселей.

Что перенесено:

- палитра: page `#181818`, sidebar `#141414`, player `#222222`, accent `#FFCC00`, link `#177BC9`,
  secondary `#A9A9A9`, светлая тема — `#FFFFFF/#F6F8F9/#F2F2F2`;
- типографика Segoe UI: крупные заголовки 46–52, секции 22/20, строки 14, подписи 12–13;
- боковая панель 252 DIP с теми же пунктами и иконками (24 DIP PathIcon), выбранный пункт — мягкая
  плашка + акцентная иконка; в оригинале при ширине <1024 DIP был compact rail — в реконструкции
  зафиксирован expanded-вариант (окно ≥1120 DIP);
- верхний поиск с иконкой, плейсхолдером, очисткой и `Ctrl+K`; нижний плеер: обложка 48, название/
  артист, prev/play/next, repeat, shuffle, like, очередь, громкость; полоса seek над плеером;
- основные страницы: Home (hero-чарт + полки), Search, Album/Artist/Playlist, Stations (собственные
  миксы), Podcasts, My Music (4 страницы), My Files, Profile, Settings, Privacy, Queue, Now Playing;
- состояния: загрузка (акцентный спиннер), пустые списки, ошибка соединения с «Repeat», demo-баннер,
  тосты; адаптивность карточек через WrapPanel; hover-эффекты, плавные переключения темы.

Осознанные отличия: современный косметический слой (мягкие карточки, скругления, Privacy-панель),
англоязычный UI как в наблюдаемом запуске, отсутствие нереализованных разделов (оплата, equalizer,
lyrics, серверная библиотека). Пиксельная идентичность не заявляется — это функциональная
реконструкция на основе измеренных спецификаций.

## 7. Ограничения доказательной базы

| Вопрос | Статус |
|---|---|
| Причина proxy-бага | ведущая гипотеза, средне-высокая уверенность; не доказана admin-тестом |
| Срабатывание AppMetrica в конкретном запуске | не наблюдалось динамически; наличие SDK/строк/полей — доказано статически |
| Успешный OAuth-вход и полное воспроизведение | не проверялись с реальным аккаунтом |
| Официальное радио, лирика, lossless | не реализовано/не подтверждено |
| PAC/AutoConfigURL | читается, не исполняется (fail-closed) |
| Исходное поведение всех экранов | многие экраны в оригинале не отрисовывались из-за общей сетевой ошибки; структура взята из XAML/ресурсов |
| Appx package / loopback exemption | `Get-AppxPackage`/`CheckNetIsolation` требуют admin, не выполнялись |

Полные отчёты: [static-analysis.md](../reverse-engineering/static-analysis.md),
[api-contract.md](../reverse-engineering/api/api-contract.md),
[ui-spec.md](../reverse-engineering/ui/ui-spec.md),
[core-notes.md](../reverse-engineering/core-notes.md).
