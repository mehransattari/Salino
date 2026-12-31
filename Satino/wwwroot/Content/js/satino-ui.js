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
                        body: formData
                    });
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

                    const title = document.getElementById('product-name')?.textContent?.trim() || 'محصول';
                    const image = document.querySelector('.product-photo img')?.getAttribute('src') || '';
                    const fabric = pdpForm.querySelector('input[name="FarbictypeId"]:checked')?.closest('label')?.querySelector('b')?.textContent?.trim() || '';
                    const color = pdpForm.querySelector('input[name="selectedColor"]:checked')?.closest('label')?.textContent?.trim() || '';
                    const qty = formData.get('countproduct') || '1';
                    const meta = [fabric, color, `${qty} عدد`].filter(Boolean).join(' · ');

                    hideLoader();
                    showMiniCart({ title, image, meta, countAll, subtotal });
                } catch {
                    hideLoader();
                    // Fallback to normal form post if fetch fails
                    pdpForm.submit();
                }
            });
        }

        // Show Satino loader on checkout / payment / major form navigations
        document.querySelectorAll('form.sc-summary-form, form[action*="/Payment/"]').forEach(form => {
            form.addEventListener('submit', () => showLoader('در حال انتقال به مرحله بعد...'));
        });
    }

    window.SatinoUI = { showLoader, hideLoader, showMiniCart, hideMiniCart };
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
    else init();
})();
