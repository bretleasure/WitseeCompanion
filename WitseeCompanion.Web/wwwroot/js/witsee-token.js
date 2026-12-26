const tokenDialog = document.getElementById("witsee-token-dialog");

if (tokenDialog?.showModal) {
    const tokenForm = document.getElementById("witsee-token-form");
    const continueButton = document.getElementById("witsee-token-continue");
    const cancelButton = document.getElementById("witsee-token-cancel");

    tokenDialog.append(document.getElementById("witsee-token-account"));
    continueButton.hidden = false;
    cancelButton.hidden = false;
    cancelButton.addEventListener("click", () => tokenDialog.close());

    tokenForm.addEventListener("submit", event => {
        if (event.submitter?.name === "startNewArchive") {
            return;
        }

        event.preventDefault();
        tokenDialog.showModal();
    });
}
