// Show / hide for password fields. Same-origin file (the CSP blocks inline
// script). A button marked data-nn-toggle-password="<input id>" flips that
// input between type=password and type=text. Works on statically rendered
// forms with no Blazor circuit.
(function () {
    "use strict";

    document.addEventListener("click", function (event) {
        var button = event.target.closest("[data-nn-toggle-password]");
        if (!button) return;

        var input = document.getElementById(button.getAttribute("data-nn-toggle-password"));
        if (!input) return;

        var show = input.type === "password";
        input.type = show ? "text" : "password";
        button.setAttribute("aria-pressed", show ? "true" : "false");
        button.textContent = show ? "Hide" : "Show";
        input.focus();
    });
})();
