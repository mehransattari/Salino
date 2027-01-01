/* The product editor: photos, variants, what is missing for publishing, and one save for the whole page. */
(() => {
    'use strict';

    const { number, el, fmt, esc, request, say, fail, ask, flash, showFlash } = window.AdminCore;
    const data = JSON.parse(el('pc-data').textContent);
    const { product, colors, fabrics } = data;
    const form = el('pc-form');
    const colorOf = id => colors.find(c => c.id === id);
    showFlash(el('fm-page-msg'));

    let dirty = false;
    let descriptionEditor = null;
    const touch = () => { dirty = true; refreshCheck(); };
    window.addEventListener('beforeunload', event => { if (dirty) event.preventDefault(); });

    // ---------- Photos ----------
    const MAX_FILE = 5 * 1024 * 1024;
    const MAX_TOTAL = 25 * 1024 * 1024;
    let images = product.images.map(image => ({ ...image }));
    const imageList = el('pc-images');
    const imageMessage = el('pc-images-msg');

    function drawImages() {
        imageList.innerHTML = images.map((image, i) => `<li draggable="true" data-i="${i}">
            <div class="pc-photo"><img src="${esc(image.url)}" alt="" draggable="false" />${i === 0 ? '<b>عکس اصلی</b>' : ''}</div>
            <label><span class="sr-only">متن جایگزین عکس ${fmt(i + 1)}</span><input class="form-control" data-image="alt" maxlength="200" placeholder="توضیح عکس" value="${esc(image.alt ?? '')}" /></label>
            <label><span class="sr-only">رنگ عکس ${fmt(i + 1)}</span><select class="form-control" data-image="colorId"><option value="">همهٔ رنگ‌ها</option>${
                colors.map(c => `<option value="${c.id}"${c.id === image.colorId ? ' selected' : ''}>${esc(c.name)}</option>`).join('')}</select></label>
            <div class="pc-photo-actions">
                <button type="button" data-do="prev" aria-label="عکس ${fmt(i + 1)} یک جا جلوتر"${i === 0 ? ' disabled' : ''}><i class="fa fa-chevron-right" aria-hidden="true"></i></button>
                <button type="button" data-do="next" aria-label="عکس ${fmt(i + 1)} یک جا عقب‌تر"${i === images.length - 1 ? ' disabled' : ''}><i class="fa fa-chevron-left" aria-hidden="true"></i></button>
                <button type="button" data-do="main"${i === 0 ? ' disabled' : ''}>اصلی شود</button>
                <button type="button" data-do="remove" class="pc-remove" aria-label="حذف عکس ${fmt(i + 1)}"><i class="fa fa-trash-o" aria-hidden="true"></i></button>
            </div></li>`).join('');
    }

    function moveImage(from, to) {
        if (to < 0 || to >= images.length || from === to) return;
        images.splice(to, 0, ...images.splice(from, 1));
        drawImages();
        touch();
    }

    function addFiles(files) {
        const problems = [];
        for (const file of files) {
            const total = images.reduce((sum, image) => sum + (image.blob?.size || 0), 0);
            if (!/^image\/(jpeg|png|webp)$/.test(file.type)) problems.push(`«${file.name}» عکس JPG، PNG یا WebP نیست`);
            else if (file.size > MAX_FILE) problems.push(`«${file.name}» بزرگ‌تر از ۵ مگابایت است`);
            else if (total + file.size > MAX_TOTAL) problems.push(`«${file.name}» جا نشد؛ این عکس‌ها را ذخیره کنید و بعد بقیه را اضافه کنید`);
            else images.push({ id: 0, blob: file, url: URL.createObjectURL(file), alt: '', colorId: null });
        }
        say(imageMessage, problems.length ? problems.join('؛ ') + '.' : '', 'danger');
        drawImages();
        touch();
    }

    imageList.addEventListener('click', event => {
        const button = event.target.closest('button[data-do]');
        if (!button) return;
        const i = Number(button.closest('li').dataset.i);
        const job = button.dataset.do;
        if (job === 'remove') { images.splice(i, 1); drawImages(); touch(); imageList.querySelector(`li[data-i="${Math.min(i, images.length - 1)}"] [data-do=remove]`)?.focus(); return; }
        const to = job === 'main' ? 0 : job === 'prev' ? i - 1 : i + 1;
        moveImage(i, to);
        const target = imageList.querySelector(`li[data-i="${to}"]`);
        (target.querySelector(`[data-do=${job}]:not(:disabled)`) || target.querySelector('button:not(:disabled)')).focus();
    });
    imageList.addEventListener('input', event => {
        const key = event.target.dataset.image;
        if (!key) return;
        images[event.target.closest('li').dataset.i][key] = key === 'colorId' ? Number(event.target.value) || null : event.target.value;
        touch();
    });

    let dragged = null;
    imageList.addEventListener('dragstart', event => {
        // Text can still be selected in the fields of a photo.
        if (event.target.closest('input, select')) { event.preventDefault(); return; }
        dragged = Number(event.target.closest('li').dataset.i);
        event.dataTransfer.effectAllowed = 'move';
        event.dataTransfer.setData('text/plain', '');
    });
    imageList.addEventListener('dragover', event => { if (dragged !== null) event.preventDefault(); });
    imageList.addEventListener('drop', event => {
        const over = event.target.closest('li');
        if (dragged === null || !over) return;
        event.preventDefault();
        moveImage(dragged, Number(over.dataset.i));
    });
    imageList.addEventListener('dragend', () => { dragged = null; });

    const drop = el('pc-drop');
    el('pc-files').addEventListener('change', event => { addFiles(event.target.files); event.target.value = ''; });
    ['dragenter', 'dragover'].forEach(name => drop.addEventListener(name, event => { event.preventDefault(); drop.classList.add('is-over'); }));
    ['dragleave', 'drop'].forEach(name => drop.addEventListener(name, event => { event.preventDefault(); drop.classList.remove('is-over'); }));
    drop.addEventListener('drop', event => addFiles(event.dataTransfer.files));

    // ---------- Variants: the maker ----------
    let variants = product.variants.map(variant => ({ ...variant }));
    const table = el('pc-variants');
    const makeButton = el('pc-make');
    const makeMessage = el('pc-make-msg');
    const keyOf = v => [v.type || '', v.fabric || '', v.size || '', v.colorId || ''].join('|');
    const titleOf = v => [v.type, [v.size, v.fabric].filter(Boolean).join(' '), colorOf(v.colorId)?.name].filter(Boolean).join(' · ') || 'بدون نام';

    // "190*70", "۷۰ × ۱۹۰" and "70x190" are one size; the server writes it the same way.
    function sizeText(text) {
        const plain = String(text || '').replace(/[۰-۹]/g, d => d.charCodeAt(0) - 1776).trim();
        const match = plain.match(/^(?:سایز\s*)?(\d{2,3})\s*[*×xX]\s*(\d{2,3})$/);
        return match ? [match[1], match[2]].sort((a, b) => a - b).join('×') : String(text || '').trim();
    }

    const axes = {
        type: data.types.map(t => ({ value: t, text: t })),
        fabric: fabrics.map(f => ({ value: f.name, text: f.name + (f.visible ? '' : ' (پنهان)'), note: f.price ? fmt(f.price) : '' })),
        size: data.sizes.map(s => ({ value: s, text: s })),
        color: colors.map(c => ({ value: String(c.id), text: c.name, hex: c.hex }))
    };
    const picked = { type: new Set(), fabric: new Set(), size: new Set(), color: new Set() };

    function drawChips(axis) {
        document.querySelector(`[data-axis=${axis}] .pc-chips`).innerHTML = axes[axis].map(choice =>
            `<label class="pc-chip"><input type="checkbox" value="${esc(choice.value)}"${picked[axis].has(choice.value) ? ' checked' : ''} /><span>${
                choice.hex ? `<i style="background:${esc(choice.hex)}"></i>` : ''}${esc(choice.text)}${choice.note ? ` <small>${choice.note}</small>` : ''}</span></label>`).join('')
            || '<span class="fm-hint">اول در «جنس، رنگ و سایز» ثبت کنید.</span>';
    }

    function combinations() {
        const pick = axis => picked[axis].size ? [...picked[axis]] : [null];
        if (Object.values(picked).every(set => set.size === 0)) return [];
        const have = new Set(variants.map(keyOf));
        return pick('type').flatMap(type => pick('fabric').flatMap(fabric => pick('size').flatMap(size => pick('color').map(color =>
            ({ type, fabric, size, colorId: color ? Number(color) : null }))))).filter(v => !have.has(keyOf(v)));
    }

    function refreshMaker() {
        const count = combinations().length;
        makeButton.disabled = count === 0;
        makeButton.textContent = count ? `ساخت ${fmt(count)} ترکیب` : 'ساخت ترکیب‌ها';
    }

    function add(rows) {
        const price = number(el('pc-make-price').value);
        const stock = number(el('pc-make-stock').value);
        if (Number.isNaN(price) || Number.isNaN(stock)) { say(makeMessage, 'قیمت و موجودی را فقط با عدد بنویسید.', 'danger'); return; }
        const have = new Set(variants.map(keyOf));
        const fresh = rows.map(row => {
            const fabric = fabrics.find(f => f.name === row.fabric);
            return {
                id: 0, type: row.type || '', fabric: row.fabric || '', fabricId: fabric?.id ?? null, size: sizeText(row.size), colorId: row.colorId ?? null,
                price: row.price ?? price ?? fabric?.price ?? 0, discount: row.discount ?? null, stock, sku: '', active: true
            };
        }).filter(v => !have.has(keyOf(v)));
        variants.push(...fresh);
        drawVariants();
        refreshMaker();
        touch();
        const empty = fresh.filter(v => !v.price).length;
        say(makeMessage, fresh.length
            ? `${fmt(fresh.length)} تنوع به جدول اضافه شد.` + (empty ? ` قیمت ${fmt(empty)} تنوع خالی است.` : '') + ' ترکیب‌هایی را که ندارید از جدول حذف کنید.'
            : 'همهٔ این ترکیب‌ها از قبل در جدول هستند.', fresh.length ? 'success' : '');
    }

    el('pc-maker').addEventListener('change', event => {
        const axis = event.target.closest('[data-axis]')?.dataset.axis;
        if (!axis || event.target.type !== 'checkbox') return;
        picked[axis][event.target.checked ? 'add' : 'delete'](event.target.value);
        refreshMaker();
    });
    document.querySelectorAll('[data-add-choice]').forEach(button => {
        const axis = button.closest('[data-axis]').dataset.axis;
        const input = button.previousElementSibling;
        const addChoice = () => {
            const value = axis === 'size' ? sizeText(input.value) : input.value.trim();
            if (!value) return;
            if (!axes[axis].some(c => c.value === value)) axes[axis].push({ value, text: value });
            picked[axis].add(value);
            input.value = '';
            drawChips(axis);
            refreshMaker();
        };
        button.addEventListener('click', addChoice);
        input.addEventListener('keydown', event => { if (event.key === 'Enter') { event.preventDefault(); addChoice(); } });
    });
    makeButton.addEventListener('click', () => add(combinations()));
    el('pc-salino').addEventListener('click', () => {
        const chosen = picked.color.size ? [...picked.color].map(Number) : [null];
        add(data.salino.flatMap(row => chosen.map(colorId => ({ ...row, size: sizeText(row.size), colorId }))));
    });
    el('pc-template').addEventListener('click', async () => {
        const code = el('pc-template-code').value.trim();
        if (!code) { el('pc-template-code').focus(); return; }
        try {
            const found = await request(`/Admin/Products/Template?code=${encodeURIComponent(code)}`);
            add(found.variants);
        } catch (error) { fail(makeMessage, error); }
    });
    el('pc-template-code').addEventListener('keydown', event => { if (event.key === 'Enter') { event.preventDefault(); el('pc-template').click(); } });

    // ---------- Variants: the table ----------
    const body = table.tBodies[0];

    function drawVariants() {
        table.hidden = variants.length === 0;
        el('pc-fill').hidden = variants.length === 0;
        el('pc-variants-hint').hidden = variants.length === 0;
        body.innerHTML = variants.map((v, i) => {
            const title = esc(titleOf(v));
            const cell = (key, label, hint = '') => `<td data-label="${label}"><input class="form-control" data-key="${key}" data-number inputmode="numeric" value="${v[key] ? fmt(v[key]) : v[key] === 0 && key === 'stock' ? '0' : ''}" placeholder="${hint}" aria-label="${label} ${title}" /></td>`;
            const color = colorOf(v.colorId);
            return `<tr data-i="${i}"${v.active ? '' : ' class="is-off"'}>
                <td><label class="fm-tick"><input type="checkbox" data-pick aria-label="انتخاب ${title}"${v.picked ? ' checked' : ''} /></label></td>
                <td class="pc-variant-title">${color ? `<i style="background:${esc(color.hex)}"></i>` : ''}<span>${title}</span></td>
                ${cell('price', 'قیمت')}${cell('discount', 'قیمت حراج')}${cell('stock', 'موجودی', 'نامحدود')}
                <td data-label="SKU"><input class="form-control" data-key="sku" maxlength="100" dir="ltr" value="${esc(v.sku ?? '')}" aria-label="SKU ${title}" /></td>
                <td data-label="فعال"><label class="fm-tick"><input type="checkbox" data-key="active"${v.active ? ' checked' : ''} aria-label="فعال ${title}" /></label></td>
                <td><button type="button" class="pc-remove" data-remove aria-label="حذف ${title}"><i class="fa fa-trash-o" aria-hidden="true"></i></button></td></tr>`;
        }).join('');
        syncPicked();
    }

    function syncPicked() {
        const count = variants.filter(v => v.picked).length;
        const all = el('pc-variants-all');
        all.checked = count > 0 && count === variants.length;
        all.indeterminate = count > 0 && count < variants.length;
        el('pc-fill-title').textContent = count ? `پر کردن ${fmt(count)} تنوع انتخاب‌شده` : 'پر کردن همهٔ تنوع‌ها';
        el('pc-fill-remove').hidden = count === 0;
    }
    const targets = () => variants.some(v => v.picked) ? variants.filter(v => v.picked) : variants;

    body.addEventListener('input', event => {
        const row = variants[event.target.closest('tr').dataset.i];
        const key = event.target.dataset.key;
        if ('pick' in event.target.dataset) { row.picked = event.target.checked; syncPicked(); return; }
        if (!key) return;
        if (key === 'active') { row.active = event.target.checked; event.target.closest('tr').classList.toggle('is-off', !row.active); }
        else row[key] = key === 'sku' ? event.target.value : number(event.target.value);
        touch();
    });
    body.addEventListener('click', event => {
        const button = event.target.closest('[data-remove]');
        if (!button) return;
        const i = Number(button.closest('tr').dataset.i);
        variants.splice(i, 1);
        drawVariants();
        refreshMaker();
        touch();
        (body.rows[Math.min(i, variants.length - 1)]?.querySelector('[data-remove]') || el('pc-maker').querySelector('summary')).focus();
    });
    el('pc-variants-all').addEventListener('change', event => { variants.forEach(v => { v.picked = event.target.checked; }); drawVariants(); });

    el('pc-fill-go').addEventListener('click', () => {
        const fills = [...document.querySelectorAll('[data-fill]')].map(input => [input.dataset.fill, number(input.value)]);
        if (fills.some(([, value]) => Number.isNaN(value))) return;
        targets().forEach(v => fills.forEach(([key, value]) => { if (value !== null) v[key] = value; }));
        document.querySelectorAll('[data-fill]').forEach(input => { input.value = ''; });
        drawVariants();
        touch();
    });
    el('pc-fill-sku').addEventListener('click', () => {
        const code = el('f-code').value.trim();
        if (!code) { showError('code', 'برای ساخت SKU اول کد محصول را وارد کنید.'); return; }
        const used = new Set(variants.map(v => v.sku).filter(Boolean));
        let next = 1;
        targets().filter(v => !v.sku).forEach(v => {
            while (used.has(`${code}-${next}`)) next++;
            v.sku = `${code}-${next}`;
            used.add(v.sku);
        });
        drawVariants();
        touch();
    });
    el('pc-fill-remove').addEventListener('click', () => { variants = variants.filter(v => !v.picked); drawVariants(); refreshMaker(); touch(); });
    // Enter in these fields would save the whole page.
    for (const box of [el('pc-fill'), document.querySelector('.pc-make')])
        box.addEventListener('keydown', event => { if (event.key === 'Enter' && event.target.matches('input')) { event.preventDefault(); box.querySelector('.btn').click(); } });

    // ---------- What is missing ----------
    function refreshCheck() {
        const needs = [
            [el('f-name').value.trim(), 'نام محصول'], [el('f-group').value, 'دسته'], [images.length, 'دست‌کم یک عکس'],
            [variants.some(v => v.active && v.price > 0), 'یک تنوع فعال با قیمت']
        ];
        el('pc-check').innerHTML = needs.map(([ok, text]) =>
            `<li class="${ok ? 'is-ok' : ''}"><i class="fa fa-${ok ? 'check-circle' : 'circle-o'}" aria-hidden="true"></i> ${text} <small>${ok ? 'آماده' : 'کم است'}</small></li>`).join('');
    }
    form.addEventListener('input', event => { if (!event.target.closest('#pc-maker, #pc-fill, [data-pick]')) touch(); });

    for (const counter of document.querySelectorAll('[data-count-for]')) {
        const input = el(counter.dataset.countFor);
        const show = () => { counter.textContent = `${fmt(input.value.length)} نویسه؛ گوگل معمولاً تا حدود ${fmt(input.dataset.ideal)} نویسه را نشان می‌دهد.`; };
        input.addEventListener('input', show);
        show();
    }

    // ---------- Saving ----------
    const saveMessage = el('pc-save-msg');
    const saveButton = el('pc-save');

    function showError(field, text) {
        const input = form.querySelector(`[data-field="${field}"]`);
        say(saveMessage, text, 'danger');
        input?.setAttribute('aria-invalid', 'true');
        (input || el(field))?.scrollIntoView({ block: 'center' });
        input?.focus({ preventScroll: true });
    }

    form.addEventListener('submit', async event => {
        event.preventDefault();
        form.querySelectorAll('[data-field][aria-invalid]').forEach(input => input.removeAttribute('aria-invalid'));
        const bad = variants.findIndex(v => [v.price, v.discount, v.stock].some(Number.isNaN));
        if (bad >= 0) { showError('variants', `تنوع ${fmt(bad + 1)}: قیمت و موجودی را فقط با عدد بنویسید.`); return; }

        const text = name => form.querySelector(`[data-field=${name}]`).value;
        const badField = ['wholesaleMinQty', 'packQty'].find(name => Number.isNaN(number(text(name))));
        if (badField) { showError(badField, 'فقط عدد بنویسید.'); return; }
        const uploads = images.filter(image => image.blob);
        const fields = new FormData();
        fields.append('data', JSON.stringify({
            id: product.id, stamp: product.stamp, name: text('name'), code: text('code'), groupId: Number(text('groupId')) || 0, collection: text('collection'), summary: text('summary'),
            // The editor rewrites the HTML it is given, so its text is sent only after a real change.
            description: descriptionEditor?.checkDirty() ? descriptionEditor.getData() : el('f-description').value,
            wholesaleMinQty: number(text('wholesaleMinQty')), packQty: number(text('packQty')),
            seoTitle: text('seoTitle'), seoDescription: text('seoDescription'), publish: el('f-publish')?.checked ?? false,
            occasions: [...form.querySelectorAll('[name=occasion]:checked')].map(input => Number(input.value)),
            images: images.map(image => ({ id: image.id, oldMain: image.oldMain, alt: image.alt, colorId: image.colorId, file: image.blob ? uploads.indexOf(image) : null })),
            variants: variants.map(({ picked: _, ...v }) => ({ ...v, price: v.price ?? 0 }))
        }));
        uploads.forEach(image => fields.append('files', image.blob));
        saveButton.disabled = true;
        say(saveMessage, uploads.length ? 'در حال ارسال عکس‌ها و ذخیره…' : 'در حال ذخیره…');
        try {
            const answer = await request('/Admin/Products/Save', fields);
            dirty = false;
            flash(answer.message);
            const back = new URLSearchParams(location.search).get('returnUrl');
            location.assign(`/Admin/Products/Edit/${answer.id}${back ? `?returnUrl=${encodeURIComponent(back)}` : ''}`);
        } catch (error) {
            saveButton.disabled = false;
            if (error.data?.field) showError(error.data.field, error.message);
            else fail(saveMessage, error);
        }
    });

    // ---------- Archive and delete ----------
    async function run(button, question, url, fields, go) {
        if (!await ask(question)) return;
        button.disabled = true;
        try {
            const answer = await request(url, fields);
            dirty = false;
            flash(answer.message);
            go();
        } catch (error) { fail(saveMessage, error); button.disabled = false; }
    }
    const bulk = job => [['ids', product.id], ['job', job]];
    el('pc-archive')?.addEventListener('click', event => run(event.currentTarget,
        { title: 'بایگانی محصول', text: 'محصول از فروشگاه برداشته می‌شود و سفارش‌های قبلی می‌مانند. تغییرهای ذخیره‌نشدهٔ این صفحه از بین می‌رود.', ok: 'بایگانی' },
        '/Admin/Products/Bulk', bulk('archive'), () => location.reload()));
    el('pc-restore')?.addEventListener('click', event => run(event.currentTarget,
        { title: 'خروج از بایگانی', text: 'محصول به‌صورت پیش‌نویس برمی‌گردد.', ok: 'برگردان' }, '/Admin/Products/Bulk', bulk('restore'), () => location.reload()));
    el('pc-delete')?.addEventListener('click', event => run(event.currentTarget,
        { title: 'حذف محصول', text: 'محصول با عکس‌ها و تنوع‌هایش برای همیشه حذف می‌شود. اگر سفارشی داشته باشد، به‌جای حذف بایگانی می‌شود.', ok: 'حذف' },
        '/Admin/Products/Delete', [['id', product.id]], () => location.assign('/Admin/Products/Index')));

    // ---------- Start ----------
    Object.keys(axes).forEach(drawChips);
    drawImages();
    drawVariants();
    refreshCheck();
    if (window.CKEDITOR) {
        descriptionEditor = CKEDITOR.replace('f-description', { removePlugins: '', language: 'fa', contentsLangDirection: 'rtl', height: 220,
            // The short toolbar must not strip tables or colours from older texts.
            allowedContent: { $1: { elements: CKEDITOR.dtd, attributes: true, styles: true, classes: true } }, disallowedContent: 'script; *[on*]',
            toolbar: [['Format', 'Bold', 'Italic', 'Underline'], ['NumberedList', 'BulletedList'], ['JustifyRight', 'JustifyCenter', 'JustifyLeft'], ['Link', 'Unlink', 'Image'], ['RemoveFormat', 'Source']] });
        descriptionEditor.on('change', touch);
    }
    // Opened from an old address such as /Admin/Galleries/Index/5: the sections above only now have their height.
    if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView();
})();
