// Pictures and files for Tasks cards and their comments. Pictures are shrunk in the browser before they're sent
// (so a big phone photo or a 4K screenshot becomes a few hundred KB); other files are sent as they are.
// They come from the file picker, or from pasting a screenshot (Ctrl+V) into the card pop-up.
window.cardFiles = (() => {
    const MAX_SIDE = 1920;
    const SHRINKABLE = ["image/jpeg", "image/png", "image/webp", "image/heic", "image/bmp"];

    const stream = (bytes) => DotNet.createJSStreamReference(bytes);

    // Makes sure the name ends the way the server expects for its type ("Screenshot" -> "Screenshot.png")
    function withExtension(name, type) {
        const ext = type === "image/png" ? ".png" : ".jpg";
        const base = (name || "Screenshot").replace(/\.[a-z0-9]+$/i, "");
        return (name && name !== "image.png" ? base : "Screenshot") + ext;
    }

    // A picture -> smaller PNG (screenshots, kept sharp) or JPEG (photos)
    async function shrink(file) {
        const bitmap = await createImageBitmap(file);
        const scale = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));
        const canvas = document.createElement("canvas");
        canvas.width = Math.round(bitmap.width * scale);
        canvas.height = Math.round(bitmap.height * scale);
        canvas.getContext("2d").drawImage(bitmap, 0, 0, canvas.width, canvas.height);
        bitmap.close();

        let type = file.type === "image/png" ? "image/png" : "image/jpeg";
        let blob = await new Promise(r => canvas.toBlob(r, type, 0.85));
        if (type === "image/png" && blob.size > 900_000) {
            type = "image/jpeg";
            blob = await new Promise(r => canvas.toBlob(r, type, 0.85));
        }
        return { name: withExtension(file.name, type), size: blob.size, data: stream(new Uint8Array(await blob.arrayBuffer())) };
    }

    // Any file -> { name, size, data (a stream for .NET) }
    async function prepare(file) {
        if (SHRINKABLE.includes(file.type)) {
            try {
                return await shrink(file);
            } catch {
                // The browser can't read this picture: send it as it is
            }
        }
        return { name: file.name, size: file.size, data: stream(new Uint8Array(await file.arrayBuffer())) };
    }

    const pasteHandlers = new Map();

    return {
        // The files chosen in a file box
        async fromInput(input) {
            const results = [];
            for (const file of input.files || []) {
                results.push(await prepare(file));
            }
            input.value = "";
            return results;
        },

        // Pasting a picture anywhere in the pop-up hands it to .NET (which decides where it goes)
        listenForPaste(key, dotnet) {
            const handler = async (e) => {
                const files = [...(e.clipboardData?.items || [])]
                    .filter(i => i.kind === "file")
                    .map(i => i.getAsFile())
                    .filter(f => f);
                if (files.length === 0) {
                    return; // ordinary text: let it paste normally
                }
                e.preventDefault();
                for (const file of files) {
                    const ready = await prepare(file);
                    await dotnet.invokeMethodAsync("FileFromPaste", ready.name, ready.size, ready.data);
                }
            };
            pasteHandlers.set(key, handler);
            document.addEventListener("paste", handler);
        },

        stopListening(key) {
            const handler = pasteHandlers.get(key);
            if (handler) {
                document.removeEventListener("paste", handler);
                pasteHandlers.delete(key);
            }
        }
    };
})();
