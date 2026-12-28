const destination = document.getElementById("coach-destination");
const credential = document.getElementById("coach-credential");
const savedKey = document.getElementById("coach-key-saved");

if (destination && credential && savedKey) {
    let selectedProvider = destination.selectedOptions[0]?.dataset.coachProvider;
    destination.addEventListener("change", () => {
        const option = destination.selectedOptions[0];
        if (option?.dataset.coachProvider !== selectedProvider) {
            credential.value = "";
            selectedProvider = option?.dataset.coachProvider;
        }

        const hasKey = option?.dataset.coachKeyOnFile === "true";
        credential.placeholder = hasKey ? "••••••••" : "";
        savedKey.hidden = !hasKey;
    });
}

const connectionTest = document.getElementById("coach-connection-test");
const testResult = document.getElementById("coach-test-result");
const testButton = document.querySelector("button[form=coach-connection-test]");

connectionTest?.addEventListener("submit", async event => {
    event.preventDefault();
    if (testButton.disabled) return;

    testButton.disabled = true;
    testResult.classList.remove("form-errors");
    testResult.textContent = "Testing the saved connection…";
    try {
        const response = await fetch(connectionTest.action, {
            method: "POST",
            body: new FormData(connectionTest),
            headers: { Accept: "application/json" },
            mode: "same-origin",
            redirect: "error"
        });
        if (!response.ok) throw new Error("Connection test failed");
        const { passed, message } = await response.json();
        testResult.textContent = message;
        testResult.classList.toggle("form-errors", !passed);
    } catch {
        testResult.textContent = "Could not complete the connection test. Reload and try again.";
        testResult.classList.add("form-errors");
    } finally {
        testButton.disabled = false;
    }
});

document.getElementById("coach-connection-disconnect")?.addEventListener("submit", event => {
    if (!window.confirm("Delete this AI connection and its saved API key?")) {
        event.preventDefault();
    }
});
