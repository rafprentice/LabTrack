// LabTrack: live refresh. Every 15 seconds (while the tab is visible) asks the server for a small "stamp"
// that changes when something on this page changes (a request approved, picked up, returned, a new
// notification...). When it changes, the page reloads, unless the user is typing or has something open;
// then a small "Something changed. Refresh" bar appears instead.
(function () {
    "use strict";

    var marker = document.querySelector("[data-live]");
    if (!marker) return;
    var url = marker.getAttribute("data-live-url");
    var stamp = marker.getAttribute("data-live-stamp");
    var toast = document.querySelector("[data-live-toast]");
    var every = 15000;
    var stopped = false;

    function busy() {
        var el = document.activeElement;
        if (el && /^(INPUT|TEXTAREA|SELECT)$/.test(el.tagName) && el.type !== "submit" && el.type !== "button") return true;
        return !!document.querySelector("details[open], dialog[open], [data-bell-panel]:not(.hidden)");
    }

    function changed() {
        if (busy()) {
            if (toast) toast.hidden = false;
            stopped = true; // one notice is enough
            return;
        }
        window.location.reload();
    }

    function check() {
        if (stopped || document.visibilityState !== "visible") return;
        fetch(url, { headers: { "Accept": "application/json" }, cache: "no-store", credentials: "same-origin" })
            .then(function (r) { return r.ok ? r.json() : null; })
            .then(function (data) {
                if (data && data.stamp && data.stamp !== stamp) changed();
            })
            .catch(function () { /* offline or signed out: try again later */ });
    }

    if (toast) {
        toast.querySelector("[data-live-reload]").addEventListener("click", function () { window.location.reload(); });
    }
    window.setInterval(check, every);
    document.addEventListener("visibilitychange", function () { if (document.visibilityState === "visible") check(); });
})();
