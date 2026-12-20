// Tells the server the browser's time zone, so dates and times show as the
// player's clock does (Services/PlayerClock.cs). A cookie, so the first render
// of every page already has it: nothing on the page is changed from here.
(function () {
    try {
        var zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
        if (!zone) return;
        var had = document.cookie.match(/(?:^|; )nn_tz=([^;]*)/);
        if (had && decodeURIComponent(had[1]) === zone) return;
        document.cookie = "nn_tz=" + encodeURIComponent(zone) + "; path=/; max-age=31536000; samesite=lax"
            + (location.protocol === "https:" ? "; secure" : "");
    } catch (e) { /* no Intl: the site's own zone is used */ }
})();
