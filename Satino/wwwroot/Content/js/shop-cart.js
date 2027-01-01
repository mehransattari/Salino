(() => {
    const page = document.querySelector('[data-sc-page]');
    if (!page) return;

    const fmt = (n) => Number(n || 0).toLocaleString('en-US');
    const countAllEl = page.querySelector('[data-sc-count]');
    const subtotalEl = page.querySelector('[data-sc-subtotal]');
    const shippingEl = page.querySelector('[data-sc-shipping]');
    const grandEl = page.querySelector('[data-sc-grand]');
    const statusEl = page.querySelector('[data-sc-status]');
    const checkoutBtn = page.querySelector('[data-sc-checkout]');
    const sendTypeHidden = page.querySelector('[data-sc-sendtype-hidden]');
    const promoText = page.querySelector('[data-sc-promo-text]');
    const promoPct = page.querySelector('[data-sc-promo-pct]');
    const promoFill = page.querySelector('[data-sc-promo-fill]');
    const freeThreshold = Number(page.dataset.freeThreshold || 0);

    const setStatus = (msg) => { if (statusEl) statusEl.textContent = msg; };

    function getSelectedSendType() {
        const checked = page.querySelector('input[name="sc-sendtype"]:checked');
        return checked ? { id: Number(checked.value), cost: Number(checked.dataset.cost || 0) } : { id: 0, cost: 0 };
    }

    function applyServerTotals(data) {
        if (data.empty) {
            window.location.reload();
            return;
        }
        // The page is drawn either with shipping methods or with the free-shipping note: redraw when that changes.
        if (data.freeShipping !== Boolean(page.querySelector('.sc-free-box'))) {
            window.location.reload();
            return;
        }
        if (countAllEl) countAllEl.textContent = String(data.countAll);
        window.SatinoUI?.updateCartHeader(data.countAll);
        if (subtotalEl) subtotalEl.textContent = fmt(data.subtotal);
        if (shippingEl) shippingEl.textContent = data.freeShipping ? 'رایگان' : (data.shipping > 0 ? fmt(data.shipping) + ' تومان' : 'پس از انتخاب');
        if (grandEl) grandEl.textContent = fmt(data.grandTotal);

        if (freeThreshold > 0 && promoFill && promoText && promoPct) {
            const pct = Math.min(100, Math.round((data.countAll / freeThreshold) * 100));
            promoFill.style.width = pct + '%';
            promoPct.textContent = pct + '%';
            const left = Math.max(0, freeThreshold - data.countAll);
            promoText.textContent = left === 0
                ? 'تبریک! ارسال سفارش شما رایگان شد.'
                : `فقط ${left} عدد دیگر تا ارسال رایگان سفارش!`;
        }

        for (const line of (data.lines || [])) {
            const vid = Number(line.variantId || 0);
            const card = page.querySelector(`[data-sc-item][data-fp="${line.farbicTypeProductId}"][data-variant-id="${vid}"][data-color="${line.colorId ?? ''}"]`);
            if (!card) continue;
            const qtyEl = card.querySelector('[data-sc-qty]');
            const unitEl = card.querySelector('[data-sc-unit]');
            const totalEl = card.querySelector('[data-sc-line-total]');
            if (qtyEl) qtyEl.textContent = String(line.count);
            if (unitEl) unitEl.textContent = fmt(line.unitPrice);
            if (totalEl) totalEl.textContent = fmt(line.lineTotal);
            const off = line.unitPrice * line.count - line.lineTotal;
            card.querySelector('[data-sc-line-off]').textContent = fmt(off);
            card.querySelector('[data-sc-line-offer]').hidden = off <= 0;
        }
    }

    // Immediate optimistic UI calculation + authoritative server sync
    function previewOptimistic() {
        let subtotal = 0;
        let countAll = 0;
        page.querySelectorAll('[data-sc-item]').forEach(card => {
            const qty = Number(card.querySelector('[data-sc-qty]')?.textContent || 0);
            const unit = Number(card.dataset.unit || 0);
            const lineTotal = qty * unit;
            countAll += qty;
            subtotal += lineTotal;
            const t = card.querySelector('[data-sc-line-total]');
            if (t) t.textContent = fmt(lineTotal);
        });
        const send = getSelectedSendType();
        const isFree = freeThreshold > 0 && countAll >= freeThreshold;
        const shipping = isFree ? 0 : send.cost;
        page.querySelectorAll('input[name="sc-sendtype"]').forEach(radio => { radio.required = !isFree; });
        if (countAllEl) countAllEl.textContent = String(countAll);
        if (subtotalEl) subtotalEl.textContent = fmt(subtotal);
        if (shippingEl) shippingEl.textContent = isFree ? 'رایگان' : (shipping > 0 ? fmt(shipping) + ' تومان' : 'پس از انتخاب');
        if (grandEl) grandEl.textContent = fmt(subtotal + shipping);
    }

    async function syncServer(fp, variantId, colorId, count) {
        const send = getSelectedSendType();
        if (sendTypeHidden) sendTypeHidden.value = send.id > 0 ? String(send.id) : '';
        try {
            const res = await fetch('/Product/UpdateCartItemAjax', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    farbicTypeProductId: fp,
                    variantId: variantId > 0 ? variantId : null,
                    colorId: colorId === '' ? null : Number(colorId),
                    count,
                    sendTypeId: send.id > 0 ? send.id : null
                })
            });
            if (!res.ok) throw new Error();
            const data = await res.json();
            applyServerTotals(data);
            setStatus(data.warning || '');
            return true;
        } catch {
            setStatus('خطا در به‌روزرسانی قیمت از سرور.');
            return false;
        }
    }

    // + / - buttons
    page.querySelectorAll('[data-sc-item]').forEach(card => {
        const fp = Number(card.dataset.fp);
        const variantId = Number(card.dataset.variantId || 0);
        const color = card.dataset.color ?? '';
        const qtyEl = card.querySelector('[data-sc-qty]');

        card.querySelectorAll('[data-sc-step]').forEach(btn => {
            btn.addEventListener('click', () => {
                const current = Math.max(1, Number(qtyEl?.textContent || 1));
                const next = Math.max(1, current + Number(btn.dataset.scStep));
                if (next === current) return;
                if (qtyEl) qtyEl.textContent = String(next);
                previewOptimistic();
                syncServer(fp, variantId, color, next);
            });
        });

        card.querySelector('[data-sc-remove]')?.addEventListener('click', async () => {
            window.SatinoUI?.showLoader('در حال به‌روزرسانی سبد خرید...');
            card.style.opacity = '0.5';
            const ok = await syncServer(fp, variantId, color, 0);
            if (ok) {
                card.remove();
            } else {
                card.style.opacity = '';
            }
            window.SatinoUI?.hideLoader();
        });
    });

    // Shipping radio selection
    page.querySelectorAll('input[name="sc-sendtype"]').forEach(radio => {
        radio.addEventListener('change', () => {
            if (sendTypeHidden) sendTypeHidden.value = radio.value;
            if (checkoutBtn) checkoutBtn.disabled = false;
            previewOptimistic();
            syncServer(0, 0, '', 0);
        });
    });

    // Set initial shipping selection state
    const initialSend = getSelectedSendType();
    if (sendTypeHidden) sendTypeHidden.value = initialSend.id > 0 ? String(initialSend.id) : '';
})();
