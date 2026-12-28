const coachEnabled = document.getElementById("CoachEnabled");
coachEnabled.disabled = false;
coachEnabled.addEventListener("change", () => {
    coachEnabled.form.requestSubmit();
    coachEnabled.disabled = true;
});

window.addEventListener("pageshow", () => {
    coachEnabled.disabled = false;
});
