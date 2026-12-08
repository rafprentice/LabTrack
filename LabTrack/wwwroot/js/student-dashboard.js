// Student dashboard: keeps the "time left" countdowns ([data-countdown] = UTC deadline) up to date.
// Uses the server's clock (data-server-now) so a wrong clock on the student's device doesn't matter.
(function () {
    "use strict";

    var root = document.querySelector("[data-server-now]");
    var items = Array.prototype.slice.call(document.querySelectorAll("[data-countdown]"));
    if (!root || items.length === 0) return;

    var serverNow = Date.parse(root.getAttribute("data-server-now"));
    if (isNaN(serverNow)) return;
    var offset = serverNow - Date.now();

    // Same wording as BorrowTimeline.LateBy on the server: "45 min", "2 h", "2 h 5 min", "1 day 3 h".
    function span(ms) {
        var totalMinutes = Math.floor(ms / 60000);
        if (totalMinutes < 60) return Math.max(1, totalMinutes) + " min";
        var totalHours = Math.floor(totalMinutes / 60);
        if (totalHours < 24) {
            var m = totalMinutes % 60;
            return m === 0 ? totalHours + " h" : totalHours + " h " + m + " min";
        }
        var days = Math.floor(totalHours / 24);
        var hours = totalHours % 24;
        return days + (days === 1 ? " day" : " days") + (hours > 0 ? " " + hours + " h" : "");
    }

    function tick() {
        var now = Date.now() + offset;
        items.forEach(function (el) {
            var due = Date.parse(el.getAttribute("data-countdown"));
            if (isNaN(due)) return;
            var left = due - now;
            el.textContent = left <= 0 ? "Due now" : span(left) + " left";
        });
    }

    tick();
    window.setInterval(tick, 15000);
})();
