/* Wholesale and partner prices: every row is its own small form. */
(() => {
    'use strict';
    const { request, say, fail, ask, flash, showFlash, number } = AdminCore;
    showFlash(document.getElementById('fm-page-msg'));

    /** A percentage may have a decimal part; amounts are whole numbers with separators. */
    function decimal(text) {
        const plain = text.replace(/[۰-۹]/g, d => d.charCodeAt(0) - 1776).replace(/[٠-٩]/g, d => d.charCodeAt(0) - 1632).replace(/٫/g, '.').replace(/[,٬\s]/g, '');
        return /^\d+(\.\d+)?$/.test(plain) ? plain : NaN;
    }

    document.querySelectorAll('form[data-save]').forEach(form => {
        const message = form.querySelector('.fm-inline-msg');
        form.addEventListener('submit', async event => {
            event.preventDefault();
            const fields = new FormData(form);
            for (const input of form.querySelectorAll('[data-number], [name=value]')) {
                const value = input.name === 'value' ? decimal(input.value) : number(input.value);
                if (Number.isNaN(value)) { say(message, 'فقط عدد بنویسید.', 'danger'); input.focus(); return; }
                fields.set(input.name, value ?? '');
            }
            const button = form.querySelector('button:not([type=button])');
            button.disabled = true;
            try {
                const data = await request(`/Admin/Wholesale/${form.dataset.save}`, fields);
                if ('reload' in form.dataset) { flash(data.message); location.reload(); return; }
                say(message, data.message, 'success');
            } catch (error) { fail(message, error); }
            button.disabled = false;
        });

        form.querySelector('[data-remove]')?.addEventListener('click', async event => {
            const { remove, name } = event.currentTarget.dataset;
            if (!await ask({ title: 'حذف', text: `«${name}» حذف شود؟`, ok: 'حذف' })) return;
            try {
                const data = await request('/Admin/Wholesale/Delete', [['kind', remove], ['id', form.elements.id.value]]);
                flash(data.message);
                location.reload();
            } catch (error) { fail(message, error); }
        });
    });
})();
