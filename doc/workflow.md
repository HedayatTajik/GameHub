# GameHub – Architecture & Agent Guide

This document explains how **GameHub** (currently featuring the pass-and-play party game **بازی شیاد / Imposter Game**) is structured, how its state and UI work, and which conventions future agents or developers must follow when editing or extending it.

---

## 1. Tech Stack & Hosting

- **Framework:** .NET 10 **Blazor WebAssembly** (Standalone WASM, `Microsoft.NET.Sdk.BlazorWebAssembly`)
- **UI Library:** `Radzen.Blazor` (`8.3.2`, Material base CSS + `DialogService` + `RadzenSwitch` + `RadzenTextBox`) + Bootstrap CSS + custom responsive design system (`wwwroot/app.css`)
- **Persistence:** Browser `localStorage` only (no backend, no database)
- **Audio & Haptics:** Pure Web Audio API synthesizer + `navigator.vibrate` (`wwwroot/js/gameHub.js`)
- **PWA:** `manifest.webmanifest`, `service-worker.js`, `offline.html`, maskable & standard PNG/SVG icons, live `beforeinstallprompt` bridge
- **Hosting & CI/CD:** GitHub Pages via `.github/workflows/gh-pages.yml` on push to `master` → `https://hedayattajik.github.io/GameHub/`

---

## 2. Project Structure

```text
GameHub/
├── .github/workflows/
│   └── gh-pages.yml                   # CI/CD: dotnet publish -> base href "/GameHub/" + .nojekyll -> GitHub Pages
└── GameHub/
    ├── GameHub.csproj                 # BlazorWASM SDK, Radzen.Blazor, EmbeddedResource Data\*.json
    ├── Program.cs                     # WebAssemblyHostBuilder & DI registration
    ├── Data/
    │   ├── words.json                 # Persian (fa) word pool: 8 categories × 3 levels (331 words)
    │   ├── words_de.json              # German (de) word pool: 8 categories × 3 levels (331 words)
    │   └── words_en.json              # English (en) word pool: 8 categories × 3 levels (331 words)
    ├── Components/
    │   ├── _Imports.razor             # Global Razor usings
    │   ├── Routes.razor               # Blazor Router + NotFound fallback
    │   ├── Layout/
    │   │   ├── MainLayout.razor(.css) # Responsive app shell + <RadzenComponents />
    │   │   └── NavMenu.razor(.css)    # Sticky frosted top bar, mobile drawer, Dark Mode, PWA install & Settings dialog trigger
    │   ├── Models/
    │   │   ├── Player.cs              # Player entity (round secrets marked [JsonIgnore])
    │   │   ├── GameSettings.cs        # Persisted settings (language, dark mode, sound, difficulty, categories, imposters, timer, hint)
    │   │   └── WordCategory.cs        # WordDifficulty enum (Easy=1, Medium=2, Hard=3), WordCategory, WordEntry
    │   ├── Services/
    │   │   ├── GameService.cs         # Central game state, role assignment, localStorage sync, avatar validation
    │   │   ├── WordService.cs         # Loads embedded JSON per language; shuffled non-repeating word queue
    │   │   ├── LocalizationService.cs # Full FA (RTL), DE (LTR), EN (LTR) UI strings
    │   │   └── AudioHapticService.cs  # JS interop for Web Audio SFX, haptics, theme/lang DOM sync & live PWA install state
    │   └── Pages/
    │       ├── Home.razor(.cs)                # Route "/" – hero landing screen & quick actions
    │       ├── ImposterGamePage.razor(.cs)    # Route "/impostergame" – lobby + Hold-to-Reveal card loop
    │       ├── SelectAvatar.razor(.cs)        # Responsive grid of 26 SVG avatars (marks selected & used)
    │       ├── AppSettingsDialog.razor(.cs)   # General app settings dialog (language, dark mode, sound, PWA, privacy, version)
    │       ├── GameSettingsDialog.razor(.cs)  # Imposter-specific game settings dialog (difficulty, categories, imposters, timer, hint)
    │       ├── Timer.razor(.cs)               # Route "/timer" – circular SVG countdown, pause, SFX/ticks, imposter reveal
    │       ├── AboutGame.razor                # Route "/aboutgame" – localized rules (FA/DE/EN)
    │       ├── Privacy.razor                  # Route "/privacy" – localized privacy policy (Play Store / TWA ready)
    │       └── NotFound.razor                 # Route "/not-found" & router fallback
    └── wwwroot/
        ├── index.html                 # WASM host page, anti-FOUC theme/lang script, SPA 404 redirect restore, Google Fonts
        ├── 404.html                   # GitHub Pages SPA deep-link redirect (pathSegmentsToKeep = 1)
        ├── offline.html               # Trilingual dark/light offline fallback page
        ├── app.css                    # Complete light/dark design tokens, mobile-first + tablet/desktop responsive layouts
        ├── manifest.webmanifest       # Store-ready PWA manifest (icons, maskable icons, shortcuts, screenshots)
        ├── service-worker.js          # Scope-relative static cache + navigation offline fallback
        ├── .well-known/assetlinks.json# Template for Android TWA Digital Asset Links
        ├── js/gameHub.js              # window.gameHub: Web Audio synth, haptics, DOM prefs, SW & PWA install subscriber bridge
        └── Icons/
            ├── avatar_1.svg .. avatar_26.svg  # 26 flat-vector circular SVG avatars (1-16 characters/animals, 17-26 humans)
            ├── mask.png                       # Hero emblem
            └── pwa-*.png / pwa-icon.svg / apple-touch-icon.png / screenshot-*.png
```

