// The app's side of feedback on a document: passes the highlights to draw into the document's frame, and tells the
// feedback panel (.NET) which words were selected or which highlight was clicked. Messages count only if they come from
// that frame, and what's in them is treated as untrusted text.
window.docFeedback = (() => {
    const frames = new Map(); // frame element id -> { dotnet, items, active }

    const text = (v, max) => typeof v === "string" ? v.slice(0, max) : null;

    function post(frameId, message) {
        const el = document.getElementById(frameId);
        if (el && el.contentWindow) {
            el.contentWindow.postMessage(Object.assign({ source: "doc-feedback-app" }, message), "*");
        }
    }

    function draw(frameId) {
        const state = frames.get(frameId);
        if (state) {
            post(frameId, { type: "show", items: state.items, active: state.active });
        }
    }

    window.addEventListener("message", (e) => {
        const d = e.data;
        if (!d || d.source !== "doc-feedback") {
            return;
        }
        for (const [frameId, state] of frames) {
            const el = document.getElementById(frameId);
            if (!el || e.source !== el.contentWindow) {
                continue;
            }
            if (d.type === "ready") {
                draw(frameId); // the page (re)loaded: put the highlights back
            } else if (d.type === "select") {
                state.dotnet.invokeMethodAsync("FrameSelected", text(d.quote, 1000), text(d.prefix, 64) ?? "", text(d.suffix, 64) ?? "");
            } else if (d.type === "click" && Number.isInteger(d.id)) {
                state.dotnet.invokeMethodAsync("FrameClicked", d.id);
            } else if (d.type === "shown" && Array.isArray(d.missing)) {
                state.dotnet.invokeMethodAsync("FrameMissing", d.missing.filter(Number.isInteger).slice(0, 1000));
            }
        }
    });

    return {
        attach(frameId, dotnet) {
            frames.set(frameId, { dotnet, items: [], active: null });
        },
        show(frameId, items, active) {
            const state = frames.get(frameId);
            if (state) {
                state.items = items || [];
                state.active = active ?? null;
                draw(frameId);
            }
        },
        focus(frameId, id) {
            post(frameId, { type: "focus", id });
        },
        reveal(elementId) {
            document.getElementById(elementId)?.scrollIntoView({ block: "nearest", behavior: "smooth" });
        },
        detach(frameId) {
            frames.delete(frameId);
        }
    };
})();
