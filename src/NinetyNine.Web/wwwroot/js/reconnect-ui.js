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
})();
