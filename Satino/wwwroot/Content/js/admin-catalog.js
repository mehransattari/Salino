/* The product list (bulk jobs, quick price and stock) and the short lists of fabrics, colours, sizes and categories. */
(() => {
    'use strict';

    const { number, el, fmt, esc, request, say, fail, ask, flash, showFlash } = window.AdminCore;
    showFlash(el('fm-page-msg'));

    // ---------- Product list: bulk jobs ----------
    const bulk = el('pc-bulk');
    const checks = [...document.querySelectorAll('.fm-row-check')];

    if (bulk && checks.length) {
        const all = el('pc-select-all');
        const job = el('pc-bulk-job');
        const message = el('pc-bulk-msg');
        const values = [...bulk.querySelectorAll('[data-value-for]')];
        const chosen = () => checks.filter(c => c.checked);
        const sync = () => {
            const count = chosen().length;
            el('pc-bulk-num').textContent = fmt(count);
            bulk.hidden = count === 0;
            all.checked = count === checks.length;
            all.indeterminate = count > 0 && count < checks.length;
            say(message, '');
        };
        const field = () => job.selectedOptions[0].dataset.field;
        const showField = () => values.forEach(v => { v.hidden = v.dataset.valueFor !== field(); });
        all.addEventListener('change', () => { checks.forEach(c => { c.checked = all.checked; }); sync(); });
        checks.forEach(c => c.addEventListener('change', sync));
        el('pc-bulk-clear').addEventListener('click', () => { checks.forEach(c => { c.checked = false; }); sync(); });
        job.addEventListener('change', showField);
        // Browsers restore ticked boxes and choices on back and reload.
        window.addEventListener('pageshow', () => { sync(); showField(); });

        bulk.addEventListener('submit', async event => {
            event.preventDefault();
            const ids = chosen().map(c => c.value);
            const input = values.find(v => v.dataset.valueFor === field());
            let value = input?.value ?? '';
            let detail = input?.selectedOptions?.[0]?.text;
            if (field() === 'percent') {
                const [direction, amount] = input.querySelectorAll('select, input');
                const percent = number(amount.value);
                if (!percent) { say(message, 'درصد را وارد کنید.', 'danger'); amount.focus(); return; }
                value = percent * direction.value;
                detail = `${fmt(percent)} درصد ${direction.selectedOptions[0].text}. قیمت‌ها به هزار تومان گرد می‌شوند و قیمت حراج هم عوض می‌شود`;
            }
            const title = job.selectedOptions[0].text;
            if (!await ask({ title, text: `${title} برای ${fmt(ids.length)} محصول${detail ? ` (${detail})` : ''} انجام شود؟`, ok: 'انجام' })) return;
            const button = bulk.querySelector('[type=submit]');
            button.disabled = true;
            say(message, 'در حال انجام…');
            try {
                const data = await request('/Admin/Products/Bulk', [...ids.map(id => ['ids', id]), ['job', job.value], ['value', value]]);
                flash(data.message);
                location.reload();
            } catch (error) {
                fail(message, error);
                button.disabled = false;
            }
        });
    }

    // ---------- Product list: copy ----------
    document.querySelectorAll('[data-copy]').forEach(button => button.addEventListener('click', async () => {
        if (!await ask({ title: 'کپی محصول', text: `از «${button.dataset.name}» یک پیش‌نویس تازه ساخته شود؟ کد، SKU، عنوان سئو و موجودی را بعد خودتان وارد می‌کنید.`, ok: 'ساخت کپی' })) return;
        button.disabled = true;
        try {
            const data = await request('/Admin/Products/Copy', [['id', button.dataset.copy]]);
            flash(data.message);
            location.href = `/Admin/Products/Edit/${data.id}`;
        } catch (error) {
            fail(el('fm-page-msg'), error);
            el('fm-page-msg').scrollIntoView({ block: 'center' });
            button.disabled = false;
        }
    }));

    // ---------- Product list: quick edit ----------
    const quick = el('pc-quick');
    if (quick) {
        const form = el('pc-quick-form');
        const message = el('pc-quick-msg');
        const save = form.querySelector('[type=submit]');
        let rows = [];
        let id = 0;

        document.querySelectorAll('[data-quick]').forEach(button => button.addEventListener('click', async () => {
            id = Number(button.dataset.quick);
            rows = [];
            form.reset();
            save.disabled = true;
            el('pc-quick-rows').innerHTML = '';
            say(message, 'در حال دریافت…');
            quick.showModal();
            try {
                const data = await request(`/Admin/Products/Quick/${id}`);
                if (data.product.id !== id) return;
                el('pcq-name').value = data.product.name ?? '';
                el('pcq-code').value = data.product.code ?? '';
                el('pcq-group').value = data.product.groupId;
                el('pcq-publish').checked = data.product.publish;
                el('pcq-publish').disabled = data.archived;
                rows = data.variants;
                el('pc-quick-rows').innerHTML = rows.length ? `<table class="pc-variants pc-variants--quick"><thead><tr><th>تنوع</th><th>قیمت (تومان)</th><th>قیمت حراج</th><th>موجودی</th></tr></thead><tbody>${
                    rows.map(({ row, title }) => `<tr><td data-label="تنوع">${esc(title)}${row.active ? '' : ' <small>(غیرفعال)</small>'}</td>${
                        [['price', 'قیمت'], ['discount', 'قیمت حراج'], ['stock', 'موجودی']].map(([key, label]) =>
                            `<td data-label="${label}"><input class="form-control" data-number data-key="${key}" inputmode="numeric" value="${row[key] === null ? '' : fmt(row[key])}" aria-label="${label} ${esc(title)}"${key === 'stock' ? ' placeholder="نامحدود"' : ''} /></td>`).join('')
                    }</tr>`).join('')}</tbody></table>` : '<p class="fm-hint">این محصول تنوع ندارد و با قیمت پارچه فروخته می‌شود. برای ساخت تنوع، صفحهٔ ویرایش را باز کنید.</p>';
                say(message, '');
                save.disabled = false;
            } catch (error) { fail(message, error); }
        }));
        quick.querySelectorAll('[data-close]').forEach(b => b.addEventListener('click', () => quick.close()));

        form.addEventListener('submit', async event => {
            event.preventDefault();
            const lines = el('pc-quick-rows').querySelectorAll('tbody tr');
            const variants = rows.map(({ row }, i) => {
                const read = key => number(lines[i].querySelector(`[data-key=${key}]`).value);
                return { ...row, price: read('price') ?? 0, discount: read('discount'), stock: read('stock') };
            });
            if (variants.some(v => [v.price, v.discount, v.stock].some(Number.isNaN))) { say(message, 'قیمت و موجودی را فقط با عدد بنویسید.', 'danger'); return; }
            save.disabled = true;
            say(message, 'در حال ذخیره…');
            try {
                const data = await request('/Admin/Products/QuickSave', JSON.stringify({
                    id, name: el('pcq-name').value, code: el('pcq-code').value, groupId: Number(el('pcq-group').value), publish: el('pcq-publish').checked, variants
                }));
                flash(data.message);
                location.reload();
            } catch (error) {
                fail(message, error);
                save.disabled = false;
            }
        });
    }

    // ---------- Stock ----------
    document.querySelectorAll('form[data-stock]').forEach(form => form.addEventListener('submit', async event => {
        event.preventDefault();
        const message = form.querySelector('.fm-inline-msg');
        const button = form.querySelector('[type=submit]');
        const quantity = number(form.elements.quantity.value), limit = number(form.elements.limit.value);
        if ([quantity, limit].some(Number.isNaN)) { say(message, 'فقط عدد بنویسید.', 'danger'); return; }
        button.disabled = true;
        try {
            const data = await request('/Admin/Stock/Save', [['id', form.dataset.stock], ['quantity', quantity ?? ''], ['limit', limit ?? ''],
                ['version', form.dataset.version], ['note', form.elements.note.value]]);
            form.dataset.version = data.version;
            form.elements.note.value = '';
            say(message, data.message, 'success');
        } catch (error) { fail(message, error); }
        button.disabled = false;
    }));

    // ---------- Fabrics, colours, sizes, types, categories, occasions ----------
    const list = el('pc-list');
    if (!list) return;
    const kind = list.dataset.kind;
    const saveUrl = { fabric: 'SaveFabric', color: 'SaveColor', group: 'SaveGroup', occasion: 'SaveOccasion' }[kind] || 'RenameText';
    const post = (action, fields) => request(`/Admin/CatalogLists/${action}`, fields);

    list.addEventListener('submit', async event => {
        event.preventDefault();
        const form = event.target;
        const item = form.closest('li');
        const message = form.querySelector('.fm-inline-msg');
        const button = form.querySelector('[type=submit]');
        const fields = new FormData(form);
        if (fields.has('price')) {
            const price = number(fields.get('price'));
            if (price === null || Number.isNaN(price)) { say(message, 'قیمت پایه را با عدد وارد کنید.', 'danger'); return; }
            fields.set('price', price);
        }
        if (fields.get('file')?.size === 0) fields.delete('file');
        if (saveUrl === 'RenameText') { fields.set('kind', kind); fields.set('old', item.dataset.old); }
        else fields.set('id', item.dataset.id);
        button.disabled = true;
        say(message, 'در حال ذخیره…');
        try {
            const data = await post(saveUrl, fields);
            // A new row, a new picture or a merged name changes more than this line.
            if (item.dataset.id === '0' || fields.has('file')) { flash(data.message); location.reload(); return; }
            say(message, data.message, 'success');
        } catch (error) { fail(message, error); }
        button.disabled = false;
    });

    list.addEventListener('input', event => {
        if (event.target.type === 'color') {
            const box = event.target.closest('.pc-hex');
            box.querySelector('[name=hex]').value = event.target.value;
            box.querySelector('small').textContent = event.target.value;
        }
    });
    list.addEventListener('change', event => {
        if (event.target.type !== 'file' || !event.target.files[0]) return;
        const box = event.target.closest('.pc-group-image');
        box.querySelector('.pc-thumb').replaceWith(Object.assign(document.createElement('img'), { className: 'pc-thumb', alt: '', src: URL.createObjectURL(event.target.files[0]) }));
        say(event.target.form.querySelector('.fm-inline-msg'), 'عکس انتخاب شد. برای ثبت، ذخیره را بزنید.');
    });

    list.addEventListener('click', async event => {
        const button = event.target.closest('button[data-delete], button[data-apply-price], button[data-move]');
        if (!button) return;
        const item = button.closest('li');
        const id = item.dataset.id;
        const message = item.querySelector('.fm-inline-msg');
        const name = item.dataset.old;

        if (button.dataset.move) {
            const other = button.dataset.move === '1' ? item.nextElementSibling : item.previousElementSibling;
            if (!other || other.classList.contains('pc-list-new')) return;
            if (button.dataset.move === '1') other.after(item); else other.before(item);
            button.focus();
            try {
                await post('Order', [['kind', kind], ...[...list.children].filter(li => li.dataset.id !== '0').map(li => ['ids', li.dataset.id])]);
                say(message, 'ترتیب ذخیره شد.', 'success');
            } catch (error) { fail(message, error); }
            return;
        }
        const remove = 'delete' in button.dataset;
        const answer = await ask(remove
            ? { title: 'حذف', text: `«${name}» حذف شود؟`, ok: 'حذف' }
            : { title: 'اعمال قیمت پایه', text: `قیمت همهٔ تنوع‌های «${name}» برابر قیمت پایهٔ ذخیره‌شدهٔ آن شود؟ قیمت‌هایی که جدا وارد شده‌اند هم عوض می‌شوند.`, ok: 'اعمال قیمت' });
        if (!answer) return;
        button.disabled = true;
        try {
            const data = remove ? await post('Delete', [['kind', kind], ['id', id]]) : await post('ApplyFabricPrice', [['id', id]]);
            if (remove) item.remove();
            say(remove ? el('fm-page-msg') : message, data.message, 'success');
        } catch (error) { fail(message, error); }
        button.disabled = false;
    });
})();
