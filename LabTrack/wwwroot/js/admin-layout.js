// LabTrack admin layout: open/close the sidebar on phones and tablets.
(function () {
    "use strict";

    var sidebar = document.getElementById("sidebar");
    var overlay = document.getElementById("sidebar-overlay");
    if (!sidebar || !overlay) return;

    function open() {
        sidebar.classList.remove("-translate-x-full");
        overlay.classList.remove("hidden");
    }

    function close() {
        sidebar.classList.add("-translate-x-full");
        overlay.classList.add("hidden");
    }

    document.querySelectorAll("[data-sidebar-open]").forEach(function (el) {
        el.addEventListener("click", open);
    });

    document.querySelectorAll("[data-sidebar-close]").forEach(function (el) {
        el.addEventListener("click", close);
    });

    document.addEventListener("keydown", function (e) {
        if (e.key === "Escape") close();
    });
})();
