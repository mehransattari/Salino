(() => {
    const panels = document.querySelectorAll(".store-tools details, .store-groups");
    const menu = document.querySelector(".store-menu");
    const menuButton = menu.querySelector("summary");

    document.addEventListener("click", event => {
        for (const panel of panels) {
            if (!panel.contains(event.target)) panel.open = false;
        }
        if (event.target.closest(".store-drawer-scrim")) closeMenu();
    });
    document.addEventListener("keydown", event => {
        if (event.key !== "Escape") return;
        if (menu.open) {
            closeMenu();
            return;
        }
        for (const panel of panels) {
            if (!panel.open) continue;
            panel.open = false;
            panel.querySelector("summary").focus();
        }
    });

    function closeMenu() {
        menu.open = false;
        setOutsideInert(false);
        menuButton.focus({ preventScroll: true });
    }

    // Everything but the drawer is out of reach while it is open.
    function setOutsideInert(inert) {
        for (let node = menu; node !== document.body; node = node.parentElement) {
            for (const sibling of node.parentElement.children) {
                if (sibling !== node) sibling.inert = inert;
            }
        }
    }

    menuButton.setAttribute("aria-expanded", "false");
    menu.addEventListener("toggle", () => {
        menuButton.setAttribute("aria-expanded", String(menu.open));
        setOutsideInert(menu.open);
        if (menu.open) menu.querySelector(".store-drawer a").focus({ preventScroll: true });
        else if (menuButton.checkVisibility?.() && document.activeElement === document.body) menuButton.focus({ preventScroll: true });
    });
    matchMedia("(min-width: 900px)").addEventListener("change", event => {
        if (event.matches) menu.open = false;
    });
    window.addEventListener("pageshow", event => {
        if (event.persisted) menu.open = false;
    });
})();
