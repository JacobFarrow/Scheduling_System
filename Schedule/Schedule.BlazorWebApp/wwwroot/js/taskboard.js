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
