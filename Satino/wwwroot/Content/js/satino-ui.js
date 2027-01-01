/**
 * Satino Global UI Utility
 * - Branded full-screen loader: window.SatinoUI.showLoader(text) / hideLoader()
 * - Mini-cart preview box:      window.SatinoUI.showMiniCart({ title, image, meta, countAll, subtotal })
 * - Automatically enhances #pdp-order-form (Add to Cart) with AJAX + loader + mini-cart preview!
 */
(() => {
    let loaderTimer = null;
    let toastTimer = null;

    function getLoader() { return document.getElementById('satino-loader'); }
    function getToast() { return document.getElementById('satino-minicart'); }

    function showLoader(text = 'لطفاً چند لحظه صبر کنید...') {
        const el = getLoader();
        if (!el) return;
        const txt = el.querySelector('[data-loader-text]');
        if (txt) txt.textContent = text;
        el.classList.add('is-open');
        el.setAttribute('aria-hidden', 'false');
        clearTimeout(loaderTimer);
        // Safety auto-hide after 18s so user is never stuck
        loaderTimer = setTimeout(hideLoader, 18000);
    }

    function hideLoader() {
        const el = getLoader();
        if (!el) return;
        clearTimeout(loaderTimer);
        el.classList.remove('is-open');
        el.setAttribute('aria-hidden', 'true');
    }

    function hideMiniCart() {
        const toast = getToast();
        if (!toast) return;
        clearTimeout(toastTimer);
        toast.classList.remove('is-open');
        toast.setAttribute('aria-hidden', 'true');
    }

    function showMiniCart({ title, image, meta, countAll, subtotal } = {}) {
        const toast = getToast();
        if (!toast) return;
        const imgEl = toast.querySelector('[data-mc-img]');
        const titleEl = toast.querySelector('[data-mc-title]');
        const metaEl = toast.querySelector('[data-mc-meta]');
        const countEl = toast.querySelector('[data-mc-count]');
        const subEl = toast.querySelector('[data-mc-subtotal]');

        if (imgEl && image) { imgEl.src = image; imgEl.hidden = false; }
        else if (imgEl) imgEl.hidden = true;
        if (titleEl) titleEl.textContent = title || 'محصول';
        if (metaEl) metaEl.textContent = meta || '';
        if (countEl) countEl.textContent = String(countAll ?? 1);
        if (subEl) subEl.textContent = Number(subtotal || 0).toLocaleString('en-US');

        toast.classList.add('is-open');
        toast.setAttribute('aria-hidden', 'false');

        clearTimeout(toastTimer);
        toastTimer = setTimeout(hideMiniCart, 8500);
    }

    // Google tag events: products and amounts only, in rial because toman has no currency code.
    function trackCart(name, items) {
        window.gtag?.('event', name, {
            currency: 'IRR',
            value: items.reduce((sum, item) => sum + item.price * item.quantity, 0),
            items
        });
    }

    // The rows of the retail or the wholesale cart.
    function cartItems() {
        const retail = [...document.querySelectorAll('[data-sc-item]')].map(row => {
            const link = row.querySelector('.sc-item-title');
            return {
                item_id: link.pathname.split('/').pop(), item_name: link.textContent.trim(),
                price: Number(row.dataset.unit) * 10, quantity: Number(row.querySelector('[data-sc-qty]').textContent)
            };
        });
        const wholesale = [...document.querySelectorAll('[data-event-item]')].map(({ dataset }) => ({
            item_id: dataset.eventItem, item_name: dataset.name, price: Number(dataset.unit) * 10, quantity: Number(dataset.count)
        }));
        return [...retail, ...wholesale];
    }

    function init() {
        const toast = getToast();
        if (toast) {
            toast.querySelectorAll('[data-mc-close]').forEach(b => b.addEventListener('click', hideMiniCart));
            toast.addEventListener('mouseenter', () => clearTimeout(toastTimer));
            toast.addEventListener('mouseleave', () => {
                toastTimer = setTimeout(hideMiniCart, 4000);
            });
        }

        // Always clear loader when navigating back (bfcache)
        window.addEventListener('pageshow', hideLoader);

        // Enhance Add-to-Cart form on Product Detail Page with Satino loader + Mini-Cart preview
        const pdpForm = document.getElementById('pdp-order-form');
        if (pdpForm) {
            pdpForm.addEventListener('submit', async (e) => {
                const submitBtn = pdpForm.querySelector('button[type="submit"]');
                if (!submitBtn) return; // Logged-out link case
                e.preventDefault();
                showLoader('در حال افزودن به سبد خرید...');
                try {
                    const formData = new FormData(pdpForm);
                    const res = await fetch(pdpForm.action || '/Product/AddShopCart', {
                        method: 'POST',
                        headers: { 'X-Requested-With': 'fetch' },
                        body: formData
                    });
                    if (res.status === 400) {
                        // Refused by the shop (sold out, too many…): say why instead of sending the form again.
                        hideLoader();
                        pdpForm.querySelector('[data-buy-status]').textContent = await res.text();
                        return;
                    }
                    if (!res.ok) throw new Error();

                    // Read authoritative totals from server
                    let countAll = Number(formData.get('countproduct') || 1);
                    let subtotal = 0;
                    try {
                        const cartRes = await fetch('/Product/UpdateCartItemAjax', {
                            method: 'POST',
                            headers: { 'Content-Type': 'application/json' },
                            body: JSON.stringify({ farbicTypeProductId: 0, count: 0 })
                        });
                        if (cartRes.ok) {
                            const data = await cartRes.json();
                            if (!data.empty) {
                                countAll = data.countAll;
                                subtotal = data.subtotal;
                            }
                        }
                    } catch { /* fallback quietly */ }
                    updateCartHeader(countAll);

                    const title = document.getElementById('product-name')?.textContent?.trim() || 'محصول';
                    const image = document.querySelector('.product-photo img')?.getAttribute('src') || '';
                    const fabric = pdpForm.querySelector('input[name="FarbictypeId"]:checked')?.closest('label')?.querySelector('b')?.textContent?.trim() || '';
                    const color = pdpForm.querySelector('input[name="selectedColor"]:checked')?.closest('label')?.textContent?.trim() || '';
                    const qty = formData.get('countproduct') || '1';
                    const choices = [...pdpForm.querySelectorAll('[data-choice] input:checked')].map(input => input.value);
                    const meta = [...choices, fabric, color, `${qty} عدد`].filter(Boolean).join(' · ');

                    hideLoader();
                    showMiniCart({ title, image, meta, countAll, subtotal });
                    const unitPrice = Number(pdpForm.querySelector('[data-unit-price]').textContent.replace(/\D/g, ''));
                    trackCart('add_to_cart', [{
                        item_id: formData.get('id'), item_name: title, item_variant: [...choices, fabric, color].filter(Boolean).join(' · '),
                        price: unitPrice * 10, quantity: Number(qty)
                    }]);
                } catch {
                    hideLoader();
                    // Fallback to normal form post if fetch fails
                    pdpForm.submit();
                }
            });
        }

        document.querySelectorAll('form[action="/Payment/Payment"]').forEach(form => {
            form.addEventListener('submit', () => {
                const items = cartItems();
                if (items.length) trackCart('begin_checkout', items);
            });
        });

        // Show Satino loader on checkout / payment / major form navigations
        document.querySelectorAll('form.sc-summary-form, form[action*="/Payment/"]').forEach(form => {
            form.addEventListener('submit', () => showLoader('در حال انتقال به مرحله بعد...'));
        });
    }

    async function updateCartHeader(countAll) {
        document.querySelectorAll('[data-cart-count]').forEach(count => { count.textContent = countAll; });
        const popup = document.querySelector('.store-pop--cart');
        const res = popup && await fetch('/Product/CartPopup').catch(() => null);
        if (res?.ok) popup.innerHTML = await res.text();
    }

    window.SatinoUI = { showLoader, hideLoader, showMiniCart, hideMiniCart, updateCartHeader };
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
    else init();
})();

