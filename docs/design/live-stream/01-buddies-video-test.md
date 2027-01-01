# Buddies-only video: the test before anything is built

Plan, 2027-01-01. Before any screens, a throwaway test proves the parts most likely to fail. The feature is friends
watching a player's camera on NinetyNine, next to the score (option A2 in `00-feasibility.md`). The owner expects this
buddies-only case to be most of the use. The rules it must meet later are in the backlog note "Live video while
sweating a game" (`docs/plans/v2-roadmap.md`).

## What the test must answer

| # | Question | Pass, decided now |
| --- | --- | --- |
| 1 | Does the video reach a friend on another network, including a phone on mobile data? | Connects on at least 19 of 20 tries, across all the scenarios below |
| 2 | How far behind is it? | Under 2 seconds, most of the time |
| 3 | Can you follow the game? | From a camera on a stand, a friend can follow the cue ball and see which ball drops |
| 4 | What does it cost? | GB per viewer-hour measured; at most about 1 GB at 720p |
| 5 | Can one friend be cut off while the others keep watching? | Their video stops within 5 seconds; nobody else notices |
| 6 | Does the camera stop when it should? | Leaving the page, closing the laptop or losing the network ends it within 10 seconds, and friends see that it stopped |
| 7 | Does it last a whole set? | 90 minutes without a manual reconnect |
| 8 | What does it take from a phone? | Battery per hour, and mobile data sent per hour, written down |

## How the test is put together

- **A throwaway harness, not NinetyNine.** One web page and a small server in `spikes/buddies-video/`, on a local
  branch that is never merged. A push to master deploys, and the dev stack signs anybody in with mock accounts, so
  neither should face the internet. The harness has no sign-in, only a random room code in its address.
- **Media through Cloudflare Realtime.** Its SFU takes the camera and hands it to each friend, and its TURN relay gets
  through the mobile networks that block direct connections. The video goes browser to Cloudflare to browser. The
  harness server only hands over the connection details, and it holds the Cloudflare keys, so no browser ever sees them.
- **A temporary public address.** While a test runs, a Cloudflare "quick tunnel" gives the harness a random
  `trycloudflare.com` address that friends open. It needs no account and dies when it's stopped.
- **Measurements built in.** Each page records the browser's own WebRTC statistics every few seconds: resolution,
  frames a second, bitrate, lost packets, how it connected (direct or through the relay) and bytes sent or received.
  At the end it downloads them as a file.
- **Timing the delay.** The sending page shows a large running clock beside the camera. A friend's screenshot shows
  both the clock as sent and their own clock, and the difference is the delay. Check both clocks against the same
  time source first.
- **Cutting off a friend.** A button on the sending page closes that friend's connection at Cloudflare. That is the
  same server-side stop the real feature needs.

## Scenarios

Run them at home, with people who agreed to be on camera, not in a pool room with strangers in shot. Microphones off.

1. **Laptop webcam on home Wi-Fi to a friend's laptop** on another broadband line. This is the basic case.
2. **The same, to a friend's phone on mobile data.**
3. **Three friends at once.** Cut one off, and check the other two carry on.
4. **Stops.** Close the tab, close the laptop lid, pull the network. Time how long friends take to see that it stopped.
5. **A phone sending**, on a stand, on mobile data: battery and data over 60 minutes.
6. **A full set, 90 minutes**, laptop to two friends. Stability, total data, Cloudflare's usage figure.

Record each run: time, networks, devices, the pass or fail against the table, and the statistics file.

## Who does what

**The owner:**
1. **In the Cloudflare dashboard** (the account the site's tunnel already uses): create a **Realtime SFU app**, which
   gives an app ID and an app token, and a **TURN key**, which gives a key ID and an API token. These are credentials:
   keep them in a password manager, not in chat or in the repo.
2. **Before each test run**, put them in environment variables in your own terminal
   (`CF_REALTIME_APP_ID`, `CF_REALTIME_APP_TOKEN`, `CF_TURN_KEY_ID`, `CF_TURN_API_TOKEN`) and start the harness. The
   harness reads them from there and never writes them down.
3. **Line up one or two friends**, one with a phone on mobile data, for an evening or two.

**Claude:**
1. Check the current Cloudflare Realtime and TURN API docs, then build the harness and its statistics logging.
2. Run scenario 1 on this machine against itself first, to shake out the harness before friends give their time.
3. Write the results up as `02-buddies-video-results.md`, with a go or no-go, the viewer limit to set, and the cost.

## Cost of the test itself

Cloudflare Realtime is free for the first 1,000 GB a month, then $0.05 a GB. The whole plan uses perhaps 10 to 20 GB.
The quick tunnel is free.

## What the results decide

- **Go:** design the screens, the friends rules and the consent from the backlog note, and build it into Sweat.
- **Go with limits:** the same, with a cap on friends watching, or video only from a laptop.
- **No-go:** a self-hosted media server (Beacon's go2rtc, on the VM with its own port) is the fallback to test. If that
  fails too, leave video to the footer and the player's own streaming app.
