# Live video with a score footer: can NinetyNine do it?

Feasibility, 2027-01-01. Owner's question: can NinetyNine stream a game live by itself, with a score footer for the
game being played, and can a player send it to the streaming platforms people already use? Nothing is designed or
built. The backlog note "Live video while sweating a game" (`docs/plans/v2-roadmap.md`) covers the friends-only
half; this note adds the platforms and the footer.

## Short answers

1. **Natively: yes, but not on the hosting as it stands.**
   - Any phone or laptop browser can send its camera over WebRTC, and the Rail already knows the score as it
     changes.
   - What's missing is somewhere for the video to go. The Cloudflare tunnel carries web pages, not WebRTC video.
     The VM is a 2-core B2s shared with the site. Every viewer costs a copy of the stream in outgoing traffic.
   - It needs a media service: our own on the VM with its own public port, or Cloudflare's, which is the cheaper
     and simpler one here.
2. **Platforms: yes, in two very different ways.**
   - **Cheap, works today with every platform:** NinetyNine serves the score footer as a page. The player's
     own streaming app (OBS, or a phone app that takes web overlays) puts it on the video and sends it to YouTube,
     Twitch, Facebook or Kick.
   - **Expensive, one platform at a time:** the player links an account, and NinetyNine sends the video itself.
     Browsers can't speak RTMP, which every platform takes, so this needs a relay or a platform that accepts WebRTC.
     Twitch is reported to; YouTube is not.

## What stands in the way, whichever way it's done

- **One phone can't both keep score and film.** The scoring phone is in a hand, and locking it or leaving the page
  stops its camera. Filming needs a second device on a stand, signed in to the same game.
- **Consent.** Filming shows every shot, the room and bystanders, where scores show only finished frames and never
  the venue. Video is off by default, per game, and everyone playing must agree. The microphone is off, which also
  matters for the platforms: music playing in a bar gets streams muted or struck.
- **Wording.** The Sweat rules say never "live stream" on screen. For friends watching it stays Sweat, "on the
  rail". Sending to a public platform is a different thing, where "go live" or "stream" is the right word.

## The footer

- **Shown to friends on NinetyNine:** the viewer's page draws the footer over the video from the Rail, the same
  data the sweat pages use now. Nothing is burned into the video, so it costs nothing extra and stays sharp.
- **Shown on YouTube or Twitch:** their viewers don't run our page, so the footer must be in the pictures
  themselves. Either the streaming app adds our overlay page (option C), or the filming browser paints camera and
  footer onto a canvas and sends that. The canvas route costs battery and heat on a phone over a long set.
- **What it shows, per game:**
  - 99: frame and running total.
  - Sets: race and games won, or the lead in an ahead set.
  - Points games: points against the target.
  - Straight pool: score and current run.

  `RaceText` already writes most of these lines.

## Options

### C. A score footer page for the player's own streaming app

- NinetyNine serves a see-through page for one game or set, at an unguessable address the player can cancel. It
  shows only the footer and updates from the Rail.
- The player adds it as a browser source in OBS on a laptop, or as a web overlay in a phone app that supports one.
  I haven't checked which phone apps do. Prism Live Studio and Streamlabs are the usual suspects.
- **For:**
  - It works with every platform, with no accounts to link and no video through our servers.
  - It's small to build, and it's the usual way pool streams get a scoreboard.
- **Against:** the player needs a streaming app, and on a phone it's one more app.

### A. Friends watch on NinetyNine (Sweat with video)

- The filming device sends WebRTC; friends on the rail watch on the sweat page, with the footer drawn over it.
- **A1, our own media server on the VM.** This is Beacon's go2rtc approach. It needs a public UDP port beside the
  tunnel, a TURN relay for some mobile networks, and CPU on the 2-core VM. Azure charges for outgoing traffic
  beyond a small allowance, roughly $0.09 a GB (check the current rate). At about 1 GB per viewer-hour for 720p,
  that adds up.