---

## 3. Core Architecture & State Flow

### Dependency Injection (`Program.cs`)
All services are registered as `Scoped` (in Blazor WebAssembly, a single scope lives for the browser tab):
- `LocalizationService` – holds current `Language` (`fa`, `de`, `en`), `IsRtl`, `Direction`, and all localized UI strings.
- `AudioHapticService` – wraps `window.gameHub.*` JS calls, implements `IAsyncDisposable`, and receives live `beforeinstallprompt` / `appinstalled` updates from JS via `[JSInvokable] NotifyPwaInstallState`.
- `WordService` – reads embedded `Data/words*.json` streams once per language (cached in `ConcurrentDictionary`) and maintains a Fisher-Yates shuffled queue per `(language, difficulty, selectedCategoryIds)` so words never repeat back-to-back.
- `GameService` – single source of truth for:
  - `Players` (saved to `localStorage["ImposterGamePlayers"]`)
  - `Settings` (saved to `localStorage["ImposterGameSettings"]`)
  - Active round state: `CurrentWord`, `CurrentCategoryName`, `CurrentCategoryIcon`, `CurrentDifficulty`, `ActiveImposterCount`, `IsGameInProgress`
  - Events: `OnSettingsChanged` and `OnGameStateChanged` (subscribed to by `NavMenu`, `Home`, `ImposterGamePage`, `Timer`, `AboutGame`, `Privacy`, `NotFound`).

### Gameplay Flow
```text
Home ("/")
  └─> Lobby ("/impostergame", gameStarted == false)
        • Add/remove players (min 3 to start; min 5 for 2 imposters)
        • Edit settings via top-bar ⚙️ or summary bar (opens GameSettingsDialog)
        └─> AssignRoles() -> Card Reveal ("/impostergame", gameStarted == true)
              • Top-bar ⚙️ button hides (IsGameInProgress == true)
              • <NavigationLock> blocks accidental exit without confirmation
              • Each player presses & holds button (Hold-to-Reveal) to view secret word or imposter role
              • Releasing immediately hides the card and reveals Next Player / Start Timer
              └─> Discussion Timer ("/timer")
                    • Picks random starting player; runs PeriodicTimer with IDisposable CancellationTokenSource
                    • Final 10s ticks + 00:00 alarm/vibration via AudioHapticService
                    • Pause/Resume + Reveal Imposter(s) & Word (confirms if time still running)
                    • New Round -> ResetRound() -> back to Lobby
```

---

## 4. Important Rules & Pitfalls to Preserve

1. **GitHub Pages Subpath (`/GameHub/`) – ALWAYS Use Relative Paths!**
   - `gh-pages.yml` rewrites `<base href="/" />` to `<base href="/GameHub/" />` during publish.
   - **Never** use leading `/` in `NavigationManager.NavigateTo("impostergame")`, `<a href="">`, `<img src="Icons/...">`, `GameService.GetAvatarUri`, `manifest.webmanifest`, or `service-worker.js`. Leading `/` escapes `/GameHub/` and breaks on GitHub Pages!
2. **Keep Secret Round Data Out of `localStorage`**
   - `Player.IsImposter`, `Player.Word`, and `Player.HasViewedCard` have `[JsonIgnore]`. Do not remove it, or players could inspect DevTools `localStorage` to cheat.
