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

    // The overlay covers the page, so it has to behave like a dialog: the page
    // behind it goes inert and focus moves to the overlay's button. Without
    // this, focus stayed on a control hidden behind the scrim and a keyboard
    // user needed 21 Tabs to reach "Try again".
    function manageDialog(modal) {
        var shell = document.querySelector(".nn-layout");
        var wasShown = false;
        var restoreTo = null;

        function sync() {
            var shown = modal.classList.contains("components-reconnect-show") ||
                        modal.classList.contains("components-reconnect-failed") ||
                        modal.classList.contains("components-reconnect-rejected");

            if (shown && !wasShown) {
                restoreTo = document.activeElement;
                modal.setAttribute("role", "alertdialog");
                modal.setAttribute("aria-modal", "true");
                modal.setAttribute("aria-label", "Connection");
                modal.setAttribute("tabindex", "-1");
                if (shell) shell.setAttribute("inert", "");
            } else if (!shown && wasShown) {
                if (shell) shell.removeAttribute("inert");
                if (restoreTo && document.contains(restoreTo) && restoreTo.focus) restoreTo.focus();
                restoreTo = null;
            }

            if (shown) {
                // Focus the visible button if this state has one, else the panel.
                var button = Array.prototype.filter.call(
                    modal.querySelectorAll("[data-nn-reconnect-action]"),
                    function (b) { return b.offsetParent !== null; })[0];
                (button || modal).focus();
            }
            wasShown = shown;
        }

        new MutationObserver(sync).observe(modal, { attributes: true, attributeFilter: ["class"] });
        sync();
    }

    function init() {
        var modal = document.getElementById("components-reconnect-modal");
        if (modal) { watchModal(modal); manageDialog(modal); }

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
