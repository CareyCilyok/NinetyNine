# Game, set and match: what players see

Survey, 2026-12-18. Owner: "a single game of pool is a *game*; a race, or series of games, is a *set*, or in
tournament play a *match* or *set*." **Done 2026-12-18 as recommended below.** Paths are under `src/`.

## Counts

| Group | What | Lines | Proposal |
| --- | --- | --- | --- |
| 1 | "race" meaning the whole series | ~31 | set |
| 2 | "Race to 5", a set's length | ~13 | keep |
| 3 | "rack" meaning one game | ~75 | game |
| 4 | "rack" meaning the balls or racking them | ~35 | keep |
| 5 | Places where the new words collide with old ones | 9 areas | decide |
| 6 | Addresses (`/races`, `/race/…`) | 4 routes, 11 links | decide |

No notification or email mentions a race or a rack, and no notification links to a race page.

## 1. "race" = the series → "set" (~31 lines)

- **My races page** (`Web/Components/Pages/Races/Index.razor`): title and heading "My races"; "No races yet. …"
- **The race screen** (`Races/Race.razor`):
  - "Race", "Loading race…", "Race not found", "Race over", "Race options"
  - "All my races" (twice)
  - "Delete race…" and "Yes, delete this race"
  - "This is the race as it stands now."
- **Start form on Play** (`Shared/StartRace.razor`):
  - heading "Play a race, an ahead set or straight pool"
  - the choice "A race"
  - "Start race"
  - "All my races"
  - "Races and handicaps"
  - "the race's menu", "sweat the race"
- **Play page** (`Matches/NewMatch.razor`): "a race or an ahead set at 8-ball, …"; the resume label "race".
- **Elsewhere:**
  - `Games/List.razor` "My races"
  - `Stats/Breaks.razor` "a game of 99 or a race"
  - `Settings/Delete.razor` "games, races and drills"
  - `Sweat/SweatRacePage.razor` "a friend's race"
  - `Services/SweatService.cs` "That race isn't on the table."
- **Guides** (`Web/GameGuides.cs`): "wins the race"; the guide "Races, ahead sets and handicaps"; "the race's menu"; "A race you stop…".

## 2. "Race to N": keep

`Web/Services/RaceText.cs` `Race()` builds "Race to 5", "Race 7–5" and "Race to 50 points". These are shown on My races,
the race screen, the sweat page, On the table and the Play page. The start form also has the labels "Race to",
"Your race" and "Their race". This is how players say a set's length.

## 3. "rack" = one game → "game" (~75 lines)

- **The race screen:**
  - "Rack 3"
  - "tom wins this rack"
  - "Stop here, keep the racks"
  - "of 5 · 2 racks"
  - "Who won rack 1?"
  - "…, and the rack"
- **My races:** the column "Racks"; "A run-out is a rack won in your first turn."
- **Start form:**
  - "every rack"
  - "decides a rack"
  - "who won each rack"
  - "Points a rack"
  - "about 7 racks"
- **Sweat page:** "· rack 3"; "Racks so far".
- **Text helpers:** "Ball in hand once a rack" (RaceText); "you won 4 of the racks" (BreakText).
- **Engine messages that reach the screen** (`Model/Play/*`): "The 9 ends the rack…"; "This rack is finished."; "Stop between racks…".
- **Guides:** about 31 lines, mostly "wins the rack" or "loses the rack", in every game's guide.

## 4. "rack" = the balls: keep (~35 lines)

Examples: "Rack again and break", "Rack your own", "re-rack", "Rack 15 balls with the 8 in the middle", "Full-rack
banks", "run the rack", and the drills' "Rack all fifteen".

## 5. Collisions to decide

1. **In 99, "game" is nine frames.** "My Games" is the 99 list, beside "My races". "Unfinished games" lists both kinds
   together.
2. **In 99, "match" is the series.** The /matches pages say "Race to" and "best of".
3. **"Set" is already the ahead format.** "A race / An ahead set" would become "A set / An ahead set", and an ahead
   set already shows "Set over".
4. **Straight pool is one long "game".** It already says "Game over", "Start game" and "Game to 100". Inside it, "rack"
   means the 15 balls.
5. **American Rotation's racks have no winner**, and "the game" there already means the whole session. "Game" for
   one rack would be wrong in it.
6. **"Games on the wire" and "Games ahead"** already use game = rack. These fit, and only one guide line needs
   changing.
7. **Drills** count attempts in racks ("4 of 10 racks", "Racks cleared"). "Game" reads oddly in a drill.
8. **99's own text calls a frame a "rack"**: "nine racks of nine balls" on About, Credits and the 99 guide.
9. **The guide address** `/how-to-play/races` and its title.

## 6. Addresses

`/races`, `/race/{id}`, `/sweat/race/{id}` and `/how-to-play/races`. They have 11 links in the app, and none come from
a notification. If they change, the old addresses should redirect, because players may have them bookmarked.

## Recommendation

- Series → **set** (group 1). Keep **"Race to 5"** (group 2).
- One game → **game** (group 3), except in American Rotation and straight pool, where "rack" stays.
- Keep 99's own words: **game, frame, match** (collisions 1 and 2).
- **Drills keep "rack"** (collision 7).
- 99's "nine racks" becomes **"nine frames"**, the word the rest of 99 uses (collision 8).
- **Move the addresses** to `/sets`, `/set/{id}`, `/sweat/set/{id}` and `/how-to-play/sets`, with permanent redirects
  from the old ones.
- **Leave code names** (`Rack`, `PlaySession`, `RaceText`, `Race.razor`) alone. They aren't seen, and renaming them
  touches stored data.
