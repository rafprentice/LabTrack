// LabTrack account pages (Log In, Register, Users > Edit): small helpers, no libraries needed.
(function () {
    "use strict";

    // ---------- 1. Show / Hide password ----------
    document.querySelectorAll("[data-password-toggle]").forEach(function (button) {
        var input = document.getElementById(button.getAttribute("data-password-toggle"));
        if (!input) return;
        button.addEventListener("click", function () {
            var show = input.type === "password";
            input.type = show ? "text" : "password";
            button.textContent = show ? "Hide" : "Show";
            button.setAttribute("aria-pressed", show ? "true" : "false");
        });
    });

    // ---------- 2. Password strength ----------
    var source = document.querySelector("[data-strength-source]");
    var bar = document.querySelector("[data-strength-bar]");
    var label = document.querySelector("[data-strength-label]");
    if (source && bar && label) {
        var hint = label.textContent;
        var levels = [
            { text: "Strength: Weak", width: "25%", color: "#e11d48" },
            { text: "Strength: Fair", width: "50%", color: "#f59e0b" },
            { text: "Strength: Good", width: "75%", color: "#2563eb" },
            { text: "Strength: Strong", width: "100%", color: "#059669" }
        ];
        var update = function () {
            var v = source.value;
            if (!v) { bar.style.width = "0"; label.textContent = hint; return; }
            var kinds = [/[a-z]/, /[A-Z]/, /[0-9]/, /[^A-Za-z0-9]/].filter(function (r) { return r.test(v); }).length;
            var score = v.length < 8 ? 0 : kinds <= 2 ? 1 : kinds === 3 ? 2 : 3;
            if (score === 3 && v.length < 10) score = 2;
            bar.style.width = levels[score].width;
            bar.style.backgroundColor = levels[score].color;
            label.textContent = levels[score].text + (score < 2 ? " · add upper and lower case, a number and a symbol" : "");
        };
        source.addEventListener("input", update);
        update();
    }

    // ---------- 3. Student / Organization fields ----------
    var switches = document.querySelectorAll("[data-kind-switch]");
    var showKind = function () {
        var checked = document.querySelector("[data-kind-switch]:checked");
        if (!checked) return;
        document.querySelectorAll("[data-kind-panel]").forEach(function (panel) {
            panel.hidden = panel.getAttribute("data-kind-panel") !== checked.value;
        });
    };
    switches.forEach(function (s) { s.addEventListener("change", showKind); });
    if (switches.length) showKind();

    // ---------- 4. Age next to the birthday ----------
    var birth = document.querySelector("[data-age-for]");
    var ageOut = document.querySelector("[data-age-output]");
    if (birth && ageOut) {
        var showAge = function () {
            var b = birth.value ? new Date(birth.value + "T00:00:00") : null;
            var t = new Date((birth.getAttribute("data-today") || "") + "T00:00:00");
            if (!b || isNaN(b) || isNaN(t) || b > t) { ageOut.textContent = ""; return; }
            var age = t.getFullYear() - b.getFullYear();
            if (t.getMonth() < b.getMonth() || (t.getMonth() === b.getMonth() && t.getDate() < b.getDate())) age--;
            ageOut.textContent = "Age: " + age;
        };
        birth.addEventListener("change", showAge);
        birth.addEventListener("input", showAge);
        showAge();
    }

    // ---------- 5. Upper-case codes ----------
    document.querySelectorAll("input.uppercase").forEach(function (field) {
        field.addEventListener("input", function () {
            var pos = field.selectionStart;
            field.value = field.value.toUpperCase();
            field.setSelectionRange(pos, pos);
        });
    });
})();
