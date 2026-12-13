# 06 — Account and identity (second-pass review)

Date: 2026-12-12. Scope: sign-in, registration, password reset, email verification, own profile,
edit profile, account deletion, user menu / sign-out, anonymous landing, About. Review only; no
source changed.

Method: source read of every page in scope plus `AuthService.cs` / `AuthEndpoints.cs`; live
requests against the Development build on `:5099`; fresh screenshots at 390 and 1280 in
`screenshots/review/pass2-account/`. One throwaway account was registered in the dev database:
**`ux_pass2_tmp` / `ux-pass2-throwaway@example.local`** (unverified; safe to delete).

How production differs from what I could run: production sets `Auth__RequireEmailVerification=false`
(`docker-compose.yml:48`), has `Email:Provider=MailKit` with an empty `SmtpHost`
(`appsettings.json:26-28`), and no mock sign-in. Development keeps verification **on** (the
`AuthOptions` default) with a console mail sender. So production behaviour for the
verification-off branch is reasoned from code, not observed. Each finding says which.

Severity: 0 none, 1 cosmetic, 2 minor, 3 major, 4 blocks the task. Effort: S < half a day,
M about a day, L more.

---

## 1. Functional defects

Things that cannot work, or a message that is false. Ordered by impact on a beta tester today.

| ID | Route | Defect | Evidence | Sev | Effort |
| --- | --- | --- | --- | --- | --- |
| F1 | (none) | **There is no way to change a password.** No change-password page, endpoint or service method exists. In production the reset path is also dead (F2), so a password can never be changed by anyone, for any reason. Every seeded tester is on the published password `Test1234!a` (DEF-015) and cannot move off it; a self-registered tester who forgets theirs is locked out for good. | `grep -ri "change.?password" src` returns nothing; `AuthService` exposes only `ResetPasswordAsync` (token-based) | 4 | M |
| F2 | `/forgot-password` | **Says a reset link was sent; none can be.** Production has no SMTP host, the send throws, `TrySendEmailAsync` swallows it, and the page prints the success message regardless. The tester waits for an email that will never arrive. | `ForgotPassword.razor:84`, `AuthService.cs:359-368,378-392` (code-read for prod; message observed in dev) | 4 | S |
| F3 | `/verify-email` | **HTTP 500 on every request.** The Razor page `VerifyEmail.razor` (`@page "/verify-email"`) and the minimal-API `MapGet("/verify-email")` both claim the route: `AmbiguousMatchException: The request matched multiple endpoints`. Every verification link ever emailed will 500. Latent while mail is off; it is the first thing that breaks the day SMTP is configured. | Observed: `curl :5099/verify-email` → 500, with and without `?token=`. `VerifyEmail.razor:1`, `AuthEndpoints.cs:112` | 4 (latent) | S |
| F4 | `/login` | **"Resend verification email" is offered permanently**, under the Sign-in button, to everyone. With verification off nobody needs it; with no mail it does nothing. | `Login.razor:79`; `p-anon-login.png` | 3 | S |
| F5 | `/resend-verification` | **Says a new verification link was sent; none can be**, and with verification off there is nothing to verify. | `ResendVerification.razor:84` | 3 | S |
| F6 | `/reset-password`, `/verify-email` | **"Redirecting to sign in…" never redirects.** Both pages are static SSR; the handler fires `Task.Run(… Task.Delay(2000) … NavigateTo)` after the response is already complete. There is no circuit to carry the navigation. The success alert sits there, and on `/reset-password` the form is gone, leaving only the small "Back to sign in" link. | `ResetPassword.razor:120-124`, `VerifyEmail.razor:63-67` (code-read; cannot reach without a token) | 3 | S |
| F7 | `/register` | **Email already registered → "Email or display name is invalid."** The display name has already passed its own availability check two lines earlier, so the message is both wrong (nothing is invalid) and no longer hides anything (the only remaining cause is the email). The tester re-types a valid address forever. | Observed. `Register.razor:139-145`, `AuthService.cs:125` | 3 | S |
| F8 | `/players/me/edit` | **Display name already taken → "Failed to save profile. Please try again."** `UpdateProfileAsync` throws `InvalidOperationException("Display name 'x' is already taken.")`; the page catches `Exception` and prints the generic line. Trying again cannot succeed. | `EditProfile.razor:438-444`, `PlayerService.cs:79-81` (code-read) | 3 | S |
| F9 | `/players/me/edit` | **Migration banner shown to brand-new accounts.** "We've moved from simple on/off visibility to four audience tiers. Anything you had visible is now set to Friends" — shown whenever `MigrationBannerDismissed` is false, which is the default for a player created by `RegisterAsync`. A new tester never had on/off visibility, and the claim "now set to Friends" is false for them (defaults are Private/Private/Private/Public). | `EditProfile.razor:391`, `Player.cs:149`; registration never sets it. Visible in `p-profile-edit.png` | 3 | S |
| F10 | `/register`, `/reset-password` | **Password rule shown is not the rule enforced.** Register's hint says "…digit, and symbol". The validator accepts only `!@#$%^&*`. `Abcdefgh12-?` is rejected with "Password must contain a symbol (!@#$%^&*)". Reset-password lists the set; Register does not. Password managers routinely generate `-`, `_`, `.`, `?`. | Observed. `Register.razor:85`, `PasswordValidator.cs:10,47` | 3 | S |
| F11 | phone, all pages | **No sign-out on the phone's static navigation.** `/menu` (the tab bar's "More") lists Profile, About, Home — no Sign out, no Edit profile, no Activity. Sign-out exists only in the sidebar footer `UserMenu`, whose dropdown needs a live circuit: the exact thing `/menu` was built to avoid depending on. | `Menu.razor:32-37`, `UserMenu.razor:24-76` | 3 | S |
| F12 | `/players/me/edit` | **"Contact support if you need to update your email address."** There is no support contact anywhere in the app. | `EditProfile.razor:178` | 2 | S |
| F13 | `/about` | **"Every piece of information on your profile has its own setting, and none of it defaults to open."** Avatar defaults to Public (`Player.cs:217`); display name, statistics, ratings, communities and recent games have no setting at all and are shown on the profile. Also lists "Multi-player matches" under *Planned Features* — shipped in v0.5. | `About.razor:120-140` | 2 | S |
| F14 | `/login` | **`ReturnUrl` is used unsanitised**: `Navigation.NavigateTo(ReturnUrl ?? "/", forceLoad: true)`. The mock endpoint sanitises (`MockAuthEndpoints.SanitizeReturnUrl`), the real one does not. `/login?ReturnUrl=https://elsewhere` sends a freshly signed-in user off-site. Not a UX finding; reported because I was in the file. Not exercised live. | `Login.razor:180` | 3 | S |