3. **Namespaces Mix (`GameHub.*` vs `ImposterGame.*`)**
   - `Models`, `Services`, and code-behind base classes (`ImposterGamePage`, `SelectAvatar`, `Timer`, `GameSettingsDialog`) live in `ImposterGame.*` and are referenced via `@inherits ImposterGame.Pages.<Name>` from `.razor` files in `GameHub.Components.Pages`. Keep these aligned when refactoring.
4. **Exit Guard & Hidden Settings During Active Games**
   - `GameService.IsGameInProgress` controls both hiding the ⚙️ Settings button in `NavMenu` and enabling `<NavigationLock>` on `ImposterGamePage` and `Timer`. Always call `GameService.ResetRound()` when leaving/ending a round.
5. **Hold-to-Reveal Anti-Jump & Touch Privacy**
   - `.mystery-card-back` and `.card-reveal-box` must keep matching `min-height` so the Hold button doesn't shift under the user's thumb when pressed. Keep `user-select: none`, `-webkit-touch-callout: none`, `touch-action: none`, and `@oncontextmenu:preventDefault="true"`.
6. **Theming & Anti-FOUC**
   - Light/Dark styles use CSS custom properties under `:root` and `html[data-theme="dark"]` in `wwwroot/app.css`.
   - `wwwroot/index.html` reads `localStorage["ImposterGameSettings"]` inline before first paint — if you rename `DarkMode` or `Language` on `GameSettings`, update the inline script in `index.html` and `offline.html` too.
7. **Service Worker Cache Versioning**
   - If you add/change precached files in `wwwroot/service-worker.js`, bump `CACHE_NAME` (e.g., `gamehub-wasm-v6`) so returning PWA users receive updates cleanly.
8. **Timer Lifecycle**
   - `Timer.razor.cs` uses `PeriodicTimer` + `CancellationTokenSource` + `IDisposable`. Keep cancellation and `OperationCanceledException` handling intact to prevent background timer leaks on navigation.

---

## 5. How to Extend the Game

- **Add Words or Categories:** Edit `GameHub/Data/words.json` (`fa`), `words_de.json` (`de`), and `words_en.json` (`en`). Keep identical category `id` values across all 3 files and populate `easy`, `medium`, and `hard` arrays with zero duplicates. Files are embedded automatically via `<EmbeddedResource Include="Data\*.json" />`.
- **Add New SVG Avatars:** Add `GameHub/wwwroot/Icons/avatar_27.svg` (using `viewBox="0 0 128 128"` with a circular `<clipPath>`) and increment `GameService.AvatarCount`.
- **Add a New Language:**
  1. Add `GameHub/Data/words_<lang>.json`
  2. Wire the file name in `WordService.LoadCategories`
  3. Add language handling in `LocalizationService` + `GameSettingsDialog.razor` + `AboutGame.razor` + `Privacy.razor` + `index.html` / `offline.html`
- **Add a Second Party Game to GameHub:**
  1. Reuse `GameService.Players`, `SelectAvatar`, `LocalizationService`, `AudioHapticService`, and `wwwroot/app.css` card/button classes.
  2. Add a new page under `Components/Pages/<NewGamePage>.razor` with `@page "/<newgame>"` (navigate without leading `/`).
  3. Add a game card on `Home.razor` and a link in `NavMenu.razor`.

---

## 6. Automatic Versioning (`X.Y.Z`)

- Configured in `GameHub/GameHub.csproj` via `<VersionPrefix>1.0</VersionPrefix>` + `<BuildNumber>` (defaults to `0` locally → `v1.0.0`).
- In `.github/workflows/gh-pages.yml`, `-p:BuildNumber=${{ github.run_number }}` automatically increments the patch version on every CI/CD run (`v1.0.1`, `v1.0.2`, …).
- Read at runtime via `GameService.AppVersion` (`AssemblyInformationalVersionAttribute`) and displayed at the bottom of `AppSettingsDialog.razor`.

---

## 7. Build, Test & Deploy Commands

```powershell
# Restore & build (Release)
dotnet restore GameHub\GameHub.csproj
dotnet build GameHub\GameHub.csproj -c Release

# Run locally (http://localhost:5183)
dotnet run --project GameHub\GameHub.csproj

# Test static publish output (same as GitHub Actions)
dotnet publish GameHub\GameHub.csproj -c Release -o release --nologo
```

Pushing to `master` automatically triggers `.github/workflows/gh-pages.yml` and publishes `release/wwwroot` to **GitHub Pages**.
