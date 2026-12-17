// Tasks board: some browsers (Firefox) only start dragging if the drag carries some data,
// so give every card being dragged a little. The rest of dragging is handled by the page (Tasks.razor).
document.addEventListener("dragstart", (e) => {
    if (e.target && e.target.closest && e.target.closest("[data-task]")) {
        e.dataTransfer.setData("text/plain", "task");
        e.dataTransfer.effectAllowed = "move";
    }
});

// Which project stacks someone has open on the board, remembered on this device
window.taskBoardPrefs = {
    getOpenProjects() {
        try {
            return JSON.parse(localStorage.getItem("tasks.openProjects") || "[]");
        } catch {
            return [];
        }
    },
    setOpenProjects(ids) {
        try {
            localStorage.setItem("tasks.openProjects", JSON.stringify(ids));
        } catch {
            // private browsing or storage turned off: it just won't be remembered
        }
    }
};

// Shows a card's own address (board?card=12) in the address bar while it's open, without moving the app to it (that
// would close the pop-up). The history entry's own notes (Blazor keeps some there) are kept as they are.
window.taskBoardAddress = (url) => {
    if (typeof url === "string" && new URL(url, location.href).origin === location.origin) {
        history.replaceState(history.state, "", url);
    }
};

// Copies text (a card's link). Uses the clipboard if the browser allows it, otherwise the older copy command.
// True if it was copied.
window.taskBoardCopy = async (text) => {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        const box = document.createElement("textarea");
        box.value = text;
        box.setAttribute("readonly", "");
        box.style.position = "fixed";
        box.style.opacity = "0";
        document.body.appendChild(box);
        box.select();
        let ok = false;
        try {
            ok = document.execCommand("copy");
        } catch {
            ok = false;
        }
        box.remove();
        return ok;
    }
};
