// "ظاهر و رنگ" page: live preview, colour check and the confirmation before saving.
(() => {
    const form = document.getElementById("theme-form");
    const resetForm = document.getElementById("theme-reset");
    const frames = document.getElementById("theme-frames");
    const previewError = document.getElementById("theme-preview-error");
    const state = document.getElementById("theme-state");
    const dialog = document.getElementById("theme-confirm");
    const saveButton = document.getElementById("theme-save");
    const resetButton = document.getElementById("theme-reset-button");
    const canSave = !saveButton.disabled;

    const sets = [...form.querySelectorAll("[data-target]")].map(box => ({
        key: box.dataset.target,
        custom: box.querySelector("[data-custom]"),
        picker: box.querySelector("[data-picker]"),
        code: box.querySelector("input[type=text]"),
        error: box.querySelector(".fm-field-error"),
        adjusted: box.querySelector("[data-adjusted]"),
        choice: () => box.querySelector("input[type=radio]:checked"),
    }));
    const isCustom = set => set.choice()?.value === "custom";
    const latin = text => text.replace(/[۰-۹]/g, d => "۰۱۲۳۴۵۶۷۸۹".indexOf(d)).replace(/[٠-٩]/g, d => "٠١٢٣٤٥٦٧٨٩".indexOf(d));
    function colorOf(set) {
        const text = latin(set.code.value.trim()).toLowerCase();
        const code = text.startsWith("#") ? text : "#" + text;
        return /^#[0-9a-f]{6}$/.test(code) ? code : null;
    }
    function showError(set, show) {
        set.error.textContent = show ? "این کد رنگ درست نیست. # و شش رقم یا حرف a تا f بنویسید، یا رنگ را از جعبهٔ کناری بردارید." : "";
        if (show) set.code.setAttribute("aria-invalid", "true"); else set.code.removeAttribute("aria-invalid");
    }

    // --- Preview ---
    let request, timer;
    const channels = hex => [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16));
    async function preview() {
        request?.abort();
        for (const set of sets) set.adjusted.textContent = "";
        if (sets.some(set => isCustom(set) && !colorOf(set))) return;
        const current = request = new AbortController();
        frames.setAttribute("aria-busy", "true");
        try {
            const data = new FormData(form);
            for (const set of sets) if (isCustom(set)) data.set(set.code.name, colorOf(set));
            const response = await fetch(form.dataset.preview, { method: "POST", body: data, signal: current.signal });
            const result = await response.json();
            if (!result.ok) throw new Error();
            for (const set of sets) {
                for (const mode of ["light", "dark"]) {
                    const frame = frames.querySelector(`[data-frame="${set.key}-${mode}"]`);
                    for (const [name, value] of Object.entries(result[set.key][mode])) frame.style.setProperty(name, value);
                }
                // The server says that a colour moved; compare to tell which of the two it was.
                if (result.adjusted && isCustom(set)) {
                    const used = channels(result[set.key].light["--primary"]);
                    const moved = channels(colorOf(set)).some((v, i) => Math.abs(v - used[i]) > 2);
                    if (moved) set.adjusted.textContent = "برای اینکه نوشته‌ها خوانا بمانند، این رنگ در حالت روشن تیره‌تر به کار می‌رود. نتیجه را در پیش‌نمایش ببینید.";
                }
            }
            previewError.textContent = "";
        } catch (error) {
            if (error.name === "AbortError") return;
            previewError.textContent = "پیش‌نمایش به‌روز نشد. اتصال اینترنت را بررسی کنید و رنگ را دوباره انتخاب کنید؛ اگر باز هم نشد صفحه را تازه کنید.";
        } finally {
            if (request === current) frames.removeAttribute("aria-busy");
        }
    }
    function changed() {
        for (const set of sets) {
            const custom = isCustom(set);
            set.custom.hidden = !custom;
            set.code.disabled = !custom;
        }
        state.textContent = canSave && snapshot() !== saved ? "تغییرها هنوز ذخیره نشده‌اند." : "";
        clearTimeout(timer);
        timer = setTimeout(preview, 150);
    }
    const snapshot = () => JSON.stringify([...new FormData(form)].filter(([name]) => name !== "__RequestVerificationToken"));

    for (const set of sets) {
        set.picker.addEventListener("input", () => { set.code.value = set.picker.value; showError(set, false); changed(); });
        set.code.addEventListener("input", () => {
            const color = colorOf(set);
            if (color) { set.picker.value = color; showError(set, false); }
            changed();
        });
        set.code.addEventListener("change", () => showError(set, !colorOf(set)));
    }
    form.addEventListener("change", event => { if (event.target.type !== "radio") return;
        for (const set of sets) if (isCustom(set) && !set.code.value) set.code.value = set.picker.value;
        changed();
    });

    // --- Saving ---
    let answered;
    function ask(title, text, action) {
        dialog.querySelector("h2").textContent = title;
        dialog.querySelector("p").textContent = text;
        dialog.querySelector("[data-answer=yes]").textContent = action;
        dialog.showModal();
        return new Promise(resolve => { answered = resolve; });
    }
    dialog.addEventListener("click", event => {
        const answer = event.target.closest("[data-answer]")?.dataset.answer;
        if (answer) { answered(answer === "yes"); dialog.close(); }
    });
    dialog.addEventListener("close", () => answered(false));
    function send(target, button, text) {
        saveButton.disabled = resetButton.disabled = true;
        button.textContent = text;
        target.submit();
    }

    form.addEventListener("submit", async event => {
        event.preventDefault();
        const wrong = sets.filter(set => isCustom(set) && !colorOf(set));
        for (const set of wrong) showError(set, true);
        if (wrong.length) { wrong[0].code.focus(); return; }
        const name = set => isCustom(set) ? "رنگ دلخواه" : "«" + set.choice().dataset.name + "»";
        const mode = form.querySelector("[name=DefaultMode]:checked").dataset.name;
        const text = `فروشگاه ${name(sets[0])}، پنل مدیریت ${name(sets[1])} و حالت پیش‌فرض «${mode}» می‌شود. همهٔ بازدیدکننده‌ها از همین حالا رنگ تازه را می‌بینند.`;
        if (!await ask("ظاهر تازه ذخیره شود؟", text, "ذخیره")) return;
        for (const set of sets) if (isCustom(set)) set.code.value = colorOf(set);
        send(form, saveButton, "در حال ذخیره…");
    });
    resetForm.addEventListener("submit", async event => {
        event.preventDefault();
        if (await ask("رنگ پیش‌فرض برگردد؟", "فروشگاه و پنل هر دو گلبهی و حالت پیش‌فرض روشن می‌شود. رنگ‌های ذخیره‌شدهٔ فعلی پاک می‌شوند.", "برگشت به پیش‌فرض"))
            send(resetForm, resetButton, "در حال بازگرداندن…");
    });

    // The Back button may bring back older choices or the disabled buttons.
    const saved = snapshot();
    if (sets.some(isCustom)) preview(); // shows the notice again for a saved colour
    window.addEventListener("pageshow", event => { if (event.persisted) location.reload(); });
})();
