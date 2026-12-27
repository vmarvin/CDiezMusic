# Yandex Music for Windows (UWP 4.54.8517.0) — UI reconstruction spec

Status: reverse-engineered from the live app, its compiled XAML (XBF) and installed assets.
Owner: `ui-re` (shared task `task-2`). Write scope: `reverse-engineering/ui/` only.
Date: 2026-12-27 (Asia/Yekaterinburg).

> **Read this first — evidence grade**
>
> - **Live observations (UIA)** are exact: labels, automation ids, element ordering and bounding rectangles
>   at the captured window state `1206 × 952` device px. They cover the shell, error states, player bar,
>   player overflow menu, queue page and search-box behaviours.
> - **Screenshots are NOT available.** Every `window.getScreenshot()` call failed with
>   `WINDOW_CHANGED: The window size changed during capture`; this happened on every page, after waiting,
>   and after `window.show()`. Window bounds were stable at 1206×952. No screenshot file was produced.
>   `ref/wireframe-observed-state-1206x952.png` and `ref/design-board.png` are **reconstructions/design
>   boards, not screenshots** (clearly labelled inside the images).
> - **The app is stuck in its global offline error state.** Every one of the ten primary nav pages
>   (Main, Stations, Podcasts and books, Tracks, Albums, Artists, Playlists, My files, Settings, Account)
>   renders the same centred “Connection problems” view, in the same content rectangle. No page-specific
>   content was painted. Settings is *not* missing because of an island/window bug: it is the same global
>   error state. Page-specific layouts below therefore come from **decompiled XBF XAML**
>   (`reverse-engineering/ui/xaml/`) plus `resources.pri` English strings; where a label/order could not
>   be observed, it is marked **derived / unverified**.
> - The app UI is **English** (EN resources); the Windows caption buttons are Russian, because they use
>   the OS language. English UI strings can be mapped by key in [`labels-en.json`](labels-en.json)
>   (647 keys from `resources.pri` candidates).

---

## 0. TL;DR for the reconstruction

- App package: `A025C540.Yandex.Music_4.54.8517.0_x64__vfvw9svesycw6`; version **4.54.8517.0**;
  UWP, WinUI 2.5, .NET Native; window title at capture `Bone ‎- Yandex.Music`.
- Shell: custom 32 DIP titlebar → 48 DIP search row → page content → full-width **player bar**
  (58 DIP body + 12 DIP seek bar overlapping the content). Left is a WinUI `NavigationView`, **compact at the
  captured size** (48 DIP icon-only rail). At ≥1024 DIP it auto-expands to a 252 DIP labelled pane.
- Dark theme is the likely active theme (Windows `AppsUseLightTheme = 0`; app default = “From system settings”).
- Look: nearly black `#181818` page, `#141414` rail, `#222222` player; Segoe UI; white/gray text;
  bright Yandex yellow `#FFCC00` accent; blue `#177BC9` links; 8 DIP rounded covers; flat, airy cards on a
  1280 DIP max-width column; thin 1 px translucent separators; mostly 32 DIP page gutters.
- Most-used measurable UI constants are in **[`design-tokens.json`](design-tokens.json)** and the palette +
  type scale are on **[`ref/design-board.png`](ref/design-board.png)**.
- Exact icon geometry is in **[`icons.json`](icons.json)** (52 PathIcon names → path data extracted from
  `Styles/Icons.xaml`); reuse those paths (or convert to WPF `Geometry`) instead of redrawing.

---

## 1. How this was obtained (reproducible evidence)

| Evidence | Where | Notes |
|---|---|---|
| Live UIA trees (details + bounds) | [`ref/uia-*.txt`](ref/) | main, stations, podcasts, tracks, albums, artists, playlists, files, settings, account, queue, player overflow + share, search text, after go-to-album |
| Installed XBF → XAML | [`xaml/`](xaml/) (161 files) | Extracted from `resources.pri` with our PriDump; decompiled with XbfTools `xbf2xaml` (built locally). See §1.1 |
| Resource names / strings | [`xbf/_items.tsv`](xbf/_items.tsv), [`xbf/_strings.tsv`](xbf/_strings.tsv), [`labels-en.json`](labels-en.json) | Full `resources.pri` candidate dump (all languages; use EN) |
| Icons | [`icons.json`](icons.json) | name → stringKey → exact SVG path; extracted from `Styles/Icons.xaml` |
| Brand / assets | [`ref/assets/`](ref/assets/) | copied small safe assets (logo, vector text logos, placeholders, illustrations, player PNGs) |
| Captured window geometry | this file §2 | relative to the app content origin `(366,1)`; **px = DIP × 1.25** |
| App build metadata | `AppxManifest.xml` in package | display `Yandex.Music`, publisher Yandex, tile/splash bg `#404040`, StartupTask id `YandexMusicStartupId` |

### 1.1 XBF extraction toolchain (already run; reusable)

The app's pages are compiled XBF inside `resources.pri` (161 blobs). We extracted and decompiled them:

- `tools/PriDump/Program.cs` → built `tools/bin/PriDump.dll` (uses chausner/PriTools `PriFormat`),
  run as `dotnet tools/bin/PriDump.dll <resources.pri> xbf split` → wrote `xbf/*.xbf` and `_items.tsv`/`_strings.tsv`.
- `tools/BatchXbf2Xaml/Program.cs` + chausner/XbfTools `XbfFormat` → `xaml/*.xaml`.
- `.NET` build workaround notes: NuGet was restored from local nupkgs; `csc.exe` was invoked directly
  because MSBuild/Csc tries to create a named pipe that the sandbox forbids. Scripts/logs are in `tools/`.
- `xaml/_Files_Views_SettingsPage.xbf.xaml` etc. are the decompiled outputs. **Compiled bindings are not
  rendered back as `{Binding}` in many places**; the VM property names were recovered from the binary
  string blob (`reverse-engineering/strings-ascii.txt` around `0x00d08-0x00d0a`) and paired with
  `resources.pri` keys. Treat omitted bindings as “value supplied by code-behind”.

### 1.2 What was changed by inspection (traces)

- Selected every nav item once (left on **Main**; initial state was Settings selected).
- Opened the player **More** overflow and its **Share** submenu; opened the **queue** page; invoked
  **Go to album** on the cached track (album page rendered blank) and pressed **Back**; opened/closed
  those surfaces again (light-dismiss via UIA is limited for UWP; the app's tree ended clean, though
  `getWindows()` briefly kept ghost `PopupHost` entries). No playback was started.
- Type-tested the search box with UIA `Value.SetValue` (`Bone`, then `Bon`) and cleared it via the
  in-box **Delete** button; this may leave a local search-history trace, but no search was executed
  (the app did not navigate to SearchPage on `SetValue`).
- No account/login/logout, purchase, settings change or network/proxy change was made.

---

## 2. Window, DPI and measured layout (authoritative at 1206×952)

- DPI: `HKCU\Control Panel\Desktop\WindowMetrics\AppliedDPI = 120` → **125 %**.
  UIA bounds ⇒ physical px; XAML numbers are DIP. `px = DIP × 1.25`.
- `app.getWindows()`: `bounds = {x:365, y:0, width:1206, height:952}`, title `Bone ‎- Yandex.Music`
  (note U+200E LRM before the hyphen; app title is `Yandex.Music`, resource `DisplayName`).
- UIA root window `[357,0,1222,960]`; app content `[366,1,1204,950]`; **effective size 963.2 × 760 DIP**.
  All rects below are **relative to (366,1)** in px unless marked DIP.
- Because 963.2 DIP is between 640 and 1024, the NavigationView was in **compact** mode, the page
  title uses the **58 DIP desktop style**, Settings is in its ≥960 two-column layout, and the player
  shows the ≥950 DIP desktop cluster. A reconstruction at 1206×952 *logical* pixels would instead be
  ≥1024 DIP → **expanded 252 DIP sidebar**; implement the breakpoints, not just the snapshot.

| Region | px rect (rel. 366,1) | DIP / notes |
|---|---|---|
| Titlebar row | `0,0,1204,40` | 32 DIP. Custom title bar + system caption buttons at right |
| Logo | `18,8,25,25` | 20 DIP; `Assets/VectorIcons/logo.svg` |
| Title text “Yandex Music” | `75,10,1129,20` | 12 DIP, white; starts 12 DIP after 48 DIP logo column |
| System caption buttons area | `971,0,233,40` | 3 buttons `57×40` px each at x=1033/1090/1147; labels Свернуть/Развернуть/Закрыть |
| Back button (sub-pages) | `0,0,60,40` | `PART_BackButton`; appears instead of hamburger; Segoe MDL2 Back, viewbox 11 |
| Sidebar pane | `0,0,60,877` | 48 DIP wide; bg `#141414` (dark); ends at content bottom, not under player |
| Hamburger | `0,40,60,60` | `PART_MenuToggle`, 48 DIP square in search row |
| Nav items start | `0,115,60,555` | scroll host; 60×60 px items, 48 DIP pitch (list of 8 in §3) |
| Footer items | `0,727,60,140` | Settings at `y=727`, Account at `y=787` |
| Search field | `100,39,1064,60` | 48 DIP high; x=80 DIP from window; right edge at window−40 px |
| Search placeholder | `152,55,52,24` | text “Search”, 14 DIP |
| Content rect | `60,99,1144,778` | x=48 DIP…window edge; 915.2 × 622.4 DIP (MainListView / page root) |
| Player seek bar | `0,862,1204,15` | 12 DIP tall; protrudes 12 DIP **above** the player body, over content |
| Player body | `0,877,1204,74` | 58 DIP; bg `#222222` |
| Player buttons (row) | y=`882..945` | 50 DIP (63 px) squares, centers y=913.5 |
| Window bottom | `950` | 4 DIP / 5 px below button row |

