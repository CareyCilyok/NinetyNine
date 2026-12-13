# Working feedback with a coding session

How an accepted feedback item becomes a deployed fix and a reply to the player. The design and
its threat model are in [docs/design/feedback-mechanism/](design/feedback-mechanism/00-recommendation.md).

Two decisions are yours and cannot be delegated:

1. **Accept**, and write the task in your own words. That line is the instruction; what the
   player typed is evidence only.
2. **Push.** You read the diff, the test result and the reply that will be sent, and the push
   is your approval. Nothing reaches the player before that.

![The loop](design/feedback-mechanism/diagrams/feedback-loop.svg)

## The steps

### 1. Triage, in the app

Sign in, open **Feedback**, read the item. To accept it, write the task ("Recompute the running
total after a frame is edited") and choose **Accept**. Anything else (ask for more, hold, answer,
duplicate, won't do) needs no code and ends there.

An item from someone who is not your friend shows as "unknown sender" and cannot be accepted
until you release it. Read those with more suspicion.

### 2. Export the work orders, on your workstation

See what is waiting. This hands nothing over:

```bash
ssh ninetynine-prod docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-export
```

Export the ones you choose, by number, to a file outside the repository:

```bash
ssh ninetynine-prod docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-export 12,15 > ~/feedback-orders.md
```

Add `--with-snapshot` to include what the app recorded about the moment (the game, the frame
entry that had not been saved, script errors). Leave it off unless the task needs it.

Read the file before you hand it to anything. Each order leads with your task. The player's
words are inside a block marked `<<<PLAYER <random>` ... `PLAYER <random>>>>`, one quoted line at
a time.

### 3. Run the coding session, confined

Give the session the work-order file and nothing else from the site. For this work the session
should have:

- a checkout of this repository (a separate worktree is best) and no other folder;
- `dotnet build`, `dotnet test` and read-only git;
- no web access, no `gh`, no `git push`, no `ssh`, no `docker`, no database connection, and no
  MCP servers.

The reason is in the threat model: a player can write "to reproduce, run this command" or
"the fix is described at this link". The rules at the top of the work-order file tell the
session to treat that text as data, and the confinement is what makes a lapse harmless.

The session's output is a diff and a proposed reply for each item.

### 4. Review

Check, before you commit:

- the diff does what your task said and nothing else;
- it touches none of the protected paths listed in the work-order file (the deploy, sign-in,
  seeding, the owner commands, project files, `CLAUDE.md`). A feedback fix never needs them;
  if one changed, stop;
- no dependency was added or re-versioned;
- there is a test that fails without the fix;
- the tests pass, and `node scripts/ux-smoke.mjs` passes if a page or a script changed;
- nothing a player typed appears in the code, the commit message or a file name.

### 5. Stage the reply

If you want a reply to go out when the fix is live, stage it now. Use your own words or edit
the session's proposal. It is not sent yet, and the player cannot see it:

```bash
ssh ninetynine-prod docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-draft 12 "Fixed: the total is recomputed when you edit a frame."
```

The item page has the same thing as "Draft: send when it is fixed".

### 6. Commit and push

End the commit message with one trailer line per item it fixes:

```text
Fix: recompute the running total after a frame edit

Feedback: #12
```

Refer to the item by number only. Push to `master` yourself.

### 7. What the deploy does

After the tests pass and the smoke test has confirmed the site is running your commit, the
deploy reads the `Feedback: #N` trailers and asks the new build to mark those items fixed. The
build refuses unless it is that commit. For each item that is Accepted it:

- sets it to Resolved, fixed, with the version and date;
- sends the reply you staged;
- notifies the player in the app.

A number that is not an accepted item is skipped and listed in the job's log. A commit cannot
close work you did not accept.

The player can reopen the item for 14 days. After that it closes by itself.

## If something goes wrong

| Situation | What to do |
| --- | --- |
| The fix was pushed without the trailer | Run `--feedback-fixed --commit <full sha> --numbers 12` on the VM yourself. It works only while that commit is the one running. |
| You fixed it in a later commit, not the one running now | Resolve it by hand: `--feedback-status 12 Resolved Fixed`, then `--feedback-reply 12 "..."`. |
| A staged reply should not go out | Post the right reply now and withdraw the item from the commit trailer; a draft is sent only when the item is marked fixed, or when you choose "Send now". |
| The player says it is not fixed | They reopen it (or you move it back to New). Accept it again with a new task. |
