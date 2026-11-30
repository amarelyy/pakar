// True where the admin menu covers the page instead of standing beside it (same width as in AdminSidebar.razor.css).
export function isNarrow() {
    return window.matchMedia('(max-width: 900px)').matches;
}

export function openDialog(dialog) {
    if (!dialog.open)
        dialog.showModal();
}

export function closeDialog(dialog) {
    if (dialog.open)
        dialog.close();
}
