// Runs inside a document shown for feedback (added to the walled-off page by the server, see PhotoEndpoints). It tells
// the app which words were selected, and draws the highlights for feedback the app sends it. It only talks to the app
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

    // How highlights look
    const style = document.createElement("style");
    style.textContent =
        "mark[data-fb]{background:#fde68a;color:inherit;border-radius:2px;box-shadow:0 2px 0 rgba(202,138,4,.75);cursor:pointer;transition:background-color .15s}" +
        "mark[data-fb]:hover{background:#fcd34d}" +
        "mark[data-fb].fb-active{background:#fdba74;box-shadow:0 2px 0 #ea580c}" +
        "mark[data-fb].fb-new{background:#bfdbfe;box-shadow:0 2px 0 #2563eb}";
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

    function wrap(start, end, id, extra) {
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
            if (extra) {
                mark.className = extra;
            }
            n.parentNode.insertBefore(mark, n);
            mark.appendChild(n);
        }
    }

    function show(items, active) {
        clear();
        last = null;
        const missing = [];
        const { text } = index();
        const placed = [];
        for (const item of items) {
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
            wrap(at, at + item.quote.length, item.id, item.id === 0 ? "fb-new" : item.id === active ? "fb-active" : "");
        }
        send({ type: "shown", missing });
    }

    function focus(id) {
        const marks = document.querySelectorAll("mark[data-fb]");
        let first = null;
        for (const m of marks) {
            const on = m.dataset.fb === String(id);
            m.classList.toggle("fb-active", on);
            if (on && !first) {
                first = m;
            }
        }
        if (first) {
            first.scrollIntoView({ block: "center", behavior: "smooth" });
        }
    }

    document.addEventListener("click", (e) => {
        const mark = e.target instanceof Element ? e.target.closest("mark[data-fb]") : null;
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
            show(d.items.filter(i => i && typeof i.quote === "string" && i.quote && Number.isInteger(i.id))
                .map(i => ({ id: i.id, quote: i.quote, prefix: String(i.prefix || ""), suffix: String(i.suffix || "") })), d.active);
        } else if (d.type === "focus" && Number.isInteger(d.id)) {
            focus(d.id);
        }
    });

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", () => send({ type: "ready" }));
    } else {
        send({ type: "ready" });
    }
})();
