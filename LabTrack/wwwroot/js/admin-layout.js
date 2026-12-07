// LabTrack portal layout (Admin and Organization pages)
// 1. Open/close the sidebar on phones and tablets.
// 2. The notification bell: open/close the dropdown, refresh it, "Mark all as read".
(function () {
    "use strict";

    // ---------- 1. Sidebar ----------
    var sidebar = document.getElementById("sidebar");
    var overlay = document.getElementById("sidebar-overlay");

    function openSidebar() {
        sidebar.classList.remove("-translate-x-full");
        overlay.classList.remove("hidden");
    }

    function closeSidebar() {
        sidebar.classList.add("-translate-x-full");
        overlay.classList.add("hidden");
    }

    if (sidebar && overlay) {
        document.querySelectorAll("[data-sidebar-open]").forEach(function (el) {
            el.addEventListener("click", openSidebar);
        });
        document.querySelectorAll("[data-sidebar-close]").forEach(function (el) {
            el.addEventListener("click", closeSidebar);
        });
    }

    // ---------- 2. Notification bell ----------
    var bell = document.querySelector("[data-bell]");
    var toggle = bell && bell.querySelector("[data-bell-toggle]");
    var panel = bell && bell.querySelector("[data-bell-panel]");
    var body = bell && bell.querySelector("[data-bell-body]");
    var count = bell && bell.querySelector("[data-bell-count]");

    function isOpen() { return panel && !panel.classList.contains("hidden"); }

    // Unread number on the bell, from the dropdown's data-unread
    function updateCount() {
        var root = body.querySelector("[data-unread]");
        var unread = root ? parseInt(root.getAttribute("data-unread"), 10) || 0 : 0;
        count.textContent = unread > 99 ? "99+" : String(unread);
        count.classList.toggle("hidden", unread === 0);
        toggle.setAttribute("aria-label", unread > 0 ? "Notifications, " + unread + " unread" : "Notifications");
    }

    function refreshBell() {
        if (!window.fetch) return;
        fetch(bell.getAttribute("data-bell-url"), { credentials: "same-origin", headers: { "X-Requested-With": "fetch" } })
            .then(function (res) { return res.ok && !res.redirected ? res.text() : null; })
            .then(function (html) {
                if (!html) return;
                body.innerHTML = html;
                updateCount();
            })
            .catch(function () { /* keep what is shown */ });
    }

    function openBell() {
        panel.classList.remove("hidden");
        toggle.setAttribute("aria-expanded", "true");
        refreshBell();
    }

    function closeBell() {
        panel.classList.add("hidden");
        toggle.setAttribute("aria-expanded", "false");
    }

    if (bell && toggle && panel && body && count) {
        toggle.addEventListener("click", function (e) {
            e.stopPropagation();
            if (isOpen()) closeBell(); else openBell();
        });

        // Click outside closes it
        document.addEventListener("click", function (e) {
            if (isOpen() && !bell.contains(e.target)) closeBell();
        });

        // "Mark all as read" without leaving the page
        bell.addEventListener("submit", function (e) {
            var form = e.target;
            if (!form.hasAttribute("data-mark-all") || !window.fetch) return;
            e.preventDefault();
            fetch(form.action, { method: "POST", body: new FormData(form), credentials: "same-origin", headers: { "X-Requested-With": "fetch" } })
                .then(function (res) { if (!res.ok) throw new Error("failed"); refreshBell(); })
                .catch(function () { form.submit(); });
        });

        // Keep the count fresh while the page stays open (every minute, only when the tab is visible)
        setInterval(function () {
            if (document.visibilityState === "visible" && !isOpen()) refreshBell();
        }, 60000);
    }

    document.addEventListener("keydown", function (e) {
        if (e.key !== "Escape") return;
        if (isOpen()) { closeBell(); toggle.focus(); return; }
        if (sidebar && overlay) closeSidebar();
    });
})();
