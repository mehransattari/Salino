// Admin shell: sidebar groups, mobile drawer, user menu, and the fixes every legacy list page relies on.
(() => {
    const rail = document.getElementById("admin-rail");
    const nav = document.getElementById("admin-navigation");

    // --- Sidebar groups. Runs while the page is parsed, so nothing jumps. ---
    const storeKey = "satino-admin-nav";
    let openGroups = {};
    try { openGroups = JSON.parse(localStorage.getItem(storeKey)) || {}; } catch { }
    for (const group of nav.querySelectorAll("[data-nav-group]")) {
        const id = group.dataset.navGroup;
        const isCurrent = group.classList.contains("is-current");
        if (!isCurrent) group.open = openGroups[id] === true;
        group.querySelector("summary").addEventListener("click", event => {
            // The group of the current page stays open.
            if (isCurrent) { event.preventDefault(); return; }
            openGroups[id] = !group.open;
            try { localStorage.setItem(storeKey, JSON.stringify(openGroups)); } catch { }
        });
    }
    function showCurrent() {
        const link = nav.querySelector('[aria-current="page"]');
        if (!link) return;
        const box = nav.getBoundingClientRect(), at = link.getBoundingClientRect();
        if (at.top < box.top || at.bottom > box.bottom) nav.scrollTop += at.top - box.top - (box.height - at.height) / 2;
    }
    showCurrent();

    document.addEventListener("DOMContentLoaded", () => {
        showCurrent();
        paintEditors();
        document.querySelector(".settings-tabs [aria-current]")?.scrollIntoView({ block: "nearest", inline: "center" });

        // --- Skip link ---
        const main = document.getElementById("admin-main");
        const skip = document.querySelector(".skip-admin");
        skip?.addEventListener("click", event => {
            event.preventDefault();
            main.focus();
            main.scrollIntoView();
        });

        // --- Mobile drawer: a modal panel, so the page behind it is inert while it is open. ---
        const stage = document.getElementById("admin-stage");
        const backdrop = document.getElementById("rail-backdrop");
        const toggle = document.getElementById("rail-toggle");
        const closeButton = document.getElementById("rail-close");
        const isOpen = () => rail.classList.contains("is-open");
        function setDrawer(open) {
            if (open === isOpen()) return;
            rail.classList.toggle("is-open", open);
            backdrop.classList.toggle("is-open", open);
            document.body.classList.toggle("drawer-open", open);
            toggle.setAttribute("aria-expanded", String(open));
            stage.inert = open;
            skip.inert = open;
            if (open) {
                rail.setAttribute("role", "dialog");
                rail.setAttribute("aria-modal", "true");
                closeButton.focus();
                showCurrent();
            } else {
                rail.removeAttribute("role");
                rail.removeAttribute("aria-modal");
                toggle.focus();
            }
        }
        toggle.addEventListener("click", () => setDrawer(true));
        closeButton.addEventListener("click", () => setDrawer(false));
        backdrop.addEventListener("click", () => setDrawer(false));
        rail.addEventListener("keydown", event => {
            if (!isOpen() || event.key !== "Tab") return;
            const stops = [...rail.querySelectorAll("a[href], button, summary")].filter(el => el.checkVisibility());
            const edge = event.shiftKey ? stops[0] : stops[stops.length - 1];
            if (document.activeElement !== edge) return;
            event.preventDefault();
            (event.shiftKey ? stops[stops.length - 1] : stops[0]).focus();
        });
        window.matchMedia("(min-width: 851px)").addEventListener("change", event => { if (event.matches) setDrawer(false); });
        // A page restored by the Back button must not come back with the drawer open.
        window.addEventListener("pagehide", () => setDrawer(false));

        // --- User menu ---
        const userMenu = document.getElementById("top-user");
        document.addEventListener("click", event => { if (userMenu.open && !userMenu.contains(event.target)) userMenu.open = false; });
        userMenu.addEventListener("focusout", event => { if (event.relatedTarget && !userMenu.contains(event.relatedTarget)) userMenu.open = false; });
        document.addEventListener("keydown", event => {
            if (event.key !== "Escape") return;
            if (isOpen()) setDrawer(false);
            else if (userMenu.open) {
                userMenu.open = false;
                userMenu.querySelector("summary").focus();
            }
        });

        keepReturnUrl(main);
        labelTables();
    });

    // Preserve returnUrl across Admin list/record actions
    function keepReturnUrl(workspace) {
        const originList = new URLSearchParams(location.search).get("returnUrl");
        if (!originList || !/^\/Admin\/[a-z0-9]+\/Index(?:\/\d+)?(?:\?|$)/i.test(originList)) return;
        const source = new URL(originList, location.origin);
        const currentModule = location.pathname.split("/")[2];
        const isRecordPage = !/^index$/i.test(workspace.dataset.action);
        const listPath = new RegExp("^/Admin/" + currentModule + "(?:/Index)?/?$", "i");
        for (const link of workspace.querySelectorAll("a[href]")) {
            const target = new URL(link.href, location.origin);
            if (target.origin !== location.origin) continue;
            if (target.pathname.toLowerCase() === source.pathname.toLowerCase() || (isRecordPage && listPath.test(target.pathname))) link.href = source.href;
            else if (!target.searchParams.has("returnUrl") && /^\/Admin\/[^/]+\/(Edit|Details|Delete)\//i.test(target.pathname)) {
                target.searchParams.set("returnUrl", originList);
                link.href = target.href;
            }
        }
        for (const form of workspace.querySelectorAll('form[method="post" i]')) {
            const target = new URL(form.action, location.origin);
            if (target.origin === location.origin) {
                target.searchParams.set("returnUrl", originList);
                form.action = target.href;
            }
        }
    }

    // The writing area of CKEditor is a page of its own, so the theme colours have to be handed to it.
    function paintEditors() {
        if (!window.CKEDITOR) return;
        const paint = () => {
            const style = getComputedStyle(document.documentElement);
            for (const editor of Object.values(CKEDITOR.instances)) {
                if (editor.mode !== "wysiwyg") continue;
                editor.editable()?.setStyles({ "background-color": style.getPropertyValue("--surface-2").trim(), color: style.getPropertyValue("--ink").trim() });
            }
        };
        CKEDITOR.on("instanceCreated", event => event.editor.on("contentDom", () => setTimeout(paint)));
        CKEDITOR.on("instanceReady", paint);
        new MutationObserver(paint).observe(document.documentElement, { attributeFilter: ["data-theme"] });
    }

    // Convert data tables into responsive mobile card-tables
    function labelTables() {
        for (const table of document.querySelectorAll(".box-body table.table-hover, .vm-card table.table-hover")) {
            const header = table.rows[0];
            if (!header || !Array.from(header.cells).every(cell => cell.tagName === "TH" && cell.colSpan === 1)) continue;
            const dataRows = Array.from(table.rows).slice(1);
            if (!dataRows.length) {
                const cell = table.insertRow().insertCell();
                cell.colSpan = header.cells.length;
                cell.textContent = "موردی یافت نشد.";
                continue;
            }
            if (dataRows.some(row => Array.from(row.cells).some(cell => cell.colSpan !== 1 || cell.rowSpan !== 1))) continue;
            for (const row of dataRows) {
                for (const cell of row.cells) {
                    const name = header.cells[cell.cellIndex]?.textContent.trim();
                    cell.dataset.label = name || (cell.querySelector("input[type=checkbox]") ? "انتخاب" : "");
                }
            }
            header.classList.add("record-head");
            table.classList.add("record-table");
        }
    }
})();
