const productPage = document.querySelector('.product-page');

if (productPage) {
    const photo = productPage.querySelector('.product-photo');
    const lightbox = productPage.querySelector('dialog');
    for (const thumb of productPage.querySelectorAll('.product-thumbs button')) {
        thumb.addEventListener('click', () => {
            const active = productPage.querySelector('.product-thumbs [aria-pressed="true"]');
            if (active) active.setAttribute('aria-pressed', 'false');
            thumb.setAttribute('aria-pressed', 'true');
            if (photo) {
                photo.href = thumb.dataset.full;
                const source = photo.querySelector('source');
                if (source) source.srcset = thumb.dataset.mobile;
                photo.querySelector('img').src = thumb.dataset.full;
            }
        });
    }
    if (lightbox && typeof lightbox.showModal === 'function' && photo) {
        photo.addEventListener('click', event => {
            event.preventDefault();
            lightbox.querySelector('img').src = photo.href;
            lightbox.showModal();
        });
        lightbox.querySelector('button').addEventListener('click', () => lightbox.close());
        lightbox.addEventListener('click', event => {
            if (event.target === lightbox) lightbox.close();
        });
    }

    const unitPriceEl = productPage.querySelector('[data-unit-price]');
    const mobilePriceEl = productPage.querySelector('[data-mobile-price]');
    const totalWrap = productPage.querySelector('[data-total-wrap]');
    const totalPriceEl = productPage.querySelector('[data-total-price]');
    const qtyInput = productPage.querySelector('#product-count');

    function updateTotals() {
        const selected = productPage.querySelector('input[name="FarbictypeId"]:checked');
        if (!selected) return;
        const unitRaw = Number(selected.dataset.priceRaw || 0);
        const formatted = selected.dataset.price || unitRaw.toLocaleString('en-US');
        if (unitPriceEl) unitPriceEl.textContent = formatted;
        if (mobilePriceEl) mobilePriceEl.textContent = formatted;
        const qty = Math.max(1, parseInt(qtyInput?.value || '1', 10) || 1);
        if (totalWrap && totalPriceEl) {
            if (qty > 1 && unitRaw > 0) {
                totalPriceEl.textContent = (unitRaw * qty).toLocaleString('en-US');
                totalWrap.hidden = false;
            } else {
                totalWrap.hidden = true;
            }
        }
    }

    productPage.addEventListener('change', event => {
        if (event.target.name === 'FarbictypeId' || event.target === qtyInput) {
            updateTotals();
        }
    });
    qtyInput?.addEventListener('input', updateTotals);

    for (const btn of productPage.querySelectorAll('.product-stepper button[data-step]')) {
        btn.addEventListener('click', () => {
            if (!qtyInput) return;
            const current = Math.max(1, parseInt(qtyInput.value || '1', 10) || 1);
            qtyInput.value = String(Math.max(1, current + Number(btn.dataset.step)));
            updateTotals();
        });
    }

    // Pill Tabs
    for (const tabBtn of productPage.querySelectorAll('[data-pdp-tab]')) {
        tabBtn.addEventListener('click', () => {
            const target = tabBtn.dataset.pdpTab;
            for (const b of productPage.querySelectorAll('[data-pdp-tab]')) {
                b.setAttribute('aria-selected', String(b === tabBtn));
            }
            for (const panel of productPage.querySelectorAll('.pdp-tab-panel')) {
                panel.hidden = panel.id !== 'pdp-panel-' + target;
            }
        });
    }

    // Compare button
    const compare = productPage.querySelector('[data-compare]');
    compare?.addEventListener('click', async () => {
        compare.disabled = true;
        const status = productPage.querySelector('[data-compare-status]');
        try {
            const response = await fetch(compare.dataset.compare, { method: 'POST' });
            if (!response.ok || !(Number(await response.text()) > 0)) throw new Error();
            const link = productPage.querySelector('[data-comparison-link]');
            link.hidden = false;
            compare.hidden = true;
            status.textContent = 'محصول به لیست مقایسه اضافه شد.';
            link.focus();
        } catch {
            compare.disabled = false;
            status.textContent = 'ثبت محصول در مقایسه انجام نشد. دوباره تلاش کنید.';
        }
    });
}
