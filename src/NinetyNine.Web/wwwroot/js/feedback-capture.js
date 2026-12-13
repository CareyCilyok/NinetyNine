// The "Flag a problem" dialog (Components/Shared/FeedbackDialog.razor).
//
// Opens from any element with data-nn-feedback-open, on any page, and posts
// with fetch so the page underneath (a half-scored frame) is never left. It
// uses no Blazor circuit: flagging has to work when the connection is down.
//
// What it sends about the moment, and nothing else:
//   - the page path (never the query string), viewport size, Phone or Desktop;
//   - on a scoring screen, the frame entry that has not been saved yet, read
//     (never written) from the copy play-session.js keeps in localStorage;
//   - whether the live connection is up;
//   - the last few script errors this page raised.
// The server decides what to keep (FeedbackService).
(function () {
    "use strict";

    var MAX_ERRORS = 10;
    var errors = [];

    function remember(message) {
        if (!message) return;
        errors.push(String(message).slice(0, 300));
        if (errors.length > MAX_ERRORS) errors.shift();
    }

    window.addEventListener("error", function (event) {
        remember(event.message + (event.filename ? " (" + event.filename.split("/").pop() + ":" + event.lineno + ")" : ""));
    });
    window.addEventListener("unhandledrejection", function (event) {
        remember("unhandled rejection: " + (event.reason && event.reason.message ? event.reason.message : event.reason));
    });

    function dialog() { return document.getElementById("nn-feedback"); }
    function part(name) { var d = dialog(); return d && d.querySelector("[data-nn-feedback-" + name + "]"); }

    function show(el, visible) { if (el) el.hidden = !visible; }

    function fail(message) {
        var error = part("error");
        if (!error) return;
        error.textContent = message || "That didn't go through. Check your connection and try again.";
        show(error, true);
    }

    function circuitState() {
        var modal = document.getElementById("components-reconnect-modal");
        if (modal) {
            if (modal.classList.contains("components-reconnect-rejected")) return "Rejected";
            if (modal.classList.contains("components-reconnect-failed")) return "Failed";
            if (modal.classList.contains("components-reconnect-show")) return "Reconnecting";
        }
        return window.Blazor ? "Connected" : "Unknown";
    }

    function unsavedEntry() {
        var play = document.querySelector("[data-nn-play][data-nn-play-key]");
        if (!play || !window.nnPlay) return "";
        return window.nnPlay.load(play.getAttribute("data-nn-play-key")) || "";
    }

    function open() {
        var d = dialog();
        if (!d || typeof d.showModal !== "function") { window.location.href = "/feedback"; return; }

        var form = part("form");
        form.elements.route.value = window.location.pathname;
        form.elements.viewport.value = window.innerWidth + "x" + window.innerHeight;
        form.elements.formFactor.value = window.innerWidth < 768 ? "Phone" : "Desktop";
        form.elements.entry.value = unsavedEntry();
        // Tell the player what the flag will be attached to: the page they are on.
        var about = part("about");
        if (about) about.textContent = (document.title || "this page").split(/ [\u2014\u2013-] /)[0];
        form.elements.circuit.value = circuitState();

        show(form, true);
        show(part("saved"), false);
        show(part("error"), false);
        part("words").reset();
        if (!d.open) d.showModal();
    }

    function close() { var d = dialog(); if (d && d.open) d.close(); }

    function send(url, body) {
        return fetch(url, {
            method: "POST",
            body: body,
            headers: { "X-NN-Fetch": "1" },
            credentials: "same-origin"
        }).then(function (response) {
            return response.json().catch(function () { return {}; }).then(function (json) {
                if (!response.ok) throw new Error(json.error || "");
                return json;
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

            var data = new URLSearchParams(new FormData(form));
            if (event.submitter && event.submitter.name) data.set(event.submitter.name, event.submitter.value);
            errors.forEach(function (e) { data.append("clientError", e); });

            send(form.getAttribute("action"), data).then(function (saved) {
                part("name").textContent = saved.name;
                part("words").setAttribute("data-nn-feedback-number", saved.number);
                show(form, false);
                show(part("saved"), true);
                part("words").elements.body.focus();
            }).catch(function (error) { fail(error.message); });
            return;
        }

        if (form.hasAttribute("data-nn-feedback-words")) {
            event.preventDefault();
            show(part("error"), false);

            var base = "/api/feedback/" + form.getAttribute("data-nn-feedback-number");
            var token = form.elements.__RequestVerificationToken.value;
            var words = form.elements.body.value.trim();
            var file = form.elements.file.files[0];
            var steps = Promise.resolve();

            if (words) {
                steps = steps.then(function () {
                    return send(base + "/note", new URLSearchParams({ __RequestVerificationToken: token, body: words }));
                }).then(function () { form.elements.body.value = ""; });
            }
            if (file) {
                steps = steps.then(function () {
                    var upload = new FormData();
                    upload.append("__RequestVerificationToken", token);
                    upload.append("file", file);
                    return send(base + "/attachment", upload);
                });
            }

            steps.then(close).catch(function (error) { fail(error.message); });
        }
    });
})();