Related, not a defect in itself: on a failed submit the typed password is written back into the
response HTML as the `value` of the password input (observed on `/register` and `/login`). Over
plain HTTP that is the password travelling in both directions. Clear it on `/login`; on `/register`
it is defensible only once a show/hide control exists.

---

## 2. First-run journey — new beta tester, phone

| # | Screen | What they see | Problem |
| --- | --- | --- | --- |
| 1 | `/` anonymous | Hero, "Sign in" (primary), "Create account" (outline), "Free to use. No spreadsheets, no ads." No tab bar (correct: it is hidden when signed out). | For a first-time visitor the primary action is the wrong one; "Sign in" is filled, "Create account" is outline. Nothing says this is a closed beta or what an account is for. The hamburger still opens a sidebar whose every item except About redirects to `/login`. |
| 2 | `/register` | Email, Display name (4-line hint), Password (2-line hint), Create account. Submit button's top edge is at ~730 px of 844 before the keyboard; with the keyboard up it is off screen. | Hint under Display name spends two of four lines on what happens if you delete the account — on the sign-up form. Password hint omits the symbol set (F10). No show/hide; one password field, no confirm, typed blind on a phone keyboard with mandatory upper/lower/digit/symbol. `aria-describedby="email-hint"` points at an id that does not exist (`Register.razor:47`). |
| 3 | Submit, weak password | Top-of-card red alert: "Password requirements: Password must contain an uppercase letter. Password must contain a digit. Password must contain a symbol (!@#$%^&*)." | Error is at the top of the card, the field is ~400 px lower and under the keyboard. Wording is a concatenated list with a redundant prefix. Length is checked client-side under the field; the other four rules server-side at the top — two places, two styles for one field. |
| 4 | Submit, name taken | Top alert "That display name is already taken." plus, under the field, "That name is taken. Try one of these:" with three links. | Same fact stated twice. Each suggestion is a `GET /register?suggestedName=…` link: tapping one **discards the email and password already typed**. |
| 5 | Submit, email taken | "Email or display name is invalid." | F7. |
| 6 | Success (prod) | Green alert "Account created. You can sign in now." + "Back to sign in". The form disappears. | True, but they are not signed in. They must go to `/login` and re-type the identifier and the blind-typed password — the first moment a typo in step 2 surfaces, and there is no reset (F1, F2). Registration should issue the session cookie and go straight to `/play`. |
| 6' | Success (if verification is ever on) | "Account created. Check your email to verify your account before signing in." | Fine when mail works. |
| 7 | `/login` | Email or display name, Password, Sign in, "Forgot password? · Resend verification email", "New to NinetyNine? Create an account." | F4. Both links lead to pages that lie in this deployment (F2, F5). |
| 8 | Signed in → `/` | Home, signed-in variant. | Lands on Home, not on the start page; one more tap to `/play`. `ReturnUrl ?? "/"` should default to `/play` for a user with no games. |
| 9 | `/play` → first game | Covered by pass 1. | — |
| 10 | First visit to Edit profile | Blue banner about a migration that never happened to them. | F9. |

