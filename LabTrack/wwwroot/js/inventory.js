// LabTrack list and form pages (Equipment, Laboratories, Borrow Requests)
// 1. Filter dropdowns apply as soon as they change
// 2. Photo picker: preview + size/type check before upload (the server checks again)
// 3. Character counters for long text fields
// 4. Laboratory code is shown in upper case while typing
(function () {
    "use strict";

    // ---------- 1. Auto-apply filters ----------
    // Leave empty filters (and the default sort) out of the address, so links stay short.
    function cleanAndSubmit(form) {
        form.querySelectorAll("input[name], select[name]").forEach(function (field) {
            var isDefaultSort = field.name === "sort" && field.value === (field.dataset.default || "NameAsc");
            if (field.value === "" || isDefaultSort) field.disabled = true;
        });
        form.submit();
    }

    document.querySelectorAll("form[data-clean-get]").forEach(function (form) {
        form.addEventListener("submit", function (e) {
            e.preventDefault();
            cleanAndSubmit(form);
        });
    });

    document.querySelectorAll("select[data-autosubmit], input[data-autosubmit]").forEach(function (select) {
        select.addEventListener("change", function () {
            if (select.form) cleanAndSubmit(select.form);
        });
    });

    // ---------- 2. Photo preview ----------
    var input = document.getElementById("Photo");
    if (input) {
        var MAX = 2 * 1024 * 1024;
        var ALLOWED = ["image/jpeg", "image/png", "image/webp"];
        var preview = document.getElementById("photo-preview");
        var placeholder = document.getElementById("photo-placeholder");
        var error = document.getElementById("photo-client-error");
        var fileName = document.getElementById("photo-file-name");
        var remove = document.getElementById("RemovePhoto");

        input.addEventListener("change", function () {
            error.textContent = "";
            var file = input.files && input.files[0];
            if (!file) return;

            if (ALLOWED.indexOf(file.type) === -1) {
                error.textContent = "Only JPG, PNG or WEBP images are allowed.";
                input.value = "";
                return;
            }
            if (file.size > MAX) {
                error.textContent = "The photo must be 2 MB or smaller.";
                input.value = "";
                return;
            }

            fileName.textContent = file.name;
            preview.src = URL.createObjectURL(file);
            preview.classList.remove("hidden");
            if (placeholder) placeholder.classList.add("hidden");
            if (remove) remove.checked = false;
        });
    }

    // ---------- 3. Character counters ----------
    document.querySelectorAll("[data-counter]").forEach(function (field) {
        var out = document.getElementById(field.dataset.counter);
        var max = field.getAttribute("maxlength");
        function update() { out.textContent = field.value.length + " / " + max; }
        field.addEventListener("input", update);
        update();
    });

    // ---------- 4. Upper-case codes ----------
    document.querySelectorAll("[data-uppercase]").forEach(function (field) {
        field.addEventListener("input", function () {
            var pos = field.selectionStart;
            field.value = field.value.toUpperCase();
            field.setSelectionRange(pos, pos);
        });
    });

    // ---------- 5. Buttons that must not be clicked twice (e.g. "Send reminder") ----------
    document.querySelectorAll("form[data-submit-once]").forEach(function (form) {
        form.addEventListener("submit", function () {
            form.querySelectorAll("button[type=submit]").forEach(function (button) {
                button.disabled = true;
                var busy = button.getAttribute("data-busy-text");
                if (busy) button.lastElementChild.textContent = busy;
            });
        });
    });
})();
