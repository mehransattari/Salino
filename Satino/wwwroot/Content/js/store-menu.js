(() => {
    const panels = document.querySelectorAll(".store-tools details, .store-groups");
    document.addEventListener("click", event => {
        for (const panel of panels) {
            if (!panel.contains(event.target)) panel.open = false;
        }
    });
    document.addEventListener("keydown", event => {
        if (event.key !== "Escape") return;
        for (const panel of panels) {
            if (!panel.open) continue;
            panel.open = false;
            panel.querySelector("summary").focus();
        }
    });
})();
