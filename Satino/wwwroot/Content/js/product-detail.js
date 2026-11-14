const productPage = document.querySelector('.product-page');

if (productPage) {
    const photo = productPage.querySelector('.product-photo');
    const lightbox = productPage.querySelector('dialog');
    for (const thumb of productPage.querySelectorAll('.product-thumbs button')) {
        thumb.addEventListener('click', () => {
            productPage.querySelector('.product-thumbs [aria-pressed="true"]').setAttribute('aria-pressed', 'false');
            thumb.setAttribute('aria-pressed', 'true');
            photo.href = thumb.dataset.full;
            photo.querySelector('source').srcset = thumb.dataset.mobile;
            photo.querySelector('img').src = thumb.dataset.full;
        });
    }
    if (lightbox && typeof lightbox.showModal === 'function') {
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
    productPage.addEventListener('change', event => {
        if (event.target.name === 'FarbictypeId') {
            productPage.querySelector('[data-unit-price]').textContent = event.target.dataset.price;
        }
    });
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
            status.textContent = 'محصول به مقایسه اضافه شد.';
            link.focus();
        } catch {
            compare.disabled = false;
            status.textContent = 'ثبت محصول در مقایسه انجام نشد. دوباره تلاش کنید.';
        }
    });
}
