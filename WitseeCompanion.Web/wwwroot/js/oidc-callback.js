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
