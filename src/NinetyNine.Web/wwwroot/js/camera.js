// The browser half of a player's camera and of friends watching it. Video goes from here to Cloudflare and from
// there to each friend; the server only brokers who may connect (Camera/CameraService.cs). The microphone only when
// the player's Sound switch is on.

let sender = null;              // { pc, stream, video, helper }
const watching = new Map();     // key -> { pc, video, helper }

const quality = { width: { ideal: 1280 }, height: { ideal: 720 }, frameRate: { ideal: 30 } };

function report(helper, state) {
  helper?.invokeMethodAsync("Changed", state).catch(() => { /* the page has gone */ });
}

// A phone stands on a tripod with its back to the table and its screen to the player: the rear camera, until they
// pick another. A laptop's cameras don't say which way they face.
const phone = () => matchMedia("(pointer: coarse)").matches;

async function open(deviceId) {
  const which = deviceId ? { deviceId: { exact: deviceId } } : phone() ? { facingMode: { ideal: "environment" } } : {};
  return navigator.mediaDevices.getUserMedia({ video: { ...quality, ...which }, audio: false });
}

function show(video, stream) {
  if (!video) return;
  video.muted = true;
  video.srcObject = stream;
  video.play().catch(() => { });
}

/** Opens the camera (and the microphone, with sound) and makes an offer. Returns { sdp, mid, soundMid, ... }. */
export async function offer(video, iceServers, deviceId, helper, sound) {
  stop();
  // The camera used last time, unless it's been unplugged: then the default one.
  const remembered = deviceId ?? recall(CAMERA);
  let stream, fellBack = false;
  try {
    stream = await open(remembered);
  } catch (e) {
    if (remembered && (e?.name === "OverconstrainedError" || e?.name === "NotFoundError")) {
      // Some phones give their cameras new ids each visit; the rear one is right there, and not worth a remark.
      try { stream = await open(null); fellBack = !phone(); } catch (e2) { e = e2; }
    }
    if (!stream) throw new Error(e?.name === "NotAllowedError" ? "blocked" : e?.name === "NotFoundError" ? "none" : "failed");
  }
  const pc = new RTCPeerConnection({ iceServers, bundlePolicy: "max-bundle" });
  const track = stream.getVideoTracks()[0];
  track.addEventListener("ended", () => report(helper, "ended"));
  const transceiver = pc.addTransceiver(track, { direction: "sendonly" });
  // The room's sound, if the player wants it. Refused or missing, the picture still goes.
  let soundTransceiver = null, soundFailed = false;
  if (sound) {
    try {
      const mic = await navigator.mediaDevices.getUserMedia({ audio: true, video: false });
      const heard = mic.getAudioTracks()[0];
      stream.addTrack(heard);
      soundTransceiver = pc.addTransceiver(heard, { direction: "sendonly" });
    } catch { soundFailed = true; }
  }
  pc.addEventListener("connectionstatechange", () => report(helper, pc.connectionState));
  await pc.setLocalDescription(await pc.createOffer());
  show(video, stream);
  sender = { pc, stream, video, helper };
  return { sdp: pc.localDescription.sdp, mid: transceiver.mid, soundMid: soundTransceiver?.mid ?? null, fellBack, soundFailed };
}

/** Cloudflare's answer to the offer. */
export async function accept(sdp) {
  if (sender) await sender.pc.setRemoteDescription({ type: "answer", sdp });
}

/** The cameras this browser can use, once it has been allowed one. */
export async function cameras() {
  const devices = await navigator.mediaDevices.enumerateDevices();
  const current = sender?.stream.getVideoTracks()[0]?.getSettings().deviceId ?? "";
  return devices.filter((d) => d.kind === "videoinput")
    .map((d, i) => ({ id: d.deviceId, label: d.label || `Camera ${i + 1}`, current: d.deviceId === current }));
}

/** Changes camera without anyone watching having to reconnect. */
export async function use(deviceId) {
  if (!sender) return;
  const before = sender.stream.getVideoTracks()[0]?.getSettings().deviceId;
  let stream, failed = null;
  try {
    stream = await open(deviceId);
  } catch (e) {
    // Many phones open only one camera at a time: let go of this one, and take it back if the other won't start.
    sender.stream.getVideoTracks().forEach((t) => t.stop());
    try { stream = await open(deviceId); } catch { failed = e; stream = await open(before); }
  }
  const track = stream.getVideoTracks()[0];
  track.addEventListener("ended", () => report(sender?.helper, "ended"));
  await sender.pc.getSenders().find((s) => s.track?.kind === "video" || s.track === null)?.replaceTrack(track);
  // Keep the microphone; swap only the picture.
  sender.stream.getVideoTracks().forEach((t) => { t.stop(); sender.stream.removeTrack(t); });
  sender.stream.addTrack(track);
  stream.getAudioTracks().forEach((t) => t.stop());
  show(sender.video, stream);
  if (failed) throw failed;
  remember(CAMERA, deviceId);
}

export function stop() {
  if (!sender) return;
  sender.stream.getTracks().forEach((t) => t.stop());
  sender.pc.close();
  if (sender.video) sender.video.srcObject = null;
  sender = null;
}

/** A friend watching: answers Cloudflare's offer and plays what arrives. Returns the answer. */
export async function watch(key, video, iceServers, offerSdp, helper) {
  leave(key);
  const pc = new RTCPeerConnection({ iceServers, bundlePolicy: "max-bundle" });
  // Picture and sound arrive as separate tracks: one stream for the video element, muted until the viewer says.
  const incoming = new MediaStream();
  pc.addEventListener("track", (e) => { incoming.addTrack(e.track); show(video, incoming); });
  pc.addEventListener("connectionstatechange", () => report(helper, pc.connectionState));
  await pc.setRemoteDescription({ type: "offer", sdp: offerSdp });
  await pc.setLocalDescription(await pc.createAnswer());
  watching.set(key, { pc, video, helper });
  return pc.localDescription.sdp;
}

/** The viewer's choice, with a tap: browsers play sound only after one. */
export function hear(key, on) {
  const w = watching.get(key);
  if (!w?.video) return false;
  w.video.muted = !on;
  w.video.play().catch(() => { });
  return !w.video.muted;
}

export function leave(key) {
  const w = watching.get(key);
  if (!w) return;
  w.pc.close();
  if (w.video) w.video.srcObject = null;
  watching.delete(key);
}

const CAMERA = "nn-camera-device";

/** A viewer's or player's own settings, kept in this browser only. */
export function recall(key) {
  try { return localStorage.getItem(key); } catch { return null; }
}

export function remember(key, value) {
  try { localStorage.setItem(key, value); } catch { /* private browsing */ }
}
