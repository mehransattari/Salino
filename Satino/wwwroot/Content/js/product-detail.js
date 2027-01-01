const productPage = document.querySelector('.product-page');

if (productPage) {
    const photo = productPage.querySelector('.product-photo');
    const mainPhoto = { full: photo?.getAttribute('href'), mobile: photo?.querySelector('source')?.getAttribute('srcset') };
    const lightbox = productPage.querySelector('dialog');

    function showPhoto(full, mobile) {
        if (!photo) return;
        photo.href = full;
        const source = photo.querySelector('source');
        if (source) source.srcset = mobile;
        photo.querySelector('img').src = full;
    }

    for (const thumb of productPage.querySelectorAll('.product-thumbs button')) {
        thumb.addEventListener('click', () => {
            const active = productPage.querySelector('.product-thumbs [aria-pressed="true"]');
            if (active) active.setAttribute('aria-pressed', 'false');
            thumb.setAttribute('aria-pressed', 'true');
            showPhoto(thumb.dataset.full, thumb.dataset.mobile);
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

    // Products sold by variant: the choices always point at one real variant.
    const variantData = productPage.querySelector('[data-variants]');
    const variants = variantData ? JSON.parse(variantData.textContent) : [];
    const buyStatus = productPage.querySelector('[data-buy-status]');
    let variant = null;

    function selectVariant(next, changedKey) {
        const before = variant;
        variant = next;
        productPage.querySelector('[data-variant-id]').value = next.available ? next.id : '';
        const moved = [];
        for (const group of productPage.querySelectorAll('[data-choice]')) {
            const key = group.dataset.choice;
            for (const input of group.querySelectorAll('input')) {
                input.checked = input.value === next[key];
                // Dimmed: choosing it needs another choice to change too, or it is sold out.
                const fits = variants.some(v => v.available && v[key] === input.value
                    && [...productPage.querySelectorAll('[data-choice]')].every(g => g === group || v[g.dataset.choice] === next[g.dataset.choice]));
                input.parentElement.classList.toggle('is-off', !fits);
            }
            if (before && key !== changedKey && before[key] !== next[key]) {
                moved.push(`${group.querySelector('legend').textContent.trim()} به «${next[key]}» تغییر کرد`);
            }
        }

        if (qtyInput) {
            if (next.stock > 0) {
                qtyInput.max = next.stock;
                if (Number(qtyInput.value) > next.stock) qtyInput.value = next.stock;
            } else {
                qtyInput.removeAttribute('max');
            }
        }
        const buy = productPage.querySelector('button.product-buy');
        if (buy) buy.disabled = !next.available;
        const full = productPage.querySelector('[data-full-price]');
        full.hidden = next.price >= next.full;
        full.textContent = next.full.toLocaleString('en-US');

        if (before || !buyStatus.textContent.trim()) {
            if (!next.available) moved.push('این انتخاب ناموجود است');
            else if (next.stock > 0 && next.stock <= 5) moved.push(`فقط ${next.stock} عدد مانده است`);
            buyStatus.textContent = moved.length ? moved.join('؛ ') + '.' : '';
        }
        if (next.image) showPhoto(next.image, next.image);
        else if (before?.image) showPhoto(mainPhoto.full, mainPhoto.mobile);
        updateTotals();
    }

    // The closest variant that has the new choice: keep the other choices, prefer one that is in stock.
    function chooseVariant(key, value) {
        const kept = v => Object.keys(v).filter(k => ['type', 'fabric', 'size', 'color'].includes(k) && v[k] === variant[k]).length;
        const matches = variants.filter(v => v[key] === value);
        matches.sort((a, b) => kept(b) - kept(a) || b.available - a.available);
        selectVariant(matches[0], key);
    }

    function updateTotals() {
        const fabric = productPage.querySelector('input[name="FarbictypeId"]:checked');
        const unitRaw = variant ? variant.price : Number(fabric?.dataset.priceRaw || 0);
        if (!unitRaw) return;
        const formatted = unitRaw.toLocaleString('en-US');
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
        const choice = event.target.closest('[data-choice]');
        if (choice) chooseVariant(choice.dataset.choice, event.target.value);
        else if (event.target.name === 'FarbictypeId' || event.target === qtyInput) {
            updateTotals();
        }
    });
    qtyInput?.addEventListener('input', updateTotals);

    for (const btn of productPage.querySelectorAll('.product-stepper button[data-step]')) {
        btn.addEventListener('click', () => {
            if (!qtyInput) return;
            const current = Math.max(1, parseInt(qtyInput.value || '1', 10) || 1);
            qtyInput.value = String(Math.min(Number(qtyInput.max) || Infinity, Math.max(1, current + Number(btn.dataset.step))));
            updateTotals();
        });
    }

    if (variants.length && variantData.closest('form')) {
        // The cheapest choice first, as on the product cards.
        selectVariant(variants.filter(v => v.available).reduce((best, v) => v.price < best.price ? v : best));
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

    // Wishlist: this product's own button and the hearts on the related cards
    for (const button of productPage.querySelectorAll('[data-wish-btn]')) {
        button.addEventListener('click', async () => {
            button.disabled = true;
            const status = productPage.querySelector('[data-compare-status]');
            try {
                const response = await fetch('/Product/ToggleWishlist?productId=' + button.dataset.wishBtn, { method: 'POST' });
                if (!response.ok) throw new Error();
                const result = await response.json();
                if (result.requiresLogin) {
                    location.href = '/User/login?returnUrl=' + encodeURIComponent(location.pathname);
                    return;
                }
                button.classList.toggle('is-active', result.saved);
                button.setAttribute('aria-pressed', String(result.saved));
                button.querySelector('i').className = 'fa ' + (result.saved ? 'fa-heart' : 'fa-heart-o');
                status.textContent = result.saved ? 'به علاقه‌مندی‌ها اضافه شد.' : 'از علاقه‌مندی‌ها برداشته شد.';
            } catch {
                status.textContent = 'ثبت علاقه‌مندی انجام نشد. دوباره تلاش کنید.';
            }
            button.disabled = false;
        });
    }

    // The quick-buy bar steps aside while the real buy button or the wholesale table is in view.
    const mobileBar = productPage.querySelector('.pdp-mobile-bar');
    if (mobileBar) {
        const inView = new Set();
        const observer = new IntersectionObserver(entries => {
            for (const entry of entries) inView[entry.isIntersecting ? 'add' : 'delete'](entry.target);
            mobileBar.classList.toggle('is-away', inView.size > 0);
        });
        for (const target of productPage.querySelectorAll('.product-buy, #wholesale')) observer.observe(target);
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
