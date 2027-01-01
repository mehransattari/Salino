/* Shared by the admin pages: requests with the anti-forgery token, messages and the confirm window.
   Needs the partial _AdminDialogs.cshtml on the page. */
window.AdminCore = (() => {
    'use strict';

    const el = id => document.getElementById(id);
    const fmt = n => Number(n || 0).toLocaleString('en-US');
    const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const has = s => s && s !== '—';

    // ---------- Requests ----------
    // fields: name-value pairs, a FormData with files, or JSON text.
    // Every endpoint answers JSON. Anything else (login page, rejected token, server error) is a failure.
    async function request(url, fields) {
        const options = fields && {
            method: 'POST',
            headers: {
                RequestVerificationToken: document.querySelector('#fm-token [name=__RequestVerificationToken]')?.value || '',
                ...(typeof fields === 'string' ? { 'Content-Type': 'application/json' } : {})
            },
            body: fields instanceof FormData || typeof fields === 'string' ? fields : new URLSearchParams(fields)
        };
        let res;
        try { res = await fetch(url, options || {}); }
        catch { throw new Error('ارتباط با سرور برقرار نشد. اتصال اینترنت را بررسی کنید و دوباره امتحان کنید.'); }
        const json = (res.headers.get('content-type') || '').includes('json');
        if (res.redirected || !json) {
            const error = new Error('درخواست انجام نشد. دوباره وارد شوید و صفحه را تازه کنید.');
            error.login = true;
            throw error;
        }
        const data = await res.json();
        if (!res.ok || data.ok === false) {
            const error = new Error(data.message || 'درخواست انجام نشد. دوباره امتحان کنید.');
            error.data = data;
            throw error;
        }
        return data;
    }

    function say(target, text, tone) {
        target.textContent = text;
        target.dataset.tone = tone || '';
        target.hidden = !text;
    }

    function fail(target, error) {
        say(target, error.message, 'danger');
        if (error.login) target.insertAdjacentHTML('beforeend', ' <a href="/Admin/Login">ورود به پنل</a>');
    }

    // ---------- Confirm dialog: resolves to null when cancelled ----------
    function ask({ title, text, check, ok }) {
        const dialog = el('fm-confirm');
        const row = el('fm-confirm-check-row');
        el('fm-confirm-title').textContent = title;
        el('fm-confirm-text').textContent = text;
        el('fm-confirm-ok').textContent = ok;
        el('fm-confirm-check').checked = false;
        row.hidden = !check;
        row.querySelector('span').textContent = check || '';
        dialog.showModal();
        return new Promise(resolve => {
            const listeners = new AbortController();
            const finish = answer => { listeners.abort(); resolve(answer); };
            dialog.querySelector('form').addEventListener('submit', event =>
                finish(event.submitter?.value === 'ok' ? { checked: el('fm-confirm-check').checked } : null), listeners);
            // Escape. The event comes late, so skip it when the dialog is already open again.
            dialog.addEventListener('close', () => { if (!dialog.open) finish(null); }, listeners);
        });
    }

    /** Shows a message on the next page, for saves that end with a reload. */
    function flash(text) { sessionStorage.setItem('fm-message', text); }

    function showFlash(target) {
        const saved = sessionStorage.getItem('fm-message');
        sessionStorage.removeItem('fm-message');
        if (saved && target) say(target, saved, 'success');
    }

    // ---------- Number fields: Persian digits and separators are welcome ----------
    /** The whole number in a text; null when it is empty and NaN when it is not a number. */
    function number(text) {
        const plain = String(text ?? '').replace(/[۰-۹]/g, d => d.charCodeAt(0) - 1776).replace(/[٠-٩]/g, d => d.charCodeAt(0) - 1632).replace(/[,٬،\s]/g, '');
        return plain === '' ? null : /^\d+$/.test(plain) ? Number(plain) : NaN;
    }
    document.addEventListener('focusout', event => {
        if (!event.target.matches?.('input[data-number]')) return;
        const value = number(event.target.value);
        event.target.setAttribute('aria-invalid', Number.isNaN(value));
        if (value !== null && !Number.isNaN(value)) event.target.value = fmt(value);
    });

    return { number, el, fmt, esc, has, request, say, fail, ask, flash, showFlash };
})();