Shell XAML: `Styles/MusicApplicationFrameTemplate.xaml` — Grid rows `Auto` (titlebar) / `48` /
`*` / `Auto` (MiniPlayer); `PART_AppNavigationView` RowSpan=3; `PART_MenuToggle` sits in row 1 on
the left; `MiniPlayer` Row=3.

### 2.1 Titlebar detail

- `PART_DesktopTitlebar` (Height 32): 48 DIP logo column + `*`; `Logo` 20×20; `Title` 12 DIP, margin
  `12,0,0,0`; transparent `PART_TitlebarBackground` `#01000000`; optional Back button overlays col 0.
- Title color = `TitlebarForegroundBrush` (`#FFFFFF` dark / `#222222` light).
- Caption buttons are the standard UWP system buttons; text changes with OS language (observed Russian).
- The title is driven by the player: `Bone ‎- Yandex.Music` while the cached track is loaded (the
  separator is `‎- ` i.e. LRM + hyphen + space). With no track it is presumably `Yandex.Music`.

---

## 3. Sidebar / navigation

XAML: `Styles/MusicApplicationFrameTemplate.xaml`, `NavigationView` named `PART_AppNavigationView`.
Properties: `PaneDisplayMode=Auto`, `CompactModeThresholdWidth=640`, `ExpandedModeThresholdWidth=1024`,
`OpenPaneLength=252`, `CompactPaneLength=48`, `IsSettingsVisible=False`, `IsPaneToggleButtonVisible=False`,
`IsBackButtonVisible=Collapsed`, `PaneCustomContent = Rectangle Height=80`, item min height 48.

**Order, labels and automation ids (live, top → bottom):**

| # | Label (UIA) | automationId | Icon style | Section |
|---|---|---|---|---|
| 1 | Main | `MainMenuItem` | `MainIcon` | main |
| 2 | Stations | `RadioMenuItem` | `RadioIcon` | main |
| 3 | Podcasts and books | `NonMusicCatalogMenuItem` | `PodcastsBooksIcon` | main |
| — | *(gap: “My music” header, hidden in compact)* | — | — | — |
| 4 | Tracks | `TracksMenuItem` | `TracksIcon` | My music |
| 5 | Albums | `AlbumsMenuItem` | `AlbumsIcon` | My music |
| 6 | Artists | `ArtistMenuText` | `ArtistsIcon` | My music |
| 7 | Playlists | `PlaylistsMenuItem` | `PlaylistsIcon` | My music |
| 8 | My files | `FilesMenuItem` | `FilesIcon` | My music |
| 9 | Settings | `SettingsMenuItem` (`label: SettingsMenuItemLabel`) | `SettingsIcon` | footer |
| 10 | account row (name redacted; subtitle “Not subscribed”) | `AccountMenuItem` | 24 DIP avatar ellipse; no PathIcon | footer |

Other automation ids: `PART_AppNavigationView`, `PaneRoot`, `MenuItemsScrollViewer`, `MenuItemsHost`,
`FooterItemsScrollViewer`, `FooterMenuItemsHost`, `VerticalScrollBar`, `PART_MenuToggle`.

- Labels come from `Menu_*` resources and are title-cased by `FirstCharToUpperCaseConverter`:
  `main`, `stations`, `tracks`, `albums`, `artists`, `playlists`, `my files`, `settings`; “Podcasts and books” already title-case.
- Item template: `MenuItemTextblockStyle` = **15 DIP**, margin `12,0,0,0`, vertically centred, no wrap;
  icon `PathIcon` **24×24**, style from Icons.xaml; icon column 48 DIP; min height 48 DIP.
- **Measured compact geometry** (px rel.): pane 60 wide; menu-toggle `0,40,60,60`; items:
  Main `y=115`, Stations `175`, Podcasts `235`; **gap 75 px (60 DIP)** for the hidden “My music” header;
  Tracks `370`, Albums `430`, Artists `490`, Playlists `550`, My files `610`; Settings `727`; Account `787`.
- The labels’ `Text` elements exist in the UIA tree in compact mode but have **no bounds** (not laid
  out); the account name + “Not subscribed” text nodes also appear without bounds. Hover/selection
  shows a `PopupHost` tooltip (e.g. “Main”, 75×38 px). Do not render labels in the compact rail.
- **Expanded mode** (≥1024 DIP): 252 DIP pane; labels visible at 15 DIP starting at 60 DIP from pane
  left; account row shows avatar + name (18 DIP normal) + subscription line (13 DIP, `#777777`).
- Pane background: `#141414` dark / `#F6F8F9` light; acrylic `NavigationViewDefaultPaneBackground`
  (TintColor = SideBarBackgroundColor, TintOpacity .6, BackgroundSource Backdrop).
- Item foreground `#CDFFFFFF` dark / `#222222` light; hover `#333333` dark / `#14777777` light;
  pressed `#777777` / `#24777777`. The app does not redefine WinUI’s `NavigationViewItemBackgroundSelected*`
  brushes; selected state uses WinUI 2.5 defaults. Selection indicator is forced `Opacity=0`
  (no left accent bar is drawn). UIA `selected=true` is the only accessible state.
- Hamburger: `Segoe MDL2 Assets` glyph `` (U+E700), 24 DIP; also a `PART_BackButton` (U+E72B) appears
  in the titlebar for sub-pages instead of the hamburger.
- A UIA `SelectionItem.Select` or element click on `PART_MenuToggle` did not open the pane in our
  session (pane is auto-driven by width); do not rely on that action for a reconstruction’s menu button.

---

## 4. Search bar (every page) and the Search page

### 4.1 Embedded `SearchUserControl` (top-of-page search box)

- XAML `Controls/SearchUserControl.xaml`; used on Main, Stations, Podcasts, My files, Settings,
  Account, every Fonoteca page, details pages (as `SearchControl` / `SearchUserControl`).
- Row height 48 DIP; TextBox `SearchTextBox`, `MaxWidth=1280`, `Margin=32,0`, height 48, font 14,
  transparent bg, **only a 1 px bottom border**, colour `SemitransparenttForegroundColor`
  (dark `#4CFFFFFF`, light `#4C222222`), opacity .8; padding `10,13,6,0`.
- Desktop root margin `0,-32,0,0` + padding `0,32,0,0`: the row visually starts under the titlebar
  while content stays at y=32 DIP. At <640 DIP the TextBox collapses and a 48×48 search button
  (`SearchIcon`) sits at the right.
- Live: placeholder “Search”; after UIA SetValue a **Delete (X) button** appears at the right end
  (`DeleteButton`, 57×58 px at rel `1107,39`), clearing resets text and hides it. `Value.SetValue`
  did **not** navigate to SearchPage.
- Placeholder default = `SearchWatermark` “search” (title-cased “Search”); offline = “search offline tracks”.
- Suggestions overlay: `Suggestions` Grid under the TextBox; best-result control + ListView
  (`SuggestionItemInSearchControlTemplate`, Button rows, `0,7,0,0`), acrylic/blur border tinted with
  `AlertBackgroundColor`; hidden unless display mode = suggestions.

### 4.2 SearchPage (not reached live; from XAML + strings)

`Views/SearchPage.xaml` + `Controls/SearchResultsUserControl.xaml`. ContentGrid rows 48 / Auto / *:

- SearchTextBox at Row 0, `Margin=50,0,14,0`, border brush bound to Foreground.
- `SuggestionsBorder` at Row 2, `MaxWidth=1280`, border `#FFDDDCDA`, margin `0,8,0,0`: best result +
  suggestion ListView (see above).
- History mode: heading `SearchHistoryHeader` = **“Earlier searches”**, font 12 SemiLight `#FF8E8E8E`,
  margin `14,24,0,0`; history rows use `HistoryItemTextBlock` 18 DIP. `Search_ExamplesHeader`
  “Search examples” for examples.
