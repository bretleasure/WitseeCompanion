const columnOptions = document.querySelector("[data-column-options]");
columnOptions?.addEventListener("click", event => {
    const button = event.target.closest("[data-column-move]");
    if (!button) return;

    const option = button.closest("li");
    const neighbor = button.dataset.columnMove === "up"
        ? option.previousElementSibling
        : option.nextElementSibling;
    if (!neighbor) return;

    if (button.dataset.columnMove === "up") {
        columnOptions.insertBefore(option, neighbor);
    } else {
        columnOptions.insertBefore(neighbor, option);
    }

    button.focus();
});

const table = document.querySelector("[data-throws-table]");
table?.addEventListener("click", event => {
    if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey ||
        event.target.closest("a") || window.getSelection()?.toString()) return;

    const link = event.target.closest("tbody tr")?.querySelector("th a");
    if (link) window.location.assign(link.href);
});