Net: the happy path in production is 3 screens and two password entries where it should be 1 and
one, and every recovery path off it ends in a false statement.

### What the screens should say when mail is unavailable

The UI needs one fact it does not have today: *can this deployment send mail?* Add a capability
flag next to `RequireEmailVerification` — e.g. `IEmailSender.CanSend` (false for MailKit with an
empty `SmtpHost`), or an explicit `Email:Provider=None` — and branch on it. Do not infer it from
`RequireEmailVerification`; the two are independent (verification off + working mail is a valid
configuration and should still offer reset).

| Condition | `/login` | `/forgot-password` | `/resend-verification` |
| --- | --- | --- | --- |
| Mail works, verification on | as today | as today | as today |
| Mail works, verification off | hide "Resend verification email" | as today | redirect to `/login` |
| **No mail (production today)** | hide "Resend verification email"; "Forgot password?" stays | no form; show the "ask the organiser" text (§7, C2) | redirect to `/login` |

---

## 3. Returning-user journey

| Step | Behaviour | Problem |
| --- | --- | --- |
| Sign in by display name or email | One field, "Email or display name", `autocomplete="username"`, `type="text"`. Dispatch on `@`. Works. 30-day persistent cookie, no "remember me" choice. | No `autocapitalize="none"` / `spellcheck="false"`: iOS capitalises the first letter and autocorrects a display name. Display-name lookup is **case-sensitive by design** (`AuthService.cs:185-187`), so the keyboard's default `Carey` fails for `carey` with "Invalid credentials." — and counts toward the lock. Email sign-in is lower-cased and unaffected. No `inputmode="email"` is correct here (it may be a name). |
| Wrong password | "Invalid credentials." Password echoed back into the field. | Terse and jargon. Does not say which input to re-check (correctly) but also offers no next step. |
| Attempts 1–4 | Same message. | No warning that a lock is coming. |
| Attempt 5 | Same message, "Invalid credentials." The account is now locked for 15 min (`AuthService.cs:231-233`). | The attempt that triggers the lock does not say so. |
| Attempt 6+, including the **correct** password | "Too many failed attempts. Try again in 15 minutes." | Always says 15, even at minute 14; `LockedOutUntil` is known and unused. A user who now remembers the right password is told nothing about why it fails. |
| Forgot password | F2. Dead end. | With F1, there is no recovery at all in production short of the owner editing MongoDB. |
| Unverified account (verification on) | "Your email address has not been verified. Please check your inbox." + resend link. Returned **before** the password is checked (`AuthService.cs:208`), so it confirms the account exists to anyone. | Minor enumeration leak; irrelevant in production today. The page decides which message to show by substring-matching the service's English text (`error.Contains("locked")`, `Contains("verif")`, `Login.razor:186-190`). `AuthResult` needs an error code like every other service result in the codebase. |

The lock is keyed on the account, not the client. Display names are public (leaderboard, browse),
so anyone can keep any tester locked out with five requests every 15 minutes. With a ten-person
closed beta that is a note, not a priority.

Lockout sequence above is from code; I did not lock a seeded account in the shared dev database to
watch it, and the throwaway account is unverified so it never reaches the password check.

---

## 4. Profile and edit profile

### `/players/me` (own profile)

390 (`p-profile.png`): header card (avatar 96, name, real name, "Member since", Edit profile) →
Statistics (7 tiles, 2-up) → Ratings → Communities → Recent games → Recent matches. 2,300 px.
Readable; nothing clipped.

- Nothing tells the owner **what other people see**. Real name is shown to me because I am me; it
  is Private to everyone else. One line under the real name — "Only you can see this" / "Visible to
  friends" — or a "View as: public" link fixes it. This is the single most useful addition to
  the privacy model: the controls are on another page and their effect is never shown.
- "GAMES PLAYED 6 / COMPLETED 3" — the first counts in-progress games; the labels do not say so.
- Recent matches prints the raw enum: **"InProgress"** (`Profile.razor:361-363`, `match.Status.ToString()`).
  Recent games says "In progress" correctly, one card above.