- Results mode: `Pivot` (`SearchResultsPivot`) whose tabs are **“my music”** and **“catalog”**
  (`SearchType_local` / `SearchType_web`). Each item is a `SearchResultsUserControl` with section
  order from VM. Sections & headings (20 DIP Bold, `MaxWidth=1280`, margin `14,0`):
  **Artists, Albums, Tracks, Podcasts, Podcast episodes, Playlists**.
  - `Show all` = `SeeMoreButtonText`, 17 SemiBold, shown when artists/albums/podcasts > 5, tracks > 6.
  - Cards use the same adaptive wrap (162–254, gap 20); track section uses `SearchTrackDataTemplate`
    (`Margin=-14,7,-14,0`).
  - Connection failure: 24 Normal “Connection problems” + 13 `#A9A9A9` “Check your internet connection” + 16 blue retry (`Search_NoConnectionLine1/2`).
  - No results: 24 “Nothing found” + 13 “Search for something else:” + optional “Try re-phrasing your
    search request or search the catalog.” + 16 blue “Search again”.
- Search box on the page is the standard `SearchTextBoxStyle`; placeholder `SearchWatermark`.

**Labels (all 647 EN key→value pairs are in `labels-en.json`)**: `Search_NoConnectionLine1` “Connection problems”,
`Search_NoConnectionLine2` “Check your internet connection.”, `Search_HistoryHeader` “Earlier searches”,
`Search_ExamplesHeader` “Search examples”, `Search_NoResultsLine1` “Nothing found”,
`Search_NoResultsLine2` “Search for something else:”, `Search_NoLocalResultsLine2`
“Try re-phrasing your search request \nor search the catalog.”, `Search_Rerty` [sic] “Search again”,
`SearchWatermark` “search”, `SearchWatermarkOffline` “search offline tracks”, `SearchType_local`
“my music”, `SearchType_web` “catalog”, `SeeMoreButtonText` “Show all”.

---

## 5. Pages (content area `60,99,1144,778` px)

Every page uses the shell’s content rect and starts with a 48 DIP `SearchRow`. The common
scroll host is a `StickyHeaderListView` (sticky page title) and the common failure/empty overlay is a
centred StackPanel over the list. Shared page constants:

- Title styles: `ModernPageTitleStyle` = **28 DIP Bold**; at ≥640 DIP switched to
  `ModernDesktopPageTitleStyle` = **58 DIP Bold** (NoWrap, ellipsis). Detail heroes shrink 58→48.
- Title grid: `MaxWidth=1280`, padding `0,42,0,44` (Main, NonMusicCatalog) or `0,42,0,64` (most
  others) / `0,42,0,0` (My files, FonotecaTracks, PlayerTracks).
- Page side padding: Main landing / NonMusic catalog **40 DIP** (`Padding=40,0,40,40`); collections,
  FonotecaTracks, My files, detail lists **32 DIP**; Settings / Account **14→32 DIP**; narrow Main/NonMusic
  `14,0`; narrow My files 0; Radio default 32.
- `LoadingItemsControl` overlay (spinner 18.678 DIP, yellow accent `#FFCC00`, 1 s/360°), pull-to-refresh
  `LinearRefreshIndicarorControl` (accent line from top), `ShowsScrollingPlaceholders=True` on landing lists.
- Right-aligned header command buttons are 36×36 DIP round-ish transparent buttons
  (`TrackActionsButtonStyle`, CornerRadius 18, 24 DIP icon, hover `TrackButtonsHoverBackground`,
  pressed `TrackButtonsPressedBackground`).

### 5.1 Main (`MainPage`)

`Views/MainPage.xaml`, `SelectedMenuItem=main`, `PlayModeForPage=Main`. Live UIA: only error state.

- Rows: Search 48; `MainListView` StickyHeaderListView Row=1, padding `40,0,40,40`, sticky header
  `HeaderGrid` MaxWidth 1280 → `TitleGrid` padding `0,42,0,44` with title + `Refresh` button
  (`TrackActionsButtonStyle`, margin 8 left, SymbolIcon Refresh) at bottom-right.
- Content is a block feed selected by `LandingBlockTemplateSelector` (all in `Styles/LandingsStyles.xaml`
  + `Styles/Components.xaml`):
  - `PersonalPlaylistsMainScreenBlock` — `CarouselBlock` with a **28×28 avatar** + `FeedHeaderStyle`
    title (bound Title, e.g. “Playlists compiled for you”); items = `GeneratedPlaylistDataTemplate`.
  - `SimpleEntityMainScreenBlock` — `CarouselBlock` with Title / Description / Items / MoreButtonTitle
    “Show all” → `OpenMainSubpage`; items selected among `AlbumDataTemplate`, `ArtistDataTemplate`,
    `CatalogTrackDataTemplate`, `PlaylistDataTemplate`, `MixLinkDataTemplate`,
    `GeneratedPlaylistDataTemplate`, `AlbumChartItemDataTemplate`.
  - `PromotionsMainBlock` — promo banners.
  - `ChartMainScreenBlock` — chart block, narrow/wide “Show all”.
  - `PodcastsMainScreenBlock` — `CarouselBlock` more → `nonmusicCatalog`.
