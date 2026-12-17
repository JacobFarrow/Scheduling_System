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

    // ---------- drawing: pen, highlighter and shapes ----------
    // A line or shape is sent to the app as soon as it's finished. The app keeps the drawing being made (so it can undo
    // and redo it) and sends it back to show, as feedback number 0.

    const SVG = "http://www.w3.org/2000/svg";
    const SHAPES = new Set(["rect", "circle"]);
    let tool = "select";       // "select" (pick words), "pen", "marker" (highlighter) or "shape"
    let shape = "rect";        // with the shape tool: "rect" (a box) or "circle" (an oval); both stretch to any size
    let toolColor = YELLOW;
    let mine = null;           // the drawing being made, as the app last sent it
    let sent = [];             // lines finished here that the app hasn't sent back yet
    let saved = [];            // [{ id, drawing }] for open feedback
    let activeId = null;
    let drawing = null;        // the line or shape being drawn right now: { stroke, path, from }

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

    // The outline for a line, or for a shape (its "p" is two corners: x1, y1, x2, y2)
    function outline(stroke) {
        const p = stroke.p;
        if (stroke.k === "rect" && p.length === 4) {
            return "M" + p[0] + " " + p[1] + "H" + p[2] + "V" + p[3] + "H" + p[0] + "Z";
        }
        if (stroke.k === "ellipse" && p.length === 4) {
            const rx = Math.abs(p[2] - p[0]) / 2, ry = Math.abs(p[3] - p[1]) / 2;
            const cx = (p[0] + p[2]) / 2, cy = (p[1] + p[3]) / 2;
            return "M" + (cx - rx) + " " + cy + "A" + rx + " " + ry + " 0 1 0 " + (cx + rx) + " " + cy +
                "A" + rx + " " + ry + " 0 1 0 " + (cx - rx) + " " + cy + "Z";
        }
        let d = "M" + p[0] + " " + p[1];
        for (let i = 2; i < p.length; i += 2) {
            d += "L" + p[i] + " " + p[i + 1];
        }
        if (p.length === 2) {
            d += "L" + (p[0] + 0.1) + " " + p[1]; // a dot
        }
        return d;
    }

    function pathFor(stroke) {
        const path = document.createElementNS(SVG, "path");
        path.setAttribute("d", outline(stroke));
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

    // A drawing from the app, checked over (it's treated as untrusted text)
    function parseDrawing(json) {
        try {
            const d = typeof json === "string" ? JSON.parse(json) : null;
            if (!d || typeof d.w !== "number" || d.w <= 0 || !Array.isArray(d.strokes)) {
                return null;
            }
            const strokes = d.strokes.slice(0, MAX_STROKES)
                .filter(s => s && Array.isArray(s.p) && s.p.length >= 2 && s.p.every(Number.isFinite))
                .map(s => ({
                    c: colour(s.c),
                    s: Math.min(40, Math.max(1, Number(s.s) || 3)),
                    h: !!s.h,
                    k: s.k === "rect" || s.k === "ellipse" ? s.k : undefined,
                    p: s.p.slice(0, MAX_POINTS * 2),
                    a: typeof s.a === "string" && s.a.length <= 400 && /^[\w#\-:.\/]*$/.test(s.a) ? s.a : undefined,
                    o: Array.isArray(s.o) && s.o.length === 2 && s.o.every(Number.isFinite) ? s.o : undefined
                }));
            return strokes.length ? { w: d.w, strokes } : null;
        } catch {
            return null;
        }
    }

    // ---------- keeping drawings with the part of the page they were drawn on ----------
    // Each line or shape remembers the part of the page under it ("a": the way to it from the page, or from the nearest
    // part with an id) and where that part was ("o"). It's shown moved along with that part, and not at all while that
    // part is hidden (e.g. a page with steps, where Next hides one step and shows the next).

    const isMark = (el) => el.nodeName === "MARK" && el.dataset.fb !== undefined;

    // An element's place among its parent's elements, not counting the highlight marks this script adds
    function place(el) {
        let i = 0;
        for (let s = el.previousElementSibling; s; s = s.previousElementSibling) {
            if (!isMark(s)) {
                i++;
            }
        }
        return i;
    }

    function anchorAt(x, y) {
        let el = document.elementFromPoint(x - window.scrollX, y - window.scrollY);
        if (!el || el === document.documentElement || el.closest("svg.fb-ink")) {
            return null;
        }
        // The block it's in (a paragraph or box, not a single word)
        while (el.parentElement && el !== document.body && (isMark(el) || getComputedStyle(el).display.startsWith("inline"))) {
            el = el.parentElement;
        }
        if (el === document.body || !document.body.contains(el)) {
            return null;
        }
        const steps = [];
        let at = el;
        while (at && at !== document.body && !at.id) {
            steps.unshift(place(at));
            at = at.parentElement;
        }
        if (!at) {
            return null;
        }
        const start = at === document.body ? "" : "#" + at.id;
        if (start && !/^#[\w\-:.]+$/.test(start)) {
            return null;
        }
        const r = el.getBoundingClientRect();
        return { a: [start].concat(steps).join("/"), o: [Math.round(r.left + window.scrollX), Math.round(r.top + window.scrollY)] };
    }

    function findAnchor(a) {
        const parts = a.split("/");
        let el = parts[0] ? document.getElementById(parts[0].slice(1)) : document.body;
        for (const step of parts.slice(1)) {
            if (!el) {
                return null;
            }
            const want = Number(step);
            el = [...el.children].filter(c => !isMark(c))[want] || null;
        }
        return el;
    }

    // How far to move a line or shape to follow its part of the page, or null to hide it (its part is hidden now)
    function offset(s) {
        if (!s.a || !s.o) {
            return { dx: 0, dy: 0 }; // drawn before drawings kept with their part: stays where it was drawn
        }
        const el = findAnchor(s.a);
        if (!el) {
            return { dx: 0, dy: 0 };
        }
        if (el.getClientRects().length === 0 || getComputedStyle(el).visibility === "hidden") {
            return null;
        }
        const r = el.getBoundingClientRect();
        return { dx: Math.round(r.left + window.scrollX) - s.o[0], dy: Math.round(r.top + window.scrollY) - s.o[1] };
    }

    function group(id, strokes, extra) {
        const g = document.createElementNS(SVG, "g");
        g.dataset.fb = String(id);
        if (extra) {
            g.setAttribute("class", extra);
        }
        for (const s of strokes) {
            const move = offset(s);
            if (!move) {
                continue;
            }
            const holder = document.createElementNS(SVG, "g");
            if (move.dx || move.dy) {
                holder.setAttribute("transform", "translate(" + move.dx + " " + move.dy + ")");
            }
            holder.appendChild(pathFor(s));
            if (id !== 0) {
                // A wider, invisible copy, so a thin line is easy to click
                const hit = pathFor(Object.assign({}, s, { s: Math.max(s.s, 14), h: false }));
                hit.setAttribute("stroke-opacity", "0");
                holder.appendChild(hit);
            }
            g.appendChild(holder);
        }
        return g;
    }

    // Puts all the drawings on the page: saved ones and the one being made, each with its part of the page. They aren't
    // stretched when the page is wider or narrower, as the words on it don't stretch either.
    function drawInk() {
        const layer = inkLayer();
        layer.replaceChildren();
        for (const { id, drawing: d } of saved) {
            layer.appendChild(group(id, d.strokes, id === activeId ? "fb-active" : ""));
        }
        const making = (mine ? mine.strokes : []).concat(sent);
        if (making.length) {
            layer.appendChild(group(0, making, ""));
        }
    }

    function setTool(t, c, s) {
        tool = t === "pen" || t === "marker" || t === "shape" ? t : "select";
        shape = SHAPES.has(s) ? s : "rect";
        toolColor = colour(c);
        document.documentElement.classList.toggle("fb-drawing", tool !== "select");
        if (tool !== "select") {
            window.getSelection()?.removeAllRanges();
        }
    }

    const point = (e) => [Math.round(e.pageX), Math.round(e.pageY)];

    // A shape from where the drag started to where the pointer is: any width and height, so a box or oval can be
    // long and thin, tall, or anything in between
    function shapePoints(from, to) {
        const [x1, y1] = from, [x2, y2] = to;
        return [Math.min(x1, x2), Math.min(y1, y2), Math.max(x1, x2), Math.max(y1, y2)];
    }

    document.addEventListener("pointerdown", (e) => {
        if (tool === "select" || e.button !== 0) {
            return;
        }
        e.preventDefault();
        window.focus(); // stopping the press above also stops the page taking the keyboard (for Ctrl+Z)
        const at = point(e);
        const stroke = tool === "shape"
            ? { c: toolColor, s: 3, h: false, k: shape === "circle" ? "ellipse" : "rect", p: [at[0], at[1], at[0], at[1]] }
            : { c: toolColor, s: tool === "marker" ? 16 : 3, h: tool === "marker", p: at };
        const path = pathFor(stroke);
        inkLayer().appendChild(path);
        drawing = { stroke, path, from: at };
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
        const stroke = drawing.stroke;
        if (stroke.k) {
            stroke.p = shapePoints(drawing.from, point(e)); // resizes as you drag
            drawing.path.setAttribute("d", outline(stroke));
            return;
        }
        const p = stroke.p;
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
        const { stroke, path } = drawing;
        drawing = null;
        path.remove();
        if (stroke.k && (stroke.p[2] - stroke.p[0] < 4 || stroke.p[3] - stroke.p[1] < 4)) {
            return; // just a click, not a shape
        }
        // Kept with the part of the page under it: the middle of a shape, or where a line starts
        const p = stroke.p;
        const anchor = stroke.k ? anchorAt((p[0] + p[2]) / 2, (p[1] + p[3]) / 2) : anchorAt(p[0], p[1]);
        if (anchor) {
            stroke.a = anchor.a;
            stroke.o = anchor.o;
        }
        sent.push(stroke);
        drawInk();
        send({ type: "stroke", stroke: JSON.stringify(stroke), w: pageWidth() });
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

    // Ctrl+Z / Ctrl+Y (or Ctrl+Shift+Z) in the page undo and redo, like the buttons
    document.addEventListener("keydown", (e) => {
        if (!(e.ctrlKey || e.metaKey) || e.altKey) {
            return;
        }
        const key = e.key.toLowerCase();
        if (key === "z" || key === "y") {
            e.preventDefault();
            send({ type: "key", key: key === "y" || e.shiftKey ? "redo" : "undo" });
        }
    });

    // Draw them again whenever the page might have moved things: it changed (e.g. Next showed another step), it was
    // resized, or a part of it scrolled. At most once a frame.
    let redraw = 0;
    function redrawSoon() {
        if (!redraw) {
            redraw = requestAnimationFrame(() => {
                redraw = 0;
                if (!drawing) {
                    drawInk();
                }
            });
        }
    }
    window.addEventListener("resize", redrawSoon);
    document.addEventListener("scroll", (e) => {
        if (e.target !== document) {
            redrawSoon(); // a part of the page scrolled on its own
        }
    }, true);
    document.addEventListener("transitionend", redrawSoon, true);
    new MutationObserver(redrawSoon).observe(document.body || document.documentElement,
        { attributes: true, childList: true, subtree: true, characterData: true });

    // ---------- showing feedback ----------

    function show(items, active) {
        clear();
        last = null;
        activeId = active;
        const missing = [];
        const { text } = index();
        const placed = [];
        saved = [];
        mine = null;
        sent = [];
        for (const item of items) {
            if (item.drawing) {
                if (item.id) {
                    saved.push({ id: item.id, drawing: item.drawing });
                } else {
                    mine = item.drawing;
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
            setTool(d.tool, d.color, d.shape);
        }
    });

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", () => send({ type: "ready" }));
    } else {
        send({ type: "ready" });
    }
})();