- Recent-game rows put date, score and venue on three lines with the status floated right; 5 games
  take 640 px. One line each (date · score · venue · status) would halve it.
- No sign-out, no settings, no activity link on the page `/menu` calls "Profile" (see F11).
- Edit profile is the only action and is styled outline-small; fine.

### `/players/me/edit`

390 (`p-profile-edit.png`): **3,200 px tall.** Order: banner → Avatar → Display name → Email →
Personal information → Privacy → Save / Cancel → Account (Delete).

1. **Privacy is 1,080 px of the 3,200** — four pickers, each four full-width rows stacked
   (`AudiencePicker.razor.css:93-96` switches to `flex-direction: column` under 576 px). The intro
   says "Tiers widen **left to right**"; on a phone they run top to bottom. At 1280 they are a
   single 44 px row each and the copy is true (`d-profile-edit.png`).
2. **The control is separated from the thing it controls.** First name is at y≈950, its audience at
   y≈1,440. You enter a phone number, scroll 700 px, and find a "Phone number" picker among three
   others. Put the audience control directly under its field.
3. **Three name fields, one audience.** "Real name" governs first + middle + last. Reasonable, but
   the label is the only hint.
4. **"Email address" audience on an address that is read-only** and defaults to Private. Fine to
   keep; it belongs beside the read-only email, not 900 px away.
5. **Avatar audience includes "Private"** — an avatar nobody can see. Defaults to Public, which
   contradicts About (F13).
6. Tier definitions: "Friends shares with mutual friends" — friendship here is already mutual;
   "mutual friends" reads as friends-of-friends. "Public lets any signed-in pool player see it" —
   so *Public* is not public; it should be called "Everyone" with the hint "anyone signed in".
7. **Avatar upload is two steps with a native file input** that renders "Choose File  No …osen" at
   390 (truncated). Pick, then find and press "Upload avatar". Uploading posts a different form, so
   **any unsaved edits to the fields below are discarded** by the redirect. The result message
   ("Avatar updated.") renders correctly inside the avatar card. Auto-submit on file selection is
   a 3-line script and removes both the second step and most of the lost-edits risk.
8. **Save is at y≈2,900.** Changing one field means a 2,900 px scroll to commit it. Either a
   sticky Save bar above the tab bar, or shorten the page (items 1–2 take it to roughly 1,900 px).
9. **After save**: redirect to `/players/{id}` with no confirmation. If nothing visible changed
   (an audience change, a phone number that is Private) there is no evidence it saved.
10. **Changing the display name** changes the sign-in identifier, and the page does not say so. The
    session cookie keeps the old name in `ClaimTypes.Name` (`AuthEndpoints.cs:216`) until the next
    sign-in, so the sidebar should keep showing the old name for up to 30 days — not verified live.
    Register's hint says a deleted account's name is retired forever; whether a *renamed-away*
    name is released or retired is not stated anywhere.
11. Validation: display name errors render under the field (good). Name fields have
    `StringLength(50)` with **no `ValidationMessage`** — an over-long name blocks the submit
    silently. Phone accepts any 30 characters; `inputmode="tel"` is set, `type="tel"` is not.
12. Button label casing: "Save Changes" vs "Create account", "Sign in", "Upload avatar". Section
    headings "Display Name", "Email Address", "Personal Information" are title case, rendered
    uppercase by CSS anyway.
13. The "Display name" section is a heading "DISPLAY NAME" over a label "Display name" over one
    input. Same for Email. Drop the single-field section headings.
14. "Delete account" is a ghost button in its own card directly under Save/Cancel. Acceptable
    placement; see §5 for the flow.

1280: single 700 px column, name fields 3-up, pickers one row each. No layout defects. Same
ordering and Save-at-the-bottom issues, less severe at 1,900 px.

### `/settings/activity`

Reached from the user menu item labelled **"Settings"** (`UserMenu.razor:70-75`). It is a
read-only notification log titled "Activity"; there are no settings on it. Rename the menu item
"Activity", or build the page the label promises: Password, Email, Privacy, Delete account. The
second is the right answer once F1 exists, because change-password needs a home.

---

## 5. Account deletion

Flow: Edit profile → "Delete account" → `/settings/delete` (what is deleted / preserved) →
"Continue to deletion" → `/settings/delete/confirm` (type display name) → "Delete my account" →
`/settings/delete/scheduled` (date, "Cancel deletion").

What is right: two steps, consequences listed before the commitment, a 7-day grace period, a
one-button cancel, community ownership blocks deletion with links to the communities.

Problems:

- **The 7-day grace period — the most important fact — first appears on step 2**, in body text
  under the heading. Step 1 is titled "Delete your NinetyNine account" and its button says
  "Continue to deletion". The final button says "**Delete my account**"; it does not delete, it
  schedules. Say so on both.
- **Nothing outside `/settings/delete/scheduled` shows that deletion is pending.**
  `DeletionScheduledAt` is read by exactly two files, both in the delete flow. A tester who
  schedules deletion and keeps playing for six days gets no reminder on Home, Profile or the menu,
  and no email exists to tell them. On day 7 the account goes. This needs a persistent banner
  wherever the user is signed in.
- **What signing in does during the grace period is not stated**, and `AuthService.LoginAsync`
  does not look at `DeletionScheduledAt`. Whether the user stays signed in, can sign in, or
  cancels by signing in is unspecified in the UI. I did not submit the flow, per instructions.
- **No re-authentication.** The confirmation is typing a display name that is printed in bold in
  the sentence above the field. That proves attention, not identity; with a 30-day cookie over
  HTTP, a borrowed phone can schedule deletion. The grace period makes this tolerable; a password
  prompt makes it correct.
- Comparison is ordinal and case-sensitive (`DeleteConfirm.razor:70`) and the field has no
  `autocapitalize="none"`. On iOS "carey" is typed as "Carey" and fails with "Display name does
  not match."
- "What will be preserved — Your display name — retired permanently" and "Your game history and
  scores" — preserved *as what*? Attributed to the retired name, visible to whom? One sentence.
- "You own 2 community(ies)." Pluralise.
- "Sorry to see you go." sits under the form before the user has decided. Move it to the
  scheduled page or drop it.
- Date format `MMMM d, yyyy` on the scheduled page, server culture and UTC; fine for a date.
- The seeded `carey` owns the **Global** root community, so the block can never be cleared for
  that account (`p-delete.png`). Expected, but the page offers "Transfer ownership" as if it were
  possible.
- Buttons: danger-filled "Continue to deletion" left, ghost "Cancel" right — correct hierarchy.

---

## 6. Form quality, all pages

| Aspect | State | Evidence |
| --- | --- | --- |
| Labels | Above fields, left-aligned, associated by `for`/`id` everywhere. Good. | all auth pages |
| Field height | ~44 px (measured off the 390 screenshots, not computed style). Meets the app's own `--nn-touch-target`. | `p-anon-login.png` |
| Secondary links | "Forgot password?" / "Resend verification email" / "Create an account" are 14 px text links on ~30 px line pitch — under 44 px targets, stacked, on the screen most likely to be used one-handed. | `p-anon-login.png` |
| Error placement | Inconsistent. DataAnnotations errors under the field; service errors in an alert at the top of the card. On Register one field (password) uses both. On a phone the top alert is above the fold of the keyboard-up viewport. | §2 steps 3–5 |
| Error wording | "Invalid credentials.", "Password requirements: …", "Email or display name is invalid." — system voice, and the last is false. | §7 |
| Button hierarchy | One full-width primary per auth card. Correct. Edit profile: primary Save, outline Cancel, correct. | — |
| `autocomplete` | Correct on Login (`username` / `current-password`), Forgot (`email`), Reset (`new-password` ×2), Edit profile (`given-name` etc.). Register uses `username` on Display name and `email` on Email — a password manager will store one or the other as the login; either works because Login accepts both. | source |
| `autocapitalize` / `spellcheck` | Absent on every identifier field (login identifier, display name ×3). | source |
| Password show/hide | None anywhere. | source |
| Requirements before failure | Shown as a hint under the field on Register and Reset — good — but Register's is incomplete (F10) and neither updates as you type. | F10 |
| Confirm password | Register: none (removed in S7.1). Reset: present. Inconsistent; with a show/hide control neither needs one. | `Register.razor:151`, `ResetPassword.razor:59` |
| Submit feedback | `disabled="@_isSubmitting"` and "Signing in…" text are set server-side during a static-SSR POST: the browser never sees them. A slow submit shows no feedback and allows a double tap. | all auth pages |
| Keyboard-up at 390×844 | Auth card starts at y=92 below a hamburger row; Register's submit is at y≈730. With a ~300 px keyboard only the focused field and one neighbour are visible; the submit and any top-of-card error are not. On the signed-in forms (edit profile, delete confirm) the fixed tab bar additionally sits above the keyboard on Android Chrome. I could not capture a real keyboard-up state headless; this is from geometry. | `p-anon-register.png` |
| Links row at 390 | "Forgot password? · Resend verification email" wraps after the separator, leaving a dangling "·" at the end of line 1. Goes away with C1. | `p-anon-login.png` |
| Dev-only mock picker | Shares the card with the real form, below a divider. Correctly gated on `IsDevelopment() && Auth:Mock:Enabled`. No action. | `Login.razor:91` |
| `/Error` | Clear, honest, has a reference id and a way out. One nit: "Nothing you entered is lost on our side" is a promise the page cannot keep for a failed POST. | `Error.razor:21-23` |

