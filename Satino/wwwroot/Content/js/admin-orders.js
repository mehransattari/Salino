/* Orders and sales pages of the admin panel: date fields, bulk status, the order window (_OrderModal.cshtml),
   the daily report status change, and the manual order and order line forms. */
(() => {
    'use strict';

    const { el, fmt, esc, has, request, say, fail, ask, flash, showFlash } = window.AdminCore;

    // ---------- Date fields ----------
    if (window.jQuery && jQuery.fn.MdPersianDateTimePicker) {
        document.querySelectorAll('[data-persian-date]').forEach(input =>
            jQuery(input).MdPersianDateTimePicker({ TargetSelector: '#' + input.id, EnglishNumber: true }));
    }

    // ---------- Bulk status on the orders page ----------
    const bulkBar = el('fm-bulk-bar');
    const checks = [...document.querySelectorAll('.fm-row-check')];
    const pageMsg = el('fm-page-msg');

    if (pageMsg) showFlash(pageMsg);

    if (bulkBar && checks.length) {
        const all = el('fm-select-all');
        const status = el('fm-bulk-status');
        const message = el('fm-bulk-msg');
        const submit = bulkBar.querySelector('[type=submit]');
        const chosen = () => checks.filter(c => c.checked);
        const sync = () => {
            const count = chosen().length;
            el('fm-bulk-num').textContent = fmt(count);
            bulkBar.hidden = count === 0;
            all.checked = count === checks.length;
            all.indeterminate = count > 0 && count < checks.length;
            say(message, '');
        };
        all.addEventListener('change', () => { checks.forEach(c => { c.checked = all.checked; }); sync(); });
        checks.forEach(c => c.addEventListener('change', sync));
        el('fm-bulk-clear').addEventListener('click', () => { checks.forEach(c => { c.checked = false; }); sync(); });
        // Browsers restore ticked boxes on back and reload.
        window.addEventListener('pageshow', sync);

        bulkBar.addEventListener('submit', async event => {
            event.preventDefault();
            const rows = chosen();
            const unpaid = rows.filter(c => c.dataset.paid !== '1').length;
            const label = status.selectedOptions[0].text;
            const answer = await ask({
                title: 'تغییر وضعیت سفارش‌ها',
                text: `وضعیت ${fmt(rows.length)} سفارش به «${label}» تغییر کند؟` +
                    (unpaid ? ` ${fmt(unpaid)} سفارش پرداخت نشده است و بدون تأیید شما تغییر نمی‌کند.` : ''),
                check: unpaid ? 'سفارش‌های پرداخت‌نشده هم تغییر کنند' : '',
                ok: 'تغییر وضعیت'
            });
            if (!answer) return;
            submit.disabled = true;
            say(message, 'در حال تغییر وضعیت…');
            try {
                const data = await request('/Admin/FactorMains/ChangeStatuses',
                    [...rows.map(c => ['ids', c.value]), ['status', status.value], ['allowUnpaid', answer.checked]]);
                flash(data.message || `وضعیت ${fmt(data.changed)} سفارش تغییر کرد.` +
                    (data.skippedUnpaid ? ` ${fmt(data.skippedUnpaid)} سفارش پرداخت‌نشده تغییر نکرد.` : ''));
                location.reload();
            } catch (error) {
                fail(message, error);
                submit.disabled = false;
            }
        });
    }

    // ---------- Daily report: change every order of the day ----------
    const dayForm = el('fm-day-status');
    dayForm?.addEventListener('submit', async event => {
        event.preventDefault();
        const label = dayForm.elements.change_statusAllTypeFactorsEnum.selectedOptions[0].text;
        const { count, date, current } = dayForm.dataset;
        const answer = await ask({
            title: `تغییر وضعیت ${fmt(count)} سفارش`,
            text: `وضعیت هر ${fmt(count)} سفارش ${date} که در این گزارش است از «${current}» به «${label}» تغییر کند؟ سفارش‌های صفحه‌های بعدی گزارش هم تغییر می‌کنند.`,
            ok: 'تغییر وضعیت'
        });
        if (!answer) return;
        dayForm.querySelector('[type=submit]').disabled = true;
        dayForm.submit();
    });

    // ---------- Order window ----------
    const modal = el('fm-modal');
    if (modal) {
        const title = el('fm-modal-title');
        const sub = el('fm-modal-sub');
        const loading = el('fm-modal-loading');
        const failure = el('fm-modal-error');
        const statusForm = el('fm-status-form');
        const statusSelect = el('fm-status-select');
        const trackingForm = el('fm-tracking-form');
        const trackingInput = el('fm-tracking-input');
        const invoice = el('fm-invoice-preview');
        const tabs = [...modal.querySelectorAll('[role=tab]')];
        const panes = [...modal.querySelectorAll('[role=tabpanel]')];
        let current = 0;      // id of the open order
        let order = null;     // its data, null until loaded
        let invoiceId = 0;    // order whose invoice is in the preview

        const showTab = (name, focus) => {
            tabs.forEach(tab => {
                const active = tab.dataset.modalTab === name;
                tab.setAttribute('aria-selected', String(active));
                tab.tabIndex = active ? 0 : -1;
                if (active && focus) tab.focus();
            });
            panes.forEach(pane => { pane.hidden = !order || pane.dataset.modalPane !== name; });
            if (order && name === 'invoice') loadInvoice();
        };
        const activeTab = () => tabs.find(t => t.getAttribute('aria-selected') === 'true').dataset.modalTab;

        tabs.forEach((tab, index) => {
            tab.addEventListener('click', () => showTab(tab.dataset.modalTab));
            tab.addEventListener('keydown', event => {
                // RTL: the next tab is on the left.
                const step = { ArrowLeft: 1, ArrowRight: -1 }[event.key];
                if (!step) return;
                event.preventDefault();
                showTab(tabs[(index + step + tabs.length) % tabs.length].dataset.modalTab, true);
            });
        });

        modal.querySelectorAll('[data-close-modal]').forEach(b => b.addEventListener('click', () => modal.close()));
        modal.addEventListener('click', event => { if (event.target === modal) modal.close(); });
        modal.addEventListener('close', () => { if (modal.open) return; document.body.classList.remove('drawer-open'); current = 0; });

        document.addEventListener('click', event => {
            const opener = event.target.closest('[data-open-order]');
            if (!opener || event.ctrlKey || event.metaKey || event.shiftKey) return;
            event.preventDefault();
            open(Number(opener.dataset.openOrder), opener.dataset.tab || 'details');
        });

        async function open(id, tab) {
            current = id;
            order = null;
            invoiceId = 0;
            title.textContent = 'جزئیات سفارش';
            sub.textContent = '';
            loading.hidden = false;
            say(failure, '');
            say(statusForm.querySelector('.fm-inline-msg'), '');
            say(trackingForm.querySelector('.fm-inline-msg'), '');
            showTab(tab);
            el('fm-print-direct').href = '/Admin/FactorMains/ReportFactorsPrint/' + id;
            document.body.classList.add('drawer-open');
            if (!modal.open) modal.showModal();
            try {
                const data = await request('/Admin/FactorMains/GetOrderModalData?id=' + id);
                if (id !== current) return;
                order = data.order;
                render(data);
                showTab(activeTab());
            } catch (error) {
                if (id === current) fail(failure, error);
            } finally {
                if (id === current) loading.hidden = true;
            }
        }

        const rows = pairs => pairs.map(([name, value]) => `<dt>${name}</dt><dd>${value}</dd>`).join('');
        const code = value => `<bdi>${esc(has(value) ? value : '—')}</bdi>`;

        function render(data) {
            const o = data.order;
            const items = data.details || [];
            const shipping = Math.max(0, o.sumAllPrice - o.amount + o.discount);
            title.textContent = 'سفارش ' + o.factorNumber;
            sub.innerHTML = [o.username, o.dateCreate, o.time].filter(has).map(part => `<bdi>${esc(part)}</bdi>`).join(' · ');
            statusSelect.value = String(o.statusValue);
            if (statusSelect.selectedIndex < 0) statusSelect.value = '';
            trackingInput.value = o.postNumber || '';

            el('fm-details-grid').innerHTML = `
                <section class="fm-info-card"><h3>خریدار و ارسال</h3><dl>${rows([
                    ['نام', `${esc(o.username)} <small>(${esc(o.roleTitle)})</small>`],
                    ['موبایل', code(o.userMobile)],
                    ['استان و شهر', esc([o.ostan, o.city].filter(has).join('، ') || '—')],
                    ['نشانی', esc(o.address)],
                    ['کد پستی', code(o.postalCode)],
                    ['روش ارسال', esc(o.typeSendPostName)]
                ])}</dl></section>
                <section class="fm-info-card"><h3>مبلغ و پرداخت</h3><dl>${rows([
                    ['جمع کالاها', fmt(o.amount) + ' تومان'],
                    ['تخفیف', fmt(o.discount) + ' تومان'],
                    ['هزینهٔ ارسال', fmt(shipping) + ' تومان'],
                    ['مبلغ نهایی', `<strong class="fm-total">${fmt(o.sumAllPrice)} تومان</strong>`],
                    ['پرداخت', o.isPaid
                        ? '<span class="fm-pill fm-pill--ok"><i class="fa fa-check" aria-hidden="true"></i>پرداخت‌شده</span>'
                        : '<span class="fm-pill fm-pill--danger"><i class="fa fa-times" aria-hidden="true"></i>پرداخت‌نشده</span>'],
                    ['شماره پرداخت', code(o.paymentNumber)],
                    ['شماره مرجع بانکی', code(o.rrn)]
                ])}</dl></section>`;

            el('fm-items-list').innerHTML = items.map(d => {
                const type = d.variantSummary || (has(d.farbicTypeName) ? d.farbicTypeName : '');
                return `<li>
                    <div><strong>${esc(d.productName)}</strong>${type ? `<span>${esc(type)}</span>` : ''}
                        <small>${has(d.codeKala) ? `کد <bdi>${esc(d.codeKala)}</bdi>` : ''}${has(d.groupTitle) ? ` · ${esc(d.groupTitle)}` : ''}</small></div>
                    <div><span>${fmt(d.detailCount)} عدد × ${fmt(d.detailPrice)}</span><strong>${fmt(d.sumPrice)} تومان</strong></div>
                </li>`;
            }).join('') || '<li>برای این سفارش کالایی ثبت نشده است.</li>';
            el('fm-items-note').innerHTML = o.isPaid
                ? '<i class="fa fa-lock" aria-hidden="true"></i> سفارش پرداخت شده است و اقلام آن قابل تغییر نیست.'
                : `<a class="btn btn-default" href="/Admin/FactorDetails/Index/${o.id}">ویرایش اقلام</a>`;
        }

        // The invoice markup lives only in _OrderInvoice.cshtml, so the preview is read from the invoice page.
        async function loadInvoice() {
            const id = current;
            if (invoiceId === id) return;
            invoiceId = id;
            say(invoice, 'در حال آماده‌سازی فاکتور…');
            try {
                const res = await fetch('/Admin/FactorMains/ReportFactors/' + id);
                const found = new DOMParser().parseFromString(await res.text(), 'text/html').querySelector('.fm-invoice');
                if (!res.ok || !found) throw new Error();
                if (id === current) { say(invoice, ' '); invoice.replaceChildren(document.importNode(found, true)); }
            } catch {
                if (id !== current) return;
                invoiceId = 0;
                fail(invoice, Object.assign(new Error('فاکتور باز نشد. دوباره وارد شوید و صفحه را تازه کنید.'), { login: true }));
            }
        }

        async function save(form, url, fields, done) {
            const button = form.querySelector('[type=submit]');
            const message = form.querySelector('.fm-inline-msg');
            const id = current;
            button.disabled = true;
            say(message, 'در حال ذخیره…');
            try {
                const data = await request(url, fields);
                if (id !== current) return;
                invoiceId = 0;
                done(data);
                say(message, 'ذخیره شد.', 'success');
            } catch (error) {
                if (id !== current) return;
                if (error.data?.needsConfirm) { say(message, ''); return error.data; }
                fail(message, error);
            } finally {
                button.disabled = false;
            }
        }

        statusForm.addEventListener('submit', async event => {
            event.preventDefault();
            const id = current;
            const option = statusSelect.selectedOptions[0];
            // Cancelled: show the status that is really saved.
            const undo = () => { if (id === current) statusSelect.value = String(order.statusValue); };
            const send = allowUnpaid => save(statusForm, '/Admin/FactorMains/ChangeOrderStatus',
                { id, status: option.value, allowUnpaid }, () => {
                    if (id === current && order) order.statusValue = option.value;
                    document.querySelectorAll(`[data-row-status="${id}"]`).forEach(pill => {
                        pill.className = 'fm-pill fm-pill--' + option.dataset.tone;
                        pill.innerHTML = `<i class="fa fa-${option.dataset.icon}" aria-hidden="true"></i><span>${esc(option.text)}</span>`;
                    });
                });
            const confirmUnpaid = text => ask({
                title: 'این سفارش پرداخت نشده است',
                text: text || `وضعیت سفارش پرداخت‌نشده به «${option.text}» تغییر کند؟`,
                ok: 'با وجود پرداخت‌نشدن تغییر کند'
            });
            if (!order.isPaid) {
                if (await confirmUnpaid()) send(true); else undo();
                return;
            }
            const refused = await send(false);
            if (!refused) return;
            if (await confirmUnpaid(refused.message)) send(true); else undo();
        });

        trackingForm.addEventListener('submit', event => {
            event.preventDefault();
            save(trackingForm, '/Admin/FactorMains/SetTrackingNumber', { id: current, postNumber: trackingInput.value.trim() },
                data => { trackingInput.value = data.postNumber || ''; });
        });
    }

    // ---------- Manual order form ----------
    const orderForm = el('fm-order-form');
    if (orderForm) {
        const total = () => {
            const shipping = orderForm.querySelector('[data-shipping]').selectedOptions[0];
            el('fm-order-total').textContent = fmt(Number(orderForm.querySelector('[data-items-total]').value) + Number(shipping?.dataset.price || 0));
        };
        orderForm.addEventListener('input', total);
        orderForm.addEventListener('submit', () => { orderForm.querySelector('[type=submit]').disabled = true; });
        window.addEventListener('pageshow', () => { orderForm.querySelector('[type=submit]').disabled = false; total(); });
    }

    // ---------- Order line form ----------
    const lineForm = el('fm-line-form');
    if (lineForm) {
        const products = JSON.parse(el('fm-line-products').textContent);
        const field = name => lineForm.elements[name];
        const product = field('ProductId');
        const type = el('fm-line-type');
        const search = el('fm-line-search');
        const options = [...product.options];
        const normal = s => s.toLowerCase().replace(/ي/g, 'ی').replace(/ك/g, 'ک').replace(/\u200c/g, ' ')
            .replace(/[۰-۹]/g, d => '۰۱۲۳۴۵۶۷۸۹'.indexOf(d));
        // The saved line, so editing keeps its type and price even if the product changed since.
        const saved = {
            id: product.value, FarbicTypeId: field('FarbicTypeId').value, VariantId: field('VariantId').value,
            FabricName: field('FarbicTypeName').value, Summary: field('VariantSummary').value,
            Price: field('DetailPrice').value, name: field('ProductName').value
        };
        let types = [];

        const sum = () => {
            const value = Number(field('DetailCount').value) * Number(field('DetailPrice').value);
            field('SumPrice').value = value;
            el('fm-line-sum').textContent = fmt(value);
        };
        const pickType = keepPrice => {
            const chosen = types[type.value] || {};
            field('FarbicTypeId').value = chosen.FarbicTypeId || 0;
            field('FarbicTypeName').value = chosen.FabricName || '';
            field('VariantId').value = chosen.VariantId || '';
            field('VariantSummary').value = chosen.Summary || '';
            if (!keepPrice && chosen.Price != null) field('DetailPrice').value = chosen.Price;
            sum();
        };
        const pickProduct = first => {
            const found = products.find(p => String(p.Id) === product.value);
            types = found ? [...found.Types] : [];
            let selected = types.length === 1 ? 0 : -1;
            if (saved.id > 0 && product.value === saved.id && (saved.FabricName || saved.Summary)) {
                selected = types.findIndex(t => String(t.VariantId || '') === saved.VariantId && String(t.FarbicTypeId) === saved.FarbicTypeId);
                if (selected < 0) { types.unshift(saved); selected = 0; }
            }
            type.replaceChildren(new Option(product.value ? (types.length ? 'انتخاب نوع' : 'برای این کالا نوعی تعریف نشده است') : 'اول کالا را انتخاب کنید', ''),
                ...types.map((t, i) => new Option(`${t.Summary || t.FabricName}، ${fmt(t.Price)} تومان`, i, false, i === selected)));
            type.disabled = !types.length;
            field('ProductName').value = found ? found.Name : product.value === saved.id ? saved.name : '';
            pickType(first && saved.id > 0);
        };

        search.addEventListener('input', () => {
            const words = normal(search.value).split(/\s+/).filter(Boolean);
            const keep = product.value;
            const shown = options.filter(o => !o.value || words.every(w => normal(o.text).includes(w)));
            const selected = options.find(o => o.value === keep);
            product.replaceChildren(...(keep && !shown.includes(selected) ? [...shown, selected] : shown));
            product.value = keep;
            const count = shown.length - 1;
            el('fm-line-found').textContent = words.length ? (count ? `${fmt(count)} کالا پیدا شد.` : 'کالایی با این نام یا کد پیدا نشد.') : '';
        });
        search.addEventListener('keydown', event => { if (event.key === 'Enter') event.preventDefault(); });
        product.addEventListener('change', () => pickProduct(false));
        type.addEventListener('change', () => pickType(false));
        field('DetailCount').addEventListener('input', sum);
        field('DetailPrice').addEventListener('input', sum);
        lineForm.addEventListener('submit', () => { lineForm.querySelector('[type=submit]').disabled = true; });
        window.addEventListener('pageshow', () => { lineForm.querySelector('[type=submit]').disabled = false; });
        pickProduct(true);
    }
})();
