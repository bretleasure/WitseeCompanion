for (const form of document.querySelectorAll("form[data-coach-autosave]")) {
    const controls = form.querySelectorAll("select, input[type=checkbox]");
    function setDisabled(disabled) {
        for (const control of controls) {
            control.disabled = disabled;
        }
    }

    setDisabled(false);
    form.addEventListener("change", () => {
        form.requestSubmit();
        setDisabled(true);
    });
    window.addEventListener("pageshow", () => setDisabled(false));
}
