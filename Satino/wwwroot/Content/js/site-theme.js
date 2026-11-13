(() => {
    const root = document.documentElement;
    const system = window.matchMedia("(prefers-color-scheme: dark)");
    const key = "satni-theme";
    let preference;
    try { preference = localStorage.getItem(key); } catch {}
    function render() {
        const dark = preference === "dark" || (preference !== "light" && system.matches);
        root.dataset.theme = dark ? "dark" : "light";
        const metas = document.querySelectorAll('meta[name="theme-color"]');
        metas.forEach((m, i) => {
            if (i === 0) { m.removeAttribute("media"); m.content = dark ? "#1a1714" : "#fbf7f1"; }
            else m.remove();
        });
        document.querySelectorAll("[data-theme-toggle]").forEach(button => {
            button.setAttribute("aria-pressed", String(dark));
            button.title = dark ? "انتخاب تم روشن" : "انتخاب تم تیره";
        });
    }
    render();
    document.addEventListener("DOMContentLoaded", render);
    system.addEventListener("change", render);
    document.addEventListener("click", event => {
        if (!event.target.closest("[data-theme-toggle]")) return;
        preference = root.dataset.theme === "dark" ? "light" : "dark";
        try { localStorage.setItem(key, preference); } catch {}
        render();
    });
})();