---

## 7. Replacement copy

| ID | Where | Now | Replace with |
| --- | --- | --- | --- |
| C1 | `/login`, links row | "Forgot password? · Resend verification email" | "Forgot password?" only. Show "Resend verification email" only inside the not-verified error, where it already is. |
| C2 | `/forgot-password`, no mail configured | "Enter your email address and we will send you a reset link if an account exists." + form | Title: "Forgot your password?" Body: "This beta can't send email yet, so passwords can't be reset from here. Message the person who invited you and they'll set a new one for you." No form. Link: "Back to sign in". |
| C3 | `/forgot-password`, mail works, after submit | "If an account with that email exists, a password reset link has been sent. Check your inbox." | "If that address has an account, a reset link is on its way. It works for one hour. Check spam if it isn't there in a few minutes." |
| C4 | `/resend-verification`, verification off or no mail | whole page | Redirect to `/login`. If it must render: "Email verification is switched off for this beta. You can sign in straight away." |
| C5 | `/login`, wrong credentials | "Invalid credentials." | "That name or password isn't right." |
| C6 | `/login`, attempt 4 | (same as above) | "That name or password isn't right. One more wrong attempt locks sign-in for 15 minutes." |
| C7 | `/login`, locked | "Too many failed attempts. Try again in 15 minutes." | "Too many wrong attempts. Sign-in for this account is locked until {h:mm tt} — about {n} min. The right password won't work until then." |
| C8 | `/login`, not verified (only when verification is on) | "Your email address has not been verified. Please check your inbox." | "Confirm your email address first. We sent a link when you signed up." + "Send it again" |
| C9 | `/register`, email in use | "Email or display name is invalid." | Under the email field: "That email already has an account. Sign in instead?" (link to `/login`). The name pre-check already makes the generic message pointless; if enumeration matters later, it has to be solved by email confirmation, not by a vague string. |
| C10 | `/register`, name taken | Alert "That display name is already taken." + "That name is taken. Try one of these:" | Drop the alert. Under the field: "That name's taken. Try:" with the suggestions as buttons that fill the field without leaving the page. |
| C11 | `/register`, display-name hint | "2–32 characters. Letters, numbers, _ and - only. Your display name appears in game history. If you ever delete your account, this name is retired — no one else can use it." | "2–32 letters, numbers, _ or -. This is the name other players see, and you can sign in with it." |
| C12 | `/register` and `/reset-password`, password hint | "At least 10 characters with uppercase, lowercase, digit, and symbol." | "10 or more characters, with an upper-case letter, a lower-case letter, a number and one of ! @ # $ % ^ & *". Better: accept any non-alphanumeric as the symbol and say "…a number and a symbol". |
| C13 | Password rule failures | "Password requirements: Password must contain an uppercase letter. Password must contain a digit. …" | Under the field: "Still needs: an upper-case letter, a number." |
| C14 | `/register`, success, verification off | "Account created. You can sign in now." | No message: sign the user in and go to `/play`. If kept: "You're in. Sign in to start your first game." |
| C15 | `/reset-password`, success | "Password reset successful. Redirecting to sign in…" | "Password changed." + primary button "Sign in". (Or a real 303 to `/login?reset=1`.) |
| C16 | `/verify-email`, success | "Your email has been verified. Redirecting to sign in…" | "Email confirmed." + primary button "Sign in". |
| C17 | Edit profile, name taken | "Failed to save profile. Please try again." | Under the field: "That name's taken." Keep the generic line for genuine failures: "Couldn't save. Nothing was changed — try again." |
| C18 | Edit profile, email note | "Email changes are not yet supported. Contact support if you need to update your email address." | "Your email can't be changed yet." |
| C19 | Edit profile, migration banner | "We've moved from simple on/off visibility…" | Do not show to accounts created after the migration. No copy. |
| C20 | Edit profile, privacy intro | "Pick who can see each field. Tiers widen left to right: Private keeps a field to yourself, Friends shares with mutual friends, Communities extends to pool players who share a community with you, and Public lets any signed-in pool player see it." | "Choose who can see each item. **Only me** · **Friends** · **Communities** (anyone in a community you're in) · **Everyone** (any signed-in player)." |
| C21 | Edit profile, display-name hint | "2–32 characters; letters, digits, underscores, and hyphens only." | Same as C11, plus: "Changing it changes the name you sign in with." |
| C22 | User menu | "Settings" | "Activity" until a settings page exists. |
| C23 | `/settings/delete`, title and button | "Delete your NinetyNine account" / "Continue to deletion" | "Delete your account" with a first line: "Deletion takes 7 days. You can cancel any time before then." Button: "Continue". |
| C24 | `/settings/delete/confirm` | "Type your display name **carey** to confirm. Your account will be deleted in 7 days. You can cancel anytime during that period." / "Delete my account" | "Your account will be deleted on **{date}**. Until then you can cancel from your profile. Type **carey** to confirm." Button: "Schedule deletion". |
| C25 | `/settings/delete`, blocked | "You own 2 community(ies). Transfer ownership before deleting:" | "You own {n} communit{y/ies}. Hand each one to another member first:" |
| C26 | Pending-deletion banner (new, every signed-in page) | — | "This account will be deleted on {date}. **Keep my account**" |
| C27 | `/about`, Privacy | "Every piece of information on your profile has its own setting, and none of it defaults to open." | "Your real name, email and phone number each have their own setting and start as visible only to you. Your display name, avatar, scores and games are visible to other signed-in players." |
| C28 | `/about`, Planned Features | "Multi-player matches — head-to-head scoring with frame comparison" | Remove; it shipped. |
| C29 | `/` anonymous hero | "Sign in" primary, "Create account" outline | Keep both; add under them: "Closed beta — you'll need an invitation from the organiser to be useful here." Only if registration is meant to be invitation-led; owner's call. |
| C30 | Profile, recent matches | "InProgress" | "In progress" |
| C31 | `/Error` | "Nothing you entered is lost on our side — going back and trying again usually works." | "Going back and trying again usually works." |

