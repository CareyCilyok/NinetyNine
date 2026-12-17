# Communities: evaluation

2026-12-17. The owner's goal: "We need a public community for all competitive games."

Four independent reviews: the code, the experience of using it, what competitive players want, and privacy and
safety. "Confirmed" below means it was checked a second time, in the code or on the local copy.

## Recommendation

**Build one public community for every game played against another person.** All four reviews point that way; none
wants one per game. With three players, ten boards would be ten empty boards. Split it when one game drowns out the rest,
and by town before by game.

Do it in this order. Sizes are relative: S is a few files, M one vertical slice.

| Step | What | Size |
| --- | --- | --- |
| 1 | Fix what is broken (below) | Done |
| 2 | Create The Chalkboard on the site, with "Show results" on, as an ordinary community owned by the owner. No seeding | The owner |
| 3 | Point to it: a card on the home page for a player who is not in it, and a line after a finished race | Done |
| 4 | Show results in it, with the game and table size, for players who agreed | Done |

Step 2 is safe by hand: the live site's seed mode never creates, renames or repairs a community.

## What was broken

All of it is fixed since 2026-12-17 (DEF-038), except that the live Global still has its old description: its owner can
change that under Settings.

| # | Problem | Status |
| --- | --- | --- |
| 1 | "Browse public communities" is always empty until you search by the start of a name. A newcomer cannot find one | Confirmed |
| 2 | With an open poll on the page, posting a message fails with a server error. Other forms there share the fault | Confirmed, for messages |
| 3 | Polls never close, so results never show. After ten, a community can never have another, and any member can create them | Confirmed |
| 4 | The owner cannot remove anybody, or edit or delete a community: no page does it. A removed player could rejoin at once | Confirmed |
| 5 | "Communities" privacy means anybody who shares any community with you, even somebody you blocked. In an open community that is any stranger who pressed Join | Confirmed |
| 6 | Global says everybody is a member, shows 0 members, and offers Join. Nothing in the code treats it as special | Confirmed |
| 7 | An ignored invitation or ownership offer never expires on the live site, and blocks a new one | By reading |
| 8 | A private community's leaderboard shows to any signed-in player who has its id | Confirmed |

Scheduled account deletions also never ran. That is fixed separately (DEF-037).

## Already public, whatever the settings say

A player's results, recent games with the date and the pool hall, and the leaderboard are open to anybody on the internet,
signed in or not (confirmed). The privacy settings cover only email, phone, real name and picture. It is not caused by
communities, but showing more results makes it matter more.

## Rules for showing results

- Only finished games between two or more players with accounts, all of them members who agreed.
- Never practice, the ghost, drills, unfinished races, guests' names or handicap notes.
- Nothing from before a player joined. Blocked players do not see each other.
- Grouped by game and table size. No standings until there are 15 to 20 regulars.

## What it would be for

In the pool player's order: finding a game, then results of games that were played. Callouts, a calendar and standings are
worthless until there are more people. A short pinned rule covers the rest: no money amounts on the board, and needle the
game, not the person.

Players can only start a race with a friend today. Members who are not friends could not play each other from the
community without changing that.

## Decisions for the owner

1. **The name.** The Chalkboard (owner, 2026-12-17).
2. **Must profiles and the leaderboard need a sign-in?** Open. Recommended: yes for where and when somebody played.
   Nothing was changed. The About page says players decide who sees their scores, which is not so today.
3. **Results: opt in or opt out?** Built as opt in, with a switch on the community's page: the choice that shows nobody's
   results unasked.
