// LabTrack Reports page
// 1. CSV buttons download the file without leaving the page, then Report History updates.
// 2. PDF buttons open the print page in a new tab; Report History updates when you come back.
// Without JavaScript the same forms still work (the page just isn't refreshed).
(function () {
    "use strict";

    var history = document.querySelector("[data-report-history]");
    var pdfOpened = false;

    // Reload only the Report History card (first page, where the newest report is).
    function refreshHistory() {
        if (!history || !window.fetch) return;
        var url = new URL(window.location.href);
        url.searchParams.delete("page");
        url.hash = "";
        fetch(url.toString(), { credentials: "same-origin" })
            .then(function (res) { return res.ok ? res.text() : null; })
            .then(function (html) {
                if (!html) return;
                var fresh = new DOMParser().parseFromString(html, "text/html").querySelector("[data-report-history]");
                if (fresh) history.innerHTML = fresh.innerHTML;
                if (window.location.search.indexOf("page=") !== -1) window.history.replaceState(null, "", url.toString());
            })
            .catch(function () { /* the history will show on the next visit */ });
    }

    // "attachment; filename=a.csv; filename*=UTF-8''a.csv" -> "a.csv"
    function fileName(disposition) {
        if (!disposition) return null;
        var star = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
        if (star) return decodeURIComponent(star[1]);
        var plain = /filename="?([^";]+)"?/i.exec(disposition);
        return plain ? plain[1] : null;
    }

    function save(blob, name) {
        var link = document.createElement("a");
        link.href = URL.createObjectURL(blob);
        link.download = name;
        document.body.appendChild(link);
        link.click();
        setTimeout(function () { URL.revokeObjectURL(link.href); link.remove(); }, 1000);
    }

    function busy(button, on) {
        if (!button) return;
        button.disabled = on;
        button.classList.toggle("opacity-60", on);
        button.setAttribute("aria-busy", on ? "true" : "false");
    }

    document.querySelectorAll("form[data-report-form]").forEach(function (form) {
        form.addEventListener("submit", function (e) {
            var button = e.submitter;
            var format = button ? button.value : "Csv";

            if (form.dataset.native === "1") { form.dataset.native = ""; return; }
            if (format === "Pdf") { pdfOpened = true; setTimeout(refreshHistory, 2500); return; }
            if (!window.fetch || !window.FormData) return;

            e.preventDefault();
            var data = new FormData(form);
            data.set("Format", "Csv");
            busy(button, true);

            // redirect: "manual" -> a problem (the server redirects back with a message) is sent the normal way,
            // so the message shows on the page.
            fetch(form.action, { method: "POST", body: data, credentials: "same-origin", redirect: "manual" })
                .then(function (res) {
                    var type = res.headers.get("Content-Type") || "";
                    if (res.type === "opaqueredirect" || !res.ok || type.indexOf("text/csv") === -1) throw new Error("not a file");
                    var name = fileName(res.headers.get("Content-Disposition")) || "labtrack-report.csv";
                    return res.blob().then(function (blob) {
                        save(blob, name);
                        refreshHistory();
                    });
                })
                .then(function () { busy(button, false); }, function () {
                    busy(button, false);
                    form.dataset.native = "1";
                    if (form.requestSubmit && button) form.requestSubmit(button); else form.submit();
                });
        });
    });

    function backToPage() {
        if (pdfOpened && document.visibilityState === "visible") {
            pdfOpened = false;
            refreshHistory();
        }
    }
    window.addEventListener("focus", backToPage);
    document.addEventListener("visibilitychange", backToPage);
})();
