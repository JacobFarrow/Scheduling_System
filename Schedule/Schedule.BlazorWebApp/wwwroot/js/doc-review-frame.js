// Runs inside a document shown for feedback (added to the walled-off page by the server, see PhotoEndpoints). It tells
// the app which words were selected or what was drawn with the pen or highlighter, and draws the highlights and drawings
// for feedback the app sends it. It only talks to the app
// window that shows it, by messages; it can't reach anything else (the page is walled off from the app).
(() => {
    if (window.parent === window || window.__docFeedback) {
        return;
    }
    window.__docFeedback = true;

    const CONTEXT = 64;   // characters kept either side of the highlighted words
    const MAX_QUOTE = 1000;
    const SKIP = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEXTAREA", "TEMPLATE"]);
    const send = (message) => window.parent.postMessage(Object.assign({ source: "doc-feedback" }, message), "*");

    const YELLOW = "#facc15";
    const MAX_STROKES = 200, MAX_POINTS = 3000;
    const colour = (c) => typeof c === "string" && /^#[0-9a-f]{6}$/i.test(c) ? c : YELLOW;

    // How highlights and drawings look
    const style = document.createElement("style");
    style.textContent =
        "mark[data-fb]{background:color-mix(in srgb,var(--fb,#facc15) 45%,transparent);color:inherit;border-radius:2px;box-shadow:0 2px 0 var(--fb,#facc15);cursor:pointer;transition:background-color .15s}" +
        "mark[data-fb]:hover{background:color-mix(in srgb,var(--fb,#facc15) 65%,transparent)}" +
        "mark[data-fb].fb-active{outline:2px solid #ea580c;outline-offset:1px}" +
        "mark[data-fb].fb-new{outline:2px dashed var(--fb,#facc15);outline-offset:1px}" +
        "svg.fb-ink{position:absolute;left:0;top:0;width:1px;height:1px;overflow:visible;pointer-events:none;z-index:2147483647}" +
        "svg.fb-ink g[data-fb]:not([data-fb='0']) path{pointer-events:visibleStroke;cursor:pointer}" +
        "svg.fb-ink g.fb-active{filter:drop-shadow(0 0 3px #ea580c) drop-shadow(0 0 1px #ea580c)}" +
        "svg.fb-ink path.fb-hl{mix-blend-mode:multiply}" +
        "html.fb-drawing,html.fb-drawing *{cursor:crosshair!important;user-select:none!important;-webkit-user-select:none!important}" +
        "html.fb-drawing{touch-action:none}" +
        "html.fb-drawing svg.fb-ink path{pointer-events:none!important}";
    (document.head || document.documentElement).appendChild(style);

    // All the text on the page as one string, and which text node each part of it is in
    function index() {
        const nodes = [];
        let text = "";
        const walker = document.createTreeWalker(document.body || document.documentElement, NodeFilter.SHOW_TEXT, {
            acceptNode(n) {
                for (let p = n.parentNode; p; p = p.parentNode) {
                    if (SKIP.has(p.nodeName)) {
                        return NodeFilter.FILTER_REJECT;
                    }
                }
                return NodeFilter.FILTER_ACCEPT;
            }
        });
        for (let n = walker.nextNode(); n; n = walker.nextNode()) {
            nodes.push({ node: n, start: text.length, end: text.length + n.nodeValue.length });
            text += n.nodeValue;
        }
        return { nodes, text };
    }

    // ---------- selecting words ----------

    function selected() {
        const sel = window.getSelection();
        if (!sel || sel.rangeCount === 0 || sel.isCollapsed) {
            return null;
        }
        const range = sel.getRangeAt(0);
        const { nodes, text } = index();
        let start = -1, end = -1;
        for (const e of nodes) {
            if (!range.intersectsNode(e.node)) {
                continue;
            }
            if (start < 0) {
                start = e.start + (e.node === range.startContainer ? range.startOffset : 0);
            }
            end = e.start + (e.node === range.endContainer ? range.endOffset : e.node.nodeValue.length);
        }
        if (start < 0 || end <= start) {
            return null;
        }
        while (start < end && /\s/.test(text[start])) start++;
        while (end > start && /\s/.test(text[end - 1])) end--;
        if (end <= start) {
            return null;
        }
        end = Math.min(end, start + MAX_QUOTE);
        return {
            quote: text.slice(start, end),
            prefix: text.slice(Math.max(0, start - CONTEXT), start),
            suffix: text.slice(end, end + CONTEXT)
        };
    }

    let last = null;
    function selectionDone() {
        // Let the browser finish the selection first
        setTimeout(() => {
            const s = selected();
            const key = s ? s.prefix + "\u0000" + s.quote + "\u0000" + s.suffix : null;
            if (key === last) {
                return;
            }
            last = key;
            send(s ? { type: "select", quote: s.quote, prefix: s.prefix, suffix: s.suffix } : { type: "select", quote: null });
        }, 0);
    }
    document.addEventListener("mouseup", selectionDone);
    document.addEventListener("touchend", selectionDone);
    document.addEventListener("keyup", (e) => {
        if (e.shiftKey || e.key === "Shift") {
            selectionDone();
        }
    });

    // ---------- drawing highlights ----------

    // Where the words are: if they're on the page more than once, the place whose surrounding text matches best
    function find(text, item) {
        const quote = item.quote;
        let best = -1, bestScore = -1;
        for (let i = text.indexOf(quote); i >= 0; i = text.indexOf(quote, i + 1)) {
            const before = text.slice(Math.max(0, i - item.prefix.length), i);
            const after = text.slice(i + quote.length, i + quote.length + item.suffix.length);
            let score = 0;
            while (score < before.length && before[before.length - 1 - score] === item.prefix[item.prefix.length - 1 - score]) score++;
            let s2 = 0;
            while (s2 < after.length && after[s2] === item.suffix[s2]) s2++;
            if (score + s2 > bestScore) {
                best = i;
                bestScore = score + s2;
            }
        }
        return best;
    }

    function clear() {
        for (const m of document.querySelectorAll("mark[data-fb]")) {
            const parent = m.parentNode;
            while (m.firstChild) {
                parent.insertBefore(m.firstChild, m);
            }
            parent.removeChild(m);
            parent.normalize();
        }
    }

    function wrap(start, end, id, extra, color) {
        const { nodes } = index();
        for (const e of nodes) {
            if (e.end <= start || e.start >= end) {
                continue;
            }
            let n = e.node;
            const from = Math.max(start, e.start) - e.start;
            const to = Math.min(end, e.end) - e.start;
            const part = n.nodeValue.slice(from, to);
            if (!part.trim()) {
                continue; // just the gap between two blocks: leave the page's layout alone
            }
            if (to < n.nodeValue.length) {
                n.splitText(to);
            }
            if (from > 0) {
                n = n.splitText(from);
            }
            const mark = document.createElement("mark");
            mark.dataset.fb = String(id);
            mark.style.setProperty("--fb", color);
            if (extra) {
                mark.className = extra;
            }
            n.parentNode.insertBefore(mark, n);
            mark.appendChild(n);
        }
    }

    // ---------- drawing with the pen or highlighter ----------

    const SVG = "http://www.w3.org/2000/svg";
    let tool = "select";       // "select" (pick words), "pen" or "marker" (highlighter)
    let toolColor = YELLOW;
    let pending = [];          // strokes drawn but not saved yet
    let pendingWidth = 0;      // the page width they were drawn at (kept with the drawing)
    let saved = [];            // [{ id, drawing }] for open feedback
    let activeId = null;
    let drawing = null;        // the stroke being drawn right now: { stroke, path }

    let ink = null;
    function inkLayer() {
        if (!ink || !ink.isConnected) {
            ink = document.createElementNS(SVG, "svg");
            ink.setAttribute("class", "fb-ink");
            document.documentElement.appendChild(ink);
        }
        return ink;
    }

    const pageWidth = () => document.documentElement.clientWidth || window.innerWidth || 1;

    function pathFor(stroke) {
        const path = document.createElementNS(SVG, "path");
        const p = stroke.p;
        let d = "M" + p[0] + " " + p[1];
        for (let i = 2; i < p.length; i += 2) {
            d += "L" + p[i] + " " + p[i + 1];
        }
        if (p.length === 2) {
            d += "L" + (p[0] + 0.1) + " " + p[1]; // a dot
        }
        path.setAttribute("d", d);
        path.setAttribute("fill", "none");
        path.setAttribute("stroke", stroke.c);
        path.setAttribute("stroke-width", String(stroke.s));
        path.setAttribute("stroke-linecap", "round");
        path.setAttribute("stroke-linejoin", "round");
        if (stroke.h) {
            path.setAttribute("stroke-opacity", "0.4");
            path.setAttribute("class", "fb-hl");
        }
        return path;
    }

    // A saved drawing, checked over (it came from the app as text)
    function parseDrawing(json) {
        try {
            const d = typeof json === "string" ? JSON.parse(json) : null;
            if (!d || typeof d.w !== "number" || d.w <= 0 || !Array.isArray(d.strokes)) {
                return null;
            }
            const strokes = d.strokes.slice(0, MAX_STROKES)
                .filter(s => s && Array.isArray(s.p) && s.p.length >= 2 && s.p.every(Number.isFinite))
                .map(s => ({ c: colour(s.c), s: Math.min(40, Math.max(1, Number(s.s) || 3)), h: !!s.h, p: s.p.slice(0, MAX_POINTS * 2) }));
            return strokes.length ? { w: d.w, strokes } : null;
        } catch {
            return null;
        }
    }

    function group(id, strokes, scale, extra) {
        const g = document.createElementNS(SVG, "g");
        g.dataset.fb = String(id);
        if (scale !== 1) {
            g.setAttribute("transform", "scale(" + scale + ")");
        }
        if (extra) {
            g.setAttribute("class", extra);
        }
        for (const s of strokes) {
            g.appendChild(pathFor(s));
            if (id !== 0) {
                // A wider, invisible copy, so a thin pen line is easy to click
                const hit = pathFor({ c: s.c, s: Math.max(s.s, 14), h: false, p: s.p });
                hit.setAttribute("stroke-opacity", "0");
                g.appendChild(hit);
            }
        }
        return g;
    }

    // Puts all the drawings on the page, where they were drawn: saved ones and the one being drawn. They aren't stretched
    // when the page is wider or narrower, as the words on it don't stretch either.
    function drawInk() {
        const layer = inkLayer();
        layer.replaceChildren();
        for (const { id, drawing: d } of saved) {
            layer.appendChild(group(id, d.strokes, 1, id === activeId ? "fb-active" : ""));
        }
        if (pending.length) {
            layer.appendChild(group(0, pending, 1, ""));
        }
    }

    function sendDrawn() {
        send({ type: "drawn", drawing: pending.length ? JSON.stringify({ w: pendingWidth, strokes: pending }) : null });
    }

    function setTool(t, c) {
        tool = t === "pen" || t === "marker" ? t : "select";
        toolColor = colour(c);
        document.documentElement.classList.toggle("fb-drawing", tool !== "select");
        if (tool !== "select") {
            window.getSelection()?.removeAllRanges();
        }
    }

    const point = (e) => [Math.round(e.pageX), Math.round(e.pageY)];

    document.addEventListener("pointerdown", (e) => {
        if (tool === "select" || e.button !== 0 || pending.length >= MAX_STROKES) {
            return;
        }
        e.preventDefault();
        if (!pending.length) {
            pendingWidth = pageWidth();
        }
        const stroke = { c: toolColor, s: tool === "marker" ? 16 : 3, h: tool === "marker", p: point(e) };
        const path = pathFor(stroke);
        inkLayer().appendChild(path);
        drawing = { stroke, path };
        try {
            e.target.setPointerCapture?.(e.pointerId);
        } catch {
            // some elements can't capture: the document still hears the moves
        }
    }, true);

    document.addEventListener("pointermove", (e) => {
        if (!drawing) {
            return;
        }
        e.preventDefault();
        const p = drawing.stroke.p;
        const [x, y] = point(e);
        const dx = x - p[p.length - 2], dy = y - p[p.length - 1];
        if (dx * dx + dy * dy < 4 || p.length >= MAX_POINTS * 2) {
            return; // too close to the last point to matter
        }
        p.push(x, y);
        drawing.path.setAttribute("d", drawing.path.getAttribute("d") + "L" + x + " " + y);
    }, true);

    function endStroke() {
        if (!drawing) {
            return;
        }
        pending.push(drawing.stroke);
        drawing = null;
        drawInk();
        sendDrawn();
    }
    document.addEventListener("pointerup", endStroke, true);
    document.addEventListener("pointercancel", endStroke, true);

    // While drawing, a click on a link or button in the page does nothing
    document.addEventListener("click", (e) => {
        if (tool !== "select") {
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);

    window.addEventListener("resize", () => drawInk());

    // ---------- showing feedback ----------

    function show(items, active) {
        clear();
        last = null;
        activeId = active;
        const missing = [];
        const { text } = index();
        const placed = [];
        saved = [];
        for (const item of items) {
            if (item.drawing) {
                if (item.id) {
                    saved.push({ id: item.id, drawing: item.drawing });
                }
                continue;
            }
            const at = find(text, item);
            if (at < 0) {
                if (item.id) {
                    missing.push(item.id);
                }
                continue;
            }
            placed.push({ item, at });
        }
        for (const { item, at } of placed) {
            wrap(at, at + item.quote.length, item.id, item.id === 0 ? "fb-new" : item.id === active ? "fb-active" : "", item.color);
        }
        drawInk();
        send({ type: "shown", missing });
    }

    function focus(id) {
        activeId = id;
        let first = null;
        for (const m of document.querySelectorAll("mark[data-fb]")) {
            const on = m.dataset.fb === String(id);
            m.classList.toggle("fb-active", on);
            if (on && !first) {
                first = m;
            }
        }
        for (const g of inkLayer().querySelectorAll("g[data-fb]")) {
            const on = g.dataset.fb === String(id);
            g.classList.toggle("fb-active", on);
            if (on && !first) {
                first = g;
            }
        }
        if (first instanceof HTMLElement) {
            first.scrollIntoView({ block: "center", behavior: "smooth" });
        } else if (first) {
            const r = first.getBoundingClientRect();
            window.scrollTo({ top: window.scrollY + r.top + r.height / 2 - window.innerHeight / 2, behavior: "smooth" });
        }
    }

    document.addEventListener("click", (e) => {
        if (tool !== "select" || !(e.target instanceof Element)) {
            return;
        }
        const mark = e.target.closest("mark[data-fb], g[data-fb]");
        if (mark && mark.dataset.fb !== "0" && window.getSelection().isCollapsed) {
            send({ type: "click", id: Number(mark.dataset.fb) });
        }
    });

    window.addEventListener("message", (e) => {
        const d = e.data;
        if (e.source !== window.parent || !d || d.source !== "doc-feedback-app") {
            return;
        }
        if (d.type === "show" && Array.isArray(d.items)) {
            show(d.items.filter(i => i && Number.isInteger(i.id))
                .map(i => ({
                    id: i.id,
                    quote: typeof i.quote === "string" ? i.quote : "",
                    prefix: String(i.prefix || ""),
                    suffix: String(i.suffix || ""),
                    color: colour(i.color),
                    drawing: i.drawing ? parseDrawing(i.drawing) : null
                }))
                .filter(i => i.drawing || i.quote), d.active);
        } else if (d.type === "focus" && Number.isInteger(d.id)) {
            focus(d.id);
        } else if (d.type === "tool") {
            setTool(d.tool, d.color);
        } else if (d.type === "undo") {
            pending.pop();
            drawInk();
            sendDrawn();
        } else if (d.type === "clearDrawing") {
            pending = [];
            drawInk();
        }
    });

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", () => send({ type: "ready" }));
    } else {
        send({ type: "ready" });
    }
})();
