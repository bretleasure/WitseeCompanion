const coachStatus = document.getElementById("coach-status");
const coachCopyButtons = [...document.querySelectorAll("[data-coach-copy]")];
const coachDownload = document.getElementById("coach-download");
const coachLaunch = document.querySelector("[data-coach-message-url]");
const coachSend = document.querySelector("[data-coach-send]");
const analysisButton = coachSend?.querySelector("button[type=submit]");

if (analysisButton) {
    analysisButton.disabled = document.querySelector("#coach-feedback-editor:not([hidden])") !== null;
}

document.querySelector("[data-coach-controls]")?.addEventListener("click", event => {
    const action = event.target.closest("[data-coach-edit], [data-coach-cancel]");
    if (!action || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;

    const panel = action.closest("[data-coach-inline-editor]");
    const editor = panel.querySelector("[data-coach-editor-form]");
    const readView = panel.querySelector("[data-coach-read]");
    const editingFeedback = panel.dataset.coachInlineEditor === "feedback";
    const open = action.hasAttribute("data-coach-edit");
    event.preventDefault();
    if (editingFeedback && coachSend?.getAttribute("aria-busy") === "true") return;

    const textbox = editor.querySelector("textarea");
    if (open) {
        // Saving either form reloads the page. Resolve the other draft before opening this editor.
        const active = document.querySelector("[data-coach-editor-form]:not([hidden])");
        if (active && active !== editor) {
            const draft = active.querySelector("textarea");
            if ((draft.dataset.coachDraft === "true" || draft.value !== draft.defaultValue) &&
                !window.confirm("Discard your unsaved changes and switch editors?")) {
                draft.focus();
                return;
            }
            active.querySelector("[data-coach-cancel]").click();
        }

        const height = readView.querySelector("[data-coach-text-display]").getBoundingClientRect().height;
        textbox.style.height = `${height}px`;
    } else {
        editor.reset();
        if (textbox.dataset.coachDraft === "true") {
            textbox.value = textbox.defaultValue = textbox.dataset.coachOriginal ?? "";
            const version = editor.querySelector("[data-coach-editor-version]");
            version.value = version.defaultValue = version.dataset.coachOriginal ?? "";
            textbox.dataset.coachDraft = "false";
        }
        editor.querySelector("[data-coach-editor-errors]")?.remove();
    }

    editor.hidden = !open;
    readView.hidden = open;
    if (editingFeedback && analysisButton) analysisButton.disabled = open;
    if (open) textbox.focus();
    else readView.querySelector("[data-coach-edit]")?.focus();
});

coachSend?.addEventListener("submit", async event => {
    event.preventDefault();
    const button = coachSend.querySelector("button[type=submit]");
    if (button.disabled) {
        return;
    }

    button.disabled = true;
    coachSend.setAttribute("aria-busy", "true");
    coachStatus.classList.remove("form-errors");
    coachStatus.textContent = "Waiting for the provider's response.";
    try {
        const response = await fetch(coachSend.action, {
            method: "POST",
            body: new FormData(coachSend),
            headers: { "X-Coach-Feedback": "1" },
            mode: "same-origin",
            redirect: "error"
        });
        if (response.status === 409) {
            const { message } = await response.json();
            coachStatus.classList.add("form-errors");
            coachStatus.textContent = message;
            return;
        }

        const version = response.headers.get("X-Coach-Review-Version");
        if (!response.ok || !version) throw new Error("Could not confirm the review");
        document.getElementById("coach-feedback-content").innerHTML = await response.text();
        coachSend.elements.namedItem("reviewVersion").value = version;
        const replacement = document.querySelector("[data-coach-replacement]");
        if (replacement) replacement.hidden = false;
        coachStatus.textContent = "AI Coach analysis saved.";
    } catch {
        coachStatus.classList.add("form-errors");
        coachStatus.textContent = "Could not confirm the result. Reload the session before trying again.";
    } finally {
        coachSend.removeAttribute("aria-busy");
        button.disabled = false;
    }
});

function selectForManualCopy(field) {
    field.focus();
    field.select();
    field.setSelectionRange(0, field.value.length);
    coachStatus.textContent = "Use your device's Copy command to copy the selected text.";
}

coachLaunch?.addEventListener("click", async event => {
    if (!coachLaunch.dataset.coachMessageUrl || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey ||
        typeof ClipboardItem !== "function" || !navigator.clipboard?.write) {
        return;
    }

    event.preventDefault();
    if (coachLaunch.getAttribute("aria-busy") === "true") {
        return;
    }

    coachLaunch.setAttribute("aria-busy", "true");
    coachStatus.textContent = "Preparing your review…";

    try {
        const review = fetch(coachLaunch.dataset.coachMessageUrl, { mode: "same-origin", redirect: "error" })
            .then(response => {
                if (!response.ok) throw new Error("Review unavailable");
                return response.json();
            });
        const text = review.then(({ message }) => new Blob([message], { type: "text/plain" }));
        // Clipboard permission can be denied before the browser reads the asynchronously prepared text.
        text.catch(() => {});
        const [prepared] = await Promise.all([
            review,
            navigator.clipboard.write([new ClipboardItem({ "text/plain": text })])
        ]);

        if (prepared.chatUrl) {
            coachStatus.textContent = "Copied to clipboard. Opening your preferred AI chat.";
            window.location.assign(prepared.chatUrl);
        } else {
            coachStatus.textContent = "Copied to clipboard. Paste into the AI chat of your choice.";
        }
    } catch {
        window.location.assign(coachLaunch.href);
    } finally {
        coachLaunch.removeAttribute("aria-busy");
    }
});

for (const button of coachCopyButtons) {
    button.hidden = false;
    button.addEventListener("click", async () => {
        const field = document.getElementById(button.dataset.coachCopy);
        try {
            await navigator.clipboard.writeText(field.value);
            coachStatus.textContent = "Copied to clipboard.";
        } catch {
            selectForManualCopy(field);
        }
    });
}

const manualReview = document.getElementById("coach-message");
if (manualReview && window.location.hash === "#coach-message") {
    selectForManualCopy(manualReview);
}
if (coachDownload) {
    coachDownload.hidden = false;
    coachDownload.addEventListener("click", () => {
        const json = document.getElementById("coach-json").value;
        const url = URL.createObjectURL(new Blob([json], { type: "application/json;charset=utf-8" }));
        const link = document.createElement("a");
        link.href = url;
        link.download = "coach-session.json";
        document.body.append(link);
        link.click();
        link.remove();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
    });
}
