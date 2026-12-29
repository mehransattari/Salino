(() => {
    const root = document.documentElement;
    const system = window.matchMedia("(prefers-color-scheme: dark)");
    const key = "satni-theme";
    let preference;
    try { preference = localStorage.getItem(key); } catch {}
    function render() {
        const dark = preference === "dark";
        root.dataset.theme = dark ? "dark" : "light";
        const metas = document.querySelectorAll('meta[name="theme-color"]');
        metas.forEach((m, i) => {
            if (i === 0) { m.removeAttribute("media"); m.content = dark ? "#1b1418" : "#fff9fa"; }
            else m.remove();
        });
        document.querySelectorAll("[data-theme-toggle]").forEach(button => {
            button.setAttribute("aria-pressed", String(dark));
            button.title = dark ? "انتخاب تم روشن" : "انتخاب تم تیره";
        });
    }
    render();
    document.addEventListener("DOMContentLoaded", render);
    window.addEventListener("pageshow", () => {
        try { preference = localStorage.getItem(key); } catch {}
        render();
    });
    window.addEventListener("storage", event => {
        if (event.key === key) {
            preference = event.newValue;
            render();
        }
    });
    system.addEventListener("change", render);
    document.addEventListener("click", event => {
        if (!event.target.closest("[data-theme-toggle]")) return;
        preference = root.dataset.theme === "dark" ? "light" : "dark";
        try { localStorage.setItem(key, preference); } catch {}
        render();
    });
})();
