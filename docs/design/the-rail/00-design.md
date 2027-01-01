# The Rail: talking while a game is sweated

Status: **decided 2027-01-01.** The owner took every recommendation below. Built: the page, the talk, the players'
panel, asking to join and removing guests. **Except §2:** the owner chose a plain **Sound on/off** switch with the
camera instead of push to talk (the players "aren't going to want to deal with a push to talk"). Push to talk may come
later as an extra for when sound is off. The mockup still shows the Hold to talk button.

## What it is

**The Rail** is a live chat on a game being sweated. The people on the rail talk to each other, and the players in the
box can answer, by voice. It sits beside the camera and the score on the sweat page.

Pool-room words throughout: the people watching are **on the rail**, the players are **in the box**. Never "chat
room", "spectators", "viewers" or "stream".

## Mockup

**Sweat** takes you to The Rail: the live score, the camera and the chat on one page. A: a friend on a laptop. B: a
phone. C: what a player in the box sees while scoring.

![The Rail: laptop, phone, and the player's scoring screen](the-rail-mockup.svg)

Source: `the-rail-mockup.drawio`. Regenerate with
`drawio -x -f svg -b 20 -o the-rail-mockup.svg the-rail-mockup.drawio`.

## Decided (owner, 2027-01-01)

1. **Who gets on the rail:** a friend of anybody playing, who then sees the whole game with everyone named. A player's
   "friends can sweat" switch covers that player's own friends only. Blocks don't enter into it. *(Built and live.)*
2. **Everyone is named.** The players and everyone on the rail see who is on it: screen name and picture. *(Built and
   live.)*
3. **Somebody who is nobody's friend asks to join** instead of being turned away.
4. **The players are in the box, not on the rail.** Anything for a player during play goes to their notifications, if
   anywhere. Never a pop-up over the scoring screen.
5. **The players answer by voice.** The people on the rail type.
6. **It is called The Rail.**

## Proposals, one decision each

### 1. What the players see of The Rail while they play

The scoring screen must stay usable with a cue in hand: nothing moves, nothing pops up.

- **A. Nothing at the table (recommended to start).** The players see the names on the rail, as now, and read The
  Rail when they choose, in a panel they open themselves from the top bar. It opens over the rack, closes with one
  tap, and never opens by itself. New messages show as a quiet count on the button only.
- B. The last message or two in a strip under the score strip. Easy to glance at, but it moves every time somebody
  types, which is what "no pop-ups" rules out.
- C. Nothing at all on the scoring screen. The players read The Rail afterwards, if at all.

### 2. How the players talk

Player audio rides on the same Cloudflare connection as the camera (one more track). It needs the microphone, which
the camera feature forbids today by design.

- **A. Push to talk (recommended).** A **Talk** button on the scoring screen, held or toggled. The microphone is off
  otherwise. This keeps the room's music off the stream (bar music gets streams muted or struck elsewhere), and keeps
  table talk with the opponent private unless a player chooses to speak.
- B. Open microphone while the camera is on. Simplest to use, and the rail hears the room: the music, the opponent,
  anyone nearby.
- C. Voice without the camera. Allow talking even when no camera is on (audio only).

Whichever: **each player's voice is their own choice**. The opponent is never heard because the other player turned a
microphone on, unless option B is chosen and they're in range of it.

### 3. Can the people on the rail talk, or only type?

- **A. Type only (recommended).** Voices from the rail would come out of the laptop at the table, which the players
  didn't ask for, and which the room hears too.
- B. Voice for the rail as well, off at the table unless a player turns it on.

### 4. Asking to join

How somebody who isn't a friend of anyone playing gets in.

- Where they ask: the only way to reach a game is its address, shared by somebody (or, later, a community's page).
  Opening it shows "Ask to join the rail" in place of "Not on the table".
- **Who lets them in (recommended): any one player**, from the notification, for **this game or set only**. Tomorrow's
  game needs asking again.
- **While the game is on, the request waits in notifications** (decided 4), with a count on the menu as other
  notifications have. It is not shown at the table.
- A request answered "no", or not answered before the game ends, just lapses. The person asking isn't told which.
- Limits: one request per game per person, and 10 requests an hour per person, to stop a stranger spamming players.

### 5. Removing somebody from the rail

- **Recommended: any player can remove anybody who came in by asking.** A friend who came in through a player stays
  their friend's business: removing them would mean unfriending, which is already possible.
- Alternative: any player can remove anybody from the rail of their own game, friend or not, for that game.

### 6. Messages

- **Plain text only**, cleaned the same way as the community boards. No links shown as links, no pictures, no markup.
- **20 messages an hour per person**, as on the boards.
- The author can delete their own message. Any player can delete any message on their game's rail.
- **Kept how long (recommended): until 24 hours after the game ends, then deleted.** They are talk, not part of the
  game's record, and a finished game's page doesn't show them. Alternative: kept with the game for good, shown on its
  card.
- Deleting an account deletes its messages.
- **Blocks:** sweating ignores them (decided 1). In The Rail's messages, **recommended: still hide messages both ways
  between two people who have blocked each other**, as the community boards do. Being on the same rail is allowed;
  seeing each other's words is not.

### 7. Notifications

- A request to join: yes, to the players (decision 4).
- Messages on The Rail: **no notification** for anybody, players included. Reading happens on the page.

## How it would be built (for when it's decided)

- `rail_messages` collection: game or set id, author, text, when; a TTL index for the retention chosen in 6.
- `IRailChatService`: post, delete, list, with the sweat rules (`ISweatService`) deciding who may read and write, and
  the join requests beside it (`rail_requests`).
- The `Rail` (in-process) already says when something changes; new messages use it, as scores do.
- The sweat page gets The Rail under the camera. The scoring screen gets the panel (1A) and the Talk button (2A).
- Voice: `camera.js` adds an audio track only while Talk is held; `Permissions-Policy` changes from `microphone=()`
  to `microphone=(self)`. The browser asks the player once.
- Tests in the usual places; the browser smoke test gets a second sweater and a stranger asking to join.

## Open questions in one list

1. What players see at the table: A, B or C?
2. How players talk: push to talk, open microphone, or voice without the camera too?
3. Can the rail talk, or only type?
4. Asking to join: any one player, for this game only?
5. Removing people: those who asked only, or anybody?
6. How long messages are kept, and whether blocks still hide messages.