- **A2, Cloudflare Realtime (its SFU and TURN) or Cloudflare Stream's WebRTC.** The video never touches the VM and
  there's no new port. Realtime is free for the first 1,000 GB a month across SFU and TURN, then $0.05 a GB.
  That's about a thousand viewer-hours a month free. Stream's WebRTC is billed per minute delivered, $1 per
  thousand.
- **For:** it's the feature as the backlog note describes it, and the footer is free.
- **Against:**
  - It needs real-phone tests first: delay, battery over a full set, cutting off one viewer.
  - The consent and stopping rules in the backlog note must be met.

### B. NinetyNine sends the stream to YouTube, Twitch, Facebook or Kick

- The filming browser paints camera and footer, and sends it on.
- **Twitch:** reported to accept WHIP (WebRTC) ingest, H.264 video with Opus audio. The browser could send straight
  to Twitch, with no video through our servers. The sources are third-party, so test it before relying on it.
- **YouTube, Facebook, Kick:** they take RTMP, which browsers can't send. It needs a relay that takes WebRTC in and
  sends RTMP out, re-encoding the audio at least.
  - Our own relay (MediaMTX or ffmpeg) costs CPU and the VM's upload.
  - Cloudflare Stream can't restream a WebRTC input to RTMP, per its docs.
- **Linking an account:**
  - **Twitch:** OAuth with the `channel:read:stream_key` scope fetches the key. It's a sensitive scope: the key lets
    anyone stream as that player, so fetch it when going live and never store it.
  - **YouTube:** the Data API needs Google sign-in with a YouTube scope, which means Google's app review. Google
    sign-in is deferred (TD-1). A channel's first live stream can take up to 24 hours to be enabled. YouTube's
    own phone app needs 1,000 subscribers to go live, though streaming from an encoder reportedly needs none.
  - **Any platform, simpler:** the player pastes a server address and stream key, kept encrypted. It still needs
    the relay for everything but Twitch.
- **For:** it needs no app besides NinetyNine.
- **Against:**
  - It's the largest build.
  - Each platform differs, and the keys are credentials to look after.
  - A phone compositing video for an hour runs hot.

## Who it is for (owner, 2027-01-01)

**Buddies only will be the overwhelming majority of use.** The basic case is one player with a good webcam on the
laptop they also score on, streaming to their friends. Public platforms are the smaller case. So option A (friends
watch on NinetyNine, next to the score) is the one that matters most after the footer, and its tests should use a
laptop webcam as well as a phone.

## Recommendation

1. **Build C first.** The footer page is small, works with every platform now, settles what the footer should show,
   and needs no media infrastructure or account linking.
2. **Then A2, if friends watching on the site is still wanted.** Use Cloudflare Realtime, after the throwaway
   real-phone test the backlog note asks for, and with its consent rules.
3. **B only if C turns out to be too much for players.** Start with Twitch, which may need no relay. Leave YouTube
   until Google sign-in (TD-1) is done anyway.

## Sources

- WHIP: [RFC 9725](https://www.rfc-editor.org/rfc/rfc9725)
- Twitch WHIP (third-party): [Dolby.io](https://dev.to/dolbyio/how-to-broadcast-a-webrtc-stream-to-twitch-7fa)
- Twitch stream key scope: [Twitch scopes](https://dev.twitch.tv/docs/authentication/scopes/)
- Cloudflare Stream WebRTC and its limits: [docs](https://developers.cloudflare.com/stream/webrtc/),
  [pricing](https://developers.cloudflare.com/stream/pricing/index.md),
  [WebRTC GA, 2026-10-15](https://developers.cloudflare.com/changelog/post/2026-10-15-stream-live-webrtc-ga/)
- Cloudflare Realtime pricing: [SFU](https://developers.cloudflare.com/realtime/sfu/pricing),
  [TURN FAQ](https://developers.cloudflare.com/realtime/turn/faq/)
- YouTube live: [getting started](https://support.google.com/youtube/answer/2474026),
  [mobile](https://support.google.com/youtube/answer/9228390),
  [encoder settings](https://support.google.com/youtube/answer/2853702)
