window.profileCropper = (() => {
    const states = new WeakMap();

    function clamp(value, min, max) {
        return Math.max(min, Math.min(max, value));
    }

    function draw(state) {
        const { canvas, context, image } = state;
        const scale = state.baseScale * state.zoom;
        const width = image.naturalWidth * scale;
        const height = image.naturalHeight * scale;
        const minX = canvas.width - width;
        const minY = canvas.height - height;
        state.x = clamp(state.x, minX, 0);
        state.y = clamp(state.y, minY, 0);
        context.clearRect(0, 0, canvas.width, canvas.height);
        context.drawImage(image, state.x, state.y, width, height);
    }

    function create(canvas, imageBytes) {
        const image = new Image();
        const url = URL.createObjectURL(new Blob([new Uint8Array(imageBytes)]));
        const state = {
            canvas,
            context: canvas.getContext("2d"),
            image,
            zoom: 1,
            x: 0,
            y: 0,
            dragging: false,
            lastX: 0,
            lastY: 0,
            url
        };
        states.set(canvas, state);

        image.onload = () => {
            state.baseScale = Math.max(canvas.width / image.naturalWidth, canvas.height / image.naturalHeight);
            state.x = (canvas.width - image.naturalWidth * state.baseScale) / 2;
            state.y = (canvas.height - image.naturalHeight * state.baseScale) / 2;
            draw(state);
            URL.revokeObjectURL(url);
        };
        image.src = url;

        canvas.addEventListener("pointerdown", event => {
            state.dragging = true;
            state.lastX = event.clientX;
            state.lastY = event.clientY;
            canvas.setPointerCapture(event.pointerId);
        });
        canvas.addEventListener("pointermove", event => {
            if (!state.dragging || !state.baseScale) return;
            const rect = canvas.getBoundingClientRect();
            const factorX = canvas.width / rect.width;
            const factorY = canvas.height / rect.height;
            state.x += (event.clientX - state.lastX) * factorX;
            state.y += (event.clientY - state.lastY) * factorY;
            state.lastX = event.clientX;
            state.lastY = event.clientY;
            draw(state);
        });
        canvas.addEventListener("pointerup", () => { state.dragging = false; });
        canvas.addEventListener("pointercancel", () => { state.dragging = false; });
    }

    function setZoom(canvas, zoom) {
        const state = states.get(canvas);
        if (!state || !state.baseScale) return;
        const oldScale = state.baseScale * state.zoom;
        const centerX = (canvas.width / 2 - state.x) / oldScale;
        const centerY = (canvas.height / 2 - state.y) / oldScale;
        state.zoom = Number(zoom);
        const newScale = state.baseScale * state.zoom;
        state.x = canvas.width / 2 - centerX * newScale;
        state.y = canvas.height / 2 - centerY * newScale;
        draw(state);
    }

    // Returns the cropped photo as JPEG bytes (Blazor reads them as a stream)
    async function crop(canvas) {
        const state = states.get(canvas);
        draw(state);
        const blob = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", 0.88));
        return new Uint8Array(await blob.arrayBuffer());
    }

    function dispose(canvas) {
        const state = states.get(canvas);
        if (state) {
            if (state.url) URL.revokeObjectURL(state.url);
            states.delete(canvas);
        }
    }

    return { create, setZoom, crop, dispose };
})();
