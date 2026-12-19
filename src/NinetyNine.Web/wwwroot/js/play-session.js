// Scoring-page helpers (Games/Play). Same-origin file: the app's CSP blocks
// inline script.
//
//   nnPlay.save / load / clear  — mirror the half-entered frame to
//       localStorage. The entry otherwise lives only in the Blazor circuit,
//       and a locked phone drops the circuit: without this, every ball tapped
//       since the last "Finish" was lost with it.
//   keyboard                    — 1-9, S, C, A, Enter drive the controls (B, on the edit screen's break bar)
//       marked data-nn-key, so a laptop beside the table needs no mouse.
//   wake lock                   — keeps the screen on while the scoring page is
//       visible. Needs a secure context (HTTPS or localhost); silently
//       unavailable otherwise.
(function () {
    "use strict";

    var PREFIX = "nn99:";

    window.nnPlay = {
        save: function (key, value) {
            try { localStorage.setItem(PREFIX + key, value); } catch (e) { /* private mode / quota */ }
        },
        load: function (key) {
            try { return localStorage.getItem(PREFIX + key); } catch (e) { return null; }
        },
        clear: function (key) {
            try { localStorage.removeItem(PREFIX + key); } catch (e) { /* ignore */ }
        }
    };

    function onPlayPage() {
        return document.querySelector("[data-nn-play]") !== null;
    }

    // ── Keyboard ────────────────────────────────────────────────────────────
    document.addEventListener("keydown", function (event) {
        if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey) return;
        if (!onPlayPage()) return;
        // A modal dialog is open (Flag a problem): keys belong to it, not the rack.
        if (document.querySelector("dialog[open]")) return;

        var target = event.target;
        var tag = target && target.tagName;
        if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || (target && target.isContentEditable)) return;

        var key = event.key.length === 1 ? event.key.toLowerCase() : event.key;

        if (key === "Enter") {
            // Let Enter activate whatever button or link has focus.
            if (tag === "BUTTON" || tag === "A" || tag === "SUMMARY") return;
            key = "enter";
        } else if (!/^[1-9bsca]$/.test(key)) {
            return;
        }

        var control = document.querySelector('[data-nn-play] [data-nn-key="' + key + '"]');
        if (!control || control.disabled) return;

        event.preventDefault();
        control.click();
    });

    // ── Wake lock ───────────────────────────────────────────────────────────
    var wakeLock = null;

    function releaseWakeLock() {
        if (wakeLock) {
            wakeLock.release().catch(function () { });
            wakeLock = null;
        }
    }

    function syncWakeLock() {
        if (!("wakeLock" in navigator)) return;

        if (document.visibilityState !== "visible" || !onPlayPage()) {
            releaseWakeLock();
            return;
        }
        if (wakeLock) return;

        navigator.wakeLock.request("screen").then(function (lock) {
            wakeLock = lock;
            lock.addEventListener("release", function () {
                if (wakeLock === lock) wakeLock = null;
            });
        }).catch(function () { /* denied or unsupported */ });
    }

    document.addEventListener("visibilitychange", syncWakeLock);
    // Blazor's enhanced navigation swaps pages without a load event.
    new MutationObserver(syncWakeLock).observe(document.documentElement, { childList: true, subtree: true });
    syncWakeLock();
})();
