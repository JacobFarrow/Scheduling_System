// Tasks board: some browsers (Firefox) only start dragging if the drag carries some data,
// so give every card being dragged a little. The rest of dragging is handled by the page (Tasks.razor).
document.addEventListener("dragstart", (e) => {
    if (e.target && e.target.closest && e.target.closest("[data-task]")) {
        e.dataTransfer.setData("text/plain", "task");
        e.dataTransfer.effectAllowed = "move";
    }
});
