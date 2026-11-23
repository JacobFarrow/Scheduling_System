// Pictures for Tasks cards: shrinks them in the browser before they're sent (so a big phone photo or a 4K screenshot
// becomes a few hundred KB), from the file picker or from pasting a screenshot (Ctrl+V) into the card pop-up.
window.cardFiles = (() => {
    const MAX_SIDE = 1920;

    // A picture file -> { name, type, data (a stream for .NET) }, or null if it isn't a picture
    async function shrink(file) {
        if (!file || !file.type.startsWith("image/")) {
            return null;
        }
        const bitmap = await createImageBitmap(file);
        const scale = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));
        const canvas = document.createElement("canvas");
        canvas.width = Math.round(bitmap.width * scale);
        canvas.height = Math.round(bitmap.height * scale);
        canvas.getContext("2d").drawImage(bitmap, 0, 0, canvas.width, canvas.height);
        bitmap.close();

        // Screenshots stay sharp as PNG unless that's big; photos become JPEG
        let type = file.type === "image/png" ? "image/png" : "image/jpeg";
        let blob = await new Promise(r => canvas.toBlob(r, type, 0.85));
        if (type === "image/png" && blob.size > 900_000) {
            type = "image/jpeg";
            blob = await new Promise(r => canvas.toBlob(r, type, 0.85));
        }
        let name = file.name && file.name !== "image.png" ? file.name : "Screenshot";
        if (type === "image/jpeg") {
            name = name.replace(/\.(png|webp|gif|bmp|heic)$/i, ".jpg");
        }
        return { name, type, data: DotNet.createJSStreamReference(new Uint8Array(await blob.arrayBuffer())) };
    }

    const pasteHandlers = new Map();

    return {
        // The pictures chosen in a file box
        async fromInput(input) {
            const results = [];
            for (const file of input.files || []) {
                const shrunk = await shrink(file);
                if (shrunk) {
                    results.push(shrunk);
                }
            }
            input.value = "";
            return results;
        },

        // Pasting a picture anywhere in the pop-up adds it to the card
        listenForPaste(key, dotnet) {
            const handler = async (e) => {
                const files = [...(e.clipboardData?.items || [])]
                    .filter(i => i.kind === "file" && i.type.startsWith("image/"))
                    .map(i => i.getAsFile());
                if (files.length === 0) {
                    return; // ordinary text: let it paste normally
                }
                e.preventDefault();
                for (const file of files) {
                    const shrunk = await shrink(file);
                    if (shrunk) {
                        await dotnet.invokeMethodAsync("PictureFromPaste", shrunk.name, shrunk.type, shrunk.data);
                    }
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
