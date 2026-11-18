// Drag handling for WeekCalendar.razor.
// Runs in the browser so dragging is smooth; only the final result is sent to C#.

const DRAG_THRESHOLD_PX = 4;

// Is this a phone-sized screen, and how much height is left for the hours below the calendar's top?
// (On phones the calendar sizes its hours so the whole day fits without scrolling. 84px is the bottom tabs.)
export function screenInfo(maxWidthPx, scrollEl) {
    const top = scrollEl.getBoundingClientRect().top;
    return {
        narrow: window.matchMedia(`(max-width: ${maxWidthPx}px)`).matches,
        height: Math.floor(window.innerHeight - top - 84)
    };
}

export function init(scrollEl, dotnet, opts) {
    const content = scrollEl.querySelector('.wc-content');
    const overlay = scrollEl.querySelector('.wc-overlay');

    // These can change later (a week with an early or late block shows a longer day)
    let hourHeight, snap, minDay, maxDay;
    function apply(o) {
        hourHeight = o.hourHeight;
        snap = o.snap;
        minDay = o.startMinute; // minutes past midnight at the top of the calendar
        maxDay = o.endMinute;
    }
    apply(opts);

    scrollEl.scrollTop = 0;

    let drag = null; // what's being dragged right now
    let ghost = null; // the preview block

    const days = () => [...content.querySelectorAll('.wc-day')];
    const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
    const snapDown = m => Math.floor(m / snap) * snap;
    const snapRound = m => Math.round(m / snap) * snap;

    // Minutes past midnight under a mouse Y position
    function minutesAt(clientY) {
        const top = content.getBoundingClientRect().top;
        return minDay + (clientY - top) / hourHeight * 60;
    }

    // Which day column (0-6) is under a mouse X position
    function dayAt(clientX, fallback) {
        const idx = days().findIndex(d => {
            const r = d.getBoundingClientRect();
            return clientX >= r.left && clientX < r.right;
        });
        return idx === -1 ? fallback : idx;
    }

    function fmt(m) {
        const h = Math.floor(m / 60), min = m % 60;
        const h12 = ((h + 11) % 12) + 1;
        return `${h12}${min ? ':' + String(min).padStart(2, '0') : ''} ${h < 12 ? 'AM' : 'PM'}`;
    }

    function showGhost(dayIdx, start, end, kind) {
        const col = days()[dayIdx];
        if (!col) return;
        if (!ghost) {
            ghost = document.createElement('div');
            overlay.appendChild(ghost);
        }
        const c = content.getBoundingClientRect();
        const r = col.getBoundingClientRect();
        ghost.className = `wc-ghost ${kind || ''}`;
        ghost.style.left = `${r.left - c.left + 3}px`;
        ghost.style.width = `${r.width - 8}px`;
        ghost.style.top = `${(start - minDay) / 60 * hourHeight}px`;
        ghost.style.height = `${Math.max((end - start) / 60 * hourHeight, 18)}px`;
        const hours = (end - start) / 60;
        ghost.textContent = `${fmt(start)} – ${fmt(end)}  ·  ${+hours.toFixed(2)} h`;
    }

    function clear() {
        ghost?.remove();
        ghost = null;
        drag?.itemEl?.classList.remove('wc-dragging');
        drag = null;
    }

    function onDown(e) {
        if (e.button !== 0) return;
        const itemEl = e.target.closest('.wc-item');
        const dayEl = e.target.closest('.wc-day');
        if (!dayEl) return;

        const pointer = { x: e.clientX, y: e.clientY, id: e.pointerId };

        if (itemEl) {
            const editable = itemEl.dataset.editable === '1';
            drag = {
                mode: e.target.closest('.wc-resize') && editable ? 'resize' : (editable ? 'move' : 'click'),
                itemEl,
                key: itemEl.dataset.key,
                day: +itemEl.dataset.day,
                start: +itemEl.dataset.start,
                end: +itemEl.dataset.end,
                grab: minutesAt(e.clientY),
                kind: [...itemEl.classList].find(c => ['shift', 'recurring', 'meeting'].includes(c)),
                pointer, moved: false
            };
        } else {
            // View-only calendars can't draw new blocks (checked live, as the page may switch it after loading)
            if (scrollEl.closest('.wc')?.classList.contains('readonly')) return;
            const anchor = clamp(snapDown(minutesAt(e.clientY)), minDay, maxDay - snap);
            drag = { mode: 'create', day: +dayEl.dataset.day, anchor, pointer, moved: false };
        }

        scrollEl.setPointerCapture(e.pointerId);
        e.preventDefault();
    }

    function onMove(e) {
        if (!drag || e.pointerId !== drag.pointer.id) return;
        if (!drag.moved) {
            const dist = Math.hypot(e.clientX - drag.pointer.x, e.clientY - drag.pointer.y);
            if (dist < DRAG_THRESHOLD_PX || drag.mode === 'click') return;
            drag.moved = true;
            drag.itemEl?.classList.add('wc-dragging');
        }

        const m = minutesAt(e.clientY);
        if (drag.mode === 'create') {
            const cur = clamp(snapRound(m), minDay, maxDay);
            drag.newStart = Math.min(drag.anchor, cur);
            drag.newEnd = Math.max(drag.anchor + snap, cur);
            drag.newDay = drag.day;
            showGhost(drag.day, drag.newStart, drag.newEnd, 'shift');
        } else if (drag.mode === 'move') {
            const len = drag.end - drag.start;
            const start = clamp(snapRound(drag.start + (m - drag.grab)), minDay, maxDay - len);
            drag.newStart = start;
            drag.newEnd = start + len;
            drag.newDay = dayAt(e.clientX, drag.day);
            showGhost(drag.newDay, drag.newStart, drag.newEnd, drag.kind);
        } else if (drag.mode === 'resize') {
            drag.newStart = drag.start;
            drag.newEnd = clamp(snapRound(m), drag.start + snap, maxDay);
            drag.newDay = drag.day;
            showGhost(drag.day, drag.newStart, drag.newEnd, drag.kind);
        }
    }

    async function onUp(e) {
        if (!drag || e.pointerId !== drag.pointer.id) return;
        const d = drag;
        drag = null; // ignore further events while C# works
        try {
            if (d.mode === 'create') {
                // A plain click creates a 1-hour block
                const start = d.moved ? d.newStart : d.anchor;
                const end = d.moved ? d.newEnd : Math.min(d.anchor + 60, maxDay);
                showGhost(d.day, start, end, 'shift'); // keep a preview while the dialog is open
                await dotnet.invokeMethodAsync('JsCreate', d.day, start, end);
            } else if (!d.moved) {
                await dotnet.invokeMethodAsync('JsClick', d.key);
            } else if (d.newDay !== d.day || d.newStart !== d.start || d.newEnd !== d.end) {
                await dotnet.invokeMethodAsync('JsChange', d.key, d.newDay, d.newStart, d.newEnd);
            }
        } finally {
            drag = d;
            clear();
        }
    }

    function onCancel() {
        clear();
    }

    scrollEl.addEventListener('pointerdown', onDown);
    scrollEl.addEventListener('pointermove', onMove);
    scrollEl.addEventListener('pointerup', onUp);
    scrollEl.addEventListener('pointercancel', onCancel);

    return {
        update(o) {
            apply(o);
        },
        dispose() {
            scrollEl.removeEventListener('pointerdown', onDown);
            scrollEl.removeEventListener('pointermove', onMove);
            scrollEl.removeEventListener('pointerup', onUp);
            scrollEl.removeEventListener('pointercancel', onCancel);
            clear();
        }
    };
}
