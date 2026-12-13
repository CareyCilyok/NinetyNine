// Click handling for the reconnect overlay in App.razor.
//
// The buttons used to carry inline onclick="..." attributes. The app's
// Content-Security-Policy (Program.cs) is default-src 'self' with no
// script-src, so the browser blocks every inline handler: "Try again" and
// "Reload" rendered fine and did nothing. Handlers live here instead, in a
// same-origin file the policy allows.
//
// One delegated listener on document, so it works however and whenever the
// overlay's markup appears.
(function () {
    "use strict";

    document.addEventListener("click", function (event) {
        var button = event.target.closest("[data-nn-reconnect-action]");
        if (!button) {
            return;
        }

        var action = button.getAttribute("data-nn-reconnect-action");

        if (action === "retry" && window.Blazor && typeof window.Blazor.reconnect === "function") {
            // Resolves false when the server has already discarded the
            // circuit; a reload is the only way back from there.
            Promise.resolve(window.Blazor.reconnect())
                .then(function (reconnected) {
                    if (reconnected === false) {
                        location.reload();
                    }
                })
                .catch(function () {
                    location.reload();
                });
            return;
        }

        // "reload", or "retry" without a Blazor runtime to ask.
        location.reload();
    });

    // "Session expired" (the server discarded the circuit) has exactly one way
    // forward, a reload. Do it instead of asking: on a phone this is what the
    // player meets after every lock, and the scoring page restores its
    // half-entered frame from localStorage. One attempt per page load, so a
    // server that is really down does not cause a reload loop.
    var RELOAD_FLAG = "nn-reconnect-reloaded";

    function watchModal(modal) {
        new MutationObserver(function () {
            if (!modal.classList.contains("components-reconnect-rejected")) return;
            try {
                if (sessionStorage.getItem(RELOAD_FLAG)) return;
                sessionStorage.setItem(RELOAD_FLAG, "1");
            } catch (e) { /* no storage: still reload once per script run */ }
            location.reload();
        }).observe(modal, { attributes: true, attributeFilter: ["class"] });
    }

    function init() {
        var modal = document.getElementById("components-reconnect-modal");
        if (modal) watchModal(modal);

        // A page that loaded and stayed connected clears the flag, so the next
        // expiry can reload again.
        setTimeout(function () {
            try {
                if (!modal || !modal.classList.contains("components-reconnect-show")) {
                    sessionStorage.removeItem(RELOAD_FLAG);
                }
            } catch (e) { /* ignore */ }
        }, 10000);

        // Coming back to the tab with the "Connection lost" state showing:
        // try again straight away instead of waiting for a tap.
        document.addEventListener("visibilitychange", function () {
            if (document.visibilityState !== "visible" || !modal) return;
            if (modal.classList.contains("components-reconnect-failed") &&
                window.Blazor && typeof window.Blazor.reconnect === "function") {
                window.Blazor.reconnect();
            }
        });
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();
