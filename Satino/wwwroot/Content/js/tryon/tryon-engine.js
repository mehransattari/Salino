/**
 * Satino Virtual Try-On Engine (Extensible Architecture)
 * -------------------------------------------------------------------------
 * Default provider: 'local-canvas' (100% free, privacy-first, client-only)
 * Optional auto-detection: MediaPipe FaceLandmarker (if reachable) for smart
 * head/chin anchoring, with graceful offline fallback to manual drag/sliders.
 *
 * Future AI providers (e.g., FASHN VTON v1.5, Fal.ai, Replicate) can be
 * registered cleanly without changing the UI:
 *
 *   window.SatinoTryOn.registerProvider('fashn-api', {
 *       label: 'رندر هوش مصنوعی',
 *       async render({ userImage, productImage, colorHex, options }) {
 *           // POST to backend proxy -> return Image or dataURL
 *       }
 *   });
 */
(() => {
    const providers = new Map();
    const state = {
        userImg: null,
        productImg: null,
        colorHex: null,
        colorBlend: 0,
        scale: 1.0,
        offsetX: 0,
        offsetY: 0,
        rotation: 0,
        opacity: 0.92,
        anchor: null, // { x, y, width, angle } from MediaPipe if detected
        dragging: false,
        dragStart: { x: 0, y: 0, ox: 0, oy: 0 },
        cameraStream: null,
        faceLandmarker: null,
        faceChecked: false
    };

    function registerProvider(name, adapter) {
        if (!name || typeof adapter?.render !== 'function') return;
        providers.set(name, adapter);
    }

    function loadImage(src) {
        return new Promise((resolve, reject) => {
            const img = new Image();
            img.crossOrigin = 'anonymous';
            img.onload = () => resolve(img);
            img.onerror = reject;
            img.src = src;
        });
    }

    // Best-effort MediaPipe FaceLandmarker loader with 2.5s timeout fallback
    async function detectFaceAnchor(img) {
        if (!img) return null;
        const detectPromise = (async () => {
            if (!state.faceChecked) {
                state.faceChecked = true;
                const mod = await import('https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@0.10.14/vision_bundle.mjs');
                const vision = await mod.FilesetResolver.forVisionTasks(
                    'https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@0.10.14/wasm'
                );
                state.faceLandmarker = await mod.FaceLandmarker.createFromOptions(vision, {
                    baseOptions: {
                        modelAssetPath: 'https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task',
                        delegate: 'GPU'
                    },
                    runningMode: 'IMAGE',
                    numFaces: 1
                });
            }
            if (!state.faceLandmarker) return null;
            const res = state.faceLandmarker.detect(img);
            const lm = res?.faceLandmarks?.[0];
            if (!lm) return null;
            const chin = lm[152];
            const leftEar = lm[234];
            const rightEar = lm[454];
            const forehead = lm[10];
            const dx = (rightEar.x - leftEar.x) * img.naturalWidth;
            const dy = (rightEar.y - leftEar.y) * img.naturalHeight;
            const faceWidth = Math.hypot(dx, dy);
            return {
                x: (leftEar.x + rightEar.x) / 2,
                y: (forehead.y + chin.y) / 2 + 0.08,
                widthRatio: Math.max(0.28, (faceWidth / img.naturalWidth) * 2.25),
                angle: Math.atan2(dy, dx) * (180 / Math.PI)
            };
        })();
        const timeout = new Promise(resolve => setTimeout(() => resolve(null), 2500));
        try {
            return await Promise.race([detectPromise, timeout]);
        } catch {
            return null;
        }
    }

    // Server-side pluggable AI API provider (Gemini / OpenAI / Custom)
    registerProvider('ai-api', {
        label: 'تولید پرو واقعی با هوش مصنوعی',
        async render({ userImageDataUrl, productImageUrl, productName, colorName }) {
            const res = await fetch('/api/tryon/generate', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ userImageDataUrl, productImageUrl, productName, colorName })
            });
            const data = await res.json().catch(() => ({}));
            if (!res.ok || !data?.imageDataUrl) {
                throw new Error(data?.error || 'خطا در تولید تصویر با هوش مصنوعی');
            }
            return data;
        }
    });

    // Default free local-canvas renderer (privacy-first: never leaves browser)
    registerProvider('local-canvas', {
        label: 'پیش‌نمایش فوری در مرورگر',
        render(canvas, current) {
            const ctx = canvas.getContext('2d');
            const w = canvas.width;
            const h = canvas.height;
            ctx.clearRect(0, 0, w, h);

            // Soft studio backdrop
            ctx.fillStyle = '#fdf0f3';
            ctx.fillRect(0, 0, w, h);

            // Draw user portrait covering canvas cleanly
            if (current.userImg) {
                const img = current.userImg;
                const scale = Math.max(w / img.naturalWidth, h / img.naturalHeight);
                const dw = img.naturalWidth * scale;
                const dh = img.naturalHeight * scale;
                ctx.drawImage(img, (w - dw) / 2, (h - dh) / 2, dw, dh);
            }

            // Draw scarf/product layer with soft rounded arch mask & optional color tint
            if (current.productImg) {
                const pImg = current.productImg;
                const baseW = current.anchor ? w * current.anchor.widthRatio : w * 0.72;
                const drawW = baseW * current.scale;
                const ratio = pImg.naturalHeight / Math.max(1, pImg.naturalWidth);
                const drawH = drawW * ratio;
                const cx = (current.anchor ? current.anchor.x * w : w * 0.5) + current.offsetX;
                const cy = (current.anchor ? current.anchor.y * h : h * 0.62) + current.offsetY;
                const rot = ((current.anchor ? current.anchor.angle : 0) + current.rotation) * (Math.PI / 180);

                // Offscreen compose for clean color tint blending
                const off = document.createElement('canvas');
                off.width = Math.max(1, Math.round(drawW));
                off.height = Math.max(1, Math.round(drawH));
                const octx = off.getContext('2d');

                // Soft feathered draped frame mask
                octx.save();
                octx.beginPath();
                octx.roundRect(0, 0, off.width, off.height, Math.min(off.width, off.height) * 0.22);
                octx.clip();
                octx.drawImage(pImg, 0, 0, off.width, off.height);
                if (current.colorHex && current.colorBlend > 0) {
                    octx.globalCompositeOperation = 'color';
                    octx.globalAlpha = current.colorBlend;
                    octx.fillStyle = current.colorHex;
                    octx.fillRect(0, 0, off.width, off.height);
                }
                octx.restore();

                ctx.save();
                ctx.translate(cx, cy);
                ctx.rotate(rot);
                ctx.globalAlpha = current.opacity;
                ctx.shadowColor = 'rgba(51, 28, 40, 0.22)';
                ctx.shadowBlur = 18;
                ctx.shadowOffsetY = 8;
                ctx.drawImage(off, -drawW / 2, -drawH / 2, drawW, drawH);
                ctx.restore();
            }
        }
    });

    function initModal() {
        const modal = document.getElementById('satino-tryon-modal');
        if (!modal) return;

        const canvas = modal.querySelector('[data-tryon-canvas]');
        const statusEl = modal.querySelector('[data-tryon-status]');
        const uploadInput = modal.querySelector('[data-tryon-upload]');
        const emptyState = modal.querySelector('[data-tryon-empty]');
        const stage = modal.querySelector('[data-tryon-stage]');
        const cameraBtn = modal.querySelector('[data-tryon-camera]');
        const videoWrap = modal.querySelector('[data-tryon-video-wrap]');
        const videoEl = modal.querySelector('[data-tryon-video]');
        const captureBtn = modal.querySelector('[data-tryon-capture]');
        const downloadBtn = modal.querySelector('[data-tryon-download]');
        const resetBtn = modal.querySelector('[data-tryon-reset]');
        const aiBtn = modal.querySelector('[data-tryon-ai]');
        const aiLabel = modal.querySelector('[data-tryon-ai-label]');
        const aiHint = modal.querySelector('[data-tryon-ai-hint]');
        let aiStatus = { enabled: false, configured: false, provider: 'Gemini' };
        let userDataUrl = null;
        let aiResultImg = null;
        let selectedColorName = 'رنگ اصلی';

        const scaleInput = modal.querySelector('[data-tryon-scale]');
        const yInput = modal.querySelector('[data-tryon-y]');
        const xInput = modal.querySelector('[data-tryon-x]');
        const rotInput = modal.querySelector('[data-tryon-rot]');
        const opInput = modal.querySelector('[data-tryon-opacity]');

        const setStatus = (msg) => { if (statusEl) statusEl.textContent = msg; };

        function draw() {
            if (aiResultImg && canvas) {
                const ctx = canvas.getContext('2d');
                const w = canvas.width;
                const h = canvas.height;
                ctx.clearRect(0, 0, w, h);
                const scale = Math.max(w / aiResultImg.naturalWidth, h / aiResultImg.naturalHeight);
                const dw = aiResultImg.naturalWidth * scale;
                const dh = aiResultImg.naturalHeight * scale;
                ctx.drawImage(aiResultImg, (w - dw) / 2, (h - dh) / 2, dw, dh);
                return;
            }
            const adapter = providers.get('local-canvas');
            if (adapter && canvas) adapter.render(canvas, state);
        }

        async function checkAiStatus() {
            if (!aiBtn) return;
            try {
                const res = await fetch('/api/tryon/status');
                if (!res.ok) return;
                aiStatus = await res.json();
                if (aiLabel && aiStatus.provider) {
                    aiLabel.textContent = `تولید پرو واقعی با هوش مصنوعی (${aiStatus.provider})`;
                }
                if (!aiStatus.enabled) {
                    aiBtn.hidden = true;
                    return;
                }
                if (!aiStatus.configured && aiHint) {
                    aiHint.hidden = false;
                    aiHint.textContent = `برای فعال‌سازی رندر واقعی (${aiStatus.provider})، کافیست کلید API را در پنل مدیریت ← فروشگاه ← پرو مجازی AI وارد کنید.`;
                } else if (aiHint) {
                    aiHint.hidden = true;
                }
                aiBtn.disabled = !(aiStatus.configured && userDataUrl);
            } catch {
                // Keep silent if status check fails
            }
        }

        function stopCamera() {
            if (state.cameraStream) {
                state.cameraStream.getTracks().forEach(t => t.stop());
                state.cameraStream = null;
            }
            if (videoWrap) videoWrap.hidden = true;
        }

        async function loadUserPhoto(src) {
            setStatus('در حال آماده‌سازی تصویر...');
            try {
                userDataUrl = src;
                aiResultImg = null;
                state.userImg = await loadImage(src);
                if (emptyState) emptyState.hidden = true;
                if (stage) stage.hidden = false;
                if (downloadBtn) downloadBtn.disabled = false;
                if (aiBtn) aiBtn.disabled = !aiStatus.configured;
                draw();
                setStatus('در حال بررسی موقعیت چهره (محلی)...');
                const anchor = await detectFaceAnchor(state.userImg);
                state.anchor = anchor;
                if (anchor) {
                    setStatus('چهره تشخیص داده شد! می‌توانید با کشیدن یا اسلایدرها تنظیم کنید.');
                } else {
                    setStatus('عکس بارگذاری شد. محصول را روی تصویر بکشید یا با اسلایدرها تنظیم کنید.');
                }
                draw();
            } catch {
                setStatus('بارگذاری تصویر انجام نشد. لطفاً یک عکس JPG یا PNG انتخاب کنید.');
            }
        }

        aiBtn?.addEventListener('click', async () => {
            if (!userDataUrl || !aiStatus.configured) return;
            const apiProvider = providers.get('ai-api');
            if (!apiProvider) return;
            aiBtn.disabled = true;
            setStatus(`در حال تولید تصویر واقعی با ${aiStatus.provider}... لطفاً چند لحظه صبر کنید.`);
            window.SatinoUI?.showLoader(`در حال تولید پرو مجازی با ${aiStatus.provider}...`);
            try {
                const res = await apiProvider.render({
                    userImageDataUrl: userDataUrl,
                    productImageUrl: modal.dataset.productImage || '',
                    productName: modal.dataset.productName || '',
                    colorName: selectedColorName
                });
                aiResultImg = await loadImage(res.imageDataUrl);
                draw();
                setStatus(`تصویر پرو واقعی با ${res.provider} آماده شد!`);
            } catch (err) {
                setStatus(err?.message || 'خطا در تولید تصویر با هوش مصنوعی.');
            } finally {
                window.SatinoUI?.hideLoader();
                aiBtn.disabled = !aiStatus.configured;
            }
        });

        async function openModal() {
            const productSrc = modal.dataset.productImage;
            if (productSrc && !state.productImg) {
                try {
                    state.productImg = await loadImage(productSrc);
                } catch {
                    setStatus('بارگذاری تصویر محصول انجام نشد.');
                }
            }
            checkAiStatus();
            if (typeof modal.showModal === 'function') modal.showModal();
            else modal.setAttribute('open', '');
            draw();
        }

        function closeModal() {
            stopCamera();
            if (typeof modal.close === 'function') modal.close();
            else modal.removeAttribute('open');
        }

        // Triggers
        document.querySelectorAll('[data-tryon-open]').forEach(btn => btn.addEventListener('click', openModal));
        modal.querySelectorAll('[data-tryon-close]').forEach(btn => btn.addEventListener('click', closeModal));
        modal.addEventListener('click', e => { if (e.target === modal) closeModal(); });

        // File upload
        uploadInput?.addEventListener('change', () => {
            const file = uploadInput.files?.[0];
            if (!file) return;
            stopCamera();
            const reader = new FileReader();
            reader.onload = () => loadUserPhoto(String(reader.result));
            reader.readAsDataURL(file);
        });

        // Camera capture
        cameraBtn?.addEventListener('click', async () => {
            if (!navigator.mediaDevices?.getUserMedia) {
                setStatus('مرورگر شما از دوربین پشتیبانی نمی‌کند.');
                return;
            }
            try {
                stopCamera();
                const stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'user' } });
                state.cameraStream = stream;
                if (videoEl) videoEl.srcObject = stream;
                if (videoWrap) videoWrap.hidden = false;
                if (emptyState) emptyState.hidden = true;
                setStatus('دوربین آماده است؛ روی «گرفتن عکس» بزنید.');
            } catch {
                setStatus('دسترسی به دوربین داده نشد. می‌توانید فایل عکس آپلود کنید.');
            }
        });

        captureBtn?.addEventListener('click', () => {
            if (!videoEl || !videoEl.videoWidth) return;
            const tmp = document.createElement('canvas');
            tmp.width = videoEl.videoWidth;
            tmp.height = videoEl.videoHeight;
            const tctx = tmp.getContext('2d');
            tctx.translate(tmp.width, 0);
            tctx.scale(-1, 1);
            tctx.drawImage(videoEl, 0, 0);
            stopCamera();
            loadUserPhoto(tmp.toDataURL('image/jpeg', 0.92));
        });

        // Sliders
        scaleInput?.addEventListener('input', () => { state.scale = Number(scaleInput.value); draw(); });
        xInput?.addEventListener('input', () => { state.offsetX = Number(xInput.value); draw(); });
        yInput?.addEventListener('input', () => { state.offsetY = Number(yInput.value); draw(); });
        rotInput?.addEventListener('input', () => { state.rotation = Number(rotInput.value); draw(); });
        opInput?.addEventListener('input', () => { state.opacity = Number(opInput.value); draw(); });

        // Drag directly on canvas
        if (canvas) {
            const getPos = (e) => {
                const rect = canvas.getBoundingClientRect();
                const p = e.touches ? e.touches[0] : e;
                return {
                    x: ((p.clientX - rect.left) / rect.width) * canvas.width,
                    y: ((p.clientY - rect.top) / rect.height) * canvas.height
                };
            };
            const onStart = (e) => {
                if (!state.userImg) return;
                const pos = getPos(e);
                state.dragging = true;
                state.dragStart = { x: pos.x, y: pos.y, ox: state.offsetX, oy: state.offsetY };
            };
            const onMove = (e) => {
                if (!state.dragging) return;
                e.preventDefault();
                const pos = getPos(e);
                state.offsetX = state.dragStart.ox + (pos.x - state.dragStart.x);
                state.offsetY = state.dragStart.oy + (pos.y - state.dragStart.y);
                if (xInput) xInput.value = String(Math.round(state.offsetX));
                if (yInput) yInput.value = String(Math.round(state.offsetY));
                draw();
            };
            const onEnd = () => { state.dragging = false; };
            canvas.addEventListener('mousedown', onStart);
            canvas.addEventListener('mousemove', onMove);
            window.addEventListener('mouseup', onEnd);
            canvas.addEventListener('touchstart', onStart, { passive: true });
            canvas.addEventListener('touchmove', onMove, { passive: false });
            window.addEventListener('touchend', onEnd);
        }

        // Color swatch switcher inside modal
        modal.querySelectorAll('[data-tryon-color]').forEach(btn => {
            btn.addEventListener('click', () => {
                modal.querySelectorAll('[data-tryon-color]').forEach(b => b.classList.remove('is-selected'));
                btn.classList.add('is-selected');
                const hex = btn.dataset.tryonColor;
                selectedColorName = btn.textContent?.trim() || 'رنگ اصلی';
                aiResultImg = null;
                state.colorHex = hex === 'original' ? null : hex;
                state.colorBlend = hex === 'original' ? 0 : 0.42;
                draw();
            });
        });

        // Reset
        resetBtn?.addEventListener('click', () => {
            aiResultImg = null;
            selectedColorName = 'رنگ اصلی';
            state.scale = 1.0; state.offsetX = 0; state.offsetY = 0; state.rotation = 0; state.opacity = 0.92;
            state.colorHex = null; state.colorBlend = 0;
            if (scaleInput) scaleInput.value = '1';
            if (xInput) xInput.value = '0';
            if (yInput) yInput.value = '0';
            if (rotInput) rotInput.value = '0';
            if (opInput) opInput.value = '0.92';
            modal.querySelectorAll('[data-tryon-color]').forEach((b, i) => b.classList.toggle('is-selected', i === 0));
            draw();
        });

        // Download preview
        downloadBtn?.addEventListener('click', () => {
            if (!state.userImg || !canvas) return;
            const link = document.createElement('a');
            link.download = 'satino-tryon-preview.png';
            link.href = canvas.toDataURL('image/png');
            link.click();
        });
    }

    window.SatinoTryOn = { registerProvider, providers };
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', initModal);
    else initModal();
})();