`AuthEndpoints.cs:73,151,175` return the same "check your email" strings as JSON. No page in the
app calls those endpoints (the Razor pages call `AuthService` directly), so no user sees them;
fix them with the pages or delete the endpoints.

---

## 8. Other findings

| ID | Route | Problem | Evidence | Sev | Effort |
| --- | --- | --- | --- | --- | --- |
| U1 | `/register` | Success does not sign the user in; second blind password entry on `/login`. | `Register.razor:154-159` | 3 | S |
| U2 | `/register`, `/reset-password`, `/login` | No show/hide on any password field; Register has a single blind field with a 5-part rule. | source | 3 | S |
| U3 | `/players/me/edit` | Privacy block 1,080 px at 390; controls 500–900 px from the fields they govern; "left to right" copy untrue on a phone. | `p-profile-edit.png`, `AudiencePicker.razor.css:93` | 3 | M |
| U4 | `/players/me/edit` | Save at y≈2,900; no confirmation after save. | `p-profile-edit.png`, `EditProfile.razor:451` | 3 | S |
| U5 | all signed-in | No indication that deletion is pending outside the delete flow. | `grep DeletionScheduledAt src/NinetyNine.Web` → 2 files | 3 | S |
| U6 | `/login` | Lock triggers silently on attempt 5; message hard-codes 15 min; no warning at attempt 4. | `AuthService.cs:231-247`, `Login.razor:188` | 2 | S |
| U7 | `/register` | Name suggestions are GET links that discard email and password. | `Register.razor:70` | 2 | S |
| U8 | `/players/me/edit` | Avatar upload: two steps, truncated native control, discards unsaved field edits. | `p-profile-edit.png`, `EditProfile.razor:88-115` | 2 | S |
| U9 | `/players/me` | Owner cannot see what others see; no per-field visibility cue. | `p-profile.png` | 2 | M |
| U10 | `/settings/delete/confirm` | No re-authentication; case-sensitive match with no `autocapitalize="none"`. | `DeleteConfirm.razor:28-33,70` | 2 | S |
| U11 | user menu | "Settings" opens a read-only Activity log. | `UserMenu.razor:70-75` | 2 | S |
| U12 | all auth forms | `disabled`/"Signing in…" never reach the browser in static SSR; double-submit possible, no progress cue. | `Login.razor:64-73` | 2 | S |
| U13 | `/login` and every name field | No `autocapitalize="none"` / `spellcheck="false"`, and display-name sign-in is case-sensitive: a phone keyboard's auto-capital makes a correct name fail, and each failure counts toward the lock. | `Login.razor:48-51`, `AuthService.cs:185-193` | 3 | S |
| U14 | `/login`, `/register` | Error summary at top of card, field below the fold with keyboard up. | §2 | 2 | S |
| U16 | `/players/me/edit` | Name fields have length limits and no `ValidationMessage`. | `EditProfile.razor:194-213,462-464` | 2 | S |
| U17 | `/players/me` | Raw enum "InProgress"; "Games played" includes unfinished games without saying so. | `Profile.razor:363`, `p-profile.png` | 1 | S |
| U18 | `/login` | Page picks its message by substring-matching the service's English error text. | `Login.razor:186-190` | 1 (maintainability) | S |
| U19 | `/register` | `aria-describedby="email-hint"` references a missing id. (Accessibility reviewer's lane; noted in passing.) | `Register.razor:47` | 1 | S |
| U20 | `/login` | After sign-in a new player lands on Home, not `/play`. | `Login.razor:180` | 1 | S |
| U21 | `/players/me/edit` | Mixed casing ("Save Changes"); redundant single-field section headings. | `EditProfile.razor:147-150,280` | 1 | S |

---

## 9. Priority list

1. **Change-password page for signed-in users** (current password + new password). The only item
   here that is new functionality, and it comes first: without it nobody in the beta can ever
   change a password, and every seeded tester is on the published one. (F1)
2. **Add a "can this deployment send mail" flag and branch the UI on it**: `/forgot-password`
   shows the ask-the-organiser text, `/resend-verification` redirects, Login drops the resend
   link. Removes every false statement in the production sign-in flow. (F2, F4, F5; C1, C2, C4)
3. **Owner-side password reset** to back the text in item 2 — a seeder knob or a small script
   that sets a tester's password. Without it "message the person who invited you" is another
   dead end. Outside the UI; listed because item 2's copy depends on it.
4. **Sign in on successful registration and land on `/play`.** (U1, U20; C14)
5. **Fix `/verify-email`**: delete either the Razor page or the minimal-API handler. One line,
   and it stops being the first failure when SMTP arrives. (F3)
6. **Replace the fake delayed redirects** on `/reset-password` and `/verify-email` with a real
   redirect or a "Sign in" button. (F6; C15, C16)
7. **Correct the two wrong error messages**: email-in-use on Register, name-taken on Edit profile.
   Give `AuthResult` an error code while there. (F7, F8, U18; C9, C17)
8. **Password field**: show/hide toggle; state the real symbol rule or widen it to any
   non-alphanumeric; put rule failures under the field as "Still needs: …". (F10, U2, U14; C12, C13)
9. **Sign out, Edit profile and Activity on `/menu`** — sign-out as a plain form POST, no circuit.
   (F11)
10. **Stop showing the migration banner to accounts created after the migration.** (F9)
11. **Edit profile restructure**: audience control directly under its field; on phones a compact
    control (native `<select>` or a 4-segment row with icons, label below) instead of four stacked
    rows; sticky Save; confirmation after save. Takes the page from 3,200 to roughly 1,900 px at
    390. (U3, U4, U16; C20)
12. **Pending-deletion banner on every signed-in page**, and rename the final button "Schedule
    deletion" with the date in the sentence. (U5; C23, C24, C26)
13. **Lockout messaging**: warn on attempt 4, announce on attempt 5, show the real unlock time.
    (U6; C5–C7)
14. **Identifier-field attributes and submit feedback**: `autocapitalize="none"
    spellcheck="false"` on every name field (do this one today — it is two attributes and it
    is why a correct display name fails on an iPhone); disable-on-submit via a small script on the static
    forms; clear the password value on a failed `/login`. (U12, U13)
15. **Copy sweep**: About privacy claim and shipped "planned" feature, "Contact support",
    "Settings" → "Activity", "InProgress", "community(ies)", casing. (F12, F13, U11, U17, U21;
    C18, C22, C25, C27, C28, C30)

Not in the list but should not be lost: sanitise `ReturnUrl` on `/login` (F14).

---

## 10. Not verified

- Production behaviour with verification off: reasoned from `Register.razor:156-158`,
  `AuthService.cs:161,208` and `docker-compose.yml:48`. The dev build keeps verification on, so I
  observed the *other* branch ("Check your email…").
- The lockout sequence (attempts 5 and 6): code-read only.
- `/reset-password` and `/verify-email` success states (need a valid token): code-read only.
- The deletion flow past the first page: not submitted, per instructions. What happens to the
  session and to sign-in during the 7 days is unknown.
- Stale display name in the sidebar after a rename: inferred from the claim set, not exercised.
- Real on-screen-keyboard layout: headless chromium has no keyboard; statements are from geometry.
- Field and target sizes are read off screenshots, ±2 px, not from computed style.
- The open redirect in F14: not exercised.
