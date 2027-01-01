/* Bulk import: the file is previewed first; the confirm sends the same file again with the stamp of that preview. */
(() => {
    'use strict';

    const { el, fmt, esc, request, say, fail, ask } = window.AdminCore;
    const PAGE = 50;
    const kinds = { error: ['خطا', 'danger'], new: ['تازه', 'ok'], changed: ['تغییر', 'accent'], same: ['بی‌تغییر', 'muted'] };
    const input = el('pt-file');
    const message = el('pt-msg');
    const applyButton = el('pt-apply');
    let items = [];
    let kind = 'new';
    let shown = PAGE;
    let stamp = '';

    const of = k => items.filter(i => i.kind === k);
    const value = text => text === null ? 'خالی' : `<bdi>${esc(text)}</bdi>`;

    function changeText({ row, where, field, old, new: now }) {
        const place = `<small>ردیف ${fmt(row)}${where ? ` · <bdi>${esc(where)}</bdi>` : ''}</small>`;
        return `<li>${place} ${esc(field)}: ${old === null ? value(now) : `از ${value(old)} به <strong>${value(now)}</strong>`}</li>`;
    }

    function itemHtml(item) {
        const lines = item.problems.length
            ? item.problems.map(p => `<li class="is-bad"><small>ردیف ${fmt(p.row)}</small> ${esc(p.text)}</li>`)
            : item.changes.map(changeText);
        const list = `<ul>${lines.join('')}</ul>`;
        return `<li><p><strong>${esc(item.name || 'بدون نام')}</strong> <small>${item.code ? `کد <bdi>${esc(item.code)}</bdi>` : 'بدون کد'}</small></p>${
            lines.length > 6 ? `<details><summary>${fmt(lines.length)} مورد</summary>${list}</details>` : lines.length ? list : ''}</li>`;
    }

    function draw() {
        el('pt-tabs').innerHTML = Object.entries(kinds).map(([key, [text, tone]]) =>
            `<button type="button" data-kind="${key}" aria-pressed="${key === kind}">${text} <span class="fm-pill fm-pill--${tone}">${fmt(of(key).length)}</span></button>`).join('');
        const rows = of(kind);
        el('pt-items').innerHTML = rows.slice(0, shown).map(itemHtml).join('') || '<li class="fm-hint">محصولی در این بخش نیست.</li>';
        el('pt-more').hidden = rows.length <= shown;
    }

    function show(data) {
        items = data.items;
        stamp = data.stamp;
        kind = Object.keys(kinds).find(k => of(k).length) || 'same';
        shown = PAGE;
        const count = of('new').length + of('changed').length;
        el('pt-result-title').textContent = data.applied ? 'نتیجه' : 'پیش‌نمایش';
        applyButton.textContent = `ورود ${fmt(count)} محصول`;
        applyButton.hidden = data.applied || count === 0;
        applyButton.disabled = false;
        el('pt-result').hidden = false;
        draw();
        el('pt-result-title').focus();
    }

    async function send(action, button) {
        const file = input.files[0];
        if (!file) { say(message, 'یک فایل CSV انتخاب کنید.', 'danger'); input.focus(); return; }
        const fields = new FormData();
        fields.append('file', file);
        if (action === 'Apply') fields.append('stamp', stamp);
        button.disabled = true;
        say(message, action === 'Apply' ? 'در حال ورود… صفحه را نبندید.' : 'در حال بررسی فایل…');
        try {
            const data = await request(`/Admin/ProductTransfer/${action}`, fields);
            show(data);
            say(message, data.message || (applyButton.hidden ? 'چیزی برای ورود نیست.' : ''), data.applied ? 'success' : data.message ? 'danger' : '');
        } catch (error) {
            // A file saved again after it was chosen cannot be read any more.
            el('pt-result').hidden = true;
            fail(message, error);
        }
        button.disabled = false;
    }

    input.addEventListener('change', () => {
        el('pt-name').textContent = input.files[0]?.name || 'انتخاب فایل CSV';
        el('pt-result').hidden = true;
        say(message, '');
    });
    el('pt-form').addEventListener('submit', event => { event.preventDefault(); send('Preview', el('pt-preview')); });
    applyButton.addEventListener('click', async () => {
        const errors = of('error').length;
        const text = `${fmt(of('new').length)} محصول پیش‌نویس ساخته می‌شود و ${fmt(of('changed').length)} محصول تغییر می‌کند.${errors ? ` ${fmt(errors)} محصول خطادار کنار گذاشته می‌شود.` : ''}`;
        if (await ask({ title: 'ورود محصول‌ها', text, ok: 'ورود' })) send('Apply', applyButton);
    });
    el('pt-tabs').addEventListener('click', event => {
        const button = event.target.closest('[data-kind]');
        if (!button) return;
        kind = button.dataset.kind;
        shown = PAGE;
        draw();
        el('pt-tabs').querySelector(`[data-kind=${kind}]`).focus();
    });
    el('pt-more').addEventListener('click', () => { shown += PAGE; draw(); });
})();
