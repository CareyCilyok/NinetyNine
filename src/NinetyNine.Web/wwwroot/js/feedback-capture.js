// The "Flag a problem" dialog (Components/Shared/FeedbackDialog.razor).
//
// Opens from any element with data-nn-feedback-open, on any page, and posts
// with fetch so the page underneath (a half-scored frame) is never left. It
// uses no Blazor circuit: flagging has to work when the connection is down.
//
// What it sends about where the player is: the page path (never the query
// string), the viewport size, and "Phone" or "Desktop". Nothing else.
(function () {
    "use strict";

    function dialog() { return document.getElementById("nn-feedback"); }
    function part(name) { var d = dialog(); return d && d.querySelector("[data-nn-feedback-" + name + "]"); }

    function show(el, visible) { if (el) el.hidden = !visible; }

    function fail(message) {
        var error = part("error");
        if (!error) return;
        error.textContent = message || "That didn't go through. Check your connection and try again.";
        show(error, true);
    }

    function open() {
        var d = dialog();
        if (!d || typeof d.showModal !== "function") { window.location.href = "/feedback"; return; }

        var form = part("form");
        form.elements.route.value = window.location.pathname;
        form.elements.viewport.value = window.innerWidth + "x" + window.innerHeight;
        form.elements.formFactor.value = window.innerWidth < 768 ? "Phone" : "Desktop";

        show(form, true);
        show(part("saved"), false);
        show(part("error"), false);
        part("words").elements.body.value = "";
        if (!d.open) d.showModal();
    }

    function close() { var d = dialog(); if (d && d.open) d.close(); }

    function post(form, submitter) {
        var data = new FormData(form);
        if (submitter && submitter.name) data.set(submitter.name, submitter.value);
        return fetch(form.getAttribute("action"), {
            method: "POST",
            body: new URLSearchParams(data),
            headers: { "X-NN-Fetch": "1" },
            credentials: "same-origin"
        }).then(function (response) {
            return response.json().catch(function () { return {}; }).then(function (body) {
                if (!response.ok) throw new Error(body.error || "");
                return body;
            });
        });
    }

    document.addEventListener("click", function (event) {
        var target = event.target instanceof Element ? event.target : null;
        if (!target) return;

        var opener = target.closest("[data-nn-feedback-open]");
        if (opener) {
            event.preventDefault();
            var menu = opener.closest("details");
            if (menu) menu.open = false;
            open();
            return;
        }

        if (target.closest("[data-nn-feedback-close]")) { close(); return; }

        // A click on the backdrop (the dialog element itself) closes it.
        if (target === dialog()) close();
    });

    document.addEventListener("submit", function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement)) return;

        if (form.hasAttribute("data-nn-feedback-form")) {
            event.preventDefault();
            show(part("error"), false);
            post(form, event.submitter).then(function (saved) {
                part("name").textContent = saved.name;
                part("words").setAttribute("action", "/api/feedback/" + saved.number + "/note");
                show(form, false);
                show(part("saved"), true);
                part("words").elements.body.focus();
            }).catch(function (error) { fail(error.message); });
            return;
        }

        if (form.hasAttribute("data-nn-feedback-words")) {
            event.preventDefault();
            show(part("error"), false);
            if (!form.elements.body.value.trim()) { close(); return; }
            post(form, null).then(close).catch(function (error) { fail(error.message); });
        }
    });
})();
