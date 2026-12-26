const settings = document.getElementById("oidc-settings");
const enabled = document.getElementById("Input_Enabled");
const passwordPolicy = document.getElementById("Input_DisablePasswordLogin");
const test = document.getElementById("oidc-test");
const canTest = !test.disabled;

function updateOidcControls() {
    for (const fields of settings.querySelectorAll(".oidc-fields")) {
        fields.disabled = !enabled.checked;
    }
    passwordPolicy.disabled = !enabled.checked || passwordPolicy.dataset.available !== "true";
    if (passwordPolicy.disabled) {
        passwordPolicy.checked = false;
    }

    const edited = [...settings.querySelectorAll("input[name^='Input.']")].some(input =>
        input.type === "checkbox" ? input.checked !== input.defaultChecked : input.value !== input.defaultValue);
    test.disabled = !canTest || !enabled.checked || edited;
}

settings.addEventListener("input", updateOidcControls);
window.addEventListener("pageshow", updateOidcControls);
updateOidcControls();

const linkGuide = document.getElementById("oidc-link-guide");
if (linkGuide?.showModal) {
    document.getElementById("oidc-link-start").addEventListener("click", event => {
        event.preventDefault();
        linkGuide.showModal();
    });
}

const publicBaseUrl = document.getElementById("Input_PublicBaseUrl");
const callback = document.getElementById("oidc-callback");
const emptyPlaceholder = callback.placeholder;

let previewTimer;
let pendingPreview;

publicBaseUrl.addEventListener("input", () => {
    clearTimeout(previewTimer);
    pendingPreview?.abort();
    callback.value = "";
    callback.placeholder = "Checking callback URL…";

    const request = new AbortController();
    pendingPreview = request;

    previewTimer = setTimeout(async () => {
        const url = new URL(callback.dataset.previewUrl, window.location.href);
        url.searchParams.set("publicBaseUrl", publicBaseUrl.value);

        try {
            const response = await fetch(url, { signal: request.signal, redirect: "error" });
            if (!response.ok) {
                throw new Error("Callback URL preview unavailable");
            }

            const preview = await response.json();
            if (!request.signal.aborted) {
                callback.value = preview.callbackUrl ?? "";
                callback.placeholder = emptyPlaceholder;
            }
        } catch {
            if (!request.signal.aborted) {
                callback.placeholder = "Preview unavailable. Save to see the callback URL.";
            }
        }
    }, 250);
});
