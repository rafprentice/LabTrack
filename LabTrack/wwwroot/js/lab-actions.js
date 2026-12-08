// LabTrack: laboratory actions on a request's page and on Today.
// - Pick-up code boxes: upper case, "K7P-2QX" style.
// - "Record the return": per item, fine + damaged + missing can't exceed what is still out;
//   the note is required when something is damaged or missing; Save stays off until the form makes sense.
// The server checks everything again.
(function () {
    "use strict";

    // ---------- pick-up code ----------
    document.querySelectorAll("[data-pickup-code]").forEach(function (input) {
        input.addEventListener("input", function () {
            var raw = input.value.toUpperCase().replace(/[^A-Z0-9]/g, "").slice(0, 6);
            input.value = raw.length > 3 ? raw.slice(0, 3) + "-" + raw.slice(3) : raw;
        });
    });

    // ---------- record the return ----------
    var form = document.querySelector("[data-return-form]");
    if (!form) return;

    var lines = Array.prototype.slice.call(form.querySelectorAll("[data-return-line]"));
    var note = form.querySelector("textarea[name=Note]");
    var save = form.querySelector("[data-return-save]");
    var summary = form.querySelector("[data-return-summary]");
    var hint = form.querySelector("[data-note-hint]");

    function num(input) {
        var v = parseInt(input.value, 10);
        return isNaN(v) ? 0 : v;
    }

    function check() {
        var good = 0, damaged = 0, missing = 0, stillOut = 0, ok = true;
        lines.forEach(function (row) {
            var out = parseInt(row.getAttribute("data-outstanding"), 10) || 0;
            var g = num(row.querySelector("[data-return-good]"));
            var d = num(row.querySelector("[data-return-damaged]"));
            var m = num(row.querySelector("[data-return-missing]"));
            var error = row.querySelector("[data-line-error]");
            var problem = g < 0 || d < 0 || m < 0 ? "Use 0 or more." : g + d + m > out ? "Only " + out + " still out." : "";
            error.textContent = problem;
            error.classList.toggle("hidden", !problem);
            row.classList.toggle("bg-rose-50/60", !!problem);
            if (problem) ok = false;
            good += g; damaged += d; missing += m;
            stillOut += Math.max(0, out - g - d - m);
        });

        var needsNote = damaged + missing > 0;
        note.required = needsNote;
        hint.classList.toggle("text-rose-600", needsNote && !note.value.trim());
        if (needsNote && !note.value.trim()) ok = false;
        if (good + damaged + missing === 0) ok = false;
        save.disabled = !ok;

        var parts = [];
        if (good) parts.push(good + " back");
        if (damaged) parts.push(damaged + " damaged");
        if (missing) parts.push(missing + " missing");
        summary.textContent = parts.length === 0
            ? "Enter what came back."
            : parts.join(", ") + (stillOut > 0 ? ". " + stillOut + " will stay out." : ". That closes the request.");
    }

    form.addEventListener("input", check);
    check();
})();
