// Hover cards: hover over anything marked data-hovercard (someone's hours or a meeting on a schedule) and a
// small card pops up beside it showing who and when. The card's content is already on the page, hidden inside
// the block (Components/Calendar/HoverCard.razor); this just copies it into one floating card.
// Mouse only: on touch screens, tapping a block opens its details as before.
(function () {
    let card = null;
    let showTimer = null;
    let current = null;
    let pressing = false;

    function ensureCard() {
        if (!card) {
            card = document.createElement("div");
            card.className = "hovercard";
            card.setAttribute("role", "tooltip");
            document.body.appendChild(card);
        }
        return card;
    }

    function hide() {
        clearTimeout(showTimer);
        current = null;
        if (card) {
            card.classList.remove("show");
        }
    }

    function show(el) {
        const source = el.querySelector(".hc-src");
        if (!source || !document.body.contains(el)) {
            return;
        }

        const c = ensureCard();
        c.innerHTML = source.innerHTML;
        c.classList.remove("show");
        c.style.left = "0px";
        c.style.top = "0px";

        // Beside the block if there's room (right first, then left), otherwise above or below it
        const gap = 10, margin = 8;
        const r = el.getBoundingClientRect();
        const w = c.offsetWidth, h = c.offsetHeight;
        const vw = window.innerWidth, vh = window.innerHeight;
        let left, top;

        if (r.right + gap + w <= vw - margin) {
            left = r.right + gap;
            top = r.top;
        } else if (r.left - gap - w >= margin) {
            left = r.left - gap - w;
            top = r.top;
        } else {
            left = r.left + r.width / 2 - w / 2;
            top = r.bottom + gap + h <= vh - margin ? r.bottom + gap : r.top - gap - h;
        }

        left = Math.max(margin, Math.min(left, vw - w - margin));
        top = Math.max(margin, Math.min(top, vh - h - margin));
        c.style.left = left + "px";
        c.style.top = top + "px";

        requestAnimationFrame(() => c.classList.add("show"));
    }

    document.addEventListener("pointerover", (e) => {
        if (e.pointerType !== "mouse" || pressing) {
            return;
        }
        const el = e.target.closest ? e.target.closest("[data-hovercard]") : null;
        if (el === current) {
            return;
        }
        hide();
        if (el) {
            current = el;
            showTimer = setTimeout(() => show(el), 280);
        }
    });

    // Clicking, dragging or scrolling puts the card away
    document.addEventListener("pointerdown", () => { pressing = true; hide(); }, true);
    document.addEventListener("pointerup", () => { pressing = false; }, true);
    window.addEventListener("scroll", hide, true);
    window.addEventListener("blur", hide);
})();
