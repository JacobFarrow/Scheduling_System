// The app's side of feedback on a document: passes the highlights and drawings to show into the document's frame, and
// the pen or highlighter picked, and tells the feedback panel (.NET) which words were selected, what was drawn, or which
// highlight was clicked. Messages count only if they come from
// that frame, and what's in them is treated as untrusted text.
window.docFeedback = (() => {
    const frames = new Map(); // frame element id -> { dotnet, items, active, tool }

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
                if (state.tool) {
                    post(frameId, state.tool);
                }
            } else if (d.type === "select") {
                state.dotnet.invokeMethodAsync("FrameSelected", text(d.quote, 1000), text(d.prefix, 64) ?? "", text(d.suffix, 64) ?? "");
            } else if (d.type === "drawn") {
                const drawing = typeof d.drawing === "string" && d.drawing.length <= 100000 ? d.drawing : null;
                state.dotnet.invokeMethodAsync("FrameDrawn", drawing);
            } else if (d.type === "click" && Number.isInteger(d.id)) {
                state.dotnet.invokeMethodAsync("FrameClicked", d.id);
            } else if (d.type === "shown" && Array.isArray(d.missing)) {
                state.dotnet.invokeMethodAsync("FrameMissing", d.missing.filter(Number.isInteger).slice(0, 1000));
            }
        }
    });

    return {
        attach(frameId, dotnet) {
            frames.set(frameId, { dotnet, items: [], active: null, tool: null });
        },
        show(frameId, items, active) {
            const state = frames.get(frameId);
            if (state) {
                state.items = items || [];
                state.active = active ?? null;
                draw(frameId);
            }
        },
        tool(frameId, tool, color) {
            const state = frames.get(frameId);
            if (state) {
                state.tool = { type: "tool", tool, color };
                post(frameId, state.tool);
            }
        },
        undo(frameId) {
            post(frameId, { type: "undo" });
        },
        clearDrawing(frameId) {
            post(frameId, { type: "clearDrawing" });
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
