// The browser half of a player's camera and of friends watching it. Video goes from here to Cloudflare and from
// there to each friend; the server only brokers who may connect (Camera/CameraService.cs). No microphone, ever.

let sender = null;              // { pc, stream, video, helper }
const watching = new Map();     // key -> { pc, video, helper }

const quality = { width: { ideal: 1280 }, height: { ideal: 720 }, frameRate: { ideal: 30 } };

function report(helper, state) {
  helper?.invokeMethodAsync("Changed", state).catch(() => { /* the page has gone */ });
}

async function open(deviceId) {
  return navigator.mediaDevices.getUserMedia({
    video: deviceId ? { ...quality, deviceId: { exact: deviceId } } : quality,
    audio: false,
  });
}

function show(video, stream) {
  if (!video) return;
  video.muted = true;
  video.srcObject = stream;
  video.play().catch(() => { });
}

/** Opens the camera and makes an offer for one video track. Returns { sdp, mid }. */
export async function offer(video, iceServers, deviceId, helper) {
  stop();
  // The camera used last time, unless it's been unplugged: then the default one.
  const remembered = deviceId ?? recall(CAMERA);
  let stream, fellBack = false;
  try {
    stream = await open(remembered);
  } catch (e) {
    if (remembered && (e?.name === "OverconstrainedError" || e?.name === "NotFoundError")) {
      try { stream = await open(null); fellBack = true; } catch (e2) { e = e2; }
    }
    if (!stream) throw new Error(e?.name === "NotAllowedError" ? "blocked" : e?.name === "NotFoundError" ? "none" : "failed");
  }
  const pc = new RTCPeerConnection({ iceServers, bundlePolicy: "max-bundle" });
  const track = stream.getVideoTracks()[0];
  track.addEventListener("ended", () => report(helper, "ended"));
  const transceiver = pc.addTransceiver(track, { direction: "sendonly" });
  pc.addEventListener("connectionstatechange", () => report(helper, pc.connectionState));
  await pc.setLocalDescription(await pc.createOffer());
  show(video, stream);
  sender = { pc, stream, video, helper };
  return { sdp: pc.localDescription.sdp, mid: transceiver.mid, fellBack };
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
  const stream = await open(deviceId);
  const track = stream.getVideoTracks()[0];
  track.addEventListener("ended", () => report(sender?.helper, "ended"));
  await sender.pc.getSenders()[0].replaceTrack(track);
  sender.stream.getTracks().forEach((t) => t.stop());
  sender.stream = stream;
  show(sender.video, stream);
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
  pc.addEventListener("track", (e) => show(video, e.streams[0] ?? new MediaStream([e.track])));
  pc.addEventListener("connectionstatechange", () => report(helper, pc.connectionState));
  await pc.setRemoteDescription({ type: "offer", sdp: offerSdp });
  await pc.setLocalDescription(await pc.createAnswer());
  watching.set(key, { pc, video, helper });
  return pc.localDescription.sdp;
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
