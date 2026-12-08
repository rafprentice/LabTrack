// LabTrack: Request Equipment (Student portal)
// + / - buttons (0 to the item's limit), search and category filter, the live "Your request" summary,
// the purpose counter, a bottom bar on small screens, the item details pop-up, and a warning before switching
// laboratory with items picked.
// The page also works without this file: the number boxes and the form post normally.
(function () {
    "use strict";

    var form = document.querySelector("[data-request-form]");
    if (!form) return;

    var inputs = Array.prototype.slice.call(form.querySelectorAll("[data-qty]"));
    var list = form.querySelector("[data-summary-list]");
    var empty = form.querySelector("[data-summary-empty]");
    var countLabel = form.querySelector("[data-summary-count]");
    var unitsLabel = form.querySelector("[data-summary-units]");
    var review = form.querySelector("[data-review]");
    var barItems = form.querySelector("[data-bar-items]");
    var barUnits = form.querySelector("[data-bar-units]");
    var maxItems = 10;

    function clamp(input) {
        var max = parseInt(input.getAttribute("data-max"), 10) || 0;
        var v = parseInt(input.value, 10);
        if (isNaN(v) || v < 0) v = 0;
        if (v > max) v = max;
        input.value = String(v);
        return v;
    }

    function picked() {
        return inputs.map(function (i) { return { input: i, name: i.getAttribute("data-name"), qty: parseInt(i.value, 10) || 0 }; })
                     .filter(function (p) { return p.qty > 0; });
    }

    function refresh() {
        var items = picked();
        var units = items.reduce(function (sum, p) { return sum + p.qty; }, 0);

        list.innerHTML = "";
        items.forEach(function (p) {
            var li = document.createElement("li");
            li.className = "flex items-center justify-between gap-2 rounded-xl bg-slate-50 px-3 py-2 text-sm";
            var name = document.createElement("span");
            name.className = "truncate text-slate-700";
            name.textContent = p.name;
            var right = document.createElement("span");
            right.className = "flex shrink-0 items-center gap-2";
            var qty = document.createElement("span");
            qty.className = "font-bold text-slate-900";
            qty.textContent = "×" + p.qty;
            var remove = document.createElement("button");
            remove.type = "button";
            remove.className = "rounded-md px-1.5 text-xs font-semibold text-slate-400 hover:bg-white hover:text-rose-600";
            remove.textContent = "Remove";
            remove.setAttribute("aria-label", "Remove " + p.name);
            remove.addEventListener("click", function () { p.input.value = "0"; refresh(); });
            right.appendChild(qty);
            right.appendChild(remove);
            li.appendChild(name);
            li.appendChild(right);
            list.appendChild(li);
        });

        empty.classList.toggle("hidden", items.length > 0);
        countLabel.textContent = items.length + " of " + maxItems + " items" + (items.length > maxItems ? " (too many)" : "");
        countLabel.classList.toggle("text-rose-600", items.length > maxItems);
        unitsLabel.textContent = units + (units === 1 ? " unit" : " units");
        if (barItems) barItems.textContent = items.length + (items.length === 1 ? " item" : " items");
        if (barUnits) barUnits.textContent = "· " + units + (units === 1 ? " unit" : " units");
        if (review && !review.hasAttribute("data-locked")) review.disabled = items.length === 0 || items.length > maxItems;

        // Highlight picked cards and update the - / + buttons
        inputs.forEach(function (input) {
            var card = input.closest("[data-item]");
            var v = parseInt(input.value, 10) || 0;
            var max = parseInt(input.getAttribute("data-max"), 10) || 0;
            if (!card.hasAttribute("data-has-error")) { // cards with a server error stay red until the next check
                card.classList.toggle("border-royal", v > 0);
                card.classList.toggle("border-slate-200", v === 0);
                card.classList.toggle("ring-2", v > 0);
                card.classList.toggle("ring-blue-100", v > 0);
            }
            var stepper = input.closest("[data-stepper]");
            stepper.querySelector("[data-step='-1']").disabled = v <= 0;
            stepper.querySelector("[data-step='1']").disabled = v >= max;
        });
    }

    if (review && review.disabled) review.setAttribute("data-locked", ""); // blocked (overdue / after 9:00 PM): stays off

    form.addEventListener("click", function (e) {
        var button = e.target.closest("[data-step]");
        if (!button) return;
        var input = button.closest("[data-stepper]").querySelector("[data-qty]");
        input.value = String((parseInt(input.value, 10) || 0) + parseInt(button.getAttribute("data-step"), 10));
        clamp(input);
        refresh();
    });

    inputs.forEach(function (input) {
        input.addEventListener("change", function () { clamp(input); refresh(); });
        input.addEventListener("input", refresh);
    });

    // ---------- search + category ----------
    var search = document.querySelector("[data-filter-search]");
    var category = document.querySelector("[data-filter-category]");
    var cards = Array.prototype.slice.call(document.querySelectorAll("[data-item]"));
    var none = document.querySelector("[data-filter-empty]");

    function filter() {
        var text = (search ? search.value : "").trim().toLowerCase();
        var cat = category ? category.value : "";
        var shown = 0;
        cards.forEach(function (card) {
            var ok = (!text || card.getAttribute("data-search").indexOf(text) !== -1) && (!cat || card.getAttribute("data-category") === cat);
            card.classList.toggle("hidden", !ok);
            if (ok) shown++;
        });
        if (none) none.classList.toggle("hidden", shown > 0);
    }
    if (search) search.addEventListener("input", filter);
    if (category) category.addEventListener("change", filter);
    // Enter in the search box filters instead of sending the form
    if (search) search.addEventListener("keydown", function (e) { if (e.key === "Enter") e.preventDefault(); });

    // ---------- purpose counter ----------
    var purpose = form.querySelector("[data-purpose]");
    var purposeCount = form.querySelector("[data-purpose-count]");
    if (purpose && purposeCount) purpose.addEventListener("input", function () { purposeCount.textContent = String(purpose.value.length); });

    // ---------- switching laboratory clears the picked items ----------
    document.querySelectorAll("[data-lab-link]").forEach(function (link) {
        link.addEventListener("click", function (e) {
            if (link.getAttribute("aria-current") === "true" || picked().length === 0) return;
            if (!window.confirm("One request is for one laboratory. Switch laboratory and clear the items you picked?")) e.preventDefault();
        });
    });

    // ---------- item details pop-up ----------
    var dialog = document.querySelector("[data-item-dialog]");
    var openCard = null;
    var tones = { emerald: "text-emerald-700", amber: "text-amber-700", rose: "text-rose-600" };

    function setText(selector, text) {
        var el = dialog.querySelector(selector);
        el.textContent = text || "";
        el.classList.toggle("hidden", !text);
    }

    function openDetails(card) {
        openCard = card;
        var photo = dialog.querySelector("[data-d-photo]");
        var src = card.getAttribute("data-photo");
        photo.classList.toggle("hidden", !src);
        dialog.querySelector("[data-d-photo-empty]").classList.toggle("hidden", !!src);
        if (src) photo.src = src; else photo.removeAttribute("src");

        setText("[data-d-category]", card.getAttribute("data-category"));
        setText("[data-d-name]", card.getAttribute("data-name"));
        setText("[data-d-brand]", card.getAttribute("data-brand"));
        setText("[data-d-description]", card.getAttribute("data-description") || "No description yet.");

        var condition = dialog.querySelector("[data-d-condition]");
        condition.textContent = card.getAttribute("data-condition");
        condition.className = "mt-0.5 font-semibold " + (tones[card.getAttribute("data-condition-tone")] || "text-slate-800");
        var left = dialog.querySelector("[data-d-left]");
        left.textContent = card.getAttribute("data-left");
        left.className = "mt-0.5 font-semibold " + (card.getAttribute("data-left-tone") || "text-slate-800");

        // "Add 1" only when the item can be picked here (not blocked, something left)
        var input = card.querySelector("[data-qty]");
        var add = dialog.querySelector("[data-d-add]");
        add.classList.toggle("hidden", !input);
        if (input) {
            var v = parseInt(input.value, 10) || 0;
            var max = parseInt(input.getAttribute("data-max"), 10) || 0;
            add.disabled = v >= max;
            add.lastElementChild.textContent = v >= max ? (max === 1 ? "Already picked" : "All " + max + " picked") : v > 0 ? "Add 1 more (" + v + " picked)" : "Add 1";
        }
        if (typeof dialog.showModal === "function") dialog.showModal(); else dialog.setAttribute("open", "");
    }

    if (dialog) {
        document.querySelectorAll("[data-details]").forEach(function (button) {
            button.addEventListener("click", function () { openDetails(button.closest("[data-item]")); });
        });
        dialog.querySelectorAll("[data-d-close]").forEach(function (button) {
            button.addEventListener("click", function () { dialog.close(); });
        });
        dialog.addEventListener("click", function (e) { if (e.target === dialog) dialog.close(); }); // click outside
        dialog.querySelector("[data-d-add]").addEventListener("click", function () {
            var input = openCard && openCard.querySelector("[data-qty]");
            if (!input) return;
            input.value = String((parseInt(input.value, 10) || 0) + 1);
            clamp(input);
            refresh();
            dialog.close();
        });
    }

    // ---------- bottom bar (phones/tablets): hide it once the Review button itself is on screen ----------
    var bar = form.querySelector("[data-mobile-bar]");
    if (bar && review && "IntersectionObserver" in window) {
        new IntersectionObserver(function (entries) {
            bar.classList.toggle("hidden", entries[0].isIntersecting);
        }).observe(review);
    }

    refresh();
})();
