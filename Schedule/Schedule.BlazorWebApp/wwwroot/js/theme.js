// Light or dark mode (Profile → Appearance). The choice ("light", "dark" or "device") is also kept in this browser,
// so the first paint is already the right colour (see the small script at the top of App.razor).
window.appTheme = {
    // Called by the app with the saved choice; returns whether the page is now dark (for MudBlazor's own colours)
    apply(choice) {
        try {
            localStorage.setItem("theme", choice || "device");
        } catch {
            // Storage blocked (e.g. a private window): it just won't be remembered here
        }
        const dark = choice === "dark" ||
            (choice !== "light" && window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches);
        document.documentElement.dataset.theme = dark ? "dark" : "light";
        return dark;
    }
};