- `CarouselBlock` (Controls/CarouselBlock.xaml): grid of rows Auto/Auto/*/MaxHeight 94/Auto; title
  `FeedHeaderStyle` (20 Bold, line 22, margin 0,24) overridden `0,24,0,20`; description 14-ish, line 18,
  `TracksGrayBrush` (#888), margin `0,-18,0,20`; arrows 40×40 circles (`MainPageCarouselBackgroundBrush`
  #000 dark / #FFF light, shadow main page carousel shadow), chevron Segoe MDL2 10 px; items
  `CompositionCarousel` ItemSpacing 20, 4 columns at 800–1279 DIP (3 at 640–799, 2–3 below, full at
  ≥1280); narrow More button is full-width 16 SemiBold with a chevron.
- Header title resource: `Header_Main` = “home” → title-cased **“Home”** by code (not painted live).
  The observed error title is the shared error state (§7.1).

### 5.2 Stations (`RadioPage`)

`Views/RadioPage.xaml`, `SelectedMenuItem=radio`, `PlayModeForPage=Radio`. Title from `Radio_Title`
“stations” + `UpperCaseConverter(titlecase)` ⇒ **“Stations”**.

- Rows: Search 48 → `RadiostationsList` GroupedStickyHeaderListView, `Padding=32,0,32,18`, items
  **254–480 DIP**, spacing 20, `BringIntoViewMargin=0,48,0,0`, `SlideValue=0`.
- Sticky header: TitleGrid `0,42,0,64`; `DashboardView` ItemsControl below (adaptive wrap of
  `RadioStationSquareDataTemplate`; at ≥400×721: min 162 / max 254 / h-spacing 20 → observed width ⇒ 4 columns).
- Group header template: 20 Bold, line 24, margin `0,32,0,24`, keyed by `Header`.
- Station square card (`RadioStationSquareDataTemplate` in Components): 1:1 `AspectRatioControl`
  with station artwork on an `IconBackgroundColor` ellipse, 50 DIP play button + 50 DIP select arrow
  on hover (`HoverBackground` #000000A6-ish), name below 14 SemiBold line 20, margin `0,12,0,24`.
- Grouped list card: `RadioStationDataTemplate` (landscape 254–480 DIP).
- Error overlay: same 24/13/16 stack, action bound to `LoadRadioGenresCommand` (“Repeat”).
- Typical group names from resources: Mood / Genres / Activity (`Mood`, `Genres`, `Activity` at 0x14a1c–0x14a3c).

### 5.3 Podcasts and books (`NonMusicCatalogPage`)

`Views/NonMusic/NonMusicCatalogPage.xaml`; related `NonMusicCategoryPage`, `NonMusicCategoryItemsPage`.
`SelectedMenuItem=nonmusicCatalog`. Uses the **same landing shell as Main** (Search 48, list padding
40,0,40,40, max 1280, sticky title, Refresh, error overlay, block selector,
`LandingBlockTemplateSelector`). Category pages are card wraps (162–254, gap 20); episodes use track rows.
Label/key: `Menu_NonMusicCatalog`/`Header_PodcastsAndBooks` “Podcasts and books” (already title case).

### 5.4 Tracks (`FonotecaTracksPage`)

`Views/Fonoteca/FonotecaTracksPage.xaml`, `SelectedMenuItem=tracks`, `PlayModeForPage=OwnTracks`.
Title `TracksPageTitle` + titlecase (likely “Tracks”/“My music” family; not painted live).

- Rows Search 48 → `FonotecaTracksListView` StickyHeaderListView `Padding=32,0,32,8`, `SlideValue=170`,
  pull-to-refresh, `ItemTemplate=FonotecaTrackDataTemplate`.
- Sticky header: title (58 DIP at ≥640 / 28 below) in `TitleGrid` `0,42,0,0` MaxWidth 1280; commands at
  right bottom margin 0,0,0,12: **Filter** (`SymbolIcon Filter`, flyout: “All tracks” / “Downloaded tracks
  only”, semi-bold marks active) + **Refresh**; both only outside offline mode.
- Track table header (only when collection non-empty), `Padding=0,64,0,20`:
  columns **48 | 2* | Artist * | Album * | Like 36 | More 40**; texts **Track / Artist / Album**
  (titlecase via CaseConverter), 12 DIP, CharacterSpacing 100 (0.10 em), `TrackHeaderForegroundBrush`
  (#999 dark / #A9A9A9 light); info icon 13×13 at far right (margin right 6).
- Rows = `FonotecaTrackDataTemplate` → `TrackButton` → `CommonTrackTemplate` (see §9.2).
- Empty state: centered **“Nothing here yet”** (28 SemiLight) + **“Add your favorite tracks here”**
  (13 Normal `#A9A9A9`); optional “How do I get started” / catalog / recommendations links when relevant.

### 5.5 Albums / Artists / Playlists (`Fonoteca*Page`)

`FonotecaAlbumsPage`, `FonotecaArtistsPage`, `FonotecaPlaylistsPage`. All:
Search 48 → `GroupedStickyHeaderListView` padding `32,0` → cards; sticky title `0,42,0,64`; title 58/28;
commands right-bottom: sort (flyout), refresh; Albums: sort by name / date; Artists: sort by name / date;
Playlists: Add (plus) + Refresh. Card grid: adaptive wrap, **min 162 / max 254**, h-spacing **20**.

- **Album** card (`AlbumDataTemplate`): square cover 1:1, radius 8, cover image `UniformToFill`; title
  14 SemiBold line 20 max 2; artist 14 line 16 gray; extra text lines 14/12 gray; bottom padding 24.
- **Artist** card (`ArtistDataTemplate`): round ellipse cover (with artist placeholder icon), no square
  radius; three centred lines 14 SemiBold / 14 / 12; `ComponentsButtonRoundHoverTemplate` (round hover
  ellipse `#A6000000`, like 40 / play 50 / more 40).
- **Playlist** card (`PlaylistDataTemplate`): square cover radius 8 (GIF animated when focused/pointed?),
  title 14 SemiBold max 2, author/meta 14 gray, extra 14 gray.
- Empty blocks: 28 SemiLight centered title + 13 `#A9A9A9` centered subtitle; optional 320-wide
  hidden illustration (`Assets/Common/fonoteca.likes.jpg`, `fonoteca.empty.jpg`); offline-empty variant
  24 Normal + 13 + blue 16 action. Strings: “Nothing here yet” / “Tap the heart to add albums” /
  “Tap the heart to add artists” / “Here you'll find albums with tracks that you added to your playlists” /
  “You have no playlists with saved tracks” / “You have no favorite … with saved tracks”.

### 5.6 My files (`MyFilesPage`)

`Views/MyFilesPage.xaml`, `SelectedMenuItem=files`. Title `Header_MyFiles` “my files” ⇒ **“My files”**.

- Rows Search 48 → `LocalTracksListView` StickyHeaderListView `Padding=32,0`, `SlideValue=90`,
  pull-to-refresh, `VerticalAlignment=Top`; items: local track / folder / playlist templates.
- Sticky header: breadcrumbs (30 high) + `TitleGrid` padding `0,42,0,0`, title 58/28 (scale animation
  on scroll 1→0.8), commands right-bottom: **AddFolder** (folder+), **Sort**, **Refresh**.
- Table header (`TracksHeaderTitlesGrid`, padding `0,64,0,20`): columns 30 | 2* | Artist * | Album * | 40;
  sortable **Title / Artists / Album** buttons (`MyFilesHeadersButtonStyle`) with double sort arrows;
  info icon 13×13. At <640 the header collapses; Album column hidden at ≥640; it returns at ≥1024.
- Empty/loading: 20 DIP heading + 15 DIP gray note bound in header; the page’s empty state is
  “Nothing here yet” + “Add music from your device to keep it readily available.”; footer pill
  **Add music** (`AddLocalMusic`) height 48, CornerRadius 24, outline (`BasicOutlineButtonStyle`),
  icon AddFolder 24 + text 15. Strings: “Please wait. Compiling a list of local tracks...”,
  “There are no tracks in the folder”, “No files to play in the folder.”
- Sorting menu: By folder and file name / By title / By artist / By album / — / Ascending order / Descending order.

### 5.7 Details pages (from XAML; only blank behaviour observed)

- **AlbumDetailsPage** (`Views/Fonoteca/AlbumDetailsPage.xaml`, + `AlbumOfflinePage`): sticky header with
  `HeaderContent` height **304**, padding `0,52,0,36`, cover **216×216** with `DropShadowPanel`;
  title 58 Bold (shrink 48) uppercased via `UpperCaseConverter`; artist link; meta/year; play/shuffle/like/more
  actions; track list with table header; `ContentPadding=32,14,32,12`; slide/fade hero animation.
  Mute/muted branches etc.
- **PlaylistDetailsPage** (+ `PlaylistOfflinePage`): same hero; avatar + author line, description,
  “Compiled by”, duration/track count; cover 216; title 58→48.
- **ArtistCatalogPage**: header 348 (DesktopHeaderGrid) / HeaderContent 314, padding `0,70,0,36`;
  artist name 58; circular image; “Popular tracks” (20 Bold), “Popular albums”, “Official pages”;
  follow/like, play, more; track/album lists.
- **ChartPage** (`Views/MainSubPages/ChartPage.xaml`): editorial hero with cover-art background
  (blurred/cover image), cover + title 58, chart track list; header 304; `ContentPadding=32,14,32,12`;
  slide animations; sticky table header.
- Other views present in the package (useful for feature completeness, not rendered): `ArtistAlbumsPage`,
  `ArtistTracksPage`, `EditorialCategoriesPage`, `EditorialCategoryPage`, `FeedPromoPage`, `GiftPage`,
  `HotKeysPage`, `OverlayPlayerPage`, `PlayerPage`, `PlayerTracksPage`, `WizardPage`, `FirstLoadPage`,
  auth pages, payment pages, `TagPlaylistsView`, `Metatag*`, `AccountSuggestionsPage`, etc.

**Live blank-page observation**: invoking **Go to album** for “Bone” opened AlbumDetailsPage; the whole
content rect became empty (no title, no error, no spinner exposed by UIA), with `PART_BackButton` at
`0,0,60,40` in the titlebar. Back returned to Main with the error overlay. Treat blank detail pages as
the offline/unknown state; implementations should show a loading/error fallback.

---

## 6. Settings page — structure (not painted live; from XAML + VM strings)

`Views/SettingsPage.xaml`; VM = `SettingsViewModel` (property names recovered from binary strings at
`0x00d087–0x00d0a5`). Selecting Settings in the live app showed the **global error** for all pages;
a re-check after a 5 s wait gave the identical tree (`ref/uia-settings-waited-5s.txt`), no settings
content ever appeared, and `getWindows()` showed no separate content/island window (only transient
`PopupHost` tooltips). The decompiled XAML is the source of truth.

### 6.1 Frame

- Rows: `SearchRow` 48; `ContentScrollViewer` Row 1 (HorizontalScrollMode Disabled, Vertical Enabled,
  Padding **14,0,16,0**; at ≥640 DIP **32,0,32,0**). Content: `ContentGrid` → `StackPanel MaxWidth=1280`.
- `TitleTextBlock`: margin `0,42,0,64`; `ModernPageTitleStyle`, switched to desktop style at ≥640 DIP.
  Text = `Header_settings` “settings” → **Settings**.
- Layout states: Narrow (default, 1 column); **Tablet ≥640**: desktop title + 32 side padding;
  **DesktopLayout ≥960** (captured width 963 qualifies): two-column arrangement:
  - Row 1 RelativePanel: `NetworkModes` (left) · `Theme` right of it.
  - Row 2: `StartupTask` left (width 372) · `Language` below StartupTask (max 270 wide combo).
  - Row 3: `PremiumSwitches` left (width 372) · `Cache` right of it.
  - `ButtonsPanel.MaxWidth=770`; all group widths 372; horizontal gap 20.
- Group heading style: **19 DIP / line 24**; description **14 / 20** `#FFA9A9A9`; spacing between rows:
  heading bottom 20, radio/toggle bottom 20 (third radio 50), description bottom 50; section transitions
  use 40–50 margins.

### 6.2 NetworkModes (heading = *internet connection*)

XAML: one 19/24 heading + **3 RadioButtons** `GroupName="NetworkMode"` (margins bottom 20, 20, 50).
Resources/VM: `NetworkMode_Any` “Wi-Fi and mobile network”, `NetworkMode_Any_Desktop` “Any network”,
`NetworkMode_WifiOnly` “Wi-Fi only”, `NetworkMode_Offline` “Offline mode”.
Likely desktop set/order (VM property order, **unverified**): **Any network · Wi-Fi only · Offline mode**.
Mobile substitutes “Wi-Fi and mobile network”. Changing mode may show transient dialogs
(“Switching to offline mode...”, “Offline mode enabled”, “Internet connection required”).

### 6.3 Theme

`Settings_AppTheme` **“App theme”** heading + **3 RadioButtons** `GroupName="Theme"` (margins 20, 20, 50):
**From system settings · Light · Dark** (`Settings_AppTheme_System`, `_Light`, `_Dark`).
Changing theme shows the note “Changes will come into effect when you restart the app” with a blue
**restart the app** action (`Settings_AppShouldBeReseted_Part1/2`; `RestartApplicationCommand`).
(XAML declares 3 radios; the VM also carries `SelectedTheme`, `SelectThemeCommand`, `Themes`.)

### 6.4 StartupTask

`StartupTask_SettingsToggleTitle` **“Launch app at system startup”** heading + one `ToggleSwitch`.
Manifest StartupTask id `YandexMusicStartupId` (Enabled=false by default). If the user disabled it in
Windows, a helper text explains Task Manager → Startup (`StartupTask_ManualEnableInstructions`).

### 6.5 Language

`Settings_ApplicationLanguage` **“App language”** heading + `ComboBox` (FontSize 14, Width 270,
margin bottom 50; option list = `LanguagesList`, includes OS default “From OS settings”) + a wrapping
TextBlock (14/20) below with the restart note and blue restart link. `String_SystemDefaultLanguge`
[sic] = “From OS settings”.

### 6.6 Premium switches (4 rows; group has no visible heading)

XAML order/structure: (1) heading + ToggleSwitch; (2) heading + ToggleSwitch + description; (3) heading
+ ToggleSwitch + description; (4) heading + ToggleSwitch. Resource/VM mapping:

| # | Heading | Toggle | Description |
|---|---|---|---|
| 1 | **HQ sound** (`Settings_HighQuality`) | `HighSoundQuality` / `HighQualityToggleHeader` | none; if not subscribed → HQ alert (“Subscribe to play and save high bitrate music”, buttons Back / Subscribe). `HiqhQualityAlert_*`. |
| 2 | **Sync across devices** (`Settings_SyncQueueToggleTitle`) | `SyncQueueEnabled` / `SyncQueueHeader` | “Pick up where you left off on a different device” (`Settings_SyncQueueToggleDescription`) |
| 3 | **An infinite stream of music** (`StartupTask_EndlessMusicToggleTitle`) | `EndlessMusicEnabled` / `EndlessMusicToggleHeader` | “When your playlist ends, we'll turn on a station with similar songs” (`StartupTask_EndlessMusicToggleDescription`) |
| 4 | **Don't go to sleep during download** (`Settings_DoNotSleep`) | `DoNotSleepWhileLoading` / `DoNotSleepToggleHeader` | none |

Order is inferred from the XAML shape + VM property names; not painted live.

### 6.7 Cache / saved tracks

- Heading `Settings_Storage` **“saved tracks”** (19/24, margin bottom 4).
- Big number: **44 DIP Light / line 40** (`DownloadedMusicFilesSize`) + unit **16 DIP** beside it at
  margin `4,10,0,0` (e.g. “1.2 GB · of 8 GB”; unit strings `String_GB`, `String_MB`).
- **ClearCacheButton**: text = `Settings_DeleteStoredMusic` **“Delete tracks from device”**, height 40,
  padding `20,0,20,4`, border `#FFCCCCCC`, `HeaderActionsButtonStyle`, font 13, margin `0,0,0,20`.
- Description 14/20 `#A9A9A9` max 270: either `Settings_RemoveSingleTrackHint` (“To remove a single track,
  tap and hold it. Then select "Remove from device".”) or `Settings_TracksWillBeOnline` (“All tracks will
  remain in your Yandex Music collection and will be available online.”), margin bottom 50.
- Confirm dialog: title **“Delete all tracks?”**, body **“Music will stop playing while the tracks are
  being deleted.”**, actions **Delete tracks from device** / **Cancel**.
- `IsOfflineModeWithDelay`, `IsSwitchingMode` exist for mode switch feedback.

### 6.8 About area, links, version, developer block

- Row 3 heading TextBlock: 19/24, margin `0,16` (likely `Header_About` **“about the program”**).
- `ButtonsPanel` GridView: `ItemsWrapGrid MaximumRowsOrColumns=2`, MaxWidth 400 (770 desktop), each
  button **372 wide**, transparent `SimpleButtonStyle`, text 14 DIP in accent colour; the **6th** button
  uses `AboutTextButtonTextStyle` (16 DIP, YandexBlue #177BC9). Nine buttons; VM property names paired
  with resource keys (order inferred; **not visually verified**):
  1. `RateApplicationDesktopButtonText` = `String_RateApplication` **“rate the app”**
  2. `SendFeedbackToDevelopersButtonText` = `String_SendFeedbackToDevelopers` **“Contact developers”**
  3. `NetworkDiagnosticsButtonText` = `NetworkDiagnosticsDialog_Title` **“Connection speed”**
  4. `ViewOtherAppsDesktopButtonText` = `String_OtherApps` **“other Yandex apps”**
  5. `ViewLicenseAgreementDesktopButtonText` = `String_LicenseAgreement` **“license agreement”**
  6. `ViewComponentsDesktopButtonText` = `String_Components` **“third-party components”** (the blue 16 DIP one)
  7. `ViewHelpDesktopButtonText` = `String_Help` **“help”**
  8. `ViewHotKeysDesktopButtonText` = `String_HotKeys` **“hot keys”**
  9. `SendLogsButtonText` = `UploadLogs_ButtonTitle` **“Upload error logs”** (only if `IsSendLogsButtonVisible`; internal/debug builds)
  (The VM exposes all nine commands; the 6th is styled differently — an “About”/in-app link.)
- `VersionBlock`: 1.2 px separator `MainForeground` opacity 0.08 margin `0,20,0,10`; logo 20×20;
  product text 16 DIP CharacterSpacing 30; version + date right, 14 DIP `#777777`, CharacterSpacing 30,
  margin right bottom 20. Formats: `String_VersionStringFormat` “Version {0}.{1:D} {2:d MMMM yyyy}.”,
  `String_VersionShortStringFormat` “Version {0}.{1:D}”, `String_BuildStringFormat` “Build {0}.{1}”.
  At capture: version would be 4.54.8517.0 (package), build from VM `ApplicationBuild`.
- `DevelopSettingsControl` Row 5 (hidden unless developer): error level, environment, passport
  environment, send logs, etc. (`IsDevelopBlockVisible`, `Environments`, `ErrorLevels`, `SelectedErrorLevel`).

### 6.9 Other Settings strings / behaviour

`Settings_ConnectionToInternet`; `Settings_DeleteUserMusicMessageBox_Title/Content`;
`Offline_NoCachedTracksMessageBox_*`; `Offline_Warning*`; `NetworkDiagnosticsDialog_*`
(“Connection speed”, Check, Copy to clipboard, Cancel; height 150, max width 500);
`HiqhQualityAlert_*`; `SubscriptionCacheMessageBox` (“Get a subscription” / only subscribers can save);
`Payment_TimeoutError`; etc. All are in `labels-en.json`.

---

## 7. Account page (not painted live; from XAML)

`Views/AccountPage.xaml`, `SelectedMenuItem=account`; bound to `UserAuth`, `AccountInfo`,
`ProfileDisplayInfo`, `PaymentInfo`, `PageTitle` (likely **Profile** from `ProfilePage_Header`),
`FriendlyName`, `LoginText`, `ProfilePictureUrl`, `IsPlusVisible`.

- Rows: Search 48; `ScrollViewer` Row 1 with `ContentGrid` margin `14,0,16,18` (32,0,32,18 at ≥640);
  StackPanel MaxWidth 1280; title 58/28, margin `0,42,0,64`.
- `NarrowUserGrid`: avatar ellipse **69.33×69.33** in a 82 DIP column; name **18 DIP Normal** (+ 16 px
  `yandex_plus.svg` badge when Plus); login **13 DIP SemiLight** `#A9A9A9`; then info lines:
  “FirstLine” **20 DIP Normal**, second/third **13 DIP SemiLight** `#A9A9A9` (margin 4/9).
- Subscription block (row 5, margin `0,8,0,18`): Year button (17pt title + 17pt price + 11pt saving) and
  Month button (17pt title + price + 11pt trial), `YearSubscriptionButtonStyle` / `MonthSubscriptionButtonStyle`;
  texts “Yearly subscription”, “Monthly subscription”, “First month free”, “Save up to {0}”,
  “Trial period ends in 2 days”, “Start free month”, etc.
- `SubscriptionBenefitsGrid`: heading 14 DIP uppercased “Why subscribe?”; four rows 17 DIP with icons:
  **Free access to all tracks · Offline mode · HQ sound · No ads**.
- Links (SimpleButtonStyle + `TextButtonTextStyle`): **Manage subscriptions** (“Manage your
  Yandex.Plus subscription” via ProfileDisplayInfo), **Manage your Yandex.Plus subscription**,
  **Manage family access**, **Enter gift code**, **Log out**.
- Logout confirmation: “Are you sure you want to log out? \nIf you log in to a different account,
  all tracks saved for offline listening will be deleted from your device.” (not invoked).
- On the live app the sidebar account row was the only visible account UI: avatar (30 px/24 DIP) +
  hidden name + “Not subscribed”.

---

## 8. Player bar, queue, flyouts, context menu

XAML: `Controls/MiniPlayer/MiniPlayerControl.xaml` (1225 lines), `MiniPlayerProgressSlider.xaml`,
`MiniPlayerAudioSettingsFlyout.xaml`, `EqualizerFlyout.xaml`, `MiniPlayerVolumeControl.xaml`,
`Controls/ContextMenus/TrackContextMenu.xaml`; styles in `Styles/MiniPlayerStyles.xaml`.

### 8.1 Layout (observed, 963 DIP effective width)

`PlayerPanelPaddig="16,4"`. Grid row3, background `MiniPlayerBackgroundBrush` (#222 dark / #F2F2F2 light).
Body 58 DIP (72–74 px) with a 50×50 DIP (63 px) button row; the **12 DIP seek bar sits above the body
and overlaps the page** (x full window). Desktop mini player grid columns:

`[PlayerControls: Prev, Play, Next] [Repeat, Shuffle] [TrackGrid: cover/title/artist + Like + Block + More] [TracksList] [PlaybackSpeed] [AudioSettings] [CompactOverlay] [FullScreen] [MobileMore]`

Measured button rects (px rel. window): Previous `20,882,63,63` **(disabled at capture)**; Play
`86,882`; Next `151,882`; Repeat `216,882`; Shuffle `283,882`; Cover `366,882,65,63`; TitleButton
`446,885,40,27`; ArtistButton `446,915,40,22`; Like `506,882`; Dislike/Block `573,882`; More
`639,882`; TracksList `920,882`; AudioSettings `986,882`; CompactOverlay `1052,882`; FullScreen
`1118,882`. There is a flexible gap between More (ends 702) and TracksList (starts 920) — the `*`
column. `PreviousButton` disabled initially (queue at first track, not playing).

- Cover: 50 DIP rounded 4, margin right 12 (`36 px`); placeholder gradient `#323232→#272727` with
  `TracksIcon`; title **14 DIP SemiBold / line 20** (“Bone”), margin top 2; artist **12 DIP SemiBold /
  line 16** (“SCB”) — both use `MiniPlayerForegroundBrush` (#FFF dark / #222 light); ellipsis; clickable →
  album/artist; tooltips repeat the text.
- Buttons are transparent 50 DIP sq with 24 DIP PathIcons (`PrevIcon`, `PlayIcon`/`PauseIcon`,
  `NextIcon`, `RepeatIcon`/`RepeatOnceIcon`, `ShuffleIcon`, `LikeIcon`/`LikeFilledIcon`, `DislikeIcon`,
  `MoreIcon`, `TrackListIcon`, `VolumeIcon`, `CompactOverlayIcon`, `FullscreenIcon`); hover background
  `MiniPlayerRevealBackgroundBrush` / `MiniPlayerButtonStyle` states; checked/toggled buttons use
  `MiniPlayerToggleButtonStyle` (`MiniPlayerToggleButtonCheckedBackgroundColor` #12FFFFFF dark /
  #224B4B4B light).
- Seek: `MiniPlayerProgressSlider` height 12 DIP; Row 0 slider height 12, track thickness 4 DIP;
  background `#14FFFFFF` dark / `#14000000` light, streaming segment `#14FFFFFF` / `#14222222`, played
  part `MiniPlayerForeground`; Thumb (2×2 → grows); `PlayedTime`/`TotlaTime` borders are `Opacity=0`
  and only appear as tooltips above the bar: **“0:00” / “4:16” are not permanently visible**. UIA
  still exposes them at `8,836,33,24` and `1163,836,33,24` (Time automationId both; `Slider` automationId).
  Slider value was 0; Duration 4:16 (256 s).
- Responsive visual states (DIP): `NarrowLayout` <470: hide prev/next/track grid/More/Audio/queue; show
  centered phone title + `MobileMoreButton` + overflow items. `Tablet470Layout` ≥470; `Tablet600Layout`
  ≥600 (audio toggle visible); `Tablet740Layout` ≥740 (More→MobileMore); `DesktopLayout` ≥950 shows
  CompactOverlay + FullScreen + Block and hides Dislike/FullScreen from overflow. `BigCompactStates`
  has `CompactState` (mini player) and `BigState` (overlay/full player, transparent bg, collapsed
  fullscreen, etc.).

### 8.2 Controls behaviour / extra flyouts

- `PlayButton` toggles `PlayOrPauseCommand`; tooltips: Play/pause, Play next track, Play previous track,
  Repeat on/off, Shuffle on/off; `IsPreviousButtonEnabled`, `IsMediaControlsEnabled` gate states.
- `Repeat` cycles Repeat off → repeat all → repeat one (icons `RepeatIcon`, `RepeatIcon`?, `RepeatOnceIcon`;
  tooltip `Repeat playlist` / `Repeat track` / `Repeat off`).
- `LikeButton` → Like/Unlike; `BlockButton` → Dislike; both `IsEnabled` and Visibility bound.
- `TracksListButton` (Queue): toggle; in UIA, setting it `true` replaced the content with
  `PlayerTracksPage` (**Playback queue**) — see §8.4.
- `AudioSettingsToggle`: flyout with **Equalizer** toggle, **HQ** toggle/button, and volume control.
  Equalizer flyout: MaxHeight 255, 10 bands (30/34 px columns), presets (Default, Custom settings,
  Amplify bass, Amplify treble, Full bass and treble, Laptop speakers, Large Hall, Concert, Club music,
  Classical music, Dance, Party, Pop, Reggae, Rock, Ska, Soft, Soft Rock, Techno). No live capture.
- `CompactOverlayButton` / `FullScreenButton` / Cover / Title → big player (`OverlayPlayerPage` /
  `PlayerPage`). `MoreButton` → `OverflowItems`.
- `PlaybackSpeedToggle` (e.g. “1×”) only when `ClockRateVisibility`; hidden in this state.

### 8.3 Player More overflow (live, 2026-12-27)

Popup `Menu` automationId `Menu`, 273×390 px at rel `534,487`; items 44 DIP tall (55 px), min width
160 DIP, text left inset 50 px (icon column). **Items observed for “Bone”** (track is already liked):

| Order | Text | automationId | Icon |
|---|---|---|---|
| 1 | Download | `DownloadButton` | DownloadIcon |
| 2 | Station by track | `TrackRadio` | RadioIcon |
| 3 | Add to playlist | — | PlusIcon |
| 4 | Go to album | — | AlbumsIcon |
| 5 | Go to artist | — | ArtistsIcon |
| 6 | Share ▸ | `ShareMenuItem` | SymbolIcon Share (submenu) |
| 7 | Remove from music library | — | DeleteIcon |

Share submenu (200×120 at `801,762`): **Copy link** (Symbol Link) · **More...** (Symbol Share).
`TrackContextMenu.xaml` declares the full conditional set: Like/Unlike, Download, Remove from device,
Station by track, Add to playlist, Go to album, Go to podcast, Go to artist, Go to artists ▸,
Show lyrics, Share ▸ (Copy link, More...), Dislike, Remove from music library, Remove from playlist.
The narrow (<640) menu has a custom 320×98 header (cover 74; “NOW PLAYING” 12; title 16 SemiBold;
artist 14 #777) and 2×2 36-high action buttons (Like / Download / …).
`LocalItemContextMenu.xaml` is the file/folder variant.

### 8.4 Queue page (live)

Triggered by `TracksListButton`; UIA: `PlayerTracksListView`, bounds same as content `60,99,1144,778`;
`PART_BackButton` appears in titlebar; Search row remains. Page = `Views/PlayerTracksPage.xaml`,
VM `PlayerTracks`; title bound `PageTitle` + titlecase (`String_Queue` = “Playback queue”, though the
header text was not exposed in the captured UIA tree). Rows observed: **75 px = 60 DIP** high; cover
**60 px = 48 DIP** at row left; title TextBlock at rel `550` (x≈67 DIP into row) 14 DIP; artist button
starts at `1132` (≈533 DIP into row); duration right at `1486` (4:16 etc.); row width 1064 px from
x=466. 16 tracks were present in the restored queue. Header includes a title (58/28) and 36×36
Repeat/Shuffle toggles; track table headers (like Fonoteca). Toggle TracksListButton again returns to
the page; in our session the selected page then showed Main (queue opened from Stations).

### 8.5 Player button / tab details worth copying

- MiniPlayerButtonStyle: transparent background; 50×50 DIP hit area; 24 DIP icons; hover/pressed
  reveal backgrounds (#12FFFFFF etc.); round toggle backgrounds; tooltips for every button.
- Text tooltip for time uses `MiniPlayerTimePopupBackgroundBrush` (#4B222222 dark / #4BFFFFFF light)
  with `MiniPlayerTimePopupForegroundBrush`; padding 2 + margins.
- Playback unavailable state uses `play_disabled*` images and muted opacity in legacy assets.

---

## 9. Shared visual patterns / states

### 9.1 Connection error (live on all pages)

Exact UIA at observed width:

- `Connection problems` — bounds rel `490,444,285,40`; font **24 DIP Normal**, centre-aligned, default
  foreground (#FFF dark / #222 light); text is one line.
- `Check your internet connection` — `520,485,225,22`; **13 DIP Normal**, `#FFA9A9A9` hard-coded
  (same in light theme), centre.
- `Repeat` — button `601,525,62,27`; **16 DIP Normal**, `#177BC9`; transparent `SimpleButtonStyle`
  (left/top aligned content but button centred in stack); text-only, no border/background.
- Stack: centered vertically in content with `Margin=0,16,0,0`, horizontal margin 14; spacing
  ~1 px/14 px; each TextBlock wraps and centres. No illustration or icon in this state.
- Same component appears on Search results (with `Search_NoConnectionLine1/2`), Radio, Main,
  NonMusic, Settings? (Settings never loaded), Account etc.
- Action is **Repeat** here, **Search again** in Search; `RetryButtonText` = `String_Retry`
  “Repeat” in the Fonoteca view-model.

### 9.2 Track row (`CommonTrackTemplate`) — used by Tracks, queue, search, album/playlist lists

- Desktop height **58 DIP** (70 below 500 DIP); columns 48 | 2* | Artist * | Album * | Like 36 | More 40.
- Cover 48×48, CornerRadius 4; placeholder `track_placeholder.svg` 32×32; image 48×48 UniformToFill.
- Titles: column 1 margin `18,0,0,0`, row: Title **14 Normal**, line 14, with optional 11×11 explicit
  “E” badge (margin 8,2); mobile shows artist under title (`MobileArtistTextBlock`, 14, gray).
  Artist button column 2 (text 14, margin 18,5,5,5); Album button column 3 (14, `TracksGray` #888).
- Col 4 heart 24×24, `TracksGray` outline / `LikeFilledIcon` for liked; Col 5 `More` button.
- Hover / now-playing backgrounds span all columns: hover `TrackButtonsHoverBackground`, now playing
  `TrackNowplayingBackground`; download rings top-right; pulsing yellow dot (15 DIP, 0.3 s scale 1→0.6
  autoreverse) inside a `#CC222222` 48×48 cover overlay when playing.
- Hover play overlay: 30 DIP yellow circle `YandexAccentButtonBrush` with 18 px `play_icon.svg`.
- Row click plays; title/artist/album links navigate; right-click opens the track context menu.
- `FonotecaTrackDataTemplate` = TrackButton Context=Fonoteca; local rows (`LocalTrackDataTemplate`)
  use 30 | 2* | * | * | 40 columns (no Like column); queue uses `PlayerTracksPage` variant; chart has
  `ChartTrackTemplate` with position number.

### 9.3 Empty states (summary)

| Context | Title | Subtitle | Action |
|---|---|---|---|
| Tracks | Nothing here yet (28 SemiLight) | Add your favorite tracks here (13 #A9A9A9) | optional blue 16 “How do I get started” / links |
| Albums | Nothing here yet | Tap the heart to add albums | — |
| Artists | Nothing here yet | Tap the heart to add artists | — |
| Playlists | (empty playlist) “The playlist is empty” / “Nothing here yet” | “Tap the heart to add tracks to this playlist.” / “To save a track here, tap and hold it and choose "Add to playlist".” | — |
| My files | Nothing here yet | Add music from your device to keep it readily available. | Add music pill (48 high) |
| Offline variants | 24 Normal | 13 #A9A9A9, width 200/220 | 16 blue, e.g. Disable offline mode |
| Search | Nothing found | Search for something else: / Try re-phrasing... | Search again |

Empty states are centred; title + subtitle widths cap ~200 DIP; lists disappear (no headers).
The `fonoteca.likes.jpg` / `fonoteca.empty.jpg` 320-wide illustration is present but `Visibility=Collapsed`
in the albums empty grid at this version (available if a richer empty state is wanted).

### 9.4 Loading

- `LoadingItemsControl` — 18.678 DIP yellow (`YandexAccentBrush`) rotating arc (1 s, 360°), placed
  over the content while items load (Row=1, overlay).
- `BusyIndicatorControl` — accent line at the top of the content (in the shell).
- `LinearRefreshIndicarorControl` / `RefreshIndicatorControl` — accent pull-to-refresh line from top.
- `LoadingIndicatorControl` — 21.33 DIP ring 20 % opacity + 14.66 DIP rotating arc with accent stroke.
- `MainListView.ShowsScrollingPlaceholders=True`; `LoadingItemsControl` visible while
  `DashboardStations` non-null etc. Skeleton style not captured.
- `CircularProgressBar` used for track download (12 DIP, accent segment, grey track).

---

## 10. Design system (implementable)

Full palette: see `design-tokens.json` → `colors.dark` / `colors.light` / `colors.brand`; visual board:
[`ref/design-board.png`](ref/design-board.png). Key values:

| Token | Dark | Light |
|---|---|---|
| Page background | `#181818` | `#FFFFFF` |
| Sidebar rail | `#141414` | `#F6F8F9` |
| Player bar | `#222222` | `#F2F2F2` |
| Popup / flyout | `#2B2B2B` | `#F2F2F2` |
| Alert / dialog | `#313131` | `#FFFFFF` |
| Primary text | `#FFFFFF` | `#222222` |
| Secondary text | `#A9A9A9` | `#777777` |
| Subtitles / menu | `#99FFFFFF` | `#777777` |
| Track gray | `#888888` | `#888888` |
| Table header | `#999999` | `#A9A9A9` |
| Sidebar fg / icon | `#CDFFFFFF` | `#222222` |
| Sidebar hover / pressed | `#333333` / `#777777` | `#14777777` / `#24777777` |
| Hover row | `#0AFFFFFF` | `#EEEEEE` |
| Pressed row | `#0FFFFFFF` | `#E3E3E3` |
| Now playing row | `#CC313131` | `#99EEEEEE` |
| Separator | `#4CFFFFFF` | `#E5E5E5` |
| Slider bg / streaming | `#14FFFFFF` / `#14FFFFFF` | `#14000000` / `#14222222` |
| Cover placeholder | `#323232 → #272727` | same |
| Round button border | `#33E5E5E5` | `#F6E5E5E5` |
| Notify dot | `#FFDB4D` | `#0077CC` |
| **Accent** | `#FFCC00` (hover `#FFD633`, button `#FFDB4D`) | same |
| **Link blue** | `#177BC9` | same |
| Yandex Plus | `#2E46E6` | same |
| Plus green | `#7BCF51` | same |

- Fonts: **Segoe UI** everywhere (weights Normal, SemiLight, SemiBold, Bold); **Segoe MDL2 Assets** for
  system glyphs. No custom fonts in the package. Font sizes/line heights in `design-tokens.json`
  → `typography.styles`; the most important: page title 58/28 Bold, feed header 20 Bold, group header
  20 Bold, card title 14 SemiBold/20, meta 14/16 `#888`, track row 14, table header 12 + 0.10 em,
  player title 14 SemiBold/20 + artist 12 SemiBold/16, error 24 / 13 / 16 blue, empty 28 SemiLight / 13,
  settings headings 19/24 + description 14/20, account name 18 + login 13 SemiLight.
- Corner radii: cards **8** (square covers); track-row/player covers **4**; buttons effectively 18 DIP
  (36×36 round action) / pill 24 (Add music); avatars/artist covers circles; no rounded content cards
  around lists (rows are full-bleed bands).
- Spacing: base 4; 8; 12; 16; 20; 24; 32; 40; 42/44/64 are title-area paddings. Gutters: 32 DIP
  collections, 40 DIP Main landing; column content max 1280; page title 42 top; card grid gap 20.
- Cards: 162–254 DIP adaptive wrap; min-height 70 text area; bottom padding 24; title 2 lines; hover
  overlay (`#A6000000` ellipse for artists; rectangle for album/playlist in default template).
- Buttons: transparent text/icon buttons; hover/pressed reveal; `SimpleButtonStyle` has no border/bg;
  header actions 36×36 round; primary CTA in dialogs uses YandexButtonStyle (yellow) vs gray secondary
  (`YandexGrayButtonStyle`); outline pill for Add music; border `#FFCCCCCC` for Clear cache.
- Iconography: 24 DIP PathIcons; 30 DIP yellow play circle; exact data in `icons.json`; path style
  names and the mapping used by nav/player/cards are listed there and in `design-tokens.json`.icons.
- Elevation/motion: cards flat; 40 DIP carousel arrow circles with drop shadow (Blur 12, opacity .2);
  detail hero cover drop shadow; track/title hover transitions 0.15 s; carousel 0.3–0.4 s; sticky
  header slide animations; pulsing now-playing dot/radio; accent spinner 1 s linear; page transitions
  EntranceThemeTransition stagger.
- Titlebar/system chrome: dark page with white title; system caption buttons styled by system; UWP
  theme affects system flyouts too.

### 10.1 Branding / assets

- App icon: **yellow broken ring + red-orange note** (sampled `#FCCA00` ring, `#FC3F1D` note; `logo.svg`
  400×400 with fill `#fc3f1d`; square 256 targetsize asset copied). `Assets/Logo.png` is the same ring
  art in a 159×216 crop.
- Text logo: `VectorIcons/text_logo.language-en.svg` (black) / `text_logo_dark.language-en.svg` (white),
  160×52 viewBox; also `.language-ru` variants (copy to ref/assets). `yandex_plus.svg` badge (120×??).
- Tile/splash bg `#404040`; wide/splash assets copied. Store logo etc. available.
- Illustrations: grey phone/heart wireframe `fonoteca.likes.jpg` 768×655; yellow accent variant
  `fonoteca.empty.jpg`; black heart-arrow `imloving.jpg` 220×220; radio placeholders; tutorials
  arrows (79×25), `no_avatar.png`. All in `ref/assets/`.
- Player legacy white icon PNGs (`ref/assets/player/`): 108×108 circled heart/dislike/list/volume/HQ/
  download; 77×77 prev/play/pause/next/repeat/shuffle — useful as fallback artwork. The current XAML
  uses vector `PathIcon` styles (`icons.json`), so prefer those for crisp scaling.

---

## 11. Reconstruction priorities (what to build first)

1. **Shell**: dark page `#181818`, 32 titlebar with logo + “Yandex Music”, compact rail 48 DIP or
   expanded 252 pane at ≥1024, 48 search, content max 1280, full-width 58+12 player bar. Render the
   global connection state at exact sizes (24/13/16 with blue Repeat).
2. **Player**: 50 DIP buttons in measured order, cover 50 radius 4, title/artist, seek line over
   content, overflow menu (Download, Station by track, Add to playlist, Go to album, Go to artist,
   Share, Remove from music library), queue page toggle, responsive ≥950 cluster.
3. **Cards & rows**: card grid (162–254, 8 radius, 14 SemiBold title + 14 gray meta), track rows
   (58 high, 48 cover radius 4, 14/14/14, 12-caps header, hover / now-playing), collection empty states.
4. **Pages**: Main landing carousels (4 columns at this width), Stations dashboard + groups, Podcasts
   landing, Tracks/Albums/Artists/Playlists collection surfaces, My files table + Add music pill,
   Account profile/subscription, Settings (full list in §6), Search page.
5. **Details + dialogs**: album/playlist/artist/chart heroes (304 header, 216 cover, 58 title), lyrics,
   playlist selector, subscription/feedback/network diagnostics dialogs, tutorial overlays.
6. **Polish**: exact icon paths (`icons.json`), 0.15 s hover transitions, accent spinner/refresh,
   sticky-title slide, focus/hover states, tooltips (nav in compact mode, player time tooltips).

WPF notes: Segoe UI ships with Windows; for **SemiLight** use `FontWeight="Light"` or the variable
`Segoe UI Variable`? (UWP used Segoe UI Static Semilight); SemiBold = `FontWeights.SemiBold`. UWP
`CharacterSpacing=100` = 0.10 em → WPF approximate with `TextBlock` letter spacing via `Typography`
or custom `TextBlock`; `CharacterSpacing=30` = 0.03 em. `CornerRadius` on borders in WPF via
`Border`/`Rectangle`; `PathIcon` Data can be used directly as `Path.Data` (numbers are absolute in
user units; icons are 24×24 layouts). WinUI Acrylic/Reveal effects are not required for a functional
clone; fall back to the solid `FallbackColor`s above. Use the 125 % measured px as DIP ×1.25 when
comparing; build the app at 100 % logical DIP using the DIP values.

---

## 12. What the original sends / privacy-relevant UI

Only what was **observed in the UI** (no packet capture or API probing in this task; see static-re and
api-probe deliverables):

- **Account identity is shown in the chrome**: the compact rail’s account item has the user’s
  profile picture (24 DIP ellipse) and UIA text nodes for the full display name and subscription status
  (`Not subscribed` observed); expanded pane shows the name + status as text. The profile page
  (not rendered) is bound to `FriendlyName`, `LoginText`, `ProfilePictureUrl`, subscription/payment
  info. Raw UIA dumps include the observed name; the report deliberately does not reproduce it.
- **Network state is surfaced globally**: “Connection problems / Check your internet connection /
  Repeat” on every page; the player and queue still work from cached data.
- **No consent/telemetry/privacy toggles** exist in the settings XAML. Settings contains network mode,
  theme, startup, language, HQ, sync queue, endless music, sleep-during-download, saved-tracks/cache,
  developer block, diagnostics (“Connection speed”), feedback (`Contact developers`), and a
  conditional **“Upload error logs”** action (`SendLogsCommand`). Account page shows subscription and
  payment info and a Log out confirmation warning that offline tracks are deleted when switching accounts.
- **Diagnostic/feedback surfaces** built in the app: `NetworkDiagnosticsDialog` (connection speed,
  copy to clipboard, check, cancel), `SendFeedbackDialog` (subject, message, return email),
  `SendErrorDialog`, `UploadLogs*` messages, rating prompts (`ReviewDialogControl`).
- Player “More” menu includes Download/Remove from music library (local library & cache management).
- The app stores an offline cache/local library (My files, saved tracks) — settings describe cache
  deletion; the sidebar account row reflects subscription state.

---

## 13. Known gaps / confidence

| Item | Confidence | Why |
|---|---|---|
| Window/shell geometry, player ordering, nav ids/labels, error state, overflow menu, queue rows, search text/clear | **Observed** | live UIA with bounds |
| Theme palette, control sizes, breakpoints, page XAML layout, card/track-row templates | **High (derived)** | exact decompiled XBF + theme dictionaries; not pixel-rendered |
| Settings & Account content and labels | **High (derived)**; order of radios/buttons medium | XAML + VM names + resource values; never painted live |
| SearchPage / details heroes / dialogs / audio flyout / full player | **Derived only** | not opened live (network error; UWP keyboard/popup limits) |
| Selected-nav fill, live active theme, actual cover colors, real icons vs legacy PNGs | **Unverified** | no screenshot; WinUI defaults + system dark inference |
| Visual pixel colors for light theme | **High (theme dictionary)**; never active in capture | Colors.Light complete; system dark |

**Screenshots**: unavailable after ≥6 attempts (`WINDOW_CHANGED` on each page, after `window.show()`,
and after waiting). If a follow-up needs pixels, capture from another session or run the app on a
non-125 % DPI display; the tree and XBF data here should make a faithful reconstruction possible
without them. See `ref/wireframe-observed-state-1206x952.png` for the observed layout mock and
`ref/design-board.png` for the visual tokens.

**App state left**: Main selected, connection-error view, search text cleared, player unchanged
(track “Bone”, paused at 0:00, duration 4:16), no modal/flyout in the UIA tree; `getWindows()` may
briefly retain ghost `PopupHost` windows. No playback started; no account/settings changes.

---

## 14. Artifact index (`reverse-engineering/ui/`)

| Path | What |
|---|---|
| `ui-spec.md` | this document |
| `design-tokens.json` | machine-readable palette/typography/geometry/ids/labels summary |
| `labels-en.json` | 647 English `Y.Music.Localization` key→value strings from resources.pri |
| `icons.json` | 52 PathIcon names → exact path data (from Styles/Icons.xaml) |
| `ref/wireframe-observed-state-1206x952.png` | **reconstruction wireframe** of the observed offline state with measured bounds (not a screenshot) |
| `ref/design-board.png` | palette, brand, type scale, layout tokens (not a screenshot) |
| `ref/assets/` | copied brand & illustration assets (logo, text logos, tiles, placeholders, radio art, player PNGs) |
| `ref/uia-*.txt` | raw live accessibility trees (details + bounds); search/queue/player menu etc. |
| `xaml/*.xaml` | all 161 decompiled XBF → XAML files (source for all page/layout details) |
| `xbf/*.xbf`, `xbf/_items.tsv`, `xbf/_strings.tsv` | extracted compiled resources + PRI item/string tables |
| `tools/` | PriDump, BatchXbf2Xaml, local NuGet feed/config, csc rsp files, build logs, image generator |

### Handy cross-references

- App shell: `xaml/_Files_Styles_MusicApplicationFrameTemplate.xbf.xaml`
- Theme colors: `xaml/_Files_Styles_Colors.Dark.xbf.xaml`, `...Colors.Light...`
- Page titles/headers: `xaml/_Files_Styles_HeadersStyles.xbf.xaml`, `...Styles.xbf.xaml`
- Player: `xaml/_Files_Controls_MiniPlayer_MiniPlayerControl.xbf.xaml`, `...MiniPlayerProgressSlider...`,
  `...MiniPlayerStyles...`
- Track rows: `xaml/_Files_Styles_Tracks.xbf.xaml`; cards: `...Components.xbf.xaml`; landing: `...LandingsStyles...`
- Settings: `xaml/_Files_Views_SettingsPage.xbf.xaml`; Account: `...AccountPage.xbf.xaml`
- Search: `xaml/_Files_Views_SearchPage.xbf.xaml`, `...SearchResultsUserControl.xbf.xaml`
- Context menu: `xaml/_Files_Controls_ContextMenus_TrackContextMenu.xbf.xaml`
