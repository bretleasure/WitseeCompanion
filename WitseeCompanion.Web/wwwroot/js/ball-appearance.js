for (const editor of document.querySelectorAll("[data-ball-editor]")) {
    editor.querySelector("[data-ball-color-form]").addEventListener("change", event => {
        if (event.target.name !== "color") return;
        for (const preview of editor.querySelectorAll("[data-ball-color-preview]")) {
            preview.dataset.ballColor = event.target.value;
        }
    });
}
