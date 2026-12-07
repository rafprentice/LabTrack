// LabTrack Admin Dashboard
// 1. Year dropdown -> loads chart data from the JSON API (no page reload)
// 2. Click a bar to highlight that month
// 3. Top search box filters the rows of the tables on this page
// 4. Confirmation before rejecting an account
(function () {
    "use strict";

    var MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    // Tailwind classes used for bars (kept in sync with Dashboard.cshtml)
    var BAR_ON = ["bg-royal"];
    var BAR_OFF = ["bg-blue-100", "hover:bg-blue-200"];
    var TIP_ON = ["opacity-100"];
    var TIP_OFF = ["opacity-0", "group-hover:opacity-100"];
    var LABEL_ON = ["font-bold", "text-royal"];
    var LABEL_OFF = ["text-slate-400"];

    function swap(el, add, remove) {
        remove.forEach(function (c) { el.classList.remove(c); });
        add.forEach(function (c) { el.classList.add(c); });
    }

    function plural(n, one, many) { return n === 1 ? one : many; }
    function fmt(n) { return Number(n).toLocaleString("en-US"); }

    // ======================= 1 & 2. CHART =======================
    var card = document.getElementById("trend-card");
    if (card) {
        var apiUrl = card.dataset.api;
        var currentYear = parseInt(card.dataset.currentYear, 10);
        var currentMonth = parseInt(card.dataset.currentMonth, 10);
        var yearSelect = document.getElementById("trend-year");
        var peakEl = document.getElementById("trend-peak");
        var bars = Array.prototype.slice.call(card.querySelectorAll("[data-bar]"));
        var labels = Array.prototype.slice.call(card.querySelectorAll("[data-label]"));

        function selectMonth(month, showTip) {
            bars.forEach(function (bar, i) {
                var on = i + 1 === month;
                swap(bar, on ? BAR_ON : BAR_OFF, on ? BAR_OFF : BAR_ON);
                var tip = bar.querySelector("[data-tip]");
                var tipOn = on && showTip;
                swap(tip, tipOn ? TIP_ON : TIP_OFF, tipOn ? TIP_OFF : TIP_ON);
            });
            labels.forEach(function (label, i) {
                var on = i + 1 === month;
                swap(label, on ? LABEL_ON : LABEL_OFF, on ? LABEL_OFF : LABEL_ON);
            });
        }

        function render(data) {
            var counts = data.counts;
            var max = Math.max.apply(null, counts.concat([0]));

            bars.forEach(function (bar, i) {
                var c = counts[i] || 0;
                var pct = max > 0 ? (c * 100) / max : 0;
                bar.style.height = "max(0.5rem, " + pct.toFixed(2) + "%)";
                bar.setAttribute("aria-label", MONTHS[i] + ": " + c + " " + plural(c, "request", "requests"));
                bar.querySelector("[data-tip]").textContent = fmt(c) + " " + plural(c, "request", "requests");
            });

            peakEl.textContent = data.peakMonth
                ? MONTHS[data.peakMonth - 1] + " (" + fmt(data.peakCount) + " " + plural(data.peakCount, "request", "requests") + ")"
                : "—";

            var month = data.year === currentYear ? currentMonth : data.peakMonth;
            selectMonth(month, data.total > 0);
        }

        // Keep the chosen year in links and forms so paging/approving doesn't reset it
        function rememberYear(year) {
            document.querySelectorAll("a[data-keep-year]").forEach(function (a) {
                var url = new URL(a.href, window.location.href);
                if (year === currentYear) url.searchParams.delete("year");
                else url.searchParams.set("year", year);
                a.href = url.pathname + url.search;
            });
            document.querySelectorAll("[data-year-field]").forEach(function (input) {
                input.value = year;
            });
            var pageUrl = new URL(window.location.href);
            if (year === currentYear) pageUrl.searchParams.delete("year");
            else pageUrl.searchParams.set("year", year);
            window.history.replaceState(null, "", pageUrl.pathname + pageUrl.search);
        }

        yearSelect.addEventListener("change", function () {
            var year = parseInt(yearSelect.value, 10);
            yearSelect.disabled = true;

            fetch(apiUrl + "?year=" + encodeURIComponent(year), {
                headers: { "Accept": "application/json" },
                credentials: "same-origin"
            })
                .then(function (res) {
                    if (!res.ok) throw new Error("HTTP " + res.status);
                    return res.json();
                })
                .then(function (data) {
                    render(data);
                    rememberYear(year);
                })
                .catch(function () {
                    peakEl.textContent = "Couldn't load " + year + ". Please try again.";
                })
                .finally(function () {
                    yearSelect.disabled = false;
                });
        });

        bars.forEach(function (bar) {
            bar.addEventListener("click", function () {
                var month = parseInt(bar.dataset.month, 10);
                selectMonth(month, true);
            });
        });
    }

    // ======================= 3. SEARCH =======================
    var search = document.getElementById("global-search");
    if (search) {
        search.addEventListener("input", function () {
            var term = search.value.trim().toLowerCase();

            document.querySelectorAll("[data-searchable-table] tbody").forEach(function (tbody) {
                var rows = tbody.querySelectorAll("tr:not([data-empty-row]):not([data-no-match])");
                if (rows.length === 0) return; // table is empty; its empty-state stays visible

                var shown = 0;
                rows.forEach(function (row) {
                    var match = !term || row.textContent.toLowerCase().indexOf(term) !== -1;
                    row.hidden = !match;
                    if (match) shown++;
                });

                var noMatch = tbody.querySelector("[data-no-match]");
                if (shown === 0) {
                    if (!noMatch) {
                        noMatch = document.createElement("tr");
                        noMatch.setAttribute("data-no-match", "");
                        var td = document.createElement("td");
                        td.colSpan = tbody.closest("table").querySelectorAll("thead th").length;
                        td.className = "px-5 py-10 text-center text-sm text-slate-500";
                        noMatch.appendChild(td);
                        tbody.appendChild(noMatch);
                    }
                    noMatch.firstChild.textContent = "No rows on this page match “" + search.value.trim() + "”.";
                    noMatch.hidden = false;
                } else if (noMatch) {
                    noMatch.hidden = true;
                }
            });
        });
    }

    // ======================= 4. CONFIRM REJECT =======================
    document.querySelectorAll("form[data-confirm]").forEach(function (form) {
        form.addEventListener("submit", function (e) {
            if (!window.confirm(form.dataset.confirm)) e.preventDefault();
        });
    });
})();
