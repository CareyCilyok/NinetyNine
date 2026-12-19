# Defects log

<!-- markdownlint-disable MD024 -->
<!-- Duplicate section headings (### Symptom, ### Root cause, ### Fix options) -->
<!-- are intentional: each defect entry reuses the same subsection vocabulary. -->

Tracks bugs discovered during development. Entries are added as issues are found and kept after fixes land so future work can reference them.

---

## DEF-001 — Seeder idempotency short-circuits data migrations

**Discovered**: 2026-04-11 during Wave 4 post-integration testing
**Status**: Fixed — superseded by the Sprint 6 (S6.1) reconcile rewrite: `DataSeeder` now converges every seeded player to its template on each startup, gated by `SchemaVersion` (`CurrentPlayerSchemaVersion`), with an always-on password check. Status corrected 2026-12-12; the tactical heal pass from `cfb053d` described below is history.
**Severity**: Medium — blocked email/password login end-to-end testing until healed
**Owner**: backend

### Symptom

After Wave 3 (WP-11) added password hashing to the seeded dev test players, the three test players (`carey`, `george`, `carey_b`) in an existing MongoDB volume still had `passwordHash: ''` (empty string) and `emailAddress: ''` in their documents. Email/password login against any of them failed silently with "Invalid email or password." (from the auth service's no-enumeration generic error). Only the mock picker (which bypasses password validation) worked.

### Root cause

`DataSeeder.SeedAsync` uses a single-check idempotency guard:

```csharp
var existing = await playerRepository.GetByDisplayNameAsync(
    IDataSeeder.TestPlayerDisplayNames[0], ct);
if (existing is not null) return;  // short-circuit
```

When the `carey` player already exists (from an earlier seed run), the method returns early. This means any schema-level changes to seeded entities shipped in later WPs — new required fields, hashed credentials, visibility defaults — don't reach the existing records. The seeder is "idempotent for creation" but "non-reconciling for updates".

### Partial fix (cfb053d)

Added a `HealExistingTestPlayersAsync` pass that runs **before** the idempotency check. For each known test display name, if `PasswordHash` or `EmailAddress` is empty, it backfills them and saves. The heal itself is idempotent (zero-ops after the first successful run).

This covers the specific case we hit but does not address the underlying pattern.

### Remaining work (not yet scheduled)

The seeder should be refactored from "create once, skip forever" to **reconcile every startup**. Concretely:

1. For each known test player display name, either create or update the player document so that all fields match the seeded template (not just the ones currently in the heal pass).
2. Same for venues and games if we extend their schema in the future.
3. Keep idempotency: running the seeder twice on a fresh DB must not duplicate records (current state: ok, because we check existence before create).
4. Keep startup fast: if nothing changes, no writes should hit MongoDB (current state: the heal pass short-circuits on non-empty fields, so no write per unchanged record).
5. Consider a `SchemaVersion` field on seeded records so the seeder can cheaply detect when a reconcile is needed rather than field-by-field comparison.

### Why this isn't yet fully fixed

The heal-pass solution is tactical: it patches the fields we know are broken (`passwordHash`, `emailAddress`) and unblocks dev testing. A full reconcile rewrite is a small-to-medium work package and should land in a dedicated defect-fix WP, probably after the remaining redesign waves complete so it doesn't compete with UI work for ownership boundaries.

### Related risks surfaced during investigation

During the investigation two other bugs were found and fixed in commit `ef2a3b9`:

- **NavigationException swallowed in `HandleSubmitAsync`** — `New.razor` wrapped `Navigation.NavigateTo` inside `try/catch (Exception)`, catching the Blazor-internal `NavigationException` that signals the redirect. Fixed by moving `NavigateTo` outside the catch. Audit confirmed this was the only occurrence in the codebase (Login/Register/etc. use `try/finally` which is safe).
- **Data Protection key ring ephemeral across Docker rebuilds** — every `./deploy.sh rebuild` regenerated the DP key ring, invalidating all browser cookies (auth + antiforgery). Fixed by persisting `/var/ninetynine/keys` on a named volume, `chown $APP_UID` in the Dockerfile, and `AddDataProtection().PersistKeysToFileSystem(...)` in `Program.cs`.

These three issues surfaced together because the DP-keys issue caused the original antiforgery failure, which masked the New.razor NavigationException swallow, which in turn masked the seeder idempotency bug. Each layer had to be stripped away to find the underlying data defect.

---

## DEF-002 — `/players/me` is not a registered route (profile 404)

**Discovered**: 2026-04-11 during Wave 7 manual smoke testing (section 8 — Profile and Editing)
**Status**: Fixed (Sprint 3 S3.6, commit 4588897)
**Severity**: High — "View profile" in the user menu is unreachable for all authenticated users
**Owner**: frontend

### Symptom

Clicking **User menu → View profile** (or **Profile** in the primary sidebar) navigates to `/players/me` and renders the 404 "Not found" page.

### Root cause

[Profile.razor:1](src/NinetyNine.Web/Components/Pages/Players/Profile.razor#L1) declares a single route:

```razor
@page "/players/{PlayerId:guid}"
```

No route is registered for the literal `/players/me` path. However, both [UserMenu.razor:42](src/NinetyNine.Web/Components/Layout/UserMenu.razor#L42) and [NavMenu.razor:86](src/NinetyNine.Web/Components/Layout/NavMenu.razor#L86) link to `players/me`. Because `me` does not parse as a `Guid`, the router falls through to the not-found fallback.

Interestingly, [EditProfile.razor:1](src/NinetyNine.Web/Components/Pages/Players/EditProfile.razor#L1) **does** use the literal `@page "/players/me/edit"`, so edit works; only the profile view is broken.

### Fix options

1. Add a second `@page` directive to `Profile.razor`: `@page "/players/me"` and resolve the current `PlayerId` from `HttpContextAccessor` / `ClaimNames.PlayerId` when `PlayerId` is `null` in the route match. Preferred: consistent with `EditProfile.razor`.
2. Alternatively, change the nav links to resolve the signed-in player's `Guid` at render time and link to `/players/{id}`. Rejected: leaks identifiers into nav markup and forces a claim lookup in every layout render.

### Related risks

- None of the `Profile.razor` route-matching changes should affect the existing `/players/{guid}` route — the new `/players/me` route must be declared in a way that does not create ambiguity for `Guid` path segments (the router treats literal segments as higher-priority than typed constraints, so `/players/me` will match the literal route and `/players/{guid}` will continue to match real ids).

---

## DEF-003 — New Game form: duplicate `__RequestVerificationToken` causes 400 antiforgery failure on every submit

**Discovered**: 2026-04-11 during Wave 7 manual smoke testing (section 6 — Start and Play a Game)
**Status**: Fixed (pre-Sprint 0, explicit `<AntiforgeryToken />` removed from all forms)
**Severity**: **Critical** — no form in the application that uses `EditForm method="post"` can successfully post while DP keys are valid, because the rendered form always contains two `__RequestVerificationToken` hidden inputs.
**Owner**: backend / framework

### Symptom

Clicking **Start Game** on `/games/new` returns HTTP 400 with the message:

> A valid antiforgery token was not provided with the request. Add an antiforgery token, or disable antiforgery validation for this endpoint.

Reproduced deterministically via direct `curl` posts — see "Evidence" below.

### Root cause

Every Blazor SSR page in the app that uses an `EditForm` with `method="post"` renders **two identical** `<input type="hidden" name="__RequestVerificationToken">` elements in the final HTML. When the browser submits the form, both values are posted and end up in `HttpRequest.Form["__RequestVerificationToken"]` as a `StringValues` collection with two entries. ASP.NET Core's `DefaultAntiforgery.ValidateRequestAsync` implicitly coerces the multi-valued field to a single `string` (by calling `.ToString()` on `StringValues`), which joins the values with a comma — `"<tok>,<tok>"`. That joined blob is not a valid token, so validation fails with 400.

The duplicate token is emitted because:

1. [New.razor:38](src/NinetyNine.Web/Components/Pages/Games/New.razor#L38) (and every other form page in the codebase) contains an explicit `<AntiforgeryToken />` element.
2. In .NET 8 Blazor SSR, when an `EditForm` has `method="post"` **and** a `FormName` (which the `[SupplyParameterFromForm]` pattern requires), the framework's form mapping machinery injects a second `__RequestVerificationToken` hidden input automatically.

The result is two identical hidden fields with the same value — one from `<AntiforgeryToken />` and one from the framework's automatic injection.

### Evidence

Reproduced in-container without a browser. First, fetch `/games/new` to get the token and cookie:

```bash
curl -b cookies.txt -c cookies.txt http://localhost:8080/games/new -o newgame.html
grep -c '__RequestVerificationToken' newgame.html   # → 2
```

Then POST **with a single token** — succeeds:

```bash
curl -b cookies.txt -X POST http://localhost:8080/games/new \
  --data-urlencode "_handler=new-game" \
  --data-urlencode "__RequestVerificationToken=$TOKEN" \
  --data-urlencode "_model.VenueId=..." \
  --data-urlencode "_model.TableSize=SevenFoot"
# → HTTP 302 Location: /games/{guid}/play
```

POST **with two identical tokens** (what the browser actually sends) — fails:

```bash
curl -b cookies.txt -X POST http://localhost:8080/games/new \
  --data-urlencode "_handler=new-game" \
  --data-urlencode "__RequestVerificationToken=$TOKEN" \
  --data-urlencode "__RequestVerificationToken=$TOKEN" \
  --data-urlencode "_model.VenueId=..." \
  --data-urlencode "_model.TableSize=SevenFoot"
# → HTTP 400
```

Server access log confirms every browser POST to `/games/new` returns 400 in ~9 ms (well before any handler runs — antiforgery short-circuits the pipeline).

### Blast radius

This is not a `/games/new`–specific bug. Every page that follows the same pattern is affected:

- [Login.razor:40](src/NinetyNine.Web/Components/Pages/Login.razor#L40) — email/password sign-in
- [Register.razor:35](src/NinetyNine.Web/Components/Pages/Register.razor#L35) — account creation
- [ForgotPassword.razor:26](src/NinetyNine.Web/Components/Pages/ForgotPassword.razor#L26) — password reset request
- [ResendVerification.razor:26](src/NinetyNine.Web/Components/Pages/ResendVerification.razor#L26) — resend email verification
- [ResetPassword.razor:42](src/NinetyNine.Web/Components/Pages/ResetPassword.razor#L42) — new password submission
- [EditProfile.razor:118](src/NinetyNine.Web/Components/Pages/Players/EditProfile.razor#L118) — profile update
- [Venues/Edit.razor:47,140](src/NinetyNine.Web/Components/Pages/Venues/Edit.razor#L47) — venue add / edit
- [UserMenu.razor:60](src/NinetyNine.Web/Components/Layout/UserMenu.razor#L60) — sign-out POST
- [New.razor:38](src/NinetyNine.Web/Components/Pages/Games/New.razor#L38) — start new game

All of these will 400 on submit. The mock-sign-in picker worked only because it's a raw GET (`/mock/signin-as?displayName=…`) with no form POST — this is why the bug was not caught by prior ad-hoc testing.

### Fix options

1. **Remove the explicit `<AntiforgeryToken />`** from every form and rely on the framework's automatic injection. Smallest diff. Recommended.
2. Remove the automatic injection instead. Not available — the framework emits it unconditionally for `EditForm method="post"` with a `FormName`.
3. Custom antiforgery options that deduplicate multi-valued form fields before validation. Rejected — overrides framework internals and will break on upgrades.

A follow-up work package should add a `SmokeTests.cs` HTTP harness (see note in `docs/smoke-test-checklist.md` §390–398) that asserts exactly one `__RequestVerificationToken` hidden input per form, so this regression is caught in CI.

### Why DEF-001's "DP keys" fix didn't catch this

DEF-001 diagnosed that `./deploy.sh rebuild` regenerated DP keys and invalidated cookies. That fix made antiforgery tokens *decryptable* across rebuilds, but it did not address the duplicate-token bug. The prior symptoms ("could not decrypt") were replaced by the current symptoms ("not a valid token") — the latter has been present since the form pages were first written but was masked by the former.

---

## DEF-004 — New Game: table size picker is non-interactive (page renders as static SSR)

**Discovered**: 2026-04-11 during Wave 7 manual smoke testing (section 6)
**Status**: Fixed (pre-Sprint 0, replaced with native radio buttons)
**Severity**: High — users cannot change the table size from the default `7 ft`; there is no workaround short of re-coding the form.
**Owner**: frontend

### Symptom

On `/games/new`, clicking any of the table size buttons (6 ft / 7 ft / 9 ft / 10 ft) has no effect. The "7 ft" selection (the default) never updates regardless of which button is clicked.

### Root cause

[New.razor](src/NinetyNine.Web/Components/Pages/Games/New.razor) has no `@rendermode` directive, so the page is rendered as **static SSR**. The `<TableSizePicker>` component at [TableSizePicker.razor:16-17](src/NinetyNine.Web/Components/Shared/TableSizePicker.razor#L16-L17) uses `@onclick="() => OnChange(s)"` and `@onkeydown="..."` event handlers to mutate its selected value. Those handlers only execute inside an active Blazor circuit — i.e., under `@rendermode InteractiveServer` (or `InteractiveAuto`). In static SSR, the rendered HTML is a plain `<button type="button">` with no client-side JavaScript wiring, so clicks are silent no-ops.

By contrast, [Play.razor:3](src/NinetyNine.Web/Components/Pages/Games/Play.razor#L3) *does* declare `@rendermode InteractiveServer`, which is why frame-score interactions work on the play page but not on new-game.

### Interaction with DEF-003

DEF-003 (duplicate antiforgery token) masked this bug during the initial report: the form never successfully POSTed, so the "table size won't change" symptom appeared even more broken than it is. Even after DEF-003 is fixed, the form will always submit `TableSize = SevenFoot` regardless of what the user clicks, because the picker cannot update the bound value.

### Fix options

1. **Declare `@rendermode InteractiveServer` on `New.razor`** and switch the form's model binding from `[SupplyParameterFromForm]` to a circuit-managed model. Keeps the existing `TableSizePicker` as-is. Recommended.
2. Replace the `<TableSizePicker>` with a native `<input type="radio">` group that binds through `InputRadioGroup` inside the `EditForm`. Works in static SSR without a circuit. Lower-diff but loses the segmented-button UX.
3. Serialize the table size into a hidden `<input type="hidden" name="_model.TableSize">` and update it via a form-submit-button-per-size approach. Rejected — worst UX.

---

## DEF-005 — New Game: venue dropdown chevron SVG tiles horizontally across the control

**Discovered**: 2026-04-11 during Wave 7 manual smoke testing (section 6)
**Status**: **Fixed** — root cause confirmed from screenshot and resolved.
**Severity**: Medium — venue was still selectable via keyboard but the chevron row looked like the control was broken.
**Owner**: frontend

### Symptom

On `/games/new`, the venue `<select>` rendered with a **row of seven-ish tiled chevron carets** stretching across the right two-thirds of the control instead of a single right-aligned chevron. The placeholder text ("-- Select a venue --") was visually overlapped by the leftmost chevron, making the label look garbled.

### Root cause (confirmed from screenshot)

[wwwroot/css/app.css:256-259](src/NinetyNine.Web/wwwroot/css/app.css#L256-L259) set `background-image` for `.form-select` (a custom teal-grey chevron SVG) but did **not** set any of the companion properties that control how a background image is sized and positioned:

- `background-repeat: no-repeat`
- `background-position: right 0.75rem center`
- `background-size: 16px 12px`
- `appearance: none` (so the browser's own native chevron is suppressed)
- `padding-right: 2.25rem` (so option text doesn't run into the chevron)

In most Blazor project templates these properties arrive via Bootstrap's own `.form-select` rules — but this project does **not** load Bootstrap CSS (verified: `grep -rn "bootstrap"` in `wwwroot/css/` returns no results). The only `.form-select` rules are the ones in `app.css`. With only `background-image` set, `background-repeat` defaults to `repeat`, which tiles the 16×12 chevron SVG across the full width of the control in both directions — producing the "corrupted" visual the tester captured.

The rendered HTML itself is well-formed — two seeded venues render correctly as `<option>` elements with real `Guid` values — so this is not a data or Razor-template bug:

```html
<select id="venue" name="_model.VenueId" class="form-select nn-new-page__select valid">
  <option value="">-- Select a venue --</option>
  <option value="7f768c81-...">Home Table — 42 Corner Pocket Ln</option>
  <option value="b36c71f7-...">Summerville Billiards — 123 Rail Ave, Summerville SC</option>
</select>
```

### Fix

Add the missing background-* companion properties to the `.form-select` rule in `app.css`. Also set `appearance: none` to suppress the browser's native chevron (which would otherwise render next to the custom one on some platforms) and `padding-right: 2.25rem` so option labels never collide with the chevron.

### Why the earlier deferral missed this

The initial triage checked `color-scheme`, seed data, and the rendered option HTML and concluded the rendered output was well-formed. It was — the `<select>` element itself is fine. The bug was entirely in the **background-image tiling** of a CSS rule that applied to `.form-select`, which is only visible when looking at the control *visually*. Static HTML inspection could not have caught this.

### Why this wasn't caught earlier in development

Prior to Wave 5 (dark redesign), the only `<select>` in the app was on a page that used Bootstrap's default chevron, so `background-image` was never overridden. The custom dark-mode chevron was added as a single line in Wave 5 without the supporting properties, which is why the bug only surfaced during the first smoke test that exercised `/games/new` under the new theme. A bUnit test would not catch this — it's purely a rendered-CSS bug.

---

## DEF-006 — Leaderboard renders literal `entry.DisplayName` / `entry.PlayerId` / `entry.AvatarUrl` strings in the desktop table

**Discovered**: 2026-04-11 during Wave 7 manual smoke testing (section 10 — Statistics)
**Status**: Fixed (pre-Sprint 0, added missing `@` prefix on component parameters)
**Severity**: High — leaderboard is the feature page for section 10; desktop rendering is broken for all rows.
**Owner**: frontend

### Symptom

The desktop leaderboard table's **Player** column shows the literal text `entry.DisplayName` (and links go to `/players/entry.PlayerId`, avatars attempt to load `entry.AvatarUrl` as an image src). Every row in the table displays the same broken strings instead of per-player data.

### Root cause

[Leaderboard.razor:92-95](src/NinetyNine.Web/Components/Pages/Stats/Leaderboard.razor#L92-L95):

```razor
<PlayerBadge PlayerId="entry.PlayerId"
             DisplayName="entry.DisplayName"
             AvatarUrl="entry.AvatarUrl"
             AvatarSizePx="24" />
```

The component parameters are assigned **quoted string literals**, not Razor expressions. To bind a C# expression to a component parameter in Razor, the value must be prefixed with `@` (or use `@(...)`):

```razor
<PlayerBadge PlayerId="@entry.PlayerId"
             DisplayName="@entry.DisplayName"
             AvatarUrl="@entry.AvatarUrl"
             AvatarSizePx="24" />
```

`AvatarSizePx="24"` is correct *only* because Razor auto-parses numeric literals for `int`/`double`-typed parameters; string- and `Guid`-typed parameters silently receive the literal text.

The mobile-card rendering at [Leaderboard.razor:131-140](src/NinetyNine.Web/Components/Pages/Stats/Leaderboard.razor#L131-L140) correctly uses `@entry.DisplayName` and `@entry.PlayerId` — only the desktop table is affected.

### Fix

Add the missing `@` prefix on the three expression parameters on lines 92–94 of `Leaderboard.razor`. One-line change per attribute. No other call sites in the codebase exhibit the same pattern — this is localized to the desktop table block.

### Why this wasn't caught

No bUnit component test exercises the rendered output of `Leaderboard.razor`'s desktop branch; the existing Wave 6 component tests check structural rendering but not the specific props passed to `PlayerBadge`. A follow-up test could assert that `PlayerBadge` receives non-literal string props by rendering with seed data and grepping the DOM for the literal substring `entry.`.

---

## DEF-007 — `.form-control` inputs do not fill their container (missing `width: 100%`)

**Discovered**: 2026-04-11 during Wave 7 manual smoke testing of the Edit Profile page (section 8)
**Status**: Fixed
**Severity**: Medium — visible layout breakage on every form; name-row on Edit Profile looked mis-aligned because First/Middle/Last were left-anchored in three `1fr` grid cells.
**Owner**: frontend

### Symptom

On `/players/me/edit`, the three name inputs (First name, Middle name, Last name) rendered at their intrinsic ~20ch default width and sat left-aligned inside the three-column grid cells, producing visibly uneven spacing and a wide gap between the Middle and Last name fields.

### Root cause

[wwwroot/css/app.css:189-216](src/NinetyNine.Web/wwwroot/css/app.css#L189-L216) styles `.form-control` (and sibling selectors) with background, border, padding, and focus rules — **but declares no `width`**. In the standard Blazor project template the missing property comes from Bootstrap's own `.form-control { width: 100%; }` rule. This project does not load Bootstrap CSS, so inputs fell back to their browser-default intrinsic size.

Inside [EditProfile.razor.css:146-151](src/NinetyNine.Web/Components/Pages/Players/EditProfile.razor.css#L146-L151) the name row is `display: grid; grid-template-columns: repeat(3, 1fr)`, so each cell is 1/3 of the container. But because the inputs didn't fill their cells, they appeared huddled on the left of each cell, leaving empty gaps on the right and making the whole row look broken.

### Fix

Add `display: block; width: 100%; box-sizing: border-box;` to the shared form-input rule in `app.css`. This restores the Bootstrap-equivalent behavior and applies consistently to every form in the app (login, register, forgot/reset password, venue edit, profile edit, new game), not just Edit Profile. The rule targets only `.form-control`, `.form-select`, `textarea`, and typed text inputs — checkboxes, radios, and `input[type="hidden"]` are excluded by the selector list, so their layout is untouched.

### Blast radius of the fix

Positive: every form input on every page is now the same width as its container, matching the designs.
Negative risk: minimal — any previously-narrow intentional inline input would now stretch. A grep of the codebase shows no intentional inline `.form-control` usage; every input is inside a field wrapper that expects full width.

---

## DEF-008 — Seeder forces `Visibility.RealName = true` on every seeded test player

**Discovered**: 2026-04-11 during Wave 7 manual smoke testing of the Edit Profile page (section 8)
**Status**: Fixed
**Severity**: Medium — privacy default contradicts the user's stated intent; visible as a toggle starting in the ON/PUBLIC position.
**Owner**: backend

### Symptom

On `/players/me/edit`, the **"Show real name publicly"** toggle rendered in the ON position (labeled PUBLIC) for every seeded test player. The tester reported this should default to PRIVATE (OFF) because the upcoming Friends/Communities features will add finer-grained audience controls and the safe default for every new sharing dimension is the most-private option.

### Root cause

Two layers contributed:

1. **Model default is correct**: [Player.cs:97](src/NinetyNine.Model/Player.cs#L97) declares `public bool RealName { get; set; } = false;` — so any newly-registered user already lands in the desired state.
2. **Seeder overrides the default**: [DataSeeder.cs:158-162](src/NinetyNine.Services/DataSeeder.cs#L158-L162) constructed each seeded test player with `Visibility = new ProfileVisibility { RealName = true, Avatar = true }`, deliberately opting the three dev test players into publishing their real name. This was carried forward from an earlier wave when the test data was expected to exercise the real-name-visible branch of the public profile page.

Once the override wrote `realName: true` into Mongo, DEF-001's "create once, skip forever" idempotency meant subsequent seed runs never reconciled the value — the field stayed true even after the `new ProfileVisibility` expression's literal was changed.

### Fix

1. Drop `RealName = true` from the seeder literal; the `ProfileVisibility` default (`false`) now applies.
2. Extend the DEF-001 heal pass in `HealExistingTestPlayersAsync` to reset `Visibility.RealName` from `true` to `false` for the three known seeded display names (`carey`, `george`, `carey_b`). The heal pass is scoped by display name, so it can never touch a real user account. It also remains idempotent: once reset, subsequent runs see `RealName == false` and skip the write.

### Related: Friends/Communities privacy defaults

The user introduced the Friends and Communities features in the same session. A project memory has been saved capturing the rule: "any new sharing dimension should default to the most-private option so the eventual multi-tier audience model (Private / Friends / Communities / Public) has safe defaults." Future visibility toggles should follow this convention.

---

## DEF-009 — Skip-to-main-content link is permanently visible on screen

**Discovered**: 2026-04-12 during Sprint 6 live verification
**Status**: Resolved in Sprint 7 — commit `5783b96` ("Fix DEF-009: skip-to-main-content link permanently visible"), 2026-04-13
**Severity**: Medium — accessibility link is visually distracting; should only appear on keyboard focus
**Owner**: frontend

### Symptom

The "Skip to main content" link added in Sprint 6 S6.3 (commit `b1ded58`) is permanently visible on the left side of the website instead of being hidden off-screen until the user presses Tab.

### Root cause

[MainLayout.razor.css:19-31](src/NinetyNine.Web/Components/Layout/MainLayout.razor.css#L19-L31) uses `position: absolute; top: -100%` to hide the skip link. This approach is unreliable because:

1. The percentage `top: -100%` resolves relative to the containing block's height, not the viewport. If the containing block (`nn-layout`) has an explicit height or is the initial containing block, the resolved value may not push the element fully off-screen.
2. Blazor scoped CSS may introduce specificity or selector-matching issues that prevent the unfocused styles from applying correctly.

The standard accessible-hiding pattern uses `clip: rect(0, 0, 0, 0)` with `width: 1px; height: 1px; overflow: hidden` (the "sr-only" pattern), which reliably hides the element regardless of ancestor positioning context.

### Fix

Replace the `top: -100%` approach with the `clip-rect` visually-hidden pattern. On `:focus`, reset all clip/overflow properties and position the link at the top of the viewport with `position: fixed`.

### Resolution

Applied in commit `5783b96` in Sprint 7. [MainLayout.razor.css](src/NinetyNine.Web/Components/Layout/MainLayout.razor.css) now hides the skip link via the `clip: rect(0,0,0,0)` / `width: 1px; height: 1px; overflow: hidden` pattern and reveals it via `:focus` / `:focus-visible` pseudo-class. This also closes accessibility-audit F-D4 (WCAG 2.4.1 Bypass Blocks).

---

## DEF-010 — MailKit 4.15.1 has a moderate-severity advisory (GHSA-9j88-vvj5-vhgr)

**Discovered**: 2026-04-19 during UX-020 smoke test dry run (post-Sprint 10 baseline capture)
**Status**: Resolved — MailKit bumped to 4.16.0 (the advisory's first patched version) in the .NET 10 upgrade; now 4.18.2 (see DEF-013)
**Severity**: Medium — supply chain advisory, not a runtime exploit path in current app usage
**Owner**: backend / dependencies

### Symptom

`dotnet build NinetyNine.sln` now fails on [src/NinetyNine.Web/NinetyNine.Web.csproj](src/NinetyNine.Web/NinetyNine.Web.csproj) (which sets `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` at line 7). NuGet restore emits `NU1902: Package 'MailKit' 4.15.1 has a known moderate severity vulnerability`, which escalates to an error on the Web project. Test project [tests/NinetyNine.Web.Tests/NinetyNine.Web.Tests.csproj](tests/NinetyNine.Web.Tests/NinetyNine.Web.Tests.csproj) emits the same NU1902 as a warning (no `TreatWarningsAsErrors`).

The advisory ([GHSA-9j88-vvj5-vhgr](https://github.com/advisories/GHSA-9j88-vvj5-vhgr)) was published after the Sprint 10 close; at v0.1.7 tag time the build was clean.

### Impact

`dotnet build NinetyNine.sln -warnaserror` fails until the package is bumped or the warning is suppressed. Workaround for local development: `dotnet build NinetyNine.sln -p:NuGetAudit=false`.

### Fix options

1. **Preferred**: upgrade `MailKit` PackageReference in [NinetyNine.Web.csproj](src/NinetyNine.Web/NinetyNine.Web.csproj#L13) to the advisory's fixed version (verify with `dotnet list package --outdated` and check the advisory's "Patched versions" field). Apply the same bump to [tests/NinetyNine.Web.Tests/NinetyNine.Web.Tests.csproj](tests/NinetyNine.Web.Tests/NinetyNine.Web.Tests.csproj) if the dependency is also declared there.
2. **Acceptable**: add `<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-9j88-vvj5-vhgr" />` to a `<ItemGroup>` in the Web csproj *only if* investigation shows the vulnerable code path is unreachable in the current deployment (the app only uses MailKit for SMTP send; check the advisory for the affected API surface). Document the suppression's justification inline.
3. **Not acceptable**: disable `TreatWarningsAsErrors` globally to make the problem go away.

### Related

Updates the "0 warnings/errors" claim in [docs/redesign-completion-report.md](docs/redesign-completion-report.md) — that claim was accurate at v0.1.7 but is now stale because of the newly-published advisory.

---

## DEF-011 — `[SupplyParameterFromForm]` property initializers (BL0008)

**Status:** Open · **Introduced:** pre-existing · **Surfaced by:** .NET 10 upgrade

The .NET 10 SDK ships analyzer **BL0008**: a `[SupplyParameterFromForm]`
property with a property initializer can be overwritten with `null` during a
form post. It fires on **19 form pages** — sign-in, registration, password
reset/forgot, resend verification, account deletion, venue edit, friends,
profile edit, settings activity.

Suppressed via `<NoWarn>$(NoWarn);BL0008</NoWarn>` in `NinetyNine.Web.csproj`
so the runtime upgrade could land. **This is deferred work, not a dismissal** —
the analyzer describes a footgun this project has already been bitten by (a
model with nested `List<T>` binding to `null` on the initial GET is why
`Matches/NewMatch` had to move to `InteractiveServer` with a plain field).

**Fix:** per page, drop the initializer and initialize in `OnInitialized`:

```csharp
[SupplyParameterFromForm] private LoginModel? _model { get; set; }
protected override void OnInitialized() => _model ??= new();
```

Do it a form at a time and exercise each post-back. These are the auth and
account-deletion paths; a regression here locks users out.

---

## DEF-012 — Local `dotnet run` served no Blazor circuit (fixed)

**Status:** Fixed in the .NET 10 upgrade · **Severity:** was total, locally

The app targeted `net8.0`; this machine has only .NET 9 and 10 runtimes, so
`dotnet run` required `DOTNET_ROLL_FORWARD=LatestMajor` and executed on ASP.NET
Core 10. Under .NET 9+, `_framework/blazor.web.js` is served by the
fingerprinted static-asset pipeline (`MapStaticAssets`), and the app called
only `UseStaticFiles`.

Result: **`blazor.web.js` 404'd, `window.Blazor` was undefined, the SignalR
circuit never connected, and every `@rendermode InteractiveServer` page
rendered correctly but was completely inert.** No exception, no error banner —
pages looked right and no control worked. Games/Play, Matches/NewMatch,
ConcurrentMatchPlay and the sidebar were all dead.

Docker was never affected (pins `aspnet:8.0-alpine`, a real .NET 8 runtime), so
the deployed Azure app was fine throughout.

**Fixed by:** targeting `net10.0` everywhere and switching to
`app.MapStaticAssets()`. `DOTNET_ROLL_FORWARD` removed from `launchSettings.json`.

**Guard added:** `scripts/ux-smoke.mjs` drives a real browser over CDP and
asserts the circuit connects and controls actually respond. It fails loudly on
exactly this class of breakage, which no unit or bUnit test can see — bUnit
renders components without a circuit, so it passes either way.

---

## DEF-013 — New ImageSharp and Pkcs advisories broke the build

**Discovered:** 2026-12-05 · **Status:** Fixed in `36732bc` (MailKit), `0fb4c3a` (ImageSharp → SkiaSharp), released in v0.10.0 · **Severity:** build-blocking; advisories up to High

### Symptom

`dotnet build NinetyNine.sln` failed at restore with NU1902/NU1903 promoted to
errors by `TreatWarningsAsErrors` — same mechanism as DEF-010, new packages:

| Package | Was | Advisories | First patched |
| --- | --- | --- | --- |
| `SixLabors.ImageSharp` (direct, Services) | 3.1.12 | GHSA-gwg2-r3hj-4w44, -j3p4-wp97-rph4, -j9gm-c75j-xc9q, -jjfr-hcj7-qf5w, -v76p-62qx-wwq2, -wmxv-xphr-5c9g | 3.2.0 |
| `System.Security.Cryptography.Pkcs` (transitive, Web via MailKit → MimeKit 4.16.0) | 10.0.0 | GHSA-2fmv-rv2c-59x7, GHSA-846f-f764-76mx | 10.0.13 |

### Fix

- `SixLabors.ImageSharp` 3.1.12 → 3.2.1 (stayed on 3.x to avoid 4.x's API changes),
  then **removed** — 3.2.x also enforces the license key. See DEF-014.
- `MailKit` 4.16.0 → **4.18.2**, which brings MimeKit 4.18.2 → Pkcs 10.0.13.
  Preferred over pinning the transitive Pkcs directly, which would need
  maintaining by hand.

Verified: solution builds with audit on (0 errors); Model 130/130, Web 211/211,
`AvatarServiceTests` 6/6 (exercises ImageSharp).

### Remaining

**Superseded — ImageSharp replaced by SkiaSharp (2026-12-05).** ImageSharp 3.2.0+
enforces its license at build time, and Release builds — the Dockerfile publishes
`-c Release` — fail without a key. Rather than adopt a key, avatar processing moved
to SkiaSharp 4.159.0 (MIT, with `SkiaSharp.NativeAssets.Linux.NoDependencies` for
Alpine). See DEF-014. ImageSharp is no longer referenced.

`AngleSharp` 1.1.2 (GHSA-pgww-w46g-26qg, moderate) arrives through bUnit in
`NinetyNine.Web.Tests` only. Warning, not an error — test projects don't set
`TreatWarningsAsErrors` — and it doesn't ship. Clears when bUnit is upgraded.

---

## DEF-014 — Avatar upload and removal were never wired up

**Discovered:** 2026-12-05 · **Status:** Fixed in `0fb4c3a`, released in v0.10.0 · **Severity:** feature dead since Wave 5 (7ed057b); privacy gap latent

### Symptom

The Edit Profile page's avatar forms post to `/api/avatars/upload` and
`/api/avatars/remove`. Neither route existed — only `GET /api/avatars/{id}` was
mapped — so both forms failed on submit, and no player ever had an avatar.

Three further defects sat behind the dead route and would have gone live with it:

1. **Privacy setting ignored.** `GET /api/avatars/{id}` was anonymous and never read
   `ProfileVisibility.AvatarAudience`, so a Private avatar was public to anyone with
   the URL.
2. **A rejected upload destroyed the current avatar.** `PlayerService.SetAvatarAsync`
   deleted the old blob before processing the new image; a rejection left the player
   pointing at a deleted blob.
3. **Size check skipped for non-seekable streams** — i.e. for request bodies — and no
   limit on decoded dimensions, so a small file declaring huge dimensions could
   exhaust memory.

Plus: `Cache-Control: max-age=3600` on a URL that is stable per player meant a new
avatar stayed hidden behind the old one for up to an hour.

### Fix

- **`AvatarEndpoint`** maps `POST /api/avatars/upload` and `/remove`: auth required,
  explicit antiforgery validation, own rate-limit policy (`avatar`), request-size
  limit. Both redirect back with `?avatar=<status>`; the page renders the message.
  The form is read *before* antiforgery validation — validation wraps Kestrel's 413
  in `AntiforgeryValidationException`, which reported an oversized file as "page
  expired" (caught in end-to-end testing).
- **`GET`** gates through `GetProfileForViewerAsync` (404, not 403, when hidden);
  ETag = storage key with `private, no-cache`; the gate runs before the 304, so
  revoked access can't keep a cached copy alive; `nosniff`.
- **`AvatarService`** rewritten on SkiaSharp, returning `ServiceResult<AvatarRef>`
  with codes `AvatarUnsupportedType`, `AvatarTooLarge`, `AvatarInvalidImage`,
  `AvatarDimensionsTooLarge`. Byte cap enforced while reading; dimensions checked
  from the header before decode (25 MP / 10,000 px per side); format taken from the
  bytes, not the claimed type; EXIF orientation applied, then metadata (incl. GPS)
  dropped by re-encoding.
- **`SetAvatarAsync`** returns `ServiceResult`, stores the new avatar first, and
  deletes the old blob only after the player record points at the new one.
- **Dockerfile** restores and publishes for `linux-musl-x64` only. Without a RID the
  publish carried 471 MB of native libraries for every platform. Image: 225 MB.

### Verified

Unit and integration: `AvatarServiceTests` 12, `AvatarImageTransformTests` 14 (all 7
EXIF orientations), `PlayerServiceTests` 18, `PlayerServiceProfileForViewerTests` 24.
End-to-end against the Alpine container: upload, EXIF-rotated JPEG stored upright
with metadata stripped, ETag 304, audience gate at all four tiers for anonymous,
self and another player, every rejection path, remove, and `ux-smoke.mjs` 13/13.

### Not covered

- No automated test for the endpoints themselves; they were verified by hand
  against the container. A `WebApplicationFactory` harness would close that.
- The `avatar_url` claim is set at sign-in, so the user menu shows a new avatar —
  or keeps showing a removed one — until the next sign-in.
- Both rate-limit windows (`auth`, `avatar`) are global, not per-user.

---

## DEF-015 — Seeded accounts use the published dev password on production

**Discovered:** 2026-12-05 · **Status:** Accepted risk, narrowed 2026-12-13 (see the note below) · **Severity:** High once real players join

> **2026-12-13:** production moved to `Seed:Mode=Beta` and the mock dataset was pruned. Only
> five named friends' accounts (george, tom, jeri, eli, kyle) are still seeded with the
> published password; `carey` and `carey_b` are gone, and the owner's own account is
> self-registered. Asked directly, the owner chose to leave the five on the published password
> for now. Each can change it under Menu → Change password, after which the seeder leaves it
> alone (`Player.PasswordChangedAt`).

Production runs `Seed:Mode=Development` (the `docker-compose.yml` default), so
the beta testers and mock players are seeded with `DataSeeder.DevPassword`,
which is in this public repository, and the seeder re-applies it on every start.
Anyone who reads the repo can sign in as a beta tester. Login is plain HTTP.

**Why it stays for now:** the app is in active pre-alpha development with a
closed beta. Development seeding is how testers are created and how new ones are
added (one roster line in `DataSeeder.ReconcileSeededPlayersAsync`, then deploy),
and production can't send email, so registration can't replace it. A fix was
built (commit `ec48595`, `SeededCredentialGuard`) and reverted because it froze
the tester roster.

**Revisit before** the site is announced or real players join: give testers
non-public passwords without removing seeding, or add an invite path that skips
email verification. TLS (no TLS yet) belongs with it.

---

## DEF-016 — bUnit pins a vulnerable AngleSharp in the Web test project

**Discovered:** 2026-12-05 · **Status:** Fixed 2026-12-12 — bUnit 2.15.2 (AngleSharp 1.10.1), suppression removed · **Severity:** Low (test-only)

### Symptom

CI builds with `-warnaserror`, so `NU1902` for AngleSharp 1.1.2
([GHSA-pgww-w46g-26qg](https://github.com/advisories/GHSA-pgww-w46g-26qg), mXSS when
sanitising untrusted HTML, fixed in 1.5.0) failed the build. AngleSharp arrives only
through `bunit` 1.35.3 in `NinetyNine.Web.Tests`.

### Why not pinned

bUnit 1.x implements AngleSharp's DOM interfaces in its own wrapper classes, so it
breaks binarily when AngleSharp adds interface members. With AngleSharp 1.11.0, 134
of 211 tests failed (`TypeLoadException`); with 1.5.0 on bUnit 1.40.0, 13 failed
(`MissingMethodException` on `IHtmlCollection<T>.get_Item`). No bUnit 1.x release
depends on a patched AngleSharp (1.38–1.40 use 1.2.0).

### Current handling

`NuGetAuditSuppress` for this one advisory in
`tests/NinetyNine.Web.Tests/NinetyNine.Web.Tests.csproj`, with the reasoning inline.
Not reachable: AngleSharp parses only the app's own rendered markup, in an assembly
that never ships. Production projects are unaffected and still fail on any advisory.

### Fix

Migrate the Web tests to bUnit 2.x (`TestContext` → `BunitContext`, `RenderComponent`
→ `Render`, among others), then remove the suppression.


### Resolution (2026-12-12)

Migrated `NinetyNine.Web.Tests` to **bUnit 2.15.2**, which depends on AngleSharp
1.10.1. The migration was mechanical: 11 classes `: TestContext` → `: BunitContext`,
181 `RenderComponent<T>(…)` → `Render<T>(…)`; nothing else in the suite used a
renamed API. All 271 tests pass. The `NuGetAuditSuppress` is gone.

Dependabot's PR (#13) proposed 2.7.2, which still pulls AngleSharp **1.4.0** — under
the 1.5.0 fix, so it would not have closed this.

bUnit 2.15.2 brings `Microsoft.AspNetCore.Components.Web` 10.0.13, and with it
`Microsoft.Extensions.Validation` 10.0.13, which is under GHSA-rqwp-67g9-2w53
(CVE-2026-136568, High, fixed in 10.0.16). The test project pins
`Microsoft.Extensions.Validation` 10.0.16 directly; drop the pin once a bUnit
release depends on ≥ 10.0.16. The app is unaffected — it gets Validation from the
ASP.NET Core shared framework, which production runs at 10.0.16.

`dotnet list package --vulnerable --include-transitive` now reports no vulnerable
packages in any project.
---

## DEF-017 — ASP.NET Core DoS advisories against Identity.Core 10.0.0 broke the build

**Discovered:** 2026-12-12 · **Status:** Fixed — `Microsoft.Extensions.*` aligned on 10.0.16 · **Severity:** build-blocking; advisories up to High

### Symptom

Advisories published 2026-12-10, five days after the last CI run, so nothing had
restored against them yet:

| Advisory | CVE | Severity | Affects | First patched |
| --- | --- | --- | --- | --- |
| [GHSA-47j5-f64q-w7xc](https://github.com/advisories/GHSA-47j5-f64q-w7xc) | CVE-2026-136581 | Moderate | Identity.Core and the ASP.NET Core runtime, 10.0.0–10.0.15 | 10.0.16 |
| [GHSA-fq9x-gv3c-8fxr](https://github.com/advisories/GHSA-fq9x-gv3c-8fxr) | CVE-2026-133289 | High | Identity.Core 10.0.0–10.0.15 | 10.0.16 |

Both are ASP.NET Core denial-of-service bugs. `Microsoft.Extensions.Identity.Core`
10.0.0 is referenced directly by `NinetyNine.Services` (for `PasswordHasher<Player>`)
and by `NinetyNine.Services.Tests`. A fresh restore of `master` at `e10a671` fails with
NU1902/NU1903 promoted to errors by `TreatWarningsAsErrors` — the same mechanism as
DEF-010 and DEF-013.

The `e10a671` deploy still went green: `docker/build-push-action` uses `cache-from:
type=gha`, and with no `.csproj` change the `dotnet restore` layer came from cache, so
the audit never ran. **A cached restore layer hides newly published advisories** until
some `.csproj` changes.

### Fix

- `Microsoft.Extensions.Identity.Core` 10.0.0 → 10.0.16 in Services and Services.Tests.
- Every other `Microsoft.Extensions.*` 10.0.x reference in Repository, Services,
  Repository.Tests and Services.Tests → 10.0.16 as well. Bumping Identity.Core alone
  fails with NU1605 (package downgrade, also an error): 10.0.16 depends on
  `Options`, `Logging.Abstractions`, `DependencyInjection.Abstractions` and
  `Configuration` ≥ 10.0.16, which the projects pinned at 10.0.0 / 10.0.5. This
  supersedes the Dependabot PRs that bumped those packages piecemeal.
- Runtime side: no change needed. The Dockerfile's runtime stage is the floating
  `aspnet:10.0-alpine` tag, and the image deployed from `e10a671` already carries
  `ASPNET_VERSION=10.0.16`.

Verified: solution builds with 0 warnings; `dotnet list package --vulnerable
--include-transitive` reports only DEF-016's AngleSharp; Model 130/130, Web 211/211,
`PasswordValidatorTests` 25/25, `AuthServiceTests` 34/37. The 3 `ResetPassword_*`
failures are the Testcontainers Mongo dropping its connection
(`MongoConnectionException`, then 30 s server-selection timeouts) when the class runs
whole; the same 4 `ResetPassword_*` tests pass 4/4 run alone. That is the
whole-assembly instability already noted in `CLAUDE.md`, not this change.

---

## DEF-018 — Self-registration on production always failed with a bare 500

**Discovered:** 2026-12-12 (registering `Weatherby66`) · **Status:** Fixed — non-fatal email, beta verification switch, `/Error` page · **Severity:** High — no new player could ever join through the site

### Symptom

Submitting `/register` on production returned HTTP 500 with no page. The form came
back blank on reload, and trying again said the display name was taken.

### Root cause

Three faults in a row:

1. **No SMTP on production, ever.** `Email:Provider` is `MailKit` in
   `appsettings.json`, `Email:SmtpHost` is empty, and neither `docker-compose.yml`
   nor the VM's `.env` supplies any `Email__*` value. Every send throws
   `ArgumentException: The host name cannot be empty`. The seven beta testers never
   hit it because the seeder creates them already verified.
2. **The send ran after the write and was not caught.** `AuthService.RegisterAsync`
   saved the player, then awaited `SendVerificationAsync`; `MailKitEmailSender`
   rethrows as `InvalidOperationException`, which escaped to the request. The player
   stayed in `players` with `EmailVerified = false`: unable to sign in (verification
   is required), with its display name and email reserved. `ResendVerificationAsync`
   and `ForgotPasswordAsync` had the same shape.
3. **`/Error` did not exist.** `UseExceptionHandler("/Error")` re-executed into a
   404, logged `The exception handler configured on ExceptionHandlerOptions produced
   a 404 status response`, and gave up — hence a 500 with no body.

### Fix

- `AuthService.TrySendEmailAsync` wraps every send; a delivery failure is logged and
  returned as `false` instead of thrown. Cancellation still propagates.
- **Registration with verification required:** if the email fails, the new player is
  deleted and the page says *"We couldn't send your verification email, so your
  account wasn't created."* Nothing is left reserved.
- **Resend / forgot password:** a failure is logged and the call still returns `Ok`,
  preserving the no-enumeration response.
- **`Auth:RequireEmailVerification`** (`AuthOptions`, default `true`). When `false`,
  sign-in skips the `EmailVerified` check and a failed verification email does not
  undo the registration. Accounts are still stored unverified, so turning it back on
  asks those players to verify. Production's `docker-compose.yml` sets it from
  `AUTH_REQUIRE_EMAIL_VERIFICATION`, **defaulting to `false` for the closed beta**.
  It must be `true`, with real `Email__*` SMTP settings, before a public launch.
- `Components/Pages/Error.razor` with a service-free `ErrorLayout`, and
  `UseExceptionHandler("/Error", createScopeForErrors: true)`. `MainLayout` cannot be
  used there: its sidebar constructs `NinetyNineDbContext`, which throws when the
  database is the thing that failed (see DEF-020).

### Verified

`AuthServiceEmailFailureTests` (6, against real Mongo): rollback frees name and
email; retry works; verification off keeps the account and signs in; verification on
still blocks unverified sign-in; resend and forgot password don't throw. Published
build in Production mode, real browser: verification on → the rollback message and
no record left; verification off → "You can sign in now", then sign-in succeeds;
with Mongo stopped, `/Error` renders its page with status 500. Existing
`AuthServiceTests` unchanged (34/37, the same 3 Testcontainers `ResetPassword_*`
connection drops, 4/4 alone); Web 270/270; ux-smoke 13/13.

### Remaining

- Nothing on email: production sends it through Resend since 2026-12-17, including
  password resets.
- The `Weatherby66` record created before this fix is unverified. With the switch
  off it can sign in as-is.

---

## DEF-019 — Production key ring was not persisted; every deploy signed everyone out

**Discovered:** 2026-12-12 · **Status:** Fixed — `dp_keys` volume in `docker-compose.yml` · **Severity:** Medium

### Symptom

After a deploy, the production log showed `The antiforgery token could not be
decrypted … The key {…} was not found in the key ring`.

### Root cause

`Program.cs` persists Data Protection keys to `/var/ninetynine/keys`, and the
Dockerfile creates that directory and says to mount a volume there. The development
compose file does (`dp_keys`); the production `docker-compose.yml` did not. The keys
lived in the container's writable layer, and each deploy's new container generated a
new ring — invalidating every auth cookie (everyone signed out) and every form left
open across the deploy.

### Fix

Named volume `dp_keys:/var/ninetynine/keys` on the `web` service. The deploy
workflow copies `docker-compose.yml` to the VM, so it applies on the next deploy;
that deploy still starts with a fresh ring, and every later one keeps it. A new
named volume copies the image directory's ownership (`$APP_UID`), so the non-root
app can write to it.

The startup warning *"No XML encryptor configured"* remains: keys are stored
unencrypted on the volume. Acceptable on a single-tenant VM; revisit with TLS.

---

## DEF-020 — `NinetyNineDbContext` creates indexes on every DI scope

**Discovered:** 2026-12-12 · **Status:** Fixed — indexes created once at startup · **Severity:** Medium (performance; latent reliability)

### Symptom

`NinetyNineDbContext` is registered **scoped**
(`Repository/DependencyInjection.cs`) and its constructor called `EnsureIndexes()`.
So every HTTP request and every Blazor circuit that resolved a repository issued the
full set of 13 `createIndexes` commands to MongoDB before doing any work: round trips
to Atlas on each page, plus 13 more every 30 s from `NotificationPollerService`'s
scope. It also meant any page whose layout touches a repository failed outright
during a database outage (found while fixing DEF-018).

### Fix

- The index set moved, unchanged, to `NinetyNineIndexes.EnsureAsync(INinetyNineDbContext,
  CancellationToken)` (`Repository/NinetyNineIndexes.cs`), now async
  (`CreateManyAsync`). The context's constructor does no I/O.
- `IServiceProvider.EnsureNinetyNineIndexesAsync()` (`Repository/DependencyInjection.cs`)
  runs it in a short-lived scope. `Program.cs` calls it right after `builder.Build()`,
  **before** the seeder and before the app serves. It is not caught: a failure logs
  `crit` and rethrows, so the host still fails fast.
- Both integration-test `MongoFixture.CreateDbContext()` methods call
  `NinetyNineIndexes.EnsureAsync` on the fresh database, so the unique-constraint tests
  still run against real indexes.

### Verified

- Build clean (0 warnings). Model 130/130, Web 271/271, `node scripts/ux-smoke.mjs` 13/13.
- The app was pointed at a throwaway database with the profiler at level 2. Startup
  issued exactly 13 `createIndexes`. Six page loads, a full ux-smoke run and a poller
  cycle (75 profiled ops) issued **0**.
- Mongo unreachable (`serverSelectionTimeoutMS=3000`): `crit Could not create MongoDB
  indexes`, unhandled `TimeoutException`, exit 134, never reached "Now listening".

### The Testcontainers timeouts were a different bug

This entry originally named DEF-020 as the likely cause of the whole-assembly
Testcontainers timeouts. It was not: the tests create a fresh database per test, so
they create indexes per test both before and after this fix. The stack traces ended
in `EnsureIndexes` only because that was the first command each test sent.

The real cause is the container's file-descriptor limit. Each fresh database costs
~50 WiredTiger files (16 collections plus their indexes), and the Testcontainers
`mongo:7` ran with Docker's default `nofile` soft limit of 2048. Around the 35th
database, mongod got `EMFILE` (`Too many open files`), WiredTiger panicked
(`WT_PANIC … the process must exit and restart`), and the container exited with code
14. The test in flight saw a `MongoConnectionException`. Every later test hit a 30 s
server-selection timeout, which is why whole runs crept past 250 s and why classes
passed when run alone. In `AuthServiceTests` (37 tests), the 3 `ResetPassword_*`
tests happen to run last.

Fix: both `MongoFixture`s set `nofile` to 64000 (MongoDB's production
recommendation) through `WithCreateParameterModifier`. With
`TESTCONTAINERS_RYUK_DISABLED=true`, `AuthServiceTests` as a whole class went from
34/37 to 37/37 (31 s). Repository.Tests whole went to 106/106 (86 s), and
Services.Tests whole to 288/288 (173 s).

---

## DEF-021 — Production logs player email addresses in plain text

**Discovered:** 2026-12-12 · **Status:** Fixed · **Severity:** Low (privacy)

> **2026-12-13:** narrowed. The mail sender and the notification delivery no longer log the
> recipient's address or the message body. The registration and sign-in paths this entry was
> opened for still log an address in places; the entry stays open for those.

`AuthService` logs `Registered new player {PlayerId} with email {Email}` at
Information, and `MailKitEmailSender` logs the recipient on every send and failure.
Container logs on the VM therefore hold players' addresses. `Security:EmailHashKey`
exists in configuration, which suggests hashing was intended. Fix: log the player ID
only, or an HMAC of the address using that key.

**2026-12-17:** fixed. Registration logs the player id only, and a refused sign-in no longer logs what was
typed. The Development console sender still prints addresses, on purpose: nothing there is delivered.

---

## DEF-022 — Any signed-in player could edit or delete any venue

**Discovered:** 2026-12-12 (UX review, HCD) · **Status:** Fixed · **Severity:** High (authorization)

`Venues/Edit.razor` carried only `[Authorize]`. Save rebuilt a `Venue` from the form
(`ToVenue`) and `VenueRepository.UpdateAsync` replaces the whole document, so any edit also
nulled `CreatedByPlayerId` and `CommunityId`. Delete had no check at all, and the venue
list returned every private venue to every signed-in player.

**Fix:** `IVenueService.SaveDetailsAsync` / `DeleteAsync(venueId, byPlayerId)` /
`ListForViewerAsync` / `CanEdit`. Edit: the creator, or the first editor of an unowned
(seeded or legacy) venue, who claims it — the same rule affiliation already used. Delete:
the recorded creator only; an unowned venue cannot be deleted. Updates mutate the stored
document. Private venues are listed only to their creator. `VenueServiceOwnershipTests` (8).

**Residual:** a player can claim an unowned venue by editing it and then delete it. With
registration open (TD-4) that is still reachable; closing it needs an admin role or a
"seeded" marker on venues.

---

## DEF-023 — Laptop: the ball picker was clipped and mostly unclickable

**Discovered:** 2026-12-12 (UX review, UI + accessibility) · **Status:** Fixed · **Severity:** High — scoring unusable on a laptop

`.frame-cell-active { transform: translateY(-2px) }` made the active cell the containing
block for the `position: fixed` `BallPicker`, and `.sc-grid`'s overflow clipped it. At
1024–1920 px wide only two balls could be clicked. `ux-smoke.mjs` scores through the
phone rack and never opened the picker. **Fix:** the transform is removed.

---

## DEF-024 — Phone: balls 1–8 rendered as grey discs

**Discovered:** 2026-12-12 (accessibility audit) · **Status:** Fixed · **Severity:** Medium

`PoolBall` gradient ids were per ball number. `url(#id)` resolves to the first element with
that id, which sat in the `display: none` desktop grid, so the phone rack's gradients
painted nothing. **Fix:** ids are unique per component instance.

---

## DEF-025 — "Scratch break" scored wrongly in both variants

**Discovered:** 2026-12-12 (UX review, pool domain; rules confirmed by the owner) · **Status:** Fixed · **Severity:** High (scoring)

Rules: in a standard game a scratch on the break forfeits the break bonus, keeps the balls
pocketed, and the inning continues. In an Efren game the frame is over at 0/0/0. The
button forfeited the bonus, kept the balls and **committed the frame** in both — ending a
standard inning early and letting an Efren scratch keep its balls (since `4918318`).
**Fix:** `Games/Play` and `Matches/ConcurrentMatchPlay` branch on `IsEfrenVariant`; the
button is labelled with what it does ("· no bonus" / "· frame over").

---

## DEF-026 — An Efren scratch frame could be saved with points

**Discovered:** 2026-12-12 (UX review pass 2, pool domain) · **Status:** Fixed · **Severity:** High (scoring) · **Introduced:** `de1fa65`, the same day

After an Efren scratch on the break (frame over at 0/0/0), Undo or an edit reopened the
frame with Scratch still on and the balls tappable; Finish then stored the balls' points
with `BreakScratch = true`. `FrameEntry.Problem` only rejected scratch + bonus and knew
nothing about the variant. **Fix:** `FrameEntry.ProblemFor(isEfrenVariant)`, enforced in
`Game.CompleteCurrentFrame(FrameEntry)`, `Game.EditCompletedFrame` and
`GameService.EditFrameAsync`. On the screen, tapping a ball or the break bar on a
reopened Efren scratch frame clears the scratch, and tapping Scratch again switches it
off instead of committing a second time.

## DEF-027 — A bounced tap could commit two frames

**Discovered:** 2026-12-12 (pass 2) · **Status:** Fixed · **Severity:** Medium · **Introduced:** `de1fa65`

The `_committing` guard covers only the save in flight. A second tap landing just after
it returned hit the same button, which now meant "finish the next frame" — and an empty
frame is legal. Reproduced with Efren's Scratch (two zero frames from two taps 350 ms
apart). **Fix:** Finish and the Efren scratch commit ignore taps for 800 ms after a save;
Undo has its own 800 ms lock. Save-edit is not locked (it is a different button) but
starts the Finish lock.

## DEF-028 — Match games leaked into the solo screens

**Discovered:** 2026-12-12 (pass 2, match play) · **Status:** Fixed · **Severity:** High · **Partly introduced:** `447eea7` (resume list), `de1fa65` (abandon)

`Game` carries no match id, so a game that belongs to a match looked like a solo game:
it appeared in the `/play` resume list and in History, opened on the solo scoring screen
(scoring there advanced that card without rotating the match's seat), and "Abandon game"
would have deleted a game the match still referenced. **Fix:**
`IMatchRepository.GetByGameIdsAsync` (+ index `idx_matches_gameIds`),
`IGameService.GetMatchForGameAsync`; the resume list excludes match games; `Games/Play`
redirects a game of an alternating-innings match to the match; `AbandonGameAsync` and
`EditFrameAsync` refuse with `GameInMatch`; a finished match game offers "Back to the
match" instead of "Play again".

## DEF-029 — The match scoring page did not check the viewer was a player

**Discovered:** 2026-12-12 (pass 2, match play) · **Status:** Fixed for scoring (page 2026-12-12, service 2026-12-13); match detail and private venue names 2026-12-17 · **Severity:** High (authorization)

Any signed-in player who had a match's URL got its live scoring screen with Finish
enabled. **Fix:** `Matches/Play` (which hosts `ConcurrentMatchPlay`) shows "Match not
found" unless the viewer is in `Match.PlayerIds`. **2026-12-13:** the match screen now scores through `RecordInningAsync` /
`UndoInningAsync` / `EditInningAsync`, which refuse a caller who is not in
`Match.PlayerIds` (`NotAuthorized`). **2026-12-17:** `/matches/{id}` (detail) needed no
sign-in at all; it does now. Any signed-in player can read it, like a finished game: the owner's rule is that recent games are
for signed-in players. A private venue's name is masked there and on game pages, which showed it to everyone. The legacy `FinishInningAsync` (no longer called by the UI) still takes
no caller.

## DEF-030 — Race-to and best-of matches cannot be played on one device

**Discovered:** 2026-12-12 (pass 2; two reviewers independently) · **Status:** Open — the formats are hidden · **Severity:** High for that feature

In a sequential match every second game belongs to the opponent, and the solo scorer
refuses to let one player score another's game ("Game not found"). `NewMatch` no longer
offers "Race to" / "Best of" (`SequentialFormatsEnabled = false`); existing sequential
matches are untouched. Fix with the match-play migration in
`docs/design/ux-review-2026-12/07-match-play-and-history.md`, or drop the formats (the
pool-domain reviewer does not know "race to N rounds" as a real format for 99).


---

## DEF-031 — No password could ever be changed

**Discovered:** 2026-12-12 (UX review pass 2, account) · **Status:** Fixed · **Severity:** High

There was no change-password page, and the only other path — the emailed reset link —
cannot work on a deployment with no mail provider. Seeded testers were stuck on the
published development password (DEF-015), and a self-registered player who forgot
theirs had no way back.

**Fix:**
- `/settings/password` (Menu → Change password, and the user menu):
  `IAuthService.ChangePasswordAsync` requires the current password.
- `Player.PasswordChangedAt`. The seeder's "re-assert the dev password" pass now skips a
  seeded tester who has set their own, so the change survives a deploy. This narrows
  DEF-015: a tester can leave the published password behind.
- Owner tool for a locked-out player, since no reset email can be sent:
  `docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --reset-password <name-or-email>`
  prints a temporary password once and exits (`IssueTemporaryPasswordAsync`).

## DEF-032 — `/verify-email` returned 500 on every request

**Discovered:** 2026-12-12 (pass 2) · **Status:** Fixed · **Severity:** High, latent (no mail is sent on the beta)

`Components/Pages/VerifyEmail.razor` and a minimal-API `MapGet("/verify-email")` in
`AuthEndpoints.cs` both claimed the route (`AmbiguousMatchException`). The endpoint is
removed; the page handles it.

## DEF-033 — Sign-in redirected to an unvalidated `ReturnUrl`

**Discovered:** 2026-12-12 (pass 2) · **Status:** Fixed · **Severity:** Medium (open redirect)

`Login.razor` passed `ReturnUrl` straight to `NavigateTo`, so a crafted sign-in link
could send a freshly signed-in player to another site. `Login.SafeReturnUrl` accepts
only a path on this site. `LoginReturnUrlTests`.

## Account fixes shipped with DEF-031 … 033 (2026-12-12)

- Pages no longer promise mail that cannot arrive: `AuthOptions.CanSendEmail` (false when
  the provider is SMTP with no host). Forgot-password explains the temporary-password
  route instead of offering a form; the "Resend verification email" links are hidden
  where verification is off or mail cannot be sent; no send is attempted or logged as an
  error.
- Registering with verification off signs the player in and lands on `/play`.
- Sign-in by display name ignores case when exactly one account matches (a phone
  capitalises the first letter; that used to fail and count toward the lockout). The
  field has `autocapitalize="none"`.
- Typed passwords are no longer echoed back in the page after a failed submit.
- The password rule accepts any non-alphanumeric character as the symbol; it used to
  accept only `!@#$%^&*` while every hint said "a symbol".
- One message for every refused registration (`AuthService.RegistrationRefused`); a
  taken display name on profile edit now says so.
- Show/Hide on password fields (`wwwroot/js/password-toggle.js`).
- "Redirecting to sign in…" on verify and reset never redirected; the pages now say what
  to do next.

## DEF-034 — Change-password had no guess limit and left other sessions signed in

**Discovered:** 2026-12-13 (automated security review of `845c69b`) · **Status:** Fixed · **Severity:** Medium · **Introduced:** `845c69b`

1. `ChangePasswordAsync` verified the current password without counting failures, so a
   borrowed or stolen session could guess it without limit. It now shares sign-in's
   lockout: five wrong guesses pause changes (and sign-in) for 15 minutes.
2. Changing, resetting or re-issuing a password left every existing session signed in for
   up to 30 days. Sign-in cookies now carry a `pwd_stamp` claim derived from
   `Player.PasswordChangedAt`; `PasswordStamp.ValidateAsync`
   (`CookieAuthenticationEvents.OnValidatePrincipal`) rejects a cookie whose stamp no
   longer matches. The stamp is cached per player for 60 seconds. The session that makes
   the change is re-issued and stays signed in. A cookie with no stamp (issued before
   this) counts as "original password", so nobody was signed out by the deploy.

**Limit:** an already-open Blazor circuit is authenticated when it connects, so it ends at
its next reconnect or page load, not instantly.

---

## Match play moved to the shared scoring screen (2026-12-13)

Not a defect entry; recorded here because it closes several findings from
`docs/design/ux-review-2026-12/07-match-play-and-history.md`.

`Matches/MatchPlay.razor` replaces `ConcurrentMatchPlay.razor`: the solo screen's rack,
commit bar, keyboard, wake lock and localStorage mirror, with a `MatchBoard` of every
player's card in place of the single score strip.

| Finding | What changed |
| --- | --- |
| F-3 bonus with no ball | Frames go through `FrameEntry`; Finish is blocked and the service refuses it. |
| F-4 inning lost on reload | Mirrored to localStorage under `m:{match}:{game}:{frame}`, so it can only refill the right player. |
| F-5 no undo, no edit | `UndoInningAsync` reopens the last inning, whoever shot it, with its balls; `EditInningAsync` corrects any finished frame on any card. |
| F-6 stale winner after an edit | The winner is recomputed whenever a card changes, including after the match is complete. |
| F-7 record and rotate were two calls | One call. The shooter is derived from the games (`MatchService.ActiveSeat`); `Match.CurrentPlayerSeat` is only a cache. A double submit or stale page gets `StaleTurn`. |
| F-10 silent tie-break | The result screen says how a tie was broken. The rule itself is unchanged and still favours whoever shot first: an owner decision. |
| Match frames stored no ball set | They do now, so Progress stats cover match play. |

Not done: sequential (race-to / best-of) matches are still hidden (DEF-030); the match
detail page and `Games/Details` still use the old `ScoreCardGrid` components; on a laptop
the board shows one expanded card at a time, not all of them.

---

## DEF-035 — Pages with several forms answered some or all posts with a 500

**Status:** Fixed 2026-12-15.
**Severity:** High. Finding a friend, inviting a player to a community and changing a member's role
all failed on the live site.

**Cause.** A post fills in only the form that was sent. The framework then sets every other
`[SupplyParameterFromForm]` property on the page to null, over its `= new()` initializer. An
`EditForm` given a null model throws, so the response to the post failed.

**Why nothing caught it.** Component tests render but do not post, and the browser smoke test posted
none of these forms.

**Fix.** Those properties are now `{ get; set => field = value ?? new(); } = new();`.
`FormBindingTests` fails for any component with two or more form models that does not do this, and
`ux-smoke.mjs` searches for a friend, invites to a community and posts a message.

---

## DEF-036 — The unread notification count never updates on an open page

**Discovered:** 2026-12-17 (feedback 002, from the owner, after testing feedback with George) · **Status:** Fixed 2026-12-17 ·
**Severity:** Medium. A notification is stored at once, but nobody sees it until a full page load.

**Measured** on the local stack in a real browser. In seven tries a new notification did not show within 75 seconds.
After the Notifications page was opened from the menu, with nothing left unread in the database, the
count stayed up for the full 70 seconds and on the next page too. A full page load corrected it each time.

**Cause.** `Sidebar.razor` is `InteractiveServer`. When its circuit starts, Blazor replaces the prerendered menu.
`notification-badge.js` looks up the badge once, before that, so it keeps writing the count to an element that is no
longer on the page. The hub and the poller work: the message arrives in the browser. The sidebar itself reads
the count only when it is created, and it stays alive across in-app navigation.

**Also wrong, and hidden by the above:**

1. `NotificationPollerService` looks every 30 seconds, so a working badge would still be up to 30 seconds late.
2. It sends only when the count differs from the last one it saw. Read one and receive another between two looks, and
   nothing is sent.
3. Opening the item a notification is about does not mark the notification read. Only `/notifications` does, for all of
   them at once.
4. The friend request count in the same menu has no live update at all.
5. The hub client stops retrying after about 42 seconds offline, which is any locked phone.

**Why nothing caught it.** bUnit has no circuit, and the browser smoke test never waited for a notification.

**Fix.** `Web/Services/Inbox.cs`, the same idea as the `Rail`: wrappers on the notification, friend request and invitation
repositories announce every change, and the sidebar counts again over its own circuit. The badge script, the
connection tracker and the 30-second count are gone; the poller is left with the leaderboard only. Opening a page
marks the notifications that link to it as read. Measured after: a new notification, a friend request and
a cleared count each show within 21 to 64 ms. `ux-smoke.mjs` now checks it on a page that stays open.

**Limit:** the owner commands and the deploy's "fixed" step run in a process of their own, so what they send shows when
the player next moves to another page.

---

## DEF-037 — Scheduled account deletions never happened

**Discovered:** 2026-12-17 (review of the communities feature) · **Status:** Fixed 2026-12-17 · **Severity:** High.
Players were given a date on which their account would be erased, and nothing erased it. Nobody on the live site
had asked for it yet.

**Cause.** `ExecuteDeleteAsync` was written to be called by the seeder's expiration sweep. The sweep never called it, and
it runs only in Development anyway. Only a test did.

**Fix.** `HousekeepingService` runs `IPlayerService.DeleteDueAccountsAsync` at every start and every hour. Since the
deletion itself had never run for real, it was corrected too:

- The account is marked deleted last. Before, it was first, so a failure halfway left the rest behind for good.
- Friend requests, invitations, join requests, ownership transfers and notifications go as well, as does the
  address of a private venue they added.
- A deleted player's sign-in ends, and they no longer turn up in friend search or get friend requests.
- No hash of the email address is kept. The key was the one published in `appsettings.json`, so the address could be
  guessed from it, and nothing ever read it.
- Somebody who took on a community while waiting is put off a day at a time and told why.

**What stays (owner, 2026-12-17):** everything they played, drills included, and their display name, retired. It is how
past sets still show who was there. Solo races and drills used to be deleted.

---

## DEF-038 — Communities could not be found, run or left in order

**Discovered:** 2026-12-17 (`docs/design/communities/00-evaluation.md`) · **Status:** Fixed 2026-12-17 · **Severity:** High
for a community that anybody can join.

| What was wrong | Now |
| --- | --- |
| The list of public communities was empty until somebody searched, and then matched only the start of a name | It shows them all, and finds any part of a name |
| With an open poll on the page, posting a message answered with a 500: the fault of DEF-035, in a shared component | Fixed. `FormBindingTests` now covers every shared component with a form |
| Nothing ever closed a poll, so no result showed and ten polls were the limit for good | A poll whose time is up is closed when the list is read. An owner or admin can close one early. A plain member may have one open |
| No page could remove a member, or change or delete a community. A removed player could rejoin | Remove on the members list, `/communities/{id}/settings`, and `Community.RemovedPlayerIds`: only an invitation brings somebody back |
| "Communities" on a profile meant anybody sharing any community, even somebody blocked | Only private communities count, and a block undoes everything shared. This reverses the original plan, made when a community meant a group of friends |
| Invitations, requests and ownership offers never expired outside Development, and blocked new ones | `HousekeepingService` expires them; a stale offer is expired when it is read |
| A private community's leaderboard showed to anybody with its id | Members only |
| An owner could be outside their own community, as with Global | Joining makes them its owner there |

`ux-smoke.mjs` takes a community from its creation to its deletion with two players.

---

## DEF-039 — Nothing on the Email page could be saved

**Discovered:** 2026-12-17, while adding a form to the page · **Status:** Fixed 2026-12-17 ·
**Severity:** Medium. The switch for email copies of notifications never saved from a browser.

**Symptom.** Pressing Save on `/settings/email` answered 400, "A valid antiforgery token was not provided".

**Cause.** DEF-003 again. The page's `EditForm` had an explicit `<AntiforgeryToken />` as well as the one Blazor adds
to a posting `EditForm`, so the browser sent two. A direct post with one token worked, which is why nothing noticed.

**Fix.** The explicit token is gone from the page's `EditForm`s. `FormBindingTests.AnEditForm_NeverCarriesASecondAntiforgeryToken`
fails for any `EditForm` with one, and `ux-smoke.mjs` now saves the switch in a browser.

---

## DEF-040 — The owner's feedback report dropped most of what a player wrote

**Discovered:** 2026-12-18, reading feedback 003 · **Status:** Fixed 2026-12-18 · **Severity:** Medium. The owner
and any coding session given a work order read 57 characters of every 100 a player typed, with "..." where the rest was.

**Cause.** `FeedbackReport` broke a player's text into 100-character lines and passed each through
`SiteMaintenanceService.Safe`, which also shortens anything longer than 60 to fit a column of names.

**Fix.** `Safe` takes the length as a parameter; a player's words are made safe uncut and broken at a space
(`FeedbackReport.Lines`). The page at `/feedback/{n}` was never affected.