/* Live Instant Search */
(function () {
    function formatToman(n) {
        if (!n || n <= 0) return "";
        return Number(n).toLocaleString("en-US") + " تومان";
    }

    function escapeHtml(s) {
        return String(s || "").replace(/[&<>"']/g, function (c) {
            return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c];
        });
    }

    function initLiveSearch() {
        var input = document.getElementById("satino-live-search-input");
        var box = document.getElementById("satino-search-results");
        if (!input || !box) return;

        var timer = null;
        var controller = null;

        function hide() {
            box.hidden = true;
            box.innerHTML = "";
        }

        function render(q, data) {
            var items = data.items || data.Items || [];
            var total = data.total ?? data.Total ?? items.length;
            if (!items.length) {
                box.innerHTML = '<div class="satino-search-state">محصولی برای «' + escapeHtml(q) + '» یافت نشد.</div>';
                box.hidden = false;
                return;
            }
            var html = items.map(function (it) {
                var name = it.name ?? it.Name ?? "";
                var code = it.code ?? it.Code ?? "";
                var group = it.group ?? it.Group ?? "";
                var img = it.img ?? it.Img ?? "";
                var price = it.price ?? it.Price ?? 0;
                var percent = it.percent ?? it.Percent ?? 0;
                var full = it.fullPrice ?? it.FullPrice ?? 0;
                var url = it.url ?? it.Url ?? ("/Product/DetailProduct/" + (it.id ?? it.Id));
                var imgSrc = img ? "/Content/imgpro/" + encodeURIComponent(img) : "/Content/img/satni.svg";
                var meta = [group, code ? "کد " + code : ""].filter(Boolean).join(" · ");
                return '<a class="satino-search-item" href="' + escapeHtml(url) + '">' +
                    '<img src="' + imgSrc + '" alt="' + escapeHtml(name) + '" onerror="this.src=\'/Content/img/satni.svg\'" />' +
                    '<span class="satino-search-info">' +
                        '<span class="satino-search-name">' + escapeHtml(name) + '</span>' +
                        (meta ? '<span class="satino-search-meta">' + escapeHtml(meta) + '</span>' : '') +
                    '</span>' +
                    (price > 0 ? '<span class="satino-search-price">' +
                        (percent > 0 ? '<del><span class="sr-only">قیمت قبل: </span>' + formatToman(full) + '</del>' : '') +
                        formatToman(price) +
                        (percent > 0 ? ' <span class="store-product-badge store-product-badge--sale">' + percent + '٪ تخفیف</span>' : '') +
                    '</span>' : '') +
                '</a>';
            }).join("");
            if (total > items.length) {
                html += '<a class="satino-search-all" href="/Product/ListProducts?query=' + encodeURIComponent(q) + '">مشاهده همه نتایج (' + total + ' محصول)</a>';
            }
            box.innerHTML = html;
            box.hidden = false;
        }

        input.addEventListener("input", function () {
            var q = input.value.trim();
            clearTimeout(timer);
            if (controller) { controller.abort(); controller = null; }
            if (q.length < 1) { hide(); return; }

            box.innerHTML = '<div class="satino-search-state">در حال جستجو...</div>';
            box.hidden = false;

            timer = setTimeout(function () {
                controller = new AbortController();
                fetch("/Product/LiveSearch?q=" + encodeURIComponent(q), {
                    headers: { "Accept": "application/json" },
                    signal: controller.signal
                })
                .then(function (r) { return r.ok ? r.json() : { items: [], total: 0 }; })
                .then(function (data) { render(q, data); })
                .catch(function (err) {
                    if (err && err.name === "AbortError") return;
                    hide();
                });
            }, 220);
        });

        input.addEventListener("keydown", function (e) {
            if (e.key === "Escape") hide();
        });

        document.addEventListener("click", function (e) {
            if (!input.contains(e.target) && !box.contains(e.target)) hide();
        });
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", initLiveSearch);
    } else {
        initLiveSearch();
    }
})();
